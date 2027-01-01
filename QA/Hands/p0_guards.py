"""Isolated tests of production method bodies. Unity lifecycle and AR provider are NOT simulated."""
from pathlib import Path
import re, subprocess, sys, tempfile, shutil
root=Path('Assets/_Project/Scripts')
corners=Path('Assets/External/Gemini/Scripts/MR01/Mr01WindowResizeCorners.cs').read_text(encoding='utf-8-sig')
anchors=(root/'Stereo/AnchorPlacer.cs').read_text(encoding='utf-8-sig')
host=(root/'Demos/I10HandHost.cs').read_text(encoding='utf-8-sig')
capture=(root/'Hands/AuraHands/H09Capture.cs').read_text(encoding='utf-8-sig')
pdf=Path('Assets/External/Gemini/Scripts/MR01/Mr01WebViewInputRelay.cs').read_text(encoding='utf-8-sig')
shell=Path('Assets/External/Gemini/Scripts/MR01/Mr01LiveShellHost.cs').read_text(encoding='utf-8-sig')
menu=Path('Assets/External/Gemini/UI_MR01/Prefabs/MR01_PalmMenu_3x4.prefab').read_text(encoding='utf-8-sig')
chem=Path('Assets/_Project/Demos/Chemistry/Scripts/ChemistryLab.I13.cs').read_text(encoding='utf-8-sig')
def section(s,start,end):
    return s[s.index(start):s.index(end,s.index(start))]
