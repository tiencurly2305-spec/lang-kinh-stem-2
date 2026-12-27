using UnityEngine;

namespace CardboardXR.Demos
{
    public sealed partial class MrHome
    {
        Transform gallery;
        static readonly string[] GalleryAssets = {
            "MR01_Phys_TriplePendulum", "MR01_Math_OxyzAxes", "MR01_Math_CubeCrossSection"
        };
        static readonly string[] GalleryNames = { "Ba con lắc", "Hệ trục Oxyz", "Thiết diện lập phương" };
        static readonly string[] GalleryNotes = {
            "Mô hình tham chiếu · ba chiều dài 0,20 m, 0,45 m và 0,80 m.",
            "Ba trục vuông góc cùng đi qua gốc O · xoay để quan sát.",
            "Khối lập phương và một thiết diện lục giác qua tâm."
        };

        void ShowModelGallery()
        {
            Page("Mô hình Toán và Vật lý", "Chọn một mô hình để quan sát.");
            for (int i = 0; i < GalleryAssets.Length; i++)
            {
                int index = i;
                Key(GalleryNames[index], (index - 1) * 227, -12, 214, () => ShowGalleryItem(index), true);
            }
        }

        void ShowGalleryItem(int index)
        {
            var prefab = I13Prefab.Get(GalleryAssets[index]);
            Page(GalleryNames[index], GalleryNotes[index], false);
            Key("Các mô hình", -205, -135, 220, ShowModelGallery);
            Key("Về Học tập", 205, -135, 220, Learning);
            if (!prefab) return;
            gallery = Instantiate(prefab, transform, false).transform;
            // Register the actual displayed model, not the entire lobby or screen.
            var classroom = gallery.gameObject.AddComponent<I10ClassroomContent>();
            classroom.Set(index == 0 ? "physics" : "math", gallery, GalleryNames[index]);
            classroom.SetPublicText(GalleryNotes[index]);
            var meshes = gallery.GetComponentsInChildren<Renderer>();
            if (meshes.Length == 0) return;
            var bounds = meshes[0].bounds;
            foreach (var renderer in meshes) bounds.Encapsulate(renderer.bounds);
            var center = gallery.InverseTransformPoint(bounds.center);
            float size = .46f / Mathf.Max(.01f, bounds.size.magnitude);
            gallery.localScale *= size;
            gallery.rotation = window.rotation;
            gallery.position = window.position - window.forward * .24f - gallery.TransformVector(center);
            gallery.gameObject.AddComponent<I10HandTarget>();
            Key("CAST", -296, -65, 135, Cast);
            Key("Xoay 45°", 0, -137, 173, () => {
                if (gallery) gallery.Rotate(Vector3.up, 45f, Space.Self);
            });
        }

        void ClearGallery()
        {
            if (!gallery) return;
            gallery.gameObject.SetActive(false);
            Destroy(gallery.gameObject);
            gallery = null;
        }
    }
}
