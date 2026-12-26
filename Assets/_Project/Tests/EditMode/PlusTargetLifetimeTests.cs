using System.Reflection;
using AuraHands;
using CardboardXR.Demos;
using CardboardXR.Interaction;
using NUnit.Framework;
using UnityEngine;

namespace CardboardXR.Stereo.Tests
{
    public class PlusTargetLifetimeTests
    {
        GameObject root, child;
        I10HandHost host;
        I10HandTarget model;
        ScreenHoldTarget part;
        Hit hit;

        Hit Cache(GameObject obj, I10HandTarget owner, ScreenHoldTarget item)
        {
            var method = typeof(I10HandHost).GetMethod("Cache", BindingFlags.NonPublic | BindingFlags.Instance);
            return (Hit)method.Invoke(host, new object[] {obj, null, owner, item, Ability.Select});
        }

        [SetUp]
        public void Create()
        {
            root = new GameObject("Root");
            host = root.AddComponent<I10HandHost>();
            model = root.AddComponent<I10HandTarget>();
            child = new GameObject("Part");
            child.transform.SetParent(root.transform);
            part = child.AddComponent<ScreenHoldTarget>();
            Cache(root, model, null);
            hit = Cache(child, model, part);
            Assert.IsTrue(host.Alive(hit.Parent));
            Assert.IsTrue(host.Alive(hit.Id));
        }

        [TearDown]
        public void Cleanup()
        {
            if (child) Object.DestroyImmediate(child);
            if (root) Object.DestroyImmediate(root);
        }

        [Test]
        public void RemovedOwnerInvalidatesCapturedPart()
        {
            Object.DestroyImmediate(model);
            Assert.IsFalse(host.Alive(hit.Parent));
            Assert.IsFalse(host.Alive(hit.Id));
            Assert.IsFalse(host.TryGetCaptured(Side.Left, hit.Id, out _));
        }

        [Test]
        public void RemovedPartCannotBecomeAWholeModel()
        {
            Object.DestroyImmediate(part);
            Assert.IsFalse(host.Alive(hit.Id));
            Assert.IsTrue(host.Alive(hit.Parent));
        }

        [Test]
        public void ReparentCannotRedirectExistingId()
        {
            child.transform.SetParent(null);
            var other = child.AddComponent<I10HandTarget>();
            Assert.IsFalse(host.Alive(hit.Id));
            Assert.IsFalse(Cache(child, other, part).Exists);
        }
    }
}
