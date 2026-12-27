using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace CardboardXR.Demos
{
    /// <summary>Immutable, local-only answers. Build once, outside the render loop.</summary>
    public sealed class AuraLibrary
    {
        readonly Dictionary<string, string>[] index = new Dictionary<string, string>[16];

        static AuraCards.Card Card(int id) => id < 4 ? AuraCards.Physics[id] :
            id < 10 ? AuraCards.Biology[id-4] : AuraCards.Chemistry[id-10];

        internal static string TopicName(int id) => id >= 0 && id < 16 ? Card(id).Topic : null;

        internal static string TopicAnswer(int id) => id >= 0 && id < 16 ? Card(id).Answer : null;

        internal static int TopicId(string subject)
        {
            if (subject == null) return -1;
            for (int id = 0; id < 16; ++id)
                if (Card(id).Topic == subject) return id;
            return -1;
        }

        static string Key(string question)
        {
            string value = AuraVoice.Utterance(question);
            if (value.EndsWith("?", StringComparison.Ordinal) || value.EndsWith(".", StringComparison.Ordinal))
                value = value.Substring(0, value.Length-1).TrimEnd();
            return value;
        }

        public AuraLibrary()
        {
            for (int id = 0; id < index.Length; ++id)
            {
                var card = Card(id);
                index[id] = new Dictionary<string, string>(StringComparer.Ordinal) {
                    { Key(card.Question), card.Answer }, { "xem lời giải", card.Answer },
                    { "giải thích", card.Answer }, { "đọc câu hỏi", card.Question }
                };
            }
            // Reference A01/A06. The existing Fe + HCl card is Unity lesson 10.
            index[10].Add("giải thích vi mô", Card(10).Answer);
            index[5].Add("giải thích trái tim", Card(5).Answer);
        }

        // The host selects a reviewed local text asset. No auto-loading of the draft.
        public static AuraLibrary WithSupplement(string rows)
        {
            if (string.IsNullOrWhiteSpace(rows) || rows.Length > 512000)
                throw new FormatException("Missing or oversized AURA supplement");
            var result = new AuraLibrary();
            using var input = new StringReader(rows);
            int number = 0;
            string row;
            while ((row = input.ReadLine()) != null)
            {
                ++number;
                var parts = row.Split('|');
                if (parts.Length != 3 || !int.TryParse(parts[0], NumberStyles.None,
                    CultureInfo.InvariantCulture, out int id) || id < 0 || id >= result.index.Length)
                    throw new FormatException("Invalid AURA row " + number);
                string key = Key(parts[1]);
                string text = parts[2].Trim();
                if (key.Length == 0 || AuraVoice.Command(key) != null || result.index[id].ContainsKey(key) ||
                    text.Length == 0 || text.Length > 500 || text.Contains("<") || text.Contains(">"))
                    throw new FormatException("Ambiguous or invalid AURA row " + number);
                result.index[id].Add(key, text);
            }
            return result;
        }

        // Separate supplemental subjects. They do not add or alias any Unity lesson ID.
        static readonly Dictionary<string, string> MathStudy = new(StringComparer.Ordinal)
        {
            ["hệ tọa độ oxyz là gì"] = "Đó là hệ ba trục tọa độ đôi một vuông góc, có chung gốc O.",
            ["điểm trên trục oz có tọa độ thế nào"] = "Hoành độ và tung độ đều bằng không. Tọa độ z cho biết vị trí dọc trục.",
            ["hình chiếu xuống mặt phẳng oxy thay đổi tọa độ nào"] = "Giữ x và y, đưa z về không.",
            ["đồ thị hàm số bậc hai có dạng gì"] = "Đồ thị là một parabol có trục đối xứng song song với trục tung.",
            ["khi hệ số a dương parabol mở về đâu"] = "Với hàm số bậc hai theo x, hệ số a dương làm parabol mở lên.",
            ["tung độ giao trục của parabol là gì"] = "Với y bằng a x bình phương cộng b x cộng c, đặt x bằng không thì y bằng c.",
            ["thiết diện là gì"] = "Thiết diện là hình tạo bởi phần giao giữa mặt phẳng cắt và vật đang xét.",
            ["thiết diện song song với đáy của khối lập phương là gì"] = "Nếu mặt phẳng cắt qua bên trong khối và song song mặt đáy, thiết diện là hình vuông.",
        };

        static readonly Dictionary<string, string> GeographyStudy = new(StringComparer.Ordinal)
        {
            ["lớp vỏ trái đất nằm ở đâu"] = "Vỏ là lớp rắn ngoài cùng của Trái Đất. Lớp manti nằm ngay bên dưới.",
            ["thạch quyển gồm những phần nào"] = "Thạch quyển gồm vỏ Trái Đất và phần trên cùng rắn chắc của manti.",
            ["mảng kiến tạo chuyển động trên lớp nào"] = "Các mảng thạch quyển dịch chuyển tương đối trên phần manti trên có khả năng biến dạng chậm.",
            ["kinh tuyến là gì"] = "Kinh tuyến là đường nối hai cực địa lý trên mô hình địa cầu.",
            ["vĩ tuyến là gì"] = "Vĩ tuyến nối các điểm có cùng vĩ độ. Xích đạo là vĩ tuyến không độ.",
            ["kinh độ được đo từ đâu"] = "Kinh độ được đo về Đông hoặc Tây từ kinh tuyến gốc.",
            ["tại sao có các múi giờ"] = "Trái Đất quay nên các kinh độ khác nhau lần lượt hướng về Mặt Trời. Múi giờ chuẩn hóa cách tính giờ địa phương.",
            ["tỉ lệ bản đồ một trên một trăm nghìn nghĩa là gì"] = "Một xentimét trên bản đồ ứng với một kilômét ngoài thực địa.",
        };

        internal static bool TryGeneral(string question, out string answer, string subject = null)
        {
            string key = Key(question);
            if (subject != "geography" && MathStudy.TryGetValue(key, out answer)) return true;
            if (subject != "math" && GeographyStudy.TryGetValue(key, out answer)) return true;
            answer = null;
            return false;
        }

        public bool TryAnswer(int id, string question, out string message)
        {
            message = null;
            return id >= 0 && id < index.Length && index[id].TryGetValue(Key(question), out message);
        }

        internal bool TryWorkspaceAnswer(string question, string studyRoom, out string answer)
        {
            if (TryGeneral(question, out answer, studyRoom)) return true;
            if (studyRoom != null) return false;
            string key = Key(question);
            foreach (var cards in index)
            {
                if (!cards.TryGetValue(key, out var match)) continue;
                if (answer != null) { answer = null; return false; }
                answer = match;
            }
            return answer != null;
        }

        // API 0.2 accepts a topic ID, never an arbitrary transcript. Require an explicit
        // request for more about that topic before handing a local miss to the relay.
        internal static bool IsSupplementRequest(int id, string question)
        {
            var topic = TopicName(id);
            if (topic == null) return false;
            string key = Key(question);
            return key == "hỏi thêm" || key == "giải thích thêm về " + Key(topic);
        }
    }
}
