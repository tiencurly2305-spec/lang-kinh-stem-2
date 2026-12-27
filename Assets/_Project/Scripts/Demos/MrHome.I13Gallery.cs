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
            Key("Địa lý 3D", 0, -110, 240, ShowGeographyGallery);
        }

        static readonly string[] GeoNames = { "Trái Đất phân lớp", "Núi lửa tầng", "Kiến tạo mảng" };
        static readonly string[] GeoNotes = {
            "Cấu trúc 4 lớp: vỏ Trái Đất, manti, nhân ngoài và nhân trong.",
            "Mặt cắt núi lửa tầng: buồng magma, ống dẫn chính và miệng núi lửa.",
            "Hai mảng kiến tạo hội tụ tạo đới hút chìm và dãy núi lửa."
        };

        void ShowGeographyGallery()
        {
            Page("Địa lý · Mô hình 3D", "Chọn cấu trúc Trái Đất hoặc địa chất để quan sát và trình chiếu.");
            for (int i = 0; i < GeoNames.Length; i++)
            {
                int index = i;
                Key(GeoNames[index], (index - 1) * 227, -12, 214, () => ShowGeographyItem(index), true);
            }
            Key("Về Học tập", 0, -115, 220, Learning);
        }

        void ShowGeographyItem(int index)
        {
            Page(GeoNames[index], GeoNotes[index], false);
            Key("Các mô hình Địa lý", -205, -135, 220, ShowGeographyGallery);
            Key("Về Học tập", 205, -135, 220, Learning);

            gallery = BuildGeographyVisual(index).transform;
            gallery.SetParent(transform, false);
            // Register public Geography 3D root for Business 08 CAST multi-room support (C08.6).
            var classroom = gallery.gameObject.AddComponent<I10ClassroomContent>();
            classroom.Set("geography", gallery, GeoNames[index]);
            classroom.SetPublicText(GeoNotes[index]);

            gallery.rotation = window.rotation;
            gallery.position = window.position + window.up * .24f - window.forward * .22f;
            gallery.gameObject.AddComponent<I10HandTarget>();
            Key("CAST", -296, -65, 135, Cast);
            Key("Xoay 45°", 0, -137, 173, () => {
                if (gallery) gallery.Rotate(Vector3.up, 45f, Space.Self);
            });
        }

        public static GameObject BuildGeographyVisual(int index)
        {
            var root = new GameObject("GeoModel_" + index);
            var litMat = Resources.Load<Material>("I13/UrpPracticeLit");

            void AddPart(string name, PrimitiveType type, Vector3 pos, Vector3 scale, Color color)
            {
                var p = GameObject.CreatePrimitive(type);
                p.name = name;
                p.transform.SetParent(root.transform, false);
                p.transform.localPosition = pos;
                p.transform.localScale = scale;
                var r = p.GetComponent<Renderer>();
                if (litMat != null) r.sharedMaterial = litMat;
                var block = new MaterialPropertyBlock();
                block.SetColor("_BaseColor", color);
                r.SetPropertyBlock(block);
            }

            if (index == 0)
            {
                // Layered Earth cross-section spheres
                AddPart("Earth_Crust", PrimitiveType.Sphere, Vector3.zero, Vector3.one * 0.24f, new Color(0.18f, 0.56f, 0.85f));
                AddPart("Earth_Mantle", PrimitiveType.Sphere, new Vector3(0.06f, 0.03f, -0.05f), Vector3.one * 0.17f, new Color(0.92f, 0.42f, 0.14f));
                AddPart("Earth_Core", PrimitiveType.Sphere, new Vector3(0.11f, 0.05f, -0.09f), Vector3.one * 0.09f, new Color(1f, 0.85f, 0.24f));
            }
            else if (index == 1)
            {
                // Stratovolcano base + cone + magma conduit
                AddPart("Volcano_Base", PrimitiveType.Cube, new Vector3(0f, -0.06f, 0f), new Vector3(0.30f, 0.05f, 0.26f), new Color(0.45f, 0.36f, 0.28f));
                AddPart("Volcano_Cone", PrimitiveType.Cylinder, new Vector3(0f, 0.02f, 0f), new Vector3(0.18f, 0.08f, 0.18f), new Color(0.36f, 0.31f, 0.27f));
                AddPart("Volcano_MagmaConduit", PrimitiveType.Cylinder, new Vector3(0f, 0.03f, -0.05f), new Vector3(0.05f, 0.10f, 0.05f), new Color(0.96f, 0.28f, 0.10f));
            }
            else
            {
                // Tectonic subduction plates
                AddPart("Asthenosphere_Base", PrimitiveType.Cube, new Vector3(0f, -0.07f, 0f), new Vector3(0.34f, 0.05f, 0.20f), new Color(0.84f, 0.32f, 0.14f));
                AddPart("Oceanic_Plate", PrimitiveType.Cube, new Vector3(-0.08f, -0.02f, 0f), new Vector3(0.16f, 0.03f, 0.18f), new Color(0.18f, 0.48f, 0.72f));
                AddPart("Continental_Plate", PrimitiveType.Cube, new Vector3(0.08f, 0.01f, 0f), new Vector3(0.16f, 0.05f, 0.18f), new Color(0.48f, 0.62f, 0.36f));
            }
            return root;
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
