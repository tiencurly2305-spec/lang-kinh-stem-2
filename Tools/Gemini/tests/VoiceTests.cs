using System;
using System.Numerics;
using AuraHands;
using CardboardXR.Demos;

sealed class VoiceTests : IPlus
{
    bool alive = true;
    public Hit UI(Side side, Vector2 uv) => default;
    public Hit World(Side side, Vector2 uv) => new Hit { Id = "model", Can = Ability.Select };
    public bool Alive(string id) => alive && id == "model";
    public Context Permissions(Hit left, Hit right) => default;
    public void Send(Intent intent) { if (intent.kind != Gesture.Point && intent.kind != Gesture.Hover &&
        intent.kind != Gesture.Enter) throw new Exception("Unexpected action"); }

    static void Check(bool ok, string name)
    {
        if (!ok) throw new Exception(name);
    }

    static Observation Pointer()
    {
        var p = new Vector2[21];
        Array.Fill(p, new Vector2(.5f, .55f));
        p[0] = new Vector2(.5f,.7f);
        p[4] = new Vector2(.28f,.5f);
        p[5] = new Vector2(.4f,.54f);
        p[6] = new Vector2(.4f,.43f);
        p[7] = new Vector2(.4f,.34f);
        p[8] = new Vector2(.4f,.2f);
        p[17] = new Vector2(.6f,.54f);
        return new Observation(p, .96f, 1);
    }

    public static void Main() => LibraryTests.Run(CheckVoice);

    static void CheckVoice()
    {
        var host = new VoiceTests();
        var pipe = new HandPipeline("fixture", host);
        var map = ImageMap.Crop(0,0,1,1,0,false,1,false);
        Check(pipe.Frame("fixture",1,100,map,Pointer()), "frame");
        var voice = new AuraVoice(pipe);
        string[] phrases = {"tách lớp","ghép lại","xoay","đặt lại","phát","tạm dừng"};
        int seq = 0;
        for (int id=0; id<16; ++id)
        {
            var focus = new AuraFocus("fixture",id,"model",id,true);
            for (int i=0; i<phrases.Length; ++i)
            {
                bool allowed = i<2 ? id>=4 && id<=9 : i<4 ? id<=9 : id==0 || id==2 || id==3;
                bool got = voice.TryPropose(phrases[i],true,(++seq).ToString(),100,110,focus,focus,out var p);
                Check(got==allowed && !p.execute, $"matrix {id}/{i}");
                if (got) Check(voice.AcceptAck(p,focus,111,true,true), "positive ACK");
            }
        }
        Console.WriteLine("PASS 96 command/context pairs via HandPipeline with simulated point");
        var f = new AuraFocus("fixture",5,"model",100,true);
        var changed = new AuraFocus("fixture",5,"model",101,true);
        var other = new AuraFocus("old",5,"model",100,true);
        var wrong = new AuraFocus("fixture",5,"other",100,true);
        var paused = new AuraFocus("fixture",5,"model",100,false);
        foreach (string invalid in new[]{"đừng xoay", "không tách lớp", "xoay rồi phát", "xoay?",
            "hỏi thêm","tách lớp đi?", "tách lớp; ghép lại", null, "xoay\u200B", "\uD800"})
            Check(AuraVoice.Command(invalid)==null,"ambiguous text");
        Check(AuraVoice.Command(" AURA  TÁCH LỚP.".Normalize(System.Text.NormalizationForm.FormD))=="split","Unicode");
        bool Send(string key, AuraFocus press, AuraFocus now, bool final=true, long at=120) =>
            voice.TryPropose("tách lớp",final,key,100,at,press,now,out _);
        Check(!Send("a",f,f,false) && !Send("a",f,changed) && !Send("a",f,f), "revision replay");
        Check(!Send("b",other,other) && !Send("c",wrong,wrong) && !Send("d",f,paused), "context");
        Check(!Send("e",f,f,true,601) && !Send("future",f,f,true,99), "TTL");
        Proposal Next(string key)
        {
            Check(voice.TryPropose("ghép lại",true,key,100,120,f,f,out var p),"proposal "+key);
            return p;
        }
        var first = Next("one");
        Check(!Send("busy",f,f) && !voice.AcceptAck(default,f,123,true,true),"overlap");
        Check(!voice.AcceptAck(first,f,130,false,true) && !voice.AcceptAck(first,f,130,true,true),"unconfirmed");
        var second = Next("two");
        Check(!voice.AcceptAck(first,f,131,true,true) && voice.AcceptAck(second,f,132,true,true) &&
            !voice.AcceptAck(second,f,133,true,true) && !Send("two",f,f), "duplicate");
        Check(!voice.AcceptAck(Next("three"),f,2621,true,true),"late");
        Check(!voice.AcceptAck(Next("four"),changed,140,true,true),"retarget");
        Check(!voice.AcceptAck(Next("five"),f,133,true,false),"NACK");
        var cancelled = Next("six");
        voice.Cancel();
        Check(!voice.AcceptAck(cancelled,f,135,true,true),"cancel");
        host.alive = false;
        Check(!Send("dead",f,f),"removed target");
        host.alive = true;
        Check(pipe.Frame("fixture",2,150,map) && !Send("lost",f,f,true,151),"tracking loss");
        Check(AuraSpeechPort.Decode("300\nxoay",350,out int age,out string phrase) && age==300 && phrase=="xoay","time mapping");
        foreach (var packet in new[]{"501\nxoay","-1\nxoay","1\nxoay\nphát","0\n","invalid",null})
            Check(!AuraSpeechPort.Decode(packet,700,out _,out _),"packet");
#if STUB_JNI
        var fresh = new HandPipeline("fixture",host);
        fresh.Frame("fixture",1,200,map,Pointer());
        var control = new AuraVoice(fresh);
        using var port = new AuraSpeechPort(control);
        Check(port.Listen(f,200) && !port.Listen(f,201) && !port.ReadCard("Thẻ"),"mic overlap");
        UnityEngine.AndroidJavaObject.Packet="10\ntách lớp";
        Check(port.Poll(f,220,out var action,out var q) && q==null && !action.execute,"voice to proposal");
        Check(control.AcceptAck(action,f,235,true,true) && port.ReadCard("Thẻ"),"ack and read");
        Check(port.Listen(f,241),"new ticket");
        UnityEngine.AndroidJavaObject.Packet="1\nPhổi là gì?";
        Check(!port.Poll(f,245,out _,out q) && q=="Phổi là gì?" && !port.Listening,"local only");
        Check(port.Listen(f,250) && !port.Poll(changed,255,out _,out _) && !port.Listening,"switch");
        Check(port.Listen(f,265) && !port.Poll(f,9000,out _,out _) && !port.Listening,"mic timeout");
        Console.WriteLine("PASS Android branch via JNI stub, no physical microphone or speaker");
#else
        using var port = new AuraSpeechPort(voice);
        Check(!port.Listen(f,200) && !port.ReadCard("Thẻ"),"no Android, no mic");
#endif
        voice.Stop();
        Check(!Send("stopped",f,f), "stop");
        Console.WriteLine("PASS Unicode, negatives, session, revision, TTL, focus, loss, confirmation, ACK/NACK, cancel and replay");
    }
}
