#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Profiling;

namespace Stem.Cast
{
    // Optional, opt-in diagnostics for the same scene with and without casting.
    // Subscribe to Csv before enabling; no file writes or uploads in this component.
    [DisallowMultipleComponent]
    public sealed class CastMeter : MonoBehaviour
    {
        public W08Cast Cast;
        public bool SampleTimings;
        public event Action<string> Csv;
        public const string Header="monotonic_ms,cast,live,viewers,request_h,kbps,update_fps,frame_p95_ms,cpu_ms,gpu_ms,thermal,unity_alloc,managed_bytes,process_rss_kib,gen0";
        readonly AndroidHeat heat=new AndroidHeat();
        readonly FrameTiming[] timing=new FrameTiming[1];
        readonly float[] frames=new float[256];
        int n,gen0; double start;
        Task<long> rss;
        static long SampleRss(){
            try{
                foreach(var line in File.ReadLines("/proc/self/status")){
                    if(!line.StartsWith("VmRSS:",StringComparison.Ordinal))continue;
                    string[] p=line.Split(new[]{' ','\t'},StringSplitOptions.RemoveEmptyEntries);
                    long size;
                    if(p.Length==3&&p[2]=="kB"&&long.TryParse(p[1],NumberStyles.None,CultureInfo.InvariantCulture,out size))return size;
                }
            }catch(Exception){ }
            return -1;
        }
        void OnEnable(){
            n=0;start=Time.realtimeSinceStartupAsDouble;gen0=GC.CollectionCount(0);
            rss=Task.Run((Func<long>)SampleRss);
        }
        void OnDisable(){heat.Dispose();rss=null;}
        void Update(){
            try{Measure();}catch(Exception){enabled=false;} // Diagnostics must never stop the lesson.
        }
        void Measure(){
            if(SampleTimings)FrameTimingManager.CaptureFrameTimings();
            if(n<frames.Length)frames[n++]=Time.unscaledDeltaTime*1000;
            double now=Time.realtimeSinceStartupAsDouble,dt=now-start;
            if(dt<1)return;
            Array.Sort(frames,0,n);
            double cpu=-1,gpu=-1;
            if(SampleTimings&&FrameTimingManager.GetLatestTimings(1,timing)==1){
                if(timing[0].cpuFrameTime>0)cpu=timing[0].cpuFrameTime;
                if(timing[0].gpuFrameTime>0)gpu=timing[0].gpuFrameTime;
            }
            int collections=GC.CollectionCount(0);
            bool on=Cast!=null&&Cast.Active;
            long total=-1;
            if(rss!=null&&rss.IsCompleted){
                if(rss.Status==TaskStatus.RanToCompletion)total=rss.Result;
                rss=Task.Run((Func<long>)SampleRss);
            }
            Csv?.Invoke(FormattableString.Invariant(
              $"{now*1000:F0},{(on?1:0)},{(on&&Cast.RelayLive?1:0)},{(on?Cast.Viewers:0)},{(on?Cast.Requested.Height:0)},{(on?Cast.Requested.Kbps:0)},{n/dt:F2},{frames[(n*95-1)/100]:F2},{cpu:F2},{gpu:F2},{heat.Read()},{Profiler.GetTotalAllocatedMemoryLong()},{GC.GetTotalMemory(false)},{total},{collections-gen0}"));
            start=now;n=0;gen0=collections;
        }
    }
}
#endif
