using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using AuraHands;
using CardboardXR.Hands;
using CardboardXR.Interaction;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using V = System.Numerics.Vector2;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("CardboardXR.Demos.Paint")]
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("CardboardXR.Demos.Rush")]
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("CardboardXR.Demos.Chemistry")]
namespace CardboardXR.Demos
{
    // Implemented by MR01. The host assembly must not depend on Gemini.
    public interface IWindowCornerInput
    {
        string CornerId { get; }
        string ParentWindowId { get; }
        GameObject WindowRoot { get; }
        bool IsEligibleForTwoHandResize { get; }
        bool ApplyResize(Intent intent);
        void CancelResize();
    }

    public interface IHandDocumentSurface
    {
        long SurfaceRevision { get; }
        bool TapAt(Ray ray, long revision);
    }

    public interface IWindowContentInput
    {
        bool CanNavigate { get; }
        bool IsNavigationSurface(GameObject graphic);
        bool Navigate(Gesture gesture, float value);
    }

    public sealed class I10HandHost : MonoBehaviour, IPlus, ICapturedHit, INavigationHit, IHandDiagnostics, IGripAuthority, ISpatialPicker, IExposureAuthority
    {
        sealed class Target
        {
            public GameObject Object;
            public I10HandTarget Model;
            public Selectable Button;
            public ScreenHoldTarget Part;
            public Hit Hit;
            public IWindowCornerInput Corner;
            public bool WindowRoot;
            public string NavigationId;
            public ScrollRect Scroll;
            public IWindowContentInput Content;
            public long Revision;
        }

        sealed class Capture
        {
            public Target Target;
            public Plane Plane;
            public Vector3 StartPosition, StartPoint, StartScale;
            public Quaternion StartRotation, ViewRotation;
            public float DepthOffset;
            public long LastMotion = -1;
            public Transform ObjectToMove;
            public Rigidbody Body;
            public Vector3 ObservedPosition;
            public Quaternion ObservedRotation;
            public Vector3? NextPosition;
            public Quaternion? NextRotation;

            public void ClearPendingMotion()
            {
                NextPosition = null;
                NextRotation = null;
            }
        }

        readonly Dictionary<string, Target> targets = new();
        readonly Dictionary<Side, Capture> capture = new();
        readonly Dictionary<Side, Capture> releaseCandidates = new();
        readonly GameObject[] markers = new GameObject[2];

        CoreServices core;
        HandCounters counters;
        bool labMode;
        I13BottleGrip pouring, leftTilt, rightTilt;
        Func<Side, bool, bool> palmMenu;
        Side menuHand;

        public void BindPalmMenu(Func<Side, bool, bool> show)
        {
            ClosePalmMenu();
            palmMenu = show;
        }

        void ClosePalmMenu()
        {
            if (menuHand == Side.Unknown) return;
            palmMenu?.Invoke(menuHand, false);
            menuHand = Side.Unknown;
        }

        bool ApplyPalmMenu(Intent gesture, bool authorized)
        {
            if (gesture.hand is not (Side.Left or Side.Right)) return false;
            if (menuHand == gesture.hand &&
                (!authorized || gesture.phase is Phase.End or Phase.Cancel))
            {
                ClosePalmMenu();
                return true;
            }
            if (!authorized || gesture.phase != Phase.Begin || menuHand != Side.Unknown ||
                capture.Count != 0 || palmMenu == null || !palmMenu(gesture.hand, true)) return false;
            menuHand = gesture.hand;
            return true;
        }
        public void BindCounters(HandCounters value) => counters = value;
        long Total(HandCount id) => counters == null ? 0 : counters[id];

        public void SetLabMode(bool value)
        {
            if (labMode == value) return;
            StopPour();
            labMode = value;
        }

        void StopPour()
        {
            if (pouring != null) pouring.SetFlow(0f);
            pouring = leftTilt = rightTilt = null;
        }

        void SetTilt(Side hand, I13BottleGrip bottle)
        {
            if (hand == Side.Left) leftTilt = bottle;
            if (hand == Side.Right) rightTilt = bottle;
        }

        // A tilted bottle may remain over the cup after the hand has disappeared.
        // Renew permission from this frame only, even when the pose stays unchanged.
        internal bool HasPourIntent(I13BottleGrip bottle) =>
            labMode && CanApplyWorldInput && !headMoving && bottle != null && bottle.Open &&
            (pouring != null ? bottle == pouring : bottle == leftTilt || bottle == rightTilt);
        public bool CanPour(I13BottleGrip bottle) => HasPourIntent(bottle) && bottle.NearReceiver();

        int lessonStep;
        LessonGate lesson;
        I10HandTarget lessonModel;
        ScreenHoldTarget lessonPart;
        Transform lessonDrop;
        string lessonTarget, lessonRequest;
        public bool LessonComplete => lesson?.Complete == true;

        public void BeginPractice(int step, I10HandTarget model, ScreenHoldTarget part, Transform drop)
        {
            lessonStep = step;
            lessonModel = model;
            lessonPart = part;
            lessonDrop = drop;
            StartLessonGate();
        }

        public void EndPractice()
        {
            ClosePracticeRegion();
            lessonStep = 0;
            lesson = null;
            lessonModel = null;
            lessonPart = null;
            lessonDrop = null;
        }

        void StartLessonGate()
        {
            lesson = null;
            if (stream == null || lessonStep == 0 || !lessonModel || !lessonPart) return;
            var actions = ModelActions(VirtualModel(lessonModel), lessonModel.ReleaseBody);
            var parent = Cache(lessonModel.gameObject, null, lessonModel, null, actions);
            var part = Cache(lessonPart.gameObject, null, lessonModel, lessonPart, actions | Ability.Part);
            lessonTarget = lessonStep == 8 || lessonStep == 10 || lessonStep == 12 ? parent.Id : part.Id;
            bool targeted = lessonStep >= 3 && lessonStep <= 8 || lessonStep == 10 || lessonStep == 12;
            lessonRequest = lessonStep == 10 ? Guid.NewGuid().ToString("N") : null;
            lesson = new LessonGate(stream.Session);
            lesson.Start(lessonStep, lastIntent, targeted ? lessonTarget : null, lessonRequest);
        }

        public void ConfirmPracticeAlignment()
        {
            if (stream != null) lesson?.Aligned(stream.Session);
        }

        public void ConfirmPracticeRotation()
        {
            if (BindAuraPracticeRotation(out _, out var rotate, requireVisibleHands: false)) rotate();
        }

        internal bool BindAuraPracticeRotation(out Func<bool> stillValid, out Func<bool> rotate, bool requireVisibleHands = true)
        {
            var owner = lessonModel;
            var parent = owner ? owner.transform.parent : null;
            var observed = lesson;
            var session = stream;
            var request = lessonRequest;
            var target = lessonTarget;
            int visibleHands = AuraHandsSeen;
            bool Valid()
            {
                long age = hasView ? H09Capture.NowMs() - view.TimestampMs : -1;
                return this && session != null && stream == session && !paused && core && WorldInputAvailable &&
                    lessonStep == 10 && observed != null && observed == lesson && !observed.Complete && !observed.Skipped &&
                    request != null && request == lessonRequest && target == lessonTarget &&
                    owner && owner == lessonModel && owner.transform.parent == parent && Alive(target) &&
                    !AuraObjectBusy && (!requireVisibleHands ||
                        (visibleHands > 0 && visibleHands == AuraHandsSeen && age >= 0 && age <= 500));
            }
            stillValid = Valid;
            rotate = () =>
            {
                if (!Valid()) return false;
                return TryRunAuraMutation(() =>
                {
                    owner.transform.Rotate(Vector3.up, 45f, Space.Self);
                    observed.AckRotate(session.Session, request, target, true);
                    return observed.Complete;
                });
            };
            return Valid();
        }
        readonly I10CaptureGate gate = new();
        H09Capture stream;
        Task ending;
        H09Capture.View view;
        bool depthReady, headMoving;
        string sceneScope;
        bool hasView, failed, paused, tryCompute;
        double retryAfter, drainSince;
        int faults;
        public bool Enabled { get; private set; } = true;
        bool HandsOwnInteraction => leases.Count != 0 || capture.Count != 0 || stream?.HasCapture == true || pouring != null;
        internal bool AuraObjectBusy => HandsOwnInteraction || gate.AuraOwnsInput;
        internal bool TryRunAuraMutation(Func<bool> action) => gate.RunAura(
            !paused && core && core.Demos && core.Demos.AuraReady,
            HandsOwnInteraction || (core && core.HandRig && core.HandRig.ReadIsPerformed()), action);
        internal string AuraHandSession => stream != null ? sceneScope : null;
        internal int AuraHandsSeen => stream != null && hasView && H09Capture.NowMs() - view.TimestampMs <= 500
            ? stream.HandsSeen : 0;
        public bool IsHandBusy => AuraObjectBusy;

        // Captures survive brief occlusion for identity. Only an observed motion in
        // this exposure can drive a tool. A different hand or AURA is insufficient.
        public bool Owns(Transform item, bool requireLiveMotion = false)
        {
            if (!item || (requireLiveMotion && !CanApplyWorldInput)) return false;
            foreach (var held in capture.Values)
                if (held.ObjectToMove && (held.ObjectToMove == item || held.ObjectToMove.IsChildOf(item)) &&
                    (!requireLiveMotion || (held.LastMotion == view.TimestampMs && Alive(held.Target.Hit.Id))))
                    return true;
            return false;
        }

        // A live lease may have no movement on a pending release sample. The tool
        // can freeze in that case, but a replacement hand must never inherit it.
        internal bool TryToolGrip(Transform tool, out GripRequest lease, out bool moving)
        {
            lease = default;
            moving = false;
            if (!tool || !CanApplyWorldInput) return false;
            foreach (var pair in capture)
            {
                var held = pair.Value;
                if (held.ObjectToMove != tool || !leases.TryGetValue(pair.Key, out var candidate) ||
                    candidate.Target != held.Target.Hit.Id || !((IGripAuthority)this).Current(candidate)) continue;
                lease = candidate;
                moving = held.LastMotion == view.TimestampMs;
                return true;
            }
            return false;
        }

        public void RevokeLabInput()
        {
            // A new anchor can arrive before the next inference. Revoke the session now.
            if (stream != null) Stop();
        }
        public bool SwappedLabels { get; private set; }
        public string Status { get; private set; } = "H09 · Khởi tạo 6DoF";
        float nextReport;
        long lastDelivered, countedDelivery, lastIntent;
        int noHands, oneHand, twoHands, uiHits, worldHits, accepted, refused;

