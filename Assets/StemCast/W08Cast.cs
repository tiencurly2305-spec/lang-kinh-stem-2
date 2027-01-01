#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Text;
using System.Net;
using System.Net.Sockets;
using System.Collections.Generic;
using System.Security.Cryptography;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.Profiling;
using CardboardXR.Demos;

namespace Stem.Cast
{
    // No camera or audio creation. Plus owns P01, preview, consent and the composite texture.
    [DisallowMultipleComponent]
    public sealed class W08Cast : MonoBehaviour
    {
        string pendingId, secret;
        UdpClient discovery;
        [Serializable] class Status {public int count=0;public bool live=false;}
#if STEM_CAST_WEBRTC
        [Serializable] class Signal {public string sdp;}
        [SerializeField] bool ownWebRtcUpdate=true;
#endif
        sealed class PinnedRelay : CertificateHandler
        {
            readonly I10LanTrust key;
            public PinnedRelay(I10LanTrust key) => this.key = key;
            protected override bool ValidateCertificate(byte[] certificateData) => key.Match(certificateData);
        }

        I10LanTrust relayIdentity;
        readonly DesktopPairingProtocol desktopAura = new DesktopPairingProtocol();
        bool wantsDesktopAura;
        public bool Running => running;
        public bool Active {get;private set;}
        // Capture only after consent and while the authenticated control path is alive.
        public bool CanCapture => CastLanDiscovery.CaptureAllowed(Active, Now, heartbeat);
        public bool RelayLive {get;private set;}
        public int Viewers {get;private set;}
        public string State {get;private set;}="off";
        public event Action<string> Sample;
        public double LinkCapacityMbps=-1; // optional local estimator from Plus
        public double XrBudgetMs=1000.0/60;
        public CastProfile Requested {get{return policy==null?default(CastProfile):policy.Profile;}}
        static W08Cast owner;
        string address,token;
        CastPolicy policy;
        FrameGate gate;
        long uploadBytes;
        [Serializable] class Fallback { public string mode=null; }
        readonly AndroidHeat heat=new AndroidHeat();
        int generation,sourceHeight,nFrames,nCaptured,lastDropped,networkDropped,nUploaded;
        double began,latest,window,heartbeat,jpegUploadMs=-1;
        bool uploading,lowMemory,running;
        readonly float[] samples=new float[256];
        JpegSink jpeg;
#if STEM_CAST_WEBRTC
        RtcSink rtc;
        bool negotiating,changingTransport;
        Coroutine rtcPump;
        Coroutine negotiation;
        int attempts;
        double attemptStart,connectedAt=-1;
#endif
        static double Now {get{return Time.realtimeSinceStartupAsDouble;}}
        internal static bool Endpoint(string url)
        {
            Uri u;IPAddress ip;
            if(string.IsNullOrEmpty(url)||url!=url.Trim()||url.IndexOf('\\')>=0||
               !Uri.TryCreate(url,UriKind.Absolute,out u)||u.Scheme!="https"||u.UserInfo!=""||u.Port<1||
               !string.Equals(url.TrimEnd('/'),u.GetLeftPart(UriPartial.Authority),StringComparison.OrdinalIgnoreCase)||
               u.AbsolutePath!="/"||u.Query!=""||u.Fragment!=""||!IPAddress.TryParse(u.Host,out ip))return false;
            byte[] b=ip.GetAddressBytes();
            return b.Length==4 && (b[0]==10 || b[0]==192 && b[1]==168 || b[0]==172 && b[1]>=16 && b[1]<=31);
        }
        public bool Begin(string relay,string code,int height,bool userConfirmedAfterPreview,bool requestAura=false)
        {
            if(!userConfirmedAfterPreview||running||!isActiveAndEnabled||!Application.isFocused||owner!=null||
               !string.IsNullOrEmpty(code)||!string.IsNullOrEmpty(relay)||(height!=720&&height!=1080&&height!=1440))return false;
            DesktopPairingProtocol.ClearMark();
            desktopAura.ResetSession();
            wantsDesktopAura = requestAura;
            owner=this;running=true;generation++;address=null;sourceHeight=height;
            uploadBytes=0;
            nFrames=nCaptured=lastDropped=networkDropped=nUploaded=0;jpegUploadMs=-1;uploading=lowMemory=false;
            began=window=Now;latest=-1;State="pairing";Viewers=0;
            gate=new FrameGate();policy=new CastPolicy(height);
            Application.lowMemory+=MemoryWarning;
            StartCoroutine(Guard(Pair(requestAura),generation));return running;
        }
        void MemoryWarning(){if(!Active)StopCast("memory");else lowMemory=true;}
        IEnumerator Guard(IEnumerator it,int run)
        {
            try{
                while(run==generation){
                    bool more;
                    try{more=it.MoveNext();}
                    catch(Exception){StopCast("adapter-error");yield break;}
                    if(!more)yield break;
                    yield return it.Current;
                }
            }finally{(it as IDisposable)?.Dispose();}
        }
        UnityWebRequest Post(string path,byte[] body,string overrideCastToken=null)
        {
            var r=new UnityWebRequest(address+path,"POST");
            r.uploadHandler=new UploadHandlerRaw(body);
            r.downloadHandler=new DownloadHandlerBuffer();
            r.timeout=3;r.redirectLimit=0;
            r.certificateHandler = new PinnedRelay(relayIdentity);
            r.SetRequestHeader("X-P09","1");
            r.SetRequestHeader("Content-Type",path=="/frame"?"image/jpeg":"application/json");
            string auth = !string.IsNullOrEmpty(overrideCastToken) ? overrideCastToken : token;
            if(!string.IsNullOrEmpty(auth))r.SetRequestHeader("X-Cast",auth);
            return r;
        }
        static byte[] Json(object x){return Encoding.UTF8.GetBytes(JsonUtility.ToJson(x));}
        bool Denied(UnityWebRequest r){return r.responseCode==403||r.responseCode==410;}

