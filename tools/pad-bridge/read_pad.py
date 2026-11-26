"""Translate events from *one explicitly identified USB/IP keypad* into NumDeck codes.

This transport never attaches a USB device, enumerates other keyboards' input, or
runs commands. Its stdout is intended for a future private child-process pipe.
"""
import argparse
import contextlib
import os
from pathlib import Path
import re
import selectors
import stat
import struct
import sys

# Linux evdev code -> existing Windows physical make-code mapping, not text.
SCAN = {69:'S45:2',98:'S35:2',55:'S37:0',74:'S4A:0',71:'S47:0',72:'S48:0',
        73:'S49:0',78:'S4E:0',75:'S4B:0',76:'S4C:0',77:'S4D:0',79:'S4F:0',
        80:'S50:0',81:'S51:0',96:'S1C:2',82:'S52:0',83:'S53:0',102:'S47:2',
        15:'S0F:0',155:'S6C:2',140:'S21:2',14:'S0E:0',57:'S39:0'}
# Firmware variants: decimal comma, non-KP Enter, browser home on the special row.
SCAN.update({121:'S53:0',28:'S1C:2',172:'S47:2'})


class Releases:
    def __init__(self):
        self.held = set()
        self.dropped = False

    def feed(self, kind, code, value):
        if kind == 0 and code == 3:  # SYN_DROPPED: do not act on partial strokes.
            self.held.clear()
            self.dropped = True
        elif self.dropped:
            if kind == 0 and code == 0:
                self.dropped = False
        elif kind == 1 and code in SCAN:
            if value == 1:
                self.held.add(code)
            elif value == 0 and code in self.held:
                self.held.remove(code)
                return SCAN[code]
        return None


def choose_interfaces(bus_root, event_root, usb_port, vid, pid):
    if not re.fullmatch(r'[1-9][0-9]*-[1-9][0-9]*(?:\.[1-9][0-9]*)*', usb_port):
        raise ValueError('An explicit Linux USB port is required')
    device = (bus_root / usb_port).resolve(strict=True)
    if not any(re.fullmatch(r'vhci_hcd(?:\.[0-9]+)?', part) for part in device.parts):
        raise ValueError('Not a USB/IP virtual host controller')
    for filename, expected in [('idVendor', vid), ('idProduct', pid)]:
        if not re.fullmatch(r'[0-9a-fA-F]{4}', expected) or (device / filename).read_text().strip().lower() != expected.lower():
            raise ValueError('Paired device identity mismatch')
    matches = []
    for entry in event_root.glob('event*'):
        if not re.fullmatch(r'event[0-9]+', entry.name):
            continue
        if device in entry.resolve(strict=True).parents:
            matches.append(entry)
    if not matches:
        raise ValueError('No evdev interfaces for this USB/IP device')
    return matches


def stream(port, vid, pid):
    if not sys.platform.startswith('linux') or struct.calcsize('l') != 8:
        raise ValueError('A 64-bit Linux environment is required')
    bus, events = Path('/sys/bus/usb/devices'), Path('/sys/class/input')
    interfaces = choose_interfaces(bus, events, port, vid, pid)
    packet = struct.Struct('@llHHi')
    with contextlib.ExitStack() as resources:
        poll = resources.enter_context(selectors.DefaultSelector())
        for entry in interfaces:
            # Verify both the device number and the exact sysfs target after opening,
            # so an event node reused during unplug cannot silently select another keyboard.
            old_path = entry.resolve(strict=True)
            number = tuple(map(int, (entry / 'dev').read_text().strip().split(':')))
            f = resources.enter_context(open('/dev/input/' + entry.name, 'rb', buffering=0))
            info = os.fstat(f.fileno())
            if not stat.S_ISCHR(info.st_mode) or (os.major(info.st_rdev), os.minor(info.st_rdev)) != number or entry.resolve(strict=True) != old_path or entry not in choose_interfaces(bus,events,port,vid,pid):
                raise ValueError('Device changed during setup')
            poll.register(f, selectors.EVENT_READ, Releases())
        print('READY 1', flush=True)
        while True:
            for key, _ in poll.select():
                data = key.fileobj.read(packet.size * 64)
                if not data or len(data) % packet.size:
                    return 1
                for _, _, kind, code, value in packet.iter_unpack(data):
                    result = key.data.feed(kind, code, value)
                    if result:
                        print('RELEASE ' + result, flush=True)


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--linux-port', required=True)
    parser.add_argument('--vid', required=True)
    parser.add_argument('--pid', required=True)
    args = parser.parse_args()
    try:
        sys.exit(stream(args.linux_port, args.vid, args.pid))
    except (OSError, ValueError) as exc:
        sys.exit(str(exc))
