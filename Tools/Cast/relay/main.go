// P09 is a standalone local relay. No AURA, audio, recording, STUN service or TURN.
package main

import (
	"bytes"
	"context"
	"crypto/rand"
	"crypto/tls"
	"encoding/base64"
	"encoding/json"
	"flag"
	"fmt"
	"image/jpeg"
	"io"
	"log"
	"math/big"
	"net"
	"net/http"
	"os"
	"os/exec"
	"os/signal"
	"path/filepath"
	"runtime"
	"strconv"
	"sync"
	"time"

	"github.com/pion/ice/v4"
	"github.com/pion/webrtc/v4"
	"github.com/skip2/go-qrcode"
	"stem.local/p09/viewer"
)

type obj map[string]any
type grant struct {
    sample *receiverSample
    reported time.Time
    peerIP string
	role string
	seen time.Time
	peer *peer
}
type room struct {
	expires, inviteEnd, sourceEnd, last, lastPLI time.Time
	invite, code, pair, mode, kind               string
	grants                                       map[string]*grant
	source                                       *grant
	codec                                        webrtc.RTPCodecCapability
	ssrc                                         uint32
	epoch, seq                                   uint64
	img                                          []byte
	frameReady                                   chan struct{}
	inviteSlots                                  int
}
type tries struct {
	since time.Time
	n     int
}
type hub struct {
 unified *unifiedDesktop
	mux map[bool]ice.TCPMux
	sync.Mutex
	admin, base, lanIP string
	active             *room
	max                int
	failures           map[string]tries
}

