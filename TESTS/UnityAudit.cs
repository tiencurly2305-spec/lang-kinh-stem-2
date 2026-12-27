using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
public static class CoordinationAudit {
    static void Inspect(GameObject root, string path) {
        foreach(var component in root.GetComponentsInChildren<Component>(true)) {
            if(!component) throw new Exception("Missing component in "+path);
            using(var serialized=new SerializedObject(component)) {
                var p=serialized.GetIterator();
                while(p.Next(true)) {
                    if(p.propertyType==SerializedPropertyType.ObjectReference &&
                       !p.objectReferenceValue && p.objectReferenceEntityIdValue != EntityId.None)
                        throw new Exception(path+" broken reference "+component.name+" "+p.propertyPath);
                }
            }
        }
    }
    public static void Run(){
        foreach(var guid in AssetDatabase.FindAssets("t:Prefab",new[]{"Assets"})) {
            string path=AssetDatabase.GUIDToAssetPath(guid);
            Inspect(AssetDatabase.LoadAssetAtPath<GameObject>(path),path);
        }
        foreach(var scene in EditorBuildSettings.scenes)
            if(scene.enabled)
                foreach(var root in EditorSceneManager.OpenScene(scene.path).GetRootGameObjects())
                    Inspect(root,scene.path);
        Debug.Log("CoordinationAudit completed");
    }
}
