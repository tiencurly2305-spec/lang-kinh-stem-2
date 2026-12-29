#if UNITY_EDITOR || DEVELOPMENT_BUILD
using UnityEngine;
using Stem.Cast;

// Host supplies a verified, pre-warp single-view composite. Never opens a camera.
[RequireComponent(typeof(W08Cast))]
public sealed class I10CastBridge : MonoBehaviour
{
    W08Cast sender;
    long seq;
    RenderTexture approved;
    string scope;
    public bool Live => sender && sender.Active && sender.RelayLive;
    public bool Pair(string origin,string code,string lesson,RenderTexture preview,bool consent)
    {
        if (approved && sender && !sender.Running) EndSession();
        if(!isActiveAndEnabled || approved || !consent || string.IsNullOrWhiteSpace(lesson) ||
           !preview || !preview.IsCreated() || preview.width*9!=preview.height*16 ||
           preview.antiAliasing!=1 || preview.dimension!=UnityEngine.Rendering.TextureDimension.Tex2D) return false;
        sender=GetComponent<W08Cast>();
        if(!sender.Begin(origin,code,preview.height,consent,CardboardXR.Demos.I10Classroom.AuraOptInRequested))return false;
        seq=0; approved=preview;scope=lesson;return true;
    }
    public bool Frame(RenderTexture frame,string lesson,double captureMs,bool monoBeforeWarp,bool permitted)
    {
        if(!approved || frame!=approved || !permitted || lesson!=scope || !monoBeforeWarp)
        { EndSession();return false; }
        return sender && sender.Active && sender.Submit(frame,++seq,captureMs,true,true);
    }
    public void EndSession()
    {
        if(sender)sender.StopCast("scope");
        approved=null;scope=null;
    }
    void OnDisable()=>EndSession();
    void OnApplicationPause(bool pause){if(pause)EndSession();}
    void OnApplicationFocus(bool focus){if(!focus)EndSession();}
}
#endif
