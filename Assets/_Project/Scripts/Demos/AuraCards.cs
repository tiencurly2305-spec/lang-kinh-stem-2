// Lăng Kính STEM 0.3.3 • original offline learning cards
using CardboardXR.UI;
using TMPro;
using UnityEngine;

namespace CardboardXR.Demos
{
    public enum AuraPanelState { Idle, Listening, Processing, Speaking, Offline, Error }

    public static class AuraCards
    {
        internal readonly struct Card
        {
            public readonly string Topic, Question, Answer, TopicContext;
            public Card(string topic, string question, string answer, string topicContext = null)
            {
                Topic = topic;
                TopicContext = topicContext ?? topic;
                Question = question;
                Answer = answer;
            }
        }

        // Match PhysicsLesson.section, BiologyLesson.organ and ChemistryLab.colorIndex + 1.
        internal static readonly Card[] Physics = {
            new("Phóng xạ", "Sau hai chu kì bán rã, trung bình còn bao nhiêu hạt nhân ban đầu chưa phân rã?", "Còn một phần tư. Sau mỗi chu kì, số hạt chưa phân rã trung bình giảm một nửa. Thời gian hoạt ảnh chỉ để minh họa."),
            new("Đường sức từ", "Khi đảo cực nam châm, mũi tên ở ngoài nam châm thay đổi thế nào?", "Mũi tên đổi chiều. Bên ngoài nam châm, đường sức luôn đi từ cực Bắc đến cực Nam. Hãy thử nút Đảo cực."),
            new("Sóng điện từ", "Khi điện trường đạt cực đại, từ trường có bằng 0 không?", "Không. Trong sóng phẳng ở chân không, E và B cùng pha. Hai vectơ vuông góc với nhau và với hướng truyền sóng."),
            new("Phân hạch", "Vì sao các nơtron sinh ra có thể duy trì phản ứng dây chuyền?", "Một số nơtron có thể gây phân hạch tiếp ở hạt nhân khác. Những nơtron khác có thể thoát ra hoặc bị hấp thụ mà không gây phân hạch.")
        };
        internal static readonly Card[] Biology = {
            new("Cơ thể", "Vì sao khi bật lớp xương, một số chi tiết vẫn khó thấy?", "Các lớp mô có thể che khuất nhau. Hãy ẩn da rồi bật lớp xương. Mô hình chỉ thể hiện một số cấu trúc được chọn."),
            new("Tim", "Vì sao thành tâm thất trái dày hơn thành tâm thất phải?", "Tâm thất trái đẩy máu qua vòng tuần hoàn lớn nên phải tạo áp suất cao hơn. Hãy tách lớp và so sánh hai tâm thất."),
            new("Phổi", "Khí ôxi đi từ phế nang vào máu nhờ cơ chế nào?", "Ôxi khuếch tán qua màng phế nang và mao mạch từ nơi có phân áp ôxi cao sang nơi có phân áp thấp."),
            new("Gan", "Máu giàu chất dinh dưỡng từ ruột đến gan theo đường nào?", "Tĩnh mạch cửa đưa máu từ ruột đến gan. Gan xử lí nhiều chất dinh dưỡng trước khi máu trở về tim."),
            new("Mắt", "Thể thủy tinh thay đổi thế nào khi nhìn gần?", "Cơ thể mi co, dây chằng treo thể thủy tinh chùng. Thể thủy tinh phồng hơn, tăng khả năng hội tụ để ảnh rõ trên võng mạc."),
            new("Thận", "Vì sao lượng nước tiểu ít hơn nhiều so với lượng dịch lọc ban đầu?", "Ống thận tái hấp thu phần lớn nước và các chất cần thiết trở lại máu. Phần dịch còn lại sau quá trình xử lí tạo thành nước tiểu.")
        };
        internal static readonly Card[] Chemistry = {
            new("Sắt và HCl", "Bọt khí trong mô phỏng là khí gì? Hạt nào đã nhận electron?", "Đó là H₂. Fe nhường hai electron thành Fe²⁺. Hai ion H⁺ nhận hai electron tạo một phân tử H₂."),
            new("Phức đồng(II)", "Vì sao kết tủa tan khi amoniac dư?", "Amoniac tạo phức tan màu xanh lam thẫm với ion đồng(II). Sự tạo phức làm cân bằng hòa tan kết tủa dịch chuyển."),
            new("Chuẩn độ Fe(II)", "Vì sao màu hồng nhạt bền đánh dấu điểm cuối?", "Khi Fe²⁺ đã phản ứng hết, một lượng rất nhỏ ion pemanganat dư làm dung dịch có màu hồng nhạt bền."),
            new("Kết tủa", "Ion nào tạo kết tủa nâu đỏ?", "Fe³⁺ kết hợp với ba ion OH⁻ tạo Fe(OH)₃ ít tan. Na⁺ và Cl⁻ là các ion không tham gia phản ứng tạo kết tủa."),
            new("Tinh bột và iot", "Vì sao tinh bột chuyển màu xanh tím?", "Các chuỗi polyiodua nằm trong cấu trúc xoắn của amylozơ tạo phức màu. Màu quan sát trong mô hình là màu minh họa."),
            new("Biuret", "Màu tím trong phản ứng biuret cho biết điều gì?", "Trong môi trường kiềm, ion đồng(II) tạo phức màu tím với chất có ít nhất hai liên kết peptit, chẳng hạn protein.")
        };

