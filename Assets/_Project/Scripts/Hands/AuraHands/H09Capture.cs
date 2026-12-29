using System;
using System.Threading.Tasks;
using AuraHands;
using CardboardXR.Stereo;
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

            // The recognizer operates in upright display UV. Undo only the signed axis
            // permutation before projecting through this exposure's raw CPU intrinsics.
            public Ray Ray(V uv)
            {
                float x = uv.X - .5f, y = .5f - uv.Y;
                var raw = new V(.5f + imageX.x * x + imageX.y * y, .5f + imageY.x * x + imageY.y * y);
                return Projection.RayFromUv(raw, Intrinsics.resolution, Intrinsics.focalLength,
                    Intrinsics.principalPoint, imageX, imageY, Pose.position, Pose.rotation);
            }
        }

        readonly Camera camera;
        readonly ARCameraManager feed;
        readonly I10FrameBridge bridge;
        readonly CameraClock clock = new CameraClock("[I10 Hands]", "the IMU clock");
        readonly View[] views = new View[16];
        XRCpuImage.AsyncConversion capture;
        ImageMap pendingMap;
        View pendingView;
        Vector2Int pendingSize;
        int count;
        long lastCameraNs;
        double nextImage;
        Vector2 imageX, imageY;
        bool converting, closed, hasAxes;
        long conversionStarted, axesAt, lastOffered = -1;
        public bool GeometryChanged { get; private set; }
        public string Stage { get; private set; } = "Chưa có ma trận AR";
        public bool WorkerStalled => bridge.Busy && bridge.BusyMs >= 2000;
        public long Replaced => bridge.Replaced;
        public int CpuMisses { get; private set; }
        public int Repeated { get; private set; }
        public int Expired { get; private set; }
        public bool Uses(Camera shared) => shared && camera == shared && feed && feed.isActiveAndEnabled;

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

        public string Session { get; }
        public bool SwapLabels { get; }
        public int Offered { get; private set; }
        public int ConversionsFailed { get; private set; }

        void OnCameraFrame(ARCameraFrameEventArgs frame)
        {
            if (closed || !frame.displayMatrix.HasValue) return;
            var display = frame.displayMatrix.Value;
            float determinant = display.m00 * display.m11 - display.m10 * display.m01;
            if (!float.IsFinite(determinant) || Mathf.Abs(determinant) < .0001f)
            {
                GeometryChanged |= hasAxes;
                hasAxes = false;
                return;
            }
            HandGeometry.ImageAxesOnScreen(display, out var x, out var y);
            if (hasAxes && (x != imageX || y != imageY)) GeometryChanged = true;
            imageX = x;
            imageY = y;
            hasAxes = Vector2.Dot(x, y) == 0;
            axesAt = NowMs();
        }

        // Same full sensor rectangle as Grap's widened display. A raw quarter-turn
        // exchanges width and height, including for the gesture distance filters.
        internal static ImageMap UprightMap(Vector2 x, Vector2 y, int w, int h, bool swap)
        {
            return new ImageMap {
                a = x.x, b = y.x, c = (.5f - .5f * (x.x + y.x)),
                d = -x.y, e = -y.y, f = (.5f + .5f * (x.y + y.y)),
                aspect = x.x == 0 ? (float)h / w : (float)w / h, swapLabels = swap
            };
        }

        void FinishConversion()
        {
            var status = capture.status;
            long now = NowMs();
            if (status == XRCpuImage.AsyncConversionStatus.Processing && now - conversionStarted < 180) return;
            try
            {
                if (status != XRCpuImage.AsyncConversionStatus.Ready)
                {
                    ConversionsFailed++;
                    Stage = status == XRCpuImage.AsyncConversionStatus.Processing ? "Quá hạn đổi ảnh CPU" : "Lỗi đổi ảnh CPU";
                    return;
                }
                long stamp = pendingView.TimestampMs;
                if (stamp <= lastOffered || now < stamp || now - stamp >= 180)
                {
                    Expired++;
                    Stage = "Ảnh CPU đã cũ";
                    return;
                }
                if (!bridge.Offer(stamp, capture.GetData<byte>(), pendingSize.x, pendingSize.y, pendingMap))
                {
                    Stage = "Khung CPU bị từ chối";
                    return;
                }
                views[count++ % views.Length] = pendingView;
                lastOffered = stamp;
                Offered++;
                Stage = "Đang nhận diện";
            }
            finally { converting = false; capture.Dispose(); }
        }

        public void Tick()
        {
            if (closed || GeometryChanged) return;
            if (converting) FinishConversion();
            // Even without a CPU image the pipeline clock must expire old holds.
            bridge.Tick();
            if (closed || converting || Error != null || Time.unscaledTimeAsDouble < nextImage) return;
            if (!feed || !feed.isActiveAndEnabled) { Stage = "Nguồn AR tắt"; return; }
            if (!hasAxes || NowMs() - axesAt >= 1000) { Stage = "Thiếu ma trận AR"; return; }
            if (!feed.TryAcquireLatestCpuImage(out var image))
            {
                CpuMisses++;
                Stage = "AR chưa trả ảnh CPU";
                return;
            }
            using (image)
            {
                long timestamp = (long)Math.Round(image.timestamp * 1e9);
                if (timestamp <= lastCameraNs) { Repeated++; Stage = "Ảnh CPU lặp"; return; }
                if (!feed.TryGetIntrinsics(out var lens) || !ValidLens(lens, image.width, image.height))
                { Stage = "Thiếu nội tại ảnh CPU"; return; }
                long now = NowNs();
                if (!clock.TryToTrackerClock(timestamp, now, CameraClock.SystemNowNs(), out var captureNs))
                { Stage = "Lệch đồng hồ camera"; return; }
                if (captureNs > now || now - captureNs > 140_000_000L)
                { Expired++; Stage = "Timestamp CPU ngoài hạn"; return; }
                lastCameraNs = timestamp;
                nextImage = Time.unscaledTimeAsDouble + .040;
                int divisor = Mathf.Max(1, Mathf.CeilToInt(Mathf.Max(image.width, image.height) / 640f));
                pendingSize = new Vector2Int(image.width / divisor, image.height / divisor);
                pendingMap = UprightMap(imageX, imageY, image.width, image.height, SwapLabels);
                pendingView = new View(captureNs / 1_000_000,
                    new Pose(camera.transform.position, camera.transform.rotation), lens, imageX, imageY);
                capture = image.ConvertAsync(new XRCpuImage.ConversionParams
                {
                    inputRect = new RectInt(0, 0, image.width, image.height),
                    outputDimensions = pendingSize,
                    outputFormat = TextureFormat.RGBA32,
                    transformation = XRCpuImage.Transformation.None
                });
                conversionStarted = NowMs();
                converting = true;
                if (Offered == 0) Stage = "Đang đổi ảnh CPU";
            }
        }

        static bool ValidLens(XRCameraIntrinsics lens, int width, int height) =>
            width >= 64 && height >= 64 && lens.resolution.x > 0 && lens.resolution.y > 0 &&
            float.IsFinite(lens.focalLength.x) && float.IsFinite(lens.focalLength.y) &&
            lens.focalLength.x > 0 && lens.focalLength.y > 0 &&
            lens.principalPoint.x >= 0 && lens.principalPoint.x < lens.resolution.x &&
            lens.principalPoint.y >= 0 && lens.principalPoint.y < lens.resolution.y &&
            Math.Abs((double)width * lens.resolution.y / (height * (double)lens.resolution.x) - 1) <= .01;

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

        public void TrackLesson(LessonGate lesson) => bridge.TrackLesson(lesson);

        public void Dispose()
        {
            if (closed) return;
            closed = true;
            if (feed != null) feed.frameReceived -= OnCameraFrame;
            if (converting) capture.Dispose();
            converting = false;
            bridge.Dispose();
        }
    }
}

