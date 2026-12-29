// Desktop orchestration. Does not change the CAST or AURA 0.2 media/ask contracts.
package main

import (
 "context"
 "crypto/subtle"
 "crypto/tls"
 "crypto/x509"
 "encoding/json"
 "io"
 "net"
 "net/http"
 "os"
 "os/exec"
 "path/filepath"
 "strings"
 "strconv"
 "sync/atomic"
 "time"
)

type desktopRequest struct {
 id, ip, decision, model string
 until time.Time
 aura bool
}
type auraProcess struct {
 cmd *exec.Cmd
 done chan struct{}
 ready atomic.Bool
 model string
}
type unifiedDesktop struct {
 root, ip, cert, privateKey string
 pending *desktopRequest
 legacy bool
 process *auraProcess
 cancel context.CancelFunc
}
func (u *unifiedDesktop) stopAura() {
 if u.process != nil {
  u.process.ready.Store(false)
  select { case <-u.process.done: default: _ = u.process.cmd.Process.Kill() }
 }
}
func (u *unifiedDesktop) reset() { u.stopAura(); u.pending=nil; u.legacy=false }
func (u *unifiedDesktop) state() string {
 if u.process==nil {return "off"}
 select {case <-u.process.done: return "off"; default:}
 if u.process.ready.Load(){return "ready"}
 return "starting"
}
func validModel(m string) bool {return m=="off" || m=="qwen3:4b" || m=="gemma3:1b"}
func (u *unifiedDesktop) startAura(model string) (string,bool) {
 if u.ip=="" || !validModel(model) || u.state()!="off" {return "",false}
 // Only the already verified CAST LAN cert is used. No new trust, remote provider or model downloads.
 cert,e:=filepath.Abs(u.cert);if e!=nil{return "",false}
 priv,e:=filepath.Abs(u.privateKey);if e!=nil{return "",false}
 roots,e:=x509.SystemCertPool();if e!=nil || roots==nil{roots=x509.NewCertPool()}
 if p,e:=os.ReadFile(filepath.Join(filepath.Dir(cert),"classroom-ca.crt"));e==nil{
  if !roots.AppendCertsFromPEM(p){return "",false}
 }
 token:=key()
 py:=filepath.Join(u.root,"runtime","python.exe")
 script:=filepath.Join(u.root,"Tools","Gemini","relay.py")
 // Isolate Python from system and user site packages. Monitor the owning
 // Windows process so a crash/forced exit cannot leave an AURA listener.
 bootstrap:=`import ctypes, ctypes.wintypes as w, os, runpy, sys, threading
k=ctypes.WinDLL("kernel32",use_last_error=True)
k.OpenProcess.argtypes=[w.DWORD,w.BOOL,w.DWORD]
k.OpenProcess.restype=w.HANDLE
k.WaitForSingleObject.argtypes=[w.HANDLE,w.DWORD]
k.WaitForSingleObject.restype=w.DWORD
h=k.OpenProcess(0x00100000,False,int(sys.argv[2]))
if not h: sys.exit(1)
def watch():
    k.WaitForSingleObject(h,0xffffffff)
    os._exit(0)
threading.Thread(target=watch,daemon=True).start()
script=os.path.abspath(sys.argv[1])
sys.path.insert(0,os.path.dirname(script))
runpy.run_path(script,run_name="__main__")
`
 cmd:=exec.Command(py,"-I","-B","-c",bootstrap,script,strconv.Itoa(os.Getpid()))
 cmd.Dir=filepath.Dir(script)
 for _,v:=range os.Environ(){
  k:=strings.ToUpper(strings.SplitN(v,"=",2)[0])
  switch k {case "SYSTEMROOT","WINDIR","TEMP","TMP","PATH","USERPROFILE","LOCALAPPDATA","APPDATA","COMSPEC","SYSTEMDRIVE":cmd.Env=append(cmd.Env,v)}
 }
 cmd.Env=append(cmd.Env,"AURA_IP="+u.ip,"AURA_CERT="+cert,"AURA_TLS_KEY="+priv,"AURA_SESSION="+token,"AURA_OLLAMA_MODEL="+model)
 cmd.Stdout=io.Discard;cmd.Stderr=io.Discard
 concealChild(cmd)
 if cmd.Start()!=nil{return "",false}
 p:=&auraProcess{cmd:cmd,done:make(chan struct{}),model:model};u.process=p
 go func(){_ = cmd.Wait();p.ready.Store(false);close(p.done)}()
 // Independently verify TLS readiness; never block CAST heartbeat/media locks.
 addr:=net.JoinHostPort(u.ip,"8788")
 go func(){
  tick:=time.NewTicker(500*time.Millisecond);defer tick.Stop()
  for {
   select {case <-p.done:return;case <-tick.C:}
   d:=&net.Dialer{Timeout:300*time.Millisecond}
   c,e:=tls.DialWithDialer(d,"tcp",addr,&tls.Config{RootCAs:roots,ServerName:u.ip,MinVersion:tls.VersionTLS12})
   if e==nil{_ = c.Close()}
   select{case <-p.done:return;default:p.ready.Store(e==nil)}
  }
 }()
 return token,true
}
func (u *unifiedDesktop) handle(h *hub, local, admin bool, t,path string,raw []byte,w http.ResponseWriter,q *http.Request,now time.Time) {
 deny:=func(n int){http.Error(w,"Desktop",n)}
 reply:=func(v obj){w.Header().Set("Content-Type","application/json");_ = json.NewEncoder(w).Encode(v)}
 var x struct {Code,ID,Model,Decision string; Aura bool}
 if len(raw)>0 && json.Unmarshal(raw,&x)!=nil {deny(400);return}
 r:=h.active
 host:=local && r!=nil && r.grants[t]!=nil && r.grants[t].role=="host"
 if u.pending!=nil && !now.Before(u.pending.until){u.pending=nil}
 ip,_,_:=net.SplitHostPort(q.RemoteAddr)
 switch path {
 case "/desktop/status":
  if !admin&&!host{deny(403);return}
  v:=obj{"version":"0.2","lan":u.ip!="","aura":u.state(),"model":"off","pending":false,"paired":r!=nil&&r.source!=nil,"viewers":[]obj{}}
  if u.process!=nil{v["model"]=u.process.model}
  if p:=u.pending;p!=nil && p.decision=="" && r!=nil {v["pending"]=true;v["id"]=p.id;v["wantsAura"]=p.aura}
  if r!=nil{
   vs:=[]obj{};for k,g:=range r.grants{if g.role=="viewer"{vs=append(vs,obj{"id":digest([]byte(k))[:16]})}}
   v["viewers"]=vs
  }
  reply(v)
 case "/desktop/request":
  if r==nil||r.kind!="unity"||r.source!=nil {deny(409);return}
  a:=h.failures[ip];if a.n>=10{deny(429);return}
  if r.pair==""||subtle.ConstantTimeCompare([]byte(x.Code),[]byte(r.pair))!=1||!now.Before(r.sourceEnd){
   if a.n==0{a.since=now};a.n++;h.failures[ip]=a;deny(403);return
  }
  if u.pending!=nil {deny(409);return}
  r.pair="";u.legacy=false
  u.pending=&desktopRequest{id:key(),ip:ip,aura:x.Aura,until:now.Add(60*time.Second),model:"off"}
  reply(obj{"request":u.pending.id,"seconds":60,"status":"pending"})
 case "/desktop/decision":
  if !host{deny(403);return}
  p:=u.pending
  if p==nil||p.decision!=""||p.id!=x.ID{deny(409);return}
  if x.Decision!="accept"&&x.Decision!="reject"||!validModel(x.Model){deny(400);return}
  p.decision=x.Decision;p.aura=p.aura&&x.Aura;p.model=x.Model
  reply(obj{"status":p.decision})
 case "/desktop/poll":
  p:=u.pending
  if p==nil||p.id!=t||p.ip!=ip||r==nil||r.source!=nil{deny(410);return}
  if p.decision==""{reply(obj{"status":"pending"});return}
  u.pending=nil
  if p.decision!="accept"{reply(obj{"status":"rejected"});return}
  source:=r.add("source")
  v:=obj{"status":"accepted","token":source,"mode":r.mode,"aura":false}
  if p.aura {if a,ok:=u.startAura(p.model);ok{v["aura"]=true;v["auraOrigin"]="https://"+net.JoinHostPort(u.ip,"8788");v["auraToken"]=a}}
  reply(v)
 case "/desktop/legacy":
  // Deliberate compatibility mode, not auto-accept. Disabled while a request is pending.
  if !host||r.kind!="unity"||r.source!=nil||u.pending!=nil||r.pair==""||!now.Before(r.sourceEnd){deny(403);return}
  u.legacy=true;reply(obj{"enabled":true})
 case "/desktop/aura-stop":
  if !host&&!admin{deny(403);return};u.stopAura();reply(obj{"ended":true})
 case "/desktop/viewer-revoke":
  if !host{deny(403);return}
  if x.ID=="all"{r.invite="";r.code="";r.inviteEnd=time.Time{}}
  for k,g:=range r.grants {if g.role=="viewer"&&(x.ID=="all"||digest([]byte(k))[:16]==x.ID){g.peer.close();delete(r.grants,k)}}
  reply(obj{"ended":true})
 case "/desktop/shutdown":
  if !admin{deny(403);return};h.stop();reply(obj{"ended":true})
  if u.cancel!=nil {go func(){time.Sleep(200*time.Millisecond);u.cancel()}()}
 default: deny(404)
 }
}
