using System;
using System.Collections;
using System.Reflection;
using AuraHands;
using CardboardXR.Demos;
using CardboardXR.Demos.Chemistry;
using CardboardXR.Hands;
using CardboardXR.Gemini.MR01;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using UnityEngine.XR.ARSubsystems;
using U = UnityEngine.Object;
using V = System.Numerics.Vector2;

namespace CardboardXR.Hands.Tests
{
    public sealed class H09CaptureEffectsPlayModeTests
    {
        const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;

        [UnityTest]
        public IEnumerator StudyModelChangesLineAndRestoresLocalPose()
        {
            var root = new GameObject("MathFunctionGraph");
            try
            {
                var type = typeof(I10HandTarget).Assembly.GetType("CardboardXR.Demos.I10StudyModel", true);
                var curve = new GameObject("ParabolaCurve").AddComponent<LineRenderer>();
                curve.transform.SetParent(root.transform, false);
                curve.useWorldSpace = false;
                curve.positionCount = 49;
                var origin = root.transform.localPosition = Vector3.forward * 2f;
                var model = type.GetMethod("Bind", BindingFlags.Static | BindingFlags.NonPublic)
                    .Invoke(null, new object[] { root.transform, "math", 3 });
                type.GetMethod("Parameters", PrivateInstance).Invoke(model, new object[] { 5f, 0f, 0f });
                Assert.That(curve.GetPosition(36).y, Is.EqualTo(.0525f).Within(.0001f));
                Assert.That(curve.GetPosition(48).y, Is.EqualTo(.21f).Within(.0001f));
                root.transform.localScale *= 1.7f;
                root.transform.localPosition += Vector3.up;
                root.transform.localRotation = Quaternion.Euler(12, 45, 5);
                type.GetMethod("ResetPose", PrivateInstance).Invoke(model, null);
                yield return new WaitForFixedUpdate();
                Assert.AreEqual(Vector3.one, root.transform.localScale);
                Assert.AreEqual(origin, root.transform.localPosition);
                Assert.AreEqual(Quaternion.identity, root.transform.localRotation);
                Assert.IsTrue(root.GetComponentInChildren<BoxCollider>().enabled);
            }
            finally { U.Destroy(root); }
        }

        [UnityTest]
        public IEnumerator IndependentVesselsRenderDropsAndDissolvingPrecipitate()
        {
            var root = new GameObject("Free lab");
            try
            {
                var lab = root.AddComponent<ChemistryLab>();
                lab.enabled = false;
                var type = typeof(ChemistryLab);
                var select = type.GetMethod("ActivateVesselAsReceiver", PrivateInstance);
                var render = type.GetMethod("UpdateAllVesselVisuals", PrivateInstance);
                var current = type.GetField("solutionInCup", PrivateInstance);
                Transform Vessel(string name, int ml)
                {
                    var vessel = new GameObject(name).transform;
                    vessel.SetParent(root.transform, false);
                    select.Invoke(lab, new object[] { vessel, ml });
                    return vessel;
                }
                var cup = Vessel("Beaker", 250);
                var sample = (I13Solution)current.GetValue(lab);
                sample.Fill("CuSO4", 5, .5);
                sample.Fill("NH3", 1, 2);
                var tube = Vessel("Tube", 20);
                var drop = (I13Solution)current.GetValue(lab);
                drop.Fill("NaCl", .5, 1);
                render.Invoke(lab, null);
                yield return null;
                var solid = cup.Find("FreeLab_Precipitate");
                Assert.IsTrue(solid.gameObject.activeInHierarchy);
                Assert.IsFalse(solid.GetComponent<Collider>().enabled);
                var liquid = tube.Find("FreeLab_LiquidMesh");
                Assert.IsTrue(liquid.gameObject.activeInHierarchy);
                Assert.Less(liquid.localScale.x, cup.Find("FreeLab_LiquidMesh").localScale.x);
                var before = liquid.localScale;
                select.Invoke(lab, new object[] { cup, 250 });
                Assert.AreSame(sample, current.GetValue(lab));
                sample.Fill("NH3", 8, 2);
                render.Invoke(lab, null);
                yield return new WaitForFixedUpdate();
                Assert.IsFalse(solid.gameObject.activeSelf);
                Assert.AreEqual(before, liquid.localScale);
                Assert.AreEqual(.5, drop.VolumeMl);
            }
            finally { U.Destroy(root); }
        }

