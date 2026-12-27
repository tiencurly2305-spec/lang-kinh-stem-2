using System;
using System.Numerics;
using System.IO;
using AuraHands;

sealed class MockHost : IPlus {
    public Hit UI(Side side,Vector2 uv) => default;
    public Hit World(Side side,Vector2 uv) => default;
    public bool Alive(string id) => false;
    public Context Permissions(Hit left,Hit right) => default;
    public void Send(Intent intent) => throw new Exception("No target should be active");
    public static void Main() {
        var rows=File.ReadAllLines("QA/Hands/MATRIX-28.csv");
        if(rows.Length!=29 || Enum.GetNames(typeof(Gesture)).Length!=28) throw new Exception("Gesture count");
        for(int i=1;i<=28;i++){
            var row=rows[i].Split(',');
            var intent=new Intent {kind=(Gesture)i};
            if(intent.code!=row[0] || intent.kind.ToString()!=row[1]) throw new Exception("Gesture mismatch "+i);
        }
        var pipe=new HandPipeline("fixture",new MockHost());
        var map=ImageMap.Crop(0,0,1,1,0,false,1,false);
        if(pipe.Frame("old",1,100,map) || pipe.Frame("fixture",1,100,default) ||
           !pipe.Frame("fixture",1,100,map) || pipe.Frame("fixture",1,101,map) ||
           pipe.Frame("fixture",2,100,map) || !pipe.Frame("fixture",2,102,map))
            throw new Exception("Session, map or clock guard");
        pipe.Stop(103);
        if(pipe.Frame("fixture",3,104,map)) throw new Exception("Closed pipeline accepted sample");
        Console.WriteLine("AuraHands: 28 enum/code mappings and empty-frame session/map/order/stop checks OK");
    }
}
