using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace AuraHands {
    // Core supplies a parsed, verified final utterance. No speech recognition, RPC or execution here.
    public struct VoiceInput {
        public string session,requestId,action,focusId;
        public long timestampMs;
        public int? topic;
        public bool final,affirmative;
    }
    public readonly struct Proposal {
        public readonly string session,requestId,command,targetId;
        public readonly int topic;
        public bool execute => false;
        internal Proposal(VoiceInput v,string target) {
            session=v.session; requestId=v.requestId; command=v.action; topic=v.topic.Value; targetId=target;
        }
    }
    public sealed partial class HandPipeline {
        readonly HashSet<string> voiceIds=new HashSet<string>(StringComparer.Ordinal);
        string selected,stableFocus;
        long focusSince;
        void InvalidateFocus() { stableFocus=null; focusSince=now; }
        void UpdateFocus() {
            string current=left.missing || right.missing || group ? null :
                left.held.Exists || right.held.Exists ? Unique(left.held.Id,right.held.Id) :
                Unique(Focus(left),Focus(right));
            if(stableFocus!=current) {
                stableFocus=current;
                focusSince=now;
            }
        }
        string Focus(Hand h) => !h.Seen?null:h.held.Exists?h.held.Id:h.hover;
        static string Unique(string a,string b) => a!=null && b!=null && a!=b?null:a??b;
        public bool Propose(VoiceInput v,long atMs,out Proposal result) {
            result=default;
            if(closed || v.session!=Session || string.IsNullOrWhiteSpace(v.requestId) || !v.final ||
               voiceIds.Count>=4096 || !voiceIds.Add(v.requestId)) return false;
            if(!v.affirmative || !v.topic.HasValue || v.topic<0 || v.topic>15 ||
               v.timestampMs<0 || atMs<v.timestampMs || atMs-v.timestampMs>500 ||
               last<0 || atMs<last || atMs-last>500 || ctx.Suspended || group ||
               left.missing || right.missing || left.tap.Exists || right.tap.Exists ||
               left.modifier!=0 || right.modifier!=0 || left.state==State.Dragging || right.state==State.Dragging)
                return false;
            string held=Unique(left.held.Id,right.held.Id);
            if(held==null && (left.held.Exists || right.held.Exists)) return false;
            string focus=held??Unique(Focus(left),Focus(right));
            if(focus==null || focus!=stableFocus || v.timestampMs<focusSince || !plus.Alive(focus) || v.focusId!=null && v.focusId!=focus) return false;
            switch(v.action) {
                case "split": case "join": if(v.topic<4 || v.topic>9) return false; break;
                case "rotate": case "reset": if(v.topic>9) return false; break;
                case "play": case "pause": if(v.topic!=0 && v.topic!=2 && v.topic!=3) return false; break;
                case "explain": break; // context suggestion only, never an API command
                default: return false;
            }
            result=new Proposal(v,focus);
            return true;
        }
        static string Quote(string id) {
            if(id==null) return "null";
            var s=new StringBuilder("\"");
            foreach(char c in id) {
                if(c=='"' || c=='\\') s.Append('\\').Append(c);
                else if(c<32 || char.IsSurrogate(c)) s.Append("\\u").Append(((int)c).ToString("x4"));
                else s.Append(c);
            }
            return s.Append('"').ToString();
        }
        string HandJson(Hand h) {
            if(!h.Seen) return "null";
            return "{\"id\":"+Quote(h.side==Side.Left?"L":"R")+",\"trackId\":"+h.track.Id+
                ",\"state\":"+Quote(h.state.ToString())+",\"object_id\":"+Quote(h.held.Id)+
                ",\"gesture\":"+Quote(h.held.Exists?"hold":h.pointing?"point":null)+
                ",\"confidence\":"+h.pose.Confidence.ToString("R",CultureInfo.InvariantCulture)+"}";
        }
        public string SnapshotJson() {
            return "{\"timestamp_ms\":"+last+",\"session\":"+Quote(Session)+",\"seq\":"+seq+
                ",\"left\":"+HandJson(left)+",\"right\":"+HandJson(right)+
                ",\"pointed_object\":"+Quote(Unique(left.Seen?left.hover:null,right.Seen?right.hover:null))+
                ",\"selected_object\":"+Quote(!closed && selected!=null && plus.Alive(selected)?selected:null)+"}";
        }
    }
}
