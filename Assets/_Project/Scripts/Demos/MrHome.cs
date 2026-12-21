using CardboardXR.UI;
using TMPro;
using UnityEngine;
using UnityEngine.Events;

namespace CardboardXR.Demos
{
    public sealed class MrHome : MonoBehaviour
    {
        const string SetupKey = "mr01-calibrated";
        const string LessonKey = "mr01-recent";
        CoreServices core;
        AppLibrary library;
        RectTransform window;
        RectTransform page;
        RectTransform nav;
        TMP_Text cameraState;
        bool active, pinned, compact, first = true;
        int guide;
        float scale = 1f;
        int requestedRecenterFrame = -1;
        readonly PracticeSession practice = new();
        static readonly string[] Actions = { "Trỏ mục tiêu", "Chọn khối", "Kéo tới đích", "Thả", "Xoay phải",
            "Phóng lớn", "Vuốt trái", "Mở bảng", "Di chuyển" };

        public void Open(CoreServices services, AppLibrary apps)
        {
            if (!core)
            {
                core = services;
                library = apps;
                core.Settings.OpenChanged += SettingsChanged;
                core.Gaze.OnHold.AddListener(QueueRecenter);
            }
            active = true;
            if (first)
            {
                first = false;
                if (PlayerPrefs.GetInt(SetupKey) == 0) { Welcome(); return; }
                if (PlayerPrefs.GetInt("mr01-camera") == 1) core.CameraMode.SetEnabled(true);
            }
            Home();
        }

        public void CloseForLesson(DemoCatalog.Entry entry)
        {
            active = false;
            Clear();
            if (entry.Id == "biology" || entry.Id == "physics" || entry.Id == "chemistry")
            {
                PlayerPrefs.SetString(LessonKey, entry.Id);
                PlayerPrefs.Save();
            }
        }

        void SettingsChanged(bool opened)
        {
            if (!active) return;
            if (opened) Clear();
            else Home();
        }

        void Clear()
        {
            if (window) { window.gameObject.SetActive(false); Destroy(window.gameObject); }
            if (nav) { nav.gameObject.SetActive(false); Destroy(nav.gameObject); }
            window = page = nav = null;
            cameraState = null;
        }

        void OnDestroy()
        {
            if (core && core.Settings) core.Settings.OpenChanged -= SettingsChanged;
            if (core && core.Gaze) core.Gaze.OnHold.RemoveListener(QueueRecenter);
            Clear();
        }

        void Update()
        {
            if (cameraState && cameraState.text != core.CameraMode.Status)
                cameraState.text = core.CameraMode.Status;
        }

        void Page(string title, string subtitle, bool withNav = true)
        {
            bool retainPose = window && withNav && nav;
            var priorWindow = window ? new Pose(window.position, window.rotation) : default;
            var priorNav = nav ? new Pose(nav.position, nav.rotation) : default;
            Clear();
            window = MrUi.Window(title, transform, 780, 386, 1.55f * scale);
            if (retainPose) window.SetPositionAndRotation(priorWindow.position, priorWindow.rotation);
            else Position(window, 1.55f, 2);
            page = M3.Group("Trang", window, Vector2.zero, window.sizeDelta);
            cameraState = MrUi.Text(page, core.CameraMode.Status, 230, 145, 280, 42, 19, MrUi.Cyan);
            MrUi.Text(page, title, -148, 144, 420, 53, 33, left: true);
            MrUi.Text(page, subtitle, 0, 93, 710, 40, 22, MrUi.Muted, true);
            MrUi.Accent(page, 712, 65);
            if (!pinned) MrUi.DragHandle(window, core, -175);
            if (!withNav) return;
            nav = MrUi.Window("Điều hướng", transform, 740, 65, 1.55f);
            if (retainPose) nav.SetPositionAndRotation(priorNav.position, priorNav.rotation);
            else Position(nav, 1.55f, -18);
            MrUi.Button(nav, "Trang chủ", -286, 0, 132, Home);
            MrUi.Button(nav, "Thư viện", -143, 0, 132, Learning);
            MrUi.Button(nav, "AURA", 0, 0, 132, Aura);
            MrUi.Button(nav, "Trình chiếu", 143, 0, 132, Cast);
            MrUi.Button(nav, "Cài đặt", 286, 0, 132, SystemPage);
        }

