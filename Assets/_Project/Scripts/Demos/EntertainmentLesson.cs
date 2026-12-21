using UnityEngine;

namespace CardboardXR.Demos
{
    public sealed class EntertainmentLesson : LessonPanel
    {
        public override void OnDemoEnter(CoreServices core)
        {
            Open(core, "Giải trí", "entertainment");
            Note.text = "Chọn một hoạt động.";
            Add("Vẽ trong không gian", "paint", -139, -13);
            Add("Xem phim 360° / VR180", "video", 139, -13);
            Add("Bắt bóng", "rush", -181, -70, 170);
            Add("Khối lập phương", "sandbox", 0, -70, 180);
            Add("Cánh cổng", "portal", 181, -70, 170);
        }

        void Add(string title, string id, float x, float y, float width = 240)
            => GroupButton(Panel, title, x, y, width, () => Core.Demos.Enter(Core.Demos.Catalog.IndexOf(id)));
    }
}
