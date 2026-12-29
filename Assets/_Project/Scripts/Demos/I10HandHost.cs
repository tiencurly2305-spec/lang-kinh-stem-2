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

    public interface IWindowContentInput
    {
        bool CanNavigate { get; }
        bool IsNavigationSurface(GameObject graphic);
        bool Navigate(Gesture gesture, float value);
    }

    public sealed class I10HandHost : MonoBehaviour, IPlus, ICapturedHit, INavigationHit, IHandDiagnostics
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
        }

        sealed class Capture
        {
            public Target Target;
            public Plane Plane;
            public Vector3 StartPosition, StartPoint, StartScale;
            public Quaternion StartRotation, ViewRotation;
            public float DepthOffset;
            public Transform ObjectToMove;
            public Rigidbody Body;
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
        I13BottleGrip pouring;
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
            pouring = null;
        }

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
        public bool Enabled { get; private set; } = true;
        bool HandsOwnInteraction => capture.Count != 0 || stream?.HasCapture == true || pouring != null;
        internal bool AuraObjectBusy => HandsOwnInteraction || gate.AuraOwnsInput;
        internal bool TryRunAuraMutation(Func<bool> action) => gate.RunAura(
            !paused && core && core.Demos && core.Demos.AuraReady,
            HandsOwnInteraction || (core && core.HandRig && core.HandRig.ReadIsPerformed()), action);
        internal string AuraHandSession => stream != null ? sceneScope : null;
        internal int AuraHandsSeen => stream != null && hasView && H09Capture.NowMs() - view.TimestampMs <= 500
            ? stream.HandsSeen : 0;
        public bool SwappedLabels { get; private set; }
        public string Status { get; private set; } = "H09 · Chờ camera AR";
        float nextReport;
        long lastDelivered, countedDelivery, lastIntent;
        int noHands, oneHand, twoHands, uiHits, worldHits, accepted, refused;

        public void Bind(CoreServices services)
        {
            core = services;
            tryCompute = SystemInfo.supportsComputeShaders;
            core.Demos.Switching += OnRoomSwitching;
        }

        void OnRoomSwitching()
        {
            Stop();
            EndPractice();
            SetLabMode(false);
        }

        public void Toggle()
        {
            Enabled = !Enabled;
            failed = false;
            if (!Enabled) Stop();
            Status = Enabled ? "H09 · Chờ camera AR" : "H09 tắt · Cảm ứng / C120";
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
                var position = held.NextPosition;
                var rotation = held.NextRotation;
                held.ClearPendingMotion();
                if (!worldInput || !held.Body || !held.Body.isKinematic || !Alive(held.Target.Hit.Id) ||
                    !held.Target.Model || !CanManipulate(held.Target.Model)) continue;
                if (position.HasValue) held.Body.MovePosition(position.Value);
                if (rotation.HasValue) held.Body.MoveRotation(rotation.Value);
            }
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

        /// <summary>
        /// V25.1 P0 (QA #7 / #3): H09 hand camera stream & UI ray eligibility depend on recent camera
        /// frames rather than 6DoF world-anchor lock. RGB allows only explicitly enabled virtual models.
        /// Physics release and lab operations still require WorldAnchorsAvailable.
        /// </summary>
        public static bool IsHandStreamEligible(bool enabled, bool failed, bool paused, bool handsRequested, bool hasRecentCamera)
            => enabled && !failed && !paused && handsRequested && hasRecentCamera;

        void Update()
        {
            DrawMarks(false);
            ValidateWorldInput();
            if (!core || !core.Rig || !core.Demos || !core.Demos.AuraReady) return;

            if (ending != null)
            {
                if (!ending.IsCompleted) return;
                ending = null;
                // Do not reopen any hand worker until the old camera consumer has drained.
            }

            bool arReady = core.Passthrough != null && core.Passthrough.HasRecentCameraImage;
            bool rgbReady = !arReady && core.CameraMode != null && core.CameraMode.HasRecentRgbFrame;
            var ready = IsHandStreamEligible(Enabled, failed, paused, core.State.Hands, arReady || rgbReady);
            if (!ready)
            {
                if (stream != null) Stop();
                if (ending == null && core.PinchInput.H09Active) core.RouteToH09(false);
                return;
            }

            // Switch seamlessly if camera source transitions between ARCore and RGB fallback.
            if (stream != null && stream.IsRgbFallback != rgbReady)
            {
                Stop();
                return;
            }

            try
            {
                if (stream == null)
                {
                    if (!core.PinchInput.H09Active && core.HandRig.ReadValue() != 0) return;
                    core.RouteToH09(true);
                    if (!gate.MayStart(ending, core.HandTracker.HasPendingInference, core.PinchInput.HasPendingInference))
                        return;
                    sceneScope = Guid.NewGuid().ToString("N");
                    stream = rgbReady
                        ? new H09Capture(() => core && core.CameraMode ? core.CameraMode.RgbTexture : null,
                            core.Head, this, Frame, SwappedLabels, tryCompute,
                            () => core && core.CameraMode ? core.CameraMode.PreviewSize : Vector3.zero)
                        : new H09Capture(core.Passthrough.SharedCamera, this, Frame, SwappedLabels, tryCompute);
                    lastDelivered = countedDelivery = lastIntent = 0;
                    noHands = oneHand = twoHands = uiHits = worldHits = accepted = refused = 0;
                    StartLessonGate();
                    Debug.Log("[I10 Hands] Started " + (rgbReady ? "RGB fallback" : "shared AR") + " camera route, legacy disabled, backend=" + (tryCompute ? "GPUCompute" : "CPU"));
                }

                // A synchronous UI callback can switch rooms or disable H09 inside Tick.
                var ticking = stream;
                ticking.Tick();
                if (stream != ticking) return;
                ticking.TrackLesson(lesson);
                if (stream.Error != null) throw stream.Error;
                if (stream.Delivered != countedDelivery)
                {
                    countedDelivery = stream.Delivered;
                    if (stream.HandsSeen == 2) twoHands++;
                    else if (stream.HandsSeen == 1) oneHand++;
                    else noHands++;
                }
                Status = stream.HandsSeen switch
                {
                    2 => "H09 · Hai tay",
                    1 => "H09 · Một tay",
                    _ => "H09 · Đưa tay vào khung"
                };
                if (VirtualMode) Status += " · 3DoF ảo";
                if (!FreshView || DirectInput)
                {
                    CancelWindowResize();
                    ClosePalmMenu();
                    ClosePracticeRegion();
                    restoreWindow = null;
                }
                if (restoreWindow != null) Status += " · Xoay hai lòng bàn tay ngược chiều để đặt lại";
                if (FreshView)
                {
                    bool left = markerPresent[0] && H09Capture.NowMs() - markerStamp[0] < 250;
                    bool right = markerPresent[1] && H09Capture.NowMs() - markerStamp[1] < 250;
                    if (markers[0]) markers[0].SetActive(left);
                    if (markers[1]) markers[1].SetActive(right);
                }
                if (Time.unscaledTime >= nextReport)
                {
                    nextReport = Time.unscaledTime + 2;
                    Debug.Log($"[I10 Hands] offered={stream.Offered}, delivered={stream.Delivered}, delta={stream.Delivered-lastDelivered}, stale={stream.Stale}, convertFail={stream.ConversionsFailed}, seen={stream.HandsSeen}, candidates={stream.DetectedHands}, rawPeak={stream.PeakRawHands}, " +
                              $"confidence={stream.FirstConfidence:F2}/{stream.SecondConfidence:F2}, detect={stream.DetectorMs:F0}ms, landmarks={stream.FirstMs:F0}/{stream.SecondMs:F0}ms, " +
                              $"samples0/1/2={noHands}/{oneHand}/{twoHands}, ui/world={uiHits}/{worldHits}, intents={lastIntent}, accepted/refused={accepted}/{refused}, " +
                              $"pump={Total(HandCount.Pump)}, started={Total(HandCount.Started)}, lowScore={Total(HandCount.LowScore)}, invalidPoints={Total(HandCount.InvalidPoints)}");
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
                Debug.LogWarning("[I10 Hands] " + ex.GetType().Name + ": " + ex.Message);
                Stop();
                Status = "H09 lỗi · Cảm ứng / C120";
            }
        }

        void Frame(H09Capture.View frame)
        {
            // The incoming frame can update either hand or report it missing.
            foreach (var held in capture.Values) held.ClearPendingMotion();
            releaseCandidates.Clear();
            long delta = frame.TimestampMs - view.TimestampMs;
            depthReady = hasView && delta > 0 && delta <= 120;
            headMoving = depthReady && (Quaternion.Angle(view.Pose.rotation, frame.Pose.rotation) > 60f * delta * .001f ||
                Vector3.Distance(view.Pose.position, frame.Pose.position) > .35f * delta * .001f);
            view = frame;
            hasView = true;
            if (targets.Count > 256)
            {
                // Scene IDs remain stable for live targets. Only remove destroyed entries.
                var expired = new List<string>();
                foreach (var item in targets) if (!item.Value.Object) expired.Add(item.Key);
                foreach (var id in expired) targets.Remove(id);
            }
        }

        IWindowCornerInput resizing;
        string restoreWindow;
        bool FreshView => hasView && H09Capture.NowMs() - view.TimestampMs is >= 0 and < 180;
        bool VirtualMode => stream != null && stream.IsRgbFallback && !labMode && !core.State.SixDof;
        static bool VirtualModel(I10HandTarget t) => t && t.Virtual3Dof &&
            !t.WindowHandle && !t.ReleaseBody && t.Bottle == null && !t.GetComponentInParent<Rigidbody>();
        bool VirtualTarget(I10HandTarget t) => VirtualMode && VirtualModel(t);
        bool DirectInput => core.Gaze.DirectInputActive;

        bool WorldInputAvailable => stream != null &&
            AllowWorldInput(stream.IsRgbFallback, core.Fusion.WorldAnchorsAvailable);

        internal static bool AllowWorldInput(bool rgbFallback, bool anchored) => anchored && !rgbFallback;
        bool HasRay(V uv, out Ray ray)
        {
            ray = default;
            if (!FreshView || uv.X < 0 || uv.X > 1 || uv.Y < 0 || uv.Y > 1 || DirectInput) return false;
            ray = view.Ray(uv);
            return true;
        }

        public Hit UI(Side hand, V uv)
        {
            if (!HasRay(uv, out var ray)) return default;
            IWindowCornerInput corner = null;
            Selectable best = null;
            I10HandTarget window = null;
            Component navigation = null;
            var reach = 12f;
            foreach (var canvas in GazeCanvas.Active)
            {
                if (!canvas.Raycast(ray, reach, out var graphic, out float d)) continue;
                var grip = graphic.GetComponentInParent<IWindowCornerInput>();
                if (grip != null && grip.IsEligibleForTwoHandResize && grip.WindowRoot)
                {
                    corner = grip;
                    reach = d;
                    continue;
                }
                var scroll = graphic.GetComponentInParent<ScrollRect>();
                var content = graphic.GetComponentInParent<IWindowContentInput>();
                RectTransform viewport = scroll && scroll.viewport ? scroll.viewport : scroll?.transform as RectTransform;
                Component surface = scroll && scroll.isActiveAndEnabled && scroll.content && viewport &&
                    viewport.rect.Contains(viewport.InverseTransformPoint(ray.GetPoint(d))) ? scroll :
                    content != null && content.IsNavigationSurface(graphic.gameObject) ? content as Component : null;
                var target = graphic.GetComponentInParent<Selectable>();
                if (target && target.IsInteractable() &&
                    ExecuteEvents.GetEventHandler<IPointerClickHandler>(target.gameObject))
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
                reach = d;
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
                var hit = Cache(best.gameObject, best, null, null, Ability.Select);
                if (hit.Exists) targets[hit.Id].NavigationId = navigationHit.Id;
                return hit;
            }
            return window ? Cache(window.gameObject, null, window, null, Ability.Move | Ability.Transform)
                : navigationHit;
        }

        Hit CacheNavigation(Component surface)
        {
            string id = "navigation:" + surface.GetEntityId();
            if (targets.TryGetValue(id, out var current) && current.Object == surface.gameObject)
                return current.Hit;
            var hit = new Hit { Id = id, Can = Ability.Navigate };
            targets[id] = new Target { Object = surface.gameObject, Hit = hit, NavigationId = id,
                Scroll = surface as ScrollRect, Content = surface as IWindowContentInput };
            return hit;
        }

        public string NavigationTarget(Hit hit) =>
            hit.Exists && targets.TryGetValue(hit.Id, out var target) && Alive(target.NavigationId)
                ? target.NavigationId : null;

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

        public Hit World(Side hand, V uv)
        {
            if ((!WorldInputAvailable && !VirtualMode) || !HasRay(uv, out var ray)) return default;
            var count = Physics.RaycastNonAlloc(ray, hits, 8f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            var nearest = float.PositiveInfinity;
            I10HandTarget owner = null;
            ScreenHoldTarget part = null;
            for (int i = 0; i < count; i++)
            {
                var h = hits[i];
                if (h.distance >= nearest) continue;
                var target = h.collider.GetComponentInParent<I10HandTarget>();
                if (!target || !target.isActiveAndEnabled ||
                    !ReferenceEquals(target.WindowHandle, null) ||
                    h.collider.GetComponentInParent<IWindowCornerInput>() != null) continue;
                if (VirtualMode && !VirtualTarget(target)) continue;
                owner = target;
                nearest = h.distance;
                part = h.collider.GetComponentInParent<ScreenHoldTarget>();
            }
            if (!owner) return default;
            worldHits++;
            var modelActions = ModelActions(VirtualModel(owner), owner.ReleaseBody);
            if (VirtualMode && owner != lessonModel)
                return LimitFistReach(Cache(owner.gameObject, null, owner, null,
                    modelActions & ~Ability.Select), nearest);
            if (labMode && owner.Bottle != null)
            {
                const Ability labActions = Ability.Select | Ability.Move | Ability.Rotate;
                var bodyActions = owner.ReleaseBody ? labActions | Ability.Near : labActions;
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
            if (t.WindowRoot)
                return t.Corner is Component grip && grip && t.Corner.IsEligibleForTwoHandResize &&
                    t.Corner.WindowRoot == t.Object;
            if (t.Hit.Has(Ability.Navigate))
                return t.Scroll && t.Scroll.isActiveAndEnabled && t.Scroll.content ||
                    t.Content is Behaviour behaviour && behaviour && t.Content.CanNavigate;
            if (t.Corner != null) return (t.Corner as Component) && t.Corner.IsEligibleForTwoHandResize &&
                t.Corner.CornerId == id && t.Corner.ParentWindowId == t.Hit.Parent;
            // Unity's destroyed component compares equal to null. A destroyed
            // binding must never turn into an optional, absent binding.
            if (!ReferenceEquals(t.Button, null))
                return t.Button && t.Button.isActiveAndEnabled && t.Button.IsInteractable();
            if (!t.Model || !t.Model.isActiveAndEnabled) return false;
            if (ReferenceEquals(t.Part, null)) return t.Model.gameObject == t.Object;
            if (!t.Part || !t.Part.isActiveAndEnabled ||
                t.Part.GetComponentInParent<I10HandTarget>() != t.Model) return false;
            if (t.Hit.Parent == id) return t.Model.gameObject == t.Object;
            return targets.TryGetValue(t.Hit.Parent, out var parent) &&
                parent.Model == t.Model && parent.Object == t.Model.gameObject && parent.Object.activeInHierarchy;
        }

        public Context Permissions(Hit left, Hit right)
        {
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
            bool virtualPair = VirtualMode && left.Id == right.Id && Alive(left.Id) && VirtualTarget(targets[left.Id].Model);
            bool windowPair = left.Id == right.Id && left.Has(Ability.Transform) &&
                right.Has(Ability.Transform) && Alive(left.Id) &&
                targets[left.Id].Model && targets[left.Id].Model.WindowHandle &&
                targets[left.Id].Model.WindowHandle.isActiveAndEnabled;
            bool regionPractice = lessonStep == 12 && lesson != null &&
                (WorldInputAvailable || VirtualTarget(lessonModel));
            var context = new Context
            {
                Mode = windowPair ? Mode.Tilt : regionPractice ? Mode.Region : Mode.Normal,
                Compatible = windowPair,
                AllowMenu = palmMenu != null && capture.Count == 0,
                HeadMoving = headMoving,
                DepthReliable = depthReady && (VirtualMode || WorldInputAvailable),
                AllowPair = (WorldInputAvailable || windowPair || virtualPair || regionPractice) && !DirectInput,
                Suspended = DirectInput || !FreshView,
                // Keep UI pointing/hover/tap alive when 6DoF world anchors are not yet locked;
                // active 3D world captures are revoked individually via TryGetCaptured.
                Cancel = false,
                Scope = windowPair ? left.Id : regionPractice ? lessonTarget : sceneScope
            };
            if (!labMode)
            {
                if (context.Mode == Mode.Normal && AnatomyPair(left, right, out var anatomy))
                {
                    context.Mode = Mode.Parts;
                    context.Compatible = true;
                    context.SocketAligned = anatomy.LayersSeparated();
                }
                return context;
            }
            if (windowPair)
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
            anatomy = target.Model;
            return true;
        }

        public bool TryGetCaptured(Side hand, string targetId, out Hit current)
        {
            current = default;
            if (!FreshView || !Alive(targetId) || DirectInput) return false;
            var found = targets[targetId];
            if (found.Model && !CanManipulate(found.Model)) return false;
            current = found.Hit;
            return true;
        }

        bool CanManipulate(I10HandTarget target)
        {
            var handle = target.WindowHandle;
            if (ReferenceEquals(handle, null)) return WorldInputAvailable || VirtualTarget(target);
            return handle && handle.isActiveAndEnabled;
        }

        public void Send(Intent gesture)
        {
            if (stream == null || gate.AuraOwnsInput || gesture.session != stream.Session || gesture.seq <= lastIntent)
                return;
            lastIntent = gesture.seq;
            if (gesture.kind == Gesture.Point) { Mark(gesture); return; }
            bool uiAuthorized = FreshView && gesture.timestampMs == view.TimestampMs && !DirectInput;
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
            bool authorized = uiAuthorized && WorldInputAvailable;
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
                if (ApplyPracticeRegion(gesture, authorized || uiAuthorized && VirtualTarget(lessonModel)))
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
                releaseCandidates.Remove(gesture.hand);
                if (authorized && gesture.phase == Phase.End && gesture.kind != Gesture.Transform &&
                    endingCapture.Body && endingCapture.Target.Model &&
                    endingCapture.Target.Model.ReleaseBody == endingCapture.Body)
                    releaseCandidates[gesture.hand] = endingCapture;
            }
            if (gesture.phase == Phase.Cancel || gesture.phase == Phase.End &&
                (captureGesture || gesture.kind == Gesture.Release || gesture.kind == Gesture.Drop))
            {
                if (gesture.kind == Gesture.Release || gesture.kind == Gesture.Drop)
                {
                    if (gesture.phase == Phase.End && Alive(gesture.targetId) &&
                        (authorized || (uiAuthorized && VirtualTarget(lessonModel) && targets[gesture.targetId].Model == lessonModel)))
                    {
                        if (authorized) ReleaseToPhysics(gesture);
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
                target.Model.Bottle.Tilt(target.Model.transform, gesture, view.Pose.rotation);
            if ((gesture.kind == Gesture.Tap || gesture.kind == Gesture.DoubleTap) && gesture.phase == Phase.End)
            {
                // Only authored anatomy details receive double tap. Ordinary UI buttons retain single click.
                if (gesture.kind == Gesture.DoubleTap && !target.Hit.Has(Ability.Select | Ability.Details)) return;
                if (target.Button)
                {
                    if (EventSystem.current && ExecuteEvents.ExecuteHierarchy(target.Object,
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
                    if ((!authorized && !(target.Model == lessonModel && target.Part == lessonPart && VirtualTarget(target.Model))) ||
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
                    target.Model.ReleaseBody.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                    target.Model.ReleaseBody.isKinematic = true;
                }
                capture[gesture.hand] = StartCapture(target, gesture.uv);
                accepted++;
                lesson?.Observe(gesture);
                Debug.Log("[I10 Hands] Begin " + gesture.kind);
                return;
            }
            if (!capture.TryGetValue(gesture.hand, out var held) || held.Target != target) return;

            if (depthReady && !headMoving && target.Hit.Has(Ability.Depth) && VirtualModel(target.Model) &&
                VirtualDepthMotion.TryOffset(gesture, out var offset))
            {
                held.DepthOffset = offset;
                if (gesture.hand == Side.Both)
                    model.position = held.StartPosition + held.ViewRotation * Vector3.forward * offset;
                accepted++;
                return;
            }

            if ((gesture.kind == Gesture.Drag || gesture.kind == Gesture.Grab) && gesture.phase == Phase.Update)
            {
                if (gesture.rebase)
                {
                    capture[gesture.hand] = StartCapture(target, gesture.uv);
                    return;
                }
                var ray = view.Ray(gesture.uv);
                if (held.Plane.Raycast(ray, out var d) && d > 0 && d < 8)
                {
                    var position = held.StartPosition + Vector3.ClampMagnitude(ray.GetPoint(d) - held.StartPoint, .65f)
                        + held.ViewRotation * Vector3.forward * held.DepthOffset;
                    if (held.Body && held.Body.isKinematic) held.NextPosition = position;
                    else model.position = position;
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
                        model.localScale = held.StartScale * Projection.Scale(gesture, 1, .55f, 1.8f);
                    }
                    lesson?.Observe(gesture);
                    accepted++;
                }
            }
        }

        void ReleaseToPhysics(Intent gesture)
        {
            if (!releaseCandidates.TryGetValue(gesture.hand, out var ended) ||
                ended.Target.Hit.Id != gesture.targetId || !ended.Body)
                return;
            releaseCandidates.Remove(gesture.hand);
            foreach (var active in capture.Values)
                if (active.ObjectToMove == ended.ObjectToMove) return;
            if (ended.Target.Model && ended.Target.Model.ReleaseBody == ended.Body)
                ended.Target.Model.ApplyGravityRelease();
        }

        static Transform AffectedTransform(Target target) =>
            target.Model.Bottle != null && target.Part ? target.Part.transform : target.Model.transform;

        void ApplyExperiment(Intent intent, bool authorized)
        {
            if (!labMode || !authorized || intent.phase == Phase.Cancel ||
                !Alive(intent.targetId) || !Alive(intent.secondTargetId))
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
                Body = VirtualMode ? null : model.GetComponent<Rigidbody>(),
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

        bool ApplyHover(Intent gesture, bool authorized)
        {
            if (gesture.hand is not (Side.Left or Side.Right)) return false;
            int index = gesture.hand == Side.Left ? 0 : 1;
            if (!markers[index]) return false;
            bool active = authorized && Alive(gesture.targetId) && gesture.phase is Phase.Begin or Phase.Update;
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
            markers[i].transform.position = core.Gaze.TryRaycastForHand(ray, out var hit) && hit.distance > .08f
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
            CancelWindowResize();
            ClosePalmMenu();
            ClosePracticeRegion();
            restoreWindow = null;
            hasView = false;
            StopPour();
            capture.Clear();
            releaseCandidates.Clear();
            targets.Clear();
            lesson = null;
            Array.Clear(markerPresent,0,markerPresent.Length);
            if (stream != null)
            {
                var old = stream; stream = null;
                old.Dispose();
                ending = old.Work;
            }
            DrawMarks(false);
            if (Enabled && !failed) Status = "H09 · Chờ camera AR";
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
        internal bool Virtual3Dof { get; set; }
        internal Rigidbody ReleaseBody { get; private set; }
        internal Func<bool> LayersSeparated { get; set; }
        internal Action<bool> SetLayersSeparated { get; set; }

        // Only tabletop objects with a solid, dynamically supported collider opt in.
        public bool EnableGravityOnRelease()
        {
            if (ReleaseBody) return true;
            var body = GetComponent<Rigidbody>();
            bool hasSolidCollider = false;
            foreach (var collider in GetComponentsInChildren<Collider>())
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

