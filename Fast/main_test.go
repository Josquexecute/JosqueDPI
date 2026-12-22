package main

import (
	"bytes"
	"crypto/ecdh"
	"crypto/rand"
	"encoding/base64"
	"encoding/binary"
	"fmt"
	"io"
	"os"
	"os/exec"
	"strings"
	"testing"
	"time"

	"golang.zx2c4.com/wireguard/conn"
	"golang.zx2c4.com/wireguard/device"
	"golang.zx2c4.com/wireguard/tun"
)

func send(t *testing.T, w io.Writer, p []byte) {
	t.Helper()
	frame := make([]byte, len(p)+2)
	binary.BigEndian.PutUint16(frame, uint16(len(p)))
	copy(frame[2:], p)
	if _, err := w.Write(frame); err != nil {
		t.Fatal("send failed")
	}
}

func receive(t *testing.T, r io.Reader, expected []byte) {
	t.Helper()
	done := make(chan bool, 1)
	go func() {
		b := make([]byte, 4096)
		n, err := readFrame(r, b)
		if err == nil && n == 4 {
			n, err = readFrame(r, b)
		}
		done <- err == nil && bytes.Equal(b[:n], expected)
	}()
	select {
	case ok := <-done:
		if !ok {
			t.Fatal("invalid response")
		}
	case <-time.After(5 * time.Second):
		t.Fatal("timeout")
	}
}

func TestLocalPeers(t *testing.T) {
	key1, err := ecdh.X25519().GenerateKey(rand.Reader)
	if err != nil {
		t.Fatal(err)
	}
	key2, err := ecdh.X25519().GenerateKey(rand.Reader)
	if err != nil {
		t.Fatal(err)
	}
	in1, tx1 := io.Pipe()
	out1, rx1 := io.Pipe()
	p := &packets{input: in1, output: rx1, events: make(chan tun.Event)}
	d := device.NewDevice(p, conn.NewDefaultBind(), device.NewLogger(device.LogLevelSilent, ""))
	defer d.Close()
	if d.IpcSet(fmt.Sprintf("private_key=%x\npublic_key=%x\nallowed_ip=10.1.1.2/32\n", key1.Bytes(), key2.PublicKey().Bytes())) != nil || d.Up() != nil {
		t.Fatal("first peer")
	}
	cfg, err := d.IpcGet()
	if err != nil {
		t.Fatal("port")
	}
	_, tail, ok := strings.Cut(cfg, "listen_port=")
	if !ok {
		t.Fatal("missing port")
	}
	port, _, _ := strings.Cut(tail, "\n")
	in2, tx2 := io.Pipe()
	out2, rx2 := io.Pipe()
	stopped := make(chan error, 1)
	go func() { stopped <- run(in2, rx2) }()
	send(t, tx2, []byte(fmt.Sprintf("private_key=%x\npublic_key=%x\nendpoint=127.0.0.1:%s\nallowed_ip=0.0.0.0/0\n", key2.Bytes(), key1.PublicKey().Bytes(), port)))
	var ready [2]byte
	if _, err = io.ReadFull(out2, ready[:]); err != nil || ready != [2]byte{} {
		t.Fatal("pipe failed")
	}
	pkt := []byte{0x45, 0, 0, 28, 0, 0, 0, 0, 64, 17, 0, 0, 10, 1, 1, 2, 10, 1, 1, 1, 1, 2, 3, 4, 0, 8, 0, 0}
	send(t, tx2, pkt)
	receive(t, out1, pkt)
	pkt[15], pkt[19] = 1, 2
	send(t, tx1, pkt)
	receive(t, out2, pkt)
	tx2.Close()
	select {
	case err := <-stopped:
		if err != nil {
			t.Fatal("close")
		}
	case <-time.After(3 * time.Second):
		t.Fatal("orphan")
	}
}

func TestFrames(t *testing.T) {
	for _, data := range [][]byte{{0, 0}, {0, 3, 1}, {255, 255}} {
		if _, err := readFrame(bytes.NewReader(data), make([]byte, 8)); err == nil {
			t.Fatal("bad frame accepted")
		}
	}
}

func TestManagedBridge(t *testing.T) {
	if os.Getenv("JOSQUE_BRIDGE_TEST") != "1" {
		t.Skip("run Build.ps1 -MaintenanceTests")
	}
	key1, err := ecdh.X25519().GenerateKey(rand.Reader)
	if err != nil {
		t.Fatal(err)
	}
	key2, err := ecdh.X25519().GenerateKey(rand.Reader)
	if err != nil {
		t.Fatal(err)
	}
	in, tx := io.Pipe()
	out, rx := io.Pipe()
	defer out.Close()
	p := &packets{input: in, output: rx, events: make(chan tun.Event)}
	d := device.NewDevice(p, conn.NewDefaultBind(), device.NewLogger(device.LogLevelSilent, ""))
	defer d.Close()
	if d.IpcSet(fmt.Sprintf("private_key=%x\npublic_key=%x\nallowed_ip=10.1.1.2/32\n", key1.Bytes(), key2.PublicKey().Bytes())) != nil || d.Up() != nil {
		t.Fatal("test peer")
	}
	cfg, err := d.IpcGet()
	if err != nil {
		t.Fatal("port")
	}
	_, tail, ok := strings.Cut(cfg, "listen_port=")
	if !ok {
		t.Fatal("missing port")
	}
	port, _, _ := strings.Cut(tail, "\n")
	enc := base64.StdEncoding.EncodeToString
	profile := "[Interface]\nPrivateKey=" + enc(key2.Bytes()) + "\nAddress=10.1.1.2/32\n[Peer]\nPublicKey=" + enc(key1.PublicKey().Bytes()) + "\nEndpoint=1.1.1.1:51820\nAllowedIPs=0.0.0.0/0\n"
	cmd := exec.Command("../bin/Maintenance.exe", "--loopback")
	cmd.Stdin = strings.NewReader(enc([]byte(profile)) + "\n" + port + "\n")
	cmd.Stderr = os.Stderr
	if err = cmd.Start(); err != nil {
		t.Fatal(err)
	}
	defer cmd.Process.Kill()
	receive(t, out, []byte{69, 0, 0, 28, 0, 0, 0, 0, 64, 17, 0, 0, 10, 1, 1, 2, 8, 8, 8, 8, 15, 160, 0, 53, 0, 8, 0, 0})
	send(t, tx, []byte{69, 0, 0, 28, 0, 0, 0, 0, 64, 17, 0, 0, 8, 8, 8, 8, 10, 1, 1, 2, 0, 53, 15, 160, 0, 8, 0, 0})
	if err = cmd.Wait(); err != nil {
		t.Fatal(err)
	}
}