        bool ActivateGrantedStream(string grantedToken, string grantedMode)
        {
            if(string.IsNullOrEmpty(grantedToken)||string.IsNullOrEmpty(grantedMode))
            { StopCast("no-grant"); return false; }
            token=grantedToken;State=grantedMode;heartbeat=window=Now;
            if(grantedMode=="jpeg"&&SystemInfo.supportsAsyncGPUReadback){
                jpeg=new JpegSink();policy=new CastPolicy(sourceHeight,true);
            }else if(grantedMode=="rtc"){
#if STEM_CAST_WEBRTC
                attempts=0;negotiating=changingTransport=false;
                try{
                    if(ownWebRtcUpdate)rtcPump=StartCoroutine(Unity.WebRTC.WebRTC.Update());
                    Connect();
                }catch(Exception){SwitchToJpeg();}
#else
                StopCast("select-jpeg");return false;
#endif
            }else{StopCast("unsupported");return false;}
            if(!running)return false;
            Active=true;began=Now;
            StartCoroutine(Guard(Ping(),generation));
            return true;
        }

        static string RandomHex(int size)
        {
            var bytes = new byte[size];
            using var rng = RandomNumberGenerator.Create();
            rng.GetBytes(bytes);
            return BitConverter.ToString(bytes).Replace("-", "").ToLowerInvariant();
        }

