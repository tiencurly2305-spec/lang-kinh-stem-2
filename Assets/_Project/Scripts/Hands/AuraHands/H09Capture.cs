using System;
using System.Threading.Tasks;
using AuraHands;
using CardboardXR.Stereo;
using Unity.Collections;
using Unity.InferenceEngine;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;
using V = System.Numerics.Vector2;
using Pose = UnityEngine.Pose;

namespace CardboardXR.Hands
{
    // Consumer of the existing AR camera. Opening and closing AR is still Core's responsibility.
    public sealed class H09Capture : IDisposable
    {
        public readonly struct View
        {
            public readonly long TimestampMs;
            public readonly Pose Pose;
            public readonly XRCameraIntrinsics Intrinsics;
            readonly Vector2 imageX, imageY;

            public View(long timestampMs, Pose pose, XRCameraIntrinsics intrinsics, Vector2 imageX, Vector2 imageY)
            {
                TimestampMs = timestampMs;
                Pose = pose;
                Intrinsics = intrinsics;
                this.imageX = imageX;
                this.imageY = imageY;
            }

            public Ray Ray(V uv)
                => Projection.RayFromUv(uv, Intrinsics.resolution, Intrinsics.focalLength,
                    Intrinsics.principalPoint, imageX, imageY, Pose.position, Pose.rotation);
        }

        readonly Camera camera;
        readonly ARCameraManager feed;
        readonly Func<WebCamTexture> rgbSource;
        readonly Func<Vector3> previewSize;
        readonly Transform headFallback;
        readonly I10FrameBridge bridge;
        readonly CameraClock clock = new CameraClock("[I10 Hands]", "the IMU clock");
        readonly View[] views = new View[16];
        XRCpuImage.AsyncConversion capture;
        Color32[] rgbPixels;
        NativeArray<byte> rgbBuffer;
        View pendingView;
        Vector2Int pendingSize;
        int count;
        long lastCameraNs;
        double nextImage;
        Vector2 imageX, imageY;
        bool converting, closed, hasAxes;
        public bool IsRgbFallback => rgbSource != null;

        public long Delivered => bridge.Delivered;
        public long Stale => bridge.Stale;
        public Exception Error => bridge.Error;
        public Task Work => bridge.Work;
        public int HandsSeen => bridge.HandsSeen;
        public bool BothSeen => HandsSeen == 2;
        public bool HasCapture => !closed && bridge.HasCapture;
        public double DetectorMs => bridge.DetectorMs;
        public double FirstMs => bridge.FirstMs;
        public double SecondMs => bridge.SecondMs;
        public float FirstConfidence => bridge.FirstConfidence;
        public float SecondConfidence => bridge.SecondConfidence;
        public int DetectedHands => bridge.DetectedHands;
        public int PeakRawHands => bridge.PeakRawHands;

        static long NowNs() => NativeImu.Supported ? NativeImu.NowNs() : CameraClock.SystemNowNs();
        public static long NowMs() => NowNs() / 1_000_000;

        public H09Capture(Camera camera, IPlus host, Action<View> onInferenceFrame, bool swapLabels, bool compute)
        {
            this.camera = camera ? camera : throw new ArgumentNullException(nameof(camera));
            feed = camera.GetComponent<ARCameraManager>();
            if (!feed) throw new InvalidOperationException("Shared ARCameraManager missing");
            var palms = Resources.Load<ModelAsset>("I10Hands/hand_detector");
            var landmarks = Resources.Load<ModelAsset>("I10Hands/hand_landmarks_detector");
            if (!palms || !landmarks) throw new InvalidOperationException("I10 model imports missing");
            Session = Guid.NewGuid().ToString("N");
            bridge = new I10FrameBridge(Session, host, palms, landmarks, NowMs,
                compute ? BackendType.GPUCompute : BackendType.CPU);
            bridge.BeforeSubmit = t =>
            {
                int limit = Math.Min(count, views.Length);
                for (int i = 0; i < limit; i++)
                {
                    var candidate = views[(count - 1 - i) % views.Length];
                    if (candidate.TimestampMs == t)
                    {
                        onInferenceFrame(candidate);
                        return;
                    }
                }
                throw new InvalidOperationException("Missing pose metadata for H09 frame");
            };
            SwapLabels = swapLabels;
            feed.frameReceived += OnCameraFrame;
        }