        public void Bind(CoreServices services)
        {
            core = services;
            tryCompute = SystemInfo.supportsComputeShaders;
            // Claim the route before the first camera exposure. Returning it on
            // frame loss would let legacy PinchSensor open another camera.
            core.RouteToH09(true);
            core.Demos.Switching += OnRoomSwitching;
        }

        void OnRoomSwitching()
        {
            Stop();
            BrushSurface = null;
            EndPractice();
            SetLabMode(false);
        }

        public void Toggle()
        {
            Enabled = !Enabled;
            failed = false;
            if (!Enabled) Stop();
            Status = Enabled ? "H09 · Khởi tạo 6DoF" : "H09 tắt · Cảm ứng / C120";
        }

        public void RetryRecognition()
        {
            if (!core || !Enabled || !core.HandsRequested) return;
            failed = false;
            faults = 0;
            retryAfter = 0;
            Stop(); // drain the H09 worker, retain verified AR camera and anchors
        }

        public void SwapLabels()
        {
            SwappedLabels = !SwappedLabels;
            Stop();
        }

        void FixedUpdate()
        {
            bool worldInput = CanApplyWorldInput;
            foreach (var held in capture.Values)
            {
                CheckLastStep(held);
                ApplyPendingMotion(held, worldInput && Alive(held.Target.Hit.Id) &&
                    held.Target.Model && CanManipulate(held.Target.Model));
            }
        }

        static void ApplyPendingMotion(Capture held, bool authorized)
        {
            var position = held.NextPosition;
            var rotation = held.NextRotation;
            held.ClearPendingMotion();
            if (!authorized || !held.Body || !held.Body.isKinematic) return;
            if (position.HasValue) held.Body.MovePosition(position.Value);
            if (rotation.HasValue) held.Body.MoveRotation(rotation.Value);
        }

        bool CanApplyWorldInput => core && FreshView && !DirectInput && WorldInputAvailable;

        void ValidateWorldInput()
        {
            if (!CanApplyWorldInput)
            {
                foreach (var held in capture.Values) held.ClearPendingMotion();
                StopPour();
            }
            else if (pouring != null && (!pouring.Open || !pouring.NearReceiver()))
                StopPour();
        }

        // Compatibility predicate for callers. Live entry additionally requires
        // a verified main camera and a current positional fix in BlockReason.
        public static bool IsHandStreamEligible(bool enabled, bool failed, bool paused, bool handsRequested, bool hasRecentCamera)
            => enabled && !failed && !paused && handsRequested && hasRecentCamera;

        public string FrameSummary => stream==null?"off":
            $"{stream.Offered}/{stream.Delivered}/miss{stream.CpuMisses} visible{stream.VisibleHands}/seen{stream.HandsSeen}/raw{stream.DetectedHands} stale{stream.Stale} poseRej{stream.PoseRejected} clk{stream.ClockRejected} low{Total(HandCount.LowScore)} bad{Total(HandCount.InvalidPoints)} age{(hasView?H09Capture.NowMs()-view.TimestampMs:-1)}ms det{stream.DetectorMs:F0} lm{stream.FirstMs:F0}/{stream.SecondMs:F0} {(tryCompute?"GPU":"CPU")}";
        int cameraGeneration;
        string physicalLens;
        bool SameCameraSession => I10CaptureGate.SameSession(cameraGeneration, physicalLens,
            core.CameraMode.CameraSessionGeneration, core.CameraMode.CaptureKey);

        string BlockReason()
        {
            if (!Enabled) return "H09 tắt · Cảm ứng / C120";
            if (paused) return "H09 · Ứng dụng tạm dừng";
            if (!core || !core.Rig || !core.Fusion || !core.Passthrough || !core.CameraMode ||
                !core.Gaze || !core.PinchInput || !core.HandTracker) return "H09 · Thiếu Core";
            if (!core.Demos || !core.Demos.AuraReady) return "H09 · Đang chuyển phòng";
            if (stream != null && !SameCameraSession) return "H09 · Phiên camera đã đổi";
            if(core.CameraMode.RgbActive)
            {
                if(!core.Fusion.IsThreeDofFallback || !core.CameraMode.HasRecentRgbFrame || !core.CameraSessionActive)
                    return "H09 · Chờ RGB";
                if(!core.HandsRequested || DirectInput)return "H09 · Tạm dừng";
                return null;
            }
            return I10CaptureGate.Block(core.State.SixDof, core.CameraSessionActive, core.HandsRequested,
                core.CameraMode.ArMainVerified && !string.IsNullOrEmpty(core.CameraMode.CaptureKey), core.CameraMode.MainFrameReady,
                core.Fusion.HandPoseReady, core.Passthrough.SharedCamera, DirectInput);
        }

        bool softSuspended;
        bool CanKeepArWorker => stream != null && core && core.Rig && core.Fusion &&
            core.Gaze && core.Passthrough && core.CameraMode && !core.CameraMode.RgbActive &&
            Enabled && !paused && core.CameraPermissionGranted && core.State.SixDof &&
            core.CameraSessionActive && core.HandsRequested && !DirectInput &&
            core.Demos && core.Demos.AuraReady && SameCameraSession &&
            !stream.GeometryChanged && stream.Uses(core.Passthrough.SharedCamera) &&
            stream.Error == null && !stream.WorkerStalled;

        void Update()
        {
            DrawMarks(false);
            var reason = core && !core.CameraPermissionGranted ? "H09 · Thiếu quyền camera" : BlockReason();
            if (reason != null)
            {
                if (stream != null)
                {
                    if (core && core.CameraMode && CanKeepArWorker)
                    {
                        if (!softSuspended)
                        {
                            softSuspended=true;
                            stream.Suspend();
                            hasView=false;
                            StopPour();
                            CancelWindowResize();
                            ClosePalmMenu();
                            ClosePracticeRegion();
                            restoreWindow=null;
                            RestoreAllBodies();
                            if (leases.Count!=0) { leases.Clear(); AuraOwnershipGeneration++; }
                            capture.Clear(); releaseCandidates.Clear();
                            Array.Clear(hoverTargets, 0, hoverTargets.Length);
                            Array.Clear(pointers, 0, pointers.Length);
                            HideFocus();
                            Array.Clear(markerPresent,0,markerPresent.Length);
                            DrawMarks(false);
                        }
                    }
                    else Stop();
                }
                Status = reason;
                return;
            }
            softSuspended=false;
            ValidateWorldInput();
            if (ending != null)
            {
                if (!ending.IsCompleted)
                {
                    Status = Time.unscaledTimeAsDouble - drainSince >= 2
                        ? "H09 · Worker cũ chưa dừng" : "H09 · Đang đóng phiên cũ";
                    return;
                }
                ending = null;
            }
            if (failed && Time.unscaledTimeAsDouble < retryAfter) return;
            failed = false;
            if (stream != null && (stream.GeometryChanged || !stream.Uses(core.Passthrough.SharedCamera)))
            {
                Stop();
                Status = "H09 · Đổi hướng hoặc nguồn AR";
                return;
            }
            try
            {
                if (stream == null)
                {
                    core.RouteToH09(true);
                    if (!gate.MayStart(ending, core.HandTracker.HasPendingInference, core.PinchInput.HasPendingInference))
                    {
                        Status = "H09 · Đang dừng bộ nhận diện cũ";
                        return;
                    }
                    sceneScope = Guid.NewGuid().ToString("N");
                    cameraGeneration = core.CameraMode.CameraSessionGeneration;
                    physicalLens = core.CameraMode.CaptureKey;
                    stream = new H09Capture(core.Passthrough.SharedCamera, this, Frame, SwappedLabels, tryCompute,core.CameraMode.RgbActive);
                    lastDelivered = countedDelivery = lastIntent = 0;
                    noHands = oneHand = twoHands = uiHits = worldHits = accepted = refused = 0;
                    StartLessonGate();
                    Debug.Log("[I10 Hands] "+(core.CameraMode.RgbActive?"Camera2 3DoF":"Shared AR 6DoF")+", backend=" + (tryCompute ? "GPUCompute" : "CPU"));
                }

                // A synchronous UI callback can switch rooms or disable H09 inside Tick.
                var ticking = stream;
                var cam=core.CameraMode;
                if(cam.RgbActive)ticking.TickRgb(cam.SharedRgb,cam.RgbStampMs,cam.RgbPose,cam.PreviewSize);
                else ticking.Tick();
                if (stream != ticking) return;
                ticking.TrackLesson(lesson);
                if (stream.Error != null) throw stream.Error;
                if (stream.WorkerStalled)
                {
                    // Dispose revokes submissions immediately. Keep the drain barrier
                    // until outstanding inference actually releases its native buffers.
                    tryCompute = false;
                    Stop();
                    Status = "H09 · Suy luận quá hạn";
                    return;
                }
                if (stream.Delivered != countedDelivery)
                {
                    countedDelivery = stream.Delivered;
                    faults = 0;
                    if (stream.HandsSeen == 2) twoHands++;
                    else if (stream.HandsSeen == 1) oneHand++;
                    else noHands++;
                }
                Status = !FreshView ? "H09 · " + stream.Stage : stream.VisibleHands switch
                {
                    2 => "H09 · Hai tay",
                    1 => "H09 · Một tay",
                    _ => "H09 · Đưa tay vào khung"
                };
                if (!FreshView || DirectInput)
                {
                    CancelWindowResize();
                    ClosePalmMenu();
                    ClosePracticeRegion();
                    restoreWindow = null;
                }
                if (restoreWindow != null) Status += " · Xoay hai lòng bàn tay ngược chiều để đặt lại";
                RefreshSeenMarkers();
                if (Time.unscaledTime >= nextReport)
                {
                    nextReport = Time.unscaledTime + 2;
                    Debug.Log($"[I10 Hands] ar={stream.ArFrames}, cpu={stream.CpuImages}, poseRejected={stream.PoseRejected}, clockRejected={stream.ClockRejected}, cpuMiss={stream.CpuMisses}, duplicate={stream.Repeated}, expired={stream.Expired}, replaced={stream.Replaced}, offered={stream.Offered}, delivered={stream.Delivered}, delta={stream.Delivered-lastDelivered}, stale={stream.Stale}, convertFail={stream.ConversionsFailed}, visible={stream.VisibleHands}, seen={stream.HandsSeen}, candidates={stream.DetectedHands}, rawPeak={stream.PeakRawHands}, " +
                              $"confidence={stream.FirstConfidence:F2}/{stream.SecondConfidence:F2}, detect={stream.DetectorMs:F0}ms, landmarks={stream.FirstMs:F0}/{stream.SecondMs:F0}ms, " +
                              $"rays={rayCount}, rejectedLease={leaseRejects}, motionRequests={poseWrites}, bodyChanges={bodyChanges}, samples0/1/2={noHands}/{oneHand}/{twoHands}, ui/world={uiHits}/{worldHits}, intents={lastIntent}, accepted/refused={accepted}/{refused}, " +
                              $"landmarkRuns={Total(HandCount.LandmarkRuns)}, observations={Total(HandCount.Observations)}, tracked={Total(HandCount.SeenLeft)}/{Total(HandCount.SeenRight)}, sent={Total(HandCount.Sent)}, miss={Total(HandCount.MissTarget)}, pump={Total(HandCount.Pump)}, started={Total(HandCount.Started)}, lowScore={Total(HandCount.LowScore)}, invalidPoints={Total(HandCount.InvalidPoints)}");
                    lastDelivered = stream.Delivered;
                }
            }
            catch (Exception ex)
            {
                if (tryCompute)
                {
                    tryCompute = false;
                    Debug.LogWarning("[I10 Hands] GPU unavailable; draining and retrying CPU: " + ex.GetType().Name);
                    Stop();
                    return;
                }
                failed = true;
                faults = Math.Min(5, faults + 1);
                retryAfter = Time.unscaledTimeAsDouble + faults;
                Debug.LogWarning("[I10 Hands] Retry after " + ex.GetType().Name);
                Stop();
                Status = "H09 · Lỗi CPU, đang thử lại";
            }
        }

