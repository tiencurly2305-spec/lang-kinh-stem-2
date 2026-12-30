#if HOST_DIALOGUE
using System;
using System.Reflection;
using UnityEngine;
using UnityEngine.Android;
using CardboardXR.Demos;

// Real production Update paths with a controlled clock, simulated Unity and JNI.
class ForegroundTests
{
    static void Check(bool ok, string what) { if (!ok) throw new Exception(what); }
    static void CheckTranscripts(string root)
    {
        if (string.IsNullOrEmpty(root)) return;
        var script=System.IO.File.ReadAllLines("Tools/Gemini/v26/commands.txt");
        int total = 0, errors = 0, actions = 0;
        foreach (string file in new[]{"synthetic","wake-1","wake-2","wake-3","polite"})
        {
            int correct=0, missed=0, wrong=0, noWake=0, index=0;
            foreach (var row in System.IO.File.ReadLines(System.IO.Path.Combine(root,file+".log")))
            {
                if (index==script.Length) break;
                int cut=row.IndexOf(" -> ",StringComparison.Ordinal);
                string actual=cut<0 ? "" : row.Substring(cut+4);
                var expected=AuraLocalRequest.ParseAction(script[index++]).Value;
                if (file!="synthetic" && !AuraWakePolicy.TryWake(actual,out actual)) { noWake++; continue; }
                var parsed=AuraLocalRequest.ParseAction(actual);
                if (!parsed.HasValue) missed++;
                else if (parsed.Value.Equals(expected)) correct++;
                else wrong++;
            }
            Check(index==30,"incomplete synthetic packet set");
            Console.WriteLine($"ASR {file} expected={correct} unparsed={missed} wrong={wrong} not_awake={noWake}");
            Check(wrong==0,"wrong action proposal");
            total+=correct; errors+=missed+wrong+noWake; actions+=wrong;
        }
        Console.WriteLine($"ASR typed actions correct={total}/150 unresolved={errors} wrong={actions}");
        int hits=0, falseWakes=0, indexWake=0;
        foreach(var row in System.IO.File.ReadLines(System.IO.Path.Combine(root,"synthetic.log")))
        {
            if (++indexWake<=50 || indexWake>60) continue;
            int cut=row.IndexOf(" -> ",StringComparison.Ordinal);
            string actual=cut<0?"":row.Substring(cut+4);
            bool wanted=indexWake!=57 && indexWake!=58;
            if (AuraWakePolicy.TryWake(actual,out _))
            {
                if (wanted) hits++; else falseWakes++;
            }
        }
        Console.WriteLine($"ASR wake hits={hits}/8 distractors triggered={falseWakes}/2");
        Check(falseWakes==0,"unintended wake");

    }
    public static void Main(string[] args)
    {
        if (args.Length==0) CheckTranscripts(Environment.GetEnvironmentVariable("AURA_SYNTHETIC_LOGS"));
        typeof(AuraForeground).GetMethod("Initialize",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,null);
        var fg = AuraForeground.Instance;
        var view = new RectTransform();
        var status = new TMPro.TMP_Text();
        AuraConsole.Attach(view,status,0,subject:"Tim");
        var panel = view.GetComponent<AuraConsole>();
        void Update(object target) => target.GetType().GetMethod("Update",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(target,null);
        void Step(double seconds=.15) { Time.realtimeSinceStartupAsDouble+=seconds; Update(fg); Update(panel); }
        Step();
        Check(AndroidJavaObject.ListenCalls==0,"no consent");
        panel.ToggleHandsFree();
        Step(1);
        Check(AndroidJavaObject.ListenCalls==0,"no permission");
        Permission.Granted=true;
        if (args.Length==1 && args[0]=="quiet")
        {
            Step(1);
            for(int i=0;i<4;i++)
            {
                AndroidJavaObject.Packet="!no-result";
                Step(6.1);
                Step(.25);
            }
            Check(AndroidJavaObject.ListenCalls==5,"rearm after 24s");
            AndroidJavaObject.Packet="0\nâu ra ơi";
            Step();
            Check(panel.BlocksWake,"wake after silence");
            Console.WriteLine("PASS SIM 24s silence then explicit wake, no button");
            return;
        }
        if (args.Length==1 && args[0]=="english")
        {
            Step(1);
            Check(!AuraConsole.TryPronounceEnglish("https://invalid/"),"not a word");
            Check(AuraConsole.TryPronounceEnglish("heart") && AndroidJavaObject.LastNarration=="heart","K01");
            Check(!AuraConsole.TryPronounceEnglish("world"),"single owner");
            Console.WriteLine("PASS SIM K01 pronunciation arbitration");
            return;
        }
        if (args.Length==1)
        {
            var core = CoreServices.Instance;
            core.State.SixDof = true;
            var anchor = core.Demos.active.AuraModel.gameObject.AddComponent<UnityEngine.XR.ARFoundation.ARAnchor>();
            anchor.trackingState = UnityEngine.XR.ARSubsystems.TrackingState.Tracking;
            Step(1);
            Check(AndroidJavaObject.ListenCalls==1,"standby before loss");
            switch(args[0])
            {
                case "pose": core.Fusion.WorldAnchorsAvailable=false; break;
                case "anchor": anchor.trackingState=UnityEngine.XR.ARSubsystems.TrackingState.Limited; break;
                case "grip": core.HandsI10.AuraObjectBusy=true; break;
                case "session": core.HandsI10.AuraHandSession="other"; break;
                case "poseEpoch": core.TrackingGeneration++; break;
                case "ownerEpoch": core.HandsI10.AuraOwnershipGeneration+=2; break;
                case "anchorEpoch": core.AnchorGeneration++; break;
                case "stable": break;
                default: throw new ArgumentException();
            }
            Step(.02); // shorter than the 100 ms recognizer poll
            core.Fusion.WorldAnchorsAvailable=true;
            anchor.trackingState=UnityEngine.XR.ARSubsystems.TrackingState.Tracking;
            core.HandsI10.AuraObjectBusy=false;
            core.HandsI10.AuraHandSession=null;
            AndroidJavaObject.Packet="0\nxin chào trợ lý phóng to";
            Step();
            Check(status.text.Contains("Xác nhận")==(args[0]=="stable"),"wake + spatial command: "+args[0]+" => "+status.text);
            Console.WriteLine("PASS wake + spatial command: "+args[0]);
            return;
        }
        Step(1);
        Check(AndroidJavaObject.ListenCalls==1,"standby");
        AndroidJavaObject.Packet="0\nmở phòng hóa học";
        Step();
        Check(CoreServices.Instance.Demos.Current.Id=="biology" && !panel.BlocksWake,"no wake");
        Step(2);
        CoreServices.Instance.HandsI10.AuraObjectBusy=true;
        AndroidJavaObject.Packet="0\nxin chào trợ lý mình đang học gì";
        Step();
        Check(AndroidJavaObject.LastNarration?.Contains("Tim")==true,"context while hands busy");
        void PlayThenListen()
        {
            int n=AndroidJavaObject.ListenCalls;
            AndroidJavaObject.PlaybackState=2;
            Step();
            Step(1.5);
            Check(AndroidJavaObject.ListenCalls==n,"feedback loop");
            AndroidJavaObject.PlaybackState=3;
            Step();
            Step(.4);
            Check(AndroidJavaObject.ListenCalls==n,"echo tail");
            Step(.35);
            Check(AndroidJavaObject.ListenCalls==n+1,"re-arm");
            AndroidJavaObject.PlaybackState=1;
        }
        PlayThenListen();
        string[] steps={
            "xin chào","giải thích bài này","mình đang học gì","cảm ơn","luyện tiếng anh",
            "trái tim bơm máu","câu tiếp theo","dịch","gợi ý","đọc lại",
            "câu tiếp theo","dịch","kết thúc luyện tập","luyện phát âm","the heart pumps blood",
            "next","repeat","stop","giải thích bài này","cảm ơn"
        };
        for(int i=0;i<steps.Length;i++)
        {
            Check(AndroidJavaObject.English==(i>=14 && i<=17),"ASR locale "+i);
            AndroidJavaObject.LastNarration=null;
            AndroidJavaObject.Packet="0\n"+steps[i];
            Step();
            Check(AndroidJavaObject.LastNarration!=null,"spoken response "+i);
            PlayThenListen();
        }
        Check(CoreServices.Instance.HandsI10.MutationCount==0,"no mutation");
        AndroidJavaObject.Packet="0\nmở phòng hóa học giúp tôi";
        Step();
        Check(!status.text.Contains("Xác nhận chuyển"), "cannot leave while hands own object");
        CoreServices.Instance.HandsI10.AuraObjectBusy=false;
        Step(.7);
        AndroidJavaObject.Packet="0\nmở phòng hóa học giúp tôi";
        Step();
        Check(status.text.Contains("Hóa học"), "target named before confirmation");
        Step(.7);
        AndroidJavaObject.Packet="0\nkhông xác nhận";
        Step();
        Check(CoreServices.Instance.Demos.Current.Id=="biology","negation cannot confirm");
        Step(.7);
        AndroidJavaObject.Packet="0\ntôi xác nhận";
        Step();
        Check(CoreServices.Instance.Demos.Current.Id=="chemistry","voice confirm route");
        Permission.Granted=false;
        Step();
        int calls=AndroidJavaObject.ListenCalls;
        Step(3);
        Check(AndroidJavaObject.ListenCalls==calls && !panel.BlocksWake,"revocation");
        Permission.Granted=true;
        AndroidJavaObject.Thermal=3;
        Step(2);
        Check(AndroidJavaObject.ListenCalls==calls,"hot");
        AndroidJavaObject.Thermal=0;
        Step(2);
        Check(AndroidJavaObject.ListenCalls==calls+1,"cool");
        panel.ToggleMicrophone();
        Step(2);
        Check(AndroidJavaObject.ListenCalls==calls+1,"mic off");
        Console.WriteLine("PASS simulated foreground: 20 consecutive turns, wake/context, English ASR switching, echo guard, busy hands, permission, thermal, mic off");
    }
}
#endif
