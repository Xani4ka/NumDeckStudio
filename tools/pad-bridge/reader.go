// Linux/amd64 or Linux/arm64, standard library only. Does not forward typing or log input.
package main

import (
	"encoding/binary"
	"errors"
	"fmt"
	"io"
	"os"
	"path/filepath"
	"regexp"
	"strconv"
	"strings"
	"syscall"
	"time"
)

var scan = map[uint16]string{69: "S45:2", 98: "S35:2", 55: "S37:0", 74: "S4A:0", 71: "S47:0", 72: "S48:0", 73: "S49:0", 78: "S4E:0", 75: "S4B:0", 76: "S4C:0", 77: "S4D:0", 79: "S4F:0", 80: "S50:0", 81: "S51:0", 96: "S1C:2", 82: "S52:0", 83: "S53:0", 102: "S47:2", 15: "S0F:0", 155: "S6C:2", 140: "S21:2", 14: "S0E:0", 57: "S39:0", 121: "S53:0", 28: "S1C:2", 172: "S47:2"}

type state struct {
	held    [256]bool
	started [256]int64
	dropped bool
}

func (s *state) event(kind, key uint16, value int32) string {
	if kind == 0 && key == 3 {
		*s = state{dropped: true}
		return ""
	}
	if s.dropped {
		if kind == 0 && key == 0 {
			s.dropped = false
		}
		return ""
	}
	if kind != 1 || scan[key] == "" {
		return ""
	}
	if value == 1 {
		s.held[key] = true
	}
	if value == 0 && s.held[key] {
		s.held[key] = false
		return scan[key]
	}
	return ""
}
func read(path string) string { b, _ := os.ReadFile(path); return strings.TrimSpace(string(b)) }

// Linux amd64/arm64 sysfs prints 64-bit words, most significant first.
func keyCapabilities(bits string) (supported, keypad bool) {
	words := strings.Fields(bits)
	for key := range scan {
		i := len(words) - 1 - int(key/64)
		if i < 0 {
			continue
		}
		word, err := strconv.ParseUint(words[i], 16, 64)
		if err == nil && word&(uint64(1)<<(key%64)) != 0 {
			supported = true
			// Consumer controls can advertise KPPLUS and KPMINUS too.
			// Only a numeric keypad interface should keep the session alive.
			switch key {
			case 71, 72, 73, 75, 76, 77, 79, 80, 81, 82:
				return true, true
			}
		}
	}
	return supported, false
}

type inputNode struct {
	file   *os.File
	keypad bool
}

type inputFailure struct {
	keypad bool
	err    error
}

var vhci = regexp.MustCompile(`/vhci_hcd(?:\.[0-9]+)?/`)

