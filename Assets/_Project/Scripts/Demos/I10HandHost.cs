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
    public sealed class I10HandHost : MonoBehaviour, IPlus, ICapturedHit
    {
        sealed class Target
        {
            public GameObject Object;
            public I10HandTarget Model;
            public Selectable Button;
            public ScreenHoldTarget Part;
            public Hit Hit;
        }

        sealed class Capture
        {
            public Target Target;
            public Plane Plane;
            public Vector3 StartPosition, StartPoint, StartScale;
            public Quaternion StartRotation, ViewRotation;
        }

        readonly Dictionary<string, Target> targets = new();
        readonly Dictionary<Side, Capture> capture = new();
        readonly GameObject[] markers = new GameObject[2];

        CoreServices core;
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
            const Ability actions = Ability.Select | Ability.Move | Ability.Rotate | Ability.Transform;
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
            if (stream == null || lessonStep != 10 || !lessonModel || !Alive(lessonTarget)) return;
            lessonModel.transform.Rotate(Vector3.up, 45f, Space.Self);
            lesson?.AckRotate(stream.Session, lessonRequest, lessonTarget, true);
        }
        I10CaptureGate gate = new();
        H09Capture stream;
        Task ending;
        H09Capture.View view;
        string sceneScope;
        bool hasView, failed, paused, tryCompute;
        public bool Enabled { get; private set; } = true;
        public bool SwappedLabels { get; private set; }
        public string Status { get; private set; } = "H09 · Chờ camera AR";
        float nextReport;
        long lastDelivered, countedDelivery, lastIntent;
        int noHands, oneHand, twoHands, uiHits, worldHits, accepted, refused;

        public void Bind(CoreServices services)
        {
            core = services;
            tryCompute = SystemInfo.supportsComputeShaders;
            core.Demos.Loaded += OnSceneChanged;
        }

        void OnSceneChanged(DemoCatalog.Entry _) => Stop();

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

        void Update()
        {
            DrawMarks(false);
            if (!core || !core.Rig) return;

            if (ending != null)
            {
                if (!ending.IsCompleted) return;
                ending = null;
                // Do not reopen any hand worker until the old camera consumer has drained.
            }

            var ready = Enabled && !failed && !paused && core.State.Hands &&
                core.Passthrough.HasRecentCameraImage && core.Fusion.WorldAnchorsAvailable;
            if (!ready)
            {
                if (stream != null) Stop();
                if (ending == null && core.PinchInput.H09Active) core.RouteToH09(false);
                return;
            }

            try
            {
                if (stream == null)
                {
                    if (!core.PinchInput.H09Active && core.HandRig.ReadValue() != 0) return;
                    if (!gate.MayStart(ending)) return;
                    core.RouteToH09(true);
                    if (core.HandTracker.HasPendingInference || core.PinchInput.HasPendingInference) return;
                    sceneScope = Guid.NewGuid().ToString("N");
                    stream = new H09Capture(core.Passthrough.SharedCamera, this, Frame, SwappedLabels, tryCompute);
                    lastDelivered = countedDelivery = lastIntent = 0;
                    noHands = oneHand = twoHands = uiHits = worldHits = accepted = refused = 0;
                    StartLessonGate();
                    Debug.Log("[I10 Hands] Started shared camera route, legacy disabled, backend=" + (tryCompute ? "GPUCompute" : "CPU"));
                }

                stream.Tick();
                stream.TrackLesson(lesson);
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
                if (hasView && H09Capture.NowMs() - view.TimestampMs < 180)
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
                              $"samples0/1/2={noHands}/{oneHand}/{twoHands}, ui/world={uiHits}/{worldHits}, intents={lastIntent}, accepted/refused={accepted}/{refused}");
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

        bool DirectInput => core.Gaze.DirectInputActive;
        bool HasRay(V uv, out Ray ray)
        {
            ray = default;
            if (!hasView || uv.X < 0 || uv.X > 1 || uv.Y < 0 || uv.Y > 1 || DirectInput) return false;
            ray = view.Ray(uv);
            return true;
        }

        public Hit UI(Side hand, V uv)
        {
            if (!HasRay(uv, out var ray)) return default;
            Selectable best = null;
            var reach = 12f;
            foreach (var canvas in GazeCanvas.Active)
            {
                if (!canvas.Raycast(ray, reach, out var graphic, out float d)) continue;
                var target = graphic.GetComponentInParent<Selectable>();
                if (!target || !target.IsInteractable() ||
                    !ExecuteEvents.GetEventHandler<IPointerClickHandler>(target.gameObject)) continue;
                best = target; reach = d;
            }
            if (!best) return default;
            uiHits++;
            return Cache(best.gameObject, best, null, null, Ability.Select);
        }

        readonly RaycastHit[] hits = new RaycastHit[48];

        public Hit World(Side hand, V uv)
        {
            if (!core.Fusion.WorldAnchorsAvailable || !HasRay(uv, out var ray)) return default;
            var count = Physics.RaycastNonAlloc(ray, hits, 8f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            var nearest = float.PositiveInfinity;
            I10HandTarget owner = null;
            ScreenHoldTarget part = null;
            for (int i = 0; i < count; i++)
            {
                var h = hits[i];
                if (h.distance >= nearest) continue;
                var target = h.collider.GetComponentInParent<I10HandTarget>();
                if (!target || !target.isActiveAndEnabled) continue;
                owner = target;
                nearest = h.distance;
                part = h.collider.GetComponentInParent<ScreenHoldTarget>();
            }
            if (!owner) return default;
            worldHits++;
            const Ability modelActions = Ability.Select | Ability.Move | Ability.Rotate | Ability.Transform;
            Cache(owner.gameObject, null, owner, null, modelActions);
            return part ? Cache(part.gameObject, null, owner, part, modelActions | Ability.Part) :
                Cache(owner.gameObject, null, owner, null, modelActions);
        }

        Hit Cache(GameObject target, Selectable button, I10HandTarget model, ScreenHoldTarget part, Ability abilities)
        {
            string id = target.GetEntityId().ToString();
            if (targets.TryGetValue(id, out var current) && current.Object == target) return current.Hit;
            var hit = new Hit { Id = id, Parent = model ? model.gameObject.GetEntityId().ToString() : id, Can = abilities };
            targets[id] = new Target { Object = target, Button = button, Model = model, Part = part, Hit = hit };
            return hit;
        }

        public bool Alive(string id)
            => id != null && targets.TryGetValue(id, out var t) && t.Object && t.Object.activeInHierarchy &&
                (!t.Button || t.Button.IsInteractable()) && (!t.Model || t.Model.isActiveAndEnabled);

        public Context Permissions(Hit left, Hit right)
            => new Context
            {
                Mode = lessonStep == 12 && lesson != null ? Mode.Region : Mode.Normal,
                AllowMenu = lessonStep == 9 && lesson != null,
                AllowPair = core.Fusion.WorldAnchorsAvailable && !DirectInput,
                Suspended = DirectInput || !hasView,
                Cancel = !core.Fusion.WorldAnchorsAvailable,
                Scope = lessonStep == 12 && lesson != null ? lessonTarget : sceneScope
            };

        public bool TryGetCaptured(Side hand, string targetId, out Hit current)
        {
            current = default;
            if (!Alive(targetId) || DirectInput) return false;
            var found = targets[targetId];
            if (found.Model && !core.Fusion.WorldAnchorsAvailable) return false;
            current = found.Hit;
            return true;
        }

        public void Send(Intent gesture)
        {
            if (stream == null || gesture.session != stream.Session || gesture.seq <= lastIntent) return;
            lastIntent = gesture.seq;
            if (gesture.kind == Gesture.Point) { Mark(gesture); return; }
            bool authorized = hasView && gesture.timestampMs == view.TimestampMs &&
                !DirectInput && core.Fusion.WorldAnchorsAvailable;
            if (gesture.phase == Phase.Cancel) lesson?.Observe(gesture);
            if (authorized && (gesture.kind == Gesture.Hover || gesture.kind == Gesture.PalmMenu ||
                gesture.kind == Gesture.FrameRegion)) lesson?.Observe(gesture);
            if (gesture.phase == Phase.Cancel || gesture.phase == Phase.End &&
                (gesture.kind == Gesture.Drag || gesture.kind == Gesture.Transform || gesture.kind == Gesture.Release))
            {
                capture.Remove(gesture.hand);
                if (gesture.kind == Gesture.Release)
                {
                    if (authorized && gesture.phase == Phase.End && Alive(gesture.targetId))
                    {
                        lesson?.Observe(gesture);
                        if (lessonStep == 6 && lessonModel && lessonDrop &&
                            Vector3.Distance(lessonModel.transform.position, lessonDrop.position) <= .11f)
                            lesson?.Placed(stream.Session, gesture.targetId);
                    }
                    Debug.Log("[I10 Hands] Release");
                }
                return;
            }
            if (!authorized || !Alive(gesture.targetId))
            {
                if (gesture.kind == Gesture.Tap || gesture.kind == Gesture.Grab || gesture.kind == Gesture.Drag ||
                    gesture.kind == Gesture.Transform) refused++;
                return;
            }
            var target = targets[gesture.targetId];
            if (gesture.kind == Gesture.Tap && gesture.phase == Phase.End)
            {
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
                    if (!target.Part || target.Part.BeginHold == null) { refused++; return; }
                    target.Part.BeginHold();
                    lesson?.Observe(gesture);
                    accepted++;
                    Debug.Log("[I10 Hands] Tap anatomy part");
                }
                return;
            }
            if (!target.Model || !core.Fusion.WorldAnchorsAvailable) return;
            var model = target.Model.transform;
            if (gesture.phase == Phase.Begin && (gesture.kind == Gesture.Drag || gesture.kind == Gesture.Transform))
            {
                if (gesture.kind == Gesture.Transform)
                {
                    capture.Remove(Side.Left);
                    capture.Remove(Side.Right);
                }
                capture[gesture.hand] = StartCapture(target, gesture.uv);
                accepted++;
                lesson?.Observe(gesture);
                Debug.Log("[I10 Hands] Begin " + gesture.kind);
                return;
            }
            if (!capture.TryGetValue(gesture.hand, out var held) || held.Target != target) return;

            if (gesture.kind == Gesture.Drag && gesture.phase == Phase.Update)
            {
                if (gesture.rebase)
                {
                    capture[gesture.hand] = StartCapture(target, gesture.uv);
                    return;
                }
                var ray = view.Ray(gesture.uv);
                if (held.Plane.Raycast(ray, out var d) && d > 0 && d < 8)
                {
                    model.position = held.StartPosition + Vector3.ClampMagnitude(ray.GetPoint(d) - held.StartPoint, .65f);
                    lesson?.Observe(gesture);
                    accepted++;
                }
            }
            else if (gesture.phase == Phase.Begin || gesture.phase == Phase.Update)
            {
                if (gesture.kind == Gesture.Twist || gesture.kind == Gesture.Steer)
                {
                    model.rotation = Projection.Rotation(gesture, held.ViewRotation, held.StartRotation);
                    lesson?.Observe(gesture);
                    accepted++;
                }
                else if (gesture.kind == Gesture.Enlarge || gesture.kind == Gesture.Shrink)
                {
                    model.localScale = held.StartScale * Projection.Scale(gesture, 1, .55f, 1.8f);
                    lesson?.Observe(gesture);
                    accepted++;
                }
            }
        }

        Capture StartCapture(Target target, V uv)
        {
            var model = target.Model.transform;
            var plane = new Plane(view.Pose.rotation * Vector3.forward, model.position);
            var ray = view.Ray(uv);
            return new Capture { Target = target, Plane = plane,
                StartPoint = plane.Raycast(ray, out var d) ? ray.GetPoint(d) : model.position,
                StartPosition = model.position, StartScale = model.localScale,
                StartRotation = model.rotation, ViewRotation = view.Pose.rotation };
        }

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
                markers[i] = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                markers[i].name = i == 0 ? "H09 left aim" : "H09 right aim";
                var c = markers[i].GetComponent<Collider>(); c.enabled = false; Destroy(c);
                markers[i].transform.localScale = Vector3.one * .016f;
                var renderer = markers[i].GetComponent<Renderer>();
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

        void Stop()
        {
            hasView = false;
            capture.Clear();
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

        void OnApplicationPause(bool value) { paused = value; if (paused) Stop(); }
        void OnDisable() => Stop();
        void OnDestroy()
        {
            if (core && core.Demos) core.Demos.Loaded -= OnSceneChanged;
            foreach (var p in markers) if (p) Destroy(p);
        }
    }

    internal sealed class I10CaptureGate
    {
        public bool MayStart(Task ending) => ending == null || ending.IsCompleted;
    }

    public sealed class I10HandTarget : MonoBehaviour {}
}

