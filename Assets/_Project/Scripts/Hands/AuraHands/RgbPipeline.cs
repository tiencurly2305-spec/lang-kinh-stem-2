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
        const int MaxRegionGapMs = 320;
        const int PairRefresh = 8, SingleRefresh = 3, RetryGapMs = 100;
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
        HandCounters Counts => owner.Counters;
        bool obsolete;
        ImageMap offeredMap;
        int offeredWidth,offeredHeight;
        readonly Func<long> clock;
        readonly Vector2[] anchors=PalmDecoder.CreateAnchors();
        readonly Palm[] palms=new Palm[2];
        readonly HandRegion[] regions=new HandRegion[2],nextRegions=new HandRegion[2];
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
        long authoritativeExposure=-1;
        bool waiting,disposed,cleaned,advanced;
        public long Replaced {get;private set;}
        public long Stale {get;private set;}
        public long Delivered {get;private set;}
        public bool HasCapture => !disposed && owner.HasCapture;
        // Observation-only recovery must never present an old exposure as a ray.
        public bool TrySeenAim(Side hand,out System.Numerics.Vector2 uv,out long stamp) {
            uv=default; stamp=-1;
            if(disposed || (hand!=Side.Left && hand!=Side.Right) ||
               authoritativeExposure!=owner.LastSample || authoritativeExposure<0) return false;
            long now=clock();
            if(now<authoritativeExposure || now-authoritativeExposure>=age) return false;
            var track=hand==Side.Left?owner.Left:owner.Right;
            if(track.Visibility!=Visibility.Seen || track.Last!=authoritativeExposure) return false;
            var point=track.Joint(8);
            if(!(point.X>=0 && point.X<=1 && point.Y>=0 && point.Y<=1)) return false;
            uv=point; stamp=authoritativeExposure;
            return true;
        }
        public int HandsSeen => (owner.Left.Visibility==Visibility.Seen?1:0)+(owner.Right.Visibility==Visibility.Seen?1:0);
        public int DetectedHands {get;private set;}
        public int PeakRawHands {get;private set;}
        public float FirstConfidence {get;private set;}
        public float SecondConfidence {get;private set;}
        internal Func<long,bool> ExposureValid;
        public Action<long> BeforeSubmit {get;set;}
        public void TrackLesson(LessonGate lesson) => lesson?.Tracking(owner);
        public double DetectorMs {get;private set;}
        public double FirstMs {get;private set;}
        public double SecondMs {get;private set;}
        public Exception Error {get;private set;}
        public bool Busy {get;private set;}
        public long BusyMs => Busy ? clock()-started : 0;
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
            Counts.Add(HandCount.Offers);
            if(disposed || sink.Input!=owner || owner.Session!=session) {
                Counts.Add(HandCount.BadSession); return false;
            }
            if(seq<=latest || timestampMs<=time) { Counts.Add(HandCount.OldSample); return false; }
            if(width<32 || height<32 || width>8192 || height>8192 || !rgba.IsCreated ||
               rgba.Length!=4*width*height) { Counts.Add(HandCount.BadBuffer); return false; }
            if(!map.Valid) { Counts.Add(HandCount.BadMap); return false; }
            long now=clock();
            if(now<timestampMs || now-timestampMs>=age) {
                Counts.Add(HandCount.Expired); Stale++; return false;
            }
            if(waiting) { Counts.Add(HandCount.Replaced); Replaced++; }
            // A rotated frame may be replaced again while a worker still owns the old ROI.
            if(latest>=0 && (width!=offeredWidth || height!=offeredHeight || map.Discontinuous(offeredMap))) {
                if(Busy) obsolete=true;
                tracked=0;
                owner.InvalidateView();
            }
            offeredMap=map; offeredWidth=width; offeredHeight=height;
            Counts.Add(HandCount.Accepted);
            pending.Copy(rgba,width,height,seq,timestampMs,map);
            latest=seq; time=timestampMs; waiting=true;
            return true;
        }
        public void Suspend() {
            if(disposed || sink.Input!=owner) return;
            waiting=false; obsolete=true; tracked=0; authoritativeExposure=-1;
            owner.Suspend(clock());
        }
        // One inference in flight, one replaceable slot. Never wait on this task in Update.
        public void Pump() {
            if(disposed || sink.Input!=owner) return;
            Counts.Add(HandCount.Pump);
            long now=clock();
            sink.Tick(now);
            if(disposed || sink.Input!=owner || Busy || !waiting) return;
            // Advance at most one slot, only for a new camera exposure. Account for that
            // slot on the original schedule to avoid continuously increasing model load.
            bool early=now<nextDue;
            if(early && (advanced || interval<33 || interval>50 || now-started<16 ||
                !owner.NeedsReleaseSample || pending.t-owner.LastSample<16)) return;
            waiting=false;
            if(now<pending.t || now-pending.t>=age) { Counts.Add(HandCount.Expired); Stale++; tracked=0; return; }
            if(!CurrentExposure(pending)) return;
            (active,pending)=(pending,active);
            advanced=early;
            nextDue=Math.Max(now,nextDue)+interval;
            Counts.Add(HandCount.Started);
            started=now; obsolete=false; Busy=true; Work=Process();
        }
        // Tick can issue a cancellation while a conversion or landmark pass is
        // pending. Such an exposure must never renew the host pose or its lease.
        bool CurrentExposure(Slot frame) {
            if(owner.NewerThanLastEvent(frame.seq,frame.t)) {
                if(ExposureValid==null || ExposureValid(frame.t)) return true;
                tracked=0; // frame ownership was revoked, not just a late sample
            }
            Counts.Add(HandCount.OldSample);
            Stale++;
            return false;
        }
        static float Probability(float v) => float.IsInfinity(v)?float.NaN:
            v<0 || v>1 ? PalmDecoder.Sigmoid(v) : v;
        bool DiscardResult(bool keepRegion=false) {
            if(disposed) return true;
            long now=clock();
            if(!obsolete && sink.Input==owner && now>=active.t && now-active.t<age) return false;
            if(!keepRegion || obsolete || sink.Input!=owner) tracked=0;
            Stale++;
            Counts.Add(HandCount.Expired);
            return true;
        }
        async Task Process() {
            try {
                var f=active;
                bool search=tracked==0 || f.t-regionTime>MaxRegionGapMs || period>=(tracked==1?SingleRefresh:PairRefresh) || f.w!=prevWidth || f.h!=prevHeight || f.map.Discontinuous(previousMap);
                previousMap=f.map;
                prevWidth=f.w; prevHeight=f.h;
                DetectorMs=FirstMs=SecondMs=0;
                var sw=Stopwatch.StartNew();
                if(search) {
                    var fit=Letterbox.Fit(f.w,f.h,PalmDecoder.InputSize);
                    // The crop is small (192x192). Sample synchronously on the owning
                    // thread to avoid Task.Run -> Unity main-thread continuation
                    // costing another render frame before GPU inference starts.
                    ImageSampler.SampleLetterbox(f.bytes,f.w,f.h,fit,det);
                    if(DiscardResult()) return;
                    Counts.Add(HandCount.PalmSearch);
                    await models.Detect(det,boxes,scores);
                    if(disposed || obsolete || sink.Input!=owner) { DiscardResult(); return; }
                    int found=TwoPalmDecoder.Decode(boxes,scores,anchors,.55f,.35f,palms);
                    Counts.Add(HandCount.Palms,found);
                    // At a scheduled refresh a single palm can be hidden by a grip.
                    // Keep just the two ROI rectangles for one pass on NEW pixels.
                    // Never reuse joints, confidence or actions. Force detection on
                    // the next image, even if both landmarks succeed this time.
                    bool retry=period==PairRefresh && tracked==2 && found<2 && HandsSeen==2 &&
                        regionTime==authoritativeExposure && f.t>regionTime && f.t-regionTime<=RetryGapMs &&
                        !owner.ObservationOnly(f.t);
                    if(!retry) {
                        tracked=found;
                        for(int i=0;i<tracked;i++) regions[i]=HandRegion.FromPalm(palms[i],fit);
                    }
                    regionTime=f.t;
                    DetectorMs=sw.Elapsed.TotalMilliseconds;
                    period=retry?PairRefresh:0;
                    if(DiscardResult(keepRegion:true)) return;
                }
                period++;
                int n=0;
                for(int i=0;i<tracked;i++) {
                    sw.Restart();
                    var roi=regions[i];
                    if(!(roi.size>1 && roi.size<Math.Max(f.w,f.h)*5 &&
                         Math.Abs(roi.center.x)<f.w*3 && Math.Abs(roi.center.y)<f.h*3)) {
                        Counts.Add(HandCount.InvalidRegion); continue;
                    }
                    ImageSampler.SampleRegion(f.bytes,f.w,f.h,roi,224,crop);
                    if(DiscardResult(keepRegion:true)) return;
                    Counts.Add(HandCount.LandmarkRuns);
                    await models.Landmarks(crop,joints,presence,side);
                    if(DiscardResult(keepRegion:true)) return;
                    if(i==0) FirstMs=sw.Elapsed.TotalMilliseconds;
                    else SecondMs=sw.Elapsed.TotalMilliseconds;
                    float c=Probability(presence[0]),r=Probability(side[0]);
                    if(!(c>=owner.MinConfidence && c<=1 && r>=0 && r<=1)) {
                        Counts.Add(HandCount.LowScore); continue;
                    }
                    bool valid=true;
                    for(int j=0;j<21;j++) {
                        var p=roi.CropToImage(new Vector2(joints[j*3],joints[j*3+1])/224f);
                        if(!(p.x>=0 && p.x<=f.w && p.y>=0 && p.y<=f.h)) {valid=false; break;}
                        pixels[j]=p;
                        uv[n][j]=new Vector2(p.x/f.w,p.y/f.h);
                    }
                    if(!valid) { Counts.Add(HandCount.InvalidPoints); continue; }
                    confidence[n]=c; rights[n]=r;
                    nextRegions[n++]=HandRegion.FromLandmarks(pixels);
                }
                // Do not mix two exposures when hand 2 times out. Only promote a
                // completed pass. The previous pair expires at MaxRegionGapMs.
                if(DiscardResult(keepRegion:true)) return;
                for(int i=0;i<n;i++) regions[i]=nextRegions[i];
                if(n<tracked) period=9;
                tracked=n;
                regionTime=f.t;
                PeakRawHands=Math.Max(n,PeakRawHands);
                DetectedHands=n;
                FirstConfidence=n>0?confidence[0]:0;
                SecondConfidence=n>1?confidence[1]:0;
                if(!CurrentExposure(f)) return;
                bool observationOnly=owner.ObservationOnly(f.t);
                if(!observationOnly) BeforeSubmit?.Invoke(f.t);
                if(sink.Submit(owner.Session,f.seq,f.t,f.map,
                    n>0?uv[0]:null,rights[0],confidence[0],
                    n>1?uv[1]:null,rights[1],confidence[1])) {
                    if(!observationOnly) authoritativeExposure=f.t;
                    Delivered++;
                    int seen=(owner.Left.Visibility==Visibility.Seen?1:0)+
                        (owner.Right.Visibility==Visibility.Seen?1:0);
                    if(seen<n) period=9;
                } else tracked=0;
            } catch(Exception e) {
                Counts.Add(HandCount.ModelError);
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
