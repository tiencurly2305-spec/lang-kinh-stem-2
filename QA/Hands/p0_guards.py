"""Isolated tests of production method bodies. Unity lifecycle and AR provider are NOT simulated."""
from pathlib import Path
import subprocess, sys, tempfile, shutil
root=Path('Assets/_Project/Scripts')
corners=Path('Assets/External/Gemini/Scripts/MR01/Mr01WindowResizeCorners.cs').read_text()
anchors=(root/'Stereo/AnchorPlacer.cs').read_text()
host=(root/'Demos/I10HandHost.cs').read_text()
pdf=Path('Assets/External/Gemini/Scripts/MR01/Mr01WebViewInputRelay.cs').read_text()
def section(s,start,end):
    return s[s.index(start):s.index(end,s.index(start))]
source='''
using System;
using System.Collections.Generic;
using AuraHands;
class GameObject {
    public bool activeInHierarchy=true;
    public static implicit operator bool(GameObject value)=>value!=null;
}
class Probe {
    bool m_Window=true, isActiveAndEnabled=true, m_Pinned;
    string CornerBLId="L", CornerBRId="R";
    float CurrentScaleMultiplier=1;
    void TryApplyUniformScale(float value)=>CurrentScaleMultiplier=Math.Clamp(value,.55f,1.8f);
''' + section(corners,'string m_ActiveResizeSession','public string ParentWindowId') + section(corners,'public bool MatchesDistinctCornerPair','public bool TryApplyUniformScale') + section(anchors,'long m_Epoch','void OnDisable()') + section(anchors,'bool FinishRequest','static void Discard') + '''
    static void Check(bool ok){ if(!ok) throw new Exception("guard check failed"); }
    static void Main(string[] args){
        if(args.Length==0) new Probe().Test();
        if(args.Length==0) PdfNavigation.Test();
        HostInputRegression.Run(args);
    }
    void Test(){
        bool Emit(string session,long seq, Phase phase,float value=1, string other="R",Side side=Side.Both)
            =>HandleResizeIntent(new Intent {session=session,seq=seq,kind=Gesture.Resize,phase=phase,
                value=value,targetId="L",secondTargetId=other,mode=Mode.Window,hand=side});
        Check(!Emit("A",1,Phase.Begin,1,"L"));
        Check(!Emit("A",1,Phase.Begin,1,"R",Side.Left));
        Check(Emit("A",1,Phase.Begin));
        Check(!Emit("A",2,Phase.Begin));
        Check(Emit("A",2,Phase.Cancel));
        Check(Emit("B",1,Phase.Begin));
        Check(!Emit("A",3,Phase.End,1.7f) && m_IsResizing && CurrentScaleMultiplier==1);
        Check(Emit("B",2,Phase.Update,1.4f) && CurrentScaleMultiplier==1.4f);
        Check(!Emit("B",2,Phase.Update,1.7f));
        Check(!Emit("B",3,Phase.Update,float.NaN));
        m_Pinned=true;
        Check(!Emit("B",4,Phase.Update,1.5f) && !m_IsResizing && CurrentScaleMultiplier==1.4f);
        m_Pinned=false;
        Check(Emit("C",1,Phase.Begin));
        OnDisable();
        Check(!Emit("C",2,Phase.End));
        Console.WriteLine("PASS G26 consumer: pair, duplicate, old session, sequence, scale, pin, disable");
        var a=new GameObject(); var b=new GameObject();
        var first=m_Pending[a]=++m_Request;
        var second=m_Pending[a]=++m_Request;
        var third=m_Pending[b]=++m_Request;
        Check(!FinishRequest(a,first) && FinishRequest(a,second) && !FinishRequest(a,second));
        InvalidateRequests();
        Check(!FinishRequest(b,third) && m_Epoch==1);
        var last=m_Pending[a]=++m_Request;
        a.activeInHierarchy=false;
        Check(!FinishRequest(a,last));
        Console.WriteLine("PASS anchor ticket only: latest, one-shot, invalidation, hidden target");
    }
}
'''
source+='''
class PdfNavigation {
    sealed class Host {
        public int CurrentPdfPage=1;
        public int TotalPdfPages=3;
        public bool RenderPdfPage(int page) { CurrentPdfPage=page; return true; }
    }
    readonly Host m_Host=new();
    bool CanNavigate=true;
''' + section(pdf,'public bool Navigate(', 'public bool HandleContentIntent(') + '''
    public static void Test() {
        var relay=new PdfNavigation();
        if(!relay.Navigate(Gesture.Page,-.2f) || relay.m_Host.CurrentPdfPage!=2 ||
            relay.Navigate(Gesture.Scroll,.2f) || relay.m_Host.CurrentPdfPage!=2 ||
            !relay.Navigate(Gesture.Scroll,-.2f) || relay.m_Host.CurrentPdfPage!=1 ||
            relay.Navigate(Gesture.Page,float.NaN) || relay.Navigate(Gesture.Tap,.2f))
            throw new Exception("PDF navigation direction or bounds failed");
        relay.CanNavigate=false;
        if(relay.Navigate(Gesture.Page,.2f)) throw new Exception("Inactive PDF relay accepted a swipe");
        Console.WriteLine("PASS MR-01 PDF relay logic: Page/Scroll direction, page bound, invalid command, inactive relay");
    }
}
'''
host_methods='using System.Collections.Generic;\nusing AuraHands;\npartial class HostInputRegression {\n' + ''.join(section(host,a,b) for a,b in (
    ('void StopPour()', 'int lessonStep;'),
    ('void FixedUpdate()', '/// <summary>'),
    ('void Frame(H09Capture.View frame)', 'IWindowCornerInput resizing;'),
    ('void ApplyWindowRestore(', 'void CancelWindowResize()'),
)) + 'sealed partial class Capture {\n' + section(host,'public void ClearPendingMotion()', '\n        }') + '}\n}\n'
sdk=Path(shutil.which('dotnet')).resolve().parent
compiler=sorted(sdk.glob('sdk/8.*/Roslyn/bincore/csc.dll'))[-1]
refs=['-r:'+str(p) for p in sdk.glob('packs/Microsoft.NETCore.App.Ref/8.*/ref/net8.0/*.dll')]
with tempfile.TemporaryDirectory() as tmp:
    test=Path(tmp)/'test.cs'
    test.write_text(source)
    host_source=Path(tmp)/'host.cs'
    host_source.write_text(host_methods)
    test.with_suffix('.runtimeconfig.json').write_text('{"runtimeOptions":{"tfm":"net8.0","framework":{"name":"Microsoft.NETCore.App","version":"8.0.0"}}}')
    subprocess.run(['dotnet',compiler,'-nologo','-out:'+str(test.with_suffix('.dll')),*refs,test,host_source,'QA/Hands/HostInputRegression.cs',*[root/'Hands/AuraHands'/(n+'.cs') for n in 'Aura Bimanual Bottle Contract Gestures HandPipeline JointFilter LessonGate PairTracker ReleaseGate Spatial'.split()]],check=True)
    subprocess.run(['dotnet',test.with_suffix('.dll'),*sys.argv[1:]],check=True)