        /// <summary>
        /// V25.1 P0 (QA #7 / #3): Fallback WebCamTexture feed when ARCore passthrough is unavailable,
        /// allowing H09 two-hand UI interaction in 3DoF RGB preview while world anchors stay gated.
        /// </summary>
        public H09Capture(Func<WebCamTexture> rgbFeed, Transform head, IPlus host, Action<View> onInferenceFrame, bool swapLabels, bool compute,
            Func<Vector3> previewSize = null)
        {
            this.previewSize = previewSize;
            rgbSource = rgbFeed ?? throw new ArgumentNullException(nameof(rgbFeed));
            headFallback = head ? head : throw new ArgumentNullException(nameof(head));
            var palms = Resources.Load<ModelAsset>("I10Hands/hand_detector");
            var landmarks = Resources.Load<ModelAsset>("I10Hands/hand_landmarks_detector");
            if (!palms || !landmarks) throw new InvalidOperationException("I10 model imports missing");
            Session = Guid.NewGuid().ToString("N");
            bridge = new I10FrameBridge(Session, host, palms, landmarks, NowMs,
                compute ? BackendType.GPUCompute : BackendType.CPU);
            bridge.BeforeSubmit = t =>
            {
                int limit = Math.Min(count, views.Length);
                for (int i = 0; i < limit; i++)
                {
                    var candidate = views[(count - 1 - i) % views.Length];
                    if (candidate.TimestampMs == t)
                    {
                        onInferenceFrame(candidate);
                        return;
                    }
                }
                throw new InvalidOperationException("Missing pose metadata for H09 frame");
            };
            SwapLabels = swapLabels;
        }

        public string Session { get; }
        public bool SwapLabels { get; }
        public int Offered { get; private set; }
        public int ConversionsFailed { get; private set; }

        void OnCameraFrame(ARCameraFrameEventArgs frame)
        {
            if (!frame.displayMatrix.HasValue) return;
            var display = frame.displayMatrix.Value;
            var determinant = display.m00 * display.m11 - display.m10 * display.m01;
            hasAxes = Mathf.Abs(determinant) > 0.0001f;
            if (hasAxes) HandGeometry.ImageAxesOnScreen(display, out imageX, out imageY);
        }

        public void Tick()
        {
            if (closed) return;
            if (converting && capture.status != XRCpuImage.AsyncConversionStatus.Processing)
            {
                try
                {
                    if (capture.status == XRCpuImage.AsyncConversionStatus.Ready)
                    {
                        var map = ImageMap.Crop(0, 0, 1, 1, 0, false,
                            pendingSize.x / (float)pendingSize.y, SwapLabels);
                        views[count++ % views.Length] = pendingView;
                        if (bridge.Offer(pendingView.TimestampMs, capture.GetData<byte>(), pendingSize.x, pendingSize.y, map))
                            Offered++;
                    }
                    else ConversionsFailed++;
                }
                finally { capture.Dispose(); converting = false; }
            }
            // Offer the newest exposure before pumping, as on the AR route. Waiting
            // for the next render tick can consume the entire 180 ms freshness budget.
            if (rgbSource != null) TickRgb();
            bridge.Tick();
            // The submitted intent may have disposed this capture during the callback.
            if (closed || rgbSource != null) return;
            if (converting || Error != null || Time.unscaledTimeAsDouble < nextImage || !feed.enabled || !hasAxes) return;
            nextImage = Time.unscaledTimeAsDouble + .040;
            if (!feed.TryAcquireLatestCpuImage(out var image)) return;
            using (image)
            {
                long timestamp = (long)Math.Round(image.timestamp * 1e9);
                if (timestamp <= lastCameraNs || !feed.TryGetIntrinsics(out var lens)) return;
                lastCameraNs = timestamp;
                long now = NowNs();
                if (!clock.TryToTrackerClock(timestamp, now, CameraClock.SystemNowNs(), out var captureNs)) return;
                if (captureNs > now || now - captureNs > 140_000_000L || lens.focalLength.x <= 0 || lens.focalLength.y <= 0) return;
                int divisor = Mathf.Max(1, Mathf.CeilToInt(image.width / 640f));
                pendingSize = new Vector2Int(image.width / divisor, image.height / divisor);
                pendingView = new View(captureNs / 1_000_000,
                    new Pose(camera.transform.position, camera.transform.rotation), lens, imageX, imageY);
                capture = image.ConvertAsync(new XRCpuImage.ConversionParams
                {
                    inputRect = new RectInt(0, 0, image.width, image.height),
                    outputDimensions = pendingSize,
                    outputFormat = TextureFormat.RGBA32,
                    transformation = XRCpuImage.Transformation.None
                });
                converting = true;
            }
        }

