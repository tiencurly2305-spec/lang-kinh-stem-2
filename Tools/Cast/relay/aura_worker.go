// AURA worker lifecycle is independent of the CAST room/relay lock.
package main

import (
 "bufio"
 "bytes"
 "context"
 "crypto/tls"
 "crypto/x509"
 "encoding/json"
 "errors"
 "io"
 "net"
 "net/http"
 "os"
 "os/exec"
 "path/filepath"
 "runtime"
 "strings"
 "sync"
 "time"
)

const (
 phasePending = "pending"
 phaseStarting = "starting"
 phaseReady = "ready"
 phaseFailed = "failed"
 phaseStopped = "stopped"
 auraBuild = "9bd53316ef3fb00a90570499622ca11d5d3aef2b"
)
type auraConfig struct { root, ip, cert, privateKey, source, model string }
type auraSnapshot struct { state,source,token,model,provider,reason string; generation uint64 }
type auraRunner func(context.Context,auraConfig,func(auraSnapshot))
type auraManager struct {
 mu,workerMu sync.Mutex
 generation uint64
 current auraSnapshot
 cancel context.CancelFunc
 run auraRunner // fixture injection only, nil in the application
}
func (m *auraManager) snapshot() auraSnapshot {
 m.mu.Lock();defer m.mu.Unlock()
 v:=m.current
 if v.state==""{v.state=phaseStopped;v.model="off"}
 return v
}
func (m *auraManager) stop(){
 m.mu.Lock();defer m.mu.Unlock()
 m.generation++
 if m.cancel!=nil{m.cancel();m.cancel=nil}
 m.current=auraSnapshot{state:phaseStopped,model:"off",generation:m.generation}
}
func (m *auraManager) begin(c auraConfig){
 m.mu.Lock()
 if m.cancel!=nil{m.cancel()}
 m.generation++
 gen:=m.generation
 ctx,cancel:=context.WithCancel(context.Background());m.cancel=cancel
 m.current=auraSnapshot{state:phasePending,source:c.source,model:c.model,generation:gen}
 runner:=m.run;if runner==nil{runner=runAuraWorker}
 m.mu.Unlock()
 publish:=func(v auraSnapshot){
  m.mu.Lock();defer m.mu.Unlock()
  if gen!=m.generation||ctx.Err()!=nil{return}
  v.source=c.source;v.generation=gen
  if v.state!=phaseReady{v.token=""}
  m.current=v
 }
 // No certificate I/O, process creation, pipe wait or stop on the hub lock.
 go func(){
  m.workerMu.Lock();defer m.workerMu.Unlock()
  if ctx.Err()!=nil{return}
  publish(auraSnapshot{state:phaseStarting,model:c.model})
  runner(ctx,c,publish)
  publish(auraSnapshot{state:phaseFailed,model:"off",reason:"worker_unavailable"})
 }()
}
func validModel(model string)bool{
 return model=="off"||model=="qwen3:0.6b"||model=="qwen3:4b"||model=="gemma3:1b"
}
type workerReply struct {
 Event string `json:"event"`
 ID int `json:"id"`
 OK bool `json:"ok"`
 API string `json:"api"`
 Control int `json:"control"`
 Build string `json:"build"`
 State string `json:"state"`
 Port int `json:"port"`
 Provider string `json:"provider"`
 Model string `json:"model"`
 Ollama string `json:"ollama"`
}
type auraPipe struct{
 cmd *exec.Cmd
 in io.WriteCloser
 messages chan workerReply
 done chan struct{}
 next int
}
func openAuraPipe(ctx context.Context,c auraConfig)(*auraPipe,error){
 py:=filepath.Join(c.root,"runtime","python.exe")
 script:=filepath.Join(c.root,"Tools","Gemini","desktop_host.py")
 // -I isolates user site packages; the exact PR32 entrypoint resolves its
 // trusted sibling directory. Closing the private stdin also shuts it down.
 cmd:=exec.CommandContext(ctx,py,"-I","-B",script)
 cmd.Dir=filepath.Dir(script)
 for _,v:=range os.Environ(){
  k:=strings.ToUpper(strings.SplitN(v,"=",2)[0])
  switch k {case "SYSTEMROOT","WINDIR","TEMP","TMP","PATH","USERPROFILE","LOCALAPPDATA","APPDATA","COMSPEC","SYSTEMDRIVE":cmd.Env=append(cmd.Env,v)}
 }
 // Explicit empty env even on an unusual platform, never inherit AURA/cloud keys.
 if cmd.Env==nil{cmd.Env=[]string{}}
 cmd.Stderr=io.Discard;concealChild(cmd)
 in,e:=cmd.StdinPipe();if e!=nil{return nil,e}
 out,e:=cmd.StdoutPipe();if e!=nil{_ = in.Close();return nil,e}
 if e=cmd.Start();e!=nil{_ = in.Close();_ = out.Close();return nil,e}
 release,err:=guardWorker(cmd)
 if err!=nil{_ = in.Close();_ = out.Close();_ = cmd.Process.Kill();_ = cmd.Wait();return nil,err}
 p:=&auraPipe{cmd:cmd,in:in,messages:make(chan workerReply,1),done:make(chan struct{})}
 go func(){
  defer close(p.messages)
  scan:=bufio.NewScanner(out);scan.Buffer(make([]byte,4096),16384)
  for scan.Scan(){
   var msg workerReply
   if json.Unmarshal(scan.Bytes(),&msg)!=nil{return}
   select{case p.messages<-msg:case <-ctx.Done():return;case <-p.done:return}
  }
 }()
 go func(){_ = cmd.Wait();release();close(p.done)}()
 return p,nil
}
func (p *auraPipe) close(){
 _ = p.in.Close()
 select{case <-p.done:return;case <-time.After(150*time.Millisecond):}
 _ = p.cmd.Process.Kill()
 <-p.done
}
func (p *auraPipe) read(ctx context.Context)(workerReply,error){
 select{
 case <-ctx.Done():return workerReply{},ctx.Err()
 case <-p.done:return workerReply{},errors.New("worker exited")
 case msg,ok:=<-p.messages:
  if !ok||msg.API!="0.2"||msg.Control!=1||msg.Build!=auraBuild{return workerReply{},errors.New("worker identity")}
  return msg,nil
 }
}
func (p *auraPipe) call(ctx context.Context,op string,args obj)(workerReply,error){
 p.next++;id:=p.next
 v:=obj{"id":id,"op":op};for k,value:=range args{v[k]=value}
 raw,e:=json.Marshal(v);if e!=nil||len(raw)>16000{return workerReply{},errors.New("command invalid")}
 sent:=make(chan error,1)
 go func(){_,e:=p.in.Write(append(raw,'\n'));sent<-e}()
 select{case <-ctx.Done():return workerReply{},ctx.Err();case e=<-sent:if e!=nil{return workerReply{},e}}
 msg,e:=p.read(ctx);if e!=nil||msg.ID!=id||!msg.OK{return workerReply{},errors.New("worker command")}
 return msg,nil
}
func validListener(v workerReply,provider,model string)bool{
 return v.State=="listening"&&v.Port==8788&&v.Provider==provider&&((provider=="cards"&&v.Model=="")||(provider=="ollama"&&v.Model==model))
}
func auraTLS(c auraConfig)(*tls.Config,error){
 cert,e:=tls.LoadX509KeyPair(c.cert,c.privateKey);if e!=nil||len(cert.Certificate)==0{return nil,errors.New("certificate")}
 roots,e:=x509.SystemCertPool();if e!=nil||roots==nil{roots=x509.NewCertPool()}
 if b,e:=os.ReadFile(filepath.Join(filepath.Dir(c.cert),"classroom-ca.crt"));e==nil{
  roots=x509.NewCertPool();if !roots.AppendCertsFromPEM(b){return nil,errors.New("classroom CA")}
 }else if !os.IsNotExist(e){return nil,errors.New("classroom CA")}
 // The TLS chain/hostname are verified normally, plus the exact current leaf.
 return &tls.Config{RootCAs:roots,ServerName:c.ip,MinVersion:tls.VersionTLS12,VerifyConnection:func(cs tls.ConnectionState) error{
  if len(cs.PeerCertificates)==0||!bytes.Equal(cs.PeerCertificates[0].Raw,cert.Certificate[0]){return errors.New("wrong worker certificate")}
  return nil
 }},nil
}
func verifyAuraSession(ctx context.Context,c auraConfig,tlsConfig *tls.Config,bearer string)bool{
 transport:=&http.Transport{TLSClientConfig:tlsConfig,DialContext:(&net.Dialer{Timeout:500*time.Millisecond}).DialContext,DisableKeepAlives:true}
 defer transport.CloseIdleConnections()
 client:=&http.Client{Transport:transport,Timeout:1200*time.Millisecond,CheckRedirect:func(*http.Request,[]*http.Request)error{return http.ErrUseLastResponse}}
 // An intentionally unknown topic exercises authentication WITHOUT inference.
 for _,probe:=range []struct{ token string; want int }{{key(),403},{bearer,400}}{
  req,e:=http.NewRequestWithContext(ctx,"POST","https://"+net.JoinHostPort(c.ip,"8788")+"/ask",strings.NewReader("__stem_readiness_probe__"))
  if e!=nil{return false}
  req.Header.Set("Authorization","Bearer "+probe.token)
  resp,e:=client.Do(req);if e!=nil{return false}
  _ = resp.Body.Close()
  if resp.StatusCode!=probe.want{return false}
 }
 return true
}
func runAuraWorker(ctx context.Context,c auraConfig,publish func(auraSnapshot)){
 if runtime.GOOS!="windows"||c.ip==""||!validModel(c.model){return}
 var e error
 c.cert,e=filepath.Abs(c.cert);if e!=nil{return}
 c.privateKey,e=filepath.Abs(c.privateKey);if e!=nil{return}
 tlsConfig,e:=auraTLS(c);if e!=nil{return}
 if ctx.Err()!=nil{return}
 p,e:=openAuraPipe(ctx,c);if e!=nil{return}
 defer p.close()
 startCtx,cancel:=context.WithTimeout(ctx,12*time.Second);defer cancel()
 init,e:=p.read(startCtx);if e!=nil||init.Event!="ready"||init.State!="idle"{return}
 model,provider:=c.model,"cards";if model!="off"{provider="ollama"}
 token:=key()
 start:=func()(workerReply,error){
  return p.call(startCtx,"start",obj{"approved":true,"listen_ip":c.ip,"certificate":c.cert,"tls_key":c.privateKey,"session":token,"provider":provider,"model":model})
 }
 v,e:=start();if e!=nil||!validListener(v,provider,model){return}
 reason:=""
 if provider=="ollama"{
  // PR32 probes the actual installed local model, including size/remote flags.
  deadline:=time.Now().Add(4*time.Second)
  for v.Ollama=="checking"&&time.Now().Before(deadline){
   select{case <-startCtx.Done():return;case <-time.After(100*time.Millisecond):}
   v,e=p.call(startCtx,"status",nil);if e!=nil||!validListener(v,provider,model){return}
  }
  if v.Ollama!="ready"{
   reason="model_unavailable_cards"
   stop,e:=p.call(startCtx,"stop",nil);if e!=nil||stop.State!="idle"{return}
   model,provider,token="off","cards",key()
   v,e=start();if e!=nil||!validListener(v,provider,model){return}
  }
 }
 // A valid private pipe ACK alone does not prove the HTTPS listener. Require
 // the expected cert and this generation's bearer to distinguish another
 // listener on the same port; never issue to a phone before both gates pass.
 if !verifyAuraSession(startCtx,c,tlsConfig,token){return}
 select{case <-p.done:return;case <-ctx.Done():return;default:}
 publish(auraSnapshot{state:phaseReady,token:token,model:model,provider:v.Ollama,reason:reason})
 cancel()
 tick:=time.NewTicker(time.Second);defer tick.Stop()
 for{
  select{case <-ctx.Done():return;case <-p.done:return;case <-tick.C:}
  check,finish:=context.WithTimeout(ctx,2*time.Second)
  v,e=p.call(check,"status",nil);finish()
  if e!=nil||!validListener(v,provider,model){return}
  publish(auraSnapshot{state:phaseReady,token:token,model:model,provider:v.Ollama,reason:reason})
 }
}
