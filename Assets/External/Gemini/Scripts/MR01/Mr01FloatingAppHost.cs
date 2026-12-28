using System;
using System.IO;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;

namespace CardboardXR.Gemini.MR01
{
    // V25.1: actual native PDF pages in the floating texture. YouTube/web go
    // to the official HTTPS app/browser until a verified stereo WebView exists.
    // Never fake a loaded texture, bypass protected media or record/save video.
    [RequireComponent(typeof(Mr01FloatingWindowManipulator))]
    public sealed class Mr01FloatingAppHost : MonoBehaviour
    {
        [SerializeField] RawImage m_DisplaySurface;
        [SerializeField] VideoPlayer m_FallbackVideoPlayer;
        [SerializeField] int m_TextureWidth = 1024;
        [SerializeField] int m_TextureHeight = 576;

        public Mr01FloatingAppType ActiveApp { get; private set; } = Mr01FloatingAppType.WebBrowser;
        public string ActiveSource { get; private set; } = "";
        public int CurrentPdfPage { get; private set; }
        public int TotalPdfPages { get; private set; }
        public string LastRuntimeStatus { get; private set; } = "Chọn ứng dụng.";
        public bool HasPdf => TotalPdfPages > 0 && m_DynamicTexture != null;
        public bool IsPdfSurface(GameObject graphic) => HasPdf && m_DisplaySurface && m_DisplaySurface.gameObject == graphic;
        public bool HasVideo => m_FallbackVideoPlayer && m_VideoRenderTexture && m_FallbackVideoPlayer.targetTexture == m_VideoRenderTexture;
        public bool Picking { get; private set; }

        Texture2D m_DynamicTexture;
        RenderTexture m_VideoRenderTexture;
        float volume = .7f;
#if UNITY_ANDROID && !UNITY_EDITOR
        AndroidJavaObject m_PdfRenderer, m_ParcelFd;
        const string Picker = "vn.langkinhstem.cast.StemPdfPicker";
#endif
        public void AttachSurface(RawImage surface)
        {
            m_DisplaySurface = surface;
            ShowTexture(HasPdf ? m_DynamicTexture : HasVideo ? (Texture)m_VideoRenderTexture : null);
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

        void ShowTexture(Texture texture)
        {
            if (!m_DisplaySurface) return;
            m_DisplaySurface.texture = texture;
            m_DisplaySurface.enabled = texture != null;
            m_DisplaySurface.raycastTarget = texture != null && ActiveApp == Mr01FloatingAppType.PdfReader;
            var fitter = m_DisplaySurface.GetComponent<AspectRatioFitter>();
            if (fitter && texture) fitter.aspectRatio = (float)texture.width / Mathf.Max(1, texture.height);
        }

        public void OpenBrowser(string url)
        {
            CloseContent();
            ActiveApp = Mr01FloatingAppType.WebBrowser;
            string target = string.IsNullOrWhiteSpace(url) ? "https://vi.wikipedia.org/" : url.Trim();
            if (!IsHttps(target)) { LastRuntimeStatus = "Chỉ mở URL HTTPS hợp lệ."; return; }
            ActiveSource = target;
            LastRuntimeStatus = "Mở trình duyệt ngoài kính. Quay lại để tiếp tục.";
            Application.OpenURL(target);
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
            ActiveSource = target;
            LastRuntimeStatus = "YouTube chính thức ngoài kính; không chụp/ghi nội dung bảo vệ.";
            Application.OpenURL(target);
        }

        public void OpenPdfPicker()
        {
            CloseContent();
            ActiveApp = Mr01FloatingAppType.PdfReader;
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using var unity = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var activity = unity.GetStatic<AndroidJavaObject>("currentActivity");
                using var picker = new AndroidJavaClass(Picker);
                Picking = picker.CallStatic<bool>("open", activity);
                LastRuntimeStatus = Picking ? "Chọn PDF bằng bộ chọn tệp Android." : "Bộ chọn PDF đang bận.";
            }
            catch (Exception) { LastRuntimeStatus = "Không mở được bộ chọn PDF."; }
#else
            LastRuntimeStatus = "Bộ chọn PDF chỉ chạy trên Android.";
#endif
        }

