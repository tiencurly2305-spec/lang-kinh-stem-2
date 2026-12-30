using System;

namespace CardboardXR.Demos
{
    // Per panel, no transcript history, no network, no mutation of a lesson.
    internal sealed class AuraTutor
    {
        readonly struct Card
        {
            internal readonly string En, Vi, Hint;
            internal Card(string en, string vi, string hint) { En = en; Vi = vi; Hint = hint; }
        }

        static readonly Card[] Cards =
        {
            new("The heart pumps blood.", "Tim bơm máu.", "Heart là tim. Pump là bơm."),
            new("Water freezes at zero degrees Celsius.", "Nước đóng băng ở không độ C.", "Freeze là đóng băng. Ở đây xét nước tinh khiết ở áp suất thường."),
            new("Gravity pulls objects down.", "Trọng lực kéo các vật xuống.", "Gravity là trọng lực. Down là xuống."),
            new("A triangle has three sides.", "Tam giác có ba cạnh.", "Triangle là tam giác. Side là cạnh."),
            new("The Earth orbits the Sun.", "Trái Đất quay quanh Mặt Trời.", "Orbit nghĩa là chuyển động quanh một thiên thể."),
            new("We breathe with our lungs.", "Chúng ta thở bằng phổi.", "Breathe là thở. Lungs là phổi."),
            new("Plants need light.", "Thực vật cần ánh sáng.", "Plant là cây. Light là ánh sáng."),
            new("A magnet attracts iron.", "Nam châm hút sắt.", "Magnet là nam châm. Iron là sắt."),
            new("Oxygen is a gas.", "Oxy là chất khí.", "Ở điều kiện thường, gas là chất khí."),
            new("A square has four equal sides.", "Hình vuông có bốn cạnh bằng nhau.", "Square là hình vuông. Equal nghĩa là bằng nhau."),
            new("The Moon orbits the Earth.", "Mặt Trăng quay quanh Trái Đất.", "Moon là Mặt Trăng."),
            new("We use a map.", "Chúng ta dùng bản đồ.", "Map là bản đồ.")
        };
        int index = -1;
        long until;
        bool repeatEnglish;
        int correct, attempts;
        static string Key(string s) => AuraVoice.Normalize(s).TrimEnd('.', '!', '?');
        internal bool EnglishInput(long now) => index >= 0 && now < until && repeatEnglish;
        internal void Clear() { index = -1; repeatEnglish = false; correct = attempts = 0; until = 0; }

        internal bool Reply(string q, long now, out string text, out bool english)
        {
            english = false;
            text = null;
            if (now >= until || now < 0) Clear();
            if (q is "luyện tiếng anh" or "học tiếng anh" or "luyện nghe" or "luyện phát âm")
            {
                Clear();
                index = 0;
                repeatEnglish = q == "luyện phát âm";
            }
            else if (index < 0) return false;
            else if (q is "kết thúc luyện tập" or "dừng luyện tập" or "stop" or "finish")
            {
                text = attempts == 0 ? "Đã kết thúc luyện tập." : $"Bạn trả lời đúng {correct} trong {attempts} lần thử.";
                Clear();
                return true;
            }
            else if (q is "câu tiếp theo" or "câu tiếp" or "next" or "next sentence")
                index = (index + 1) % Cards.Length;
            else if (q is "gợi ý" or "hint") text = Cards[index].Hint;
            else if (q is "dịch" or "nghĩa là gì" or "đáp án" or "translate") text = Cards[index].Vi;
            else if (q is "luyện dịch" or "vietnamese") repeatEnglish = false;
            else if (q is "đọc lại" or "nói lại" or "repeat" or "again") { }
            else
            {
                string answer = Key(Cards[index].Vi);
                bool ok = q == answer || q == Key(Cards[index].En) ||
                    (index == 0 && q == "trái tim bơm máu") ||
                    (index == 1 && q == "nước đóng băng ở không độ xê");
                attempts++;
                if (ok)
                {
                    correct++;
                    text = repeatEnglish ? "Đã nhận đúng câu. Nói next để đổi câu, hoặc repeat để nghe lại."
                                         : "Đúng rồi. Bạn có thể nói câu tiếp theo hoặc đọc lại.";
                }
                else text = repeatEnglish ? "Chưa khớp câu mẫu. Nói repeat để nghe lại, hoặc stop để dừng."
                                          : "Chưa khớp đáp án mẫu. Bạn có thể nói gợi ý, dịch, hoặc đọc lại.";
            }
            until = now + 90000;
            if (text == null) { text = Cards[index].En; english = true; }
            return true;
        }

        internal static string Context(string q, int topic, string room)
        {
            if (q is "xin chào" or "chào bạn" or "chào aura")
                return "Chào bạn. Mình có thể giải thích bài, mở phòng hoặc cùng bạn luyện tiếng Anh.";
            if (q is "cảm ơn" or "cảm ơn bạn") return "Không có gì. Bạn muốn hỏi thêm gì nào?";
            if (q is "mình đang học gì" or "đây là gì" or "đang học bài gì" or "bài này là gì")
            {
                string name = AuraLibrary.TopicName(topic);
                if (name != null) return "Bạn đang học về " + name + ". Hãy nói giải thích để nghe nội dung.";
                if (room == "math") return "Bạn đang ở phòng Toán.";
                if (room == "geography") return "Bạn đang ở phòng Địa lý.";
                return "Bạn hãy chọn một bài để mình giải thích đúng nội dung.";
            }
            if (q is "giải thích cho mình" or "giải thích bài này" or "nó hoạt động thế nào" or "nó có tác dụng gì")
                return AuraLibrary.TopicAnswer(topic);
            return null;
        }
    }
}
