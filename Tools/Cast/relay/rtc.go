package main

import (
	"errors"
	"github.com/pion/ice/v4"
	"github.com/pion/rtcp"
	"github.com/pion/rtp"
	"github.com/pion/webrtc/v4"
	"net"
	"strings"
	"sync"
	"time"
)

type frame struct {
	at      time.Time
	packets []*rtp.Packet
}
type peer struct {
	pc    *webrtc.PeerConnection
	track *webrtc.TrackLocalStaticRTP
	queue chan frame
	done  chan struct{}
	once  sync.Once
}

func (p *peer) close() {
	if p == nil {
		return
	}
	p.once.Do(func() { close(p.done); go p.pc.Close() })
}

// At most one frame in service and one waiting. A slow subscriber never blocks ingress.
func (p *peer) put(f frame) bool {
	select {
	case p.queue <- f:
		return false
	default:
	}
	dropped := false
	select {
	case <-p.queue:
		dropped = true
	default:
	}
	select {
	case p.queue <- f:
	default:
	}
	return dropped
}
func (h *hub) ask(r *room) {
	h.Lock()
	if h.active != r || r.source == nil || r.source.peer == nil || time.Since(r.lastPLI) < 200*time.Millisecond {
		h.Unlock()
		return
	}
	pc := r.source.peer.pc
	id := r.ssrc
	r.lastPLI = time.Now()
	h.Unlock()
	_ = pc.WriteRTCP([]rtcp.Packet{&rtcp.PictureLossIndication{MediaSSRC: id}})
}
func (h *hub) prepare(r *room, g *grant, local bool) (*peer, error) {
	var s webrtc.SettingEngine
	s.SetNetworkTypes([]webrtc.NetworkType{webrtc.NetworkTypeUDP4, webrtc.NetworkTypeTCP4})
	s.SetICETCPMux(h.mux[local])
	s.SetIncludeLoopbackCandidate(local)
	lan := h.lanIP
	s.SetIPFilter(func(ip net.IP) bool { return (local && ip.IsLoopback()) || (!local && ip.String() == lan) })
	s.SetRemoteIPFilter(func(ip net.IP) bool { return (local && ip.IsLoopback()) || ip.IsPrivate() })
	s.SetICEMulticastDNSMode(ice.MulticastDNSModeDisabled)
	s.SetICETimeouts(3*time.Second, 8*time.Second, time.Second)
	if e := s.SetEphemeralUDPPortRange(49000, 49100); e != nil {
		return nil, e
	}
	m := &webrtc.MediaEngine{}
	if g.role == "source" {
		if e := m.RegisterDefaultCodecs(); e != nil {
			return nil, e
		}
	} else {
		if e := m.RegisterCodec(webrtc.RTPCodecParameters{RTPCodecCapability: r.codec, PayloadType: 104}, webrtc.RTPCodecTypeVideo); e != nil {
			return nil, e
		}
	}
	pc, e := webrtc.NewAPI(webrtc.WithSettingEngine(s), webrtc.WithMediaEngine(m)).NewPeerConnection(webrtc.Configuration{})
	if e != nil {
		return nil, e
	}
	p := &peer{pc: pc, queue: make(chan frame, 1), done: make(chan struct{})}
	if g.role == "source" {
		pc.OnTrack(func(t *webrtc.TrackRemote, _ *webrtc.RTPReceiver) { h.read(r, g, p, t) })
	} else {
		p.track, e = webrtc.NewTrackLocalStaticRTP(r.codec, "lesson", "stem")
		if e != nil {
			p.close()
			return nil, e
		}
		sender, e := pc.AddTrack(p.track)
		if e != nil {
			p.close()
			return nil, e
		}
		go func() {
			for {
				pkts, _, e := sender.ReadRTCP()
				if e != nil {
					return
				}
				for _, pkt := range pkts {
					switch pkt.(type) {
					case *rtcp.PictureLossIndication, *rtcp.FullIntraRequest:
						h.ask(r)
					}
				}
			}
		}()
		pc.OnConnectionStateChange(func(state webrtc.PeerConnectionState) {
			if state == webrtc.PeerConnectionStateConnected {
				h.ask(r)
			}
		})
		go func() {
			// Each egress has its own continuous sequence space. Do not mutate shared packets.
			var seq uint16
			var first = true
			for {
				select {
				case <-p.done:
					return
				case f := <-p.queue:
					if time.Since(f.at) > 180*time.Millisecond {
						continue
					}
					began := time.Now()
					for index, pkt := range f.packets {
						if !waitBatch(began, index, len(f.packets), p.done) {
							return
						}
						select {
						case <-p.done:
							return
						default:
						}
						if first {
							seq = pkt.SequenceNumber
							first = false
						}
						outgoing := *pkt
						outgoing.SequenceNumber = seq
						seq++
						if p.track.WriteRTP(&outgoing) != nil {
							break
						}
					}
				}
			}
		}()
	}
	return p, nil
}
func (h *hub) read(r *room, g *grant, p *peer, t *webrtc.TrackRemote) {
	c := t.Codec().RTPCodecCapability
	if t.Kind() != webrtc.RTPCodecTypeVideo || (!strings.EqualFold(c.MimeType, "video/H264") && !strings.EqualFold(c.MimeType, "video/VP8")) {
		p.close()
		return
	}
	h.Lock()
	if h.active != r || g.peer != p {
		h.Unlock()
		return
	}
	r.codec = c
	r.epoch++
	r.last = time.Time{}
	r.ssrc = uint32(t.SSRC())
	for _, v := range r.grants {
		if v != g {
			v.peer.close()
			v.peer = nil
		}
	}
	h.Unlock()
	// A late EOF from a replaced publisher must not tear down the new stream.
	defer h.endTrack(r, g, p, uint32(t.SSRC()))
	var a []*rtp.Packet
	var seen, broken bool
	var next uint16
	var lastRecovery time.Time
	for {
		pkt, _, e := t.ReadRTP()
		if e != nil {
			return
		}
		// Do not splice damaged video after a gap when remapping egress sequence numbers.
		// Prefer a fresh keyframe over queuing reordered data on the XR path.
		if seen && pkt.SequenceNumber != next {
			if int16(pkt.SequenceNumber-next) < 0 {
				continue
			}
			broken = true
			a = nil
			h.ask(r)
		}
		seen = true
		next = pkt.SequenceNumber + 1
		if broken {
			if pkt.Marker {
				broken = false
			}
			continue
		}
		// Chrome bandwidth probes can contain runs of pure padding without markers.
		// Do not turn them into a missing range on the next video frame.
		if len(pkt.Payload) == 0 {
			continue
		}
		pkt.Header.Extension = false
		pkt.Header.Extensions = nil
		pkt.Header.ExtensionProfile = 0
		if len(a) > 0 && a[0].Timestamp != pkt.Timestamp {
			a = nil
		}
		if len(a) >= 2048 {
			p.close()
			return
		}
		a = append(a, pkt)
		if !pkt.Marker {
			continue
		}
		h.Lock()
		now := time.Now()
		if h.active != r || g.peer != p || !now.Before(r.expires) || r.ssrc != uint32(t.SSRC()) {
			h.Unlock()
			return
		}
		g.seen = now
		r.last = now
		r.seq++
		dropped := false
		for _, v := range r.grants {
			if v != g && v.peer != nil {
				if v.peer.put(frame{now, a}) {
					dropped = true
				}
			}
		}
		h.Unlock()
		if dropped && now.Sub(lastRecovery) > 2*time.Second {
			lastRecovery = now
			h.ask(r)
		}
		a = nil
	}
}
func (h *hub) endTrack(r *room, g *grant, p *peer, ssrc uint32) {
	h.Lock()
	defer h.Unlock()
	if h.active != r || g.peer != p || r.ssrc != ssrc {
		return
	}
	r.last = time.Time{}
	r.codec = webrtc.RTPCodecCapability{}
	r.ssrc = 0
	for _, v := range r.grants {
		if v != g {
			v.peer.close()
			v.peer = nil
		}
	}
}
func (p *peer) answer(sdp string, source bool) (string, error) {
	invalid := errors.New("video offer required")
	if strings.Count(sdp, "\nm=") != 1 || !strings.Contains(sdp, "m=video ") || strings.Contains(sdp, "a=simulcast:") {
		return "", invalid
	}
	if !source && !strings.Contains(sdp, "a=recvonly") {
		return "", invalid
	}
	if source && !strings.Contains(sdp, "a=sendonly") && !strings.Contains(sdp, "a=sendrecv") {
		return "", invalid
	}
	if err := p.pc.SetRemoteDescription(webrtc.SessionDescription{Type: webrtc.SDPTypeOffer, SDP: sdp}); err != nil {
		return "", err
	}
	ans, err := p.pc.CreateAnswer(nil)
	if err != nil {
		return "", err
	}
	done := webrtc.GatheringCompletePromise(p.pc)
	if err = p.pc.SetLocalDescription(ans); err != nil {
		return "", err
	}
	select {
	case <-done:
	case <-p.done:
		return "", invalid
	case <-time.After(4 * time.Second):
		return "", invalid
	}
	d := p.pc.LocalDescription()
	if d == nil || strings.Contains(d.SDP, "m=video 0 ") || strings.Contains(d.SDP, "a=inactive") {
		return "", invalid
	}
	return d.SDP, nil
}