        static IPAddress WifiGateway()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
                using var context = activity.Call<AndroidJavaObject>("getApplicationContext");
                using var wifi = context.Call<AndroidJavaObject>("getSystemService", "wifi");
                using var dhcp = wifi?.Call<AndroidJavaObject>("getDhcpInfo");
                if (dhcp != null) return CastLanDiscovery.AndroidGateway(dhcp.Get<int>("gateway"));
            }
            catch(Exception) { /* Some ROMs restrict DHCP metadata. Use interface broadcasts instead. */ }
#endif
            return null;
        }

        IEnumerator Pair(bool requestAura)
        {
            string nonce = RandomHex(16), pin = null, challenge = null;
            byte[] probe = Encoding.ASCII.GetBytes("LK53 " + nonce);
            var destinations = new List<IPAddress>();
            var remote = new IPEndPoint(IPAddress.Any,0);
            discovery = new UdpClient(0) { EnableBroadcast=true };
            discovery.Client.Blocking=false;
            double deadline=Now+18, next=0, refreshRoutes=0;
            while (running && Now<deadline && relayIdentity==null)
            {
                if (Now>=next)
                {
                    next=Now+1;
                    if (Now>=refreshRoutes)
                    {
                        refreshRoutes=Now+4;
                        destinations=CastLanDiscovery.Targets(WifiGateway());
                    }
                    foreach (var destination in destinations)
                    {
                        try { discovery.Send(probe,probe.Length,new IPEndPoint(destination,8798)); }
                        catch(SocketException) { /* Other LAN routes remain usable. */ }
                    }
                }
                for (int n=0;n<4 && discovery.Available>0;n++)
                {
                    byte[] data;
                    try { data=discovery.Receive(ref remote); } catch(SocketException) { break; }
                    if (remote.Port!=8798 || data.Length!=135) continue;
                    var parts=Encoding.ASCII.GetString(data).Split(' ');
                    if (parts.Length!=4 || parts[0]!="LK53" || parts[1]!=nonce || parts[3].Length!=32) continue;
                    string ip=remote.Address.ToString();
                    address="https://"+ip+":8797";
                    if(!Endpoint(address))continue;
                    relayIdentity=I10LanTrust.Candidate(ip,parts[2]);
                    if(relayIdentity==null)continue;
                    pin=parts[2];challenge=parts[3];break;
                }
                yield return new WaitForSecondsRealtime(.08f);
            }
            discovery.Close();discovery=null;
            if(relayIdentity==null){StopCast("no-private-lan");yield break;}
            secret=RandomHex(32);
            var payload=new DesktopPairingProtocol.DesktopRequestPayload {
                challenge=challenge, device=SystemInfo.deviceModel, aura=requestAura
            };
#if STEM_CAST_WEBRTC
            payload.rtc=true;
#endif
            for(int retry=0;retry<3 && pendingId==null;retry++)
            {
                using var req=Post("/desktop/discover",Json(payload),secret);
                yield return req.SendWebRequest();
                if(req.result==UnityWebRequest.Result.Success)
                {
                    var reply=JsonUtility.FromJson<DesktopPairingProtocol.DesktopRequestReply>(req.downloadHandler.text);
                    if(reply?.status=="pending" && reply.request?.Length==32)pendingId=reply.request;
                }
                else if(req.responseCode>=400){StopCast(req.responseCode==409?"pair-busy":"pair-denied");yield break;}
            }
            if(pendingId==null){StopCast("discovery-tls");yield break;}
            DesktopPairingProtocol.ShowMark(pin,secret,pendingId);
            State="waiting-laptop";
            double pollDeadline=Now+60;
            while (running && Now<pollDeadline)
            {
                bool confirmed=DesktopPairingProtocol.Confirmed;
                var proof=new DesktopPairingProtocol.PollPayload { id=pendingId, confirmed=confirmed };
                using (var pollReq=Post("/desktop/poll",Json(proof),secret))
                {
                    yield return pollReq.SendWebRequest();
                    DesktopPairingProtocol.DesktopPollReply pollReply = null;
                    if (pollReq.result == UnityWebRequest.Result.Success && !string.IsNullOrEmpty(pollReq.downloadHandler.text))
                        pollReply = JsonUtility.FromJson<DesktopPairingProtocol.DesktopPollReply>(pollReq.downloadHandler.text);

                    var decision = DesktopPairingProtocol.EvaluatePollResponse(pollReq.responseCode, pollReply);
                    if (decision == DesktopPairingProtocol.PollDecision.Rejected)
                    {
                        StopCast("desktop-rejected");
                        yield break;
                    }
                    if (decision == DesktopPairingProtocol.PollDecision.ExpiredOrLost)
                    {
                        StopCast("request-expired");
                        yield break;
                    }
                    if (decision == DesktopPairingProtocol.PollDecision.Accepted)
                    {
                        if (!confirmed || !DesktopPairingProtocol.Confirmed || !Application.isFocused)
                        { StopCast("trust-required"); yield break; }
                        DesktopPairingProtocol.ClearMark();
                        pendingId=secret=null;
                        if (!ActivateGrantedStream(pollReply.token, pollReply.mode))
                            yield break;
                        if (pollReply.auraRequested && wantsDesktopAura && I10Classroom.AuraOptInRequested)
                        {
                            relayIdentity.ApproveForAura();
                            StartCoroutine(Guard(PollDesktopAura(), generation));
                        }
                        else
                            desktopAura.RevokeAuraOnly("opt-out");
                        yield break;
                    }
                }
                yield return new WaitForSecondsRealtime(0.75f);
            }
            if (running && !Active)
                StopCast("request-timeout");
        }

        IEnumerator PollDesktopAura()
        {
            while (Active && running)
            {
                if (!wantsDesktopAura || !I10Classroom.AuraOptInRequested)
                {
                    desktopAura.RevokeAuraOnly("opt-out");
                    yield break;
                }
                using (var r = Post("/desktop/aura-status", Encoding.UTF8.GetBytes("{}")))
                {
                    yield return r.SendWebRequest();
                    DesktopPairingProtocol.DesktopAuraStatusReply statusReply = null;
                    if (r.result == UnityWebRequest.Result.Success && !string.IsNullOrEmpty(r.downloadHandler.text))
                        statusReply = JsonUtility.FromJson<DesktopPairingProtocol.DesktopAuraStatusReply>(r.downloadHandler.text);

                    if (statusReply != null && statusReply.aura && statusReply.auraOrigin != "https://" + new Uri(address).Host + ":8788")
                    { desktopAura.RevokeAuraOnly(); yield break; }
                    var outcome = desktopAura.ApplyAuraStatus(r.responseCode, statusReply, wantsDesktopAura && I10Classroom.AuraOptInRequested);
                    if (outcome == DesktopPairingProtocol.AuraSyncOutcome.SourceDenied)
                        yield break;
                }
                yield return new WaitForSecondsRealtime(1.0f);
            }
        }
        IEnumerator Ping()
        {
            while(Active){
                using(var r=Post("/status",Encoding.UTF8.GetBytes("{}"))){
                    yield return r.SendWebRequest();
                    if(Denied(r)){StopCast("revoked");yield break;}
                    if(r.result==UnityWebRequest.Result.Success){
                        var status=JsonUtility.FromJson<Status>(r.downloadHandler.text);
                        // Preserve the PIN-bound grant across a short outage; restart the composite
                        // watchdog only on authenticated control recovery.
                        if (!CanCapture) { latest=-1; began=Now; }
                        Viewers=status.count;RelayLive=status.live;heartbeat=Now;
                    }else RelayLive=false;
                }
                yield return new WaitForSecondsRealtime(1);
            }
        }
