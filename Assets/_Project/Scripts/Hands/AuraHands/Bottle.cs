// H12: optional two-capture branch of gesture 25. Plus owns collider, cap and fluid state.
using System;

namespace AuraHands {
    public sealed partial class HandPipeline {
        enum BottleStage { Closed, AwaitOpen, AwaitUpright, Armed, Pouring }
        Hand bottle,cap;
        BottleStage stage;
        int stableTurn;
        const float CapTurn=.55f, PourStart=.50f, PourStop=.25f;

        static bool BottleRoles(Hit body,Hit lid) =>
            body.Exists && lid.Exists && body.Id!=lid.Id && lid.Parent==body.Id &&
            body.Has(Ability.Move|Ability.Rotate) && lid.Has(Ability.Tool|Ability.Move|Ability.Rotate);

        bool BottlePose() {
            if(ctx.HeadMoving || !ctx.Compatible || !left.held.Exists || !right.held.Exists) return false;
            var body=ctx.Scope==left.held.Id?left:right;
            var lid=body==left?right:left;
            return ctx.Scope==body.held.Id && BottleRoles(body.held,lid.held) &&
                (bottle==null || bottle==body);
        }

        void BeginBottle() {
            bottle=ctx.Scope==left.held.Id?left:right;
            cap=bottle==left?right:left;
            stableTurn=0;
            stage=ctx.Confirm?BottleStage.AwaitUpright:BottleStage.Closed;
        }

        void InterruptExperiment() {
            EndEffect(Phase.Cancel);
            if(bottle!=null) EndModifier(bottle,Phase.Cancel);
            stableTurn=0;
            if(bottle!=null && (stage==BottleStage.Armed || stage==BottleStage.Pouring))
                stage=BottleStage.AwaitUpright;
        }

        void TiltBottle(float radians) {
            // 10 carries signed angle for rendering. 25 carries only the normalized pour request.
            if(Math.Abs(radians)<cfg.Twist) {
                if(bottle.modifier==Gesture.Twist) {
                    Send(bottle,Gesture.Twist,Phase.Update,bottle.held.Id,0);
                    EndModifier(bottle,Phase.End);
                }
                return;
            }
            var phase=bottle.modifier==Gesture.Twist?Phase.Update:Phase.Begin;
            Send(bottle,Gesture.Twist,phase,bottle.held.Id,radians);
            bottle.modifier=Gesture.Twist;
        }

        void BottleMotion() {
            // Keep left/right IDs in the same order as every other two-hand event.
            float tilt=Angle(bottle.pose.Angle-bottle.anchor.Angle);
            if(stage==BottleStage.Closed) {
                if(ctx.Confirm) {
                    InterruptExperiment();
                    stage=BottleStage.AwaitUpright;
                    return;
                }
                float turn=Angle(cap.pose.Angle-cap.anchor.Angle-tilt);
                float rawTurn=Angle(cap.track.raw.Angle-cap.anchor.Angle-
                    (bottle.track.raw.Angle-bottle.anchor.Angle));
                if(Math.Abs(tilt)>.25f || Math.Abs(turn)<cfg.Twist ||
                    turn*rawTurn<=0 || Math.Abs(turn-rawTurn)>.45f) {
                    InterruptExperiment();
                    return;
                }
                Motion(Gesture.Experiment,-Clamp(Math.Abs(turn)/CapTurn,0,1));
                bool turned=Math.Min(Math.Abs(turn),Math.Abs(rawTurn))>=CapTurn;
                stableTurn=turned?stableTurn+1:0;
                if(stableTurn>=2 && now-since>=cfg.HoldMs) {
                    Both(Gesture.Experiment,Phase.End,-1);
                    effect=0;
                    stage=BottleStage.AwaitOpen;
                }
                return;
            }
            // Confirm in scoped Lab is authoritative cap-open state from the host.
            if(!ctx.Confirm || !ctx.SocketAligned) {
                InterruptExperiment();
                return;
            }
            TiltBottle(tilt);
            float rawTilt=Angle(bottle.track.raw.Angle-bottle.anchor.Angle);
            float angle=Math.Min(Math.Abs(tilt),Math.Abs(rawTilt));
            if(stage==BottleStage.AwaitOpen || stage==BottleStage.AwaitUpright) {
                if(Math.Max(Math.Abs(tilt),Math.Abs(rawTilt))<PourStop)
                    stage=BottleStage.Armed;
                return;
            }
            if(stage==BottleStage.Pouring && (angle<=PourStop || rawTilt*tilt<=0)) {
                EndEffect(Phase.End);
                stage=BottleStage.AwaitUpright;
                return;
            }
            if(stage==BottleStage.Armed && angle>=PourStart && rawTilt*tilt>0)
                stage=BottleStage.Pouring;
            if(stage==BottleStage.Pouring)
                Motion(Gesture.Experiment,Clamp((angle-PourStop)/1.1f,0,1));
        }
    }
}
