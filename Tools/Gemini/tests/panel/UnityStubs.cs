using System;
using System.Collections.Generic;
namespace UnityEngine {
 public sealed class AudioListener:MonoBehaviour { public static bool pause; public static float volume=1; }
 public sealed class AudioClip:Object {
  public static AudioClip Create(string title,int count,int channels,int rate,bool stream) => new();
  public bool SetData(float[] data,int offset) => true;
 }
 public sealed class AudioSource:Component {
  public bool playOnAwake, isPlaying;
  public float spatialBlend;
  public AudioClip clip;
  public void Play() => isPlaying=clip;
  public void Stop() => isPlaying=false;
 }
 public class Object {
  public string name="stub";
  public static implicit operator bool(Object value)=>value!=null;
 }
 public enum RuntimeInitializeLoadType { AfterSceneLoad }
 public class RuntimeInitializeOnLoadMethodAttribute:Attribute {
    public RuntimeInitializeOnLoadMethodAttribute(RuntimeInitializeLoadType type){}
 }
 public class WaitForSecondsRealtime { public WaitForSecondsRealtime(float time){} }
 public class GameObject:Object {
  public GameObject(){}
  public GameObject(string title){}
  public void SetActive(bool active){ activeInHierarchy=active; }
  readonly Dictionary<Type,object> components=new();
  public bool activeInHierarchy=true;
  public T AddComponent<T>() where T:Component,new(){ var x=new T(); x.gameObject=this; components.Add(typeof(T),x); return x; }
  public T GetComponent<T>() where T:Component => components.TryGetValue(typeof(T),out var x)?(T)x:null;
 }
 public class Component:Object {
  public GameObject gameObject=new();
  public T GetComponent<T>() where T:Component => gameObject.GetComponent<T>();
 }
 public class MonoBehaviour:Component {
  public bool isActiveAndEnabled=true;
  protected static T FindAnyObjectByType<T>() where T: new()=>new T();
  protected static void DontDestroyOnLoad(Object value){}
  protected void StartCoroutine(System.Collections.IEnumerator it) {}
  protected static void Destroy(Object value) {}
 }
 public class Transform:Component {
  public Transform parent; public Vector3 localScale=new(1);
  public T GetComponentInParent<T>() where T:Component => GetComponent<T>() ?? parent?.GetComponentInParent<T>();
 }
 public class RectTransform:Transform { }
 public struct Vector2 {public Vector2(float x,float y){}}
 public struct Vector3 { public float x; public Vector3(float scale)=>x=scale; public static Vector3 operator *(Vector3 a,float b)=>new(a.x*b); }
 public static class Mathf {
  public const float PI = MathF.PI;
  public static float Min(float a,float b)=>MathF.Min(a,b);
  public static float Sin(float a)=>MathF.Sin(a);
  public static float Clamp(float a,float b,float c)=>Math.Clamp(a,b,c);
 }
 public static class Time { public static double realtimeSinceStartupAsDouble; public static float unscaledTime; }
 public static class Application { public static bool isFocused=true; public static string lastUrl; public static void OpenURL(string url)=>lastUrl=url; }
 public static class Resources {
  public static AudioClip FixtureClip;
  public static string LastClipKey;
  public static T Load<T>(string path) {
   if (typeof(T) != typeof(AudioClip)) return default;
   LastClipKey = path;
   return (T)(object)FixtureClip;
  }
  public static void UnloadAsset(Object asset){}
 }
 public static class Debug {public static void LogWarning(string s){} public static void Log(string s){}}
 public static class PlayerPrefs {
  static readonly Dictionary<string,int> values = new();
  public static int GetInt(string name,int fallback) => values.TryGetValue(name,out int value) ? value : fallback;
  public static void SetInt(string name,int value) => values[name]=value;
  public static void Save(){}
 }
 namespace Android {
  public static class Permission {
   public const string Microphone="android.permission.RECORD_AUDIO";
   public static bool Granted;
   public static int Requests;
   public static bool HasUserAuthorizedPermission(string name)=>Granted;
   public static void RequestUserPermission(string name)=>Requests++;
  }
 }
 public class TextAsset:Object { public string text; }
 public enum TouchScreenKeyboardType { Default }
 public class TouchScreenKeyboard {
  public enum Status { Visible, Done }
  public Status status; public bool active; public string text;
  public static TouchScreenKeyboard Latest;
  public static bool isSupported=>true;
  public static TouchScreenKeyboard Open(string text,TouchScreenKeyboardType t,bool a,bool b,bool c,bool d,string placeholder,int size)
      =>Latest=new TouchScreenKeyboard();
 }
 namespace Events {public delegate void UnityAction();}
}
namespace UnityEngine.XR.ARSubsystems { public enum TrackingState { None, Limited, Tracking } }
namespace UnityEngine.XR.ARFoundation {
 public class ARAnchor:UnityEngine.MonoBehaviour { public UnityEngine.XR.ARSubsystems.TrackingState trackingState; }
}
namespace TMPro { public class TMP_Text:UnityEngine.Object {public string text;} }
namespace CardboardXR.UI {
 using UnityEngine;
 using UnityEngine.Events;
 public class M3Button:Object {
  public enum Variant{Tonal}
  public bool Interactable;
  public string Text {get;set;}
 }
 public static class M3 {
  public static readonly Dictionary<string,UnityAction> Actions=new();
  public static M3Button Button(string name,RectTransform p,string label,M3Button.Variant v,Vector2 xy,UnityAction action,float width,float height) {
   Actions[name]=action; return new M3Button();
  }
 }
}
namespace CardboardXR.Demos {
 using UnityEngine;
 public class CoreServices:Object {
  public int TrackingGeneration, AnchorGeneration;
  public Transform transform=new(), Head=new();
  public static CoreServices Instance=new();
  public DemoManager Demos=new(); public Fusion Fusion=new(); public HandHost HandsI10=new(); public HandRig HandRig=new(); public Settings Settings;
  public int InitialBiologyOrgan;
  public ViewState State=new();
 }
 public class Settings:Object{ public bool IsOpen; }
 public class Fusion:Object{ public bool WorldAnchorsAvailable=true; public void Recenter(){} }
 public class HandHost:Object{ public int AuraOwnershipGeneration; public bool AuraObjectBusy; public string AuraHandSession; public int AuraHandsSeen;
  readonly I10CaptureGate gate=new();
  public int MutationCount;
  public bool TryRunAuraMutation(Func<bool> action) =>
   gate.RunAura(CoreServices.Instance.Demos.AuraReady,AuraObjectBusy,()=>{ MutationCount++; return action(); });
  public bool PracticeAvailable;
  public int PracticeRotations;
  public bool BindAuraPracticeRotation(out Func<bool> valid, out Func<bool> run)
  {
   valid=()=>PracticeAvailable;
   run=()=>{ if (!PracticeAvailable) return false; PracticeRotations++; return true; };
   return PracticeAvailable;
  }
 }
 public class HandRig:Object{ public bool ReadIsPerformed()=>false; }
 public struct ViewState{ public bool SixDof; }
 public class DemoManager:Object {
  public DemoCatalog Catalog=new();
  public DemoCatalog.Entry Current=new(){Id="biology"};
  public bool AuraReady=true;
  public Demo active=new();
  public Demo CurrentAuraDemo()=>active;
  public void Enter(int index){ Current=new(){Id=Catalog.Last}; }
  public void ExitToLobby(){ Current=null; }
 }
 public class DemoCatalog {
  public class Entry{ public string Id; }
  public string Last;
  public int IndexOf(string id){Last=id;return id=="math" || id=="geography"?-1:0;}
  public bool TryGet(int i,out Entry entry){entry=new(){Id=Last};return i>=0;}
 }
 public class Demo:Object {
  public int AuraTopic=5; public int AuraContextRevision; public Transform AuraModel=new();
  public string AuraFocus="left";
  public int ops;
  public bool AuraExecute(string action,int topic){ops++;return true;}
  public bool AuraOpenTools(){ops++;return true;}
  public bool AuraSelectTool(string name){ops++;return true;}
 }
 public class MrHome:Object {
  public void OpenClassroom(){}
  public void ShellOpenLearning(){}
  public void ShellOpenLibrary(){}
  public void ShellOpenSystem(){}
  public static string RequestedSubject;
  public static Action SubjectPresented;
  public bool RequestAuraSubjectRoom(string key, Action presented) {
   if (key != "math" && key != "geography") return false;
   RequestedSubject = key;
   SubjectPresented = presented;
   return true;
  }
 }
 public interface II10Classroom{bool Sending{get;} bool StartPreview(); void Stop();}
 public static class I10Classroom{public static II10Classroom Relay;}
 class MockRelay:II10Classroom { public int started, stopped; public bool Sending=>false; public bool StartPreview(){started++;return true;} public void Stop()=>stopped++;}
}
