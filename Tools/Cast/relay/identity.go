package main

import (
	"bytes"
	"crypto/sha256"
	"crypto/tls"
	"crypto/x509"
	"encoding/base64"
	"encoding/hex"
	"encoding/json"
	"errors"
	"fmt"
	"net"
	"os"
	"path/filepath"
	"time"
)

// Public matching information only. No private material, grants, or session URLs.
type identity struct {
	Origin           string
	LeafSHA256DER    string
	SPKISHA256Base64 string
	RootSHA256DER    string
	ExpiresUTC       string
}

func digest(b []byte) string {
	h := sha256.Sum256(b)
	return hex.EncodeToString(h[:])
}

func inspectLAN(ip string, port int, cert, key string, at time.Time) (tls.Certificate, identity, error) {
	var id identity
	if !private(ip) || port < 1024 || port > 65535 {
		return tls.Certificate{}, id, errors.New("invalid LAN origin")
	}
	pair, e := tls.LoadX509KeyPair(cert, key)
	if e != nil {
		return pair, id, e
	}
	c, e := x509.ParseCertificate(pair.Certificate[0])
	if e != nil {
		return pair, id, e
	}
	if c.IsCA || !at.Before(c.NotAfter) {
		return pair, id, errors.New("invalid server leaf or expired")
	}
	opts := x509.VerifyOptions{DNSName: ip, CurrentTime: at, Intermediates: x509.NewCertPool(), KeyUsages: []x509.ExtKeyUsage{x509.ExtKeyUsageServerAuth}}
	// An explicit classroom anchor is limited to this preflight. No OS trust modifications.
	rootPath := filepath.Join(filepath.Dir(cert), "classroom-ca.crt")
	if data, err := os.ReadFile(rootPath); err == nil {
		opts.Roots = x509.NewCertPool()
		if !opts.Roots.AppendCertsFromPEM(data) {
			return pair, id, errors.New("invalid classroom CA")
		}
	} else if !os.IsNotExist(err) {
		return pair, id, err
	}
	for _, der := range pair.Certificate[1:] {
		intermediate, err := x509.ParseCertificate(der)
		if err != nil {
			return pair, id, err
		}
		opts.Intermediates.AddCert(intermediate)
	}
	chains, e := c.Verify(opts)
	if e != nil {
		return pair, id, e
	}
	chain := chains[0]
	until := c.NotAfter
	for _, node := range chain {
		if node.NotAfter.Before(until) {
			until = node.NotAfter
		}
	}
	spki := sha256.Sum256(c.RawSubjectPublicKeyInfo)
	id = identity{fmt.Sprintf("https://%s:%d", ip, port), digest(c.Raw), base64.StdEncoding.EncodeToString(spki[:]), digest(chain[len(chain)-1].Raw), until.UTC().Format(time.RFC3339)}
	return pair, id, nil
}

func verifyCert(ip, cert, key string) {
	_, _, e := inspectLAN(ip, 8797, cert, key, time.Now())
	check(e)
}

func checkPin(dir string, id identity, enroll bool) error {
	name := filepath.Join(dir, "P13-origin.json")
	data, e := json.MarshalIndent(id, "", "  ")
	if e != nil {
		return e
	}
	prev, e := os.ReadFile(name)
	if e == nil {
		if !bytes.Equal(prev, data) {
			return errors.New("LAN identity changed. Stop and verify with Plus/IT before explicit rotation (LAN.md)")
		}
		return nil
	}
	if !os.IsNotExist(e) {
		return e
	}
	if !enroll {
		return errors.New("unconfirmed identity. Run P13-LAN.bat and approve the current address first")
	}
	f, e := os.OpenFile(name, os.O_CREATE|os.O_EXCL|os.O_WRONLY, 0600)
	if e != nil {
		return e
	}
	_, e = f.Write(data)
	err := f.Close()
	if e != nil {
		return e
	}
	return err
}

func presentIP(ip string, addrs []net.Addr) bool {
	if !private(ip) {
		return false
	}
	for _, a := range addrs {
		x, _, e := net.ParseCIDR(a.String())
		if e == nil && x.String() == ip {
			return true
		}
	}
	return false
}

// Called only by the desktop launcher with a validated Private Wi-Fi adapter.
func selectedWifi(wifi, saved, folder string, port int) (string, string) {
	ips, e := net.InterfaceAddrs()
	check(e)
	if !presentIP(wifi, ips) {
		check(errors.New("Wi-Fi address unavailable. Reconnect to the classroom network"))
	}
	if saved == wifi {
		if _, e := os.Stat(filepath.Join(folder, "P13-origin.json")); e == nil {
			return saved, folder
		} else if !os.IsNotExist(e) {
			check(e)
		}
	}
	fmt.Println("New or unconfirmed network. Confirm this classroom Wi-Fi address by typing it:", wifi)
	return configure(port, wifi)
}