        /// <summary>
        /// Pure testable RGB preview projection builder (Issue #1 / #3 / #5):
        /// aligns upright hand-detector UV rays 1:1 with the rendered MrCamera cover quad across all
        /// 90-degree rotations (0, 90, 180, 270) and rejects invalid dimensions or rotations.
        /// </summary>
        public static bool TryBuildRgbProjection(
            int srcW,
            int srcH,
            int rotationAngle,
            Vector3 quadSize,
            bool swapLabels,
            out XRCameraIntrinsics lens,
            out ImageMap map)
        {
            lens = default;
            map = default;
            if (srcW < 64 || srcH < 64 || rotationAngle % 90 != 0) return false;
            if (!float.IsFinite(quadSize.x) || !float.IsFinite(quadSize.y) || !float.IsFinite(quadSize.z) ||
                quadSize.x <= 1e-4f || quadSize.y <= 1e-4f || quadSize.z <= 1e-4f)
                return false;
            int rot = ((rotationAngle % 360) + 360) % 360;
            bool quarterTurn = rot == 90 || rot == 270;
            int w = quarterTurn ? srcH : srcW;
            int h = quarterTurn ? srcW : srcH;
            lens = new XRCameraIntrinsics(
                new Vector2(w * quadSize.z / quadSize.x, h * quadSize.z / quadSize.y),
                new Vector2(w * .5f, h * .5f),
                new Vector2Int(w, h));
            map = ImageMap.Crop(0, 0, 1, 1, rot, false, quadSize.x / quadSize.y, swapLabels);
            return map.Valid;
        }

        void TickRgb()
        {
            if (Error != null || Time.unscaledTimeAsDouble < nextImage || !headFallback) return;
            var tex = rgbSource();
            if (!tex || !tex.isPlaying || !tex.didUpdateThisFrame || tex.width < 64 || tex.height < 64) return;

            // A render tick without an exposure must not spend the next camera slot.
            nextImage = Time.unscaledTimeAsDouble + .040;
            var size = previewSize != null ? previewSize() : Vector3.zero;
            if (!TryBuildRgbProjection(tex.width, tex.height, tex.videoRotationAngle, size, SwapLabels, out var lens, out var map))
                return;

            long stampMs = NowMs();
            var frameView = new View(stampMs, new Pose(headFallback.position, headFallback.rotation),
                lens, Vector2.right, Vector2.down);
            bool mirrored = tex.videoVerticallyMirrored;
            int srcW = tex.width;
            int srcH = tex.height;
            int divisor = Mathf.Max(1, Mathf.CeilToInt(srcW / 640f));
            int outW = Mathf.Max(16, srcW / divisor);
            int outH = Mathf.Max(16, srcH / divisor);
            int pixelCount = srcW * srcH;
            if (rgbPixels == null || rgbPixels.Length != pixelCount)
                rgbPixels = new Color32[pixelCount];
            tex.GetPixels32(rgbPixels);

            int byteCount = outW * outH * 4;
            if (!rgbBuffer.IsCreated || rgbBuffer.Length != byteCount)
            {
                if (rgbBuffer.IsCreated) rgbBuffer.Dispose();
                rgbBuffer = new NativeArray<byte>(byteCount, Allocator.Persistent);
            }

            int dst = 0;
            for (int y = 0; y < outH; y++)
            {
                int sy = mirrored ? y * divisor : (srcH - 1 - y * divisor);
                int rowOffset = Mathf.Clamp(sy, 0, srcH - 1) * srcW;
                for (int x = 0; x < outW; x++)
                {
                    var c = rgbPixels[rowOffset + x * divisor];
                    rgbBuffer[dst++] = c.r;
                    rgbBuffer[dst++] = c.g;
                    rgbBuffer[dst++] = c.b;
                    rgbBuffer[dst++] = 255;
                }
            }

            views[count++ % views.Length] = frameView;
            if (bridge.Offer(stampMs, rgbBuffer, outW, outH, map))
                Offered++;
        }

        public void TrackLesson(LessonGate lesson) => bridge.TrackLesson(lesson);

        public void Dispose()
        {
            if (closed) return;
            closed = true;
            if (feed != null) feed.frameReceived -= OnCameraFrame;
            if (converting) capture.Dispose();
            converting = false;
            if (rgbBuffer.IsCreated) rgbBuffer.Dispose();
            bridge.Dispose();
        }
    }
}