func key() string {
	b := make([]byte, 24)
	if _, e := rand.Read(b); e != nil {
		panic(e)
	}
	return base64.RawURLEncoding.EncodeToString(b)
}
func digits() string {
	x, e := rand.Int(rand.Reader, big.NewInt(100000000))
	if e != nil {
		panic(e)
	}
	return fmt.Sprintf("%08d", x)
}
func (r *room) add(role string) string {
	t := key()
	g := &grant{role: role, seen: time.Now()}
	r.grants[t] = g
	if role == "source" {
		r.source = g
	}
	return t
}
func (r *room) count() int {
	n := 0
	for _, g := range r.grants {
		if g.role == "viewer" {
			n++
		}
	}
	return n
}
func (h *hub) stop() {
 if h.unified!=nil {h.unified.reset()}
	if h.active == nil {
		return
	}
	for _, g := range h.active.grants {
		g.peer.close()
	}
	h.active.wakeReaders()
	h.active.img = nil
	h.active = nil
}
func (h *hub) sweep(now time.Time) {
	r := h.active
	if r != nil {
		if !now.Before(r.expires) || (r.source != nil && now.Sub(r.source.seen) > 25*time.Second) {
			h.stop()
			return
		}
		if r.img != nil && now.Sub(r.last) > 300*time.Millisecond {
			r.img = nil
		}
		for t, g := range r.grants {
			if g.role == "host" && now.Sub(g.seen) > 30*time.Second {
				h.stop()
				return
			}
			if g.role == "viewer" && now.Sub(g.seen) > 23*time.Second {
				g.peer.close()
				r.wakeReaders()
				delete(r.grants, t)
			}
		}
	}
	for ip, a := range h.failures {
		if now.Sub(a.since) > time.Minute {
			delete(h.failures, ip)
		}
	}
}
func (h *hub) handler(local bool, host string) http.Handler {
	scheme := "https"
	if local {
		scheme = "http"
	}
	return http.HandlerFunc(func(w http.ResponseWriter, q *http.Request) {
		w.Header().Set("Cache-Control", "no-store")
		w.Header().Set("Content-Security-Policy", "default-src 'self'; img-src 'self' blob: data:; media-src 'self' blob:; connect-src 'self'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'")
		w.Header().Set("X-Content-Type-Options", "nosniff")
		w.Header().Set("Referrer-Policy", "no-referrer")
		w.Header().Set("Permissions-Policy", "camera=(), microphone=(), geolocation=()")
		ip, _, _ := net.SplitHostPort(q.RemoteAddr)
		addr := net.ParseIP(ip)
		origin := q.Header.Get("Origin")
		deny := func(code int) { http.Error(w, "P09", code) }
		if q.Host != host || (origin != "" && origin != scheme+"://"+host) || (!addr.IsLoopback() && (local || !addr.IsPrivate())) {
			deny(403)
			return
		}
		if !local && h.unified != nil && (h.unified.hotspotIndex > 0 || h.unified.network != nil) && !h.unified.nearby(ip) {
            deny(403)
            return
        }
        path := q.URL.Path
		if q.Method == "GET" {
			switch path {
			case "/", "/app.js", "/scene.js", "/style.css":
				if path == "/" {
					path = "/index.html"
				}
				data, e := viewer.Files.ReadFile(path[1:])
				if e != nil {
					deny(404)
					return
				}
				w.Header().Set("Content-Type", map[string]string{"/index.html": "text/html; charset=utf-8", "/style.css": "text/css; charset=utf-8", "/app.js": "text/javascript; charset=utf-8", "/scene.js": "text/javascript; charset=utf-8"}[path])
				if path == "/app.js" {
					data = viewer.App
 if h.unified!=nil && local { if ui,e:=viewer.Files.ReadFile("desktop.js");e==nil {data=append(append([]byte("globalThis.STEM_DESKTOP=true;\n"),data...),append([]byte("\n"),ui...)...)} }
				}
				w.Write(data)
				return
			}
			deny(404)
			return
		}
		if q.Method != "POST" || q.Header.Get("X-P09") != "1" {
			deny(403)
			return
		}
		token := q.Header.Get("X-Cast")
		capBytes := int64(4096)
		if path == "/rtc" {
			capBytes = 96 << 10
		}
		if path == "/frame" {
			// Reject before allocating/reading JPEGs. Re-check the grant below
			// after the body arrives in case of withdrawal or session change.
			if code := h.uploadPermission(token, ip, local, q.TLS != nil); code != 0 {
				deny(code)
				return
			}
			capBytes = 2 << 20
		}
		if q.ContentLength > capBytes {
			deny(http.StatusRequestEntityTooLarge)
			return
		}
		var raw []byte
		var e error
		if path == "/frame" && q.ContentLength > 0 {
			// One allocation for known-length uploads. The published buffer stays
			// immutable while any of the four HTTP responses are still writing.
			raw = make([]byte, int(q.ContentLength))
			_, e = io.ReadFull(q.Body, raw)
		} else {
			raw, e = io.ReadAll(http.MaxBytesReader(w, q.Body, capBytes))
		}
		if e != nil {
			deny(413)
			return
		}
		var x struct {
			Kind, Mode, Code, SDP string
            Receiver *receiverSample
			Minutes               int
		}
		if path != "/frame" && len(raw) != 0 && json.Unmarshal(raw, &x) != nil {
			deny(400)
			return
		}
		reply := func(v obj) { w.Header().Set("Content-Type", "application/json"); json.NewEncoder(w).Encode(v) }
		h.Lock()
		locked := true
		defer func() {
			if locked {
				h.Unlock()
			}
		}()
		now := time.Now()
		h.sweep(now)
		admin := local && token == h.admin && token != ""
		if r := h.active; r != nil {
			if g := r.grants[token]; g != nil && !g.allowedFrom(ip, local, q.TLS != nil) {
				deny(403)
				return
			}
		}
 if h.unified!=nil && len(path)>9 && path[:9]=="/desktop/" {h.unified.handle(h,local,admin,token,path,raw,w,q,now);return}
		if path == "/new" {
			if !admin {
				deny(403)
				return
			}
			if (x.Kind != "sim" && x.Kind != "unity") || (x.Mode != "rtc" && x.Mode != "jpeg") {
				deny(400)
				return
			}
			if x.Minutes < 1 || x.Minutes > 90 {
				x.Minutes = 45
			}
			// A disconnected client may have been waiting for the hub lock.
			// If cancellation is observable, do not replace an active room.
			if q.Context().Err() != nil {
				deny(http.StatusRequestTimeout)
				return
			}
			h.stop()
			r := &room{expires: now.Add(time.Duration(x.Minutes) * time.Minute), kind: x.Kind, mode: x.Mode, grants: map[string]*grant{}, sourceEnd: now.Add(120 * time.Second)}
			h.active = r
            if h.unified!=nil { h.unified.challenge=key() }
			pub := ""
			if r.kind == "sim" {
				pub = r.add("source")
                if h.unified!=nil{h.unified.castSince=now}
			} else {
				if h.unified==nil||h.unified.pin==""{r.pair=digits()}
			}
			reply(obj{"watch": r.add("host"), "source": pub, "pair": r.pair, "url": h.base, "lan": h.lanIP != ""})
			return
		}
		r := h.active
		if r == nil {
			deny(410)
			return
		}
		// Room-bound host grants prevent old laptop tabs from mutating a
		// replacement room. The relay administrator remains loopback-only.
		g := r.grants[token]
		localHost := local && g != nil && g.role == "host"
		if path == "/invite" || path == "/pair-code" {
			if !admin && !localHost {
				deny(403)
				return
			}
			if h.unified!=nil&&h.unified.pin!=""&&(path=="/pair-code"||r.source==nil){deny(403);return}
            if path == "/pair-code" {
 if h.unified!=nil {h.unified.pending=nil;h.unified.legacy=false}
				if r.source != nil || r.kind != "unity" {
					deny(409)
					return
				}
				r.pair = digits()
				for r.pair == r.code {
					r.pair = digits()
				}
				r.sourceEnd = now.Add(120 * time.Second)
				reply(obj{"pair": r.pair})
				return
			}
			r.inviteSlots = h.max - r.count()
			r.invite = key()
			r.code = digits()
			for r.code == r.pair {
				r.code = digits()
			}
			r.inviteEnd = now.Add(120 * time.Second)
			url := h.base + "/#v=" + r.invite
			pin := r.code
			h.Unlock()
			locked = false
			pic, e := qrcode.Encode(url, qrcode.Medium, 384)
			if e != nil {
				deny(500)
				return
			}
			reply(obj{"url": url, "base": h.base, "code": pin, "qr": "data:image/png;base64," + base64.StdEncoding.EncodeToString(pic), "seconds": 120})
			return
		}
		if path == "/join" || path == "/pair" {
			a := h.failures[ip]
			if a.n >= 10 {
				deny(429)
				return
			}
			bad := func() {
				if a.n == 0 {
					a.since = now
				}
				a.n++
				h.failures[ip] = a
				deny(403)
			}
			if path == "/pair" {
 if h.unified!=nil && !h.unified.legacy {deny(403);return}
				if r.source != nil || r.pair == "" || x.Code != r.pair || !now.Before(r.sourceEnd) {
					bad()
					return
				}
				r.pair = ""
 if h.unified!=nil {h.unified.legacy=false;h.unified.castSince=now}
				reply(obj{"token": r.add("source"), "mode": r.mode})
				return
			}
			if !now.Before(r.inviteEnd) {
				deny(410)
				return
			}
			if x.Code == "" || (x.Code != r.invite && x.Code != r.code) {
				bad()
				return
			}
			if r.count() >= h.max {
				deny(409)
				return
			}
			// A filled QR cannot be reused when one of its viewers leaves.
			if h.unified != nil && r.inviteSlots <= 0 {
				deny(410)
				return
			}
			if !local && q.TLS == nil {
				deny(403)
				return
			}
			view := r.add("viewer")
			if h.unified != nil {
				r.inviteSlots--
				if !local {
					r.grants[view].peerIP = ip
				}
			}
            reply(obj{"token":view,"viewer":digest([]byte(view))[:6]})
			return
		}
		if path == "/stop" && (admin || localHost || g != nil && g.role == "source") {
			h.stop()
			reply(obj{"ended": true})
			return
		}
		if g == nil || path == "/stop" {
			deny(403)
			return
		}
		if path == "/status" {
			h.received(g, now)
		}
		switch path {
		case "/leave":
			if g.role == "source" || localHost {
				h.stop()
			} else {
				g.peer.close()
				r.wakeReaders()
				delete(r.grants, token)
			}
			reply(obj{})
			return
		case "/status":
            if g.role=="viewer"&&x.Receiver.valid(){g.sample=x.Receiver;g.reported=now}
			live := now.Sub(r.last) < 1800*time.Millisecond
			codec := r.codec.MimeType
			if r.mode == "jpeg" {
				codec = "JPEG"
			}
			reply(obj{"live": live, "mode": r.mode, "kind": r.kind, "paired": r.source != nil, "codec": codec, "epoch": r.epoch, "seq": r.seq, "count": r.count(), "left": int(r.expires.Sub(now).Seconds())})
			return
		case "/rtc":
			if r.mode != "rtc" || x.SDP == "" {
				deny(409)
				return
			}
			if g.role != "source" && r.codec.MimeType == "" {
				deny(425)
				return
			}
			g.peer.close()
			p, err := h.prepare(r, g, local)
			if err != nil {
				deny(422)
				return
			}
			g.peer = p
			h.received(g, now)
			h.Unlock()
			locked = false
			sdp, err := p.answer(x.SDP, g.role == "source")
			if err != nil {
				p.close()
				deny(422)
				return
			}
			reply(obj{"sdp": sdp})
			return
		case "/frame":
			if r.mode != "jpeg" || g.role != "source" {
				deny(403)
				return
			}
			seq, err := strconv.ParseUint(q.Header.Get("X-Seq"), 10, 64)
			if err != nil || seq <= r.seq {
				deny(409)
				return
			}
			cfg, err := jpeg.DecodeConfig(bytes.NewReader(raw))
			if err != nil || !bytes.HasSuffix(raw, []byte{0xff, 0xd9}) || cfg.Width > 2560 || cfg.Height > 1440 || cfg.Width*9 != cfg.Height*16 {
				deny(422)
				return
			}
			if q.Context().Err() != nil {
				deny(http.StatusRequestTimeout)
				return
			}
			h.received(g, now)
			r.img = raw
			r.wakeReaders()
			r.seq = seq
			r.last = now
			reply(obj{})
			return
		case "/latest":
			if r.mode != "jpeg" || g.role == "source" {
				deny(403)
				return
			}
			h.received(g, now)
			previous := q.Header.Get("X-Seq")
			if q.Header.Get("X-Frame-Wait") == "1" && !r.hasNewFrame(previous, now) {
				if code := h.awaitJPEG(q, r, token, g); code != 0 {
					deny(code)
					return
				}
				now = time.Now()
			}
			if !r.hasNewFrame(previous, now) {
				w.WriteHeader(204)
				return
			}
			data := r.img
			w.Header().Set("X-Seq", strconv.FormatUint(r.seq, 10))
			w.Header().Set("Content-Type", "image/jpeg")
			h.Unlock()
			locked = false
			w.Write(data)
			return
		}
		deny(404)
	})
}