        void Frame(H09Capture.View frame)
        {
            // A new exposure requires an explicit renewal from each hand.
            StopPour();
            // The incoming frame can update either hand or report it missing.
            foreach (var held in capture.Values) held.ClearPendingMotion();
            releaseCandidates.Clear();
            long delta = frame.TimestampMs - view.TimestampMs;
            depthReady = hasView && delta > 0 && delta <= 160;
            headMoving = depthReady && (Quaternion.Angle(view.Pose.rotation, frame.Pose.rotation) > 60f * delta * .001f ||
                Vector3.Distance(view.Pose.position, frame.Pose.position) > .35f * delta * .001f);
            view = frame;
            hasView = true;
            if (targets.Count > 256)
            {
                // Scene IDs remain stable for live targets. Only remove destroyed entries.
                var expired = new List<string>();
                foreach (var item in targets) if (!item.Value.Object || (item.Key.StartsWith("navigation:", StringComparison.Ordinal) && !Alive(item.Key))) expired.Add(item.Key);
                foreach (var id in expired) targets.Remove(id);
            }
        }

        IWindowCornerInput resizing;
        string restoreWindow;
        bool IExposureAuthority.TryGetFramePose(long exposureNs, out CardboardXR.Stereo.FramePose sample)
        {
            sample = default;
            return core && core.TryGetFramePose(exposureNs, out sample);
        }

        bool IExposureAuthority.IsFramePoseCurrent(CardboardXR.Stereo.FramePose sample) =>
            core && core.IsFramePoseCurrent(sample);

        bool FreshView => hasView && stream != null && stream.ViewCurrent && H09Capture.NowMs() - view.TimestampMs is >= 0 and < 180;
        static bool VirtualModel(I10HandTarget t) => t && t.AllowDepthMotion &&
            !t.WindowHandle && !t.ReleaseBody && t.Bottle == null && !t.GetComponentInParent<Rigidbody>();
        bool DirectInput => core.Gaze.DirectInputActive;

        bool WorldInputAvailable => stream != null &&
            !stream.GeometryChanged && BlockReason() == null && stream.Uses(core.Passthrough.SharedCamera);

        internal static bool AllowWorldInput(bool rgbFallback, bool anchored) => anchored && !rgbFallback;
        bool HasRay(V uv, out Ray ray)
        {
            ray = default;
            if (!WorldInputAvailable || !FreshView || uv.X < 0 || uv.X > 1 || uv.Y < 0 || uv.Y > 1 || DirectInput) return false;
            ray = view.Ray(uv);
            return true;
        }

        internal static Predicate<Transform> IsModal;
        float uiDistance, worldDistance;
        bool priorityModal;
        int rayCount, poseWrites, leaseRejects;
        internal int AuraOwnershipGeneration { get; private set; }
        readonly Dictionary<Side, GripRequest> leases = new();

        GripRequest IGripAuthority.Acquire(GripRequest request)
        {
            if (!TryLease(request)) { leaseRejects++; return default; }
            leases.Add(request.Hand, request);
            AuraOwnershipGeneration++;
            return request;
        }

        bool TryLease(GripRequest r)
        {
            if (stream == null || stream.Session != r.Session || r.Exposure != view.TimestampMs ||
                !CanApplyWorldInput || gate.AuraOwnsInput || !Alive(r.Target) ||
                capture.ContainsKey(Side.Both) || capture.ContainsKey(r.Hand) ||
                leases.ContainsKey(r.Hand) || r.Hand is not (Side.Left or Side.Right)) return false;
            var target = targets[r.Target];
            if (target.Model && !target.Model.SelectOnly && !CanManipulate(target.Model)) return false;
            foreach (var other in leases.Values)
            {
                if (!targets.TryGetValue(other.Target, out var t)) return false;
                bool same = r.Target == other.Target;
                if (!same && target.Model && t.Model) same = AffectedTransform(t) == AffectedTransform(target);
                if (same && (r.Fist || other.Fist || !target.Hit.Has(Ability.Transform) ||
                    !t.Hit.Has(Ability.Transform) || Loose(target.Hit) || Loose(t.Hit))) return false;
            }
            return true;
        }

        bool IGripAuthority.Current(GripRequest r) => stream != null && r.Session == stream.Session &&
            leases.TryGetValue(r.Hand, out var live) && live.Matches(r) && !gate.AuraOwnsInput &&
            CanApplyWorldInput && Alive(r.Target);

        void IGripAuthority.Revoke(GripRequest r)
        {
            if (!leases.TryGetValue(r.Hand, out var live) || !live.Matches(r)) return;
            SetTilt(r.Hand, null);
            if (pouring != null) StopPour();
            leases.Remove(r.Hand);
            AuraOwnershipGeneration++;
        }

        internal I10HandTarget BrushSurface;
        internal bool ActivityReady => CanApplyWorldInput && !gate.AuraOwnsInput && menuHand == Side.Unknown;
        readonly (H09Capture source, long stamp, Ray ray, bool clear)[] pointers = new (H09Capture, long, Ray, bool)[2];

        internal bool TryActivityRay(Side side, out Ray ray)
        {
            var point = pointers[side == Side.Left ? 0 : 1];
            ray = point.ray;
            return point.clear && point.source == stream && point.stamp == view.TimestampMs && ActivityReady;
        }

        internal bool TryBrush(I10HandTarget surface, out Ray ray, out long stroke)
        {
            ray = default;
            stroke = 0;
            if (!surface || surface != BrushSurface || !ActivityReady) return false;
            foreach (var pair in leases)
            {
                if (!targets.TryGetValue(pair.Value.Target, out var target) || target.Model != surface) continue;
                if (!TryActivityRay(pair.Key, out ray)) return false;
                stroke = pair.Value.Generation;
                return true;
            }
            return TryActivityRay(Side.Right, out ray) || TryActivityRay(Side.Left, out ray);
        }

        Hit ISpatialPicker.Pick(Side side, V uv, out bool ui)
        {
            rayCount++;
            var panel = UI(side, uv);
            var world = World(side, uv);
            ui = panel.Exists && I10CaptureGate.PanelWins(uiDistance, worldDistance, priorityModal);
            bool free = !ui && !world.Exists && worldDistance > .9f;
            pointers[side == Side.Left ? 0 : 1] = (stream, view.TimestampMs, view.Ray(uv), free);
            if (free && BrushSurface && BrushSurface.isActiveAndEnabled)
                return Cache(BrushSurface.gameObject, null, BrushSurface, null, Ability.Move);
            return ui ? panel : world;
        }

        public Hit UI(Side hand, V uv)
        {
            uiDistance = float.PositiveInfinity;
            priorityModal = false;
            if (!HasRay(uv, out var ray)) return default;
            IWindowCornerInput corner = null;
            Selectable best = null;
            I10HandTarget window = null;
            Component navigation = null;
            var reach = 12f;
            foreach (var canvas in GazeCanvas.Active)
            {
                if (!canvas.Raycast(ray, 12f, out var graphic, out float d)) continue;
                bool modal = IsModal?.Invoke(graphic.transform) == true;
                if (priorityModal && !modal || priorityModal == modal && d > reach) continue;
                var grip = graphic.GetComponentInParent<IWindowCornerInput>();
                if (grip != null && grip.IsEligibleForTwoHandResize && grip.WindowRoot)
                {
                    corner = grip;
                    priorityModal = modal;
                    uiDistance = reach = d;
                    continue;
                }
                var scroll = graphic.GetComponentInParent<ScrollRect>();
                var content = graphic.GetComponentInParent<IWindowContentInput>();
                RectTransform viewport = scroll && scroll.viewport ? scroll.viewport : scroll?.transform as RectTransform;
                // An embedded PDF/Web surface owns its page events, not the shell's scroll view.
                Component surface = content != null && content.IsNavigationSurface(graphic.gameObject)
                    ? content as Component : scroll && scroll.isActiveAndEnabled && scroll.content && viewport &&
                    viewport.rect.Contains(viewport.InverseTransformPoint(ray.GetPoint(d))) ? scroll : null;
                var target = graphic.GetComponentInParent<Selectable>();
                if (target && target.isActiveAndEnabled && target.IsInteractable() &&
                    (target is Slider || ExecuteEvents.GetEventHandler<IPointerClickHandler>(target.gameObject)))
                {
                    best = target;
                    window = null;
                }
                else
                {
                    var handle = graphic.GetComponentInParent<MrWindowDrag>();
                    window = handle && handle.isActiveAndEnabled && handle.HandTarget &&
                        handle.HandTarget.isActiveAndEnabled ? handle.HandTarget : null;
                    if (!window && !surface) continue;
                    best = null;
                }
                navigation = surface;
                corner = null;
                priorityModal = modal;
                uiDistance = reach = d;
            }
            if (corner != null)
            {
                var hit = new Hit { Id = corner.CornerId, Parent = corner.ParentWindowId, Can = Ability.Corner };
                if (!hit.Exists || string.IsNullOrEmpty(hit.Parent)) return default;
                if (!targets.TryGetValue(hit.Id, out var bound) || !ReferenceEquals(bound.Corner, corner))
                {
                    targets[hit.Parent] = new Target { Object = corner.WindowRoot, WindowRoot = true, Corner = corner };
                    targets[hit.Id] = new Target { Object = ((Component)corner).gameObject, Corner = corner, Hit = hit };
                }
                uiHits++;
                return hit;
            }
            if (!best && !window && !navigation) return default;
            uiHits++;
            var navigationHit = navigation ? CacheNavigation(navigation) : default;
            if (best)
            {
                var actions = best is Slider ? Ability.Select | Ability.Move : Ability.Select;
                var hit = Cache(best.gameObject, best, null, null, actions);
                if (hit.Exists) targets[hit.Id].NavigationId = navigationHit.Id;
                return hit;
            }
            if (navigation is IHandDocumentSurface) return navigationHit;
            return window ? Cache(window.gameObject, null, window, null, Ability.Move | Ability.Transform)
                : navigationHit;
        }