        void Update()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (!Picking) return;
            try
            {
                using var picker = new AndroidJavaClass(Picker);
                string state = picker.CallStatic<string>("state");
                if (state == "pending") return;
                Picking = false;
                if (state != "ready") { LastRuntimeStatus = state == "cancel" ? "Đã hủy chọn PDF." : "Không đọc được PDF đã chọn."; return; }
                string path = picker.CallStatic<string>("path");
                // Do not cancel the picker before PdfRenderer has opened the chosen cache file.
                OpenPdfInternal(path, 0);
            }
            catch (Exception) { Picking = false; LastRuntimeStatus = "Không đọc được PDF đã chọn."; }
#endif
        }

        public bool OpenPdf(string absolutePdfPath, int pageIndex = 0)
        {
            CloseContent();
            ActiveApp = Mr01FloatingAppType.PdfReader;
            return OpenPdfInternal(absolutePdfPath, pageIndex);
        }
        bool OpenPdfInternal(string path, int pageIndex)
        {
            if (!LocalApproved(path, ".pdf")) { LastRuntimeStatus = "Chưa có PDF hợp lệ. Chọn tệp PDF."; return false; }
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                ActiveSource = path;
                using var file = new AndroidJavaObject("java.io.File", path);
                using var pfdClass = new AndroidJavaClass("android.os.ParcelFileDescriptor");
                m_ParcelFd = pfdClass.CallStatic<AndroidJavaObject>("open", file, pfdClass.GetStatic<int>("MODE_READ_ONLY"));
                m_PdfRenderer = new AndroidJavaObject("android.graphics.pdf.PdfRenderer", m_ParcelFd);
                TotalPdfPages = m_PdfRenderer.Call<int>("getPageCount");
                if (TotalPdfPages > 0 && RenderPdfPage(pageIndex)) return true;
            }
            catch (Exception) { }
            ClosePdf();
            LastRuntimeStatus = "PDF không đọc được, có mật khẩu hoặc không được hỗ trợ.";
            return false;
#else
            LastRuntimeStatus = "PdfRenderer chỉ hoạt động trên Android.";
            return false;
#endif
        }

        public bool RenderPdfPage(int pageIndex)
        {
            if (TotalPdfPages <= 0) return false;
#if UNITY_ANDROID && !UNITY_EDITOR
            if (m_PdfRenderer == null) return false;
            int index = Mathf.Clamp(pageIndex, 0, TotalPdfPages - 1);
            try
            {
                using var page = m_PdfRenderer.Call<AndroidJavaObject>("openPage", index);
                try
                {
                int pw = page.Call<int>("getWidth"), ph = page.Call<int>("getHeight");
                if (pw <= 0 || ph <= 0) return false;
                float scale = Mathf.Min(1280f / pw, 1440f / ph);
                int width = Mathf.Max(1, Mathf.RoundToInt(pw * scale)), height = Mathf.Max(1, Mathf.RoundToInt(ph * scale));
                using var cfg = new AndroidJavaClass("android.graphics.Bitmap$Config");
                using var bitmapClass = new AndroidJavaClass("android.graphics.Bitmap");
                using var argb = cfg.GetStatic<AndroidJavaObject>("ARGB_8888");
                using var bitmap = bitmapClass.CallStatic<AndroidJavaObject>("createBitmap", width, height, argb);
                using var matrix = new AndroidJavaObject("android.graphics.Matrix");
                bitmap.Call("eraseColor", -1);
                matrix.Call("setScale", scale, scale);
                using var bounds = new AndroidJavaObject("android.graphics.Rect", 0, 0, width, height);
                page.Call("render", bitmap, bounds, matrix, 1);
                using var baos = new AndroidJavaObject("java.io.ByteArrayOutputStream");
                using var fmt = new AndroidJavaClass("android.graphics.Bitmap$CompressFormat");
                using var png = fmt.GetStatic<AndroidJavaObject>("PNG");
                if (!bitmap.Call<bool>("compress", png, 100, baos)) return false;
                if (m_DynamicTexture == null) m_DynamicTexture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!m_DynamicTexture.LoadImage(baos.Call<byte[]>("toByteArray"))) return false;
                CurrentPdfPage = index;
                ShowTexture(m_DynamicTexture);
                LastRuntimeStatus = $"PDF · Trang {CurrentPdfPage + 1}/{TotalPdfPages}";
                return true;
                }
                finally { page.Call("close"); }
            }
            catch (Exception) { LastRuntimeStatus = "Không thể hiển thị trang PDF."; return false; }
