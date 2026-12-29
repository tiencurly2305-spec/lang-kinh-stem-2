#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Text;
using System.Net;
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
        [Serializable] class Ticket {public string token=null,mode=null;}
        [Serializable] class Code {public string code;}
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
        readonly AndroidHeat heat=new AndroidHeat();
        int generation,sourceHeight,nFrames,nCaptured,lastDropped,networkDropped,nUploaded;
        double began,latest,window,heartbeat,jpegUploadMs=-1;
        bool uploading,lowMemory,running;
        readonly float[] samples=new float[256];
        JpegSink jpeg;
#if STEM_CAST_WEBRTC
        RtcSink rtc;
        bool negotiating;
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
               !Endpoint(relay)||code==null||code.Length!=8||(height!=720&&height!=1080&&height!=1440))return false;
            foreach(char ch in code)if(ch<'0'||ch>'9')return false;
            relayIdentity = I10LanTrust.For(new Uri(relay), 8797);
            if (relayIdentity == null) return false;
            desktopAura.ResetSession();
            wantsDesktopAura = requestAura;
            owner=this;running=true;generation++;address=relay.TrimEnd('/');sourceHeight=height;
            nFrames=nCaptured=lastDropped=networkDropped=nUploaded=0;jpegUploadMs=-1;uploading=lowMemory=false;
            began=window=Now;latest=-1;State="pairing";Viewers=0;
            gate=new FrameGate();policy=new CastPolicy(height);
            Application.lowMemory+=MemoryWarning;
            StartCoroutine(Guard(Pair(code, requestAura),generation));return true;
        }
        void MemoryWarning(){lowMemory=true;}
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
                jpeg=new JpegSink();policy=new CastPolicy(720,true);
            }else if(grantedMode=="rtc"){
#if STEM_CAST_WEBRTC
                attempts=0;negotiating=false;
                if(ownWebRtcUpdate)StartCoroutine(Unity.WebRTC.WebRTC.Update());
                Connect();
#else
                StopCast("select-jpeg");return false;
#endif
            }else{StopCast("unsupported");return false;}
            if(!running)return false;
            Active=true;began=Now;
            StartCoroutine(Guard(Ping(),generation));
            return true;
        }

        IEnumerator Pair(string code, bool requestAura)
        {
            // C08.15 Desktop 2.0 handshake: POST /desktop/request -> poll /desktop/poll -> optional /desktop/aura-status.
            // Falls back to manual legacy /pair ONLY if the relay returns HTTP 404 (standalone pre-C08.14 relay without /desktop/*).
            string requestId = null;
            int waitSeconds = 60;
            bool fallbackToLegacyPair = false;
            using(var req = Post("/desktop/request", Json(new DesktopPairingProtocol.DesktopRequestPayload { code = code, aura = requestAura })))
            {
                yield return req.SendWebRequest();
                if (req.responseCode == 404)
                {
                    fallbackToLegacyPair = true;
                }
                else if (req.result != UnityWebRequest.Result.Success)
                {
                    StopCast(req.responseCode == 403 ? "pair-denied" : req.responseCode == 409 ? "pair-busy" : "pair-failed");
                    yield break;
                }
                else
                {
                    var reply = JsonUtility.FromJson<DesktopPairingProtocol.DesktopRequestReply>(req.downloadHandler.text);
                    if (reply == null || string.IsNullOrEmpty(reply.request))
                    {
                        StopCast("pair-failed");
                        yield break;
                    }
                    requestId = reply.request;
                    if (reply.seconds > 0) waitSeconds = Mathf.Clamp(reply.seconds, 5, 65);
                }
            }

            if (fallbackToLegacyPair)
            {
                // Manual legacy /pair never grants AURA.
                desktopAura.ResetSession();
                using(var r=Post("/pair",Json(new Code{code=code}))){
                    yield return r.SendWebRequest();
                    if(r.result!=UnityWebRequest.Result.Success){StopCast("pair-failed");yield break;}
                    var t=JsonUtility.FromJson<Ticket>(r.downloadHandler.text);
                    if(t==null||!ActivateGrantedStream(t.token, t.mode))yield break;
                }
                yield break;
            }

            State = "waiting-laptop";
            double pollDeadline = Now + waitSeconds;
            while (running && Now < pollDeadline)
            {
                using (var pollReq = Post("/desktop/poll", Encoding.UTF8.GetBytes("{}"), overrideCastToken: requestId))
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
                        if (!ActivateGrantedStream(pollReply.token, pollReply.mode))
                            yield break;
                        if (pollReply.auraRequested && wantsDesktopAura && I10Classroom.AuraOptInRequested)
                            StartCoroutine(Guard(PollDesktopAura(), generation));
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
                        Viewers=status.count;RelayLive=status.live;heartbeat=Now;
                    }else RelayLive=false;
                }
                yield return new WaitForSecondsRealtime(1);
            }
        }
#if STEM_CAST_WEBRTC
        void Connect()
        {
            if(attempts>=5){StopCast("retry-exhausted");return;}
            if(negotiation!=null){StopCoroutine(negotiation);negotiation=null;}
            rtc?.Dispose();rtc=new RtcSink();connectedAt=-1;attemptStart=Now;
            // No high bitrate carries over onto a newly negotiated path.
            policy=new CastPolicy(sourceHeight);RelayLive=false;
            rtc.Open(sourceHeight,Requested,attempts>=2);attempts++;negotiating=true;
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
            if(running && rtc.Ready){rtc.Apply(Requested);if(rtc.Limited)StopCast("encoder-limit");}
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
            if(!gate.Take(seq,timestampMs,now*1000,Requested.Fps))return false;
            latest=now;
            if(now-heartbeat>4)return false;
            try{
                if(jpeg!=null){int q=Requested.Fps==15?80:Requested.Fps==10?72:62;if(!jpeg.Capture(mono,seq,now,uploading,q))return false;}
#if STEM_CAST_WEBRTC
                else rtc.Capture(mono);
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
                else{nUploaded++;jpegUploadMs=Math.Max(jpegUploadMs,(Now-started)*1000);}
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
            if(now-(latest<0?began:latest)>2){StopCast("missing-composite");return;}
#if STEM_CAST_WEBRTC
            if(rtc!=null){
                if(negotiating && now-attemptStart>9 && now-heartbeat<4){Connect();if(!Active)return;}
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
                byte[] frame=jpeg.Poll(now,!uploading&&now-heartbeat<4,out seq);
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
            if(lowMemory && Requested.Height==720){StopCast("memory");return;}
#if STEM_CAST_WEBRTC
            int previous=Requested.Kbps;
#endif
            double age=jpeg==null?-1:Math.Max(jpeg.AgeMs,jpegUploadMs);
            policy.Observe(now,thermal,p95,XrBudgetMs,capacity,dropped-lastDropped,lowMemory,age,jpeg!=null&&nUploaded>0);
            if(policy.Stopped){StopCast(policy.Reason);return;}
#if STEM_CAST_WEBRTC
            if(rtc!=null&&Requested.Kbps!=previous){
                rtc.Apply(Requested);
                if(rtc.Limited){StopCast("encoder-limit");return;}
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
            try{
                if(!string.IsNullOrEmpty(token)){
                    var r=Post("/stop",Encoding.UTF8.GetBytes("{}"));
                    var op=r.SendWebRequest();op.completed+=_=>r.Dispose();
                }
            }catch(Exception){ /* relay still expires stale source */ }
            desktopAura.ResetSession();
            wantsDesktopAura = false;
            token=null;
#if STEM_CAST_WEBRTC
            negotiation=null;negotiating=false;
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