        Hit CacheNavigation(Component surface)
        {
            long revision = surface is IHandDocumentSurface doc ? doc.SurfaceRevision : 0;
            string id = "navigation:" + surface.GetEntityId() + ":" + revision;
            if (targets.TryGetValue(id, out var current) && current.Object == surface.gameObject)
                return current.Hit;
            var hit = new Hit { Id = id, Can = Ability.Navigate };
            if (revision > 0) hit.Can |= Ability.Select;
            targets[id] = new Target { Object = surface.gameObject, Hit = hit, NavigationId = id,
                Revision = revision, Scroll = surface as ScrollRect, Content = surface as IWindowContentInput };
            return hit;
        }

        public string NavigationTarget(Hit hit) =>
            hit.Exists && targets.TryGetValue(hit.Id, out var target) && Alive(target.NavigationId)
                ? target.NavigationId : null;

        // The target may move or become occluded during the double-tap wait.
        // Use the current exposure and the same depth comparison as the original pick.
        bool FrontPanel(Intent gesture, out Ray ray)
        {
            ray = default;
            if (gesture.hand is not (Side.Left or Side.Right) || !HasRay(gesture.uv, out ray) ||
                UI(gesture.hand, gesture.uv).Id != gesture.targetId) return false;
            World(gesture.hand, gesture.uv);
            return I10CaptureGate.PanelWins(uiDistance, worldDistance, priorityModal);
        }

        internal static bool SliderFraction(float coordinate, float start, float extent, bool reverse, out float value)
        {
            value = 0;
            if (!float.IsFinite(coordinate) || !float.IsFinite(start) || !float.IsFinite(extent) || extent <= 0)
                return false;
            var fraction = Math.Clamp((coordinate - start) / extent, 0f, 1f);
            value = reverse ? 1f - fraction : fraction;
            return true;
        }

        static bool WriteSlider(Slider slider, Ray ray)
        {
            if (!slider || !slider.isActiveAndEnabled || !slider.IsInteractable()) return false;
            var track = slider.handleRect ? slider.handleRect.parent as RectTransform :
                slider.fillRect ? slider.fillRect.parent as RectTransform : slider.transform as RectTransform;
            if (!track || !new Plane(track.forward, track.position).Raycast(ray, out float distance) ||
                !(distance > 0 && distance <= 12f)) return false;
            var point = track.InverseTransformPoint(ray.GetPoint(distance));
            var rect = track.rect;
            bool vertical = slider.direction is Slider.Direction.BottomToTop or Slider.Direction.TopToBottom;
            bool reverse = slider.direction is Slider.Direction.RightToLeft or Slider.Direction.TopToBottom;
            if (!SliderFraction(vertical ? point.y : point.x, vertical ? rect.yMin : rect.xMin,
                vertical ? rect.height : rect.width, reverse, out var value)) return false;
            slider.normalizedValue = value; // preserve authored range, wholeNumbers and onValueChanged
            return true;
        }

        bool ApplyNavigation(Intent gesture)
        {
            if (gesture.phase != Phase.End || gesture.hand is not (Side.Left or Side.Right) ||
                !float.IsFinite(gesture.value) || gesture.value == 0f ||
                !Alive(gesture.targetId) || !targets[gesture.targetId].Hit.Has(Ability.Navigate)) return false;
            var target = targets[gesture.targetId];
            if (target.Content != null) return target.Content.Navigate(gesture.kind, gesture.value);
            var scroll = target.Scroll;
            if (!scroll || !EventSystem.current) return false;
            float magnitude = Mathf.Clamp(Mathf.Abs(gesture.value) * 8f, 1f, 3f);
            var value = Mathf.Sign(gesture.value) * magnitude;
            if (gesture.kind == Gesture.Scroll && scroll.vertical)
                scroll.OnScroll(new PointerEventData(EventSystem.current) { scrollDelta = Vector2.down * value });
            else if (gesture.kind == Gesture.Page && scroll.horizontal)
                scroll.OnScroll(new PointerEventData(EventSystem.current) { scrollDelta = Vector2.right * value });
            else return false;
            return true;
        }

        internal static Ability ModelActions(bool virtualModel, bool releaseBody) =>
            Ability.Select | Ability.Move | Ability.Rotate | Ability.Transform |
            (virtualModel ? Ability.Depth | Ability.Near : releaseBody ? Ability.Near : 0);

        // Reach applies to the ray hit on a scene object. Monocular landmarks do not measure hand depth.
        internal static Hit LimitFistReach(Hit hit, float distance)
        {
            if (!(distance > 0f && distance <= 4f)) hit.Can &= ~Ability.Near;
            return hit;
        }

        readonly RaycastHit[] hits = new RaycastHit[48];
        RaycastHit[] denseHits;

