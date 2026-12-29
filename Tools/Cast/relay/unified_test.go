package main

import (
 "bytes"
 "crypto/tls"
 "crypto/x509"
 "encoding/pem"
 "image"
 "image/jpeg"
 "io"
 "net/http"
 "net/http/httptest"
 "os"
 "path/filepath"
 "strings"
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
func TestDesktopAuraAndCastTogether(t *testing.T){
 root:=os.Getenv("STEM_DESKTOP_PACKAGE_ROOT");if root==""{t.Skip("portable Python runtime unavailable")}
 // AURA runs the actual Business 01 Python host, with local card provider.
 // Synthetic local TLS identity is ephemeral; no private bytes are logged.
 fixture:=httptest.NewTLSServer(http.HandlerFunc(func(http.ResponseWriter,*http.Request){}))
 pair:=fixture.TLS.Certificates[0]; fixture.Close()
 d:=t.TempDir();cert:=filepath.Join(d,"lan.crt");priv:=filepath.Join(d,"lan.key")
 der,e:=x509.MarshalPKCS8PrivateKey(pair.PrivateKey);if e!=nil{t.Fatal("fixture key")}
 pemCert:=pem.EncodeToMemory(&pem.Block{Type:"CERTIFICATE",Bytes:pair.Certificate[0]})
 for _,p:=range []string{cert,filepath.Join(d,"classroom-ca.crt")}{if os.WriteFile(p,pemCert,0600)!=nil{t.Fatal("fixture cert")}}
 if os.WriteFile(priv,pem.EncodeToMemory(&pem.Block{Type:"PRIVATE KEY",Bytes:der}),0600)!=nil{t.Fatal("fixture")}
 h:=lab();u:=&unifiedDesktop{root:root,ip:"127.0.0.1",cert:cert,privateKey:priv};h.unified=u
 defer func(){u.stopAura();if u.process!=nil{select{case <-u.process.done:case <-time.After(5*time.Second):t.Error("child not stopped")}}}()
 a:=h.do(t,200,"/new",h.admin,obj{"kind":"unity","mode":"jpeg"});host:=a["watch"].(string)
 id:=h.do(t,200,"/desktop/request","",obj{"code":a["pair"],"aura":true})["request"].(string)
 h.do(t,200,"/desktop/decision",host,obj{"id":id,"decision":"accept","model":"off","aura":true})
 v:=h.do(t,200,"/desktop/poll",id,nil)
 if v["aura"]!=true{t.Fatal("aura failed to start")}
 source,token:=v["token"].(string),v["auraToken"].(string)
 deadline:=time.Now().Add(10*time.Second)
 for u.state()!="ready"&&time.Now().Before(deadline){time.Sleep(100*time.Millisecond)}
 if u.state()!="ready"{t.Fatal("AURA TLS not ready")}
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
 h.do(t,200,"/stop",host,nil)
 select{case <-u.process.done:case <-time.After(5*time.Second):t.Fatal("AURA stop")}
 if u.state()!="off"{t.Fatal("child status")}
}
