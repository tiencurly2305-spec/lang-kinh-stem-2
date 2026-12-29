using System;

namespace AuraHands {
    // A passive observer downstream of Plus.Send. Only the host may select/retry/skip a step.
    public sealed class LessonGate {
        public int Step {get; private set;}
        public bool Complete {get; private set;}
        public bool Skipped {get; private set;}
        public bool Skip(string sessionId,int step) {
            if(step<1 || sessionId!=session || step!=Step || Complete || Skipped) return false;
            Skipped=true;
            evidence=false;
            return true;
        }
        readonly string session;
        string target,request;
        long watermark;
        Side menu,missing;
        bool evidence;
        public LessonGate(string session) { this.session=session; }
        public void Start(int step,long afterSeq,string expectedTarget=null,string requestId=null) {
            if(step<1 || step>12 || afterSeq<watermark) throw new ArgumentOutOfRangeException();
            Step=step; watermark=afterSeq;
            Skipped=Complete=evidence=false; target=expectedTarget; request=requestId;
            menu=missing=Side.Unknown;
        }
        public void Observe(Intent e) {
            if(e.session!=session || e.seq<=watermark) return;
            watermark=e.seq;
            if(Complete || Skipped) return;
            if(Step==9 && e.kind==Gesture.PalmMenu) {
                if(e.phase==Phase.Begin) menu=e.hand;
                else if(e.phase==Phase.Cancel || e.phase==Phase.End) menu=Side.Unknown;
            }
            if(Step==6 && target!=null && target==e.targetId &&
                (e.phase==Phase.Cancel || e.phase==Phase.Begin &&
                 (e.kind==Gesture.Drag || e.kind==Gesture.Grab || e.kind==Gesture.Transform))) evidence=false;
            if(e.phase==Phase.Cancel || target!=null && e.targetId!=target) return;
            switch(Step) {
                case 3: Complete=e.kind==Gesture.Hover && (e.phase==Phase.Begin || e.phase==Phase.Update); break;
                case 4: Complete=e.kind==Gesture.Tap && e.phase==Phase.End; break;
                case 5: Complete=e.kind==Gesture.Drag && e.phase==Phase.Update && e.deltaUv.Length()>.04f; break;
                case 6: if(e.kind==Gesture.Release && e.phase==Phase.End) evidence=true; break;
                case 7: Complete=e.kind==Gesture.Twist && Math.Abs(e.value)>.2f; break;
                case 8: Complete=e.kind==Gesture.Enlarge && e.value>1.1f; break;
                case 9: Complete=menu!=Side.Unknown && e.hand!=menu && e.kind==Gesture.Tap && e.phase==Phase.End; break;
                case 12: Complete=e.kind==Gesture.FrameRegion && (e.phase==Phase.Begin || e.phase==Phase.Update) &&
                    e.bounds.Size.Length()>.05f; break;
            }
        }
        public void Tracking(HandPipeline p) {
            if(Complete || Skipped || p.Session!=session) return;
            bool l=p.Left.Visibility==Visibility.Seen,r=p.Right.Visibility==Visibility.Seen;
            if(Step==2) Complete=l && r;
            if(Step!=11) return;
            if(missing==Side.Unknown) {
                if(p.Left.Visibility==Visibility.Grace) missing=Side.Left;
                else if(p.Right.Visibility==Visibility.Grace) missing=Side.Right;
            } else Complete=missing==Side.Left?l:r;
        }
        public void Aligned(string id) { if(!Skipped && Step==1 && id==session) Complete=true; }
        public void Placed(string id,string objectId) {
            if(!Skipped && Step==6 && id==session && evidence && target!=null && objectId==target) Complete=true;
        }
        public void AckRotate(string id,string requestId,string objectId,bool ok) {
            if(!Skipped && Step==10 && id==session && request!=null && requestId==request &&
               target!=null && objectId==target && ok) Complete=true;
        }
    }
}
