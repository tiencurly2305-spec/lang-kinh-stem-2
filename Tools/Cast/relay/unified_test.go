package main

import (
 "bytes"
 "context"
 "crypto/tls"
 "crypto/x509"
 "encoding/pem"
 "image"
 "image/jpeg"
 "io"
 "net"
 "net/http"
 "net/http/httptest"
 "os"
 "path/filepath"
 "strings"
 "sync"
 "testing"
 "time"
)

func TestDesktopPairApproval(t *testing.T){
 h:=lab();h.unified=&unifiedDesktop{}
 a:=h.do(t,200,"/new",h.admin,obj{"kind":"unity","mode":"jpeg"});host:=a["watch"].(string)
 h.do(t,403,"/pair","",obj{"code":a["pair"]})
 h.do(t,403,"/desktop/request","",obj{"code":"wrong"})
 p:=h.do(t,200,"/desktop/request","",obj{"code":a["pair"],"aura":true})["request"].(string)
 if h.active.source!=nil{t.Fatal("request started source")}
 h.do(t,403,"/desktop/decision","",obj{"id":p,"decision":"accept","model":"off"})
 h.do(t,200,"/desktop/poll",p,nil)
 h.do(t,200,"/desktop/decision",host,obj{"id":p,"decision":"reject","model":"off"})
 if h.do(t,200,"/desktop/poll",p,nil)["status"]!="rejected"{t.Fatal("reject")}
 h.do(t,410,"/desktop/poll",p,nil)
 code:=h.do(t,200,"/pair-code",host,nil)["pair"]
 p=h.do(t,200,"/desktop/request","",obj{"code":code})["request"].(string)
 h.do(t,200,"/desktop/decision",host,obj{"id":p,"decision":"accept","model":"off","aura":true})
 if h.active.source!=nil{t.Fatal("source before polling")}
 v:=h.do(t,200,"/desktop/poll",p,nil)
 if v["status"]!="accepted"||v["aura"]!=false||h.active.source==nil{t.Fatal("permission")}
 h.do(t,410,"/desktop/poll",p,nil)
 // All three guest slots are additional to laptop.
 invite:=h.do(t,200,"/invite",host,nil)
 var guests []string
 for i:=0;i<3;i++{guests=append(guests,h.do(t,200,"/join","",obj{"code":invite["code"]})["token"].(string))}
 h.do(t,409,"/join","",obj{"code":invite["code"]})
 h.do(t,403,"/desktop/status",guests[0],nil)
 h.do(t,403,"/desktop/viewer-revoke",guests[0],obj{"id":"all"})
 h.do(t,200,"/desktop/viewer-revoke",host,obj{"id":digest([]byte(guests[0]))[:16]})
 h.do(t,403,"/status",guests[0],nil)
 h.do(t,200,"/desktop/viewer-revoke",host,obj{"id":"all"})
 h.do(t,410,"/join","",obj{"code":invite["code"]})
 h.do(t,200,"/stop",host,nil)
}
func TestDesktopPairExpiresAndLegacyIsExplicit(t *testing.T){
 h:=lab();h.unified=&unifiedDesktop{}
 a:=h.do(t,200,"/new",h.admin,obj{"kind":"unity","mode":"rtc"});host:=a["watch"].(string)
 p:=h.do(t,200,"/desktop/request","",obj{"code":a["pair"]})["request"].(string)
 h.unified.pending.until=time.Now().Add(-time.Second)
 h.do(t,410,"/desktop/poll",p,nil)
 code:=h.do(t,200,"/pair-code",host,nil)["pair"]
 h.do(t,403,"/pair","",obj{"code":code})
 h.do(t,200,"/desktop/legacy",host,nil)
 h.do(t,200,"/pair","",obj{"code":code})
 h.do(t,403,"/pair","",obj{"code":code})
 h.do(t,200,"/new",h.admin,obj{"kind":"unity","mode":"jpeg"})
 h.do(t,403,"/desktop/legacy",host,nil)
}
func realAuraFixture(t *testing.T)(*hub,*unifiedDesktop,[]byte){
 t.Helper()
 root:=os.Getenv("STEM_DESKTOP_PACKAGE_ROOT");if root==""{t.Skip("portable Python runtime unavailable")}
 fixture:=httptest.NewTLSServer(http.HandlerFunc(func(http.ResponseWriter,*http.Request){}))
 pair:=fixture.TLS.Certificates[0];fixture.Close()
 d:=t.TempDir();cert:=filepath.Join(d,"lan.crt");priv:=filepath.Join(d,"lan.key")
 der,e:=x509.MarshalPKCS8PrivateKey(pair.PrivateKey);if e!=nil{t.Fatal("fixture key")}
 pemCert:=pem.EncodeToMemory(&pem.Block{Type:"CERTIFICATE",Bytes:pair.Certificate[0]})
 for _,p:=range []string{cert,filepath.Join(d,"classroom-ca.crt")}{if os.WriteFile(p,pemCert,0600)!=nil{t.Fatal("fixture cert")}}
 if os.WriteFile(priv,pem.EncodeToMemory(&pem.Block{Type:"PRIVATE KEY",Bytes:der}),0600)!=nil{t.Fatal("fixture")}
 h:=lab();u:=&unifiedDesktop{root:root,ip:"127.0.0.1",cert:cert,privateKey:priv};h.unified=u
 t.Cleanup(func(){u.stopAura();drainAura(t,u)})
 return h,u,pemCert
}
func drainAura(t *testing.T,u *unifiedDesktop){
 t.Helper()
 done:=make(chan struct{});go func(){u.aura.workerMu.Lock();u.aura.workerMu.Unlock();close(done)}()
 select{case <-done:case <-time.After(5*time.Second):t.Fatal("worker cleanup timeout")}
}
func approveAura(t *testing.T,h *hub,model string)(string,string){
 t.Helper()
 a:=h.do(t,200,"/new",h.admin,obj{"kind":"unity","mode":"jpeg"});host:=a["watch"].(string)
 id:=h.do(t,200,"/desktop/request","",obj{"code":a["pair"],"aura":true})["request"].(string)
 h.do(t,200,"/desktop/decision",host,obj{"id":id,"decision":"accept","model":model,"aura":true})
 v:=h.do(t,200,"/desktop/poll",id,nil)
 if v["aura"]!=false||v["auraRequested"]!=true||v["auraState"]!=phasePending||v["auraToken"]!=nil {t.Fatal("early bearer")}
 return host,v["token"].(string)
}
func waitAura(t *testing.T,h *hub,source,state string)obj{
 t.Helper()
 end:=time.Now().Add(15*time.Second)
 for time.Now().Before(end){
  v:=h.do(t,200,"/desktop/aura-status",source,nil)
  if v["auraState"]==state{return v}
  if v["auraState"]==phaseFailed&&state!=phaseFailed{t.Fatal("worker failed before readiness")}
  if v["auraToken"]!=nil{t.Fatal("early bearer")}
  time.Sleep(50*time.Millisecond)
 }
 t.Fatal("worker state timeout");return nil
}
func TestDesktopAuraAndCastTogether(t *testing.T){
 h,u,pemCert:=realAuraFixture(t)
 host,source:=approveAura(t,h,"off")
 state:=waitAura(t,h,source,phaseReady)
 token,ok:=state["auraToken"].(string);if !ok||token==""{t.Fatal("verified token missing")}
 roots:=x509.NewCertPool();roots.AppendCertsFromPEM(pemCert)
 client:=&http.Client{Transport:&http.Transport{TLSClientConfig:&tls.Config{RootCAs:roots,MinVersion:tls.VersionTLS12}},Timeout:4*time.Second}
 ask:=func(tok,topic string,want int)string{
  q,_:=http.NewRequest("POST","https://127.0.0.1:8788/ask",strings.NewReader(topic));q.Header.Set("Authorization","Bearer "+tok)
  r,e:=client.Do(q);if e!=nil{t.Fatal("AURA TLS request")};defer r.Body.Close()
  if r.StatusCode!=want{t.Fatalf("AURA HTTP %d want %d",r.StatusCode,want)}
  b,_:=io.ReadAll(io.LimitReader(r.Body,4096));return string(b)
 }
 ask("invalid","Tim",403)
 invite:=h.do(t,200,"/invite",host,nil); guests:=[]string{host}
 for i:=0;i<3;i++{guests=append(guests,h.do(t,200,"/join","",obj{"code":invite["code"]})["token"].(string))}
 var frame bytes.Buffer;_ = jpeg.Encode(&frame,image.NewRGBA(image.Rect(0,0,160,90)),nil)
 if req(h,true,"/frame",source,frame.Bytes(),"1").Code!=200{t.Fatal("frame")}
 for _,g:=range guests{if req(h,true,"/latest",g,nil,"0").Code!=200{t.Fatal("four screens JPEG")}}
 if text:=ask(token,"Tim",200);!strings.Contains(text,"thất"){t.Fatal("AURA offline card")}
 ask(token,"arbitrary input",400)
 if req(h,true,"/frame",source,frame.Bytes(),"2").Code!=200{t.Fatal("CAST while AURA active")}
 h.do(t,200,"/desktop/aura-stop",host,nil)
 if v:=h.do(t,200,"/desktop/aura-status",source,nil);v["auraState"]!=phaseStopped||v["auraToken"]!=nil{t.Fatal("revoked grant")}
 drainAura(t,u)
 if req(h,true,"/frame",source,frame.Bytes(),"3").Code!=200{t.Fatal("CAST stopped with AURA")}
 h.do(t,200,"/stop",host,nil)
}

