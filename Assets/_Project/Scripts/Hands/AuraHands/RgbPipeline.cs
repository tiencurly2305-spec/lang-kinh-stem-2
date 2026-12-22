// H09: sequential ROI reuse from HandTracker / PinchSensor. No camera, no GPU readback in Update.
using System;
using System.Diagnostics;
using System.Threading.Tasks;
using CardboardXR.Hands;
using Unity.Collections;
using UnityEngine;

namespace AuraHands {
    public interface IModels : IDisposable {
        Task Detect(float[] input,float[] boxes,float[] scores);
        Task Landmarks(float[] input,float[] xyZ,float[] presence,float[] right);
    }
    public sealed class RgbPipeline : IDisposable {
        // Crop geometry may seed a fresh inference across one slow pass.
        // Only the current exposure can produce a gesture.
        const int MaxRegionGapMs = 320;
        sealed class Slot : IDisposable {
            public NativeArray<byte> bytes;
            public int w,h;
            public long t,seq;
            public ImageMap map;
            public void Dispose() { if(bytes.IsCreated) bytes.Dispose(); }
            public void Copy(NativeArray<byte> src,int width,int height,long frame,long time,ImageMap m) {
                if(!bytes.IsCreated || bytes.Length!=src.Length) {
                    Dispose(); bytes=new NativeArray<byte>(src.Length,Allocator.Persistent);
                }
                NativeArray<byte>.Copy(src,bytes,src.Length);
                w=width; h=height; seq=frame; t=time; map=m;
            }
        }
        readonly IModels models;
        readonly H09Adapter sink;
        readonly HandPipeline owner;
        readonly Func<long> clock;
        readonly Vector2[] anchors=PalmDecoder.CreateAnchors();
        readonly Palm[] palms=new Palm[2];
        readonly HandRegion[] regions=new HandRegion[2];
        readonly Vector2[] pixels=new Vector2[21];
        readonly Vector2[][] uv={new Vector2[21],new Vector2[21]};
        readonly float[] confidence=new float[2],rights=new float[2];
        readonly float[] det=new float[192*192*3],crop=new float[224*224*3];
        readonly float[] boxes=new float[2016*18],scores=new float[2016];
        readonly float[] joints=new float[63],presence=new float[1],side=new float[1];
        Slot active=new Slot(),pending=new Slot();
        int tracked,period,prevWidth,prevHeight;
        ImageMap previousMap;
        long latest=-1,time=-1,started=-1,nextDue,regionTime=-1;
        bool waiting,disposed,cleaned,advanced;
        public long Replaced {get;private set;}
        public long Stale {get;private set;}
        public long Delivered {get;private set;}
        public int HandsSeen => (owner.Left.Visibility==Visibility.Seen?1:0)+(owner.Right.Visibility==Visibility.Seen?1:0);
        public int DetectedHands {get;private set;}
        public int PeakRawHands {get;private set;}
        public float FirstConfidence {get;private set;}
        public float SecondConfidence {get;private set;}
        public Action<long> BeforeSubmit {get;set;}
        public void TrackLesson(LessonGate lesson) => lesson?.Tracking(owner);
        public double DetectorMs {get;private set;}
        public double FirstMs {get;private set;}
        public double SecondMs {get;private set;}
        public Exception Error {get;private set;}
        public bool Busy {get;private set;}
        public Task Work {get;private set;}=Task.CompletedTask;
        readonly int interval,age;
        // All public calls on Unity main thread. Clock and frame times share an epoch.
        public RgbPipeline(IModels models,H09Adapter sink,Func<long> monotonicMs,int hz=25,int maxAgeMs=180) {
            this.models=models??throw new ArgumentNullException(nameof(models));
            this.sink=sink??throw new ArgumentNullException(nameof(sink));
            owner=sink.Input??throw new InvalidOperationException("Start adapter first");
            clock=monotonicMs??throw new ArgumentNullException(nameof(monotonicMs));
            if(hz<1 || hz>60 || maxAgeMs<1 || maxAgeMs>250) throw new ArgumentOutOfRangeException();
            interval=1000/hz; age=maxAgeMs;
        }
        public bool Offer(string session,long seq,long timestampMs,NativeArray<byte> rgba,
                          int width,int height,ImageMap map) {
            if(disposed || sink.Input!=owner || owner.Session!=session || seq<=latest || timestampMs<=time ||
               width<32 || height<32 || width>8192 || height>8192 || !rgba.IsCreated ||
               rgba.Length!=4*width*height || !map.Valid) return false;
            long now=clock();
            if(now<timestampMs || now-timestampMs>age) { Stale++; return false; }
            if(waiting) Replaced++;
            pending.Copy(rgba,width,height,seq,timestampMs,map);
            latest=seq; time=timestampMs; waiting=true;
            return true;
        }
        // One inference in flight, one replaceable slot. Never wait on this task in Update.
        public void Pump() {
            if(disposed || sink.Input!=owner) return;
            long now=clock();
            sink.Tick(now);
            if(Busy || !waiting) return;
            // Advance at most one slot, only for a new camera exposure. Account for that
            // slot on the original schedule to avoid continuously increasing model load.
            bool early=now<nextDue;
            if(early && (advanced || interval<33 || interval>50 || now-started<16 ||
                !owner.NeedsReleaseSample || pending.t-owner.LastSample<16)) return;
            waiting=false;
            if(now-pending.t>age) { Stale++; return; }
            (active,pending)=(pending,active);
            advanced=early;
            nextDue=Math.Max(now,nextDue)+interval;
            started=now; Busy=true; Work=Process();
        }
        static float Probability(float v) => float.IsInfinity(v)?float.NaN:
            v<0 || v>1 ? PalmDecoder.Sigmoid(v) : v;
        async Task Process() {
            try {
                var f=active;
                bool search=tracked==0 || f.t-regionTime>MaxRegionGapMs ||
                    period>= (tracked==1?3:8) || f.w!=prevWidth || f.h!=prevHeight ||
                    f.map.Discontinuous(previousMap);
                previousMap=f.map;
                prevWidth=f.w; prevHeight=f.h;
                if (tracked == 0) FirstMs = SecondMs = 0;
                var sw=Stopwatch.StartNew();
                if(search) {
                    var fit=Letterbox.Fit(f.w,f.h,PalmDecoder.InputSize);
                    await Task.Run(()=>ImageSampler.SampleLetterbox(f.bytes,f.w,f.h,fit,det));
                    if(disposed) return;
                    await models.Detect(det,boxes,scores);
                    if(disposed) return;
                    tracked=TwoPalmDecoder.Decode(boxes,scores,anchors,.55f,.35f,palms);
                    for(int i=0;i<tracked;i++) regions[i]=HandRegion.FromPalm(palms[i],fit);
                    regionTime=f.t;
                    DetectorMs=sw.Elapsed.TotalMilliseconds;
                    period=0;
                    if(clock()-f.t>age) { Stale++; return; }
                }
                period++;
                int n=0;
                for(int i=0;i<tracked;i++) {
                    sw.Restart();
                    var roi=regions[i];
                    if(!(roi.size>1 && roi.size<Math.Max(f.w,f.h)*5 &&
                         Math.Abs(roi.center.x)<f.w*3 && Math.Abs(roi.center.y)<f.h*3)) continue;
                    await Task.Run(()=>ImageSampler.SampleRegion(f.bytes,f.w,f.h,roi,224,crop));
                    if(disposed) return;
                    await models.Landmarks(crop,joints,presence,side);
                    if(disposed) return;
                    if(i==0) FirstMs=sw.Elapsed.TotalMilliseconds;
                    else SecondMs=sw.Elapsed.TotalMilliseconds;
                    float c=Probability(presence[0]),r=Probability(side[0]);
                    if(!(c>=.5f && c<=1 && r>=0 && r<=1)) continue;
                    bool valid=true;
                    for(int j=0;j<21;j++) {
                        var p=roi.CropToImage(new Vector2(joints[j*3],joints[j*3+1])/224f);
                        if(!(Math.Abs(p.x)<f.w*2 && Math.Abs(p.y)<f.h*2)) {valid=false; break;}
                        pixels[j]=p;
                        uv[n][j]=new Vector2(p.x/f.w,p.y/f.h);
                    }
                    if(!valid) continue;
                    confidence[n]=c; rights[n]=r;
                    regions[n++]=HandRegion.FromLandmarks(pixels);
                }
                if(n<tracked) period=9;
                tracked=n;
                regionTime=f.t;
                PeakRawHands=Math.Max(n,PeakRawHands);
                // The regions can seed the next inference, but an old image never produces an intent.
                if(sink.Input!=owner || clock()-f.t>age) { Stale++; return; }
                DetectedHands=n;
                FirstConfidence=n>0?confidence[0]:0;
                SecondConfidence=n>1?confidence[1]:0;
                BeforeSubmit?.Invoke(f.t);
                if(sink.Submit(owner.Session,f.seq,f.t,f.map,
                    n>0?uv[0]:null,rights[0],confidence[0],
                    n>1?uv[1]:null,rights[1],confidence[1])) Delivered++;
            } catch(Exception e) {
                Error=e; disposed=true;
                if(sink.Input==owner) sink.Stop(clock());
            } finally {
                Busy=false;
                if(disposed) Cleanup();
            }
        }
        void Cleanup() {
            if(cleaned) return;
            cleaned=true;
            active.Dispose(); pending.Dispose(); models.Dispose();
        }
        public void Dispose() {
            disposed=true;
            if(sink.Input==owner) sink.Stop(clock());
            if(!Busy) Cleanup();
        }
    }
}
