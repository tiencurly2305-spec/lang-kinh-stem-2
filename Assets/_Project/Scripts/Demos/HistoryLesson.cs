using CardboardXR.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace CardboardXR.Demos
{
    public sealed class HistoryLesson : LessonPanel
    {
        static readonly string[] Titles = { "Điện Biên Phủ 1954", "Hà Nội 1972", "Bạch Đằng 938" };
        static readonly string[] Sources =
        {
            "https://dienbienphu.nhandan.vn/",
            "https://sknc.qdnd.vn/ho-so-tu-lieu/ha-noi-12-ngay-dem-dien-bien-phu-tren-khong-498334",
            "https://baotanglichsu.vn/vi/Articles/3098/13934/ngo-quyen-va-chien-thang-bach-djang-nam-938.html"
        };
        static readonly (string image, string caption, string body)[][] Lessons =
        {
            new[]
            {
                ("24652", "Ảnh minh họa · Bộ đội pháo binh",
                    "Trước khi chiến dịch mở màn, bộ đội kéo pháo bằng tay qua đường núi. Khi đổi phương châm sang ‘đánh chắc, tiến chắc’, bộ đội kéo pháo ra để bố trí lại."),
                ("24652", "Ảnh minh họa · Bộ đội pháo binh",
                    "Chiến dịch mở màn ở Him Lam ngày 13/3/1954. Ngày 7/5, quân đội Việt Nam đánh chiếm sở chỉ huy và buộc tập đoàn cứ điểm Pháp đầu hàng.")
            },
            new[]
            {
                ("24650", "Ảnh minh họa · Máy bay thả bom",
                    "Từ 18 đến 29/12/1972, Mỹ mở cuộc tập kích đường không quy mô lớn vào miền Bắc, tập trung vào Hà Nội, Hải Phòng và một số địa phương khác."),
                ("24657", "Ảnh minh họa · Lực lượng phòng không",
                    "Các lực lượng phòng không và không quân Việt Nam phối hợp chống trả các đợt tập kích. Người dân tham gia sơ tán, trú ẩn và cứu hộ."),
                ("24651", "Ảnh minh họa · Xác máy bay",
                    "Đợt tập kích kết thúc cuối tháng 12. Hiệp định Paris về chấm dứt chiến tranh, lập lại hòa bình ở Việt Nam được ký ngày 27/1/1973.")
            },
            new[]
            {
                ("24659", "Sa bàn minh họa · Thuyền trên sông",
                    "Năm 938, Ngô Quyền lãnh đạo quân ta đánh bại thủy quân Nam Hán do Hoằng Tháo chỉ huy trên sông Bạch Đằng. Bãi cọc và thủy triều là hai yếu tố nổi bật của trận đánh."),
                ("24658", "Sa bàn minh họa · Cảnh thủy chiến",
                    "Chiến thắng Bạch Đằng mở ra thời kỳ độc lập, tự chủ lâu dài. Năm 939, Ngô Quyền xưng vương và chọn Cổ Loa làm kinh đô.")
            }
        };

        internal static int RequestedTopic, RequestedPage;
        I10ClassroomContent board;

        // Symbolic terrain only. No claim of GPS accuracy, no new media or external assets.
        internal static GameObject BuildIllustration(int topic)
        {
            var root=new GameObject("Sa bàn minh họa");
            var material=Resources.Load<Material>("I13/UrpPracticeLit");
            void Part(string name,PrimitiveType shape,Vector3 position,Vector3 size,Color tint)
            {
                var item=GameObject.CreatePrimitive(shape);
                item.name=name;item.transform.SetParent(root.transform,false);
                item.transform.localPosition=position;item.transform.localScale=size;
                var r=item.GetComponent<Renderer>();
                if(material)r.sharedMaterial=material;
                var properties=new MaterialPropertyBlock();
                properties.SetColor("_BaseColor",tint);properties.SetColor("_Color",tint);
                r.SetPropertyBlock(properties);
            }
            var water=new Color(.09f,.44f,.69f);
            var earth=new Color(.32f,.52f,.24f);
            Part("Nền",PrimitiveType.Cube,Vector3.zero,new Vector3(1,.04f,.68f),topic==2?water:earth);
            if(topic==2)
            {
                for(int i=-3;i<=3;i++)for(int j=0;j<2;j++)
                    Part("Cọc",PrimitiveType.Cylinder,new Vector3(i*.108f+j*.04f,.09f,j*.1f),new Vector3(.03f,.09f,.03f),new Color(.6f,.35f,.17f));
                Part("Thuyền",PrimitiveType.Cube,new Vector3(-.13f,.06f,-.16f),new Vector3(.23f,.07f,.1f),Color.white);
            }
            else if(topic==1)
            {
                Part("Sông",PrimitiveType.Cube,new Vector3(.21f,.023f,0),new Vector3(.115f,.012f,.68f),water);
                for(int i=0;i<6;i++)
                    Part("Khu phố",PrimitiveType.Cube,new Vector3(-.37f+.18f*(i%3),.06f,-.14f+.27f*(i/3)),new Vector3(.13f,.1f,.15f),Color.gray);
                Part("Vệt bay",PrimitiveType.Cube,new Vector3(.15f,.26f,0),new Vector3(.5f,.02f,.035f),Color.white);
            }
            else
            {
                for(int i=0;i<8;i++)
                    Part("Đồi",PrimitiveType.Sphere,new Vector3(.37f*Mathf.Cos(i*Mathf.PI/4),.025f,.245f*Mathf.Sin(i*Mathf.PI/4)),new Vector3(.24f,.22f,.18f),new Color(.54f,.66f,.22f));
                Part("Cứ điểm",PrimitiveType.Cube,new Vector3(0,.06f,0),new Vector3(.15f,.08f,.11f),Color.white);
            }
            root.transform.localRotation=Quaternion.Euler(-22,0,0);
            return root;
        }
        GameObject illustration;
        int selected;
        int page;
        RawImage picture;
        RectTransform frame;
        TMP_Text caption;
        M3Button previous;
        M3Button next;
        readonly M3Button[] tabs = new M3Button[Titles.Length];

        public override void OnDemoEnter(CoreServices core)
        {
            Open(core, "Lịch sử · Tư liệu", "history");
            Note.rectTransform.sizeDelta = new Vector2(525, 71);
            for (var i = 0; i < Titles.Length; i++)
            {
                var index = i;
                tabs[i] = GroupButton(Panel, Titles[i], -177 + i * 177, -29, 169, () => Show(index, 0));
            }
            previous = GroupButton(Panel, "Trang trước", -184, -81, 145, () => Show(selected, page - 1));
            next = GroupButton(Panel, "Trang sau", 184, -81, 145, () => Show(selected, page + 1));
            GroupButton(Panel, "Nguồn bài học", 0, -81, 180, () => Application.OpenURL(Sources[selected]));

            var screen = WorldUi.Panel("Ảnh bài học", Stage, new Vector2(540, 304), 1.75f);
            I13Panel.EnableDrag(screen, core);
            screen.localPosition = new Vector3(0, .42f, 0);
            frame = M3.Group("Khung ảnh", screen, new Vector2(0, 18), new Vector2(520, 260));
            picture = frame.gameObject.AddComponent<RawImage>();
            picture.raycastTarget = false;
            caption = M3.Text("Chú thích", screen, "", M3Theme.Type.BodyMedium,
                new Vector2(0, -132), new Vector2(520, 30));
            var publicRoot=new GameObject("Nội dung lịch sử công khai");
            publicRoot.transform.SetParent(Stage,false);
            board=publicRoot.AddComponent<I10ClassroomContent>();
            int choice=Mathf.Clamp(RequestedTopic,0,Titles.Length-1), initial=RequestedPage;
            RequestedTopic=RequestedPage=0;
            Show(choice,initial);
        }

        void Show(int lesson, int index)
        {
            if (!illustration || selected != lesson)
            {
                if (illustration) { illustration.SetActive(false); Destroy(illustration); }
                illustration=BuildIllustration(lesson);
                illustration.transform.SetParent(board.transform,false);
                illustration.transform.localPosition=new Vector3(.69f,.22f,0);
                illustration.transform.localScale=Vector3.one*.38f;
                foreach (var shape in illustration.GetComponentsInChildren<Collider>()) shape.enabled=false;
            }
            selected = lesson;
            var pages = Lessons[selected];
            page = Mathf.Clamp(index, 0, pages.Length - 1);
            var entry = pages[page];
            var texture = Resources.Load<Texture2D>("LichSu/Anh/" + entry.image);
            picture.texture = texture;
            picture.enabled = texture != null;
            if (texture != null)
            {
                var scale = Mathf.Min(520f / texture.width, 260f / texture.height);
                frame.sizeDelta = new Vector2(texture.width * scale, texture.height * scale);
            }

            // Keep the original image in the local viewer. No redistribution license presumed.
            board.Set("history",board.transform,Titles[selected]);
            board.SetPublicText(entry.caption+" · "+entry.body);
            NotifyLessonContextChanged();
            Note.text = entry.body + "\nSa bàn minh họa, không theo tỉ lệ.";
            caption.text = entry.caption + "  ·  " + (page + 1) + "/" + pages.Length;
            previous.Interactable = page > 0;
            next.Interactable = page + 1 < pages.Length;
            for (var i = 0; i < tabs.Length; i++)
                tabs[i].Selected = i == selected;
        }
    }
}