source='''
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using AuraHands;
class Probe {
    bool m_Window=true, isActiveAndEnabled=true, m_Pinned;
    string CornerBLId="L", CornerBRId="R";
    float CurrentScaleMultiplier=1;
    void TryApplyUniformScale(float value)=>CurrentScaleMultiplier=Math.Clamp(value,.55f,1.8f);
''' + section(corners,'string m_ActiveResizeSession','public string ParentWindowId') + section(corners,'public bool MatchesDistinctCornerPair','public bool TryApplyUniformScale') + section(anchors,'public sealed class AnchorRequestGate','public AnchorRequestGate RequestGate') + '''
    static void Check(bool ok){ if(!ok) throw new Exception("guard check failed"); }
    static void Main(string[] args){
        if(args.Length==0) new SessionProbe().Test();
        if(args.Length==0) new Probe().Test();
        if(args.Length==0) { PdfNavigation.Test(); PanelProbe.Test(); new ToolProbe().Test(); }
        if(args.Length==0) CameraRoute.Test();
        if(args.Length==0) GrabRoute.Test();
        if(args.Length==0) PracticeRegion.Test();
        if(args.Length==0) ChemistryRoute.Test();
        if(args.Length==0) OwnershipRoute.Test();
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
        var gate=new AnchorRequestGate();
        bool Commit(int target,(long epoch,long ticket) request,bool active=true,bool anchored=true,bool tracking=true)
            =>gate.TryCommit(target,request.epoch,request.ticket,true,anchored,active,true,tracking);
        var first=gate.Begin(1);
        var latest=gate.Begin(1);
        Check(!Commit(1,first) && Commit(1,latest) && !Commit(1,latest));
        var invalidated=gate.Begin(2);
        gate.InvalidateAll();
        Check(!Commit(2,invalidated) && !Commit(2,gate.Begin(2),active:false));
        Check(!Commit(2,gate.Begin(2),anchored:false) && !Commit(2,gate.Begin(2),tracking:false));
        Check(gate.PendingCount==0);
        Console.WriteLine("PASS production anchor gate logic: latest, one-shot, invalidation, inactive, tracking loss");
    }
}
'''
source+=section(host,'internal sealed class I10CaptureGate','public sealed class I10HandTarget')+'''
class OwnershipRoute {
    public static void Test() {
        for(int mask=0;mask<256;mask++) {
            bool Has(int bit)=>(mask&(1<<bit))!=0;
            var reason=I10CaptureGate.Block(Has(0),Has(1),Has(2),Has(3),Has(4),Has(5),Has(6),Has(7));
            if((reason==null)!=(mask==127)) throw new Exception("6DoF eligibility "+mask);
        }
        Console.WriteLine("PASS 256 input combinations: only live verified 6DoF without competing input may act");
        var gate=new I10CaptureGate();
        var previous=new TaskCompletionSource<bool>();
        if(gate.MayStart(previous.Task,false,false) || gate.MayStart(null,true,false) || gate.MayStart(null,false,true))
            throw new Exception("Started a second inference owner");
        previous.SetResult(true);
        if(!gate.MayStart(previous.Task,false,false)) throw new Exception("Drained inference handover failed");
        int mutations=0;
        bool Mutate() { mutations++; return true; }
        if(gate.RunAura(true,true,Mutate) || gate.RunAura(false,false,Mutate) || mutations!=0)
            throw new Exception("AURA changed a held object or acted during room transition");
        if(!gate.RunAura(true,false,() => gate.AuraOwnsInput && !gate.RunAura(true,false,Mutate) && Mutate()) ||
            mutations!=1 || gate.AuraOwnsInput)
            throw new Exception("AURA lease must serialize and release exactly one mutation");
        try { gate.RunAura(true,false,() => throw new InvalidOperationException()); }
        catch(InvalidOperationException) { }
        if(gate.AuraOwnsInput || !gate.RunAura(true,false,Mutate))
            throw new Exception("AURA lease was stranded after a failed action");
        Console.WriteLine("PASS AURA ownership and camera handover: held and transition blocked, reentrancy blocked, faults release lease");
    }
}
'''
source+='''
class ChemistryRoute {
    static class Mathf {
        public static float Clamp01(float value)=>Math.Clamp(value,0f,1f);
        public static float Max(float a,float b)=>Math.Max(a,b);
    }
''' + '\n'.join(re.findall(r'^\s*public const float PhysicalPour\w+\s*=.*?;',chem,re.M)) + section(chem,
    'public static float EvaluatePhysicalTiltPour(', '\n        }') + '''
    }
    public static void Test() {
        var source=new CardboardXR.Demos.I13Solution(100);
        var beaker=new CardboardXR.Demos.I13Solution(10);
        var spill=new CardboardXR.Demos.I13Solution(50);
        source.Fill("virtual water",40,0);
        float rate=EvaluatePhysicalTiltPour(true,80,true,source.VolumeMl);
        source.Transfer(15*rate,beaker,spill);
        if(beaker.VolumeMl!=10 || spill.VolumeMl!=5 || source.VolumeMl!=25 ||
            EvaluatePhysicalTiltPour(false,80,true,25)!=0 || EvaluatePhysicalTiltPour(true,80,false,25)!=0 ||
            EvaluatePhysicalTiltPour(true,80,true,25,worldAnchorsAvailable:false)!=0 ||
            EvaluatePhysicalTiltPour(true,80,true,25,directInputActive:true)!=0)
            throw new Exception("Chemical transfer or flow safety failed");
        Console.WriteLine("PASS chemistry pour logic: volume conserved, closed lid, alignment, tracking and touch gates");
    }
}
'''
source+='''
class PracticeRegion {
    static class Mathf { public static float Clamp(float value,float min,float max)=>Math.Clamp(value,min,max); }
''' + section(host,'internal static bool IsValidPracticeRegion(', 'bool ApplyPracticeRegion(') + '''
    public static void Test(){
        var small=Region.Between(new(.44f,.44f),new(.49f,.49f));
        var large=Region.Between(new(.1f,.1f),new(.9f,.9f));
        if(!IsValidPracticeRegion(small) || !IsValidPracticeRegion(large) || IsValidPracticeRegion(default) ||
            IsValidPracticeRegion(Region.Between(new(-.1f,.2f),new(.4f,.4f))) ||
            PracticeRegionScale(small)!=1.8f || PracticeRegionScale(large)!=1.1f)
            throw new Exception("A loupe needs a valid region and bounded zoom");
        var gate=new LessonGate("lesson");
        gate.Start(12,0,"model");
        gate.Observe(new Intent { session="lesson", seq=1, phase=Phase.Update, kind=Gesture.FrameRegion,
            targetId="model", bounds=small });
        if(!gate.Complete) throw new Exception("A successfully applied region update must complete the lesson");
        Console.WriteLine("PASS H09 region bounds, zoom clamp and applied lesson completion logic");
    }
}
'''
source+='''
class GrabRoute {
''' + section(host,'internal static Ability ModelActions(', 'readonly RaycastHit[]') + '''
    public static void Test() {
        var hit=new Hit {Id="beaker",Can=ModelActions(false,true)};
        if(!LimitFistReach(hit,3.3f).Has(Ability.Move|Ability.Near) ||
            LimitFistReach(hit,4.1f).Has(Ability.Near) || LimitFistReach(hit,float.NaN).Has(Ability.Near) ||
            !LimitFistReach(hit,4.1f).Has(Ability.Move) ||
            (ModelActions(false,false)&Ability.Near)!=0 ||
            (ModelActions(true,false)&(Ability.Near|Ability.Depth))!=(Ability.Near|Ability.Depth))
            throw new Exception("H09 model reach rejected a valid grab or granted it to an unsupported model");
        Console.WriteLine("PASS H09 model grab route: physics opt-in, virtual opt-in, reach bound and ordinary Drag retained");
    }
}
'''
source+='''
class CameraRoute {
    public readonly record struct Vector2(float x,float y);
    public readonly record struct Vector2Int(int x,int y);
    public readonly record struct Vector3(float x,float y,float z);
    public readonly record struct XRCameraIntrinsics(Vector2 focalLength,Vector2 principalPoint,Vector2Int resolution);
''' + section(capture,'public static bool TryBuildRgbProjection','public void TrackLesson(') + section(host,
    'internal static bool AllowWorldInput(','bool HasRay(') + '''
    public static void Test() {
        var corners=new[]{new System.Numerics.Vector2(0,0),new System.Numerics.Vector2(1,0),
            new System.Numerics.Vector2(1,1),new System.Numerics.Vector2(0,1)};
        var quad=new Vector3(3.2f,1.8f,3.6f);
        for(int i=0;i<4;i++) {
            int turn=i*90;
            if(!TryBuildRgbProjection(1280,720,turn,quad,true,out var lens,out var map))
                throw new Exception("RGB projection rejected a valid camera frame");
            bool quarter=i%2!=0;
            if(lens.resolution.x!=(quarter?720:1280) || lens.resolution.y!=(quarter?1280:720) ||
                Math.Abs(lens.principalPoint.x*quad.z/lens.focalLength.x-quad.x/2)>1e-5f ||
                Math.Abs(lens.principalPoint.y*quad.z/lens.focalLength.y-quad.y/2)>1e-5f || !map.swapLabels)
                throw new Exception("RGB intrinsics or label flag does not match the upright quad");
            for(int j=0;j<4;j++)
                if(map.Map(corners[j])!=corners[(i+j)%4]) throw new Exception("RGB image corner did not rotate with its ray");
        }
        if(TryBuildRgbProjection(1280,720,45,quad,false,out _,out _) ||
            TryBuildRgbProjection(1280,720,0,default,false,out _,out _) ||
            !AllowWorldInput(false,true) || AllowWorldInput(false,false) ||
            AllowWorldInput(true,false) || AllowWorldInput(true,true))
            throw new Exception("Invalid camera geometry or unauthorized world input was accepted");
        Console.WriteLine("PASS H09 RGB projection math: 4 rotations, quad edges, label flag, invalid geometry; 3DoF never authorizes world input");
    }
}
'''
source+='''
class PdfNavigation {
    sealed class Host {
        public bool HasWeb;
        public int LastWebAction;
        public bool NavigateWeb(int action) { LastWebAction=action; return true; }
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
        relay.m_Host.HasWeb=true;
        if(!relay.Navigate(Gesture.Page,-.2f) || relay.m_Host.LastWebAction!=2 ||
            !relay.Navigate(Gesture.Scroll,-.2f) || relay.m_Host.LastWebAction!=-1 ||
            relay.m_Host.CurrentPdfPage!=1 || relay.Navigate(Gesture.Scroll,float.PositiveInfinity))
            throw new Exception("Web swipes must route separately from PDF");
        relay.CanNavigate=false;
        if(relay.Navigate(Gesture.Page,.2f) || relay.m_Host.LastWebAction!=-1)
            throw new Exception("Inactive Web relay accepted a swipe");
        relay.m_Host.HasWeb=false;
        Console.WriteLine("PASS MR-01 web Page/Scroll and inactive relay, PDF unchanged");
        if(relay.Navigate(Gesture.Page,.2f)) throw new Exception("Inactive PDF relay accepted a swipe");
        Console.WriteLine("PASS MR-01 PDF relay logic: Page/Scroll direction, page bound, invalid command, inactive relay");
    }
}
'''
# Exercise the production pump boundaries with synchronous callbacks. A UI tap can
# tear down the host in the middle of Tick even when the model normally awaits GPU.
aura=(root/'Demos/AuraConsole.cs').read_text()
source+='''
class SessionProbe {
    sealed class Stream {
        internal Action Tick;
        internal void TickRgb(object frame, long stamp, object pose, object size) => Tick();
        internal int lessons;
        internal void TrackLesson(object lesson) => lessons++;
    }
    Stream stream;
    sealed class Demo {
        public int AuraContextRevision=1;
        public static implicit operator bool(Demo value)=>value!=null;
    }
    sealed class Services {
        public Services Demos=>this;
        public Services CameraMode=>this;
        public bool RgbActive=>false;
        public object SharedRgb=>null; public object RgbPose=>null; public object PreviewSize=>null;
        public long RgbStampMs=>0;
        public Demo Current=new();
        public Demo CurrentAuraDemo()=>Current;
        public static implicit operator bool(Services value)=>value!=null;
    }
    static class AuraBridge {public static int PairingRevision;}
    readonly Services core=new();
    Demo room, lesson;
    int lessonRevision=1, pairingRevision=0;
    bool tracking=true, target=true;
    bool TrackingMatches()=>tracking;
    bool SameTarget()=>target;
    public SessionProbe(){room=lesson=core.Current;}
    void HostTick() {
''' + section(host,'var ticking = stream;', 'if (stream.Error') + '''
    }
    static class DemoCatalog { public class Entry {} }
    sealed class MrHome {}
    class Shell {
        public static bool operator !(Shell value) => value==null;
        public void TogglePalmMenu(bool visible) { if(visible) throw new Exception("Menu reopened"); }
    }
    Shell Coordinator=new Shell();
    Action<MrHome> m_PalmDestination;
    int m_CoreBindEpoch=1, m_PendingPalmEpoch=1;
    void OpenPalmDestination(Action<MrHome> action) => action(new MrHome());
''' + section(shell,'void CompletePalmNavigation(', 'bool CloseFront(') + '''
    readonly I10CaptureGate gate=new I10CaptureGate();
    bool busy;
    Action closeCard;
    bool WithHandsIdle(Func<bool> action) => gate.RunAura(true,busy,action);
''' + section(aura,'bool AfterClose(Func<bool> action)', 'return action();') + '''
        return action();
    }
    public void Test() {
        var old=stream=new Stream();
        old.Tick=()=>stream=null;
        HostTick();
        stream=old;
        old.Tick=()=>stream=new Stream();
        HostTick();
        if(stream.lessons!=0 || old.lessons!=0) throw new Exception("Tick advanced a different session");
        stream.Tick=()=>{};
        HostTick();
        if(stream.lessons!=1) throw new Exception("Lost a live lesson tick");
        int routes=0;
        m_PalmDestination=_=>routes++;
        CompletePalmNavigation(null);
        CompletePalmNavigation(null);
        m_PalmDestination=_=>routes++;
        CompletePalmNavigation(new DemoCatalog.Entry());
        CompletePalmNavigation(null);
        if(routes!=1) throw new Exception("An old palm destination leaked into another room");
        int mutations=0, closes=0;
        closeCard=()=>{ if(!gate.AuraOwnsInput) throw new Exception("Unprotected teardown"); closes++; };
        bool Change() { mutations++; return gate.AuraOwnsInput; }
        busy=true;
        if(AfterClose(Change) || closes!=0 || mutations!=0) throw new Exception("Changed held object");
        busy=false;
        if(!AfterClose(Change) || closes!=1 || mutations!=1 || gate.AuraOwnsInput)
            throw new Exception("Lesson lease must include close and mutation");
        closeCard=()=>AuraBridge.PairingRevision++;
        if (AfterClose(Change) || mutations!=1 || gate.AuraOwnsInput) throw new Exception("re-pair during close");
        pairingRevision++;
        closeCard=()=>lesson.AuraContextRevision++;
        if (AfterClose(Change) || mutations!=1 || gate.AuraOwnsInput) throw new Exception("lesson change during close");
        lessonRevision++;
        closeCard=()=>tracking=false;
        if (AfterClose(Change) || mutations!=1 || gate.AuraOwnsInput) throw new Exception("tracking loss during close");
        tracking=true;
        closeCard=()=>target=false;
        if (AfterClose(Change) || mutations!=1 || gate.AuraOwnsInput) throw new Exception("focus change during close");
        Console.WriteLine("PASS synchronous room change: old tick stops before lesson update, palm action once, AURA lease through close");
    }
}
'''
mr=Path('Assets/External/Gemini/Scripts/MR01')
app=(mr/'Mr01FloatingAppHost.cs').read_text()
panel=(mr/'Mr01AppPanelController.cs').read_text()
source+='partial class PanelProbe {\n'+section(host,'bool FrontPanel(', 'bool ApplyNavigation(')
source+=section(app,'internal bool TapAt(', 'void ShowTexture(')
source+='partial class Mr01AppPanelController {\n'+section(panel,'internal static bool MapUV(', 'internal static bool HitUV(')+'} }\n'
bio=(root/'Demos/BiologyLesson.I13.cs').read_text()
tool=section(host,'internal bool TryToolGrip(', 'public void RevokeLabInput(')
tool+=section(bio,'Part carried;', 'readonly bool[] touching')
tool+=section(bio,'bool ReleaseTool(', '// Bounds are broad phase')
tool+=section(bio,'void CheckPhysicalDissectionToolContacts()', 'void ToggleOrganPicker()')
source+='partial class ToolProbe {\n'+tool.replace('internal bool TryToolGrip(Transform tool', 'bool TryToolGrip(Node tool').replace('ReleaseTool(Transform item', 'ReleaseTool(Node item').replace('TryGetComponent<BoxCollider>', 'TryGetComponent<Node>')+'}\n'
host_methods='using System;\nusing System.Collections.Generic;\nusing AuraHands;\npartial class HostInputRegression {\n' + ''.join(section(host,a,b) for a,b in (
    ('public void BindPalmMenu(', 'public void BindCounters('),
    ('void StopPour()', 'int lessonStep;'),
    ('void FixedUpdate()', '// Compatibility predicate'),
    ('void Frame(H09Capture.View frame)', 'IWindowCornerInput resizing;'),
    ('void ApplyWindowRestore(', 'void CancelWindowResize()'),
    ('void ReleaseToPhysics(', 'static Transform AffectedTransform('),
)) + 'sealed partial class Capture {\n' + section(host,'public void ClearPendingMotion()', '\n        }') + '}\n}\n'
host_methods=host_methods.replace('I13BottleGrip bottle)', 'Bottle bottle)')
lab=section(chem,'ChemVesselState StepBottle(', 'void UpdateFreeLab()')
checks=['!i13Core.Gaze.DirectInputActive', '!i13Core.HandsI10.CanPour(entry.Grip)',
        'ReceiverSlot(entry.Mouth.position, false)', 'EvaluatePhysicalTiltPour(',
        'Mathf.Min(entry.FlowLimit, rate)', 'TransferFlow(entry.Stock, sink, rate, Time.deltaTime)',
        'foreach (var entry in bottles.Values)', 'UpdatePourStreamVisual(entry, sink)']