        [UnityTest]
        public IEnumerator SliderFollowsRayAndRejectsDisabledInput()
        {
            var root = new GameObject("H09 slider", typeof(RectTransform), typeof(Slider));
            try
            {
                var track = (RectTransform)root.transform;
                track.sizeDelta = new Vector2(160f, 40f);
                track.SetPositionAndRotation(new Vector3(.25f, .1f, 2f), Quaternion.Euler(10, 30, 0));
                track.localScale = Vector3.one * .002f;
                var slider = root.GetComponent<Slider>();
                slider.minValue = 10; slider.maxValue = 30; slider.wholeNumbers = true;
                int writes = 0;
                slider.onValueChanged.AddListener(_ => writes++);
                var apply = typeof(I10HandHost).GetMethod("WriteSlider", BindingFlags.NonPublic | BindingFlags.Static);
                var ray = new Ray(track.TransformPoint(new Vector3(40, -10, 0)) - track.forward, track.forward);
                bool Send() => (bool)apply.Invoke(null, new object[]{ slider, ray });
                foreach (var direction in new[]{Slider.Direction.LeftToRight, Slider.Direction.RightToLeft,
                    Slider.Direction.BottomToTop, Slider.Direction.TopToBottom})
                {
                    slider.direction = direction;
                    Assert.IsTrue(Send());
                    Assert.AreEqual(direction is Slider.Direction.LeftToRight or Slider.Direction.TopToBottom ? 25f : 15f, slider.value);
                }
                yield return null;
                Assert.GreaterOrEqual(writes, 3);
                slider.interactable = false;
                Assert.IsFalse(Send());
            }
            finally { U.Destroy(root); }
        }

        [UnityTest]
        public IEnumerator ToolRequiresEnabledTriangleSurface()
        {
            var root = GameObject.CreatePrimitive(PrimitiveType.Cube);
            try
            {
                root.GetComponent<BoxCollider>().enabled = false;
                var surface = root.AddComponent<MeshCollider>();
                surface.sharedMesh = root.GetComponent<MeshFilter>().sharedMesh;
                root.transform.rotation = Quaternion.Euler(15f, 47f, 0f);
                root.transform.localScale = Vector3.one * .12f;
                yield return new WaitForFixedUpdate();
                Physics.SyncTransforms();
                var method = typeof(BiologyLesson).GetMethod("SurfaceGap", BindingFlags.Static | BindingFlags.NonPublic);
                float Gap(float distance) => (float)method.Invoke(null, new object[]{surface,
                    root.transform.position + root.transform.forward * (.06f + distance), root.transform});
                Assert.That(Gap(.005f), Is.EqualTo(.005f).Within(.001f));
                Assert.IsFalse(BiologyLesson.EligibleContact(false, false, Gap(.03f)));
                surface.enabled = false;
                Assert.IsFalse(BiologyLesson.EligibleContact(false, false, Gap(.005f)));
            }
            finally { U.Destroy(root); }
        }

        [UnityTest]
        public IEnumerator ReleasedPartUsesLiveSocketAfterScaleAndRotation()
        {
            var root = new GameObject("Organ");
            try
            {
                var socket = new GameObject("Socket_Cube").transform;
                socket.SetParent(root.transform, false);
                socket.localPosition = new Vector3(.08f, .04f, .1f);
                var part = GameObject.CreatePrimitive(PrimitiveType.Cube).transform;
                part.SetParent(root.transform, false);
                var homeScale = new Vector3(.02f, .04f, .06f);
                foreach (float scale in new[] { .25f, 1f, 2f })
                {
                    root.transform.localScale = Vector3.one * scale;
                    root.transform.rotation = Quaternion.Euler(25, 135, 10);
                    part.SetPositionAndRotation(socket.position + Vector3.up * .08f, socket.rotation);
                    Assert.IsFalse(BiologyLesson.TryDockReleasedPart(part, socket, homeScale));
                    part.SetPositionAndRotation(socket.position + Vector3.up * .04f,
                        socket.rotation * Quaternion.AngleAxis(50, Vector3.up));
                    Assert.IsFalse(BiologyLesson.TryDockReleasedPart(part, socket, homeScale));
                    part.rotation = socket.rotation;
                    part.localScale = Vector3.one;
                    Assert.IsFalse(BiologyLesson.TryDockReleasedPart(part, socket, homeScale));
                    part.localScale = homeScale;
                    socket.name = "Socket_wrong";
                    Assert.IsFalse(BiologyLesson.TryDockReleasedPart(part, socket, homeScale));
                    socket.name = "Socket_Cube";
                    Assert.IsTrue(BiologyLesson.TryDockReleasedPart(part, socket, homeScale));
                    yield return new WaitForFixedUpdate();
                    Physics.SyncTransforms();
                    Assert.Less(Vector3.Distance(socket.position, part.GetComponent<Collider>().bounds.center), .0001f);
                    Assert.Less(Quaternion.Angle(socket.rotation, part.rotation), .1f);
                    Assert.AreEqual(homeScale, part.localScale);
                }
            }
            finally { U.Destroy(root); }
        }

