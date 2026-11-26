vid=$1; pid=$2; attempt=0
while [ "$attempt" -lt 24 ]; do
 n=0
for d in /sys/bus/usb/devices/*; do
 [ -r "$d/idVendor" ] && [ "$(cat "$d/idVendor")" = "$vid" ] && [ "$(cat "$d/idProduct")" = "$pid" ] || continue
 case "$(readlink -f "$d")" in */vhci_hcd.*/*) n=$((n+1)); parent=$(readlink -f "$d");; esac
done
 [ "$n" -gt 1 ] && exit 21
 [ "$n" -eq 1 ] && break
 sleep 0.25; attempt=$((attempt+1))
done
[ "$n" -eq 1 ] || exit 21
printf 'USB/IP device: %s\n' "$parent"
i=0; while [ "$i" -lt 15 ]; do
 events=0; for e in /sys/class/input/event*; do
  case "$(readlink -f "$e")" in "$parent"/*) events=$((events+1)); printf 'Verified input interface: %s (%s)\n' "$(basename "$e")" "$(cat "$e/dev")";; esac
 done
 [ "$events" -gt 0 ] && exit 0
 sleep 0.3;i=$((i+1))
done
find "$parent" -maxdepth 4 -name driver -exec readlink -f {} \;
exit 22
