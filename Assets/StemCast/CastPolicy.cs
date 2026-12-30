using System;
namespace Stem.Cast
{
    // All times for this class come from the same monotonic clock. Never writes XR settings.
    public struct CastProfile
    {
        public readonly int Width,Height,Kbps,Fps;
        public CastProfile(int h,int rate,int fps=30) { Height=h;Width=h*16/9;Kbps=rate;Fps=fps; }
    }
    public sealed class CastPolicy
    {
        static readonly CastProfile[] RtcLevels={
            new CastProfile(720,2000,15),new CastProfile(720,3500),new CastProfile(1080,6000),
            new CastProfile(1080,8000),new CastProfile(1440,12000),new CastProfile(1440,15000)};
        static readonly CastProfile[] JpegLevels={new CastProfile(720,1200,8),new CastProfile(720,2000,10),new CastProfile(720,3500,15),
            new CastProfile(720,9000,30),new CastProfile(1080,18000,30),new CastProfile(1440,32000,30)};
        readonly CastProfile[] Levels;
        readonly bool jpeg;
        int level,ceiling;
        double last=-1,stable=-1,lastDrop=-10;
        public string Reason {get;private set;}
        public bool Stopped {get;private set;}
        public CastProfile Profile {get{return Stopped?default(CastProfile):Levels[level];}}
        public CastPolicy(int maxHeight=1080,bool jpeg=false)
        {
            if(maxHeight!=720&&maxHeight!=1080&&maxHeight!=1440)throw new ArgumentException();
            this.jpeg=jpeg;Levels=jpeg?JpegLevels:RtcLevels;
            ceiling=jpeg?(maxHeight==1440?5:maxHeight==1080?4:2):maxHeight==1440?5:maxHeight==1080?3:1;
            level=jpeg?2:0;Reason="start";
        }
        public void End(string reason){Stopped=true;Reason=reason;}
        // Host supplies observed link capacity if known. Never infer it from compressed size.
        public void Observe(double time,int thermal,double xrP95ms,double budget,double capacityMbps,
            int drops,bool lowMemory,double encodeAgeMs,bool jpegProgress=false,double uploadedFps=-1,double uploadMbps=-1)
        {
            if(Stopped)return;
            if(thermal>=3 && thermal<=6){End("thermal");return;}
            if(!(time>=0 && time>last && time<double.PositiveInfinity)){End("clock");return;}
            if(last>=0 && time-last>1.6)stable=-1;
            last=time;
            bool unknown=thermal<0||thermal>6;
            bool xrValid=xrP95ms>0 && xrP95ms<double.PositiveInfinity && budget>0 && budget<double.PositiveInfinity;
            if(!(capacityMbps>=0 && capacityMbps<double.PositiveInfinity))capacityMbps=-1;
            // Fallback tracks actual completed frames and wire load, not just the
            // requested cadence. Unknown data cannot unlock the higher tiers.
            bool slow = jpeg && level>2 && (uploadedFps<Profile.Fps*.75 ||
                encodeAgeMs>65 || uploadMbps*1000>Profile.Kbps*1.2);
            string pressure=lowMemory?"memory":thermal==2?"warm":xrValid&&xrP95ms>budget*1.12?"xr":
                slow?"upload":drops>=2?"queue":encodeAgeMs>=120?"age":
                capacityMbps>=0 && capacityMbps*800<Profile.Kbps?"link":null;
            if(pressure!=null)
            {
                stable=-1;Reason=pressure;
                if(time-lastDrop>=.95 && level>0){level--;lastDrop=time;}
                return;
            }
            if(jpeg && level>=2 && (uploadedFps<Profile.Fps*.90 || !(uploadMbps>=0) ||
                encodeAgeMs>30 || uploadMbps*1000>Profile.Kbps || !jpegProgress))
            { stable=-1;Reason="jpeg-budget";return; }
            if(unknown||!xrValid||xrP95ms>budget*1.04||drops>0||encodeAgeMs>=65||thermal>1||
                (jpeg&&(!jpegProgress||encodeAgeMs<0))||
                (level<ceiling && !(capacityMbps*800>=Levels[level+1].Kbps || jpeg&&capacityMbps<0&&jpegProgress&&encodeAgeMs>=0)))
            {stable=-1;if(unknown)Reason="thermal-unknown";return;}
            if(stable<0)stable=time;
            if(level<ceiling && time-stable>=15){level++;stable=time;Reason="stable-15s";}
        }
    }
    // Probe only before consent: never replace the approved texture during a live session.
    public sealed class PreviewQuality
    {
        int ceiling;
        int stable;
        public int Height {get;private set;}=720;
        public int Fps {get;private set;}=15;
        public bool Stopped {get;private set;}
        public PreviewQuality(int maxHeight)
        {
            if(maxHeight!=720&&maxHeight!=1080&&maxHeight!=1440)throw new ArgumentException();
            ceiling=maxHeight;
        }
        public void Observe(double seconds,int thermal,double p95,double budget,double renderedFps,bool memory)
        {
            if(Stopped)return;
            if(memory || thermal>=3&&thermal<=6){Stopped=true;return;}
            bool good=seconds>=1&&seconds<=1.6&&thermal>=0&&thermal<=1&&p95>0&&budget>0&&
                p95<=budget*1.04&&renderedFps>=Fps*.8;
            if(!good)
            {
                stable=0;
                Height=720;Fps=15;
                return;
            }
            if(ceiling==720 || ++stable<5)return;
            stable=0;
            if(Fps==15)Fps=30;
            else if(Height<ceiling)Height=Height==720?1080:1440;
        }
        public void AllocationFailed(){ceiling=720;Height=720;Fps=15;stable=0;}
    }
    public sealed class FrameGate
    {
        double due=-1,last=-1;
        long sequence=0;
        public bool Take(long seq,double capturedMs,double nowMs,int fps)
        {
            if(seq<=sequence || !(nowMs>=0 && nowMs<double.PositiveInfinity && capturedMs>=0 &&
                nowMs>=capturedMs && nowMs-capturedMs<=100) || (fps!=8&&fps!=10&&fps!=15&&fps!=30))return false;
            sequence=seq;double period=1000.0/fps;
            if(due<0)due=nowMs;
            if(nowMs+1.5<due || (last>=0 && nowMs-last<period*.65))return false;
            due+=period*(1+Math.Floor((nowMs+1.5-due)/period));last=nowMs;return true;
        }
    }
}
