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
    internal interface IExposureAuthority
    {
        bool TryGetFramePose(long exposureNs, out FramePose frame);
        bool IsFramePoseCurrent(FramePose frame);
    }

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
        readonly (View view, FramePose frame)[] views = new (View, FramePose)[16];
        readonly IExposureAuthority source;
        FramePose previous, displayed;
        readonly bool rgb;
        long rgbDelivered;
        bool FreshRgb(long t) => t>0 && NowMs()-t is >=0 and <180;
        public bool ViewCurrent => !closed && !GeometryChanged && (rgb ? FreshRgb(rgbDelivered) :
            displayed.MainVerified && source.IsFramePoseCurrent(displayed));
        internal int ArFrames, CpuImages, PoseRejected, ClockRejected;
        long pendingNs, pendingStamp;
        int rawWidth, rawHeight;
        XRCpuImage.AsyncConversion capture;
        Vector2Int pendingSize;
        int count;
        long lastCameraNs;
        double nextImage;
        Vector2 imageX, imageY;
        bool converting, closed, hasAxes, suspended;
        long resumeAfterMs = -1;
        long conversionStarted, axesAt, lastOffered = -1;
        public bool GeometryChanged { get; private set; }
        public string Stage { get; private set; } = "Chưa có ma trận AR";
        public bool WorkerStalled => bridge.Busy && bridge.BusyMs >= 2000;
        public long Replaced => bridge.Replaced;
        public int CpuMisses { get; private set; }
        public int Repeated { get; private set; }
        public int Expired { get; private set; }
        public bool Uses(Camera shared) => shared && camera == shared && (rgb || (feed && feed.isActiveAndEnabled));

        public long Delivered => bridge.Delivered;
        public long Stale => bridge.Stale;
        public Exception Error => bridge.Error;
        public Task Work => bridge.Work;
        public int HandsSeen => ViewCurrent ? bridge.HandsSeen : 0;
        public int VisibleHands => (TrySeenAim(Side.Left, out _, out _) ? 1 : 0) +
                                   (TrySeenAim(Side.Right, out _, out _) ? 1 : 0);
        public bool BothSeen => HandsSeen == 2;
        public bool HasCapture => !closed && bridge.HasCapture;
        // Read-only aim for the current authoritative exposure, not a gesture.
        public bool TrySeenAim(Side hand, out V uv, out long stamp)
        {
            uv=default; stamp=-1;
            return ViewCurrent && bridge.TrySeenAim(hand,out uv,out stamp);
        }
        public double DetectorMs => bridge.DetectorMs;
        public double FirstMs => bridge.FirstMs;
        public double SecondMs => bridge.SecondMs;
        public float FirstConfidence => bridge.FirstConfidence;
        public float SecondConfidence => bridge.SecondConfidence;
        public int DetectedHands => bridge.DetectedHands;
        public int PeakRawHands => bridge.PeakRawHands;

        static long NowNs() => NativeImu.Supported ? NativeImu.NowNs() : CameraClock.SystemNowNs();
        public static long NowMs() => NowNs() / 1_000_000;

        public H09Capture(Camera camera, IPlus host, Action<View> onInferenceFrame, bool swapLabels, bool compute, bool rgbFallback=false)
        {
            rgb=rgbFallback;
            source = host as IExposureAuthority ?? throw new InvalidOperationException("H09 thiếu hợp đồng FramePose");
            this.camera = camera ? camera : throw new ArgumentNullException(nameof(camera));
            feed = camera.GetComponent<ARCameraManager>();
            if (!rgb && !feed) throw new InvalidOperationException("Shared ARCameraManager missing");
            var palms = Resources.Load<ModelAsset>("I10Hands/hand_detector");
            var landmarks = Resources.Load<ModelAsset>("I10Hands/hand_landmarks_detector");
            if (!palms || !landmarks) throw new InvalidOperationException("I10 model imports missing");
            Session = Guid.NewGuid().ToString("N");
            bridge = new I10FrameBridge(Session, host, palms, landmarks, NowMs,
                compute ? BackendType.GPUCompute : BackendType.CPU);
            bridge.ExposureValid = t =>
            {
                if (!closed && !GeometryChanged && TryView(t, out var result) &&
                    (rgb ? FreshRgb(t) : source.IsFramePoseCurrent(result.frame))) return true;
                PoseRejected++;
                Stage = "Pose hết hạn khi suy luận";
                return false;
            };
            bridge.BeforeSubmit = t =>
            {
                if (!TryView(t, out var result)) throw new InvalidOperationException("H09 thiếu mẫu pose");
                displayed = result.frame;
                if(rgb)rgbDelivered=t;
                onInferenceFrame(result.view);
            };
            SwapLabels = swapLabels;
            if(!rgb)feed.frameReceived += OnCameraFrame;
        }

        public string Session { get; }
        public bool SwapLabels { get; }
        public int Offered { get; private set; }
        public int ConversionsFailed { get; private set; }

        bool TryView(long stamp, out (View view, FramePose frame) value)
        {
            for (int i = 0; i < Math.Min(count, views.Length); i++)
            {
                value = views[(count - 1 - i) % views.Length];
                if (value.view.TimestampMs == stamp) return true;
            }
            value = default;
            return false;
        }

        // Core exposes the full CPU rect. Fail closed on a future crop contract instead
        // of silently interpreting coordinates from a different part of the image.
        bool Match(out FramePose sample, out Vector2 x, out Vector2 y)
        {
            x = y = default;
            if (!source.TryGetFramePose(pendingNs, out sample) || sample.ExposureNs <= 0 ||
                Math.Abs(sample.ExposureNs - pendingNs) > 2 || !sample.MainVerified ||
                sample.Sequence <= 0 || sample.ClockDomain is not (ExposureClock.CameraSensor or ExposureClock.ArFrame) ||
                !source.IsFramePoseCurrent(sample)) return false;
            if (previous.MainVerified)
            {
                if (previous.SessionId != sample.SessionId || previous.TrackingGeneration != sample.TrackingGeneration ||
                    previous.AnchorGeneration != sample.AnchorGeneration || previous.Rotation != sample.Rotation ||
                    previous.ClockDomain != sample.ClockDomain)
                {
                    GeometryChanged = true;
                    return false;
                }
                if (sample.Sequence < previous.Sequence || sample.ExposureNs <= previous.ExposureNs) return false;
            }
            if (!sample.Crop.Equals(new Rect(0, 0, 1, 1)) || !ValidLens(sample.Intrinsics, rawWidth, rawHeight)) return false;
            var matrix = sample.DisplayMatrix;
            float determinant = matrix.m00 * matrix.m11 - matrix.m10 * matrix.m01;
            if (!float.IsFinite(determinant) || Mathf.Abs(determinant) < .0001f) return false;
            HandGeometry.ImageAxesOnScreen(matrix, out x, out y);
            return hasAxes && imageX == x && imageY == y && Vector2.Dot(x, y) == 0;
        }

        void OnCameraFrame(ARCameraFrameEventArgs frame)
        {
            if (closed) return;
            ArFrames++;
            if (!frame.displayMatrix.HasValue) { hasAxes = false; return; }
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
                long stamp = pendingStamp;
                if (stamp <= lastOffered || now < stamp || now - stamp >= 180)
                {
                    Expired++;
                    Stage = "Ảnh CPU đã cũ";
                    return;
                }
                if (!Match(out var sample, out var x, out var y))
                {
                    PoseRejected++;
                    Stage = "Thiếu FramePose cùng thời điểm hoặc sai phiên/hiệu chuẩn";
                    return;
                }
                var pendingMap = UprightMap(x, y, rawWidth, rawHeight, SwapLabels);
                if (!bridge.Offer(stamp, capture.GetData<byte>(), pendingSize.x, pendingSize.y, pendingMap))
                {
                    Stage = "Khung CPU bị từ chối";
                    return;
                }
                previous = sample;
                views[count++ % views.Length] = (new View(stamp, sample.WorldPose, sample.Intrinsics, x, y), sample);
                lastOffered = stamp;
                Offered++;
                Stage = "Đang nhận diện";
            }
            finally { converting = false; capture.Dispose(); }
        }

        // RGB delivery has no spatial FramePose or anchor authority.
        public void TickRgb(Texture2D frame,long stamp,Pose head,Vector3 size)
        {
            if(closed || !rgb)return;
            bridge.Tick();
            if(closed || Error!=null || !frame || stamp<=lastOffered || !FreshRgb(stamp))return;
            if(!TryBuildRgbProjection(frame.width,frame.height,0,size,SwapLabels,out var lens,out var map))return;
            if(!bridge.Offer(stamp,frame.GetRawTextureData<byte>(),frame.width,frame.height,map))return;
            views[count++ % views.Length]=(new View(stamp,head,lens,Vector2.right,Vector2.down),default);
            lastOffered=stamp;Offered++;Stage="RGB · Đang nhận diện";
        }

        // Soft tracking loss: cancel gestures and pending images, keep the model workers alive.
        public void Suspend()
        {
            if (closed || suspended) return;
            suspended = true;
            if (converting) { converting=false; capture.Dispose(); }
            displayed=default; rgbDelivered=0; count=0;
            bridge.Suspend();
        }

        public void Tick()
        {
            if (closed || GeometryChanged) return;
            if (suspended)
            {
                // A buffered CPU image can be young and have a valid pose, yet have
                // been exposed while input was suspended. Retain the worker, not that image.
                resumeAfterMs = NowMs();
                suspended = false;
            }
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
                CpuImages++;
                if (!(image.timestamp > 0 && image.timestamp < long.MaxValue / 1e9))
                { ClockRejected++; Stage = "Timestamp CPU không hợp lệ"; return; }
                long timestamp = checked((long)Math.Round(image.timestamp * 1e9));
                if (timestamp <= lastCameraNs) { Repeated++; Stage = "Ảnh CPU lặp"; return; }
                if (image.width < 64 || image.height < 64) { Stage = "Ảnh CPU quá nhỏ"; return; }
                long now = NowNs();
                if (!clock.TryToTrackerClock(timestamp, now, CameraClock.SystemNowNs(), out var captureNs))
                { ClockRejected++; Stage = "Lệch đồng hồ camera"; return; }
                if (captureNs > now || now - captureNs > 140_000_000L)
                { Expired++; Stage = "Timestamp CPU ngoài hạn"; return; }
                lastCameraNs = timestamp;
                if (captureNs / 1_000_000 <= resumeAfterMs)
                { Expired++; Stage = "Ảnh có trước lúc khôi phục tracking"; return; }
                nextImage = Time.unscaledTimeAsDouble + .040;
                int divisor = Mathf.Max(1, Mathf.CeilToInt(Mathf.Max(image.width, image.height) / 640f));
                pendingSize = new Vector2Int(image.width / divisor, image.height / divisor);
                pendingNs = timestamp;
                pendingStamp = captureNs / 1_000_000;
                rawWidth = image.width;
                rawHeight = image.height;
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

