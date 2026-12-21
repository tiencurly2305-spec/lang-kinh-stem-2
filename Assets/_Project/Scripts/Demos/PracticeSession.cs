using System;
namespace CardboardXR.Demos
{
    // State deliberately has no reference to Core, lesson data, HTTP, or device permissions.
    public sealed class PracticeSession
    {
        public static readonly string[] Titles = {
            "Chỉ vào khối", "Chụm để chọn", "Giữ và kéo", "Thả vào khay",
            "Xoay cổ tay", "Thu phóng", "Vuốt sang trái", "Xác nhận mở bảng", "Thử tự do"
        };
        public int Index { get; private set; }
        public enum State { Ready, Held, Lost, Found, Confirm, Done }
        public State Phase { get; private set; }
        public float Scale { get; private set; } = 1f;
        public int Angle { get; private set; }
        public int Position { get; private set; }
        public string Feedback { get; private set; } = "";
        public bool Paused => Phase == State.Lost || Phase == State.Found;
        int? previous;
        public void Undo()
        {
            if (Index != 8 || !previous.HasValue || Paused) return;
            Position = previous.Value;
            previous = null;
            Feedback = "Đã hoàn tác";
        }
        public void Reset(int index)
        {
            if ((uint)index >= Titles.Length) throw new ArgumentOutOfRangeException(nameof(index));
            previous = null;
            Index = index;
            Phase = State.Ready;
            Feedback = "";
            Scale = 1;
            Position = Angle = 0;
        }
        public void Lost()
        {
            if (Phase != State.Held) return;
            Phase = State.Lost;
            Feedback = "Mất dấu tay · Đã dừng";
        }
        public void Found()
        {
            if (Phase != State.Lost) return;
            Phase = State.Found;
            Feedback = "Đã thấy tay · Nắm lại để tiếp tục";
        }
        public void Act(int direction = 1)
        {
            if (Phase == State.Lost) return;
            if (Phase == State.Found) { Hold(); return; }
            if (Index == 7 && Phase == State.Ready)
            {
                Phase = State.Confirm;
                Feedback = "Mở bảng điều khiển?";
                return;
            }
            if (Index == 2 || Index == 3 || Index == 5 || Index == 8)
            {
                if (Phase == State.Ready) { Hold(); return; }
                if (Phase != State.Held) return;
                if (Index == 5)
                {
                    Scale = Math.Clamp(Scale + direction * .25f, .5f, 2f);
                    Feedback = "Chỉ phóng lớn hình ảnh. Các đại lượng vật lý được giữ nguyên.";
                    return;
                }
                if (Index == 8)
                {
                    int next = Math.Clamp(Position + direction, -1, 1);
                    if (next != Position) previous = Position;
                    Position = next;
                    Feedback = "Thử tự do · Không ghi vào bài thật";
                    return;
                }
                if (direction < 0) { Feedback = "Chưa đúng vị trí · Hãy thử lại"; return; }
                Position = 1;
            }
            if (Index == 4) Angle = (Angle + direction * 15) % 360;
            if (Index == 6) Position = -1;
            Phase = State.Done;
            Feedback = new[] { "Đã trỏ đúng", "Đã chọn", "Đã tới đích", "Đã thả vào khay",
                "Đã xoay", "", "Đã chuyển thẻ", "Đã xác nhận · Bảng luyện tập", "" }[Index];
        }
        void Hold() { Phase = State.Held; Feedback = "Đang giữ"; }
    }
}

