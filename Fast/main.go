// JosqueDPI uses WireGuard's userspace engine without a Windows network adapter.
// Only the parent service can access the inherited, length-prefixed pipes.
package main

import (
	"bufio"
	"encoding/binary"
	"io"
	"os"
	"sync"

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
	if err = d.Up(); err != nil {
		return err
	}
	// No private data or diagnostic output on stdout. Only framed packets follow.
	if _, err = output.Write([]byte{0, 0}); err != nil {
		return err
	}
	<-d.Wait()
	return nil
}

func main() {
	if run(os.Stdin, os.Stdout) != nil {
		os.Exit(1)
	}
}
