using System;
using System.Threading.Tasks;
using Unity.Collections;
using Unity.InferenceEngine;
namespace AuraHands {
    // Main thread only. One instance per session. Dispose before changing camera owner.
    public sealed class I10FrameBridge : IDisposable {
        readonly RgbPipeline pipe;
        readonly string session;
        long seq;
        bool closed;
        public Task Work=>pipe.Work;
        public bool Busy=>pipe.Busy;
        public long BusyMs=>pipe.BusyMs;
        public long Replaced=>pipe.Replaced;
        public Exception Error=>pipe.Error;
        public long Delivered=>pipe.Delivered;
        public long Stale=>pipe.Stale;
        public double DetectorMs=>pipe.DetectorMs;
        public double FirstMs=>pipe.FirstMs;
        public double SecondMs=>pipe.SecondMs;
        public int HandsSeen=>pipe.HandsSeen;
        public bool HasCapture=>!closed && pipe.HasCapture;
        public bool TrySeenAim(Side hand,out System.Numerics.Vector2 uv,out long stamp) {
            uv=default; stamp=-1;
            return !closed && pipe.TrySeenAim(hand,out uv,out stamp);
        }
        public int DetectedHands=>pipe.DetectedHands;
        public int PeakRawHands=>pipe.PeakRawHands;
        public float FirstConfidence=>pipe.FirstConfidence;
        public float SecondConfidence=>pipe.SecondConfidence;
        internal Func<long,bool> ExposureValid { set => pipe.ExposureValid=value; }
        public Action<long> BeforeSubmit { set => pipe.BeforeSubmit=value; }
        public I10FrameBridge(string sessionId,IPlus host,ModelAsset palms,ModelAsset landmarks,Func<long> nowMs,BackendType backend) {
            if(host==null || nowMs==null || string.IsNullOrEmpty(sessionId))throw new ArgumentException();
            session=sessionId;
            var sink=new H09Adapter();
            sink.Start(session,host);
            var models=new UnityModels(palms,landmarks,backend);
            try { pipe=new RgbPipeline(models,sink,nowMs,25,180); }
            catch {models.Dispose();sink.Stop(nowMs());throw;}
        }
        public bool Offer(long timestampMs,NativeArray<byte> rgba,int w,int h,ImageMap map) =>
            !closed && pipe.Offer(session,++seq,timestampMs,rgba,w,h,map);
        public void Tick(){if(!closed)pipe.Pump();}
        public void Suspend(){if(!closed)pipe.Suspend();}
        public void TrackLesson(LessonGate lesson) { if (!closed) pipe.TrackLesson(lesson); }
        public void Dispose(){if(closed)return;closed=true;pipe.Dispose();}
    }
}