func main() {
	port := flag.Int("port", 8796, "loopback control port")
	lan := flag.String("lan", "", "private IPv4 on this laptop")
	lp := flag.Int("https", 8797, "LAN TLS port")
	cert := flag.String("cert", "lan.crt", "trusted LAN certificate")
	priv := flag.String("key", "lan.key", "LAN key file")
	initLAN := flag.String("init-lan", "", "create classroom CA and short-lived certificate for a private IPv4")
	open := flag.Bool("open", false, "open control page on this laptop")
	limit := flag.Int("viewers", 3, "maximum additional viewers (1-12)")
	setup := flag.Bool("setup", false, "configure this laptop for private classroom Wi-Fi")
	desktop := flag.String("desktop", "", "read launcher settings and local Wi-Fi selection")
	wifi := flag.String("wifi", "", "confirmed Private Wi-Fi adapter IPv4 for P13 desktop")
	unified := flag.Bool("unified",false,"unified desktop control")
 flag.Parse()
 exe,e:=os.Executable();check(e)
 root:=filepath.Dir(exe)
 if len(os.Args)==1 && runtime.GOOS=="windows" && filepath.Base(exe)=="LangKinh-STEM-Desktop.exe" { *unified=true;*desktop=filepath.Join(root,"windows","settings.json");*open=true }
	if *unified && *lan!="" && *desktop=="" {log.Fatal("Cần cấu hình LAN đã xác minh.")}
	if *setup {
		if *desktop != "" {
			*lp = loadSettings(*desktop).HTTPS
		}
		configure(*lp, "")
		return
	}
	var chosenHotspot hotspotAdapter
	if *desktop != "" {
		cfg := loadSettings(*desktop)
		*port, *lp, *limit = cfg.Port, cfg.HTTPS, cfg.Viewers
        if *unified && *lp != 8797 {
            log.Fatal("Trình chiếu tự tìm kính cần wifiPort 8797. Sửa windows/settings.json rồi mở lại Desktop.")
        }
		var ip, folder string
        if *unified && *wifi=="" {ip,folder=autoDesktop(*lp)} else {ip,folder=classroom(false)}
		if *wifi != "" {
			ip, folder = selectedWifi(*wifi, ip, folder, cfg.HTTPS)
		}
		if *unified && ip!="" {
            ok, hotspot:=verifiedDesktopLAN(ip,folder)
            if !ok { fmt.Println("Private Wi-Fi/hotspot not verified; loopback only. Reconnect or configure LAN."); ip="";folder="" } else { chosenHotspot=hotspot }
        } else if ip!="" {
            // A legacy P09 server cannot enforce the explicit hotspot scope.
            data,err:=os.ReadFile(filepath.Join(filepath.Dir(folder),"wifi.txt"))
            if err==nil {
                _,hotspot,err:=decodeDesktopSelection(string(bytes.TrimSpace(data)))
                check(err)
                if hotspot!=nil { log.Fatal("Use LangKinh-STEM-Desktop.exe unified mode for this hotspot") }
            }
        }
		if ip != "" {
			ips, e := net.InterfaceAddrs()
			check(e)
			if !presentIP(ip, ips) {
				log.Fatal("Stale LAN address. Run Cau-Hinh-WiFi.bat.")
			}
		}
		*lan = ip
		if ip != "" {
			*cert = filepath.Join(folder, "lan.crt")
			*priv = filepath.Join(folder, "lan.key")
		}
	}
	if *initLAN != "" {
		issue(*initLAN)
		return
	}
	if *limit < 1 || *limit > 12 {
		log.Fatal("viewers must be 1..12")
	}
	local := net.JoinHostPort("127.0.0.1", strconv.Itoa(*port))
	h := &hub{admin: key(), base: "http://" + local, lanIP: *lan, max: *limit, failures: map[string]tries{}}
	h.mux = make(map[bool]ice.TCPMux)
	for localOnly, ip := range map[bool]string{true: "127.0.0.1", false: *lan} {
		if ip == "" || (!localOnly && !private(ip)) {
			continue
		}
		tc, e := net.Listen("tcp4", net.JoinHostPort(ip, "0"))
		check(e)
		h.mux[localOnly] = ice.NewTCPMuxDefault(ice.TCPMuxParams{Listener: tc, FirstStunBindTimeout: 5 * time.Second, WriteBufferSize: 0})
		defer h.mux[localOnly].Close()
	}
	ctx, cancel := signal.NotifyContext(context.Background(), os.Interrupt)
	defer cancel()
 if *unified { h.unified=&unifiedDesktop{root:root,ip:*lan,cert:*cert,privateKey:*priv,cancel:cancel,hotspotIndex:chosenHotspot.Index};h.max=3 }
	var serverPair tls.Certificate
	start := func(address string, local bool) *http.Server {
		l, err := net.Listen("tcp4", address)
		if err != nil {
			log.Fatal(err)
		}
		s := &http.Server{Handler: h.handler(local, address), ReadHeaderTimeout: 4 * time.Second, ReadTimeout: 6 * time.Second, WriteTimeout: 8 * time.Second, IdleTimeout: 30 * time.Second, MaxHeaderBytes: 8192, TLSConfig: &tls.Config{MinVersion: tls.VersionTLS12}, ErrorLog: log.New(io.Discard, "", 0)}
		go func() {
			var e error
			if local {
				e = s.Serve(l)
			} else {
				s.TLSConfig.Certificates = []tls.Certificate{serverPair}
				e = s.ServeTLS(l, "", "")
			}
			if e != nil && e != http.ErrServerClosed {
				log.Fatal(e)
			}
		}()
		return s
	}
	if *lan != "" {
		if !private(*lan) {
			log.Fatal("Use the private Wi-Fi IPv4 of this laptop")
		}
		pair, id, e := inspectLAN(*lan, *lp, *cert, *priv, time.Now())
		check(e)
		if *desktop != "" {
			check(checkPin(filepath.Dir(*cert), id, false))
			fmt.Println("Verified local identity. Match Plus and device trust before pairing. Expires UTC:", id.ExpiresUTC)
		}
		serverPair = pair
        if u:=h.unified;u!=nil && *lp==8797 && *desktop!="" {
            u.network=subnet(*lan)
            if u.network==nil {log.Fatal("Không xác định được mạng con đã chọn. Dừng LAN.")}
            u.pin=digest(pair.Certificate[0])
            if chosenHotspot.Index>0 {
                // Use the exact verified /24, not an ambiguous interface address.
                u.network=hotspotNetwork(chosenHotspot)
                conn,err:=listenHotspotDiscovery(chosenHotspot.Index)
                check(err) // Never fall back to unrestricted discovery.
                go h.discover(ctx,conn)
            } else if u.network!=nil {
                conn,err:=net.ListenUDP("udp4",&net.UDPAddr{Port:8798})
                check(err)
                go h.discover(ctx,conn)
            }
        }
		address := net.JoinHostPort(*lan, strconv.Itoa(*lp))
		h.base = "https://" + address
		defer start(address, false).Close()
		fmt.Println("Wi-Fi:", h.base)
	} else {
		fmt.Println("Loopback only. For Wi-Fi see LAN.md.")
	}
	defer start(local, true).Close()
	url := "http://" + local + "/#admin=" + h.admin
	if *open && runtime.GOOS == "windows" {
		if exec.Command("rundll32.exe", "url.dll,FileProtocolHandler", url).Start() != nil {
			log.Fatal("Cannot launch browser")
		}
	} else {
		// Never send the control grant to stdout or logs.
		if path := os.Getenv("P09_CONTROL_FILE"); path != "" {
			f, e := os.OpenFile(path, os.O_WRONLY|os.O_CREATE|os.O_EXCL, 0600)
			if e != nil {
				log.Fatal(e)
			}
			fmt.Fprintln(f, url)
			f.Close()
			defer os.Remove(path)
		} else {
			log.Fatal("Use P09_CONTROL_FILE in a private directory or -open on Windows")
		}
	}
	fmt.Println("P09 ready. Ctrl+C to stop.")
	tick := time.NewTicker(time.Second)
	defer tick.Stop()
    // Revalidate hotspot identity/role periodically; an adapter disappearing
    // or becoming Public must not leave a stale LAN session or discovery route.
    var networkCheck <-chan time.Time
    if *unified && *desktop!="" && *lan!="" {
        guard:=time.NewTicker(6*time.Second)
        defer guard.Stop()
        networkCheck=guard.C
    }
    for {
		select {
		case <-ctx.Done():
			h.Lock()
			h.stop()
			h.Unlock()
			return
		case <-networkCheck:
            if chosenHotspot.Index==0 {
                if !verifiedDesktopWifi(*lan) {fmt.Println("Mạng đã thay đổi. Mở lại Desktop và xác nhận phiên mới.");h.Lock();h.stop();h.Unlock();return}
                continue
            }
            current,ok:=selectHotspot(chosenHotspot.IP,hotspotAdapters(),&chosenHotspot)
            if !ok || current.Index!=chosenHotspot.Index {
                fmt.Println("Hotspot không còn xác minh được; dừng lớp học. Cấu hình lại LAN, mở lại Desktop và xác nhận phiên mới.")
                h.Lock()
                h.stop()
                h.Unlock()
                return
            }
        case now := <-tick.C:
            if chosenHotspot.Index>0 && !liveHotspotAddress(chosenHotspot) {
                fmt.Println("Địa chỉ hotspot đã thay đổi. Mở lại Desktop và xác nhận phiên mới.")
                h.Lock();h.stop();h.Unlock();return
            }
			h.Lock()
			h.sweep(now)
			h.Unlock()
		}
	}
}