        public Hit World(Side hand, V uv)
        {
            worldDistance = float.PositiveInfinity;
            if (!HasRay(uv, out var ray)) return default;
            var buffer = hits;
            var count = Physics.RaycastNonAlloc(ray, buffer, 8f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            // Retry crowded anatomy rays without assuming which triangles Unity kept.
            if (count == buffer.Length)
            {
                buffer = denseHits ??= new RaycastHit[256];
                count = Physics.RaycastNonAlloc(ray, buffer, 8f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                if (count == buffer.Length) { worldDistance = 0; return default; }
            }
            var nearest = float.PositiveInfinity;
            I10HandTarget owner = null;
            ScreenHoldTarget part = null;
            for (int i = 0; i < count; i++)
            {
                var h = buffer[i];
                if (h.distance >= nearest) continue;
                var target = h.collider.GetComponentInParent<I10HandTarget>();
                if (h.collider.GetComponentInParent<IWindowCornerInput>() != null) continue;
                if (!target || !target.WindowHandle) worldDistance = Mathf.Min(worldDistance, h.distance);
                if (!target || !target.isActiveAndEnabled || !target.SpatiallyReady ||
                    !ReferenceEquals(target.WindowHandle, null)) continue;
                owner = target;
                nearest = h.distance;
                part = h.collider.GetComponentInParent<ScreenHoldTarget>();
            }
            if (!owner || nearest > worldDistance + .0001f) return default;
            worldHits++;
            if (owner.SelectOnly)
                return Cache(owner.gameObject, null, owner, owner.GetComponent<ScreenHoldTarget>(), Ability.Select);
            var modelActions = ModelActions(VirtualModel(owner), owner.ReleaseBody);
            if (owner.LabDepth) modelActions |= Ability.Depth | Ability.Near;
            if (labMode && owner.Bottle != null)
            {
                const Ability labActions = Ability.Select | Ability.Move | Ability.Rotate;
                var bodyActions = owner.ReleaseBody ? labActions | Ability.Near : labActions;
                if (owner.LabDepth) bodyActions |= Ability.Depth;
                var body = Cache(owner.gameObject, null, owner, null, bodyActions);
                return part && part.transform == owner.Bottle.Lid
                    ? Cache(part.gameObject, null, owner, part, labActions | Ability.Tool)
                    : LimitFistReach(body, nearest);
            }
            // Some tools carry their equip action on the same object as I10HandTarget.
            var rootHold = owner.GetComponent<ScreenHoldTarget>();
            var hit = Cache(owner.gameObject, null, owner, rootHold, modelActions);
            if (!part || part == rootHold) return LimitFistReach(hit, nearest);
            var partActions = modelActions | Ability.Part;
            if (owner.SetLayersSeparated != null && part.BeginHold != null)
                partActions |= Ability.Details;
            return LimitFistReach(Cache(part.gameObject, null, owner, part, partActions), nearest);
        }

        Hit Cache(GameObject target, Selectable button, I10HandTarget model, ScreenHoldTarget part, Ability abilities)
        {
            string id = target.GetEntityId().ToString();
            if (targets.TryGetValue(id, out var current) && current.Object == target)
            {
                // Never redirect an existing ID to a different owner during a capture.
                if (!ReferenceEquals(current.Model, model) || !ReferenceEquals(current.Part, part) ||
                    !ReferenceEquals(current.Button, button)) return default;
                return current.Hit;
            }
            var hit = new Hit { Id = id, Parent = model ? model.gameObject.GetEntityId().ToString() : id, Can = abilities };
            if (part && model && model.SetLayersSeparated != null)
                hit.Socket = hit.Parent;
            targets[id] = new Target { Object = target, Button = button, Model = model, Part = part, Hit = hit };
            return hit;
        }

        public bool Alive(string id)
        {
            if (id == null || !targets.TryGetValue(id, out var t) || !t.Object || !t.Object.activeInHierarchy)
                return false;
            if ((t.WindowRoot || t.Corner != null || !ReferenceEquals(t.Button, null) ||
                t.Hit.Has(Ability.Navigate) || (t.Model && t.Model.WindowHandle)) &&
                !GazeCanvas.BlocksRaycasts(t.Object.transform)) return false;
            if (t.WindowRoot)
                return t.Corner is Component grip && grip && t.Corner.IsEligibleForTwoHandResize &&
                    t.Corner.WindowRoot == t.Object;
            if (t.Hit.Has(Ability.Navigate))
                return t.Scroll && t.Scroll.isActiveAndEnabled && t.Scroll.content ||
                    t.Content is Behaviour behaviour && behaviour && t.Content.CanNavigate &&
                    (t.Content is not IHandDocumentSurface doc || doc.SurfaceRevision == t.Revision);
            if (t.Corner != null) return (t.Corner as Component) && t.Corner.IsEligibleForTwoHandResize &&
                t.Corner.CornerId == id && t.Corner.ParentWindowId == t.Hit.Parent;
            // Unity's destroyed component compares equal to null. A destroyed
            // binding must never turn into an optional, absent binding.
            if (!ReferenceEquals(t.Button, null))
                return t.Button && t.Button.isActiveAndEnabled && t.Button.IsInteractable();
            if (!t.Model || !t.Model.isActiveAndEnabled || !t.Model.SpatiallyReady) return false;
            if (ReferenceEquals(t.Part, null)) return t.Model.gameObject == t.Object;
            if (!t.Part || !t.Part.isActiveAndEnabled ||
                t.Part.GetComponentInParent<I10HandTarget>() != t.Model) return false;
            if (t.Hit.Parent == id) return t.Model.gameObject == t.Object;
            return targets.TryGetValue(t.Hit.Parent, out var parent) &&
                parent.Model == t.Model && parent.Object == t.Model.gameObject && parent.Object.activeInHierarchy;
        }

        public Context Permissions(Hit left, Hit right)
        {
            if (!WorldInputAvailable || !FreshView) return new Context { Suspended = true };
            bool resizePair = left.Has(Ability.Corner) && right.Has(Ability.Corner) &&
                left.Id != right.Id && left.Parent == right.Parent &&
                Alive(left.Parent) && Alive(left.Id) && Alive(right.Id);
            if (resizePair || restoreWindow != null && TryGetRestoreHandle(restoreWindow, out _))
            {
                if (labMode) StopPour();
                string windowId = restoreWindow ?? left.Parent;
                return new Context { Mode = Mode.Window, Scope = windowId, HeadMoving = headMoving,
                    Compatible = TryGetRestoreHandle(windowId, out _), Suspended = DirectInput || !FreshView,
                    AllowPair = true };
            }
            bool windowPair = left.Id == right.Id && left.Has(Ability.Transform) &&
                right.Has(Ability.Transform) && Alive(left.Id) &&
                targets[left.Id].Model && targets[left.Id].Model.WindowHandle &&
                targets[left.Id].Model.WindowHandle.isActiveAndEnabled;
            bool regionPractice = lessonStep == 12 && lesson != null;
            var context = new Context
            {
                Mode = windowPair ? Mode.Tilt : regionPractice ? Mode.Region : Mode.Normal,
                Compatible = windowPair,
                AllowMenu = palmMenu != null && capture.Count == 0,
                HeadMoving = headMoving,
                DepthReliable = depthReady,
                AllowPair = true,
                Suspended = DirectInput || !FreshView,
                Cancel = false,
                Scope = windowPair ? left.Id : regionPractice ? lessonTarget : sceneScope
            };
            if (!labMode)
            {
                if (Loose(left) || Loose(right)) context.AllowPair = false;
                if (context.Mode == Mode.Normal && context.AllowPair && AnatomyPair(left, right, out var anatomy))
                {
                    context.Mode = Mode.Parts;
                    context.Compatible = true;
                    context.SocketAligned = anatomy.LayersSeparated();
                }
                return context;
            }
            if (windowPair || left.Id == right.Id && left.Has(Ability.Transform) &&
                right.Has(Ability.Transform) && Alive(left.Id))
            {
                StopPour();
                return context;
            }
            context.Mode = Mode.Lab;
            context.Scope = null;
            context.AllowPair = false;
            var body = left.Has(Ability.Tool) ? right : left;
            var cap = left.Has(Ability.Tool) ? left : right;
            if (body.Exists && cap.Has(Ability.Tool) && cap.Parent == body.Id &&
                targets.TryGetValue(body.Id, out var target) && target.Model && target.Model.Bottle != null &&
                Alive(cap.Id))
            {
                var bottle = target.Model.Bottle;
                context.Scope = body.Id;
                context.AllowPair = WorldInputAvailable && !DirectInput;
                context.Compatible = true;
                context.Confirm = bottle.Open;
                context.SocketAligned = bottle.NearReceiver();
                if (!context.SocketAligned && pouring == bottle) StopPour();
            }
            else StopPour();
            return context;
        }

        bool Loose(Hit hit) => hit.Has(Ability.Part) && hit.Id != null &&
            targets.TryGetValue(hit.Id, out var t) && t.Model && t.Part &&
            t.Model.IsLoosePart?.Invoke(t.Part.transform) == true;

        bool AnatomyPair(Hit first, Hit second, out I10HandTarget anatomy)
        {
            anatomy = null;
            if (!first.Has(Ability.Part) || !second.Has(Ability.Part) || first.Id == second.Id ||
                string.IsNullOrEmpty(first.Socket) || first.Socket != second.Socket ||
                first.Parent != second.Parent || !Alive(first.Parent) || !Alive(first.Id) || !Alive(second.Id))
                return false;
            var target = targets[first.Id];
            if (!target.Part || !target.Model || target.Model != targets[second.Id].Model ||
                !targets[second.Id].Part || target.Model.SetLayersSeparated == null)
                return false;
            if (target.Model.IsLoosePart?.Invoke(target.Part.transform) == true ||
                target.Model.IsLoosePart?.Invoke(targets[second.Id].Part.transform) == true) return false;
            anatomy = target.Model;
            return true;
        }

        public bool TryGetCaptured(Side hand, string targetId, out Hit current)
        {
            current = default;
            if (!FreshView || !Alive(targetId) || DirectInput) return false;
            var found = targets[targetId];
            if (BrushSurface && found.Model == BrushSurface && !TryActivityRay(hand, out _)) return false;
            if (found.Model && !found.Model.SelectOnly && !CanManipulate(found.Model)) return false;
            current = found.Hit;
            return true;
        }

        bool CanManipulate(I10HandTarget target)
        {
            if(core.CameraMode.RgbActive && !target.WindowHandle && !VirtualModel(target) &&
                !(target.LabDepth && target.LocalLabPermission?.Invoke() == true))return false;
            if (!target.SpatiallyReady || target.SelectOnly) return false;
            var handle = target.WindowHandle;
            if (!WorldInputAvailable) return false;
            if (ReferenceEquals(handle, null)) return true;
            return handle && handle.isActiveAndEnabled;
        }

        public void Send(Intent gesture)
        {
            if (stream == null || gate.AuraOwnsInput || gesture.session != stream.Session || gesture.seq <= lastIntent)
                return;
            lastIntent = gesture.seq;
            bool uiAuthorized = FreshView && gesture.timestampMs == view.TimestampMs && WorldInputAvailable;
            if (gesture.kind == Gesture.Point) { if (uiAuthorized || gesture.phase == Phase.Cancel) Mark(gesture); return; }
            if (gesture.kind == Gesture.Resize)
            {
                if (!uiAuthorized || gesture.phase == Phase.Cancel ||
                    !Alive(gesture.targetId) || !Alive(gesture.secondTargetId))
                {
                    CancelWindowResize();
                    return;
                }
                var grip = targets[gesture.targetId].Corner;
                if (grip != null && grip.ApplyResize(gesture))
                {
                    resizing = gesture.phase == Phase.End ? null : grip;
                    accepted++;
                }
                else refused++;
                return;
            }
            if (gesture.kind == Gesture.Restore)
            {
                ApplyWindowRestore(gesture, uiAuthorized);
                return;
            }
            bool authorized = uiAuthorized;
            if (gesture.phase == Phase.Cancel) lesson?.Observe(gesture);
            if (gesture.kind == Gesture.Experiment)
            {
                ApplyExperiment(gesture, authorized);
                return;
            }
            if (gesture.kind == Gesture.PalmMenu)
            {
                if (ApplyPalmMenu(gesture, uiAuthorized))
                {
                    if (gesture.phase == Phase.Begin) accepted++;
                    if (uiAuthorized) lesson?.Observe(gesture);
                }
                return;
            }
            if (gesture.kind == Gesture.FrameRegion)
            {
                if (ApplyPracticeRegion(gesture, authorized))
                {
                    accepted++;
                    lesson?.Observe(gesture);
                }
                return;
            }
            if (gesture.kind == Gesture.Hover)
            {
                if (ApplyHover(gesture, uiAuthorized)) lesson?.Observe(gesture);
                return;
            }
            bool captureGesture = gesture.kind == Gesture.Drag || gesture.kind == Gesture.Grab ||
                gesture.kind == Gesture.Transform;
            if (captureGesture && (gesture.phase == Phase.End || gesture.phase == Phase.Cancel) &&
                capture.TryGetValue(gesture.hand, out var endingCapture) &&
                endingCapture.Target.Hit.Id == gesture.targetId)
            {
                capture.Remove(gesture.hand);
                AuraOwnershipGeneration++;
                releaseCandidates.Remove(gesture.hand);
                if (authorized && gesture.phase == Phase.End &&
                    endingCapture.Target.Model && (endingCapture.Target.Model.OnHandRelease != null ||
                    (endingCapture.Body && endingCapture.Target.Model.ReleaseBody == endingCapture.Body)))
                    releaseCandidates[gesture.hand] = endingCapture;
            }
            if (gesture.phase == Phase.Cancel || gesture.phase == Phase.End &&
                (captureGesture || gesture.kind == Gesture.Release || gesture.kind == Gesture.Drop))
            {
                if (gesture.kind == Gesture.Release || gesture.kind == Gesture.Drop)
                {
                    if (gesture.phase == Phase.End && Alive(gesture.targetId) &&
                        authorized)
                    {
                        ReleaseToPhysics(gesture);
                        lesson?.Observe(gesture);
                        if (lessonStep == 6 && lessonModel && lessonDrop &&
                            Vector3.Distance(lessonModel.transform.position, lessonDrop.position) <= .11f)
                            lesson?.Placed(stream.Session, gesture.targetId);
                    }
                    Debug.Log("[I10 Hands] Release");
                }
                return;
            }
            if (!uiAuthorized || !Alive(gesture.targetId))
            {
                if (gesture.kind == Gesture.Tap || gesture.kind == Gesture.Grab || gesture.kind == Gesture.Drag ||
                    gesture.kind == Gesture.Transform) refused++;
                return;
            }
            if (gesture.kind == Gesture.Page || gesture.kind == Gesture.Scroll)
            {
                if (ApplyNavigation(gesture)) accepted++;
                return;
            }
            var target = targets[gesture.targetId];
            if (target.Button is Slider slider)
            {
                bool click = gesture.kind == Gesture.Tap && gesture.phase == Phase.End;
                bool drag = gesture.kind == Gesture.Drag && gesture.phase == Phase.Update && !gesture.rebase &&
                    leases.TryGetValue(gesture.hand, out var lease) && lease.Target == gesture.targetId &&
                    ((IGripAuthority)this).Current(lease);
                if ((click || drag) && FrontPanel(gesture, out var sliderRay) && WriteSlider(slider, sliderRay))
                    accepted++;
                return;
            }
            if (BrushSurface && target.Model == BrushSurface) return; // Paint consumes the lease and ray directly.
            if (gesture.kind == Gesture.Separate || gesture.kind == Gesture.Assemble)
            {
                if (authorized && gesture.mode == Mode.Parts && gesture.phase == Phase.End && gesture.hand == Side.Both &&
                    Alive(gesture.secondTargetId) &&
                    AnatomyPair(target.Hit, targets[gesture.secondTargetId].Hit, out var anatomy))
                    anatomy.SetLayersSeparated(gesture.kind == Gesture.Separate);
                return;
            }
            if (authorized && labMode && gesture.kind == Gesture.Twist && target.Model && target.Model.Bottle != null &&
                !target.Part && gesture.mode == Mode.Lab)
            {
                // Paired cap/body gestures suspend single-hand captures. Only the
                // experiment state machine may authorize a pour in that mode.
                if (!capture.TryGetValue(gesture.hand, out var grip))
                    target.Model.Bottle.Tilt(target.Model.transform, gesture, view.Pose.rotation);
                else if (grip.Target == target && gesture.phase is Phase.Begin or Phase.Update &&
                    leases.TryGetValue(gesture.hand, out var grant) && grant.Target == gesture.targetId &&
                    ((IGripAuthority)this).Current(grant))
                    SetTilt(gesture.hand, target.Model.Bottle);
            }
            if ((gesture.kind == Gesture.Tap || gesture.kind == Gesture.DoubleTap) && gesture.phase == Phase.End)
            {
                if (target.Content is IHandDocumentSurface doc)
                {
                    // Recheck the front-most graphic and the page at release.
                    if (gesture.kind == Gesture.Tap && FrontPanel(gesture, out var documentRay) &&
                        doc.SurfaceRevision == target.Revision && doc.TapAt(documentRay, target.Revision))
                        accepted++;
                    return;
                }
                // Only authored anatomy details receive double tap. Ordinary UI buttons retain single click.
                if (gesture.kind == Gesture.DoubleTap && !target.Hit.Has(Ability.Select | Ability.Details)) return;
                if (target.Button)
                {
                    if (EventSystem.current && FrontPanel(gesture, out _) && ExecuteEvents.ExecuteHierarchy(target.Object,
                        new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left },
                        ExecuteEvents.pointerClickHandler))
                    {
                        accepted++;
                        lesson?.Observe(gesture);
                        Debug.Log("[I10 Hands] Tap UI");
                    }
                    else refused++;
                }
                else
                {
                    if (!authorized ||
                        !target.Part || target.Part.BeginHold == null) { refused++; return; }
                    target.Part.BeginHold();
                    lesson?.Observe(gesture);
                    accepted++;
                    Debug.Log("[I10 Hands] Tap anatomy part");
                }
                return;
            }
            if (target.Model && CanManipulate(target.Model)) ApplyCapturedMotion(gesture, target);
        }

        void ApplyCapturedMotion(Intent gesture, Target target)
        {
            var model = AffectedTransform(target);
            if (gesture.phase == Phase.Begin && (gesture.kind == Gesture.Drag || gesture.kind == Gesture.Grab || gesture.kind == Gesture.Transform))
            {
                bool pair = gesture.kind == Gesture.Transform;
                if (pair ? gesture.hand != Side.Both : gesture.hand is not (Side.Left or Side.Right)) return;
                if (capture.ContainsKey(gesture.hand) || !pair && capture.ContainsKey(Side.Both)) return;
                // A shared capture may take over one root. It cannot clear either hand's unrelated object.
                foreach (var active in capture.Values)
                    if (pair ? active.ObjectToMove != model : active.ObjectToMove == model) return;
                if (pair)
                {
                    capture.Remove(Side.Left);
                    capture.Remove(Side.Right);
                }
                releaseCandidates.Remove(gesture.hand);
                if (target.Model.ReleaseBody && target.Model.ReleaseBody.transform == model)
                {
                    RememberBody(target.Model.ReleaseBody);
                    target.Model.ReleaseBody.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                    target.Model.ReleaseBody.isKinematic = true;
                }
                if (!capture.ContainsKey(gesture.hand)) AuraOwnershipGeneration++;
                capture[gesture.hand] = StartCapture(target, gesture.kind == Gesture.Transform ? (gesture.uv + gesture.otherUv) * .5f : gesture.uv);
                accepted++;
                lesson?.Observe(gesture);
                Debug.Log("[I10 Hands] Begin " + gesture.kind);
                return;
            }
            if (!capture.TryGetValue(gesture.hand, out var held) || held.Target != target ||
                held.ObjectToMove != model) return;

            if (depthReady && !headMoving && target.Hit.Has(Ability.Depth) && (VirtualModel(target.Model) || target.Model.LabDepth) &&
                VirtualDepthMotion.TryOffset(gesture, out var offset))
            {
                held.DepthOffset = offset;
                if (gesture.hand == Side.Both)
                {
                    var translated = held.StartPosition + held.ViewRotation * Vector3.forward * offset;
                    if (held.Body && held.Body.isKinematic) held.NextPosition = target.Model.AboveSupport(translated);
                    else model.position = translated;
                }
                accepted++;
                return;
            }

            if ((gesture.kind == Gesture.Drag || gesture.kind == Gesture.Grab || gesture.kind == Gesture.Transform) && gesture.phase == Phase.Update)
            {
                if (gesture.rebase)
                {
                    capture[gesture.hand] = StartCapture(target, gesture.kind == Gesture.Transform ? (gesture.uv + gesture.otherUv) * .5f : gesture.uv);
                    return;
                }
                var ray = view.Ray(gesture.kind == Gesture.Transform ? (gesture.uv + gesture.otherUv) * .5f : gesture.uv);
                if (held.Plane.Raycast(ray, out var d) && d > 0 && d < 8)
                {
                    var position = held.StartPosition + Vector3.ClampMagnitude(ray.GetPoint(d) - held.StartPoint, .65f)
                        + held.ViewRotation * Vector3.forward * held.DepthOffset;
                    held.LastMotion = view.TimestampMs;
                    if (held.Body && held.Body.isKinematic) held.NextPosition = target.Model.AboveSupport(position);
                    else model.position = position;
                    poseWrites++;
                    lesson?.Observe(gesture);
                    accepted++;
                }
            }
            else if (gesture.phase == Phase.Begin || gesture.phase == Phase.Update)
            {
                if (gesture.kind is Gesture.Twist or Gesture.Steer or Gesture.Tilt)
                {
                    var rotation = Projection.Rotation(gesture, held.ViewRotation, held.StartRotation);
                    if (held.Body && held.Body.isKinematic) held.NextRotation = rotation;
                    else model.rotation = rotation;
                    lesson?.Observe(gesture);
                    accepted++;
                }
                else if (gesture.kind == Gesture.Enlarge || gesture.kind == Gesture.Shrink)
                {
                    var windowHandle = target.Model.WindowHandle;
                    if (windowHandle)
                    {
                        var authoredScale = windowHandle.AuthoredScale;
                        if (Mathf.Abs(authoredScale.x) < 1e-6f) return;
                        float startRatio = held.StartScale.x / authoredScale.x;
                        model.localScale = authoredScale * Projection.Scale(gesture, startRatio, .55f, 1.8f);
                    }
                    else
                    {
                        var original = target.Model.InitialScale(model);
                        float ratio = held.StartScale.magnitude / Mathf.Max(.000001f, original.magnitude);
                        model.localScale = original * Projection.Scale(gesture, ratio, .55f, 1.8f);
                    }
                    lesson?.Observe(gesture);
                    accepted++;
                }
            }
        }

        // Keep the original state across single -> pair -> single transfers.
        // Cancellation restores the pre-grab pose for dynamic lab props too, never on normal release.
        readonly struct BodyState
        {
            readonly bool kinematic, gravity, labProp;
            readonly CollisionDetectionMode collision;
            readonly Vector3 localPosition, localScale;
            readonly Quaternion localRotation;
            readonly Transform parent;

            internal BodyState(Rigidbody body, bool labProp = false)
            {
                this.labProp = labProp;
                kinematic = body.isKinematic;
                gravity = body.useGravity;
                collision = body.collisionDetectionMode;
                parent = body.transform.parent;
                localPosition = body.transform.localPosition;
                localRotation = body.transform.localRotation;
                localScale = body.transform.localScale;
            }
            internal void Restore(Rigidbody body, bool cancelled)
            {
                if (!body) return;
                if (cancelled && (kinematic || labProp) && body.transform.parent == parent)
                {
                    body.transform.SetLocalPositionAndRotation(localPosition, localRotation);
                    body.transform.localScale = localScale;
                    body.position = body.transform.position;
                    body.rotation = body.transform.rotation;
                }
                body.isKinematic = kinematic;
                body.useGravity = gravity;
                body.collisionDetectionMode = collision;
                if (!kinematic)
                {
                    body.linearVelocity = Vector3.zero;
                    body.angularVelocity = Vector3.zero;
                    body.WakeUp();
                }
            }
        }

        readonly Dictionary<Rigidbody, BodyState> borrowed = new();
        readonly List<Rigidbody> expiredBodies = new();

        int bodyChanges;
        void CheckLastStep(Capture held)
        {
            // Read the solver result before scheduling the next move. Never count a
            // MovePosition call itself as proof of displacement.
            var body = held.Body;
            if (!body || !body.isKinematic) return;
            if ((body.position - held.ObservedPosition).sqrMagnitude > 1e-8f ||
                Quaternion.Angle(body.rotation, held.ObservedRotation) > .05f) bodyChanges++;
            held.ObservedPosition = body.position;
            held.ObservedRotation = body.rotation;
        }

        void RememberBody(Rigidbody body)
        {
            if (!borrowed.ContainsKey(body)) borrowed.Add(body, new BodyState(body, labMode || (core && core.Demos && core.Demos.Current?.Id == "biology")));
        }

        void RestoreUnownedBodies()
        {
            expiredBodies.Clear();
            foreach (var entry in borrowed)
            {
                bool owns = false;
                foreach (var active in capture.Values)
                    if (active.Body == entry.Key) { owns = true; break; }
                if (!owns && entry.Key)
                    foreach (var lease in leases.Values)
                        if (targets.TryGetValue(lease.Target, out var t) && t.Model &&
                            AffectedTransform(t) == entry.Key.transform) { owns = true; break; }
                if (!owns) expiredBodies.Add(entry.Key);
            }
            foreach (var body in expiredBodies) ReturnBody(body, true);
        }

        void ReturnBody(Rigidbody body, bool cancelled)
        {
            if (ReferenceEquals(body, null) || !borrowed.TryGetValue(body, out var original)) return;
            borrowed.Remove(body);
            original.Restore(body, cancelled);
        }

        void RestoreAllBodies()
        {
            foreach (var held in capture.Values) held.ClearPendingMotion();
            foreach (var entry in borrowed) entry.Value.Restore(entry.Key, true);
            borrowed.Clear();
        }

        void ReleaseToPhysics(Intent gesture)
        {
            // A simultaneous two-hand opening emits Transform.End then one
            // Release. A staggered opening leaves the other hand in control.
            var key = gesture.hand;
            if (!releaseCandidates.TryGetValue(key, out var ended))
            {
                key = Side.Both;
                if (stream == null || stream.HasCapture || !releaseCandidates.TryGetValue(key, out ended)) return;
            }
            if (ended.Target.Hit.Id != gesture.targetId || !ended.ObjectToMove) return;
            releaseCandidates.Remove(key);
            foreach (var active in capture.Values)
                if (active.ObjectToMove == ended.ObjectToMove) return;
            if (!ended.Target.Model || !ended.Target.Model.SpatiallyReady) return;
            ReturnBody(ended.Body, false);
            if (ended.Target.Model.OnHandRelease?.Invoke(ended.ObjectToMove) == true) return;
            if (ended.Body && ended.Target.Model.ReleaseBody == ended.Body)
                ended.Target.Model.ApplyGravityRelease();
        }

        static Transform AffectedTransform(Target target) =>
            target.Part && (target.Model.Bottle != null || target.Model.IsLoosePart?.Invoke(target.Part.transform) == true)
                ? target.Part.transform : target.Model.transform;

        void ApplyExperiment(Intent intent, bool authorized)
        {
            if (!labMode || !authorized || intent.phase == Phase.Cancel || intent.hand != Side.Both ||
                !leases.TryGetValue(Side.Left, out var left) || !leases.TryGetValue(Side.Right, out var right) ||
                left.Target != intent.targetId || right.Target != intent.secondTargetId ||
                !((IGripAuthority)this).Current(left) || !((IGripAuthority)this).Current(right))
            {
                StopPour();
                return;
            }
            var first = targets[intent.targetId];
            var second = targets[intent.secondTargetId];
            if (!first.Model || first.Model != second.Model || first.Model.Bottle == null ||
                (first.Part == null) == (second.Part == null))
            {
                StopPour();
                return;
            }
            var bottle = first.Model.Bottle;
            if (intent.phase == Phase.End)
            {
                StopPour();
                if (intent.value < 0) bottle.Uncap();
            }
            else if (intent.value > 0 && bottle.Open && bottle.NearReceiver())
            {
                if (pouring != bottle) StopPour();
                pouring = bottle;
                bottle.SetFlow(Mathf.Clamp01(intent.value));
            }
            else StopPour();
        }

        Capture StartCapture(Target target, V uv)
        {
            var model = AffectedTransform(target);
            var plane = new Plane(view.Pose.rotation * Vector3.forward, model.position);
            var ray = view.Ray(uv);
            return new Capture { Target = target, Plane = plane, ObjectToMove = model,
                Body = model.GetComponent<Rigidbody>(),
                ObservedPosition = model.position, ObservedRotation = model.rotation,
                StartPoint = plane.Raycast(ray, out var d) ? ray.GetPoint(d) : model.position,
                StartPosition = model.position, StartScale = model.localScale,
                StartRotation = model.rotation, ViewRotation = view.Pose.rotation };
        }

        Transform regionModel;
        Vector3 regionScale;
        LineRenderer regionOutline;
        readonly Vector3[] regionCorners = new Vector3[4];

        void ClosePracticeRegion()
        {
            if (regionModel) regionModel.localScale = regionScale;
            regionModel = null;
            if (regionOutline) regionOutline.enabled = false;
        }

        internal static bool IsValidPracticeRegion(Region bounds) =>
            bounds.min.X >= 0f && bounds.min.Y >= 0f && bounds.max.X <= 1f && bounds.max.Y <= 1f &&
            bounds.Size.X >= .035f && bounds.Size.Y >= .035f;

        internal static float PracticeRegionScale(Region bounds) =>
            Mathf.Clamp(.35f / Math.Max(bounds.Size.X, bounds.Size.Y), 1.1f, 1.8f);

        bool ApplyPracticeRegion(Intent gesture, bool authorized)
        {
            if (!authorized || lessonStep != 12 || gesture.mode != Mode.Region || gesture.hand != Side.Both ||
                gesture.targetId != lessonTarget || !lessonModel || !Alive(gesture.targetId) ||
                gesture.phase is Phase.End or Phase.Cancel)
            {
                ClosePracticeRegion();
                return false;
            }
            var bounds = gesture.bounds;
            if (!IsValidPracticeRegion(bounds))
            {
                ClosePracticeRegion();
                return false;
            }
            var model = lessonModel.transform;
            var rotation = view.Pose.rotation;
            var forward = rotation * Vector3.forward;
            var plane = new Plane(forward, model.position - forward * .03f);
            for (int i = 0; i < regionCorners.Length; i++)
            {
                var uv = new V(i == 0 || i == 3 ? bounds.min.X : bounds.max.X,
                    i < 2 ? bounds.min.Y : bounds.max.Y);
                var ray = view.Ray(uv);
                if (!plane.Raycast(ray, out var distance) || !(distance > 0f && distance <= 8f))
                {
                    ClosePracticeRegion();
                    return false;
                }
                regionCorners[i] = ray.GetPoint(distance);
            }
            if (!regionOutline)
            {
                var material = Resources.Load<Material>("I13/UrpPracticeLit");
                if (!material || !material.shader || !material.shader.isSupported) return false;
                regionOutline = new GameObject("H09 practice region").AddComponent<LineRenderer>();
                regionOutline.loop = true;
                regionOutline.positionCount = regionCorners.Length;
                regionOutline.startWidth = regionOutline.endWidth = .006f;
                regionOutline.sharedMaterial = material;
            }
            regionOutline.SetPositions(regionCorners);
            regionOutline.enabled = true;

            var right = rotation * Vector3.right;
            var up = rotation * Vector3.up;
            var fromTopLeft = model.position - regionCorners[0];
            var fromBottomRight = model.position - regionCorners[2];
            bool inside = Vector3.Dot(fromTopLeft, right) >= 0f && Vector3.Dot(fromTopLeft, up) <= 0f &&
                Vector3.Dot(fromBottomRight, right) <= 0f && Vector3.Dot(fromBottomRight, up) >= 0f;
            if (inside)
            {
                if (!regionModel)
                {
                    regionModel = model;
                    regionScale = model.localScale;
                }
                model.localScale = regionScale * PracticeRegionScale(bounds);
            }
            else if (regionModel)
            {
                regionModel.localScale = regionScale;
                regionModel = null;
            }
            return inside;
        }

        readonly Target[] hoverTargets = new Target[2];
        RectTransform focusPanel;
        TMPro.TMP_Text focusText;
        Target focus;
        public string FocusLabel => focusPanel && focusPanel.gameObject.activeSelf ? focusText.text : "";

        void LateUpdate()
        {
            RestoreUnownedBodies();
            if (!CanApplyWorldInput || HandsOwnInteraction) { HideFocus(); return; }
            // A second pointer cannot replace an existing, still valid label.
            Target next = null;
            foreach (var t in hoverTargets)
            {
                if (t == null || !t.Model || string.IsNullOrEmpty(t.Model.LabLabel) || !Alive(t.Hit.Id)) continue;
                if (next == null || t == focus) next = t;
            }
            if (next == null) { HideFocus(); return; }
            if (!focusPanel)
            {
                focusPanel = MrUi.Window("H09 · Tên vật", transform, 306, 46, 1.1f);
                focusText = MrUi.Text(focusPanel, "", 0, 0, 292, 42, 20);
                if (focusPanel.TryGetComponent<GazeCanvas>(out var gaze)) gaze.enabled = false;
                foreach (var graphic in focusPanel.GetComponentsInChildren<Graphic>(true)) graphic.raycastTarget = false;
            }
            focus = next;
            var anatomy = next.Part ? next.Part.GetComponent<AnatomyPart>() : null;
            focusText.text = anatomy && !string.IsNullOrEmpty(anatomy.Label) ? anatomy.Label :
                next.Model.PartLabel?.Invoke(next.Object.transform) ?? next.Model.LabLabel;
            var head = core.Head;
            var at = next.Object.transform.position + head.up * .18f;
            focusPanel.SetPositionAndRotation(Vector3.MoveTowards(at, head.position, .12f), head.rotation);
            if (!focusPanel.gameObject.activeSelf) focusPanel.gameObject.SetActive(true);
        }

        void HideFocus()
        {
            focus = null;
            if (focusPanel && focusPanel.gameObject.activeSelf) focusPanel.gameObject.SetActive(false);
        }

        bool ApplyHover(Intent gesture, bool authorized)
        {
            if (gesture.hand is not (Side.Left or Side.Right)) return false;
            int index = gesture.hand == Side.Left ? 0 : 1;
            bool active = authorized && Alive(gesture.targetId) && gesture.phase is Phase.Begin or Phase.Update;
            hoverTargets[index] = active ? targets[gesture.targetId] : null;
            if (!markers[index]) return false;
            markers[index].transform.localScale = Vector3.one * (active ? .026f : .016f);
            return active;
        }

        Material markerMaterial;
        bool checkedMarkerMaterial;
        readonly long[] markerStamp = new long[2];
        readonly bool[] markerPresent = new bool[2];

        void Mark(Intent intent)
        {
            int i = intent.hand == Side.Left ? 0 : 1;
            markerPresent[i] = intent.phase == Phase.Begin || intent.phase == Phase.Update;
            markerStamp[i] = H09Capture.NowMs();
            if (!markerPresent[i] || !HasRay(intent.uv, out var ray)) return;
            DrawVisualMarker(i, ray, true);
        }

        // Seeing an actual hand isn't the same as a point/selection gesture.
        // Visual-only markers never create an Intent, raycast or acquire a lease.
        void RefreshSeenMarkers()
        {
            if (!FreshView || DirectInput || !WorldInputAvailable) return;
            for (int i = 0; i < 2; i++)
            {
                Side side = i == 0 ? Side.Left : Side.Right;
                if (!stream.TrySeenAim(side, out var uv, out long stamp) || stamp != view.TimestampMs) continue;
                if (markerPresent[i] && H09Capture.NowMs() - markerStamp[i] < 180 && markers[i])
                {
                    markers[i].SetActive(true);
                    continue;
                }
                DrawVisualMarker(i, view.Ray(uv), false);
            }
        }

        void DrawVisualMarker(int i, Ray ray, bool pointGesture)
        {
            if (!markers[i])
            {
                if (!checkedMarkerMaterial)
                {
                    checkedMarkerMaterial = true;
                    markerMaterial = Resources.Load<Material>("I13/UrpPracticeLit");
                }
                if (!markerMaterial || !markerMaterial.shader || !markerMaterial.shader.isSupported) return;
                markers[i] = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                markers[i].name = i == 0 ? "H09 left aim" : "H09 right aim";
                var c = markers[i].GetComponent<Collider>(); c.enabled = false; Destroy(c);
                markers[i].transform.localScale = Vector3.one * .016f;
                var renderer = markers[i].GetComponent<Renderer>();
                renderer.sharedMaterial = markerMaterial;
                var colors = new MaterialPropertyBlock();
                colors.SetColor("_Color", i == 0 ? new Color(.30f,.94f,.99f) : new Color(1f,.68f,.32f));
                colors.SetColor("_BaseColor", i == 0 ? new Color(.30f,.94f,.99f) : new Color(1f,.68f,.32f));
                renderer.SetPropertyBlock(colors);
            }
            if (!pointGesture) markers[i].transform.localScale = Vector3.one * .016f;
            markers[i].transform.position = pointGesture && core.Gaze.TryRaycastForHand(ray, out var hit) && hit.distance > .08f
                ? ray.GetPoint(hit.distance - .015f) : ray.GetPoint(1.6f);
            markers[i].SetActive(true);
        }

        void DrawMarks(bool enabled)
        {
            foreach (var p in markers) if (p) p.SetActive(enabled);
        }

        bool TryGetRestoreHandle(string id, out MrWindowDrag handle)
        {
            handle = null;
            if (!Alive(id) || !targets[id].WindowRoot) return false;
            var target = targets[id].Object.GetComponent<I10HandTarget>();
            if (!target || !target.isActiveAndEnabled || !target.WindowHandle ||
                !target.WindowHandle.isActiveAndEnabled) return false;
            handle = target.WindowHandle;
            return true;
        }

        void ApplyWindowRestore(Intent gesture, bool authorized)
        {
            if (gesture.mode != Mode.Restore || gesture.hand != Side.Both) return;
            if (gesture.phase == Phase.Begin)
            {
                if (authorized && restoreWindow == null && TryGetRestoreHandle(gesture.targetId, out _))
                    restoreWindow = gesture.targetId;
                return;
            }
            if (gesture.phase is not (Phase.End or Phase.Cancel) ||
                restoreWindow == null || restoreWindow != gesture.targetId) return;
            restoreWindow = null;
            if (gesture.phase == Phase.End && authorized && TryGetRestoreHandle(gesture.targetId, out var handle))
            {
                handle.RestoreAuthoredPose();
                accepted++;
            }
        }

        void CancelWindowResize()
        {
            if (resizing as Component) resizing.CancelResize();
            resizing = null;
        }

        void Stop()
        {
            softSuspended=false;
            CancelWindowResize();
            ClosePalmMenu();
            ClosePracticeRegion();
            restoreWindow = null;
            hasView = false;
            StopPour();
            if (stream != null)
            {
                var old = stream;
                old.Dispose(); // deliver terminal cancellations while targets and ownership still exist
                stream = null;
                ending = old.Work;
                drainSince = Time.unscaledTimeAsDouble;
            }
            RestoreAllBodies();
            if (leases.Count != 0) { leases.Clear(); AuraOwnershipGeneration++; }
            capture.Clear();
            releaseCandidates.Clear();
            targets.Clear();
            Array.Clear(hoverTargets, 0, hoverTargets.Length);
            HideFocus();
            lesson = null;
            Array.Clear(pointers, 0, pointers.Length);
            Array.Clear(markerPresent,0,markerPresent.Length);
            DrawMarks(false);
            if (Enabled && !failed) Status = "H09 · Khởi tạo 6DoF";
        }

        void StopAndDrain()
        {
            Stop();
            if (ending != null && !ending.IsCompleted)
            {
                try { ending.Wait(500); }
                catch (Exception) { }
            }
            ending = null;
        }

        void OnApplicationPause(bool value) { paused = value; if (paused) Stop(); }
        void OnApplicationQuit() => StopAndDrain();
        void OnDisable() => Stop();
        void OnDestroy()
        {
            StopAndDrain();
            if (core && core.Demos) core.Demos.Switching -= OnRoomSwitching;
            foreach (var p in markers) if (p) Destroy(p);
            if (regionOutline) Destroy(regionOutline.gameObject);
        }
    }

