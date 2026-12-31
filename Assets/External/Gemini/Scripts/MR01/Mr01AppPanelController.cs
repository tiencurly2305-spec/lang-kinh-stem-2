using System.IO;
using CardboardXR.UI;
using CardboardXR.Demos;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

namespace CardboardXR.Gemini.MR01
{
    // Reuse the supplied MR-01 MediaHub. Controls appear only for the opened app.
    public sealed class Mr01AppPanelController : MonoBehaviour
    {
        Mr01FloatingAppHost host, other, firstTab;
        public Mr01FloatingAppHost ActiveHost => host;
        RawImage activeSurface;
        M3Button changeTab, plus, minus;
        string lastRoute;
        void SwitchSession()
        {
            if(!host.CanPark || keyboard!=null || !activeSurface)return;
            if(!other)other=gameObject.AddComponent<Mr01FloatingAppHost>();
            host.Park();
            (host,other)=(other,host);
            host.AttachSurface(activeSurface);
            GetComponent<Mr01WebViewInputRelay>()?.SetActiveHost(host);
            theater=offerAddress=false;
            Refresh();
        }
        // Android frame row zero is the top. The signed RawImage uvRect already includes this flip.
        internal static bool MapUV(float x,float y,float left,float bottom,float width,float height,
            float u0,float v0,float du,float dv,out float u,out float v)
        {
            u=v=0;
            if(!(width>0 && height>0) || du==0 || dv==0)return false;
            float nx=(x-left)/width,ny=(y-bottom)/height;
            if(!(nx>=-.00001f && nx<=1.00001f && ny>=-.00001f && ny<=1.00001f))return false;
            u=u0+du*System.Math.Clamp(nx,0f,1f);
            v=v0+dv*System.Math.Clamp(ny,0f,1f);
            return u>=0 && u<=1 && v>=0 && v<=1;
        }
        internal static bool HitUV(RawImage surface,PointerEventData pointer,out Vector2 uv)
        {
            uv=default;
            if(!surface || !surface.isActiveAndEnabled || !surface.raycastTarget || pointer==null)return false;
            var rt=surface.rectTransform;
            var hit=pointer.pointerCurrentRaycast;
            if(!hit.gameObject)hit=pointer.pointerPressRaycast;
            Vector2 local;
            if(hit.gameObject)
            {
                if(hit.gameObject!=surface.gameObject)return false;
                local=rt.InverseTransformPoint(hit.worldPosition);
            }
            else if(!RectTransformUtility.ScreenPointToLocalPointInRectangle(rt,pointer.position,pointer.pressEventCamera,out local))return false;
            var r=rt.rect;
            var c=surface.uvRect;
            if(!MapUV(local.x,local.y,r.xMin,r.yMin,r.width,r.height,c.x,c.y,c.width,c.height,out var u,out var v))return false;
            uv=new Vector2(u,v);
            return true;
        }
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
                firstTab=host;activeSurface=surface;
                host.AttachSurface(surface);
                M3Button ActionButton(string id,string label,int x,int width,UnityEngine.Events.UnityAction clickAction)
                {
                    var b=M3.Button(id,(RectTransform)transform,label,M3Button.Variant.Tonal,
                        new Vector2(x,186),clickAction,width:width,height:38);
                    b.Label.raycastTarget=false;b.Label.enableAutoSizing=true;b.Label.fontSizeMin=14;b.Label.fontSizeMax=19;
                    return b;
                }
                changeTab=ActionButton("BtnSwapSession","Mở phiên 2",-235,200,SwitchSession);
                minus=ActionButton("BtnZoomOut","Thu",180,90,()=>host.ZoomCenter(.8f));
                plus=ActionButton("BtnZoomIn","Phóng",284,100,()=>host.ZoomCenter(1.25f));
                if(status)
                {
                    status.transform.SetParent(transform,false);
                    status.rectTransform.anchoredPosition=new Vector2(108,-165);
                    status.rectTransform.sizeDelta=new Vector2(450,36);
                    status.raycastTarget=false;status.enableAutoSizing=true;status.fontSizeMin=12;status.fontSizeMax=16;
                }
                var tap=child.AddComponent<EventTrigger>();
                var click=new EventTrigger.Entry {eventID=EventTriggerType.PointerClick};
                click.callback.AddListener(data=>{
                    if(!(data is PointerEventData pointer)||!HitUV(surface,pointer,out var uv))return;
                    if(host.HasWeb)host.NavigateWeb(0,uv.x,uv.y);
                    else if(host.HasPdf)host.FollowPdf(uv);
                });
                tap.triggers.Add(click);
                var wheel=new EventTrigger.Entry {eventID=EventTriggerType.Scroll};
                wheel.callback.AddListener(data=>{
                    if(!(data is PointerEventData pointer)||!HitUV(surface,pointer,out var uv)||pointer.scrollDelta.y==0)return;
                    if(host.HasWeb)host.NavigateWeb(pointer.scrollDelta.y<0?1:-1);
                    else if(host.HasPdf)host.Zoom(pointer.scrollDelta.y<0 ? .8f : 1.25f,uv);
                });
                tap.triggers.Add(wheel);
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
            bool two=other && other.HasContent && host.HasContent;
            string route=two?"U05":playing?"U02":"U01";
            if(route!=lastRoute){lastRoute=route;MrHome.OnScreenRouteChanged?.Invoke(route);}
            Visible(changeTab,!theater,(other && other.HasContent?"Sang phiên ":"Mở phiên ")+(host==firstTab?"2":"1"),host.CanPark && keyboard==null);
            Visible(plus,reading||web,"Phóng",!busy);
            Visible(minus,reading||web,"Thu",!busy);
            if(title)title.gameObject.SetActive(!host.HasContent);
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
        void OnApplicationLowMemory()
        {
            if(other)other.CloseContent();
        }
        void OnEnable()=>Application.lowMemory+=OnApplicationLowMemory;
        void OnDestroy()=>Application.lowMemory-=OnApplicationLowMemory;
        void OnDisable()
        {
            Application.lowMemory-=OnApplicationLowMemory;
            if (keyboard != null) { keyboard.active = false; keyboard = null; }
            offerAddress = theater = false;
            if (host) host.CloseContent();
            if(other)other.CloseContent();
            lastRoute=null;
        }
    }
}
