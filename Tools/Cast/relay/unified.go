// Desktop orchestration. Does not change the CAST or AURA 0.2 media/ask contracts.
package main

import (
 "context"
 "crypto/subtle"
 "encoding/json"
 "net"
 "net/http"
 "time"
)

type desktopRequest struct {
 id, ip, decision, model string
 until time.Time
 aura bool
}
type unifiedDesktop struct {
 root, ip, cert, privateKey string
 pending *desktopRequest
 legacy bool
 aura auraManager
 castSince time.Time
 cancel context.CancelFunc
}
func (u *unifiedDesktop) stopAura(){u.aura.stop()}
func (u *unifiedDesktop) reset(){u.stopAura();u.pending=nil;u.legacy=false;u.castSince=time.Time{}}
func (u *unifiedDesktop) castState(r *room,now time.Time)string{
 if r==nil{return phaseStopped}
 if r.source==nil{return phasePending}
 if !r.last.IsZero() && now.Sub(r.last)<1800*time.Millisecond{return phaseReady}
 since:=u.castSince
 if !r.last.IsZero(){since=r.last}
 if !since.IsZero()&&now.Sub(since)>6*time.Second{return phaseFailed}
 return phaseStarting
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
  a:=u.aura.snapshot()
  v:=obj{"version":"0.2","lan":u.ip!="","castState":u.castState(r,now),"aura":a.state,"model":a.model,"provider":a.provider,"auraReason":a.reason,"auraGeneration":a.generation,"pending":false,"paired":r!=nil&&r.source!=nil,"viewers":[]obj{}}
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
  source:=r.add("source");u.castSince=now
  v:=obj{"status":"accepted","token":source,"mode":r.mode,"aura":false,"auraRequested":p.aura,"auraState":phaseStopped}
  if p.aura {
   u.aura.begin(auraConfig{root:u.root,ip:u.ip,cert:u.cert,privateKey:u.privateKey,source:source,model:p.model})
   // The CAST grant is returned immediately; token delivery is a separate
   // source-authenticated poll only after the current worker is verified.
   v["auraState"]=phasePending
  }
  reply(v)
 case "/desktop/aura-status":
  if r==nil||r.grants[t]==nil||r.grants[t].role!="source"{deny(403);return}
  a:=u.aura.snapshot()
  v:=obj{"aura":false,"auraState":phaseStopped,"auraGeneration":a.generation}
  if a.source==t {
   v["auraState"]=a.state;v["model"]=a.model;v["provider"]=a.provider
   if a.state==phaseReady&&a.token!=""{v["aura"]=true;v["auraOrigin"]="https://"+net.JoinHostPort(u.ip,"8788");v["auraToken"]=a.token}
  }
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
