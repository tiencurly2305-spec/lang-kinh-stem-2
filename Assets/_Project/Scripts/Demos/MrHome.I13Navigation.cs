using CardboardXR.UI;
using CardboardXR.Interaction;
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
            "TIẾNG ANH 3D · K01 · VẬT LÍ & TOÁN HỌC",
            "TRÁI ĐẤT","NÚI LỬA","ỐNG NGHIỆM","MÁY BIẾN ÁP","ĐỘNG CƠ","HỆ MẶT TRỜI"
        };
        static readonly string[] K01Bodies = {
            "• Left Ventricle /left ˈven.trɪ.kəl/: Tâm thất trái (thành cơ dày bơm máu giàu O₂).\n• Aorta /eɪˈɔː.tə/: Động mạch chủ.\n• Pulmonary Artery: Động mạch phổi · Valve: Van tim.",
            "• Redox Reaction /ˈriː.dɒks/: Phản ứng oxi hóa – khử (Fe + 2HCl → FeCl₂ + H₂↑).\n• Precipitate /prɪˈsɪp.ɪ.teɪt/: Kết tủa · Beaker: Cốc thủy tinh 250 mL.\n• Limiting Reactant: Chất phản ứng hết trước.",
            "• Simple Pendulum /ˈpen.dʒə.ləm/: Con lắc đơn (T = 2π√(L/g)).\n• Cross Section: Thiết diện hình lập phương.\n• Coordinate System Oxyz: Hệ trục tọa độ không gian 3 chiều.",
            "Earth rotates on its axis. Trái Đất tự quay quanh trục.",
            "Magma rises inside a volcano. Magma đi lên trong núi lửa.",
            "A test tube holds small samples. Ống nghiệm chứa mẫu nhỏ.",
            "A transformer changes AC voltage. Máy biến áp thay đổi điện áp xoay chiều.",
            "A motor turns electrical energy into mechanical energy. Động cơ điện biến điện năng thành cơ năng.",
            "The planets orbit the Sun. Các hành tinh chuyển động quanh Mặt Trời."
        };
        static readonly string[] K01AudioHints = {
            "Phát âm chuẩn: Left Ventricle (tâm thất trái) · Aorta (động mạch chủ). Dùng AURA để luyện đọc.",
            "Phát âm chuẩn: Redox Reaction (phản ứng oxi hóa – khử) · Beaker (cốc thủy tinh).",
            "Phát âm chuẩn: Simple Pendulum (con lắc đơn) · Cross Section (thiết diện).",
            "Earth · Trái Đất","Volcano · núi lửa","Test tube · ống nghiệm",
            "Transformer · máy biến áp","Motor · động cơ","Solar system · hệ Mặt Trời"
        };

        static readonly string[] K02Titles = {
            "LỊCH SỬ · K02 · ĐIỆN BIÊN PHỦ 1954 (ĐỢT 1)",
            "LỊCH SỬ · K02 · ĐIỆN BIÊN PHỦ 1954 (ĐỢT 2–3)",
            "LỊCH SỬ · K02 · BẠCH ĐẰNG 938 (NGÔ QUYỀN)",
            "LỊCH SỬ · K02 · HÀ NỘI 1972"
        };
        static readonly string[] K02Bodies = {
            "• 13/03 – 17/03/1954: Tiến công phân khu Bắc (Him Lam, Độc Lập, Bản Kéo).\n• Địa hình lòng chảo Mường Thanh dài ~18 km, rộng ~6–8 km, bao quanh bởi núi cao.\n• Chiến thuật: 'Đánh chắc, tiến chắc', đào giao thông hào vây lấn.",
            "• 30/03 – 07/05/1954: Tiến công các cứ điểm phía Đông (A1, C1, D1, E1) và tổng công kích.\n• 17h30 ngày 07/05/1954: Bắt sống tướng De Castries, kết thúc thắng lợi chiến dịch.\n• Ý nghĩa: Quyết định thắng lợi tại Hội nghị Giơ-ne-vơ 1954.",
            "• Cuối năm 938: Trận địa cọc gỗ bịt sắt tại cửa sông Bạch Đằng lợi dụng thủy triều.\n• Nhử thuyền chiến Nam Hán tiến sâu lúc triều lên, phản công khi triều rút.\n• Ý nghĩa: Chấm dứt hơn 1.000 năm Bắc thuộc, mở ra kỉ nguyên độc lập lâu dài.",
            "18–29/12/1972 · Cuộc tập kích đường không tập trung vào Hà Nội và Hải Phòng. Chọn Tư liệu để xem ảnh minh họa, chú thích và nguồn bài học."
        };
        static readonly string[] K02AudioHints = {
            "Thuyết minh K02: Đợt 1 (13–17/03/1954) mở màn tiêu diệt cụm cứ điểm Him Lam – Độc Lập.",
            "Thuyết minh K02: Đợt 2–3 (30/03–07/05/1954) làm chủ đồi A1 và hầm Đờ Cát, giải phóng Điện Biên Phủ.",
            "Thuyết minh K02: Chiến thắng Bạch Đằng năm 938 dựa vào quy luật thủy triều và trận địa cọc ngầm.",
            "Hà Nội 1972 · Vị trí minh họa, không theo tỉ lệ."
        };

        bool TryG13Panel(string prefab)
        {
            var source=TryLoadCatalogPrefab?.Invoke(prefab) ?? I13Prefab.Get(prefab);
            if(!source || !(source.transform is RectTransform))return false;
            bool hadWindow = window;
            var pose = hadWindow ? new Pose(window.position, window.rotation) : default;
            Clear();
            CloseSettingsForNavigation();
            var instance=Instantiate(source,transform,false);
            window=instance.transform as RectTransform;
            if(!instance.GetComponent<GazeCanvas>())instance.AddComponent<GazeCanvas>();
            foreach(var text in instance.GetComponentsInChildren<TMP_Text>(true))
            {
                text.raycastTarget=false;
                if(text.name=="ExtBody" || text.name=="DiscText" || text.name=="ExtTitle")
                {
                    text.enableAutoSizing=true;
                    text.fontSizeMin=12f;text.fontSizeMax=text.name=="ExtTitle" ? 17f : 15f;
                }
            }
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

        static readonly string[] Vocabulary={"Heart","Beaker","Pendulum","Earth","Volcano","Test tube","Transformer","Motor","Solar system"};
        static readonly string[] Meanings={"Trái tim","Cốc có mỏ","Con lắc","Trái Đất","Núi lửa","Ống nghiệm","Máy biến áp","Động cơ","Hệ Mặt Trời"};
        static readonly string[] WordModels={"Grap_bio_hra_heart_4chamber_separable","MR01_Chem_Beaker250ml","MR01_Phys_TriplePendulum",
            "Grap_geo_earth_layers_globe","Grap_geo_stratovolcano_cross_section","MR01_Chem_TestTube20ml",
            "Grap_phys_transformer_separable_coils","Grap_phys_dc_motor_separable","Grap_geo_solar_system_orrery_separable"};
        static readonly int[] Timeline={2,0,1,3};

        void MountExtendedModel(bool english,int index)
        {
            GameObject model, catalogAsset=null;
            if(english)
            {
                var prefab=TryLoadCatalogPrefab?.Invoke(WordModels[index]) ?? I13Prefab.Get(WordModels[index]);
                if(!prefab){G13Label("DiscText","Thiếu mô hình từ vựng.");return;}
                catalogAsset=prefab;
                model=Instantiate(prefab,transform,false);
            }
            else
            {
                model=HistoryLesson.BuildIllustration(index==2 ? 2 : index==3 ? 1 : 0);
                model.transform.SetParent(transform,false);
            }
            if(!HasActiveRenderedMesh(model)){Destroy(model);G13Label("DiscText","Thiếu hình học hiển thị.");return;}
            gallery=model.transform;galleryActiveItem=-1;
            NormalizeGalleryModel(gallery,.32f,window.position+window.right*.51f+window.forward*.05f,english?window.rotation:window.rotation*Quaternion.Euler(-22,0,0));
            BindVirtualModel(gallery);
            var marker=model.AddComponent<I10ClassroomContent>();
            marker.Set(english?"english":"history",gallery,english?Vocabulary[index]+" · "+Meanings[index]:K02Titles[index]);
            marker.PermitCatalogMaps(catalogAsset);
            marker.SetPublicText(english?K01Bodies[index]:"Sa bàn minh họa · Không theo tỉ lệ. "+K02Bodies[index]);
        }

        void ShowExtendedSubject(int tab,int cardIndex=0,bool practice=false)
        {
            VisitNavigation("extended:"+tab,()=>ShowExtendedSubject(tab,cardIndex,practice));
            bool english=tab!=1;
            int count=english?K01Titles.Length:Timeline.Length;
            int position=((cardIndex%count)+count)%count;
            int idx=english?position:Timeline[position];
            SaveRecentLesson(english?"english":"history",position);
            string heading=english?K01Titles[idx]:K02Titles[idx];
            string message=english?K01Bodies[idx]:K02Bodies[idx];
            if(!TryG13Panel("MR01_ExtendedSubjectsPanel"))
            {
                Page(english?"Tiếng Anh":"Lịch sử",heading);
                MrUi.Text(page,message,0,-10,690,120,20,MrUi.White,true);
                Key("Tiếp theo",-140,-120,220,()=>ShowExtendedSubject(tab,position+1),true);
                Key("Về Học tập",140,-120,220,Learning);
                MountExtendedModel(english,idx);
                OnScreenRouteChanged?.Invoke(english?"K01":"K02");
                return;
            }
            G13Label("Header",english?"Từ vựng theo mô hình":"938  ·  1954  ·  1972");
            var en=G13Button("Tiếng Anh (K01)",()=>ShowExtendedSubject(0),"Tiếng Anh");
            var history=G13Button("Lịch sử (K02)",()=>ShowExtendedSubject(1),"Lịch sử");
            var geo=G13Button("Thiên văn (K03)",ShowGeographyGallery,"Địa lý");
            if(en)en.Selected=english;
            if(history)history.Selected=!english;
            if(geo)geo.Selected=false;
            G13Label("ExtTitle",english?Vocabulary[idx]+(practice?"":" · "+Meanings[idx]):heading);
            G13Label("ExtBody",practice?"Quan sát mô hình. Chọn nghĩa đúng cho từ "+Vocabulary[idx]+".":message);
            G13Label("DiscText",english?(practice?"Luyện tập · Chọn một trong hai đáp án.":K01AudioHints[idx]):"Sa bàn minh họa · Không theo tỉ lệ.");
            MountExtendedModel(english,idx);
            if(practice)
            {
                int distractor=(idx+1)%Meanings.Length;
                void Answer(int value)
                {
                    G13Label("DiscText",value==idx?"Đúng · "+Vocabulary[idx]+" = "+Meanings[idx]:"Chưa đúng. Quan sát và chọn lại.");
                    if(value==idx)G13Label("ExtBody",K01Bodies[idx]);
                }
                int left=idx%2==0?idx:distractor,right=left==idx?distractor:idx;
                G13Button("BtnExtToggleAudio",()=>Answer(left),Meanings[left]);
                G13Button("BtnExtTimeline",()=>Answer(right),Meanings[right]);
            }
            else
            {
                G13Button("BtnExtToggleAudio",()=>{
                    if(!english)
                    {
                        HistoryLesson.RequestedTopic=idx==2?2:idx==3?1:0;
                        HistoryLesson.RequestedPage=idx==1?1:0;
                        Enter("history");return;
                    }
                    bool accepted=PronounceEnglish?.Invoke(Vocabulary[idx])==true;
                    G13Label("DiscText",accepted?"AURA đã nhận yêu cầu.":"AURA chưa sẵn sàng. "+K01AudioHints[idx]);
                },english?"Phát âm":"Tư liệu và nguồn");
                G13Button("BtnExtTimeline",()=>ShowExtendedSubject(tab,position+1),
                    (english?"Thẻ tiếp":"Mốc tiếp")+$" · {position+1}/{count}");
            }
            float bottom=-page.rect.height*.5f-36;
            Key("Học tập",-108,bottom,175,Learning);
            if(english)Key(practice?"Về thẻ":"Luyện tập",108,bottom,175,()=>ShowExtendedSubject(0,idx,!practice));
            else Key("Mốc trước",108,bottom,175,()=>ShowExtendedSubject(1,position-1));
            OnScreenRouteChanged?.Invoke(english?"K01":"K02");
        }

        public static System.Func<int,(string prompt,string[] choices,int correct,string reason)> ReadBiologyQuiz;
        public static int BioOrganCount => 9;
        void QuizBiology(int index)
        {
            if(ReadBiologyQuiz==null)return;
            VisitNavigation("biology-quiz",()=>QuizBiology(index));
            var q=ReadBiologyQuiz(index);
            Page("Trắc nghiệm Sinh học",q.prompt,false);
            OnScreenRouteChanged?.Invoke("S09");
            var feedback=MrUi.Text(page,"Chọn một đáp án",0,-88,690,52,18,MrUi.Cyan);
            for(int i=0;i<q.choices.Length;i++)
            {
                int choice=i;
                Key(q.choices[i],i%2==0?-172:172,30-i/2*58,330,
                    ()=>feedback.text=(choice==q.correct?"Đúng. ":"Chưa đúng. ")+q.reason);
            }
            Key("Thư viện",-154,-143,234,Biology);
            Key("Câu tiếp",154,-143,234,()=>QuizBiology(index+1),true);
        }

        void DnaPairing()
        {
            VisitNavigation("dna-pairing",DnaPairing);
            Page("Nhân đôi ADN","Hoàn thành mạch mới theo mạch khuôn, từ đầu 5′ đến đầu 3′.",false);
            OnScreenRouteChanged?.Invoke("S08");
            string[] templates={"ATGXTA","GXATAG","XATGTX","TGAXAG"};
            string strand=templates[UnityEngine.Random.Range(0,templates.Length)];
            char Complement(char b)=>b switch { 'A'=>'T','T'=>'A','G'=>'X',_=>'G' };
            string answer="";
            MrUi.Text(page,"Mạch cũ    3′   "+string.Join("  ",strand.ToCharArray())+"   5′",0,40,650,36,21,MrUi.White);
            var result=MrUi.Text(page,"",0,1,650,36,21,MrUi.Cyan);
            var hint=MrUi.Text(page,"",0,-91,710,40,17,MrUi.Muted);
            var strandView = new GameObject("ADN · mạch khuôn và mạch mới").transform;
            strandView.SetParent(transform,false);
            var steps=new GameObject[strand.Length];
            var mat=Resources.Load<Material>("I13/UrpPracticeLit");
            void Segment(Transform parent, char nucleotide, float x)
            {
                var go=GameObject.CreatePrimitive(PrimitiveType.Cube);
                go.name=nucleotide.ToString();
                go.transform.SetParent(parent,false);
                go.transform.localScale=new Vector3(.048f,.014f,.014f);
                go.transform.localPosition=Vector3.right*x;
                go.GetComponent<Collider>().enabled=false;
                var r=go.GetComponent<Renderer>();
                if(mat) r.sharedMaterial=mat;
                Color tint=nucleotide switch {'A'=>Color.green,'T'=>Color.red,'G'=>Color.cyan,_=>Color.yellow};
                var props=new MaterialPropertyBlock();
                props.SetColor("_BaseColor",tint);props.SetColor("_Color",tint);r.SetPropertyBlock(props);
            }
            for(int j=0;j<strand.Length;j++)
            {
                var row=new GameObject("Cặp "+(j+1)).transform;
                row.SetParent(strandView,false);
                row.localPosition=Vector3.down*(.035f*j);
                row.localRotation=Quaternion.Euler(0,36*j,0);
                Segment(row,strand[j],-.026f);
                Segment(row,Complement(strand[j]),.026f);
                steps[j]=row.GetChild(1).gameObject;
            }
            gallery=strandView;galleryActiveItem=-1;
            NormalizeGalleryModel(gallery,.27f,window.position+window.right*.49f+window.forward*.05f,window.rotation);
            BindVirtualModel(gallery);
            void Display()
            {
                for(int j=0;j<steps.Length;j++) if(steps[j])steps[j].SetActive(j<answer.Length);
                result.text="Mạch mới    5′   "+string.Join("  ",answer.PadRight(strand.Length,'·').ToCharArray())+"   3′";
                hint.text=answer.Length==strand.Length?"Đúng. Mỗi ADN con giữ một mạch cũ và một mạch mới.":"Chọn bazơ bổ sung cho "+strand[answer.Length]+".";
            }
            Display();
            for(int i=0;i<4;i++)
            {
                char value="ATGX"[i];
                Key(value.ToString(),-180+120*i,-43,110,()=>{
                    if(answer.Length>=strand.Length)return;
                    if(value!=Complement(strand[answer.Length])){hint.text="Thử lại. A ghép T, G ghép X.";return;}
                    answer+=value;Display();
                });
            }
            Key("Thư viện",-210,-139,192,Biology);
            Key("Làm lại",0,-139,192,()=>{answer="";Display();});
            Key("Trắc nghiệm",210,-139,192,()=>QuizBiology(2));
        }

        bool TryG13Curriculum()
        {
            if (!TryG13Panel("MR01_Nav_CurriculumBrowserPanel")) return false;
            string[] lessons = { "Trái tim", "Phổi", "Cơ thể", "Gan", "Mắt", "Thận", "Não", "Tế bào", "ADN" };
            string[] summaries = { "Chọn cấu trúc và tách lớp tim.", "Quan sát hai phổi.", "Ẩn da để xem các cơ quan.",
                "Quan sát các phân đoạn gan.", "Khám phá cấu tạo mắt.", "Quan sát cấu trúc thận.", "Quan sát não.", "Tế bào động vật.", "ADN xoắn kép." };
            int[] organs = { 1, 2, 0, 3, 4, 5, 6, 7, 8 };
            string[] groups = BioOrganCount>=9 ? new[]{"Cơ thể","Cơ quan","Não và tế bào"} : new[]{"Cơ thể","Cơ quan"};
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
            var exercises=G13Button("Chapter_3",()=>QuizBiology(0),"Trắc nghiệm");
            if(exercises){exercises.gameObject.SetActive(true);exercises.Interactable=ReadBiologyQuiz!=null;}
            var pairing=G13Button("Lesson_3",DnaPairing,"Nhân đôi ADN");
            if(pairing){pairing.gameObject.SetActive(true);pairing.Interactable=true;}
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