#if STEM_CAST_WEBRTC
        void SwitchToJpeg()
        {
            if(changingTransport||!running||jpeg!=null)return;
            if(!SystemInfo.supportsAsyncGPUReadback){StopCast("no-encoder");return;}
            changingTransport=true;negotiating=false;
            if(negotiation!=null){StopCoroutine(negotiation);negotiation=null;}
            if(rtcPump!=null){StopCoroutine(rtcPump);rtcPump=null;}
            try{rtc?.Dispose();}catch(Exception){}rtc=null;
            StartCoroutine(Guard(ChangeTransport(),generation));
        }
        IEnumerator ChangeTransport()
        {
            for(int retry=0;retry<3;retry++){
                using var req=Post("/desktop/jpeg",Encoding.UTF8.GetBytes("{}"));
                yield return req.SendWebRequest();
                if(Denied(req)){StopCast("revoked");yield break;}
                if(req.result==UnityWebRequest.Result.Success &&
                    JsonUtility.FromJson<Fallback>(req.downloadHandler.text)?.mode=="jpeg"){
                    jpeg=new JpegSink();policy=new CastPolicy(sourceHeight,true);
                    changingTransport=false;State="jpeg";RelayLive=false;window=heartbeat=Now;
                    nFrames=nCaptured=nUploaded=lastDropped=networkDropped=0;uploadBytes=0;
                    yield break;
                }
                yield return new WaitForSecondsRealtime(.35f);
            }
            StopCast("transport-timeout");
        }
        void Connect()
        {
            if(attempts>=4){SwitchToJpeg();return;}
            if(negotiation!=null){StopCoroutine(negotiation);negotiation=null;}
            rtc?.Dispose();rtc=new RtcSink();connectedAt=-1;attemptStart=Now;
            // No high bitrate carries over onto a newly negotiated path.
            policy=new CastPolicy(sourceHeight);RelayLive=false;
            try{rtc.Open(sourceHeight,Requested,attempts>=2);}catch(Exception){SwitchToJpeg();return;}attempts++;negotiating=true;
            negotiation=StartCoroutine(Guard(Negotiate(),generation));
        }
        IEnumerator Exchange(string sdp,Action<string> reply)
        {
            using(var r=Post("/rtc",Json(new Signal{sdp=sdp}))){
                yield return r.SendWebRequest();
                if(Denied(r)){StopCast("revoked");yield break;}
                if(r.result==UnityWebRequest.Result.Success)reply(JsonUtility.FromJson<Signal>(r.downloadHandler.text).sdp);
            }
        }
        IEnumerator Negotiate()
        {
            var it=rtc.Negotiate(Exchange);
            try{while(it.MoveNext())yield return it.Current;}finally{(it as IDisposable)?.Dispose();}
            negotiating=false;negotiation=null;
            if(running && rtc!=null && rtc.Ready){rtc.Apply(Requested);if(rtc.Limited)SwitchToJpeg();}
        }
