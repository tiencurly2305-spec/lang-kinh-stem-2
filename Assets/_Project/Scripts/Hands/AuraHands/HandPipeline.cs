// H09 replaces 0.1's camera clock and implicit reset with an explicit session.
using System;
using System.Numerics;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("CardboardXR.Demos")]
namespace AuraHands
{
    // Optional, read-only diagnostics for the session owner. No frame, joint or target data.
    public enum HandCount {
        Offers, Accepted, BadSession, BadBuffer, BadMap, OldSample, Expired, Replaced,
        Pump, Started, PalmSearch, Palms, InvalidRegion, LandmarkRuns, LowScore, InvalidPoints,
        Observations, Unassigned, Frames, SeenLeft, SeenRight, HitUI, HitWorld, MissTarget,
        PinchLeft, PinchRight, Revoked, Suspended, Cancelled, Sent, ModelError
    }
    public sealed class HandCounters {
        readonly long[] values=new long[(int)HandCount.ModelError+1];
        public long this[HandCount key] => values[(int)key];
        internal void Add(HandCount key,int n=1) { values[(int)key]+=n; }
    }
    public interface IHandDiagnostics {
        void BindCounters(HandCounters counters);
    }
    // Session-local synchronous capability. Never await permission across frames.
    internal readonly struct GripRequest
    {
        internal readonly string Session, Target;
        internal readonly Side Hand;
        internal readonly int TrackId;
        internal readonly long Generation, Exposure;
        internal readonly bool Fist;
        internal GripRequest(string session, string target, Side hand, int track, long generation, long exposure, bool fist)
        {
            Session=session; Target=target; Hand=hand; TrackId=track;
            Generation=generation; Exposure=exposure; Fist=fist;
        }
        internal bool Matches(GripRequest other) => Generation>0 && Generation==other.Generation &&
            Hand==other.Hand && TrackId==other.TrackId && Exposure==other.Exposure &&
            Session==other.Session && Target==other.Target && Fist==other.Fist;
    }
    internal interface IGripAuthority
    {
        GripRequest Acquire(GripRequest request);
        bool Current(GripRequest request);
        void Revoke(GripRequest request);
    }
    internal interface ISpatialPicker
    {
        Hit Pick(Side side,Vector2 uv,out bool ui);
    }
    public sealed partial class HandPipeline {
        // Permit a continuous ~7 Hz capture while remaining inside the 180 ms input age budget.
        const int MaxCaptureGapMs=160;
        const int MaxLiveAgeMs=180;
        sealed class Hand {
            internal readonly Track track;
            internal Side side => track.Side;
            internal State state=State.Lost;
            internal Hit hit,held,tap;
            internal GripRequest lease;
            internal Pose pose,anchor,origin,still;
            internal Vector2 tapUv;
            internal string hover,candidate,swipeTarget;
            internal Gesture modifier;
            internal Mode captureMode;
            internal long down,until,start,stable,cooldown,turnUntil,hide;
            internal bool revoked,partsFired,dwelling,closing,tapBlocked;
            internal bool pointing,active,armed,pinch,drag,grab,menu,missing,used,rebased;
            internal int closeCount, fistCount;
            internal ReleaseGate release;
            internal float previousFacing;
            internal Hand(Track track) { this.track=track; }
            internal Hit Target => held.Exists?held:hit;
            internal bool Seen => track.Visibility==Visibility.Seen;
            internal Vector2 Uv => grab?pose.PalmUv:pinch?pose.PinchUv:pose.Aim;
            internal void Origin(long t) { origin=still=pose; dwelling=false; swipeTarget=hit.Id; start=stable=t; hide=0; }
            internal void Anchor() { anchor=pose; rebased=true; }
        }
        readonly IPlus plus;
        readonly Profile cfg;
        readonly PairTracker tracker;
        readonly Hand left,right;
        Context ctx;
        bool windowTilt,windowRestore;
        long input=-1,last=-1,clock=-1,seq,now;
        long latestTick=-1;
        float aspect;
        ImageMap previousMap;
        bool closed,viewChanged;
        public HandCounters Counters {get;}=new HandCounters();
        // Exposure ordering and event ordering are separate. A young observation
        // may recover tracking behind a watchdog cancellation, but may not act.
        internal bool NewerThanLastEvent(long frameSeq,long timestampMs) =>
            frameSeq>input && timestampMs>last &&
            (timestampMs>latestTick || latestTick-timestampMs<MaxLiveAgeMs);
        internal bool ObservationOnly(long timestampMs) => timestampMs<=clock;
        internal float MinConfidence => cfg.Confidence;
        internal void InvalidateView() { viewChanged=true; }
        public string Session {get;}
        public Track Left => left.track;
        public Track Right => right.track;
        public State LeftState => left.state;
        public State RightState => right.state;
        public long LastSample => last;
        public bool HasCapture => !closed && (left.held.Exists || right.held.Exists || group);
        public bool NeedsReleaseSample => !closed && !frozen && (left.release.NeedsSample || right.release.NeedsSample);
        public HandPipeline(string session,IPlus host,Profile profile=null) {
            if(string.IsNullOrWhiteSpace(session)) throw new ArgumentException("session");
            Session=session;
            plus=host??throw new ArgumentNullException(nameof(host));
            cfg=(profile??new Profile()).Copy();
            tracker=new PairTracker(cfg);
            left=new Hand(tracker.Hands[0]); right=new Hand(tracker.Hands[1]);
            if(host is IHandDiagnostics observer) observer.BindCounters(Counters);
        }
        void Send(Hand h,Gesture kind,Phase phase,string id=null,float value=0,Hand other=null,
                  Vector2? uv=null,Vector2 offset=default,bool rebase=false,string second=null) {
            if(closed && phase!=Phase.Cancel) return;
            clock=Math.Max(now,clock);
            var e=new Intent { session=Session,seq=++seq,timestampMs=now,kind=kind,phase=phase,
                hand=other==null?h.side:Side.Both,targetId=id,secondTargetId=second,
                confidence=other==null?h.pose.Confidence:Math.Min(h.pose.Confidence,other.pose.Confidence),
                uv=uv??h.Uv,otherUv=other==null?default:other.Uv,deltaUv=offset,value=value,rebase=rebase };
            e.mode=other==null?ctx.Mode:pairMode;
            e.hasDepth=DepthOK(h) && (other==null || DepthOK(other));
            if(e.hasDepth) e.relativeDepth=Relative(h);
            if(kind==Gesture.Tap && phase==Phase.End) selected=id;
            if(kind==Gesture.FrameRegion) {
                var a=Region.Between(Left.Joint(4),Left.Joint(8));
                var b=Region.Between(Right.Joint(4),Right.Joint(8));
                e.bounds=new Region {min=Vector2.Min(a.min,b.min),max=Vector2.Max(a.max,b.max)};
            } else if(kind==Gesture.Resize) e.bounds=Region.Between(e.uv,e.otherUv);
            plus.Send(e);
            Counters.Add(HandCount.Sent);
        }
        void ClearPoint(Hand h,Phase phase) {
            if(h.hover!=null) Send(h,Gesture.Hover,phase,h.hover);
            if(h.pointing) Send(h,Gesture.Point,phase);
            h.hover=null; h.pointing=false;
        }
        void EndModifier(Hand h,Phase phase) {
            if(h.modifier!=0) Send(h,h.modifier,phase,h.held.Id);
            h.modifier=0;
        }
        long generation;
        bool Claim(Hand h,bool fist)
        {
            if(closed) return false;
            if(plus is not IGripAuthority owner) return true; // API 0.2 replay clients
            var request=new GripRequest(Session,h.hit.Id,h.side,h.track.Id,++generation,now,fist);
            var ack=owner.Acquire(request);
            if(closed || !request.Matches(ack) || !owner.Current(request)) {
                owner.Revoke(request);
                h.armed=false; h.closeCount=h.fistCount=0; h.tap=default;
                Counters.Add(HandCount.Revoked);
                return false;
            }
            h.lease=request;
            return true;
        }
        void EndCapture(Hand h,Phase phase) {
            EndModifier(h,phase);
            if(h.drag || h.grab) Send(h,h.grab?Gesture.Grab:Gesture.Drag,phase,h.held.Id);
            if(h.lease.Generation!=0 && plus is IGripAuthority owner) owner.Revoke(h.lease);
            h.lease=default;
            h.drag=h.grab=h.pinch=h.used=h.armed=false;
            h.held=default; h.partsFired=h.closing=h.tapBlocked=false; h.release=default; h.closeCount=h.fistCount=0;
            h.Origin(now);
        }
        void CloseMenu(Hand h,Phase phase) {
            if(h.menu) Send(h,Gesture.PalmMenu,phase,uv:h.pose.PalmUv);
            h.menu=false;
        }
        void Drop(Hand h) {
            if(h.active) {
                InvalidateFocus();
                if(group) EndPair(Phase.Cancel);
                ClearPoint(h,Phase.Cancel);
                CloseMenu(h,Phase.Cancel);
                EndCapture(h,Phase.Cancel);
                Send(h,Gesture.Enter,Phase.Cancel);
            }
            h.track.Expire();
            h.active=h.missing=h.armed=false; h.closeCount=h.fistCount=0;
            h.hit=h.tap=default; h.candidate=null;
            h.state=State.Lost;
            h.cooldown=h.turnUntil=0;
        }
        void Expire(Hand h) {
            if(h.track.Visibility!=Visibility.Lost && now-h.track.Last>=cfg.GraceMs) Drop(h);
        }
        void Gap() {
            if(last<0 || now-last<=MaxCaptureGapMs || !left.Seen && !right.Seen) return;
            Left.Miss(); Right.Miss();
            Missing(left); Missing(right);
            InvalidateFocus();
            FreezePair();
        }
        public void Tick(long timestampMs) {
            if(closed || timestampMs<clock || timestampMs<latestTick || timestampMs<0) return;
            latestTick=timestampMs;
            now=timestampMs;
            Expire(left); Expire(right);
            Gap();
            if(last>=0 && now-last>=cfg.GraceMs) clock=Math.Max(clock,last+cfg.GraceMs-1);
        }
        // Revoke input immediately without destroying the loaded inference models.
        internal void Suspend(long timestampMs) {
            if(closed) return;
            now=Math.Max(Math.Max(clock,0),timestampMs);
            clock=Math.Max(clock,now);
            Drop(left); Drop(right);
            InvalidateView();
        }
        public void Stop(long timestampMs) {
            if(closed) return;
            // Cancel callbacks can synchronously trigger another teardown of this session.
            closed=true;
            now=Math.Max(Math.Max(clock,0),timestampMs);
            Drop(left); Drop(right);
        }
        void Read(Hand h) {
            h.hit=default;
            if(!h.Seen) return;
            h.pose=Pose.Read(h.track);
            var uv=h.pose.Fist && h.pose.Ratio>=cfg.Open?h.pose.PalmUv:h.pose.Aim;
            bool ui;
            if(plus is ISpatialPicker picker) h.hit=picker.Pick(h.side,uv,out ui);
            else {
                h.hit=plus.UI(h.side,uv);
                ui=h.hit.Exists;
                if(!ui) h.hit=plus.World(h.side,uv);
            }
            if(!h.hit.Exists || !plus.Alive(h.hit.Id)) h.hit=default;
            Counters.Add(!h.hit.Exists?HandCount.MissTarget:ui?HandCount.HitUI:HandCount.HitWorld);
        }
        static bool ModelPart(Hit hit,Mode mode) =>
            (mode==Mode.Normal || mode==Mode.Tilt) && hit.Has(Ability.Part|Ability.Transform);
        bool ParentUnavailable(Hit hit,Mode mode) =>
            (ModelPart(hit,mode) || mode==Mode.Window || mode==Mode.Parts) &&
            !string.IsNullOrEmpty(hit.Parent) && hit.Parent!=hit.Id && !plus.Alive(hit.Parent);
        void Refresh(Hand h) {
            h.revoked=false;
            if(!h.held.Exists) return;
            var captured=h.held;
            var mode=h.captureMode;
            if(plus is IGripAuthority owner && (h.lease.TrackId!=h.track.Id || !owner.Current(h.lease))) {
                h.revoked=true; return;
            }
            if(!plus.Alive(captured.Id) || ParentUnavailable(captured,mode)) {
                h.revoked=true;
                return;
            }
            Hit current=h.hit;
            if(plus is ICapturedHit resolver) {
                if(!resolver.TryGetCaptured(h.side,captured.Id,out current) || current.Id!=captured.Id) {
                    h.revoked=true;
                    return;
                }
            } else if(current.Id!=captured.Id) return;

            bool anatomy=mode==Mode.Parts || group && pairMode==Mode.Parts;
            bool linked=anatomy || mode==Mode.Window || mode==Mode.Lab;
            var required=Ability.Move | Ability.Select;
            // A shared model can disappear while both child hit IDs remain valid.
            bool modelPart=ModelPart(captured,mode);
            if(modelPart) required|=Ability.Part;
            if(h.grab) required|=Ability.Near;
            if(mode==Mode.Lab) required|=Ability.Tool|Ability.Rotate;
            if(mode==Mode.Draw) required|=Ability.Stroke;
            if(anatomy) required|=Ability.Part;
            if(mode==Mode.Window) required|=Ability.Corner;
            if(group && Transforming) required|=Ability.Transform;
            h.revoked=(captured.Can & required & ~current.Can)!=0 ||
                (linked || modelPart) && current.Parent!=captured.Parent ||
                anatomy && current.Socket!=captured.Socket;
            // A capture can lose rights, never gain them mid-gesture.
            h.held.Can &= current.Can;
        }
        void Missing(Hand h) {
            if(!h.active) return;
            // Hover/menu are visual targets, not captures. Never leave stale
            // targets available to the other hand while this hand is hidden.
            if(!h.missing) {
                InvalidateFocus();
                ClearPoint(h,Phase.Cancel);
                CloseMenu(h,Phase.Cancel);
            }
            if(h.captureMode==Mode.Draw && h.pinch) EndCapture(h,Phase.Cancel);
            h.missing=true; h.closing=false; h.tap=default; h.armed=false;
            h.closeCount=h.fistCount=0; h.release=default;
            h.state=State.Lost;
        }
        // Call from a single owner. A session change requires Stop and a new pipeline.
        public bool Frame(string session,long frameSeq,long timestampMs,ImageMap map,
                          Observation a=default,Observation b=default) {
            if(closed || session!=Session) { Counters.Add(HandCount.BadSession); return false; }
            if(!NewerThanLastEvent(frameSeq,timestampMs)) { Counters.Add(HandCount.OldSample); return false; }
            if(!map.Valid) { Counters.Add(HandCount.BadMap); return false; }
            Counters.Add(HandCount.Frames);
            if(ObservationOnly(timestampMs)) {
                // Keep terminal cancellations monotonic and revoke any remaining
                // capture. Never call the target host or process gestures for the
                // observation that predates the action barrier. Advancing only the
                // observation timestamp lets the next fresh exposure recover.
                now=clock;
                Drop(left); Drop(right);
                selected=null; InvalidateFocus();
                if(closed) return false;
                input=frameSeq; last=timestampMs;
                previousMap=map; aspect=map.aspect; viewChanged=false;
                Left.requireSide=Right.requireSide=false;
                tracker.Frame(timestampMs,map,a,b,Counters);
                if(left.Seen) Counters.Add(HandCount.SeenLeft);
                if(right.Seen) Counters.Add(HandCount.SeenRight);
                return true;
            }
            now=timestampMs; input=frameSeq; clock=now;
            Expire(left); Expire(right);
            if(viewChanged || map.Discontinuous(previousMap)) {
                viewChanged=false;
                Drop(left); Drop(right);
            }
            previousMap=map;
            aspect=map.aspect;
            // An unreported gap can hide an opening motion just like an explicit miss.
            Gap();
            // Uncertain labels may keep a pointer visible, but never commit an active action.
            Left.requireSide=group || left.held.Exists || left.tap.Exists || left.menu || left.closing || left.closeCount>0 || left.fistCount>0;
            Right.requireSide=group || right.held.Exists || right.tap.Exists || right.menu || right.closing || right.closeCount>0 || right.fistCount>0;
            tracker.Frame(now,map,a,b,Counters);
            if(left.Seen) Counters.Add(HandCount.SeenLeft);
            if(right.Seen) Counters.Add(HandCount.SeenRight);
            Read(left); Read(right);
            Refresh(left); Refresh(right);
            if(left.revoked || right.revoked) Counters.Add(HandCount.Revoked);
            ctx=plus.Permissions(left.Target,right.Target);
            windowTilt=ctx.Mode==Mode.Tilt && ctx.Compatible && ctx.Scope==left.Target.Id && ctx.Scope==right.Target.Id;
            windowRestore=ctx.Mode==Mode.Window && ctx.Compatible && !string.IsNullOrEmpty(ctx.Scope) &&
                !left.pinch && !right.pinch && !left.grab && !right.grab && left.Seen && right.Seen &&
                OpenPalm(left) && OpenPalm(right);
            if(windowRestore) ctx.Mode=Mode.Restore;
            if(ctx.Suspended) Counters.Add(HandCount.Suspended);
            if(ctx.Cancel) Counters.Add(HandCount.Cancelled);
            if(ctx.Suspended) { Drop(left); Drop(right); selected=null; InvalidateFocus(); last=now; return true; }
            bool labChanged=group && pairMode==Mode.Lab &&
                (bottle!=null ? ctx.Scope!=bottle.held.Id || ctx.HeadMoving : !string.IsNullOrEmpty(ctx.Scope));
            if(ctx.Cancel || labChanged || group && (left.revoked || right.revoked || !ctx.AllowPair || ctx.Mode!=pairMode ||
                ((pairMode==Mode.Parts || pairMode==Mode.Lab) && !ctx.Compatible))) {
                if(group) EndPair(Phase.Cancel);
                Abort(left); Abort(right); InvalidateFocus();
                last=now; return true;
            }
            Prepare(left,right); Prepare(right,left);
            // Require independent evidence for release. Do not move a pair on a possible opening.
            bool pending=left.release.Pending || right.release.Pending;
            bool busy=group && pending && left.Seen && right.Seen;
            if(group && pairMode==Mode.Lab && (pending || left.release.Ready || right.release.Ready))
                InterruptExperiment();
            if(!busy) busy=Pair();
            // Release one shared object once when both fingers open in the same sample.
            if(!busy && left.pinch && right.pinch && left.held.Id==right.held.Id &&
               left.release.Ready && right.release.Ready &&
               left.Seen && right.Seen && left.used && right.used) {
                EndCapture(right,Phase.End);
                right.state=State.Released;
            }
            Single(left,right,busy); Single(right,left,busy);
            confirmed=ctx.Confirm; last=now; UpdateFocus();
            return true;
        }
        void Abort(Hand h) {
            ClearPoint(h,Phase.Cancel);
            CloseMenu(h,Phase.Cancel);
            EndCapture(h,Phase.Cancel);
            h.tap=default;
            h.state=h.Seen?State.Idle:State.Lost;
        }
        void Prepare(Hand h,Hand other) {
            // Resize is reserved for the hand on a corner, not an unrelated capture.
            var mode=ctx.Mode;
            if(windowTilt) mode=Mode.Normal;
            // A free vessel keeps its normal drag when a second pointer arrives
            // or leaves. Only the bottle body and lid need scoped lab ownership.
            if(mode==Mode.Lab && h.Target.Has(Ability.Transform) &&
                !h.Target.Has(Ability.Tool) && !h.Target.Has(Ability.Part)) mode=Mode.Normal;
            if(windowRestore) mode=h.Target.Has(Ability.Corner)?Mode.Window:Mode.Normal;
            // Anatomy compatibility is a pair permission. Hover alone cannot replace an owned capture.
            if((h.held.Exists || h.tap.Exists) &&
                (mode==Mode.Parts && h.captureMode==Mode.Normal || mode==Mode.Normal && h.captureMode==Mode.Parts))
                mode=h.captureMode;
            if(mode==Mode.Window && !h.Target.Has(Ability.Corner))
                mode=h.held.Exists?h.captureMode:Mode.Normal;
            else if((mode==Mode.Normal || mode==Mode.Lab) && h.Target.Has(Ability.Corner))
                mode=Mode.Window;
            // A reused child ID cannot carry a pending tap into a different parent.
            if(h.tap.Exists && (h.captureMode!=mode || h.tap.Parent!=h.hit.Parent ||
                mode==Mode.Parts && h.tap.Socket!=h.hit.Socket)) h.tap=default;
            if(h.held.Exists && (h.revoked || h.captureMode!=mode)) {
                if(group) EndPair(Phase.Cancel);
                EndCapture(h,Phase.Cancel);
                h.tap=default;
            }
            if(!h.Seen) { Missing(h); return; }
            var p=h.pose;
            var raw=h.track.raw;
            if(!h.active) {
                h.active=true; h.previousFacing=p.Facing;
                h.Origin(now);
                Send(h,Gesture.Enter,Phase.Begin);
            }
            if(h.missing) {
                // Never turn a gap into a release or click. Require fresh open before a new pinch.
                if(h.grab && !p.Fist || h.pinch && (!h.drag && !h.used || p.Ratio>=cfg.Open))
                    EndCapture(h,Phase.Cancel);
                h.Anchor(); h.Origin(now); h.previousFacing=p.Facing; h.missing=false;
            }
            if(last>=0 && Math.Abs(p.Facing-h.previousFacing)*1000>2*(now-last))
                h.turnUntil=now+250;
            h.previousFacing=p.Facing;
            if(h.pinch || h.grab) {
                if(h.pinch && !h.drag && !h.used && raw.Ratio>=cfg.Open && h.hit.Id!=h.held.Id)
                    h.tapBlocked=true;
                bool adaptive=cfg.AdaptiveRelease && (h.drag || h.grab || h.used) &&
                    !ctx.HeadMoving && now>=h.turnUntil && !frozen && mode!=Mode.Draw &&
                    (!other.Seen || Vector2.DistanceSquared(raw.Center,other.track.raw.Center)>.08f*.08f);
                h.release.Observe(now,h.track,p,h.grab,adaptive,cfg);
                // Stop carrying depth from before a camera motion into the next stationary frame.
                if(ctx.HeadMoving || !ctx.DepthReliable) {
                    h.anchor.Span=p.Span;
                    h.anchor.Facing=p.Facing;
                }
                return;
            }
            // Refresh only covers existing captures. Reject an orphan before Grab.Begin.
            if(ParentUnavailable(h.hit,mode)) h.hit=default;
            if(h.candidate!=h.hit.Id) {
                if(h.closing || h.closeCount>0 || h.fistCount>0) h.armed=false;
                h.closeCount=h.fistCount=0;
                h.candidate=h.hit.Id;
            }
            if(mode==Mode.Draw && !h.hit.Has(Ability.Stroke) ||
                mode==Mode.Measure || mode==Mode.Restore || mode==Mode.Region) {
                h.closeCount=h.fistCount=0; h.tap=default; h.armed=false; return;
            }
            if(p.Ratio>=cfg.Open && raw.Ratio>=cfg.Open && !p.Edge && !raw.Edge && !p.Fist && !raw.Fist) {
                h.armed=true;
                h.closing=false;
            }
            // Tie the initial contact to its hit even while the filtered tips are still apart.
            if(raw.Ratio<cfg.Close || raw.Fist) h.closing=true;
            if((raw.Ratio<cfg.Close || raw.Fist) &&
               (!h.hit.Exists || now<h.turnUntil || raw.Edge ||
                !(h.hit.Has(Ability.Select) || h.hit.Has(Ability.Move) || mode==Mode.Window && h.hit.Has(Ability.Corner)) ||
                raw.Fist && raw.Ratio>=cfg.Open && !h.hit.Has(Ability.Near|Ability.Move))) h.armed=false;
            // Reserve an ID while the first hand is waiting to resolve Tap/DoubleTap.
            // Another target remains available to the other hand.
            if(h.closing && other.tap.Exists && other.tap.Id==h.hit.Id) {
                h.armed=false;
                h.closeCount=h.fistCount=0;
                return;
            }
            bool safe=h.armed && !p.Edge && now>=h.turnUntil && h.hit.Exists;
            if(safe && p.Fist && raw.Fist && p.Ratio>=cfg.Open && h.hit.Has(Ability.Near|Ability.Move)
                && h.hit.Id!=other.held.Id) {
                if(++h.fistCount>=3) {
                    ClearPoint(h,Phase.End); CloseMenu(h,Phase.End);
                    if(!Claim(h,true)) return;
                    h.grab=true; h.held=h.hit; h.captureMode=mode; h.tap=default; h.Anchor();
                    Send(h,Gesture.Grab,Phase.Begin,h.held.Id,rebase:true);
                }
                return;
            }
            h.fistCount=0;
            if(!safe || p.Ratio>=cfg.Close || raw.Ratio>=cfg.Close || !h.hit.Has(Ability.Select) && !h.hit.Has(Ability.Move) && !(mode==Mode.Window && h.hit.Has(Ability.Corner)))
                h.closeCount=0;
            else if(++h.closeCount>=2) {
                bool occupied=other.held.Exists && other.held.Id==h.hit.Id;
                if(occupied && (!other.Seen || !ctx.AllowPair || !other.pinch ||
                    other.release.Pending || other.release.Ready || other.track.raw.Edge || other.pose.Edge ||
                    other.track.raw.Ratio>=cfg.Open || other.pose.Ratio>=cfg.Open || !h.hit.Has(Ability.Transform)
                    || !other.held.Has(Ability.Transform) || mode!=Mode.Normal && mode!=Mode.Tilt)) { h.armed=false; h.closeCount=0; return; }
                if(!Claim(h,false)) return;
                Counters.Add(h.side==Side.Left?HandCount.PinchLeft:HandCount.PinchRight);
                h.down=now; h.pinch=true; h.held=h.hit; h.captureMode=mode; h.armed=false; h.Anchor();
                if(h.tap.Id!=h.held.Id || now>h.until) h.tap=default;
                ClearPoint(h,Phase.End); CloseMenu(h,Phase.End);
            }
        }
    }
}
