using System.IO;
using CardboardXR.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

namespace CardboardXR.Gemini.MR01
{
    // Reuse the supplied MR-01 MediaHub. Controls appear only for the opened app.
    public sealed class Mr01AppPanelController : MonoBehaviour
    {
        Mr01FloatingAppHost host;
        M3Button youtube, pdf, browser, cinema, androidApps, first, second, third;
        TMP_Text title, status;
        TouchScreenKeyboard keyboard;
        bool initialized, theater, offerAddress;
        System.Action closeGroup;
        T Find<T>(string name) where T : Component
        {
            foreach (var item in GetComponentsInChildren<T>(true))
                if (item.name == name) return item;
            return null;
        }
        void Bind(M3Button button, UnityEngine.Events.UnityAction action)
        {
            if (!button || !button.Button) return;
            button.Button.onClick.RemoveAllListeners();
            button.Button.onClick.AddListener(action);
        }
        public void Initialize(Mr01FloatingAppHost h, System.Action close)
        {
            if (initialized || !h) return;
            initialized = true; host = h; closeGroup = close;
            youtube = Find<M3Button>("App_YouTube") ?? Find<M3Button>("BtnYouTube");
            pdf = Find<M3Button>("App_FileLibrary") ?? Find<M3Button>("BtnPdf");
            browser = Find<M3Button>("App_WebBrowser") ?? Find<M3Button>("BtnBrowser");
            cinema = Find<M3Button>("App_CinemaVideo");
            androidApps = Find<M3Button>("App_AndroidApps");
            first = Find<M3Button>("BtnMediaPlayPause"); second = Find<M3Button>("BtnMediaTheaterMode"); third = Find<M3Button>("BtnMediaVolume");
            title = Find<TMP_Text>("StageTitle"); status = Find<TMP_Text>("StageDesc");
            if (status) status.richText = false;
            foreach (string placeholder in new[] {"ProposalText", "ProposalBadge"})
            {
                var item = Find<RectTransform>(placeholder);
                if (item) item.gameObject.SetActive(false);
            }
            var stage = Find<RectTransform>("WidescreenPlayerStage");
            if (stage)
            {
                var child = new GameObject("PDF or approved direct video", typeof(RectTransform), typeof(RawImage));
                child.transform.SetParent(stage, false);
                var surface = child.GetComponent<RawImage>();
                surface.raycastTarget = false;
                var rt = surface.rectTransform;
                rt.anchorMin = new Vector2(.08f, .15f); rt.anchorMax = new Vector2(.92f, .82f);
                rt.offsetMin = rt.offsetMax = Vector2.zero;
                var fit = child.AddComponent<AspectRatioFitter>();
                fit.aspectMode = AspectRatioFitter.AspectMode.FitInParent; fit.aspectRatio = 16f / 9f;
                host.AttachSurface(surface);
                var tap=child.AddComponent<EventTrigger>();
                var click=new EventTrigger.Entry {eventID=EventTriggerType.PointerClick};
                click.callback.AddListener(data=>{
                    if(!host.HasWeb || !(data is PointerEventData pointer))return;
                    if(!RectTransformUtility.ScreenPointToLocalPointInRectangle(rt,pointer.position,pointer.pressEventCamera,out var local))return;
                    var uv=Rect.PointToNormalized(rt.rect,local);
                    host.NavigateWeb(0,uv.x,1f-uv.y);
                });
                tap.triggers.Add(click);
            }
            Bind(youtube, () => host.OpenYouTube(""));
            // Preserve the existing local lesson shortcut independently of the file picker.
            string lesson=Path.Combine(Application.persistentDataPath,"lesson.mp4");
            Bind(pdf, () => {if(host.HasVideo)host.OpenMoviePicker();else host.OpenPdfPicker();});
            Bind(browser, () => {
                if (!host.HasWeb && !offerAddress) {offerAddress=true;host.OpenBrowser("https://vi.wikipedia.org/");}
                else if (keyboard!=null) return;
                else if (TouchScreenKeyboard.isSupported)
                    keyboard=TouchScreenKeyboard.Open("https://",TouchScreenKeyboardType.URL,false,false,false);
                else host.OpenBrowser("https://vi.wikipedia.org/");
            });
            Bind(cinema, () => {
                theater = false;
                if (host.HasVideo) host.CloseContent();
                else if(File.Exists(lesson))host.OpenYouTube(lesson);
                else host.OpenMoviePicker();
                Refresh();
            });
            Bind(androidApps, () => {
                if(host.HasWeb){host.NavigateWeb(-2);return;}
                host.CloseContent();
#if UNITY_ANDROID && !UNITY_EDITOR
                try
                {
                    using var unity = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                    using var activity = unity.GetStatic<AndroidJavaObject>("currentActivity");
                    using var settings = new AndroidJavaObject("android.content.Intent", "android.settings.APPLICATION_SETTINGS");
                    activity.Call("startActivity", settings);
                }
                catch (System.Exception) { }
#endif
            });
            Bind(first, () => {
                if (host.HasPdf) host.RenderPdfPage(host.CurrentPdfPage - 1);
                else if(host.HasWeb)host.NavigateWeb(-1);
                else host.ToggleVideo();
            });
            Bind(second, () => {
                if (host.HasPdf) host.RenderPdfPage(host.CurrentPdfPage + 1);
                else if(host.HasWeb)host.NavigateWeb(1);
                else theater=!theater;
                Refresh();
            });
            Bind(third, () => {
                if (host.HasPdf || host.HasWeb || host.Picking) host.CloseContent();
                else if (host.HasVideo) host.CycleVolume();
                else closeGroup?.Invoke();
                Refresh();
            });
            Refresh();
        }
        void Update()
        {
            if (keyboard != null && keyboard.status != TouchScreenKeyboard.Status.Visible)
            {
                if (keyboard.status == TouchScreenKeyboard.Status.Done) host.OpenBrowser(keyboard.text.Trim());
                keyboard = null;
            }
            Refresh();
        }
        static void Visible(M3Button b, bool show, string label = null, bool enabled = true)
        {
            if (!b || !b.Button) return;
            if (b.gameObject.activeSelf != show) b.gameObject.SetActive(show);
            if (label != null && b.Text != label) b.Text = label;
            if (b.Interactable != enabled) b.Interactable = enabled;
        }
        void Refresh()
        {
            if (!host || !initialized) return;
            bool reading=host.HasPdf, playing=host.HasVideo, web=host.HasWeb, busy=host.Picking;
            if(reading||playing)offerAddress=false;
            bool group=!busy && (!theater || !playing);
            Visible(first,reading||playing||web,reading?"Trang trước":web?"Cuộn lên":host.IsPlaying?"Tạm dừng":"Phát",
                !busy&&(reading?host.CurrentPdfPage>0:web||host.ReadyVideo));
            Visible(second,reading||playing||web,reading?"Trang sau":web?"Cuộn xuống":theater?"Hiện ứng dụng":"Tập trung",
                !busy&&(!reading||host.CurrentPdfPage+1<host.TotalPdfPages));
            Visible(third,true,busy?"Hủy":reading?"Đóng PDF":web?"Đóng web":playing?"Âm lượng":"Quay lại");
            Visible(youtube,group,"YouTube"); Visible(pdf,group,playing?"Đổi MP4":"Chọn PDF");
            Visible(browser,group,web || offerAddress?"Địa chỉ HTTPS":"Trình duyệt");
            Visible(androidApps,group,web?"Trang trước":"Ứng dụng Android");
            Visible(cinema,!busy,playing?"Đóng video":"Video MP4");
            if(title)title.text=reading?"Đọc PDF":playing?"Video":web?"Trang web":"Ứng dụng";
            if (status && status.text != host.LastRuntimeStatus) status.text = host.LastRuntimeStatus;
        }
        void OnDisable()
        {
            if (keyboard != null) { keyboard.active = false; keyboard = null; }
            offerAddress = theater = false;
            if (host) host.CloseContent();
        }
    }
}