        public static RectTransform ShowChemistry(Transform parent, int index, UnityEngine.Events.UnityAction closed)
            => Show(parent, Vector3.zero, Chemistry[index + 1], closed);

        // For the MR-01 owner to attach to its existing control group and approved media host.
        public static bool BindPanel(RectTransform controls, TMP_Text output, float buttonBaseline,
            System.Action<AuraPanelState> showState, System.Func<string, string, bool> openMedia, bool allowOnline = false,
            System.Func<string, bool> openRoom = null, System.Func<string> externalScope = null, float buttonWidth = 122,
            System.Action close = null, System.Func<string> resolveStudyRoom = null)
        {
            if (!controls || !output || showState == null || openMedia == null ||
                controls.GetComponent<AuraConsole>()) return false;
            if (AuraWorkspace.Bind(controls, close, allowOnline: allowOnline, notify: showState,
                openMedia: openMedia, openRoom: openRoom, externalScope: externalScope, resolveStudyRoom: resolveStudyRoom)) return true;
            AuraConsole.Attach(controls, output, buttonBaseline, close, showState: showState, openMedia: openMedia,
                allowOnline: allowOnline, openRoom: openRoom, externalScope: externalScope, buttonWidth: buttonWidth, resolveStudyRoom: resolveStudyRoom);
            return true;
        }

        // The standard AURA panel remains accessible through Core while the MR-01 shell is integrated.
        internal static System.Action<AuraPanelState> AddOrb(RectTransform panel, Vector2 at)
        {
            M3.Surface("Viền AURA", panel, at, new Vector2(52, 52), new Color32(25, 80, 99, 230), 26);
            var orb = M3.Surface("Quả cầu AURA", panel, at, new Vector2(40, 40), new Color32(78, 218, 240, 255), 20);
            M3.Surface("Ánh sáng AURA", panel, at + new Vector2(-4, 7),
                new Vector2(13, 13), new Color32(218, 252, 255, 225), 6.5f);
            return state => orb.color = state switch
            {
                AuraPanelState.Listening => new Color32(70, 248, 174, 255),
                AuraPanelState.Processing => new Color32(233, 181, 77, 255),
                AuraPanelState.Speaking => new Color32(131, 213, 255, 255),
                AuraPanelState.Offline => new Color32(158, 180, 192, 255),
                AuraPanelState.Error => new Color32(230, 126, 110, 255),
                _ => new Color32(78, 218, 240, 255)
            };
        }