func parents(vid, pid string) []string {
	var result []string
	ll, _ := filepath.Glob("/sys/bus/usb/devices/*")
	for _, p := range ll {
		r, e := filepath.EvalSymlinks(p)
		if e == nil && vhci.MatchString(r) && read(p+"/idVendor") == vid && read(p+"/idProduct") == pid {
			result = append(result, r)
		}
	}
	return result
}
func openNode(entry, root, tmp string) (*os.File, error) {
	path, e := filepath.EvalSymlinks(entry)
	if e != nil || !strings.HasPrefix(path, root+"/") {
		return nil, nil
	}
	num := strings.Split(read(entry+"/dev"), ":")
	if len(num) != 2 || num[0] != "13" {
		return nil, errors.New("unexpected input device major")
	}
	minor, e := strconv.ParseUint(num[1], 10, 20)
	if e != nil {
		return nil, e
	}
	dev := 13<<8 | int(minor&255) | int(minor>>8)<<20
	node := "/dev/input/" + filepath.Base(entry)
	if _, e = os.Stat(node); os.IsNotExist(e) {
		node = filepath.Join(tmp, filepath.Base(entry))
		if e = syscall.Mknod(node, syscall.S_IFCHR|0600, dev); e != nil {
			return nil, e
		}
	}
	f, e := os.Open(node)
	if e != nil {
		return nil, e
	}
	var st syscall.Stat_t
	after, _ := filepath.EvalSymlinks(entry)
	if syscall.Fstat(int(f.Fd()), &st) != nil || st.Mode&syscall.S_IFMT != syscall.S_IFCHR || uint64(st.Rdev) != uint64(dev) || after != path || read(entry+"/dev") != strings.Join(num, ":") {
		f.Close()
		return nil, errors.New("input device changed")
	}
	return f, nil
}
func consume(f *os.File, send func(string)) error {
	var b [24 * 32]byte
	var s state
	for {
		n, e := f.Read(b[:])
		if e != nil {
			return e
		}
		if n == 0 || n%24 != 0 {
			return io.ErrUnexpectedEOF
		}
		for i := 0; i < n; i += 24 {
			x := b[i+16 : i+24]
			key := binary.LittleEndian.Uint16(x[2:])
			kind := binary.LittleEndian.Uint16(x)
			value := int32(binary.LittleEndian.Uint32(x[4:]))
			stamp := int64(binary.LittleEndian.Uint64(b[i:]))*1000000 + int64(binary.LittleEndian.Uint64(b[i+8:]))
			if kind == 1 && scan[key] != "" && value == 1 && !s.held[key] {
				s.started[key] = stamp
			}
			out := s.event(kind, key, value)
			if out != "" {
				ms := (stamp - s.started[key]) / 1000
				if ms < 0 {
					continue
				}
				if ms > 60000 {
					ms = 60000
				}
				send(fmt.Sprintf("%s %d", out, ms))
			}
		}
	}
}

// Synthetic evdev packets in an anonymous pipe; this path opens no input devices.
func fixture() error {
	r, w, err := os.Pipe()
	if err != nil {
		return err
	}
	defer r.Close()
	var bytes []byte
	for _, k := range []uint16{102, 15, 155, 140, 69, 98, 55, 14, 71, 72, 73, 74, 75, 76, 77, 78, 79, 80, 81, 96, 82, 57, 83} {
		for _, v := range []uint32{1, 2, 0, 0} {
			var ev [24]byte
			if v == 0 {
				binary.LittleEndian.PutUint64(ev[8:], 750000)
			}
			binary.LittleEndian.PutUint16(ev[16:], 1)
			binary.LittleEndian.PutUint16(ev[18:], k)
			binary.LittleEndian.PutUint32(ev[20:], v)
			bytes = append(bytes, ev[:]...)
		}
	}
	_, err = w.Write(bytes)
	w.Close()
	if err != nil {
		return err
	}
	fmt.Println("READY 1")
	err = consume(r, func(s string) { fmt.Println("RELEASE " + s) })
	if err == io.EOF {
		return nil
	}
	return err
}
func checkInterfaces() error {
	for _, test := range []struct {
		bits              string
		supported, keypad bool
	}{
		{"8000000000001000 0", true, true}, {"1 4000 0", true, false},
		{"febeffdff3cfffff fffffffffffffffe", true, true},
		{"267bfad9415fed 9e168000004400 10000002", true, false},
		{"c000 10000000000000 0", false, false},
		{"8000000 0 0", true, false}, {"1000", false, false}, {"invalid 0", false, false},
	} {
		if supported, keypad := keyCapabilities(test.bits); supported != test.supported || keypad != test.keypad {
			return errors.New("keypad capability bitmap")
		}
	}
	fail := make(chan inputFailure, 2)
	fail <- inputFailure{false, io.ErrUnexpectedEOF}
	fail <- inputFailure{true, io.EOF}
	if monitor("/", fail, nil, nil) != io.EOF {
		return errors.New("keypad loss with auxiliary interface")
	}
	tick := make(chan time.Time, 1)
	tick <- time.Now()
	if !os.IsNotExist(monitor("", nil, nil, tick)) {
		return errors.New("missing input node")
	}
	return nil
}