#endif
        // Invoke after W08's single-view composite, before lens warp. Input is borrowed for this call.
        public bool Submit(RenderTexture mono,long seq,double timestampMs,bool preWarpMono,bool permitted)
        {
            if(!Active)return false;
            if(!permitted||!preWarpMono){StopCast("scope-lost");return false;}
            if(!mono||!mono.IsCreated()||mono.height!=sourceHeight||mono.width*9!=mono.height*16||
                mono.dimension!=UnityEngine.Rendering.TextureDimension.Tex2D||mono.antiAliasing!=1)return false;
            double now=Now;
            if(!CanCapture || !gate.Take(seq,timestampMs,now*1000,Requested.Fps))return false;
            latest=now;
            try{
                if(jpeg!=null){int q=Requested.Fps==15?80:Requested.Fps==10?72:62;if(!jpeg.Capture(mono,seq,now,uploading,q,Requested.Height))return false;}
#if STEM_CAST_WEBRTC
                else if(rtc!=null)rtc.Capture(mono);else return false;
#endif
                nCaptured++;return true;
            }catch(Exception){StopCast("copy-error");return false;}
        }
        IEnumerator Upload(byte[] frame,long seq)
        {
            double started=Now;
            using(var r=Post("/frame",frame)){
                r.SetRequestHeader("X-Seq",seq.ToString(System.Globalization.CultureInfo.InvariantCulture));
                yield return r.SendWebRequest();uploading=false;
                if(Denied(r))StopCast("revoked");
                else if(r.result!=UnityWebRequest.Result.Success)networkDropped++;
                else{nUploaded++;uploadBytes+=frame.Length;jpegUploadMs=Math.Max(jpegUploadMs,(Now-started)*1000);}
            }
        }
        void Update()
        {
            if(!Active)return;
            try{Step();}catch(Exception){StopCast("update-error");}
        }
        void Step()
        {
            double now=Now;
            if(now-heartbeat>4)RelayLive=false;
            if(now-heartbeat>20){StopCast("control-timeout");return;}
            if(CanCapture && now-(latest<0?began:latest)>2){StopCast("missing-composite");return;}
#if STEM_CAST_WEBRTC
            if(changingTransport)return;
            if(rtc!=null){
                if(negotiating && now-attemptStart>9 && now-heartbeat<4){Connect();if(!Active||rtc==null)return;}
                if(rtc.Connected){
                    if(connectedAt<0)connectedAt=now;
                    if(RelayLive){attempts=0;connectedAt=now;}
                    else if(!negotiating&&now-connectedAt>4&&now-heartbeat<3)Connect();
                    attemptStart=now;
                }
                else if(!negotiating&&now-attemptStart>(rtc.Failed?1.2:3.5)&&now-heartbeat<4)Connect();
                if(!Active)return;
            }
#endif
            if(jpeg!=null){
                long seq;
                byte[] frame=jpeg.Poll(now,!uploading&&CanCapture,out seq);
                if(frame!=null){uploading=true;StartCoroutine(Guard(Upload(frame,seq),generation));}
            }
            if(nFrames<samples.Length)samples[nFrames++]=Time.unscaledDeltaTime*1000;
            double elapsed=now-window;
            if(elapsed<1)return;
            int thermal=heat.Read();
            double capacity=LinkCapacityMbps;
#if STEM_CAST_WEBRTC
            if(rtc!=null)
            {
                double measured=rtc.Capacity(now);
                if(measured>0)capacity=capacity>=0&&capacity<double.PositiveInfinity?Math.Min(capacity,measured):measured;
                if(rtc.Connected&&!rtc.Measuring)StartCoroutine(Guard(rtc.MeasureCapacity(),generation));
            }
#endif
            Array.Sort(samples,0,nFrames);
            double p95=samples[(nFrames*95-1)/100];
            int dropped=networkDropped+(jpeg?.Dropped??0);
            if(lowMemory){StopCast("memory");return;}
#if STEM_CAST_WEBRTC
            int previous=Requested.Kbps;
#endif
            double age=jpeg==null?-1:Math.Max(jpeg.AgeMs,jpegUploadMs);
            policy.Observe(now,thermal,p95,XrBudgetMs,capacity,dropped-lastDropped,lowMemory,age,jpeg!=null&&nUploaded>0,nUploaded/elapsed,uploadBytes*8/elapsed/1e6);
            jpeg?.ResetWindow();uploadBytes=0;
            if(policy.Stopped){StopCast(policy.Reason);return;}
#if STEM_CAST_WEBRTC
            if(rtc!=null&&Requested.Kbps!=previous){
                rtc.Apply(Requested);
                if(rtc.Limited){SwitchToJpeg();return;}
            }
#endif
            Sample?.Invoke(FormattableString.Invariant(
                $"[P09] xrUpdate={nFrames/elapsed:F1} p95ms={p95:F1} input={nCaptured/elapsed:F1} thermal={thermal} unityBytes={Profiler.GetTotalAllocatedMemoryLong()} managedBytes={GC.GetTotalMemory(false)} viewers={Viewers} live={RelayLive} kbps={Requested.Kbps} targetFps={Requested.Fps} drop={dropped-lastDropped} requestH={Requested.Height} reason={policy.Reason}"));
            lastDropped=dropped;window=now;nFrames=nCaptured=nUploaded=0;jpegUploadMs=-1;lowMemory=false;
        }
        public void StopCast(string reason="user")
        {
            if(!running)return;
            running=Active=RelayLive=false;generation++;State=reason;
            Application.lowMemory-=MemoryWarning;
            StopAllCoroutines();
            discovery?.Close();discovery=null;
            DesktopPairingProtocol.ClearMark();
            I10Classroom.AuraOptInRequested=false;
            try{
                if(pendingId!=null && secret!=null){
                    var cancel=Post("/desktop/cancel",Json(new DesktopPairingProtocol.PollPayload{id=pendingId}),secret);
                    cancel.SendWebRequest().completed+=_=>cancel.Dispose();
                }else if(!string.IsNullOrEmpty(token)){
                    var r=Post("/stop",Encoding.UTF8.GetBytes("{}"));
                    var op=r.SendWebRequest();op.completed+=_=>r.Dispose();
                }
            }catch(Exception){ /* relay still expires stale source */ }
            desktopAura.ResetSession();
            relayIdentity?.Forget();relayIdentity=null;address=pendingId=secret=null;
            wantsDesktopAura = false;
            token=null;
#if STEM_CAST_WEBRTC
            negotiation=rtcPump=null;negotiating=changingTransport=false;
            try{rtc?.Dispose();}catch(Exception){State="rtc-cleanup";}rtc=null;
#endif
            try{jpeg?.Dispose();}catch(Exception){State="jpeg-cleanup";}jpeg=null;
            try{heat.Dispose();}catch(Exception){State="thermal-cleanup";}
            policy?.End(reason);owner=null;Viewers=0;
        }
        void OnApplicationPause(bool pause){if(pause)StopCast("pause");}
        void OnApplicationFocus(bool focus){if(!focus)StopCast("focus");}
        void OnDisable(){StopCast("disabled");}
    }
}
#endif