    internal sealed class I10CaptureGate
    {
        public static bool PanelWins(float panel, float world, bool modal) =>
            float.IsFinite(panel) && panel >= 0f && (modal || panel <= world);

        public static bool SameSession(int expected, string lens, int current, string active) =>
            expected == current && !string.IsNullOrEmpty(lens) && lens == active;

        public static string Block(bool sixDof, bool passthrough, bool hands, bool mainVerified,
            bool recent, bool tracking, bool sharedCamera, bool direct)
        {
            if (!sixDof) return "H09 · Cần định vị 6DoF";
            if (!passthrough) return "H09 · Camera AR tắt";
            if (!hands) return "H09 · Core chưa bật tay";
            if (!sharedCamera) return "H09 · Thiếu camera AR chung";
            if (!recent) return "H09 · Mất khung hình AR";
            if (!mainVerified) return "H09 · Chưa xác minh 1×";
            if (!tracking) return "H09 · Mất định vị 6DoF";
            if (direct) return "H09 · Cảm ứng / C120";
            return null;
        }

        public bool AuraOwnsInput { get; private set; }

        public bool MayStart(Task ending, bool legacyHandsBusy, bool legacyPinchBusy) =>
            (ending == null || ending.IsCompleted) && !legacyHandsBusy && !legacyPinchBusy;