        void Position(RectTransform panel, float distance, float pitch)
        {
            var view = new Pose(core.Head.position, core.Head.rotation);
            var pose = MrWindowPlacement.InView(view, distance, pitch);
            panel.SetPositionAndRotation(pose.position, pose.rotation);
        }

        void QueueRecenter()
        {
            if (active && window) requestedRecenterFrame = Time.frameCount;
        }

        void LateUpdate()
        {
            // GazePointer's existing hold binding also recenters head pose. Sample the new
            // pose on the next frame, after tracking has applied the new heading.
            if (requestedRecenterFrame < 0 || Time.frameCount <= requestedRecenterFrame) return;
            requestedRecenterFrame = -1;
            RecenterOpenWindow();
        }

        void RecenterOpenWindow()
        {
            if (!active || !window) return;
            Position(window, 1.55f, 2);
            if (nav) Position(nav, 1.55f, -18);
        }

        void Key(string label, float x, float y, float width, UnityAction action, bool primary = false, string icon = null)
            => MrUi.Button(page, label, x, y, width, action, primary, icon);

        void Welcome()
        {
            Page("Lăng Kính STEM 2.0", "Không gian học tập", false);
            M3.Icon("Lăng kính", page, "view_in_ar", 85, new Vector2(0, 8), MrUi.Cyan);
            Key("Bắt đầu", 0, -102, 238, Calibration, true);
        }

        void Calibration()
        {
            Page("Hiệu chỉnh", "Đặt máy ngang. Giữ chạm vùng trống để gọi lại bảng.", false);
            Key("Căn hướng nhìn", -164, 0, 290, () => { core.Fusion.Recenter(); Position(window, 1.55f, 2); });
            Key(core.Rig.IsMono ? "Chế độ hai mắt" : "Chế độ điện thoại", 164, 0, 290,
                () => { core.Rig.ToggleMono(); Calibration(); });
            Key("Vào trang chủ", -164, -101, 290, () => FinishSetup(false));
            Key("Bật camera và tiếp tục", 164, -101, 290, () => FinishSetup(true), true);
        }

        void FinishSetup(bool camera)
        {
            PlayerPrefs.SetInt(SetupKey, 1);
            PlayerPrefs.Save();
            if (camera) core.CameraMode.SetEnabled(true);
            Home();
        }

        void Home()
        {
            Page("Trang chủ", "Lăng Kính STEM 2.0");
            MrUi.Tile(page, "Học tập", "school", -260, 6, 160, Learning, true);
            MrUi.Tile(page, "Thực hành", "science", -87, 6, 160, PracticeMenu);
            MrUi.Tile(page, "Ứng dụng", "apps", 87, 6, 160, Applications);
            MrUi.Tile(page, "Hệ thống", "settings", 260, 6, 160, SystemPage);
            string saved = PlayerPrefs.GetString(LessonKey);
            string name = saved == "biology" ? "Trái tim" : saved == "physics" ? "Vật lý" : "Hóa học";
            Key(string.IsNullOrEmpty(saved) ? "Khám phá thư viện" : "Học tiếp · " + name, -164, -83, 300,
                () => { if (string.IsNullOrEmpty(saved)) Learning(); else Enter(saved, saved == "biology"); });
            Key("Trình chiếu lớp học", 164, -83, 300, Cast, true);
            Key("Làm quen thao tác", 0, -138, 280, PracticeMenu);
        }

        void Learning()
        {
            Page("Học tập", "Các môn học và mô hình");
            Key("Sinh học", -235, 12, 214, Biology, true);
            Key("Vật lý", 0, 12, 214, () => Enter("physics"));
            Key("Hóa học", 235, 12, 214, () => Enter("chemistry"));
            LessonPanel.SubjectIcon(page, "biology", new Vector2(-235,-75), 76);
            LessonPanel.SubjectIcon(page, "physics", new Vector2(0,-75), 76);
            LessonPanel.SubjectIcon(page, "chemistry", new Vector2(235,-75), 76);
            Key("Kho bài học", 0, -137, 246, OpenLibrary);
        }

