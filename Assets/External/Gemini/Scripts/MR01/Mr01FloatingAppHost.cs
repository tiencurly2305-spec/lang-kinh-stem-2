using System;
using System.IO;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;

namespace CardboardXR.Gemini.MR01
{
    // The application surface is local to MR-01. It is never a CAST source.
    [RequireComponent(typeof(Mr01FloatingWindowManipulator))]
    public sealed class Mr01FloatingAppHost : MonoBehaviour
    {
        [SerializeField] RawImage m_DisplaySurface;
        [SerializeField] VideoPlayer m_FallbackVideoPlayer;

        public Mr01FloatingAppType ActiveApp { get; private set; } = Mr01FloatingAppType.WebBrowser;
        public string ActiveSource { get; private set; } = "";
        public int CurrentPdfPage { get; private set; }
        public int TotalPdfPages { get; private set; }
        public string LastRuntimeStatus { get; private set; } = "Chọn ứng dụng.";
        public bool HasPdf => TotalPdfPages > 0 && m_DynamicTexture != null;
        public bool IsPdfSurface(GameObject graphic) => HasPdf && m_DisplaySurface && m_DisplaySurface.gameObject == graphic;
        public bool HasVideo => m_FallbackVideoPlayer && !string.IsNullOrEmpty(m_FallbackVideoPlayer.url);
        public bool HasWeb { get; private set; }
        public bool IsWebSurface(GameObject g) => HasWeb && m_DisplaySurface && m_DisplaySurface.gameObject == g;
        public bool IsPlaying => HasVideo && m_FallbackVideoPlayer.isPlaying;
        public bool ReadyVideo => HasVideo && m_FallbackVideoPlayer.isPrepared;
        double prepareDeadline;
        bool paused, parked;
        float zoom=1;
        Vector2 center=new Vector2(.5f,.5f);
        string pendingLink;
        double confirmUntil;
        public bool CanPark => !Picking && (!HasVideo || ReadyVideo);
        public bool HasContent => HasVideo || HasWeb || HasPdf;
        void SyncWebLifecycle()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if(session==0 || !HasWeb)return;
            try
            {
                using var picker=new AndroidJavaClass(Picker);
                picker.CallStatic("suspendWeb",session,paused || parked);
            }
            catch(System.Exception){Fail("Phiên web bị gián đoạn. Mở lại trang.");}
#endif
        }
        public void Park()
        {
            parked=true;
            SyncWebLifecycle();
            pendingLink=null;
            if(IsPlaying){m_FallbackVideoPlayer.Pause();LastRuntimeStatus="Tạm dừng. Chọn Phát để tiếp tục.";}
            ShowTexture(null);
            m_DisplaySurface=null;
        }
        public void Zoom(float factor,Vector2 focus)
        {
            if(parked || Picking || !(HasPdf||HasWeb) || !float.IsFinite(factor) || factor<=0)return;
            float previous=zoom;
            zoom=Mathf.Clamp(zoom*factor,1,3);
            center=focus+(center-focus)*(previous/zoom);
            float half=.5f/zoom;
            center=new Vector2(Mathf.Clamp(center.x,half,1-half),Mathf.Clamp(center.y,half,1-half));
            ShowTexture(m_DynamicTexture);
        }
        public void ZoomCenter(float factor)=>Zoom(factor,center);
        public void FollowPdf(Vector2 uv)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if(!HasPdf || Picking || paused || parked)return;
            try
            {
                using var picker=new AndroidJavaClass(Picker);
                string target=picker.CallStatic<string>("link",session,CurrentPdfPage,uv.x,uv.y);
                if(target=="unsupported"){LastRuntimeStatus="Thiết bị chưa hỗ trợ liên kết PDF. Dùng nút lật trang.";return;}
                if(string.IsNullOrEmpty(target)){pendingLink=null;LastRuntimeStatus=$"PDF · Trang {CurrentPdfPage+1}/{TotalPdfPages}";return;}
                if(target[0]=='#' && int.TryParse(target.Substring(1),out var page)){RenderPdfPage(page);return;}
                if(!IsHttps(target))return;
                double now=Time.realtimeSinceStartupAsDouble;
                if(target==pendingLink && now<confirmUntil){OpenBrowser(target);return;}
                pendingLink=target;confirmUntil=now+6;
                LastRuntimeStatus="Chạm lại để mở "+new Uri(target).IdnHost+" thay PDF.";
            }catch(Exception){LastRuntimeStatus="Không mở được liên kết PDF.";}
#endif
        }
        public bool Picking { get; private set; }

        Texture2D m_DynamicTexture;
        RenderTexture m_VideoRenderTexture;
        float volume = .7f;
