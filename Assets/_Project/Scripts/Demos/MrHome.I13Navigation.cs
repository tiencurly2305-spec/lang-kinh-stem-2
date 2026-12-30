using CardboardXR.UI;
using TMPro;
using UnityEngine;
using UnityEngine.Events;

namespace CardboardXR.Demos
{
    public sealed partial class MrHome
    {
        static readonly string[] K01Titles = {
            "TIẾNG ANH 3D · K01 · GIẢI PHẪU TIM",
            "TIẾNG ANH 3D · K01 · HÓA HỌC PHẢN ỨNG",
            "TIẾNG ANH 3D · K01 · VẬT LÍ & TOÁN HỌC"
        };
        static readonly string[] K01Bodies = {
            "• Left Ventricle /left ˈven.trɪ.kəl/: Tâm thất trái (thành cơ dày bơm máu giàu O₂).\n• Aorta /eɪˈɔː.tə/: Động mạch chủ.\n• Pulmonary Artery: Động mạch phổi · Valve: Van tim.",
            "• Redox Reaction /ˈriː.dɒks/: Phản ứng oxi hóa – khử (Fe + 2HCl → FeCl₂ + H₂↑).\n• Precipitate /prɪˈsɪp.ɪ.teɪt/: Kết tủa · Beaker: Cốc thủy tinh 250 mL.\n• Limiting Reactant: Chất phản ứng hết trước.",
            "• Simple Pendulum /ˈpen.dʒə.ləm/: Con lắc đơn (T = 2π√(L/g)).\n• Cross Section: Thiết diện hình lập phương.\n• Coordinate System Oxyz: Hệ trục tọa độ không gian 3 chiều."
        };
        static readonly string[] K01Speech = {
            "Left ventricle and aorta", "Redox reaction and beaker", "Simple pendulum and cross section"
        };
        static readonly string[] K01AudioHints = {
            "Phát âm chuẩn: Left Ventricle (tâm thất trái) · Aorta (động mạch chủ). Dùng AURA để luyện đọc.",
            "Phát âm chuẩn: Redox Reaction (phản ứng oxi hóa – khử) · Beaker (cốc thủy tinh).",
            "Phát âm chuẩn: Simple Pendulum (con lắc đơn) · Cross Section (thiết diện)."
        };

        static readonly string[] K02Titles = {
            "LỊCH SỬ · K02 · ĐIỆN BIÊN PHỦ 1954 (ĐỢT 1)",
            "LỊCH SỬ · K02 · ĐIỆN BIÊN PHỦ 1954 (ĐỢT 2–3)",
            "LỊCH SỬ · K02 · BẠCH ĐẰNG 938 (NGÔ QUYỀN)"
        };
        static readonly string[] K02Bodies = {
            "• 13/03 – 17/03/1954: Tiến công phân khu Bắc (Him Lam, Độc Lập, Bản Kéo).\n• Địa hình lòng chảo Mường Thanh dài ~18 km, rộng ~6–8 km, bao quanh bởi núi cao.\n• Chiến thuật: 'Đánh chắc, tiến chắc', đào giao thông hào vây lấn.",
            "• 30/03 – 07/05/1954: Tiến công các cứ điểm phía Đông (A1, C1, D1, E1) và tổng công kích.\n• 17h30 ngày 07/05/1954: Bắt sống tướng De Castries, kết thúc thắng lợi chiến dịch.\n• Ý nghĩa: Quyết định thắng lợi tại Hội nghị Giơ-ne-vơ 1954.",
            "• Cuối năm 938: Trận địa cọc gỗ bịt sắt tại cửa sông Bạch Đằng lợi dụng thủy triều.\n• Nhử thuyền chiến Nam Hán tiến sâu lúc triều lên, phản công khi triều rút.\n• Ý nghĩa: Chấm dứt hơn 1.000 năm Bắc thuộc, mở ra kỉ nguyên độc lập lâu dài."
        };
        static readonly string[] K02AudioHints = {
            "Thuyết minh K02: Đợt 1 (13–17/03/1954) mở màn tiêu diệt cụm cứ điểm Him Lam – Độc Lập.",
            "Thuyết minh K02: Đợt 2–3 (30/03–07/05/1954) làm chủ đồi A1 và hầm Đờ Cát, giải phóng Điện Biên Phủ.",
            "Thuyết minh K02: Chiến thắng Bạch Đằng năm 938 dựa vào quy luật thủy triều và trận địa cọc ngầm."
        };