        void Biology()
        {
            Page("Thư viện Sinh học", "Cơ thể người  /  Hệ tuần hoàn");
            MrUi.Text(page, "CƠ QUAN\nHệ tuần hoàn\nCơ thể và cấu trúc", -242, -40, 228, 160, 22, MrUi.Muted, true);
            MrUi.Text(page, "Trái tim người\nMô hình 3D có thể xoay,\nchọn bộ phận và tách lớp.", 20, -34, 290, 161, 25, MrUi.White, true);
            LessonPanel.SubjectIcon(page, "biology", new Vector2(259, 5), 80);
            Key("Mở bài Trái tim", 244, -92, 230, () => Enter("biology", true), true);
            Key("Các cơ quan", -237, -130, 228, () => Enter("biology"));
        }

        void Enter(string id, bool heart = false)
        {
            var cat = core.Demos.Catalog;
            if (!cat.TryGet(cat.IndexOf(id), out var item)) return;
            core.InitialBiologyOrgan = heart ? 1 : 0;
            active = false;
            Clear();
            core.Demos.Enter(item);
        }

        void OpenLibrary() { Clear(); library.Open(); }
        void Applications()
        {
            Page("Ứng dụng", "Kho không gian và học liệu có sẵn");
            Key("Kho ứng dụng", -155, -26, 270, OpenLibrary, true);
            Key("Thực hành tự do", 155, -26, 270, () => Enter("sandbox"));
        }
        void Aura()
        {
            Page("AURA", "Vào bài học để mở thẻ giải thích theo chủ đề.");
            Key("Mở bài Trái tim", 0, -50, 300, () => Enter("biology", true), true);
        }
        void SystemPage()
        {
            Page("Hệ thống", "Camera, cửa sổ và cấu hình kính");
            Key(core.CameraMode.WantsCamera ? "Tắt nền camera" : "Bật nền camera", -232, 10, 212,
                () => { core.CameraMode.SetEnabled(!core.CameraMode.WantsCamera); SystemPage(); });
            Key("Hiệu chỉnh", 0, 10, 212, Calibration);
            Key("Cài đặt kính", 232, 10, 212, () => { Clear(); core.Settings.Open(); library.Show(false); });
            Key(pinned ? "Bỏ ghim" : "Ghim cửa sổ", -232, -62, 212, () => { pinned = !pinned; SystemPage(); });
            Key(compact ? "Phóng to" : "Thu gọn", 0, -62, 212, () => { compact = !compact; scale = compact ? .85f : 1f; SystemPage(); });
            Key("Gọi về trước mặt", 232, -62, 212, RecenterOpenWindow);
            Key("Thử mở camera lại", 0, -130, 270, () => core.CameraMode.SetEnabled(true));
        }
        void Cast()
        {
            Page("Trình chiếu lớp học", "Người xem cùng Wi-Fi có thể thấy mô hình, giao diện và nền camera.");
            var cast = library.GetComponent<CardboardXR.Stereo.SpectatorBroadcast>();
            if (!cast) { MrUi.Text(page, "Bộ trình chiếu chưa khả dụng", 0, -20, 710, 48); return; }
            if (cast.IsBroadcasting)
                MrUi.Text(page, "Đang phát\n" + cast.JoinAddress, 0, -25, 710, 54, 24, MrUi.Cyan);
            else
                MrUi.Text(page, "Chỉ bật khi sẵn sàng chia sẻ hình ảnh lớp học.", 0, -25, 710, 54);
            Key(cast.IsBroadcasting ? "Dừng phát" : "Bắt đầu phát", 0, -103, 260, () => { cast.Toggle(); Cast(); }, true);
        }
        void PracticeMenu()
        {
            Page("Thực hành", "Làm quen thao tác trước khi vào bài học");
            Key("Làm quen thao tác", -180, -23, 322, () => GoGuide(0), true);
            Key("Thực hành tự do", 180, -23, 322, () => Enter("sandbox"));
        }
        static readonly string[] GuideTitles = { "Căn hướng nhìn", "Nhận diện tay", "Chỉ vào khối",
            "Chụm chọn", "Chụm giữ và kéo", "Tách ngón thả vật", "Xoay cổ tay", "Hai tay phóng to",
            "Mở lòng bàn tay", "AURA trong bài học", "Mất dấu tay", "Khung kính lúp" };
        static readonly int[] GuideSteps = { -1, -1, 0, 1, 2, 3, 4, 5, 7, -1, 2, 5 };