#if UNITY_ANDROID && !UNITY_EDITOR
        long session;
        double nextCheck, deadline;
        bool loadingWeb;
        const string Picker = "vn.langkinhstem.cast.StemPdfPicker";
#endif
        public void AttachSurface(RawImage surface)
        {
            parked=false;
            SyncWebLifecycle();
            m_DisplaySurface = surface;
            ShowTexture(HasPdf || HasWeb ? m_DynamicTexture : HasVideo ? (Texture)m_VideoRenderTexture : null);
        }

        public static bool IsHttps(string source)
        {
            return Uri.TryCreate(source, UriKind.Absolute, out var uri) &&
                uri.Scheme == Uri.UriSchemeHttps && !string.IsNullOrEmpty(uri.Host) &&
                string.IsNullOrEmpty(uri.UserInfo) && !source.Contains("\\") && !source.Contains("\r") && !source.Contains("\n");
        }
        public static bool IsYouTube(string source)
        {
            if (!IsHttps(source)) return false;
            var host = new Uri(source).IdnHost;
            return host == "youtube.com" || host == "www.youtube.com" || host == "m.youtube.com" || host == "youtu.be";
        }
        static bool LocalApproved(string source, string extension)
        {
            try
            {
                if (string.IsNullOrEmpty(source) || !source.EndsWith(extension, StringComparison.OrdinalIgnoreCase)) return false;
                string path = Path.GetFullPath(source);
                foreach (var root in new[] { Application.persistentDataPath, Application.temporaryCachePath })
                    if (path.StartsWith(Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.Ordinal))
                        return File.Exists(path);
            }
            catch (Exception) { }
            return false;
        }

        static long nextRevision;
        internal long SurfaceRevision { get; private set; }

        internal bool TapAt(Ray ray, long revision)
        {
            var surface = m_DisplaySurface;
            if (revision <= 0 || revision != SurfaceRevision || paused || parked || Picking ||
                !surface || !surface.isActiveAndEnabled || !surface.raycastTarget || !surface.texture ||
                surface.texture != m_DynamicTexture || (!HasWeb && !HasPdf)) return false;
            var rt = surface.rectTransform;
            var plane = new Plane(rt.forward, rt.position);
            if (!plane.Raycast(ray, out float depth) || depth <= 0 || depth > 12f) return false;
            var p = rt.InverseTransformPoint(ray.GetPoint(depth));
            var r = rt.rect;
            var c = surface.uvRect;
            if (!Mr01AppPanelController.MapUV(p.x,p.y,r.xMin,r.yMin,r.width,r.height,
                c.x,c.y,c.width,c.height,out var u,out var v)) return false;
            if (HasWeb) return NavigateWeb(0,u,v);
            FollowPdf(new Vector2(u,v));
            return true;
        }

        void ShowTexture(Texture texture)
        {
            SurfaceRevision = ++nextRevision;
            if (!m_DisplaySurface) return;
            m_DisplaySurface.texture = texture;
            m_DisplaySurface.enabled = texture != null;
            m_DisplaySurface.raycastTarget = texture != null && (HasWeb || HasPdf);
            m_DisplaySurface.uvRect = texture && texture == m_DynamicTexture ? new Rect(center.x-.5f/zoom,center.y+.5f/zoom,1f/zoom,-1f/zoom) : new Rect(0,0,1,1);
            var fitter = m_DisplaySurface.GetComponent<AspectRatioFitter>();
            if (fitter && texture) fitter.aspectRatio = (float)texture.width / Mathf.Max(1, texture.height);
        }

        public void OpenBrowser(string url)
        {
            CloseContent();
            ActiveApp = Mr01FloatingAppType.WebBrowser;
            string target = string.IsNullOrWhiteSpace(url) ? "https://vi.wikipedia.org/" : url.Trim();
            if (!IsHttps(target)) { LastRuntimeStatus = "Chỉ mở URL HTTPS hợp lệ."; return; }
            if (IsYouTube(target)) { OpenYouTube(target); return; }
            if (new Uri(target).AbsolutePath.EndsWith(".mp4",StringComparison.OrdinalIgnoreCase))
            { PlayDirectVideoInStereo(target); return; }
#if UNITY_ANDROID && !UNITY_EDITOR
            BeginNative("web",target,0);
#else
            LastRuntimeStatus = "Web nổi chỉ chạy trên Android. Không mở ngoài STEM.";
#endif
        }

        public void OpenYouTube(string videoIdOrUrl)
        {
            CloseContent();
            ActiveApp = Mr01FloatingAppType.YouTube;
            string target = (videoIdOrUrl ?? "").Trim();
            if (LocalApproved(target, ".mp4") || (IsHttps(target) && new Uri(target).AbsolutePath.EndsWith(".mp4", StringComparison.OrdinalIgnoreCase)))
            {
                PlayDirectVideoInStereo(target);
                return;
            }
            if (target.Length == 0) target = "https://www.youtube.com/";
            if (target.Length == 11)
            {
                bool id = true;
                foreach (char c in target) if (!(c >= 'a' && c <= 'z' || c >= 'A' && c <= 'Z' || c >= '0' && c <= '9' || c == '_' || c == '-')) id = false;
                if (id) target = "https://www.youtube.com/watch?v=" + target;
            }
            if (!IsYouTube(target)) { LastRuntimeStatus = target.EndsWith(".mp4", StringComparison.OrdinalIgnoreCase) ? "Chưa có video bài học được duyệt." : "Liên kết YouTube không hợp lệ."; return; }
            // A protected/unsupported video surface must not be screen captured,
            // downloaded or silently launched in another Activity. Keep the user in MR.
            ActiveSource = target;
            LastRuntimeStatus = "YouTube nổi chưa hỗ trợ. Chọn MP4 hợp lệ.";
        }

        public void ExplainAndroidApps()
        {
            // The ordinary Android app sandbox cannot embed arbitrary installed apps.
            // Do not discard our current PDF/video or jump to Settings.
            LastRuntimeStatus = "App Android riêng chưa nhúng được trong MR.";
        }

        public void OpenPdfPicker()
        {
            CloseContent();
            ActiveApp=Mr01FloatingAppType.PdfReader;
            BeginNative("pdf","",0);
        }
        public void OpenMoviePicker()
        {
            CloseContent();
            ActiveApp=Mr01FloatingAppType.YouTube;
            BeginNative("video","",0);
        }
        public bool OpenPdf(string path, int pageIndex=0)
        {
            CloseContent();
            ActiveApp=Mr01FloatingAppType.PdfReader;
            if(!LocalApproved(path,".pdf")){LastRuntimeStatus="Chọn tệp PDF hợp lệ.";return false;}
            return BeginNative("local",path,pageIndex);
        }
        bool BeginNative(string kind,string input,int page)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using var unity=new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var activity=unity.GetStatic<AndroidJavaObject>("currentActivity");
                using var picker=new AndroidJavaClass(Picker);
                session=picker.CallStatic<long>("begin",activity,kind,input,page);
                if(session<=0)throw new InvalidOperationException();
                loadingWeb=kind=="web";
                Picking=true; nextCheck=0;
                deadline=Time.realtimeSinceStartupAsDouble+(kind=="web"?25:120);
                LastRuntimeStatus=loadingWeb?"Đang mở trang HTTPS…":kind=="video"?"Chọn video MP4 trên máy.":"Chọn hoặc mở PDF…";
                return true;
            }
            catch(Exception){Fail("Không khởi động được ứng dụng kính.");}