        public static RectTransform ShowControls(Transform parent, Transform head, UnityEngine.Events.UnityAction closed)
        {
            var workspace = AuraWorkspace.Open(parent, Vector3.zero, closed);
            if (workspace)
            {
                WorldUi.PlaceInFront(workspace, head, 1.75f, 0, 0);
                var core = CoreServices.Instance;
                if (core) I13Panel.EnableDrag(workspace, core);
                MrHome.OnWindowMounted?.Invoke(workspace, core, false);
                return workspace;
            }

            var root = WorldUi.Panel("AURA", parent, new Vector2(544, 236), 1.75f);
            WorldUi.PlaceInFront(root, head, 1.75f, 0, 0);
            var body = M3.Text("Nội dung", root, "AURA · Nói hoặc nhập câu hỏi",
                M3Theme.Type.BodyLarge, new Vector2(0, 36), new Vector2(492, 104));
            body.richText = false;
            void Close()
            {
                root.gameObject.SetActive(false);
                Object.Destroy(root.gameObject);
                closed();
            }
            M3.Button("Đóng AURA", root, "Trở lại bài", M3Button.Variant.Tonal,
                new Vector2(0, -82), Close, width: 156, height: 38);
            AuraConsole.Attach(root, body, -32, Close, showState: AddOrb(root, new Vector2(-232, 89)));
            return root;
        }

        internal static RectTransform Show(Transform parent, Vector3 position, Card card,
            UnityEngine.Events.UnityAction closed, bool allowOnline = true)
        {
            var workspace = AuraWorkspace.Open(parent, position, closed, card, allowOnline);
            if (workspace)
            {
                MrHome.OnWindowMounted?.Invoke(workspace, CoreServices.Instance, false);
                return workspace;
            }
            var root = WorldUi.Panel("AURA", parent, new Vector2(544, 334), 1.75f);
            root.localPosition = position;
            var title = M3.Text("Chủ đề", root, "AURA  ·  " + card.Topic, M3Theme.Type.TitleLarge,
                new Vector2(0, 133), new Vector2(510, 34));
            title.color = new Color(1f, .78f, .38f);
            var body = M3.Text("Nội dung", root, card.Question, M3Theme.Type.BodyLarge,
                new Vector2(0, 38), new Vector2(490, 144));
            body.richText = false;
            bool revealed = false;
            M3Button ask = null;
            M3Button flip = null;
            flip = M3.Button("Lật thẻ", root, "Xem lời giải", M3Button.Variant.Tonal, new Vector2(-173, -71), () => {
                AuraConsole.CancelIn(root);
                revealed = !revealed;
                body.text = revealed ? card.Answer : card.Question;
                flip.Text = revealed ? "Xem câu hỏi" : "Xem lời giải";
                if (revealed) root.GetComponent<AuraConsole>()?.ReadLocalCard(card.Answer);
            }, width: 156, height: 44);
            ask = M3.Button("Gemini", root, "Hỏi thêm", M3Button.Variant.Tonal, new Vector2(0, -71), () => {
                if (!ask.Interactable) return;
                revealed = false;
                flip.Text = "Xem lời giải";
                root.GetComponent<AuraConsole>().RequestSupplement();
            }, width: 156, height: 44);
            ask.Interactable = allowOnline;
            void Close()
            {
                root.gameObject.SetActive(false);
                Object.Destroy(root.gameObject);
                closed();
            }
            M3.Button("Đóng", root, "Trở lại bài", M3Button.Variant.Tonal,
                new Vector2(173, -71), Close, width: 156, height: 44);
            AuraConsole.Attach(root, body, -129, Close, card.TopicContext, allowOnline,
                showState: AddOrb(root, new Vector2(-232, 133)), lessonCard: card);
            return root;
        }
    }
}