        void GoGuide(int step)
        {
            guide = step;
            if (GuideSteps[step] >= 0) practice.Reset(GuideSteps[step]);
            Practice();
        }

        void Practice()
        {
            int i = GuideSteps[guide];
            string mode = i < 0 ? "Hướng dẫn" : "Mô phỏng bằng cảm ứng hoặc C120";
            Page(GuideTitles[guide], $"Bài {guide+1} / 12 · {mode}", false);
            if (i < 0)
            {
                if (guide == 0)
                {
                    MrUi.Text(page, "Nhìn thẳng và căn lại hướng nhìn.", 0, 0, 650, 44);
                    Key("Căn hướng nhìn", 0, -68, 260, () => { core.Fusion.Recenter(); Position(window,1.55f,2); }, true);
                }
                else if (guide == 1)
                {
                    MrUi.Text(page, "Đưa tay vào vùng camera. Bộ nhận diện hiện có\nchỉ báo trạng thái tay đang theo dõi.", 0, 4, 650, 68);
                    Key("Kiểm tra tay", 0, -68, 270, () => {
                        MrUi.Text(page, core.HandTracker.IsTracking ? "Đã nhận thấy tay" : "Chưa nhận thấy tay",
                            0, -29, 340, 28, 21, MrUi.Cyan);
                    }, true);
                }
                else
                {
                    MrUi.Text(page, "Trong bài Trái tim, bấm AURA để mở thẻ giải thích.", 0, 0, 660, 56);
                    Key("Mở bài Trái tim", 0, -69, 260, () => Enter("biology", true), true);
                }
            }
            else
            {
                var size = new Vector2(guide == 11 ? 76 : 44, 44) * practice.Scale;
                var block = M3.Surface("Khối luyện tập", page, new Vector2(practice.Position*120, 13),
                    size, practice.Paused ? new Color32(248,184,90,255) : MrUi.Cyan, 7);
                block.rectTransform.localRotation = Quaternion.Euler(0,0,practice.Angle);
                bool held = practice.Phase == PracticeSession.State.Held;
                bool holdStep = i == 2 || i == 3 || i == 5;
                string action = practice.Phase == PracticeSession.State.Lost ? "Tìm lại tay" :
                    practice.Phase == PracticeSession.State.Found || holdStep && !held ? "Nắm vật" :
                    practice.Phase == PracticeSession.State.Confirm ? "Xác nhận" : Actions[i];
                MrUi.Text(page, practice.Feedback, 0, -40, 696, 37, 21, MrUi.Muted);
                Key("Thử lại", -246, -96, 206, () => GoGuide(guide));
                Key(action, 0, -96, 234, () => {
                    if (practice.Phase == PracticeSession.State.Lost) practice.Found();
                    else practice.Act();
                    Practice();
                }, true);
                if (guide == 10 && held) Key("Mô phỏng mất dấu", 246, -96, 206, () => { practice.Lost(); Practice(); });
            }
            Key(guide == 0 ? "Thực hành" : "Trước", -237, -151, 189,
                () => { if (guide == 0) PracticeMenu(); else GoGuide(guide-1); });
            Key("Bỏ qua", 0, -151, 184, PracticeMenu);
            Key(guide == 11 ? "Kết thúc" : "Tiếp theo", 237, -151, 189,
                () => { if (guide == 11) PracticeMenu(); else GoGuide(guide+1); });
        }
    }
}
