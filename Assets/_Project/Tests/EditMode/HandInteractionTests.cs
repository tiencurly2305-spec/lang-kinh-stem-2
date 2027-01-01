using System.Reflection;
using System.Collections.Generic;
using AuraHands;
using V = System.Numerics.Vector2;
using CardboardXR.Hands;
using CardboardXR.Demos;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CardboardXR.Stereo.Tests
{
    public class HandInteractionTests
    {
        [TestCase(true, true, false)]
        [TestCase(true, false, false)]
        [TestCase(false, false, false)]
        [TestCase(false, true, true)]
        public void RgbNeverAuthorizesWorldInput(bool rgb, bool anchored, bool expected)
        {
            var gate = typeof(I10HandHost).GetMethod("AllowWorldInput",
                BindingFlags.Static | BindingFlags.NonPublic);
            Assert.IsNotNull(gate);
            Assert.AreEqual(expected, gate.Invoke(null, new object[] {rgb, anchored}));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void HandReleaseGravityRequiresSolidCollider(bool trigger)
        {
            var item = new GameObject("Tabletop tool");
            try
            {
                item.AddComponent<BoxCollider>().isTrigger = trigger;
                var target = item.AddComponent<I10HandTarget>();
                Assert.That(target.EnableGravityOnRelease(), Is.EqualTo(!trigger));
                var body = item.GetComponent<Rigidbody>();
                if (trigger) Assert.IsNull(body);
                else
                {
                    Assert.IsTrue(body.isKinematic);
                    Assert.That(body.collisionDetectionMode, Is.EqualTo(CollisionDetectionMode.ContinuousSpeculative));
                    Assert.IsTrue(target.EnableGravityOnRelease());
                    Assert.That(item.GetComponents<Rigidbody>().Length, Is.EqualTo(1));
                }
            }
            finally { Object.DestroyImmediate(item); }
        }

        [Test]
        public void GravityReleaseFallsAndStopsAtSolidSurface()
        {
            var scene = EditorSceneManager.NewPreviewScene();
            try
            {
                var bench = new GameObject("Bench");
                SceneManager.MoveGameObjectToScene(bench, scene);
                bench.transform.position = new Vector3(0f, -.1f, 0f);
                bench.AddComponent<BoxCollider>().size = new Vector3(3f, .2f, 3f);
                var tool = new GameObject("Tool");
                SceneManager.MoveGameObjectToScene(tool, scene);
                tool.transform.position = Vector3.up;
                tool.AddComponent<BoxCollider>().size = Vector3.one * .1f;
                var target = tool.AddComponent<I10HandTarget>();
                Assert.IsTrue(target.EnableGravityOnRelease());

                var physics = scene.GetPhysicsScene();
                Physics.SyncTransforms();
                physics.Simulate(.02f);
                Assert.AreEqual(1f, tool.transform.position.y, .001f);
                var release = typeof(I10HandTarget).GetMethod("ApplyGravityRelease",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.IsNotNull(release);
                release.Invoke(target, null);
                for (int i = 0; i < 100; i++) physics.Simulate(.02f);
                Assert.That(tool.transform.position.y, Is.InRange(.02f, .09f));
                Assert.That(tool.GetComponent<Rigidbody>().linearVelocity.magnitude, Is.LessThan(.1f));
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }

        [Test]
        public void H09HandStreamStaysEligibleForUiWithRecentCameraFrames()
        {
            Assert.IsTrue(I10HandHost.IsHandStreamEligible(enabled: true, failed: false, paused: false, handsRequested: true, hasRecentCamera: true));
            Assert.IsFalse(I10HandHost.IsHandStreamEligible(enabled: true, failed: false, paused: false, handsRequested: true, hasRecentCamera: false));
            Assert.IsFalse(I10HandHost.IsHandStreamEligible(enabled: false, failed: false, paused: false, handsRequested: true, hasRecentCamera: true));
        }

        [Test]
        public void H09TemporaryTrackingLossCancelsButKeepsSessionReusable()
        {
            var host = new H09AgeHost();
            var p = new HandPipeline("soft", host);
            var map = ImageMap.Crop(0, 0, 1, 1, 0, false, 1, false);
            Assert.IsTrue(p.Frame("soft", 1, 1000, map, H09AgeHand(true)));
            Assert.IsTrue(host.Intents.Exists(e => e.kind == Gesture.Point && e.phase == Phase.Begin));
            var suspend=typeof(HandPipeline).GetMethod("Suspend", BindingFlags.Instance|BindingFlags.NonPublic);
            Assert.IsNotNull(suspend);
            suspend.Invoke(p,new object[]{1050L});
            Assert.IsFalse(p.HasCapture);
            Assert.IsTrue(host.Intents.Exists(e => e.kind == Gesture.Point && e.phase == Phase.Cancel));
            Assert.IsTrue(p.Frame("soft", 2, 1100, map, H09AgeHand(true)));
            Assert.AreEqual("soft",p.Session);
        }

        [Test]
        public void H09YoungObservationBehindVisualCancelRecoversWithoutReplay()
        {
            var host = new H09AgeHost();
            var p = new HandPipeline("age", host);
            var map = ImageMap.Crop(0, 0, 1, 1, 0, false, 1, false);
            Assert.IsTrue(p.Frame("age", 1, 1000, map, H09AgeHand(true)));
            Assert.IsTrue(host.Intents.Exists(e => e.kind == Gesture.Point && e.phase == Phase.Begin));

            // Emulate a delayed inference: at 1165 a visual watchdog cancel
            // precedes delivery of an exposure at 1080 (age 85 ms).
            p.Tick(1165);
            Assert.IsTrue(host.Intents.Exists(e => e.kind == Gesture.Point && e.phase == Phase.Cancel));
            host.Intents.Clear();
            Assert.IsTrue(p.Frame("age", 2, 1080, map, H09AgeHand(false)));
            Assert.AreEqual(1080, p.LastSample);
            Assert.AreEqual(Visibility.Seen, p.Left.Visibility);
            Assert.IsFalse(p.HasCapture);
            Assert.IsTrue(host.Intents.TrueForAll(e => e.phase == Phase.Cancel && e.timestampMs >= 1165));
            Assert.IsFalse(p.Frame("age", 2, 1080, map, H09AgeHand(false)));

            // A newer action exposure can resume; it cannot replay the old pinch.
            p.Tick(1180);
            host.Intents.Clear();
            Assert.IsTrue(p.Frame("age", 3, 1170, map, H09AgeHand(true)));
            Assert.IsTrue(host.Intents.Exists(e => e.kind == Gesture.Point && e.phase == Phase.Begin));
            Assert.IsFalse(host.Intents.Exists(e => e.kind == Gesture.Grab || e.kind == Gesture.Drag ||
                e.kind == Gesture.Tap || e.kind == Gesture.Release || e.kind == Gesture.Drop));
            p.Stop(1200);
        }

        [Test]
        public void H09YoungObservationAfterTerminalCancelCannotResumeOldDrag()
        {
            var host = new H09AgeHost();
            var p = new HandPipeline("age", host);
            var map = ImageMap.Crop(0, 0, 1, 1, 0, false, 1, false);
            for (int i = 1; i <= 18; ++i)
                Assert.IsTrue(p.Frame("age", i, i * 40L, map, H09AgeHand(i <= 5)));
            Assert.IsTrue(host.Intents.Exists(e => e.kind == Gesture.Drag && e.phase == Phase.Begin));
            host.Intents.Clear();
            p.Tick(980); // previous exposure=720, past the 250 ms terminal grace
            Assert.AreEqual(1, host.Intents.FindAll(e => e.kind == Gesture.Drag && e.phase == Phase.Cancel).Count);
            host.Intents.Clear();

            // Young frame captured before cancellation: no grip, click or release.
            Assert.IsTrue(p.Frame("age", 19, 820, map, H09AgeHand(false)));
            Assert.IsFalse(p.HasCapture);
            Assert.IsTrue(host.Intents.TrueForAll(e => e.phase == Phase.Cancel));
            // Still-closed fingers may not reacquire even on authoritative frames.
            for (int i = 20; i <= 28; ++i)
                Assert.IsTrue(p.Frame("age", i, 1000+(i-20)*40L, map, H09AgeHand(false)));
            Assert.IsFalse(p.HasCapture);
            Assert.IsFalse(host.Intents.Exists(e => e.kind == Gesture.Drag || e.kind == Gesture.Grab ||
                e.kind == Gesture.Release || e.kind == Gesture.Drop || e.kind == Gesture.Tap));

            // Fresh open, then close again: a new capture must remain possible.
            for (int i = 29; i <= 46; ++i)
                Assert.IsTrue(p.Frame("age", i, 1000+(i-20)*40L, map, H09AgeHand(i <= 33)));
            Assert.IsTrue(host.Intents.Exists(e => e.kind == Gesture.Drag && e.phase == Phase.Begin &&
                e.timestampMs > 980));
            p.Stop(2200);
        }

        [Test]
        public void H09ObservationAt180MillisecondsIsStillRejectedAfterBarrier()
        {
            var host = new H09AgeHost();
            var p = new HandPipeline("age", host);
            var map = ImageMap.Crop(0, 0, 1, 1, 0, false, 1, false);
            Assert.IsTrue(p.Frame("age", 1, 1000, map, H09AgeHand(true)));
            p.Tick(1280);
            host.Intents.Clear();
            Assert.IsFalse(p.Frame("age", 2, 1100, map, H09AgeHand(true)));
            Assert.AreEqual(1000, p.LastSample);
            Assert.AreEqual(0, host.Intents.Count);
            p.Stop(1300);
        }

        static Observation H09AgeHand(bool open)
        {
            const float x = .3f;
            var points = new V[21];
            System.Array.Fill(points, new V(x, .5f));
            points[0].Y=.62f;
            points[5].X-=.06f;
            points[17].X+=.06f;
            points[6].Y=.43f;
            points[8].Y=.34f;
            points[4]=points[8];
            if (open) points[4].X+=.10f;
            return new Observation(points,0f,1f);
        }

        sealed class H09AgeHost : IPlus, ICapturedHit
        {
            public readonly List<Intent> Intents = new();
            public Hit UI(Side side,V uv) => default;
            public Hit World(Side side,V uv) => new Hit { Id="model", Parent="model",
                Can=Ability.Select|Ability.Move|Ability.Transform };
            public bool Alive(string id) => id=="model";
            public Context Permissions(Hit left,Hit right) => new Context {Mode=Mode.Normal,AllowPair=true};
            public bool TryGetCaptured(Side side,string id,out Hit hit) {
                hit=World(side,default); return Alive(id);
            }
            public void Send(Intent intent) => Intents.Add(intent);
        }

        // A ray turned further right the larger x is.
        static Ray RayAt(float x) => new(Vector3.zero, new Vector3(x, 0f, 1f));

        [Test]
        public void AimHistory_GivesTheRayFromBeforeATime()
        {
            var history = new AimHistory(0.5f);
            for (var i = 0; i <= 4; i++)
                history.Add(i * 0.1f, RayAt(i));
            Assert.That(history.TryGetAt(0.25f, out var ray), Is.True);
            Assert.That(ray.direction, Is.EqualTo(RayAt(2).direction));
            Assert.That(history.TryGetAt(1f, out ray), Is.True);
            Assert.That(ray.direction, Is.EqualTo(RayAt(4).direction));
        }

        [Test]
        public void AimHistory_GivesTheOldestWhenAllAreNewer()
        {
            var history = new AimHistory(0.5f);
            history.Add(1f, RayAt(1));
            history.Add(1.1f, RayAt(2));
            Assert.That(history.TryGetAt(0.5f, out var ray), Is.True);
            Assert.That(ray.direction, Is.EqualTo(RayAt(1).direction));
        }

        [Test]
        public void AimHistory_DropsRaysOlderThanItKeeps()
        {
            var history = new AimHistory(0.5f);
            history.Add(0f, RayAt(0));
            history.Add(0.3f, RayAt(1));
            history.Add(0.6f, RayAt(2));
            Assert.That(history.Count, Is.EqualTo(2));
            Assert.That(history.TryGetAt(0.1f, out var ray), Is.True);
            Assert.That(ray.direction, Is.EqualTo(RayAt(1).direction));
        }

        [Test]
        public void AimHistory_EmptyHasNone()
        {
            var history = new AimHistory(0.5f);
            Assert.That(history.TryGetAt(1f, out _), Is.False);
            history.Add(0f, RayAt(0));
            history.Clear();
            Assert.That(history.TryGetAt(1f, out _), Is.False);
        }
    }
}