if not all(key in lab for key in checks) or 'break;' in lab or 'Pour(.5' in chem or 'Pour(5)' in chem:
    raise RuntimeError('Transfer must be gated per bottle on ownership, geometry and tilt')
sdk=Path(shutil.which('dotnet')).resolve().parent
compilers=sorted(sdk.glob('sdk/8.*/Roslyn/bincore/csc.dll')) or sorted(sdk.glob('sdk/*/Roslyn/bincore/csc.dll'))
compiler=compilers[-1]
ref_dirs=sorted(sdk.glob('packs/Microsoft.NETCore.App.Ref/8.*/ref/net8.0')) or sorted(sdk.glob('packs/Microsoft.NETCore.App.Ref/*/ref/net*'))
ref_dir=ref_dirs[-1]
tfm=ref_dir.name
shared_vers=sorted(p.name for p in (sdk/'shared/Microsoft.NETCore.App').glob('8.*')) or sorted(p.name for p in (sdk/'shared/Microsoft.NETCore.App').glob('*'))
fx_ver=shared_vers[-1]
refs=['-r:'+str(p) for p in ref_dir.glob('*.dll')]
with tempfile.TemporaryDirectory() as tmp:
    test=Path(tmp)/'test.cs'
    test.write_text(source, encoding='utf-8')
    host_source=Path(tmp)/'host.cs'
    host_source.write_text(host_methods, encoding='utf-8')
    test.with_suffix('.runtimeconfig.json').write_text(f'{{"runtimeOptions":{{"tfm":"{tfm}","framework":{{"name":"Microsoft.NETCore.App","version":"{fx_ver}"}}}}}}', encoding='utf-8')
    subprocess.run(['dotnet',compiler,'-nologo','-out:'+str(test.with_suffix('.dll')),*refs,test,host_source,'QA/Hands/HostInputRegression.cs','QA/Hands/PanelRegression.cs','QA/Hands/ToolRegression.cs',root/'Demos/I13Solution.cs',*[root/'Hands/AuraHands'/(n+'.cs') for n in 'Aura Bimanual Bottle Contract Gestures HandPipeline JointFilter LessonGate PairTracker ReleaseGate Spatial'.split()]],check=True)
    subprocess.run(['dotnet',test.with_suffix('.dll'),*sys.argv[1:]],check=True)
    if len(sys.argv)==1:
        authored=set(re.findall(r'^  m_Name: (Palm_\w+)$',menu,re.M))
        routed=set(re.findall(r'^\s*"(Palm_\w+)" =>',shell,re.M))
        hidden={'Palm_Class','Palm_Aura'}
        disabled=section(shell,'if (button.name == "Palm_Class" || button.name == "Palm_Aura")','UnityAction action')
        if 'button.gameObject.SetActive(false);' not in disabled or 'continue;' not in disabled:
            raise RuntimeError('Inactive palm buttons still accept input')
        if len(authored)!=10 or len(routed)!=8 or authored!=routed|hidden:
            raise RuntimeError(f'MR-01 palm buttons missing routes: {sorted(authored-routed)}')
        print('PASS (static) 8 active PalmMenu routes and 2 hidden duplicates')
