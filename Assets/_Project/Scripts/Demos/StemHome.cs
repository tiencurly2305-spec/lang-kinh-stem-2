using CardboardXR.UI;
using UnityEngine;
using UnityEngine.Events;

namespace CardboardXR.Demos
{
    // Sandbox controls exercise the state machine without synthesizing AURA Hands events.
    public sealed class StemHome : MonoBehaviour
    {
        readonly PracticeSession session = new();
        readonly string[] methods = {"Bàn tay", "C120", "Cảm ứng", "Hướng đầu + xác nhận"};
        readonly string[] sides = {"Tự động", "Trái", "Phải"};
        readonly string[] actions = {"Trỏ vào khối","Chụm nhanh","Kéo tới đích","Thả vào khay","Xoay phải","Phóng lớn","Vuốt trái","Hướng lòng bàn tay","Di chuyển"};
        int method, side, hands = 1;
        RectTransform panel;
        CoreServices core;
        AppLibrary library;
        DemoCatalog.Entry recent;
        static readonly Color Mint = new(.43f,1f,.85f);
        void Clear()
        {
            if (!panel) return;
            panel.gameObject.SetActive(false);
            Destroy(panel.gameObject);
            panel = null;
        }
        void Page(string title)
        {
            if (panel)
            {
                for (int i=panel.childCount-1;i>=0;i--)
                {
                    var old=panel.GetChild(i).gameObject;
                    if (old.name!="Content") continue;
                    old.SetActive(false);
                    Destroy(old);
                }
            }
            else
            {
                panel=WorldUi.Panel("STEM Home",transform,new Vector2(720,400),1.45f,new Color(.035f,.09f,.13f,.96f));
                WorldUi.PlaceInFront(panel,core.Head,1.45f,-3);
                I13Panel.EnableDrag(panel, core);
            }
            group=M3.Group("Content",panel,Vector2.zero,panel.sizeDelta);
            M3.Text("Heading",group,title,M3Theme.Type.HeadlineSmall,new Vector2(0,156),new Vector2(680,52),Mint);
        }
        RectTransform group;
        void Label(string s,float y) => M3.Text("Caption",group,s,M3Theme.Type.BodyLarge,new Vector2(0,y),new Vector2(680,48),Color.white);
        M3Button Key(string label,float x,float y,float width,UnityAction click,bool primary=false)
            => M3.Button(label,group,label,primary?M3Button.Variant.Filled:M3Button.Variant.Tonal,new Vector2(x,y),click,width:width,height:48);
        public void Open(CoreServices services, AppLibrary apps)
        {
            if (core != null && core.Settings != null)
                core.Settings.OpenChanged -= OnSettingsChanged;
            core=services;
            if (core.Settings != null) core.Settings.OpenChanged += OnSettingsChanged;
            library=apps;
            lobby=true;
            Home();
        }
        bool lobby;
        void OnSettingsChanged(bool open)
        {
            if (!lobby) return;
            if (open) Clear();
            else if (core.Demos.Current == null) Home();
        }
        void OnDestroy()
        {
            if (core != null && core.Settings != null) core.Settings.OpenChanged -= OnSettingsChanged;
        }
        public void CloseForLesson(DemoCatalog.Entry entry) { lobby=false; recent=entry; Clear(); }
        void Home()
        {
            Page("Lăng Kính STEM 2.0");
            Label("Bản thử nghiệm   ·   Học liệu trên máy",108);
            Key(recent==null?"Thư viện bài học":"Mở lại "+recent.Title,-162,47,302,()=>{
                if(recent!=null) Enter(recent); else Library();
            });
            Key("Làm quen thao tác",162,47,302,()=>{session.Reset(0); Setup();},true);
            Subject("biology","Sinh học",-216);
            Subject("physics","Vật lý",0);
            Subject("chemistry","Hóa học",216);
            Key("Trang chủ",-243,-144,150,Home,true);
            Key("Thư viện",-81,-144,150,Library);
            Key("AURA",81,-144,150,()=>{Page("AURA");Label("Vào bài học để chọn thẻ AURA.",30);Back();});
            Key("Cài đặt",243,-144,150,()=>{Clear();core.Settings.Open();library.Show(false);});
        }
        void Back()=>Key("Trang chủ",0,-144,202,Home);
        void Subject(string id,string title,float x)
        {
            var cat=core.Demos.Catalog;
            bool ok=cat.TryGet(cat.IndexOf(id),out var item);
            Key(title,x,-27,196,()=>Enter(item)).Interactable=ok;
        }
        void Enter(DemoCatalog.Entry item)
        {
            if(item==null)return;
            lobby=false;
            Clear();
            core.Demos.Enter(item);
        }
        void Library() { Clear(); library.Open(); }
        void Setup()
        {
            Page("Thiết lập điều khiển");
            Label("Tùy chọn luyện tập   ·   Mô phỏng bằng nút",110);
            Key("Điều khiển   ·   "+methods[method],0,50,428,()=>{method=(method+1)%methods.Length;Setup();});
            Key(hands==1?"Một tay":"Hai tay",-108,-14,204,()=>{hands=3-hands;Setup();}).Interactable=method==0;
            Key("Tay   ·   "+sides[side],108,-14,204,()=>{side=(side+1)%3;Setup();}).Interactable=method==0;
            Key("Bỏ qua",-128,-133,208,Home);
            Key("Luyện tập",128,-133,208,Practice,true);
        }
        void Practice()
        {
            int i=session.Index;
            Page((i+1)+" / 9    "+PracticeSession.Titles[i]);
            Label(session.Feedback.Length==0?"Thử bằng nút   ·   Không thay đổi bài học":session.Feedback,108);
            var block=M3.Surface("Practice target",group,new Vector2(session.Position*110,45),Vector2.one*(32*session.Scale),session.Paused?Color.yellow:Mint,6);
            block.rectTransform.localRotation=Quaternion.Euler(0,0,session.Angle);
            bool held=session.Phase==PracticeSession.State.Held;
            void Step(int sign) { session.Act(sign); Practice(); }
            void Retry() {session.Reset(i);Practice();}
            if(session.Paused)
            {
                bool lost=session.Phase==PracticeSession.State.Lost;
                Key(lost?"Thấy lại tay":"Nắm lại",0,-28,240,()=>{if(lost) session.Found();else session.Act(); Practice();},true);
            }
            else
            {
                bool needsHold=i==2||i==3||i==5||i==8;
                bool confirm=session.Phase==PracticeSession.State.Confirm;
                string action=needsHold&&!held?"Nắm vật":confirm?"Xác nhận":actions[i];
                Key(action,0,-28,210,()=>Step(1),true);
                if(held)Key("Mất dấu",220,-28,164,()=>{session.Lost();Practice();});
                if(held||i==4)Key(i==4?"Xoay trái":i==5?"Thu nhỏ":i==8?"Sang trái":"Lệch đích",-220,-28,164,()=>Step(-1));
                if(confirm)Key("Hủy",-220,-28,164,Retry);
            }
            if (i == 8 && !session.Paused)
                Key("Hoàn tác",220,45,164,()=>{session.Undo();Practice();});
            Key("Thiết lập",-220,-90,164,Setup);
            Key("Thử lại",0,-90,164,Retry);
            Key("Bỏ qua",220,-90,164,Home);
            Key("Trước",-111,-153,192,()=>{session.Reset(i-1);Practice();}).Interactable=i>0;
            Key(i==8?"Kết thúc":"Tiếp theo",111,-153,192,()=>{
                if(i==8) Home();else{session.Reset(i+1);Practice();}
            },true);
        }
        void OnDisable()=>Clear();
    }
}