#else
            LastRuntimeStatus="Bộ chọn tệp chỉ chạy trên Android.";
#endif
            return false;
        }

        void Fail(string reason){CloseContent();LastRuntimeStatus=reason;}

        void Update()
        {
            double now=Time.realtimeSinceStartupAsDouble;
            if(paused||parked)return;
            if(HasVideo && !ReadyVideo && now>prepareDeadline){Fail("Hết thời gian mở video.");return;}
#if UNITY_ANDROID && !UNITY_EDITOR
            if(session==0 || now<nextCheck || HasVideo)return;
            nextCheck=now+.09;
            try
            {
                using var picker=new AndroidJavaClass(Picker);
                string state=picker.CallStatic<string>("state",session);
                if(state=="pending")
                {
                    if(!Picking){deadline=now+25;Picking=true;}
                    if(now>deadline)Fail("Không nhận được nội dung. Thử lại.");
                    return;
                }
                if(state=="cancel"){Fail("Đã hủy chọn tệp.");return;}
                if(state=="error"){Fail(loadingWeb?"Không tải được trang HTTPS.":ActiveApp==Mr01FloatingAppType.PdfReader?"PDF không hợp lệ, bị khóa hoặc vượt 32 MB.":"Không đọc được MP4 cục bộ.");return;}
                if(state=="video")
                {
                    string url=picker.CallStatic<string>("videoUrl",session);
                    if(string.IsNullOrEmpty(url)||!url.StartsWith("file:///proc/self/fd/",StringComparison.Ordinal))
                    {Fail("Không có quyền đọc video.");return;}
                    Picking=false;
                    PlayDirectVideoInStereo(url);
                    return;
                }
                if(state!="web" && state!="pdf")return;
                if(!Picking && state=="pdf")return;
                using var f=picker.CallStatic<AndroidJavaObject>("take",session);
                if(f==null)return;
                int w=f.Get<int>("width"),h=f.Get<int>("height");
                if(w<1||h<1||w>1536||h>1800)
                {Fail("Kích thước trang không hợp lệ.");return;}
                int[] data=f.Get<int[]>("rgba");
                if(data==null||data.Length!=w*h)
                {Fail("Không đọc được trang.");return;}
                if(!m_DynamicTexture || m_DynamicTexture.width!=w || m_DynamicTexture.height!=h)
                {
                    if(m_DynamicTexture)Destroy(m_DynamicTexture);
                    m_DynamicTexture=new Texture2D(w,h,TextureFormat.RGBA32,false);
                }
                m_DynamicTexture.SetPixelData(data,0);
                m_DynamicTexture.Apply(false,false);
                HasWeb=state=="web"; Picking=false;
                if(HasWeb)LastRuntimeStatus="HTTPS · Chạm liên kết hoặc vuốt để cuộn.";
                else
                {
                    CurrentPdfPage=picker.CallStatic<int>("page",session);
                    TotalPdfPages=picker.CallStatic<int>("count",session);
                    LastRuntimeStatus=$"PDF · Trang {CurrentPdfPage+1}/{TotalPdfPages}";
                }
                ShowTexture(m_DynamicTexture);
            }
            catch(Exception){Fail("Đã đóng nội dung không đọc được.");}
#endif
        }
        public bool RenderPdfPage(int pageIndex)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if(!HasPdf||Picking||pageIndex<0||pageIndex>=TotalPdfPages)return false;
            try
            {
                using var picker=new AndroidJavaClass(Picker);
                if(!picker.CallStatic<bool>("go",session,pageIndex))return false;
                pendingLink=null;
                Picking=true;deadline=Time.realtimeSinceStartupAsDouble+20;
                LastRuntimeStatus="Đang mở trang…";
                return true;
            }catch(Exception){Fail("Không thể lật trang.");}