#else
            return false;
#endif
        }

        void PlayDirectVideoInStereo(string source)
        {
            if (!m_FallbackVideoPlayer) m_FallbackVideoPlayer = gameObject.AddComponent<VideoPlayer>();
            ActiveSource = source;
            m_VideoRenderTexture = new RenderTexture(Mathf.Clamp(m_TextureWidth, 320, 1280), Mathf.Clamp(m_TextureHeight, 180, 720), 0);
            m_FallbackVideoPlayer.playOnAwake = false;
            m_FallbackVideoPlayer.renderMode = VideoRenderMode.RenderTexture;
            m_FallbackVideoPlayer.targetTexture = m_VideoRenderTexture;
            m_FallbackVideoPlayer.audioOutputMode = VideoAudioOutputMode.Direct;
            m_FallbackVideoPlayer.url = source;
            m_FallbackVideoPlayer.controlledAudioTrackCount = 1;
            m_FallbackVideoPlayer.errorReceived += VideoError;
            m_FallbackVideoPlayer.prepareCompleted += VideoPrepared;
            LastRuntimeStatus = "Đang mở video trực tiếp…";
            m_FallbackVideoPlayer.Prepare();
        }
        void VideoPrepared(VideoPlayer video)
        {
            if (!HasVideo) return;
            ShowTexture(m_VideoRenderTexture);
            if (video.audioTrackCount > 0) video.SetDirectAudioVolume(0, volume);
            LastRuntimeStatus = "Video trực tiếp · không ghi/lưu.";
            video.Play();
        }
        void VideoError(VideoPlayer _, string __) { CloseContent(); LastRuntimeStatus = "Không phát được video."; }
        public void ToggleVideo() { if (HasVideo && m_FallbackVideoPlayer.isPrepared) { if (m_FallbackVideoPlayer.isPlaying) m_FallbackVideoPlayer.Pause(); else m_FallbackVideoPlayer.Play(); } }
        public void CycleVolume() { if (HasVideo && m_FallbackVideoPlayer.isPrepared && m_FallbackVideoPlayer.audioTrackCount > 0) { volume = volume < .95f ? Mathf.Min(1, volume + .25f) : 0; m_FallbackVideoPlayer.SetDirectAudioVolume(0, volume); LastRuntimeStatus = $"Âm lượng {(int)(volume * 100)}%"; } }

        void ClosePdf()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (m_PdfRenderer != null)
            {
                try { m_PdfRenderer.Call("close"); } catch (Exception) { }
                m_PdfRenderer.Dispose(); m_PdfRenderer = null;
            }
            if (m_ParcelFd != null)
            {
                try { m_ParcelFd.Call("close"); } catch (Exception) { }
                m_ParcelFd.Dispose(); m_ParcelFd = null;
            }
#endif
            TotalPdfPages = CurrentPdfPage = 0;
            if (m_DynamicTexture) { if (Application.isPlaying) Destroy(m_DynamicTexture); else DestroyImmediate(m_DynamicTexture); m_DynamicTexture = null; }
        }
        public void CloseContent()
        {
            ShowTexture(null);
            ClosePdf();
#if UNITY_ANDROID && !UNITY_EDITOR
            try { using var picker = new AndroidJavaClass(Picker); picker.CallStatic("cancel"); } catch (Exception) { }
#endif
            Picking = false;
            if (m_FallbackVideoPlayer)
            {
                m_FallbackVideoPlayer.errorReceived -= VideoError;
                m_FallbackVideoPlayer.prepareCompleted -= VideoPrepared;
                m_FallbackVideoPlayer.Stop();
                m_FallbackVideoPlayer.targetTexture = null;
                m_FallbackVideoPlayer.url = "";
            }
            if (m_VideoRenderTexture) { m_VideoRenderTexture.Release(); if (Application.isPlaying) Destroy(m_VideoRenderTexture); else DestroyImmediate(m_VideoRenderTexture); m_VideoRenderTexture = null; }
            ActiveSource = "";
            LastRuntimeStatus = "Chọn ứng dụng.";
        }
        void OnDisable() => CloseContent();
        void OnDestroy() => CloseContent();
        void OnApplicationPause(bool pause) { if (pause && HasVideo) m_FallbackVideoPlayer.Pause(); }
    }
}
