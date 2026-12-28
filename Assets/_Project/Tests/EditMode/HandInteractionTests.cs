using System.Reflection;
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
