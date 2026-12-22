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

            public Ray Ray(V uv)
                => Projection.RayFromUv(uv, Intrinsics.resolution, Intrinsics.focalLength,
                    Intrinsics.principalPoint, imageX, imageY, Pose.position, Pose.rotation);
        }

        readonly Camera camera;
        readonly ARCameraManager feed;
        readonly I10FrameBridge bridge;
        readonly CameraClock clock = new CameraClock("[I10 Hands]", "the IMU clock");
        readonly View[] views = new View[16];
        XRCpuImage.AsyncConversion capture;
        View pendingView;
        Vector2Int pendingSize;
        int count;
        long lastCameraNs;
        double nextImage;
        Vector2 imageX, imageY;
        bool converting, closed, hasAxes;

        public long Delivered => bridge.Delivered;
        public long Stale => bridge.Stale;
        public Exception Error => bridge.Error;
        public Task Work => bridge.Work;
        public int HandsSeen => bridge.HandsSeen;
        public bool BothSeen => HandsSeen == 2;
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
            bridge.Tick();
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

        public void TrackLesson(LessonGate lesson) => bridge.TrackLesson(lesson);

        public void Dispose()
        {
            if (closed) return;
            closed = true;
            feed.frameReceived -= OnCameraFrame;
            if (converting) capture.Dispose();
            converting = false;
            bridge.Dispose();
        }
    }
}

