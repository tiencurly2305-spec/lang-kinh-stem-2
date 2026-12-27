package main

import (
	"crypto/tls"
	"crypto/x509"
	"io"
	"log"
	"net"
	"net/http"
	"net/http/httptest"
	"os"
	"testing"
	"time"
)

func TestP13LAN(t *testing.T) {
	t.Chdir(t.TempDir())
	ip := "192.168.41.8"
	nic := []net.Addr{&net.IPNet{IP: net.ParseIP(ip), Mask: net.CIDRMask(24, 32)}}
	if !presentIP(ip, nic) || presentIP("192.168.41.9", nic) || presentIP("127.0.0.1", nic) || presentIP(ip, nil) {
		t.Fatal("stale adapter")
	}
	issue(ip)
	now := time.Now()
	pair, id, e := inspectLAN(ip, 8797, "lan.crt", "lan.key", now)
	if e != nil || id.Origin != "https://"+ip+":8797" || len(id.LeafSHA256DER) != 64 || len(id.SPKISHA256Base64) != 44 {
		t.Fatal("identity", e)
	}
	if checkPin(".", id, false) == nil || checkPin(".", id, true) != nil || checkPin(".", id, false) != nil {
		t.Fatal("pin enrollment")
	}
	other := id
	other.Origin += "0"
	if checkPin(".", other, true) == nil {
		t.Fatal("port drift")
	}
	other = id
	other.LeafSHA256DER = "stale"
	if checkPin(".", other, false) == nil || checkPin(".", id, false) != nil {
		t.Fatal("changed pin accepted or overwritten")
	}
	for _, c := range []struct {
		host string
		at   time.Time
	}{{ip, now.Add(8 * 24 * time.Hour)}, {ip, now.Add(-time.Hour)}, {"192.168.41.9", now}} {
		if _, _, e = inspectLAN(c.host, 8797, "lan.crt", "lan.key", c.at); e == nil {
			t.Fatal("invalid SAN/time accepted")
		}
	}
	svr := httptest.NewUnstartedServer(http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) { w.WriteHeader(204) }))
	svr.TLS = &tls.Config{Certificates: []tls.Certificate{pair}, MinVersion: tls.VersionTLS12}
	svr.Config.ErrorLog = log.New(io.Discard, "", 0)
	svr.StartTLS()
	defer svr.Close()
	send := func(name string, pool *x509.CertPool) bool {
		tr := &http.Transport{TLSClientConfig: &tls.Config{ServerName: name, RootCAs: pool, MinVersion: tls.VersionTLS12}}
		defer tr.CloseIdleConnections()
		c := http.Client{Transport: tr, Timeout: time.Second * 3}
		r, e := c.Get(svr.URL)
		if e != nil {
			return false
		}
		defer r.Body.Close()
		return r.StatusCode == 204
	}
	pool := x509.NewCertPool()
	pem, _ := os.ReadFile("classroom-ca.crt")
	if !pool.AppendCertsFromPEM(pem) || !send(ip, pool) || send("192.168.41.9", pool) || send(ip, x509.NewCertPool()) {
		t.Fatal("HTTPS trust gate")
	}
	first, _ := os.Getwd()
	second := t.TempDir()
	t.Chdir(second)
	issue(ip)
	t.Chdir(first)
	if _, _, e = inspectLAN(ip, 8797, second+"/lan.crt", "lan.key", now); e == nil {
		t.Fatal("wrong key")
	}
	if _, _, e = inspectLAN(ip, 8797, second+"/lan.crt", second+"/missing.key", now); e == nil {
		t.Fatal("missing key")
	}
	if e = os.WriteFile(second+"/classroom-ca.crt", pem, 0600); e != nil {
		t.Fatal(e)
	}
	if _, _, e = inspectLAN(ip, 8797, second+"/lan.crt", second+"/lan.key", now); e == nil {
		t.Fatal("wrong CA")
	}
}