        [UnityTest]
        public IEnumerator CapturedObjectsTranslateIndependentlyAndPairChangesOnlyItsOwnTransform()
        {
            var root = new GameObject("H09 capture effects");
            try
            {
                var host = root.AddComponent<I10HandHost>();
                host.enabled = false;
                var lens = new XRCameraIntrinsics(new Vector2(100, 100), new Vector2(50, 50),
                    new Vector2Int(100, 100));
                var view = new H09Capture.View(1, new Pose(Vector3.zero, Quaternion.identity),
                    lens, Vector2.right, Vector2.down);
                var hostType = typeof(I10HandHost);
                hostType.GetField("view", PrivateInstance).SetValue(host, view);
                var cache = hostType.GetMethod("Cache", PrivateInstance);
                var motion = hostType.GetMethod("ApplyCapturedMotion", PrivateInstance);
                var targets = (IDictionary)hostType.GetField("targets", PrivateInstance).GetValue(host);
                var captures = (IDictionary)hostType.GetField("capture", PrivateInstance).GetValue(host);

                (I10HandTarget, object) MakeTarget(float x)
                {
                    var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    cube.transform.SetParent(root.transform, false);
                    cube.transform.position = new Vector3(x, 0f, 2f);
                    var model = cube.AddComponent<I10HandTarget>();
                    var hit = (Hit)cache.Invoke(host, new object[] { cube, null, model, null,
                        Ability.Move | Ability.Rotate | Ability.Transform });
                    return (model, targets[hit.Id]);
                }

                void Move(object target, Side hand, Gesture kind, Phase phase, float x = .5f, float value = 0f)
                    => motion.Invoke(host, new[]
                    {
                        (object)new Intent { hand = hand, kind = kind, phase = phase, uv = new V(x, .5f), otherUv = new V(x, .5f), value = value },
                        target
                    });

                var (left, leftTarget) = MakeTarget(-.4f);
                var (right, rightTarget) = MakeTarget(.4f);
                Move(leftTarget, Side.Left, Gesture.Drag, Phase.Begin, .3f);
                Move(rightTarget, Side.Right, Gesture.Drag, Phase.Begin, .7f);
                Move(rightTarget, Side.Both, Gesture.Transform, Phase.Begin);
                Assert.AreEqual(2, captures.Count, "A pair request cannot take either hand's unrelated capture.");
                Assert.IsFalse(captures.Contains(Side.Both));
                Move(leftTarget, Side.Left, Gesture.Drag, Phase.Update, .35f);
                Move(rightTarget, Side.Right, Gesture.Drag, Phase.Update, .8f);
                Assert.That(left.transform.position.x, Is.EqualTo(-.3f).Within(.002f));
                Assert.That(right.transform.position.x, Is.EqualTo(.6f).Within(.002f));

                captures.Remove(Side.Left); // End the first independent hold before pairing on the right.
                Move(rightTarget, Side.Both, Gesture.Transform, Phase.Begin, .8f);
                Assert.IsTrue(captures.Contains(Side.Both));
                Assert.IsFalse(captures.Contains(Side.Right));
                Move(leftTarget, Side.Left, Gesture.Drag, Phase.Begin, .35f);
                Assert.AreEqual(1, captures.Count, "A shared capture already holds both input slots.");
                Move(rightTarget, Side.Both, Gesture.Enlarge, Phase.Update, value: 1.4f);
                Assert.That(right.transform.localScale.x, Is.EqualTo(1.4f).Within(.002f));
                Move(rightTarget, Side.Both, Gesture.Shrink, Phase.Update, value: .8f);
                Assert.That(right.transform.localScale.x, Is.EqualTo(.8f).Within(.002f));
                Physics.SyncTransforms();
                var shape = right.GetComponent<Collider>();
                Assert.IsTrue(shape.enabled);
                Assert.That(shape.bounds.center.x, Is.EqualTo(.6f).Within(.002f));
                Assert.That(shape.bounds.size.y, Is.EqualTo(.8f).Within(.002f));
                Move(rightTarget, Side.Both, Gesture.Steer, Phase.Update, value: .5f);
                Assert.That(Quaternion.Angle(Quaternion.identity, right.transform.rotation), Is.GreaterThan(20f));
                Assert.AreEqual(Vector3.one, left.transform.localScale);
                Assert.AreEqual(Quaternion.identity, left.transform.rotation);

                captures.Clear();
                for (int cycle = 0; cycle < 10; cycle++)
                {
                    foreach (bool grow in new[] { true, false })
                    {
                        captures.Clear();
                        Move(rightTarget, Side.Both, Gesture.Transform, Phase.Begin);
                        Move(rightTarget, Side.Both, grow ? Gesture.Enlarge : Gesture.Shrink,
                            Phase.Update, value: grow ? 4f : .25f);
                        Assert.That(right.transform.localScale.x, Is.EqualTo(grow ? 1.8f : .55f).Within(.002f));
                    }
                }
                Move(rightTarget, Side.Both, Gesture.Transform, Phase.Update, .6f);
                Assert.That(right.transform.position.x, Is.EqualTo(.8f).Within(.002f));
                captures.Clear();
                var (tool, toolTarget) = MakeTarget(2f);
                Assert.IsTrue(tool.EnableGravityOnRelease());
                var body = tool.GetComponent<Rigidbody>();
                body.isKinematic = false;
                body.useGravity = false;
                body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
                var apply = hostType.GetMethod("ApplyPendingMotion", BindingFlags.Static | BindingFlags.NonPublic);
                Move(toolTarget, Side.Left, Gesture.Drag, Phase.Begin);
                Move(toolTarget, Side.Left, Gesture.Drag, Phase.Update, .6f);
                Move(toolTarget, Side.Left, Gesture.Twist, Phase.Update, value: .5f);
                apply.Invoke(null, new object[] { captures[Side.Left], true });
                yield return new WaitForFixedUpdate();
                yield return new WaitForFixedUpdate();
                Assert.That(body.position.x, Is.EqualTo(2.2f).Within(.002f));
                Assert.That(Quaternion.Angle(Quaternion.identity, body.rotation), Is.GreaterThan(20f));
                Assert.That(tool.GetComponent<Collider>().bounds.center.x, Is.EqualTo(2.2f).Within(.002f));
                Move(toolTarget, Side.Left, Gesture.Drag, Phase.Update, .8f);
                apply.Invoke(null, new object[] { captures[Side.Left], false });
                apply.Invoke(null, new object[] { captures[Side.Left], true });
                yield return new WaitForFixedUpdate();
                Assert.That(body.position.x, Is.EqualTo(2.2f).Within(.002f));
                Move(toolTarget, Side.Left, Gesture.Drag, Phase.Update, .9f);
                var stop = hostType.GetMethod("Stop", PrivateInstance);
                stop.Invoke(host, null);
                stop.Invoke(host, null);
                yield return new WaitForFixedUpdate();
                yield return new WaitForFixedUpdate();
                Assert.IsFalse(body.isKinematic);
                Assert.IsFalse(body.useGravity);
                Assert.AreEqual(CollisionDetectionMode.ContinuousDynamic, body.collisionDetectionMode);
                Assert.That(body.position.x, Is.EqualTo(2.2f).Within(.002f));
                Assert.That(body.linearVelocity.sqrMagnitude, Is.LessThan(.0001f));
            }
            finally { U.Destroy(root); }
        }

