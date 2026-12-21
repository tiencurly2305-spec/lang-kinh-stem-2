using System;
using System.Linq;
using CardboardXR.Demos;
using UnityEditor;
using UnityEngine;
public static class StemCheck
{
    static int checks;
    static void Expect(bool b,string s) { if(!b)throw new Exception(s);checks++; }
    public static void Run()
    {
        checks=0;
        var p=new PracticeSession();
        for(int i=0;i<9;i++) {
            p.Reset(i); Expect(p.Index==i && !p.Paused && p.Scale==1,"reset");
            p.Act();
            if (i==2 || i==3 || i==5 || i==8) {
                Expect(p.Phase==PracticeSession.State.Held,"hold");
                p.Lost(); p.Act();
                Expect(p.Phase==PracticeSession.State.Lost && p.Position==0 && p.Scale==1,"freeze");
                p.Found(); Expect(p.Paused,"reacquire");
                p.Act(); Expect(!p.Paused && p.Position==0,"regrab");
                if (i==2||i==3) {
                    p.Act(-1); Expect(p.Phase==PracticeSession.State.Held,"off target");
                }
                p.Act();
            }
            if(i==7) {
                Expect(p.Phase==PracticeSession.State.Confirm,"palm"); p.Act();
            }
            if(i==5) {
                for(int j=0;j<20;j++)p.Act();
                Expect(p.Scale==2,"zoom max");p.Lost();p.Act(-1);
                Expect(p.Scale==2,"lost one hand");p.Found();p.Act();
                for(int j=0;j<22;j++)p.Act(-1);
                Expect(p.Scale==.5f,"zoom min");
            } else if(i==8) Expect(p.Position==1,"free");
            else Expect(p.Phase==PracticeSession.State.Done,"done "+i);
        }
        p.Lost(); p.Undo(); Expect(p.Position==1, "no undo during loss");
        p.Found(); p.Act(); p.Undo(); Expect(p.Position==0,"undo after regrab");
        p.Reset(8); p.Undo(); Expect(p.Position==0 && p.Feedback=="","new session");
        var scenes=EditorBuildSettings.scenes.Where(s=>s.enabled).ToArray();
        Expect(scenes.Length==12,"12 scenes");
        foreach(var s in scenes) Expect(AssetDatabase.AssetPathToGUID(s.path)==s.guid.ToString(),"scene "+s.path);
        var cat=AssetDatabase.LoadAssetAtPath<DemoCatalog>(AssetDatabase.GUIDToAssetPath(AssetDatabase.FindAssets("t:DemoCatalog")[0]));
        foreach(var id in new[]{"biology","physics","chemistry"}) Expect(cat.IndexOf(id)>=0,id);
        Debug.Log("STEM CHECK PASS "+checks);
    }
}

