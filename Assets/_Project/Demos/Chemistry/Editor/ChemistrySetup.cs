using CardboardXR.Demos;
using CardboardXR.Demos.Chemistry;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ProjectBootstrap
{
    public class ChemistrySetup : DemoSetup
    {
        public override string Name => "Chemistry";
        public override DemoCatalog.Entry Entry => new()
        {
            Id = "chemistry",
            Title = "Phòng hóa học",
            Tagline = "Khám phá phản ứng của sắt với axit clohiđric",
            Description = "Chọn dụng cụ, quan sát phản ứng rồi khám phá từng hạt.",
            Icon = "science",
            Tint = new Color(.03f,.49f,.46f),
            Requirements = new DemoRequirements { SixDof = Need.On, Passthrough = Need.Off, Hands = Need.On }
        };

        public override void BuildScene(string folder)
        {
            var obj = new SerializedObject(new GameObject("Phòng hóa học").AddComponent<ChemistryLab>());
            obj.FindProperty("labelFont").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Font>(folder+"/DejaVuSans.ttf");
            obj.FindProperty("surfaceShader").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Shader>(folder+"/Scripts/LabSurface.shader");
            obj.FindProperty("typeShader").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Shader>(folder+"/Scripts/LabType.shader");
            obj.ApplyModifiedPropertiesWithoutUndo();
        }

        [MenuItem("CardboardXR/Thử phòng hóa học")]
        static void Preview()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EditorSceneManager.OpenScene(new ChemistrySetup().ScenePath);
            EditorApplication.isPlaying = true;
        }
    }
}
