#if (UNITY_EDITOR || DEVELOPMENT_BUILD) && STEM_CAST_WEBRTC
using System;
using System.Collections;
using System.Linq;
using UnityEngine;
using Unity.WebRTC;

namespace Stem.Cast
{
    internal sealed class RtcSink : IDisposable
    {
        RenderTexture target;
        VideoStreamTrack track;
        RTCPeerConnection pc;
        RTCRtpSender sender;
        public bool Connected { get {return pc!=null && pc.ConnectionState==RTCPeerConnectionState.Connected;} }
        public bool Failed { get {return pc==null||pc.ConnectionState==RTCPeerConnectionState.Failed||pc.ConnectionState==RTCPeerConnectionState.Closed;} }
        double capacityMbps=-1, capacityAt=-1;
        public bool Measuring {get;private set;}
        public double Capacity(double now) => Connected && capacityAt>=0 && now>=capacityAt &&
            now-capacityAt<=3 ? capacityMbps : -1;
        public bool Ready {get;private set;}
        public bool Limited {get;private set;}
        public void Open(int maxH,CastProfile p,bool vp8)
        {
            target=new RenderTexture(maxH*16/9,maxH,0,WebRTC.GetSupportedGraphicsFormat(SystemInfo.graphicsDeviceType));
            if(!target.Create())throw new InvalidOperationException("RT creation");
            var prev=RenderTexture.active;
            try{RenderTexture.active=target;GL.Clear(false,true,Color.black);}finally{RenderTexture.active=prev;}
            var config=new RTCConfiguration{iceServers=new RTCIceServer[0]};
            pc=new RTCPeerConnection(ref config);
            track=new VideoStreamTrack(target);
            var tr=pc.AddTransceiver(track,new RTCRtpTransceiverInit{
                direction=RTCRtpTransceiverDirection.SendOnly,
                sendEncodings=new[]{new RTCRtpEncodingParameters{active=true,maxBitrate=(ulong)p.Kbps*1000,
                    maxFramerate=(uint)p.Fps,scaleResolutionDownBy=(double)maxH/p.Height}}
            });
            sender=tr.Sender;
            var usable=RTCRtpSender.GetCapabilities(TrackKind.Video).codecs.Where(c=>
                c.mimeType=="video/VP8" || (!vp8 && c.mimeType=="video/H264" &&
                (c.sdpFmtpLine??"").Contains("packetization-mode=1"))).OrderBy(c=>c.mimeType=="video/H264"?0:1).ToArray();
            if(usable.Length==0||tr.SetCodecPreferences(usable)!=RTCErrorType.None)
                throw new InvalidOperationException("Codec unavailable");
        }
        public IEnumerator Negotiate(Func<string,Action<string>,IEnumerator> exchange)
        {
            var offer=pc.CreateOffer();yield return offer;
            if(offer.IsError)yield break;
            var desc=offer.Desc;var local=pc.SetLocalDescription(ref desc);yield return local;
            if(local.IsError)yield break;
            double end=Time.realtimeSinceStartupAsDouble+2;
            while(pc.GatheringState!=RTCIceGatheringState.Complete && Time.realtimeSinceStartupAsDouble<end)yield return null;
            string sdp=null;
            var call=exchange(pc.LocalDescription.sdp,x=>sdp=x);
            try{while(call.MoveNext())yield return call.Current;}finally{(call as IDisposable)?.Dispose();}
            if(string.IsNullOrEmpty(sdp))yield break;
            var answer=new RTCSessionDescription{type=RTCSdpType.Answer,sdp=sdp};
            var remote=pc.SetRemoteDescription(ref answer);yield return remote;
            Ready=!remote.IsError;
        }
        public IEnumerator MeasureCapacity()
        {
            var connection=pc;
            if(connection==null||!Connected||Measuring)yield break;
            Measuring=true;
            RTCStatsReportAsyncOperation operation=null;
            try{operation=connection.GetStats();}catch(Exception){ }
            if(operation==null){Measuring=false;capacityMbps=capacityAt=-1;yield break;}
            yield return operation;
            double measured=-1;
            try
            {
                if(!operation.IsError)
                {
                    using(var report=operation.Value)
                    {
                        if(report!=null&&pc==connection&&Connected)
                        {
                            string selected=null;
                            bool ambiguous=false;
                            foreach(var stat in report.Stats.Values)
                                if(stat is RTCTransportStats && stat.Dict.TryGetValue("selectedCandidatePairId",out var id) && id is string pairId)
                                {
                                    if(selected!=null && selected!=pairId)ambiguous=true;
                                    selected=pairId;
                                }
                            if(!ambiguous&&!string.IsNullOrEmpty(selected)&&report.Stats.TryGetValue(selected,out var selectedStat)&&
                                selectedStat is RTCIceCandidatePairStats pair)
                            {
                                double bps=pair.availableOutgoingBitrate;
                                if(bps>0&&bps<double.PositiveInfinity)measured=bps/1000000;
                            }
                        }
                    }
                }
            }
            catch(Exception){ }
            if(pc==connection)
            {
                capacityMbps=measured;
                capacityAt=Time.realtimeSinceStartupAsDouble;
                Measuring=false;
            }
        }
        public void Apply(CastProfile p)
        {
            if(!Ready)return;
            var cfg=sender.GetParameters();
            if(cfg.encodings==null||cfg.encodings.Length!=1){Limited=true;return;}
            cfg.encodings[0].active=true;cfg.encodings[0].maxBitrate=(ulong)p.Kbps*1000;
            cfg.encodings[0].maxFramerate=(uint)p.Fps;
            cfg.encodings[0].scaleResolutionDownBy=(double)target.height/p.Height;
            Limited=sender.SetParameters(cfg).errorType!=RTCErrorType.None;
        }
        public void Capture(Texture source){if(target)Graphics.Blit(source,target);}
        public void Dispose()
        {
            Ready=false;Measuring=false;capacityMbps=capacityAt=-1;
            var oldPc=pc;var oldTrack=track;var oldTarget=target;
            pc=null;track=null;sender=null;target=null;
            // Package 3.0.0 Dispose also calls Close and releases the transceivers.
            try{oldPc?.Dispose();}
            finally{
                try{oldTrack?.Dispose();}
                finally{if(oldTarget)UnityEngine.Object.Destroy(oldTarget);}
            }
        }
    }
}
#endif
