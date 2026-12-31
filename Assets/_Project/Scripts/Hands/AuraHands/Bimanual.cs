// H09: captured IDs, absolute pair transform, separate modes for competing gestures.
using System;
using System.Numerics;

namespace AuraHands
{
    public sealed partial class HandPipeline {
        bool group,frozen,confirmed,resetLock;
        Pose first,second;
        Vector2 previousAxis;
        Gesture effect;
        float scale;
        string main,aux;
        Mode pairMode;
        long since;
        bool Transforming => pairMode==Mode.Normal || pairMode==Mode.Tilt;
        void Both(Gesture g,Phase phase,float value=0,bool rebase=false) {
            Send(left,g,phase,main,value,right,rebase:rebase,second:aux);
        }
        void EndEffect(Phase phase) {
            if(effect!=0) Both(effect,phase);
            effect=0;
        }
        void EndPair(Phase phase) {
            if(!group) return;
            EndEffect(phase);
            if(Transforming) Both(Gesture.Transform,phase);
            if(pairMode==Mode.Restore) resetLock=true;
            if(bottle!=null) EndModifier(bottle,phase);
            bottle=cap=null;
            group=frozen=false;
            left.Anchor(); right.Anchor();
            left.Origin(now); right.Origin(now);
        }
        static void ResetMotion(Hand h) {
            h.tap=default; h.Anchor();
            if(h.pinch) h.used=true;
            h.state=h.pinch || h.grab?State.Grabbed:State.Idle;
        }
        void SuspendDrag(Hand h) {
            EndModifier(h,Phase.End);
            ClearPoint(h,Phase.End); CloseMenu(h,Phase.End);
            if(h.drag) Send(h,Gesture.Drag,Phase.End,h.held.Id);
            h.drag=false;
            ResetMotion(h);
        }
        bool AllowedPair(out string id,out string other) {
            var l=left; var r=right;
            var a=l.pose; var b=r.pose;
            var x=l.Target; var y=r.Target;
            id=x.Id; other=y.Id;
            if((ctx.Mode==Mode.Normal || ctx.Mode==Mode.Tilt) &&
                x.Has(Ability.Part | Ability.Transform) && y.Has(Ability.Part | Ability.Transform) &&
                x.Parent==y.Parent && !string.IsNullOrEmpty(x.Parent) && plus.Alive(x.Parent))
                id=other=x.Parent;
            if(!ctx.AllowPair || ctx.Cancel || !l.Seen || !r.Seen) return false;
            if(l.release.Ready || r.release.Ready || l.release.Pending || r.release.Pending) return false;
            if(ctx.Mode==Mode.Lab && !string.IsNullOrEmpty(ctx.Scope)) return BottlePose();
            if(l.grab || r.grab) return false;
            bool both=l.pinch && r.pinch;
            bool distinct=x.Exists && y.Exists && x.Id!=y.Id;
            bool related=distinct && !string.IsNullOrEmpty(x.Parent) && x.Parent==y.Parent;
            switch(ctx.Mode) {
                case Mode.Region: case Mode.Restore:
                    id=ctx.Scope; other=null;
                    if(l.pinch || r.pinch || string.IsNullOrEmpty(id) || !plus.Alive(id) || ctx.HeadMoving) return false;
                    return ctx.Mode==Mode.Region ?
                        a.Corner && b.Corner && a.Ratio>=cfg.Open && b.Ratio>=cfg.Open :
                        !resetLock && OpenPalm(l) && OpenPalm(r) && a.Facing>.38f && b.Facing>.38f &&
                        l.track.raw.Facing>.38f && r.track.raw.Facing>.38f;
                case Mode.Parts:
                    return both && related && ctx.Compatible && x.Has(Ability.Part) && y.Has(Ability.Part) &&
                        !string.IsNullOrEmpty(x.Socket) && x.Socket==y.Socket &&
                        (group || l.track.raw.Ratio<cfg.Close && r.track.raw.Ratio<cfg.Close);
                case Mode.Window: return both && related && x.Has(Ability.Corner) && y.Has(Ability.Corner);
                case Mode.Lab: return distinct && ctx.Compatible &&
                    ((l.pinch && a.Ratio<cfg.Open && !r.pinch && b.Point && b.Ratio>=cfg.Open && y.Has(Ability.Tool)) ||
                     (r.pinch && b.Ratio<cfg.Open && !l.pinch && a.Point && a.Ratio>=cfg.Open && x.Has(Ability.Tool)));
                case Mode.Normal: case Mode.Tilt: return both && id==other && x.Has(Ability.Transform) && y.Has(Ability.Transform);
                default:return false;
            }
        }
        void CancelDegeneratePair() {
            if(group) EndPair(Phase.Cancel);
            // A degenerate axis cancels ownership too; held fingers cannot
            // silently begin a new pair or emit Release without fresh open.
            if(left.pinch || left.grab) EndCapture(left,Phase.Cancel);
            if(right.pinch || right.grab) EndCapture(right,Phase.Cancel);
            left.tap=right.tap=default;
            left.state=left.Seen?State.Idle:State.Lost;
            right.state=right.Seen?State.Idle:State.Lost;
        }
        void FreezePair() {
            if(!group) return;
            if(pairMode==Mode.Lab || pairMode==Mode.Parts) {
                EndPair(Phase.Cancel);
                Abort(left); Abort(right);
            } else if(pairMode==Mode.Restore || pairMode==Mode.Region) {
                EndPair(Phase.Cancel);
            } else frozen=true;
        }
        bool Pair() {
            var l=left; var r=right;
            var a=l.pose; var b=r.pose;
            if(ctx.Mode!=Mode.Restore || l.Seen && r.Seen && (!OpenPalm(l) || !OpenPalm(r))) resetLock=false;
            if(group && (!l.Seen || !r.Seen)) {
                if(ctx.Cancel || !ctx.AllowPair || pairMode!=ctx.Mode) EndPair(Phase.Cancel);
                else FreezePair();
                return true;
            }
            bool pair=AllowedPair(out string id,out string other);
            if(group && (ctx.Mode!=pairMode || id!=main || other!=aux)) {
                EndPair(Phase.Cancel);
                if(resetLock && ctx.Mode==Mode.Restore) return true;
            }
            if(!pair) {
                if(group) {
                    bool release=l.release.Ready || r.release.Ready;
                    bool cancel=ctx.Cancel || !ctx.AllowPair || pairMode==Mode.Restore || frozen;
                    bool wasFrozen=frozen;
                    EndPair(!cancel && (release || pairMode==Mode.Region || pairMode==Mode.Lab)?Phase.End:Phase.Cancel);
                    if(wasFrozen) {
                        EndCapture(l,Phase.Cancel); EndCapture(r,Phase.Cancel);
                        return true;
                    }
                }
                if(l.pinch && r.pinch && l.held.Id==r.held.Id && !l.release.Ready && !r.release.Ready)
                    EndCapture(r,Phase.Cancel);
                return false;
            }
            bool preview=ctx.Mode==Mode.Restore || ctx.Mode==Mode.Region;
            bool useBottle=ctx.Mode==Mode.Lab && !string.IsNullOrEmpty(ctx.Scope);
            var axis=preview || useBottle?b.Center-a.Center:b.Grip-a.Grip;
            float d=axis.Length();
            // Check the last trusted axis before replacing the baseline after an occlusion.
            if(d<cfg.MinDistance || group && !preview && Vector2.Dot(axis,previousAxis)<=0) {
                CancelDegeneratePair();
                return true;
            }
            if(!group || frozen) {
                if(group) EndPair(Phase.Cancel);
                SuspendDrag(l); SuspendDrag(r);
                group=true; main=id; aux=other; pairMode=ctx.Mode;
                first=a; second=b; previousAxis=axis; scale=1; since=now;
                if(useBottle) BeginBottle();
                if(Transforming) Both(Gesture.Transform,Phase.Begin,1,true);
                return true;
            }
            if(preview) {
                bool reset=pairMode==Mode.Restore;
                if((reset || effect==0) && (Vector2.Distance(first.Center,a.Center)>.04f ||
                    Vector2.Distance(second.Center,b.Center)>.04f)) {
                    EndPair(Phase.Cancel); return true;
                }
                if(effect==0 && now-since>=(reset?cfg.RestoreMs:cfg.RegionMs)) {
                    effect=reset?Gesture.Restore:Gesture.FrameRegion;
                    if(reset) { first=a; second=b; }
                    Both(effect,Phase.Begin);
                } else if(reset && effect!=0) {
                    if(now-since>cfg.RestoreMs+cfg.ConfirmMs) EndPair(Phase.Cancel);
                    else if(!confirmed && (ctx.Confirm || windowRestore && ConfirmWindowRestore(a,b)))
                        EndPair(Phase.End);
                } else if(effect==Gesture.FrameRegion) Both(effect,Phase.Update,d);
                return true;
            }
            previousAxis=axis;
            if(Transforming) Both(Gesture.Transform,Phase.Update,scale);
            if(bottle!=null) {
                BottleMotion();
                return true;
            }
            var baseline=second.Grip-first.Grip;
            float ratio=Clamp(d/baseline.Length(),cfg.MinScale,cfg.MaxScale);
            float step=cfg.ScaleRate*(now-last)*.001f;
            scale=Clamp(ratio,scale-step,scale+step);
            if(pairMode==Mode.Parts) {
                if(!l.partsFired && !r.partsFired && (scale>1.3f || scale<.75f && ctx.SocketAligned)) {
                    Both(scale>1?Gesture.Separate:Gesture.Assemble,Phase.End,scale);
                    l.partsFired=r.partsFired=true;
                }
                return true;
            }
            if(pairMode==Mode.Lab) {
                if(now-since>=cfg.HoldMs) Motion(Gesture.Experiment,1);
                return true;
            }
            if(pairMode==Mode.Window) {
                if(effect!=0 || Math.Abs(scale-1)>.08f) Motion(Gesture.Resize,scale);
                return true;
            }
            l.state=r.state=State.Scaling;
            float angle=Angle((float)(Math.Atan2(-axis.Y,axis.X)-Math.Atan2(-baseline.Y,baseline.X)));
            if(pairMode==Mode.Tilt) {
                float dy=first.Grip.Y-a.Grip.Y, ey=second.Grip.Y-b.Grip.Y;
                if(dy*ey<0 && Math.Abs(dy-ey)>.10f || effect==Gesture.Tilt) {
                    Motion(Gesture.Tilt,angle);
                    return true;
                }
                if(!windowTilt) return true;
            }
            if(DepthOK(l) && DepthOK(r)) {
                float z=Relative(l),w=Relative(r);
                if(Math.Max(z,w)<.8f || Math.Min(z,w)>1.25f) {
                    Motion(z<1?Gesture.PullBoth:Gesture.PushBoth,(z+w)*.5f);
                    return true;
                }
            }
            if(Math.Abs(angle)>cfg.Twist || effect==Gesture.Steer && Math.Abs(angle)>.08f) {
                l.state=r.state=State.Rotating;
                Motion(Gesture.Steer,angle);
            } else if(Math.Abs(scale-1)>.1f || effect==Gesture.Enlarge || effect==Gesture.Shrink)
                Motion(scale>=1?Gesture.Enlarge:Gesture.Shrink,scale);
            else EndEffect(Phase.End);
            return true;
        }
        bool ConfirmWindowRestore(Pose a,Pose b) {
            const float minimumRoll=.48f;
            float l=Angle(a.Angle-first.Angle), r=Angle(b.Angle-second.Angle);
            float rawL=Angle(left.track.raw.Angle-first.Angle), rawR=Angle(right.track.raw.Angle-second.Angle);
            return l*r<0f && l*rawL>0f && r*rawR>0f &&
                Math.Min(Math.Min(Math.Abs(l),Math.Abs(r)),Math.Min(Math.Abs(rawL),Math.Abs(rawR)))>=minimumRoll;
        }
        void Motion(Gesture g,float value) {
            if(effect!=g) EndEffect(Phase.End);
            Both(g,effect==0?Phase.Begin:Phase.Update,value);
            effect=g;
        }
    }
}