func run(args []string) error {
	if len(args) == 1 && (args[0] == "--test-packets" || args[0] == "--self-test") {
		if err := checkInterfaces(); err != nil {
			return err
		}
	}
	if len(args) == 1 && args[0] == "--test-packets" {
		return fixture()
	}
	if len(args) == 1 && args[0] == "--self-test" {
		seen := map[string]bool{}
		for k, v := range scan {
			var s state
			if s.event(1, k, 0) != "" || s.event(1, k, 1) != "" || s.event(1, k, 2) != "" || s.event(1, k, 0) != v || s.event(1, k, 0) != "" {
				return errors.New("release test")
			}
			seen[v] = true
			s.event(1, k, 1)
			s.event(0, 3, 0)
			s.event(0, 0, 0)
			if s.event(1, k, 0) != "" {
				return errors.New("sync loss test")
			}
		}
		if len(seen) != 23 {
			return errors.New("layout")
		}
		fmt.Println("PASS 23")
		return nil
	}
	hex := regexp.MustCompile(`^[0-9a-f]{4}$`)
	if len(args) != 3 || !hex.MatchString(args[1]) || !hex.MatchString(args[2]) {
		return errors.New("expected --absent/--read VID PID")
	}
	p := parents(args[1], args[2])
	if args[0] == "--absent" {
		if len(p) > 0 {
			return errors.New("same model already attached in WSL")
		}
		return nil
	}
	if args[0] != "--read" {
		return errors.New("unknown mode")
	}
	for i := 0; len(p) == 0 && i < 40; i++ {
		time.Sleep(200 * time.Millisecond)
		p = parents(args[1], args[2])
	}
	if len(p) != 1 {
		return errors.New("missing or ambiguous USB/IP device")
	}
	root := p[0]
	_ = os.WriteFile(filepath.Join(root, "power", "control"), []byte("on"), 0644)
	tmp, e := os.MkdirTemp("/dev", ".numdeck-ev-")
	if e != nil {
		return e
	}
	defer os.RemoveAll(tmp)
	var inputs []inputNode
	var keypadPath string
	defer func() {
		for _, input := range inputs {
			input.file.Close()
		}
	}()
	stable := 0
	var previous string
	for i := 0; i < 35; i++ {
		entries, _ := filepath.Glob("/sys/class/input/event*")
		var matching []string
		keypadPath = ""
		for _, entry := range entries {
			r, _ := filepath.EvalSymlinks(entry)
			if !strings.HasPrefix(r, root+"/") {
				continue
			}
			supported, keypad := keyCapabilities(read(r + "/device/capabilities/key"))
			if !supported {
				continue
			}
			if keypad {
				if keypadPath != "" {
					return errors.New("ambiguous keypad interfaces")
				}
				keypadPath = r
			}
			matching = append(matching, r)
		}
		list := strings.Join(matching, ",")
		if keypadPath != "" && list == previous {
			stable++
		} else {
			stable = 0
		}
		previous = list
		if stable >= 4 {
			for _, entry := range matching {
				f, err := openNode(entry, root, tmp)
				if err != nil {
					return err
				}
				if f == nil {
					return errors.New("interface disappeared")
				}
				inputs = append(inputs, inputNode{f, entry == keypadPath})
			}
			break
		}
		time.Sleep(200 * time.Millisecond)
	}
	if len(inputs) == 0 {
		return errors.New("no keypad interface")
	}
	fail := make(chan inputFailure, len(inputs))
	messages := make(chan string, 32)
	fmt.Println("READY 1")
	for _, input := range inputs {
		go func(node inputNode) {
			fail <- inputFailure{node.keypad, consume(node.file, func(s string) { messages <- s })}
		}(input)
	}
	check := time.NewTicker(time.Second)
	defer check.Stop()
	return monitor(keypadPath, fail, messages, check.C)
}

func monitor(keypadPath string, fail <-chan inputFailure, messages <-chan string, tick <-chan time.Time) error {
	for {
		select {
		case <-tick:
			if _, err := os.Stat(keypadPath); err != nil {
				return err
			}
		case e := <-fail:
			if e.keypad {
				return e.err
			}
		case s := <-messages:
			if _, e := fmt.Println("RELEASE " + s); e != nil {
				return e
			}
		}
	}
}
func main() {
	if e := run(os.Args[1:]); e != nil {
		fmt.Fprintln(os.Stderr, e)
		os.Exit(1)
	}
}