#endif
            return false;
        }
        public bool NavigateWeb(int action,float x=0,float y=0)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if(!HasWeb||Picking||paused||parked)return false;
            try
            {
                using var picker=new AndroidJavaClass(Picker);
                picker.CallStatic("navigate",session,action,x,y);
                return true;
            }catch(Exception){Fail("Không thể điều hướng.");}
#endif
            return false;
        }

        void PlayDirectVideoInStereo(string source)
        {
            try
            {
                // A fresh player avoids a late prepare/error callback taking over the next selection.
                m_FallbackVideoPlayer=gameObject.AddComponent<VideoPlayer>();
                var v=m_FallbackVideoPlayer;
                v.playOnAwake=false;
                v.renderMode=VideoRenderMode.RenderTexture;
                v.audioOutputMode=VideoAudioOutputMode.Direct;
                v.controlledAudioTrackCount=1;
                v.source=VideoSource.Url;
                v.url=source;
                v.skipOnDrop=true;
                v.errorReceived+=VideoError;
                v.prepareCompleted+=VideoPrepared;
                v.loopPointReached+=VideoEnded;
                prepareDeadline=Time.realtimeSinceStartupAsDouble+20;
                LastRuntimeStatus="Đang chuẩn bị video…";
                v.Prepare();
            }catch(Exception){Fail("Không mở được video.");}
        }
        void VideoPrepared(VideoPlayer v)
        {
            if(!v||v!=m_FallbackVideoPlayer||!isActiveAndEnabled)return;
            try
            {
                if(v.width==0||v.height==0)throw new InvalidOperationException();
                float scale=Mathf.Min(1f,Mathf.Min(1920f/v.width,1080f/v.height));
                int w=Mathf.Max(1,Mathf.RoundToInt(v.width*scale)),h=Mathf.Max(1,Mathf.RoundToInt(v.height*scale));
                m_VideoRenderTexture=new RenderTexture(w,h,0,RenderTextureFormat.ARGB32);
                if(!m_VideoRenderTexture.Create())throw new InvalidOperationException();
                v.targetTexture=m_VideoRenderTexture;
                ShowTexture(m_VideoRenderTexture);
                if(v.audioTrackCount>0)v.SetDirectAudioVolume(0,volume);
                if(!parked && !paused && Application.isFocused){v.Play();LastRuntimeStatus="Đang phát video.";}
                else LastRuntimeStatus="Tạm dừng. Chọn Phát để tiếp tục.";
            }catch(Exception){Fail("Không khởi tạo được hình ảnh video.");}
        }
        void VideoError(VideoPlayer v,string ignored){if(v==m_FallbackVideoPlayer)Fail("Không thể phát. Chọn MP4 H.264 cục bộ hoặc liên kết HTTPS trực tiếp.");}
        void VideoEnded(VideoPlayer v){if(v==m_FallbackVideoPlayer)LastRuntimeStatus="Đã hết video. Chọn Phát để xem lại.";}
        public void ToggleVideo()
        {
            if(!ReadyVideo||paused||!Application.isFocused)return;
            if(IsPlaying){m_FallbackVideoPlayer.Pause();LastRuntimeStatus="Đã tạm dừng.";}
            else{m_FallbackVideoPlayer.Play();LastRuntimeStatus="Đang phát video.";}
        }
        public void CycleVolume()
        {
            if(!ReadyVideo||m_FallbackVideoPlayer.audioTrackCount==0)return;
            volume=volume<.95f?Mathf.Min(1,volume+.25f):0;
            m_FallbackVideoPlayer.SetDirectAudioVolume(0,volume);
            LastRuntimeStatus=$"Âm lượng {(int)(volume*100)}%";
        }
        public void CloseContent()
        {
            ShowTexture(null);
            if(m_FallbackVideoPlayer)
            {
                var old=m_FallbackVideoPlayer;
                m_FallbackVideoPlayer=null;
                old.errorReceived-=VideoError;old.prepareCompleted-=VideoPrepared;old.loopPointReached-=VideoEnded;
                old.Stop();old.targetTexture=null;old.url="";
                if(Application.isPlaying)Destroy(old);else DestroyImmediate(old);
            }
            if(m_VideoRenderTexture){m_VideoRenderTexture.Release();if(Application.isPlaying)Destroy(m_VideoRenderTexture);else DestroyImmediate(m_VideoRenderTexture);m_VideoRenderTexture=null;}
            if(m_DynamicTexture){if(Application.isPlaying)Destroy(m_DynamicTexture);else DestroyImmediate(m_DynamicTexture);m_DynamicTexture=null;}
#if UNITY_ANDROID && !UNITY_EDITOR
            if(session!=0)
            {
                try{using var picker=new AndroidJavaClass(Picker);picker.CallStatic("cancel",session);}catch(Exception){}
                session=0;
            }
#endif
            zoom=1;center=new Vector2(.5f,.5f);pendingLink=null;
            Picking=HasWeb=false;
            TotalPdfPages=CurrentPdfPage=0;
            ActiveSource="";
            LastRuntimeStatus="Chọn ứng dụng.";
        }
        void OnDisable()=>CloseContent();
        void OnDestroy()=>CloseContent();
        void OnApplicationPause(bool pause)
        {
            paused=pause;pendingLink=null;
            SyncWebLifecycle();
            SurfaceRevision=++nextRevision;
#if UNITY_ANDROID && !UNITY_EDITOR
            if(!pause && Picking)deadline=Time.realtimeSinceStartupAsDouble+25;
#endif
            if(pause && IsPlaying){m_FallbackVideoPlayer.Pause();LastRuntimeStatus="Tạm dừng. Chọn Phát để tiếp tục.";}
        }
    }
}