        bool TryG13Panel(string prefab)
        {
            if (!I13Prefab.Get(prefab)) return false;
            bool hadWindow = window;
            var pose = hadWindow ? new Pose(window.position, window.rotation) : default;
            Clear();
            CloseSettingsForNavigation();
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
                if(action!=null && button.Button)
                {
                    button.Button.onClick.RemoveListener(action);
                    button.Button.onClick.AddListener(action);
                }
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
            int detail = PlayerPrefs.GetInt(LessonDetailKey, 1);
            string topic = FormatRecentLessonLabel(saved, detail);
            G13Label("ContinueTitle", topic.Length == 0 ? "Làm quen thao tác" : "Học tiếp · " + topic);
            G13Label("ContinueMeta", topic.Length == 0 ? "Luyện chụm chọn, kéo, thả và xoay" : "Tiếp tục đúng trạng thái bài gần nhất");
            G13Label("GateSub_0", "7 môn học và mô hình 3D");
            G13Label("GateSub_1", "Làm quen thao tác · Hóa MR");
            G13Label("GateSub_2", "PDF, YouTube, Trình duyệt & AURA");
            G13Button("BtnContinueLesson", ShellContinueLesson, topic.Length == 0 ? "Bắt đầu" : "Tiếp tục bài học");
            G13Button("Gate_Learning", Learning, "Học tập");
            G13Button("Gate_Practice", PracticeMenu, "Thực hành");
            G13Button("Gate_Apps", Applications, "Ứng dụng");
            G13Button("Gate_System", SystemPage, "Hệ thống");
            // Keep authored IDs/delegates for MR-01, but H03 uses the single
            // persistent action strip (Back / AURA / CAST) rather than showing duplicates.
            if (G13Button("BtnClassroomCast", Cast, "Trình chiếu lớp học") is M3Button headerCast)
                headerCast.gameObject.SetActive(false);
            if (G13Button("Dock_Home", null) is M3Button dockHome) dockHome.gameObject.SetActive(false);
            if (G13Button("Dock_Library", ShellOpenLibrary, "Thư viện") is M3Button dockLibrary &&
                dockLibrary.transform is RectTransform libraryRect)
                libraryRect.anchoredPosition = new Vector2(0, libraryRect.anchoredPosition.y);
            if (G13Button("Dock_Aura", Aura, "AURA") is M3Button dockAura) dockAura.gameObject.SetActive(false);
            if (G13Button("Dock_Cast", Cast, "Trình chiếu") is M3Button dockCast) dockCast.gameObject.SetActive(false);
            if (G13Button("Dock_Settings", null) is M3Button dockSettings) dockSettings.gameObject.SetActive(false);
            OnScreenRouteChanged?.Invoke("H03");
            OnHomeHubMounted?.Invoke(this, window);
            return true;
        }

        bool TryG13Learning()
        {
            if (!TryG13Panel("MR01_Nav_LearningSubjectsPanel")) return false;
            G13Label("Title", "Học tập · Danh mục 7 môn học");
            if (page.Find("GradeFilter") is Transform grade) grade.gameObject.SetActive(false);
            G13Button("Subj_Math", ShowModelGallery, "Toán học");
            G13Button("Subj_Physics", () => Enter("physics"), "Vật lý");
            G13Button("Subj_Chemistry", () => Enter("chemistry"), "Hóa học");
            G13Button("Subj_Biology", Biology, "Sinh học");
            G13Button("BtnSearchLessons", OpenLibrary, "Kho bài học");
            G13Label("Desc_0", "Hệ trục Oxyz và thiết diện");
            G13Label("Desc_1", "Con lắc, cảm ứng từ và sóng");
            G13Label("Desc_2", "Bàn Hóa MR tự do 39 chất");
            G13Label("Desc_3", "Cơ thể, tim và phổi 3D");
            G13Label("Desc_4", "Thuật ngữ song ngữ 3D & phát âm");
            G13Label("Desc_5", "Sa bàn Điện Biên Phủ & dòng thời gian");
            G13Label("Desc_6", "Trái Đất, núi lửa và kiến tạo mảng");
            var engBtn = G13Button("Subj_English", () => ShowExtendedSubject(0), "Tiếng Anh");
            if (engBtn) engBtn.Interactable = true;
            var histBtn = G13Button("Subj_History", () => ShowExtendedSubject(1), "Lịch sử");
            if (histBtn) histBtn.Interactable = true;
            var geoBtn = G13Button("Subj_Astronomy", ShowGeographyGallery, "Địa lý");
            if (geoBtn) geoBtn.Interactable = true;
            OnScreenRouteChanged?.Invoke("H04");
            G13Back("Trang chủ", Home);
            return true;
        }