        public bool RunAura(bool roomReady, bool handOwnsInput, Func<bool> action)
        {
            if (!roomReady || handOwnsInput || AuraOwnsInput || action == null) return false;
            AuraOwnsInput = true;
            try { return action(); }
            finally { AuraOwnsInput = false; }
        }
    }

    public sealed class I10HandTarget : MonoBehaviour
    {
        public I13BottleGrip Bottle { get; set; }
        public Func<bool> SpatialPermission { get; set; }
        public Func<bool> LocalLabPermission { get; set; }
        public bool SpatiallyReady => SpatialPermission == null || SpatialPermission();
        public bool SelectOnly { get; set; }
        public bool LabDepth { get; set; }
        public string LabLabel { get; set; }
        internal Func<Transform, string> PartLabel;

        void Start()
        {
            if (AllowDepthMotion && TryGetComponent<I10ClassroomContent>(out var content) &&
                content.VisualRoot == transform && !GetComponent<I10StudyModel>())
                I10StudyModel.BindGallery(transform, content.ScopeId);
        }
        public Func<Transform, bool> OnHandRelease { get; set; }
        internal Func<Transform, bool> IsLoosePart { get; set; }
        internal bool AllowDepthMotion { get; set; }
        internal Rigidbody ReleaseBody { get; private set; }
        internal Func<bool> LayersSeparated { get; set; }
        internal Action<bool> SetLayersSeparated { get; set; }

