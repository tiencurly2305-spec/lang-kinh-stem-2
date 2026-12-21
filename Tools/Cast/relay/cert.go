package main

import (
	"crypto/ecdsa"
	"crypto/elliptic"
	"crypto/rand"
	"crypto/sha256"
	"crypto/tls"
	"crypto/x509"
	"crypto/x509/pkix"
	"encoding/pem"
	"fmt"
	"log"
	"math/big"
	"net"
	"os"
	"time"
)

func private(ip string) bool {
	a := net.ParseIP(ip)
	return a != nil && a.To4() != nil && a.IsPrivate() && a.String() == ip
}
func check(e error) {
	if e != nil {
		log.Fatal(e)
	}
}
func store(name, t string, b []byte) {
	f, e := os.OpenFile(name, os.O_CREATE|os.O_EXCL|os.O_WRONLY, 0600)
	check(e)
	defer f.Close()
	check(pem.Encode(f, &pem.Block{Type: t, Bytes: b}))
}
func issue(ip string) {
	if !private(ip) {
		log.Fatal("Choose a private LAN IPv4")
	}
	for _, n := range []string{"lan.crt", "lan.key", "classroom-ca.crt"} {
		if _, e := os.Stat(n); !os.IsNotExist(e) {
			log.Fatal("Archive prior credentials before renewal")
		}
	}
	gen := func() *ecdsa.PrivateKey { k, e := ecdsa.GenerateKey(elliptic.P256(), rand.Reader); check(e); return k }
	num := func() *big.Int {
		v, e := rand.Int(rand.Reader, new(big.Int).Lsh(big.NewInt(1), 126))
		check(e)
		return v
	}
	signer, k := gen(), gen()
	now := time.Now()
	ca := &x509.Certificate{SerialNumber: num(), Subject: pkix.Name{CommonName: "STEM P09 temporary classroom"}, NotBefore: now.Add(-time.Minute), NotAfter: now.Add(7 * 24 * time.Hour), IsCA: true, BasicConstraintsValid: true, MaxPathLenZero: true, KeyUsage: x509.KeyUsageCertSign}
	root, e := x509.CreateCertificate(rand.Reader, ca, ca, &signer.PublicKey, signer)
	check(e)
	leaf := &x509.Certificate{SerialNumber: num(), Subject: pkix.Name{CommonName: ip}, NotBefore: ca.NotBefore, NotAfter: ca.NotAfter, IPAddresses: []net.IP{net.ParseIP(ip)}, KeyUsage: x509.KeyUsageDigitalSignature, ExtKeyUsage: []x509.ExtKeyUsage{x509.ExtKeyUsageServerAuth}}
	cert, e := x509.CreateCertificate(rand.Reader, leaf, ca, &k.PublicKey, signer)
	check(e)
	b, e := x509.MarshalPKCS8PrivateKey(k)
	check(e)
	store("lan.key", "PRIVATE KEY", b)
	store("lan.crt", "CERTIFICATE", cert)
	store("classroom-ca.crt", "CERTIFICATE", root)
	fmt.Printf("CA SHA256 (DER): %X\nLeaf SHA256 (DER): %X\n", sha256.Sum256(root), sha256.Sum256(cert))
}
func verifyCert(ip, cert, key string) {
	pair, e := tls.LoadX509KeyPair(cert, key)
	check(e)
	c, e := x509.ParseCertificate(pair.Certificate[0])
	check(e)
	check(c.VerifyHostname(ip))
	if time.Now().Before(c.NotBefore) || !time.Now().Before(c.NotAfter) {
		log.Fatal("LAN certificate not current")
	}
}