func TestDesktopAuraNoEarlyGrantAndCASTIndependent(t *testing.T){
 h:=lab();u:=&unifiedDesktop{};h.unified=u
 started:=make(chan struct{});release:=make(chan struct{});late:=make(chan struct{})
 u.aura.run=func(ctx context.Context,c auraConfig,publish func(auraSnapshot)){
  close(started)
  <-ctx.Done()
  // Adversarial completion despite cancel: generation must discard it.
  <-release;publish(auraSnapshot{state:phaseReady,token:key(),model:c.model});close(late)
 }
 defer func(){u.stopAura();close(release);drainAura(t,u)}()
 host,source:=approveAura(t,h,"off")
 select{case <-started:case <-time.After(time.Second):t.Fatal("worker launch")}
 if a:=h.do(t,200,"/desktop/aura-status",source,nil);a["auraState"]!=phaseStarting||a["auraToken"]!=nil{t.Fatal("starting token")}
 h.do(t,403,"/desktop/aura-status",host,nil)
 inv:=h.do(t,200,"/invite",host,nil)
 guest:=h.do(t,200,"/join","",obj{"code":inv["code"]})["token"].(string)
 h.do(t,403,"/desktop/aura-status",guest,nil)
 var buf bytes.Buffer;_ = jpeg.Encode(&buf,image.NewRGBA(image.Rect(0,0,160,90)),nil)
 if req(h,true,"/frame",source,buf.Bytes(),"1").Code!=200||req(h,true,"/latest",guest,nil,"0").Code!=200{t.Fatal("CAST blocked by startup")}
 state:=h.do(t,200,"/desktop/status",host,nil)
 if state["castState"]!=phaseReady||state["aura"]!=phaseStarting{t.Fatal("independent phases")}
 h.do(t,200,"/desktop/aura-stop",host,nil)
 if a:=h.do(t,200,"/desktop/aura-status",source,nil);a["auraState"]!=phaseStopped||a["auraToken"]!=nil{t.Fatal("revoke during startup")}
 if req(h,true,"/frame",source,buf.Bytes(),"2").Code!=200{t.Fatal("CAST stopped with AURA")}
}
func TestAuraGenerationSuppressesOldCompletion(t *testing.T){
 var m auraManager
 first:=make(chan struct{});release:=make(chan struct{});second:=make(chan struct{})
 m.run=func(ctx context.Context,c auraConfig,publish func(auraSnapshot)){
  if c.source=="first"{close(first);<-ctx.Done();<-release;publish(auraSnapshot{state:phaseReady,token:key(),model:"off"});return}
  publish(auraSnapshot{state:phaseReady,token:key(),model:"off"});close(second);<-ctx.Done()
 }
 defer m.stop()
 m.begin(auraConfig{source:"first",model:"off"})
 select{case <-first:case <-time.After(time.Second):t.Fatal("first start")}
 m.stop();m.begin(auraConfig{source:"second",model:"off"})
 if a:=m.snapshot();a.state!=phasePending||a.source!="second"||a.token!=""{t.Fatal("stale pending")}
 close(release)
 select{case <-second:case <-time.After(time.Second):t.Fatal("restart")}
 if a:=m.snapshot();a.state!=phaseReady||a.source!="second"||a.token==""{t.Fatal("stale generation")}
 m.stop()
 if a:=m.snapshot();a.state!=phaseStopped||a.token!=""{t.Fatal("revoke")}
}
func TestDesktopAuraBindConflictDoesNotGrant(t *testing.T){
 h,u,_:=realAuraFixture(t)
 occupied,e:=net.Listen("tcp","127.0.0.1:8788");if e!=nil{t.Fatal("test port busy")};defer occupied.Close()
 host,source:=approveAura(t,h,"off")
 v:=waitAura(t,h,source,phaseFailed)
 if v["aura"]!=false||v["auraToken"]!=nil{t.Fatal("conflicting listener granted")}
 h.do(t,200,"/status",host,nil);h.do(t,200,"/status",source,nil)
 h.do(t,200,"/desktop/aura-stop",host,nil);drainAura(t,u)
}
func TestDesktopVerifiedModelAndMissingFallback(t *testing.T){
 h,u,_:=realAuraFixture(t)
 // Fake Ollama catalog only: proves installed/local/size check, not inference.
 var installed bool
 var mu sync.Mutex
 listener,e:=net.Listen("tcp","127.0.0.1:11434");if e!=nil{t.Fatal("test provider port busy")}
 srv:=&http.Server{Handler:http.HandlerFunc(func(w http.ResponseWriter,r *http.Request){
  mu.Lock();v:=installed;mu.Unlock()
  if r.URL.Path!="/api/tags"{http.Error(w,"test",404);return}
  w.Header().Set("Content-Type","application/json")
  if v{_,_=w.Write([]byte(`{"models":[{"name":"qwen3:0.6b","size":500000000}]}`))}else{_,_=w.Write([]byte(`{"models":[]}`))}
 })}
 go srv.Serve(listener);defer srv.Close()
 host,source:=approveAura(t,h,"qwen3:0.6b")
 v:=waitAura(t,h,source,phaseReady)
 if v["model"]!="off"||v["auraToken"]==nil{t.Fatal("missing model did not fall back")}
 h.do(t,200,"/desktop/aura-stop",host,nil);drainAura(t,u)
 mu.Lock();installed=true;mu.Unlock()
 host,source=approveAura(t,h,"qwen3:0.6b")
 v=waitAura(t,h,source,phaseReady)
 if v["model"]!="qwen3:0.6b"||v["provider"]!="ready"||v["auraToken"]==nil{t.Fatal("verified model not selected")}
 h.do(t,200,"/desktop/aura-stop",host,nil);drainAura(t,u)
}

