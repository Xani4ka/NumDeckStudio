from pathlib import Path
from tempfile import TemporaryDirectory
import unittest
from read_pad import SCAN, Releases, choose_interfaces

class BridgeTests(unittest.TestCase):
    def test_layout(self):
        self.assertEqual(len(set(SCAN.values())), 23)
        for key, code in SCAN.items():
            with self.subTest(key=key):
                r = Releases()
                self.assertEqual([r.feed(1,key,v) for v in (0,1,2,2,0,0)], [None,None,None,None,code,None])
        self.assertEqual([SCAN[k] for k in [15,102,96,78]], ['S0F:0','S47:2','S1C:2','S4E:0'])

    def test_sync_loss_and_nonpad_keys(self):
        r = Releases()
        for event in [(1,30,1),(1,30,0),(1,76,1),(0,3,0),(1,76,1),(0,0,0),(1,76,0)]:
            self.assertIsNone(r.feed(*event))

    def test_reject_invalid_port(self):
        for port in ('', '../1-2', '1-2:1.0', '*'):
            with self.assertRaises(ValueError):
                choose_interfaces(Path('.'),Path('.'),port,'1a2c','2124')

    def test_reject_local_device_or_model_mismatch(self):
        with TemporaryDirectory() as root:
            bus = Path(root); port = bus/'1-2'; port.mkdir()
            with self.assertRaisesRegex(ValueError,'controller'):
                choose_interfaces(bus,bus,'1-2','1a2c','2124')
            bus = bus/'vhci_hcd.0'; port = bus/'1-2'; port.mkdir(parents=True)
            (port/'idVendor').write_text('ffff');(port/'idProduct').write_text('2124')
            with self.assertRaisesRegex(ValueError,'mismatch'):
                choose_interfaces(bus,bus,'1-2','1a2c','2124')
            with self.assertRaisesRegex(ValueError,'No evdev'):
                choose_interfaces(bus,bus,'1-2','ffff','2124')

if __name__ == '__main__': unittest.main()
