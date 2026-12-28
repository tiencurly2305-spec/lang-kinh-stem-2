using CardboardXR.UI;
using TMPro;
using UnityEngine;
using UnityEngine.Events;

namespace CardboardXR.Demos
{
    public sealed partial class MrHome
    {
        bool TryG13Panel(string prefab)
        {
            if (!I13Prefab.Get(prefab)) return false;
            bool hadWindow = window;
            var pose = hadWindow ? new Pose(window.position, window.rotation) : default;
            Clear();
            window = I13Panel.Mount(prefab, transform, Vector3.zero);
            if (!window) return false;
            page = window;
            window.localScale *= scale;
            if (hadWindow) window.SetPositionAndRotation(pose.position, pose.rotation);
            else Position(window, 1.55f, 2);
            if (!pinned) MrUi.DragHandle(window, core, -window.rect.height * .5f - 12f);
            OnWindowMounted?.Invoke(window, core, pinned);
            return true;
        }

        M3Button G13Button(string id, UnityAction action = null, string label = null)
        {
            foreach (var button in page.GetComponentsInChildren<M3Button>(true))
            {
                if (button.name != id) continue;
                if (label != null) button.Text = label;
                if (action != null) button.Button.onClick.AddListener(action);
                return button;
            }
            return null;
        }

        void G13Label(string id, string text)
        {
            foreach (var label in page.GetComponentsInChildren<TMP_Text>(true))
                if (label.name == id) { label.text = text; return; }
        }

        void G13Back(string label, UnityAction next)
            => Key(label, 0, -page.rect.height * .5f - 31, 190, next);

        bool TryG13Home()
        {
            if (!TryG13Panel("MR01_Nav_HomeHubPanel")) return false;
            string saved = PlayerPrefs.GetString(LessonKey);
            string topic = saved == "biology" ? "Trái tim" : saved == "physics" ? "Vật lý" :
                saved == "chemistry" ? "Hóa học" : "";
            G13Label("ContinueTitle", topic.Length == 0 ? "Làm quen thao tác" : "Học tiếp · " + topic);
            G13Label("ContinueMeta", topic.Length == 0 ? "Luyện chụm chọn, kéo, thả và xoay" : "Bài gần nhất trên thiết bị này");
            G13Label("GateSub_0", "Bài học và mô hình 3D");
            G13Label("GateSub_1", "Làm quen thao tác · Hóa MR");
            G13Label("GateSub_2", "Kho ứng dụng và AURA");
            G13Button("BtnContinueLesson", () => {
                if (topic.Length == 0) GoGuide(0);
                else Enter(saved, saved == "biology");
            }, topic.Length == 0 ? "Bắt đầu" : "Tiếp tục bài học");
            G13Button("Gate_Learning", Learning, "Học tập");
            G13Button("Gate_Practice", PracticeMenu, "Thực hành");
            G13Button("Gate_Apps", Applications, "Ứng dụng");
            G13Button("Gate_System", SystemPage, "Hệ thống");
            G13Button("BtnClassroomCast", Cast, "Trình chiếu lớp học");
            G13Button("Dock_Home", null).Interactable = false;
            G13Button("Dock_Library", ShellOpenLibrary, "Thư viện");
            G13Button("Dock_Aura", Aura, "AURA");
            var dockCast = G13Button("Dock_Cast", Cast, "Trình chiếu");
            if (dockCast) dockCast.gameObject.SetActive(true);
            G13Button("Dock_Settings", SystemPage, "Hệ thống");
            OnHomeHubMounted?.Invoke(this, window);
            return true;
        }

        bool TryG13Learning()
        {
            if (!TryG13Panel("MR01_Nav_LearningSubjectsPanel")) return false;
            G13Label("Title", "Học tập · Các môn học");
            if (page.Find("GradeFilter") is Transform grade) grade.gameObject.SetActive(false);
            G13Button("Subj_Math", ShowModelGallery, "Toán học");
            G13Button("Subj_Physics", () => Enter("physics"), "Vật lý");
            G13Button("Subj_Chemistry", () => Enter("chemistry"), "Hóa học");
            G13Button("Subj_Biology", Biology, "Sinh học");
            G13Button("BtnSearchLessons", OpenLibrary, "Kho bài học");
            G13Label("Desc_0", "Hệ trục Oxyz và thiết diện");
            G13Label("Desc_1", "Thực hành cảm ứng điện từ");
            G13Label("Desc_2", "Bàn Hóa MR tự do");
            G13Label("Desc_3", "Cơ thể, tim và phổi 3D");
            G13Label("Desc_4", "Chưa có trong bản này");
            G13Label("Desc_5", "Chưa có trong bản này");
            G13Label("Desc_6", "Trái Đất, núi lửa và kiến tạo mảng");
            G13Button("Subj_English").Interactable = false;
            G13Button("Subj_History").Interactable = false;
            var geoBtn = G13Button("Subj_Astronomy", ShowGeographyGallery, "Địa lý");
            if (geoBtn) geoBtn.Interactable = true;
            G13Back("Trang chủ", Home);
            return true;
        }

        bool TryG13Curriculum()
        {
            if (!TryG13Panel("MR01_Nav_CurriculumBrowserPanel")) return false;
            string[] lessons = { "Trái tim người", "Phổi người", "Cơ thể người" };
            string[] summaries = { "Quan sát 38 cấu trúc, xoay mô hình, tách lớp và đọc giải thích ngoại tuyến.",
                "Quan sát hai phổi và hình thái hệ hô hấp.",
                "Xem vị trí các cơ quan và ẩn lớp da để quan sát bên trong." };
            int[] organs = { 1, 2, 0 };
            int selected = 0;
            var open = G13Button("BtnOpenSelectedLesson", () => Enter("biology", biologyOrgan: organs[selected]));
            G13Label("Header", "Thư viện Sinh học");
            G13Button("Chapter_0", null, "Giải phẫu cơ thể").Interactable = false;
            for (int index = 1; index < 4; index++) G13Button("Chapter_" + index).gameObject.SetActive(false);
            G13Button("Lesson_3").gameObject.SetActive(false);
            var buttons = new M3Button[lessons.Length];
            void Select(int index)
            {
                selected = index;
                G13Label("SelTitle", lessons[index]);
                G13Label("SelDetails", summaries[index]);
                open.Text = index == 0 ? "Mở bài Trái tim" : "Mở bài " + lessons[index];
                for (int i = 0; i < buttons.Length; i++) buttons[i].Selected = i == index;
            }
            for (int i = 0; i < buttons.Length; i++)
            {
                int index = i;
                buttons[i] = G13Button("Lesson_" + index, () => Select(index), lessons[index]);
            }
            Select(0);
            G13Back("Học tập", Learning);
            return true;
        }

        bool TryG13Practice()
        {
            if (!TryG13Panel("MR01_Nav_PracticeGatewayPanel")) return false;
            G13Label("Title", "Thực hành");
            G13Button("BtnOnboarding28", () => GoGuide(0), "Làm quen thao tác");
            G13Button("BtnCreativeSandbox", () => Enter("sandbox"), "Không gian sáng tạo");
            G13Button("BtnFreeLabMR", () => Enter("chemistry"), "Bàn Hóa MR");
            G13Back("Trang chủ", Home);
            return true;
        }
    }
}