func TestAuraTLSRejectsWrongSession(t *testing.T){
 _,u,_:=realAuraFixture(t)
 pair,e:=tls.LoadX509KeyPair(u.cert,u.privateKey);if e!=nil{t.Fatal("test cert")}
 listener,e:=tls.Listen("tcp","127.0.0.1:8788",&tls.Config{Certificates:[]tls.Certificate{pair},MinVersion:tls.VersionTLS12})
 if e!=nil{t.Fatal("test port busy")}
 old:=key()
 srv:=&http.Server{Handler:http.HandlerFunc(func(w http.ResponseWriter,r *http.Request){
  if r.Header.Get("Authorization")!="Bearer "+old{w.WriteHeader(403);return};w.WriteHeader(400)
 })}
 go srv.Serve(listener);defer srv.Close()
 cfg:=auraConfig{ip:u.ip,cert:u.cert,privateKey:u.privateKey}
 cfgTLS,e:=auraTLS(cfg);if e!=nil{t.Fatal("test TLS")}
 ctx,cancel:=context.WithTimeout(context.Background(),5*time.Second);defer cancel()
 if !verifyAuraSession(ctx,cfg,cfgTLS,old){t.Fatal("valid fixture session")}
 if verifyAuraSession(ctx,cfg,cfgTLS,key()){t.Fatal("different bearer accepted with same certificate")}
}
