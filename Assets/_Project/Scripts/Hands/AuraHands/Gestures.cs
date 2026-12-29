// H09: timed tap arbitration, capture and explicit phases based on AURA Hands 0.1.
using System;
using System.Numerics;

namespace AuraHands
{
    public sealed partial class HandPipeline {
        static float Angle(float value) => (float)Math.Atan2(Math.Sin(value),Math.Cos(value));
        static float Clamp(float v,float lo,float hi) => Math.Min(hi,Math.Max(lo,v));
        void Single(Hand h,Hand other,bool busy) {
            if(!h.Seen || busy || h.release.Pending) return;
            var p=h.pose;
            if(h.grab && h.release.Ready) {
                var id=h.held.Id;
                EndCapture(h,Phase.End);
                h.state=State.Released;
                Send(h,Gesture.Drop,Phase.End,id,uv:p.PalmUv);
                return;
            }
            if(h.pinch && h.release.Ready) {
                var target=h.held;
                long openAt=h.release.First;
                bool quick=!h.tapBlocked && !h.used && !h.drag && openAt-h.down<cfg.HoldMs && h.hit.Id==target.Id &&
                    target.Has(Ability.Select) && Vector2.Distance(h.anchor.Center,p.Center)<.10f &&
                    // The thumb travels away during release, even with a stationary pointer.
                    ((p.Aim-h.anchor.Aim)*new Vector2(aspect,1)).Length()<.10f;
                bool release=h.drag || h.used;
                EndCapture(h,Phase.End);
                h.state=State.Released;
                if(release) Send(h,Gesture.Release,Phase.End,target.Id,uv:p.PinchUv);
                if(quick) {
                    if(h.tap.Id==target.Id && h.down<=h.until && target.Has(Ability.Details)) {
                        h.state=State.Selected; h.tap=default;
                        Send(h,Gesture.DoubleTap,Phase.End,target.Id);
                        if(closed) return;
                    } else {
                        h.tap=target; h.until=openAt+cfg.DoubleMs; h.tapUv=p.Aim;
                    }
                } else h.tap=default;
                h.armed=true;
                return;
            }
            if(h.pinch || h.grab) {
                h.state=State.Selected;
                if(!h.grab && !h.drag && (now-h.down>=cfg.HoldMs || h.used)) {
                    h.tap=default;
                    if(!h.held.Has(Ability.Move)) return;
                    h.drag=true;
                    Send(h,Gesture.Drag,Phase.Begin,h.held.Id,rebase:true);
                }
                if(h.drag || h.grab) Move(h);
                return;
            }
            h.state=State.Idle;
            if(h.tap.Exists && (!h.hit.Has(Ability.Select) || !plus.Alive(h.tap.Id) || h.hit.Id!=h.tap.Id || h.tap.Id==other.held.Id))
                h.tap=default;
            if(h.hover!=null && !plus.Alive(h.hover)) {
                Send(h,Gesture.Hover,Phase.Cancel,h.hover);
                h.hover=null;
            }
            if(p.Point && p.Ratio>=cfg.Open && !p.Edge) {
                Send(h,Gesture.Point,h.pointing?Phase.Update:Phase.Begin);
                h.pointing=true;
                string id=h.hit.Id;
                if(h.hover!=null && h.hover!=id) Send(h,Gesture.Hover,Phase.End,h.hover);
                if(id!=null) {
                    Send(h,Gesture.Hover,id==h.hover?Phase.Update:Phase.Begin,id);
                    h.state=State.Hover;
                }
                h.hover=id;
            } else ClearPoint(h,Phase.End);
            if(h.tap.Exists && now>h.until && h.closeCount==0) {
                // A UI click can synchronously leave this room and invalidate both hands.
                var id=h.tap.Id;
                h.state=State.Selected; h.tap=default;
                Send(h,Gesture.Tap,Phase.End,id,uv:h.tapUv);
                if(closed) return;
            }
            FreePalm(h,other);
        }
        bool DepthOK(Hand h) => ctx.DepthReliable && !ctx.HeadMoving && h.held.Has(Ability.Depth) &&
            h.Seen && h.anchor.Span>.015f && h.pose.Span>.015f && Math.Abs(h.pose.Facing)>.35f &&
            Math.Abs(h.pose.Facing-h.anchor.Facing)<.15f;
        // Monocular inverse apparent width relative to a known grab, never meters.
        static float Relative(Hand h) => Clamp(h.anchor.Span/h.pose.Span,.25f,4);
        void Move(Hand h) {
            var p=h.pose;
            var delta=h.Uv-(h.grab?h.anchor.PalmUv:h.anchor.PinchUv);
            h.state=delta.LengthSquared()>.0001f?State.Dragging:State.Grabbed;
            float turn=Angle(p.Angle-h.anchor.Angle);
            Gesture mod=0;
            float value=0;
            if(h.held.Has(Ability.Rotate) && Math.Abs(turn)>cfg.Twist) {
                mod=Gesture.Twist; value=turn; h.state=State.Rotating;
            }
            else if(DepthOK(h)) {
                value=Relative(h);
                if(value>1.25f) mod=Gesture.Push;
                else if(value<.80f) mod=Gesture.Pull;
            }
            if(h.modifier!=mod) EndModifier(h,Phase.End);
            if(mod!=0) {
                Send(h,mod,h.modifier==0?Phase.Begin:Phase.Update,h.held.Id,value);
                h.modifier=mod;
            }
            Send(h,h.grab?Gesture.Grab:Gesture.Drag,Phase.Update,h.held.Id,
                 offset:delta,rebase:h.rebased && delta.LengthSquared()<1e-8f);
            h.rebased=false;
        }
        bool OpenPalm(Hand h) => h.pose.Open && h.track.raw.Open && h.pose.Ratio>=cfg.Open &&
            h.track.raw.Ratio>=cfg.Open && !h.pose.Edge && !h.track.raw.Edge;
        void FreePalm(Hand h,Hand other) {
            var p=h.pose;
            if(ctx.Mode==Mode.Restore || ctx.Mode==Mode.Region || ctx.Mode==Mode.Measure) { CloseMenu(h,Phase.Cancel); h.Origin(now); return; }
            if(!ctx.AllowMenu || other.menu) CloseMenu(h,Phase.Cancel);
            if(h.menu) {
                if(OpenPalm(h) && p.Facing>.2f) {
                    h.hide=0;
                    Send(h,Gesture.PalmMenu,Phase.Update,uv:p.PalmUv);
                } else if(h.hide==0) h.hide=now;
                else if(now-h.hide>=200) { CloseMenu(h,Phase.End); h.Origin(now); }
                return;
            }
            bool canDwell=ctx.AllowMenu && !other.menu && OpenPalm(h) && p.Facing>.38f &&
                h.track.raw.Facing>.38f && !ctx.HeadMoving;
            if(!canDwell || !h.dwelling || Vector2.Distance(h.still.Center,p.Center)>.035f) {
                h.stable=now; h.still=p; h.dwelling=canDwell;
            } else if(now-h.stable>=cfg.PalmMs) {
                h.menu=true; h.dwelling=false;
                Send(h,Gesture.PalmMenu,Phase.Begin,uv:p.PalmUv);
                return;
            }
            string destination=plus is INavigationHit navigation?navigation.NavigationTarget(h.hit):
                h.hit.Has(Ability.Navigate)?h.hit.Id:null;
            if(!OpenPalm(h) || !h.origin.Open || destination==null || h.swipeTarget!=destination ||
                ctx.HeadMoving || now-h.start>cfg.SwipeMs || now<h.cooldown) {
                h.start=now; h.origin=p; h.swipeTarget=destination;
                return;
            }
            var d=p.Center-h.origin.Center;
            if(d.Length()<=cfg.Swipe) return;
            if(Math.Abs(d.X)>1.5f*Math.Abs(d.Y)) Send(h,Gesture.Page,Phase.End,destination,d.X,uv:p.PalmUv);
            else if(Math.Abs(d.Y)>1.5f*Math.Abs(d.X)) Send(h,Gesture.Scroll,Phase.End,destination,-d.Y,uv:p.PalmUv);
            else return;
            h.cooldown=now+cfg.CooldownMs;
            h.Origin(now);
        }
    }
}
