"""Execute the production texture whitelist against narrow in-memory Unity substitutes."""
from pathlib import Path
import subprocess, tempfile

source=Path(__file__).resolve().parents[3]/'Assets/_Project/Scripts/Demos/I10ClassroomContent.cs'
fixture="""
using System;
using UnityEngine;
using CardboardXR.Demos;
namespace UnityEngine {
 class SerializeField:Attribute {}
 class TextArea:Attribute {}
 class DisallowMultipleComponent:Attribute {}
 public class Obj { public static implicit operator bool(Obj v)=>v!=null; }
 public class MonoBehaviour:Obj { public Transform transform=new Transform(); }
 public class Transform:Obj { public bool IsChildOf(Transform t)=>false; }
 public class Camera:Obj {}
 public class Canvas:Obj {}
 namespace Video { public class VideoPlayer:Obj {} }
 public class Texture2D:Obj {}
 public class Material:Obj {
   public Texture2D image=new Texture2D();
   public bool HasProperty(string name)=>name=="_BaseMap";
   public Obj GetTexture(string name)=>image;
 }
 public class Renderer:Obj {public Material[] sharedMaterials={new Material()};}
 public class MeshRenderer:Renderer {}
 public class SkinnedMeshRenderer:Renderer {}
 public class GameObject:Obj {
   public GameObject scene=>this;
   public bool live;
   public Obj child;
   public Renderer mesh=new MeshRenderer();
   public bool IsValid()=>live;
   public T GetComponentInChildren<T>(bool all) where T:Obj =>child as T;
   public T[] GetComponentsInChildren<T>(bool all) where T:Obj =>new[]{mesh as T};
 }
}
class Probe {
 static void Check(bool ok, string test) {if(!ok)throw new Exception(test);}
 static void Main(){
   var m=new I10ClassroomContent();
   var asset=new GameObject();
   var image=asset.mesh.sharedMaterials[0].image;
   Check(m.Set("geography",m.transform,"asset"),"init");
   foreach(var blocked in new GameObject[]{null,new(){live=true},new(){child=new Camera()},new(){child=new Canvas()},new(){child=new UnityEngine.Video.VideoPlayer()}}){
     m.PermitCatalogMaps(asset);
     Check(m.Permits(image) && !m.Permits(new Texture2D()),"asset only");
     int old=I10ClassroomContent.Revision;
     m.PermitCatalogMaps(blocked);
     Check(!m.Permits(image) && I10ClassroomContent.Revision!=old,"old image survived rejection");
   }
   m.PermitCatalogMaps(asset);
   Check(m.Set("history",m.transform,"changed") && !m.Permits(image),"old map survived scope change");
   m.PermitCatalogMaps(asset);
   Check(!m.Permits(image),"scope");
   Console.WriteLine("PASS SIM CAST map cache revoked on null, live scene, camera, canvas, video, scope changes");
 }
}
"""
with tempfile.TemporaryDirectory() as tmp:
 p=Path(tmp)
 major=int(subprocess.check_output(['dotnet','--version']).split(b'.')[0])
 (p/'Test.csproj').write_text(f'<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net{major}.0</TargetFramework></PropertyGroup></Project>')
 (p/'Probe.cs').write_text(fixture)
 (p/source.name).write_bytes(source.read_bytes())
 subprocess.run(['dotnet','run','--project',str(p/'Test.csproj')],cwd=p,check=True)