        void ShowExtendedSubject(int tab, int cardIndex = 0, bool audioHintVisible = false)
        {
            VisitNavigation("extended:" + tab, () => ShowExtendedSubject(tab, cardIndex, audioHintVisible));
            int activeTab = tab == 1 ? 1 : 0;
            int totalCards = activeTab == 0 ? K01Titles.Length : K02Titles.Length;
            int idx = ((cardIndex % totalCards) + totalCards) % totalCards;
            SaveRecentLesson(activeTab == 0 ? "english" : "history", idx);
            OnScreenRouteChanged?.Invoke(activeTab == 0 ? "K01" : "K02");

            if (!TryG13Panel("MR01_ExtendedSubjectsPanel"))
            {
                Page(activeTab == 0 ? "Tiếng Anh (K01)" : "Lịch sử (K02)",
                    activeTab == 0 ? K01Titles[idx] : K02Titles[idx]);
                MrUi.Text(page, activeTab == 0 ? K01Bodies[idx] : K02Bodies[idx], 0, -10, 690, 120, 20, MrUi.White, true);
                Key(activeTab == 0 ? "Thẻ tiếp theo" : "Mốc tiếp theo", -140, -120, 220,
                    () => ShowExtendedSubject(activeTab, idx + 1), true);
                Key("Về Học tập", 140, -120, 220, Learning);
                return;
            }

            G13Label("Header", "MÔN MỞ RỘNG · TIẾNG ANH (K01), LỊCH SỬ (K02) & ĐỊA LÝ (K03)");
            var tabK01 = G13Button("Tiếng Anh (K01)", () => ShowExtendedSubject(0, 0), "Tiếng Anh (K01)");
            var tabK02 = G13Button("Lịch sử (K02)", () => ShowExtendedSubject(1, 0), "Lịch sử (K02)");
            var tabK03 = G13Button("Thiên văn (K03)", ShowGeographyGallery, "Địa lý (K03)");
            if (tabK01) tabK01.Selected = activeTab == 0;
            if (tabK02) tabK02.Selected = activeTab == 1;
            if (tabK03) tabK03.Selected = false;

            G13Label("ExtTitle", activeTab == 0 ? K01Titles[idx] : K02Titles[idx]);
            G13Label("ExtBody", activeTab == 0 ? K01Bodies[idx] : K02Bodies[idx]);
            G13Label("DiscText", audioHintVisible
                ? (activeTab == 0 ? K01AudioHints[idx] : K02AudioHints[idx])
                : $"Thẻ {idx + 1}/{totalCards} · K01/K02 tích hợp cùng một shell MR-01 (kéo thả & phóng to hai góc).");

            G13Button("BtnExtToggleAudio",
                () => {
                    ShowExtendedSubject(activeTab, idx, !audioHintVisible);
                    if (activeTab == 0 && !audioHintVisible && PronounceEnglish?.Invoke(K01Speech[idx]) != true)
                        G13Label("DiscText", K01AudioHints[idx] + " Chưa mở được giọng đọc.");
                },
                activeTab == 0 ? (audioHintVisible ? "Ẩn phiên âm" : "Phát âm mẫu") : (audioHintVisible ? "Ẩn thuyết minh" : "Thuyết minh"));
            G13Button("BtnExtTimeline",
                () => ShowExtendedSubject(activeTab, idx + 1, false),
                activeTab == 0 ? $"Thẻ từ ({idx + 1}/{totalCards})" : $"Mốc sử ({idx + 1}/{totalCards})");
            G13Back("Học tập", Learning);
        }

        bool TryG13Curriculum()
        {
            if (!TryG13Panel("MR01_Nav_CurriculumBrowserPanel")) return false;
            string[] lessons = { "Trái tim", "Phổi", "Cơ thể", "Gan", "Mắt", "Thận" };
            string[] summaries = { "Chọn cấu trúc và tách lớp tim.", "Quan sát hai phổi.", "Ẩn da để xem các cơ quan.",
                "Quan sát các phân đoạn gan.", "Khám phá cấu tạo mắt.", "Quan sát cấu trúc thận." };
            int[] organs = { 1, 2, 0, 3, 4, 5 };
            string[] groups = { "Cơ thể", "Cơ quan" };
            int selected=0, start=0;
            var open=G13Button("BtnOpenSelectedLesson",()=>Enter("biology",biologyOrgan:organs[selected]));
            if(!open)return false;
            G13Label("Header","Thư viện Sinh học");
            var chapters=new M3Button[groups.Length];
            var entries=new M3Button[3];
            void Select(int i)
            {
                selected=i;
                G13Label("SelTitle",lessons[i]);
                G13Label("SelDetails",summaries[i]);
                open.Text="Mở bài "+lessons[i];
                for(int j=0;j<entries.Length;j++)entries[j].Selected=start+j==i;
            }
            void Group(int g)
            {
                start=3*g;
                for(int j=0;j<entries.Length;j++)entries[j].Text=lessons[start+j];
                for(int j=0;j<chapters.Length;j++)chapters[j].Selected=j==g;
                Select(start);
            }
            for(int j=0;j<4;j++)
            {
                int slot=j;
                if(j<groups.Length)
                {
                    chapters[j]=G13Button("Chapter_"+j,()=>Group(slot),groups[j]);
                    if(!chapters[j])return false;
                    chapters[j].Interactable=true;
                }
                else if(G13Button("Chapter_"+j) is M3Button extra) extra.gameObject.SetActive(false);
                if(j<entries.Length)
                {
                    entries[j]=G13Button("Lesson_"+j,()=>Select(start+slot));
                    if(!entries[j])return false;
                }
                else if(G13Button("Lesson_"+j) is M3Button spare) spare.gameObject.SetActive(false);
            }
            Group(0);
            OnScreenRouteChanged?.Invoke("H05");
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
            Key("Giải phẫu Sinh học", 220, -page.rect.height * .5f - 31, 220, () => Enter("biology", true));
            OnScreenRouteChanged?.Invoke("H06");
            G13Back("Trang chủ", Home);
            return true;
        }
    }
}
