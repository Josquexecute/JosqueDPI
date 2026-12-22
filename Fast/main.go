// JosqueDPI uses WireGuard's userspace engine without a Windows network adapter.
// Only the parent service can access the inherited, length-prefixed pipes.
package main

import (
	"bufio"
	"bytes"
	"encoding/binary"
	"io"
	"os"
	"strconv"
	"sync"
	"time"

	"golang.zx2c4.com/wireguard/conn"
	"golang.zx2c4.com/wireguard/device"
	"golang.zx2c4.com/wireguard/tun"
)

type packets struct {
	input  io.ReadCloser
	output io.Writer
	events chan tun.Event
	once   sync.Once
	mu     sync.Mutex
}

func (p *packets) File() *os.File           { return nil }
func (p *packets) Name() (string, error)    { return "JosqueDPI", nil }
func (p *packets) MTU() (int, error)        { return 1420, nil }
func (p *packets) BatchSize() int           { return 1 }
func (p *packets) Events() <-chan tun.Event { return p.events }
func (p *packets) Close() error {
	p.once.Do(func() { close(p.events); p.input.Close() })
	return nil
}
func readFrame(r io.Reader, dst []byte) (int, error) {
	var header [2]byte
	if _, err := io.ReadFull(r, header[:]); err != nil {
		return 0, err
	}
	n := int(binary.BigEndian.Uint16(header[:]))
	if n == 0 || n > len(dst) {
		return 0, io.ErrUnexpectedEOF
	}
	return io.ReadFull(r, dst[:n])
}
func (p *packets) Read(bufs [][]byte, sizes []int, offset int) (int, error) {
	n, err := readFrame(p.input, bufs[0][offset:])
	if err != nil {
		return 0, err
	}
	sizes[0] = n
	return 1, nil
}
func (p *packets) Write(bufs [][]byte, offset int) (int, error) {
	p.mu.Lock()
	defer p.mu.Unlock()
	for i, b := range bufs {
		if offset < 2 || len(b) <= offset || len(b)-offset > 65535 {
			return i, io.ErrShortBuffer
		}
		binary.BigEndian.PutUint16(b[offset-2:], uint16(len(b)-offset))
		if _, err := p.output.Write(b[offset-2:]); err != nil {
			return i, err
		}
	}
	return len(bufs), nil
}

// Read only the handshake timestamp. Never write the configuration, keys or IP
// addresses to the status pipe. A nonzero value comes from wireguard-go.
type handshake struct{ at time.Time }

func (h *handshake) Write(b []byte) (int, error) {
	field := func(name string) int64 {
		_, tail, ok := bytes.Cut(b, []byte("\n"+name+"="))
		if !ok {
			return 0
		}
		number, _, _ := bytes.Cut(tail, []byte{'\n'})
		value, _ := strconv.ParseInt(string(number), 10, 64)
		return value
	}
	if sec := field("last_handshake_time_sec"); sec > 0 {
		h.at = time.Unix(sec, field("last_handshake_time_nsec"))
	}
	return len(b), nil
}

func monitor(d *device.Device, p *packets, start time.Time) {
	tick := time.NewTicker(40 * time.Millisecond)
	defer tick.Stop()
	var last time.Time
	for {
		select {
		case <-d.Wait():
			return
		case <-tick.C:
			var h handshake
			if d.IpcGetOperation(&h) != nil {
				return
			}
			if h.at.After(last) {
				// A four-byte frame cannot be an IP packet. The first response
				// measures initial connection time, subsequent ones renew trust.
				var event = [6]byte{0, 4}
				elapsed := h.at.Sub(start).Milliseconds()
				if elapsed < 1 {
					elapsed = 1
				}
				if last.IsZero() {
					binary.BigEndian.PutUint32(event[2:], uint32(elapsed))
				}
				p.mu.Lock()
				_, err := p.output.Write(event[:])
				p.mu.Unlock()
				if err != nil {
					return
				}
				last = h.at
				tick.Reset(3 * time.Second)
			} else if last.IsZero() && time.Since(start) > 10*time.Second {
				tick.Reset(time.Second)
			}
		}
	}
}

func run(input io.ReadCloser, output io.Writer) error {
	r := bufio.NewReaderSize(input, 32768)
	var config [1024]byte
	n, err := readFrame(r, config[:])
	if err != nil {
		return err
	}
	p := &packets{input: struct {
		io.Reader
		io.Closer
	}{r, input}, output: output, events: make(chan tun.Event)}
	d := device.NewDevice(p, conn.NewDefaultBind(), device.NewLogger(device.LogLevelSilent, ""))
	defer d.Close()
	if err = d.IpcSet(string(config[:n])); err != nil {
		return err
	}
	clear(config[:])
	start := time.Now()
	if err = d.Up(); err != nil {
		return err
	}
	// This acknowledges initialization only. Wait for a separate handshake event.
	if _, err = output.Write([]byte{0, 0}); err != nil {
		return err
	}
	go monitor(d, p, start)
	<-d.Wait()
	return nil
}

func main() {
	if run(os.Stdin, os.Stdout) != nil {
		os.Exit(1)
	}
}
