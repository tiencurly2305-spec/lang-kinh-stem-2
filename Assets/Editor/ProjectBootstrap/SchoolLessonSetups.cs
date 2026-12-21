using CardboardXR.Demos;
using UnityEditor;
using UnityEngine;

namespace ProjectBootstrap
{
    public abstract class SchoolLessonSetup<T> : DemoSetup where T : LessonPanel
    {
        public override void BuildScene(string folder)
        {
            var component = new GameObject(Entry.Title).AddComponent<T>();
            var fields = new SerializedObject(component);
            fields.FindProperty("surfaceShader").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Shader>(
                "Assets/_Project/Demos/Chemistry/Scripts/LabSurface.shader");
            fields.FindProperty("outlineShader").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Shader>(
                "Assets/_Project/Demos/Chemistry/Scripts/ModelOutline.shader");
            var line = fields.FindProperty("lineShader");
            if (line != null)
                line.objectReferenceValue = AssetDatabase.LoadAssetAtPath<Shader>(
                    "Assets/_Project/Demos/Chemistry/Scripts/ModelLine.shader");
            fields.ApplyModifiedPropertiesWithoutUndo();
        }

        protected DemoCatalog.Entry Lesson(string id, string title, string description, string icon) => new()
        {
            Id = id, Title = title, Tagline = description, Description = description, Icon = icon,
            Tint = new Color(.22f,.43f,.52f),
            Requirements = new DemoRequirements { SixDof = Need.On, Passthrough = Need.On, Hands = Need.On }
        };
    }

    public sealed class BiologySetup : SchoolLessonSetup<BiologyLesson>
    {
        public override string Name => "Biology";
        public override DemoCatalog.Entry Entry =>
            Lesson("biology", "Sinh học", "Xem cơ thể người và tách các phần của cơ quan", "science");
    }

    public sealed class PhysicsSetup : SchoolLessonSetup<PhysicsLesson>
    {
        public override string Name => "Physics";
        public override DemoCatalog.Entry Entry =>
            Lesson("physics", "Vật lí", "Phân rã, đường sức từ và sóng điện từ", "science");
    }

    public sealed class HistorySetup : SchoolLessonSetup<HistoryLesson>
    {
        public override string Name => "History";
        public override DemoCatalog.Entry Entry =>
            Lesson("history", "Lịch sử", "Tư liệu Điện Biên Phủ, Hà Nội 1972 và Bạch Đằng", "history");
    }

    public sealed class EntertainmentSetup : SchoolLessonSetup<EntertainmentLesson>
    {
        public override string Name => "Entertainment";
        public override DemoCatalog.Entry Entry =>
            Lesson("entertainment", "Giải trí", "Vẽ, xem video và chơi trong không gian", "apps");
    }
}
