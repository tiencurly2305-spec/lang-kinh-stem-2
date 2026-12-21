using System;
using System.Numerics;

namespace AuraHands {
    // Per capture, value types only. No predicted frame or timer can complete a release.
    internal struct ReleaseGate {
        struct Step {
            internal long time;
            internal float reach, support, filtered, span, angle, facing;
            internal Vector2 center;
            internal bool good,wide;
            internal bool Follows(Step prev) {
                long dt=time-prev.time;
                return good && prev.good && dt>=16 && dt<=65 &&
                    Math.Abs(span-prev.span)<=.10f*prev.span &&
                    Vector2.DistanceSquared(center,prev.center)<=.16f*prev.span*prev.span &&
                    Math.Abs(facing-prev.facing)<.10f && Math.Cos(angle-prev.angle)>.97;
            }
        }
        Step older,previous;
        bool risingStart;
        int count;
        internal long First {get;private set;}
        internal bool Pending {get;private set;}
        internal bool Ready {get;private set;}
        internal bool NeedsSample {get;private set;}

        // Two independent observations of the motion: fingertips and joints just behind them.
        // Palm reach is the shortest wrist-to-tip distance relative to the corresponding PIP.
        static bool Progress(Step a,Step b,Step c,bool grab,Profile cfg) {
            if(!c.Follows(b) || !b.Follows(a)) return false;
            float band=cfg.Open-cfg.Close;
            float rise=b.reach-a.reach, end=c.reach-b.reach;
            if(grab) {
                if(b.reach<.88f || b.reach>=1.18f || c.reach<1.21f ||
                    rise<.08f || end<.08f || c.filtered<.95f) return false;
            } else {
                if(a.reach>cfg.Close || b.reach<cfg.Close+.15f*band || b.reach>=cfg.Open ||
                    c.reach<cfg.Open+.35f*band || c.filtered<cfg.Close+.1f*band ||
                    rise<.35f*band || end<.35f*band) return false;
            }
            // Reject a jump in one tip, palm foreshortening and sudden changes in speed.
            float speed=rise/(b.time-a.time), next=end/(c.time-b.time);
            return next>=.35f*speed && next<=2.5f*speed && c.filtered>b.filtered &&
                b.support-a.support>=Math.Max(.02f,.16f*rise) &&
                c.support-b.support>=Math.Max(.02f,.16f*end) &&
                b.reach*b.span>a.reach*a.span && c.reach*c.span>b.reach*b.span;
        }
        internal void Observe(long now,Track track,Pose filtered,bool grab,bool adaptive,Profile cfg) {
            var raw=track.raw;
            bool open=!raw.Edge && raw.Ratio>=cfg.Open && (!grab || raw.Open);
            bool filteredOpen=!filtered.Edge && filtered.Ratio>=cfg.Open && (!grab || filtered.Open);
            if(!open) count=0;
            else if(count==0) { First=now; count=1; }

            var current=new Step {
                time=now,span=raw.Span,center=raw.Center,angle=raw.Angle,facing=raw.Facing,
                reach=grab?raw.Reach:raw.Ratio,
                support=grab?raw.KnuckleReach:raw.InnerGap,
                filtered=grab?filtered.Reach:filtered.Ratio,
                wide=grab ? raw.Reach>=1.35f && filtered.Reach>=1.02f :
                    raw.Ratio>=cfg.Open+.25f && filteredOpen,
                good=adaptive && !filtered.Edge && !raw.Edge && Math.Abs(raw.Facing)>.30f &&
                    raw.Confidence>=.85f && track.SideScore>=.85f
            };
            // A second frame sooner than the normal 20-30 Hz cadence must itself be
            // strong and consistent. A retreat or a weak label cannot validate a spike.
            if(count==1 && now>First && (now-First>=30 ||
                current.wide && previous.wide && current.Follows(previous) &&
                current.reach>=previous.reach-.10f)) count=2;
            bool fast=count==1 && now==First && risingStart && Progress(older,previous,current,grab,cfg);
            Ready=fast || count>=2 && filteredOpen;
            Pending=!Ready && (open || filteredOpen || raw.Edge || filtered.Edge);
            // Only spend a priority slot on an unambiguous, wide opening. Near-threshold
            // observations can need several filter updates and should keep the regular cadence.
            NeedsSample=count==1 && now==First && Pending && current.good && current.wide;
            risingStart=previous.Follows(older) && previous.reach>=older.reach-.025f;
            older=previous;
            previous=current;
        }
    }
}