        [UnityTest]
        public IEnumerator G26ChangesRectTransformAndStopsWhenCancelledOrPinned()
        {
            var panel = new GameObject("H09 G26 test", typeof(RectTransform));
            try
            {
                var rect = panel.GetComponent<RectTransform>();
                rect.sizeDelta = new Vector2(420f, 360f);
                var authored = Vector3.one * .002f;
                rect.localScale = authored;
                var corners = Mr01WindowResizeCorners.Attach(rect, null, pinned: false);
                long seq = 0;
                bool Resize(Phase phase, float scale) => corners.HandleResizeIntent(new Intent
                {
                    session = "g26", seq = ++seq, mode = Mode.Window, hand = Side.Both, kind = Gesture.Resize,
                    phase = phase, value = scale, targetId = corners.CornerBLId, secondTargetId = corners.CornerBRId
                });
                Assert.IsTrue(Resize(Phase.Begin, 1f));
                Assert.IsTrue(Resize(Phase.Update, 1.5f));
                yield return null;
                Assert.That(rect.localScale.x, Is.EqualTo(authored.x * 1.5f).Within(1e-6f));
                Assert.IsTrue(Resize(Phase.Cancel, .6f));
                Assert.IsFalse(Resize(Phase.Update, .6f));
                corners.SetPinned(true);
                Assert.IsFalse(Resize(Phase.Begin, .6f));
                Assert.That(rect.localScale.x, Is.EqualTo(authored.x * 1.5f).Within(1e-6f));
            }
            finally { U.Destroy(panel); }
        }

        [Test]
        public void RoomTransitionNotifiesOwnersBeforeFirstYield()
        {
            var root = new GameObject("H09 room transition");
            try
            {
                var demos = root.AddComponent<DemoManager>();
                demos.enabled = false;
                int notifications = 0;
                demos.Switching += () => notifications++;
                var routine = (IEnumerator)typeof(DemoManager).GetMethod("Switch", PrivateInstance)
                    .Invoke(demos, new object[] { null });
                try
                {
                    Assert.AreEqual(0, notifications);
                    Assert.IsTrue(routine.MoveNext());
                    Assert.AreEqual(1, notifications, "H09 receives its cancellation before fade/unload.");
                }
                finally { (routine as IDisposable)?.Dispose(); }
            }
            finally { U.Destroy(root); }
        }
    }
}