        readonly Dictionary<Transform, Vector3> scaleOrigins = new();
        internal Vector3 InitialScale(Transform item)
        {
            if (!scaleOrigins.TryGetValue(item, out var value))
                scaleOrigins[item] = value = item.localScale;
            return value;
        }

        public BoxCollider Worktop { get; set; }
        Collider[] shapes;

        // Kinematic MovePosition does not push a held body away from static
        // furniture. Respect the horizontal surface while over its footprint.
        public Vector3 AboveSupport(Vector3 goal)
        {
            if (!Worktop || !Worktop.enabled || !Worktop.gameObject.activeInHierarchy ||
                !ReleaseBody || shapes == null) return goal;
            var local = Worktop.transform.InverseTransformPoint(goal) - Worktop.center;
            var half = Worktop.size * .5f;
            if (Mathf.Abs(local.x) > half.x || Mathf.Abs(local.z) > half.z) return goal;
            float bottom = float.PositiveInfinity;
            foreach (var shape in shapes)
                if (shape && shape.enabled && !shape.isTrigger && shape.gameObject.activeInHierarchy &&
                    shape.attachedRigidbody == ReleaseBody)
                    bottom = Mathf.Min(bottom, shape.bounds.min.y);
            if (!float.IsFinite(bottom)) return goal;
            local.y = half.y;
            float top = Worktop.transform.TransformPoint(local + Worktop.center).y;
            goal.y = Mathf.Max(goal.y, top + transform.position.y - bottom + .001f);
            return goal;
        }

        // Only tabletop objects with a solid, dynamically supported collider opt in.
        public bool EnableGravityOnRelease()
        {
            if (ReleaseBody) return true;
            var body = GetComponent<Rigidbody>();
            bool hasSolidCollider = false;
            shapes = GetComponentsInChildren<Collider>();
            foreach (var collider in shapes)
            {
                if (!collider.enabled || collider.isTrigger || collider.attachedRigidbody != body) continue;
                if (!(collider is BoxCollider || collider is SphereCollider || collider is CapsuleCollider ||
                    collider is MeshCollider mesh && mesh.convex)) return false;
                hasSolidCollider = true;
            }
            if (!hasSolidCollider) return false;
            ReleaseBody = body ? body : gameObject.AddComponent<Rigidbody>();
            ReleaseBody.isKinematic = true;
            ReleaseBody.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            return true;
        }
        internal void ApplyGravityRelease()
        {
            if (!ReleaseBody || !ReleaseBody.isKinematic) return;
            var body = ReleaseBody;
            body.isKinematic = false;
            body.useGravity = true;
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            body.WakeUp();
        }

        internal MrWindowDrag WindowHandle { get; set; }

    }

    public sealed class I13BottleGrip
    {
        public Transform Lid { get; }
        public bool Open { get; private set; }
        public Func<bool> NearReceiver { get; }
        public Action<float> SetFlow { get; }
        readonly Vector3 lidHome;
        Quaternion tiltReference;

        public void Tilt(Transform body, Intent intent, Quaternion view)
        {
            if (intent.phase == Phase.Begin) tiltReference = body.rotation;
            if (intent.phase == Phase.Begin || intent.phase == Phase.Update)
                body.rotation = Quaternion.AngleAxis(intent.value * Mathf.Rad2Deg, view * Vector3.forward) * tiltReference;
        }

        public I13BottleGrip(Transform lid, Func<bool> nearReceiver, Action<float> setFlow)
        {
            Lid = lid;
            lidHome = lid.localPosition;
            NearReceiver = nearReceiver;
            SetFlow = setFlow;
        }

        public void Uncap()
        {
            if (Open || !Lid) return;
            Open = true;
            Lid.localPosition = lidHome + new Vector3(.08f, .045f, 0f);
        }

        public void Toggle()
        {
            if (!Open) { Uncap(); return; }
            if (!Lid) return;
            SetFlow(0f);
            Lid.localPosition = lidHome;
            Lid.localRotation = Quaternion.identity;
            Open = false;
        }
    }
}

