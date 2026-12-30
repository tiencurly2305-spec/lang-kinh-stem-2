using System.Collections;
using System.Reflection;
using CardboardXR.Demos;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace CardboardXR.Hands.Tests
{
    public sealed class WorldPhysicsPlayModeTests
    {
        [UnityTest]
        public IEnumerator TwoSupportedBodiesMoveAndDropIndependentlyOntoASolidSurface()
        {
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.position = new Vector3(32f, -.25f, 32f);
            floor.transform.localScale = new Vector3(5f, .5f, 5f);
            I10HandTarget left = null, right = null;
            try
            {
                left = MakeBody(new Vector3(31f, 1f, 32f));
                right = MakeBody(new Vector3(33f, 1f, 32f));
                var leftBody = left.GetComponent<Rigidbody>();
                var rightBody = right.GetComponent<Rigidbody>();
                left.Worktop = right.Worktop = floor.GetComponent<BoxCollider>();
                Physics.SyncTransforms();
                var below = new Vector3(31, -1, 32);
                var outside = new Vector3(41, -1, 32);
                var safe = left.AboveSupport(below);
                Assert.That(safe.y, Is.EqualTo(.101f).Within(.001f));
                Assert.AreEqual(outside, left.AboveSupport(outside));
                leftBody.MovePosition(safe);
                yield return new WaitForFixedUpdate();
                yield return null;
                Assert.That(left.GetComponent<BoxCollider>().bounds.min.y, Is.GreaterThanOrEqualTo(-.001f));
                var leftGoal = new Vector3(31.4f, 1.1f, 32.1f);
                var rightGoal = new Vector3(33.4f, 1.3f, 32.1f);
                Assert.IsTrue(leftBody.isKinematic && rightBody.isKinematic);
                leftBody.MovePosition(leftGoal);
                rightBody.MovePosition(rightGoal);
                yield return new WaitForFixedUpdate();
                yield return null;
                Assert.That(Vector3.Distance(leftGoal, leftBody.position), Is.LessThan(.03f));
                Assert.That(Vector3.Distance(rightGoal, rightBody.position), Is.LessThan(.03f));

                var release = typeof(I10HandTarget).GetMethod("ApplyGravityRelease",
                    BindingFlags.NonPublic | BindingFlags.Instance);
                Assert.IsNotNull(release);
                release.Invoke(left, null);
                for (int i = 0; i < 40; i++) yield return new WaitForFixedUpdate();
                Assert.That(leftBody.position.y, Is.InRange(.07f, .16f), "Released left body should reach the floor.");
                Assert.That(Vector3.Distance(rightGoal, rightBody.position), Is.LessThan(.03f),
                    "The right body should stay held when the left is released.");
                release.Invoke(right, null);
                for (int i = 0; i < 45; i++) yield return new WaitForFixedUpdate();
                Assert.That(rightBody.position.y, Is.InRange(.07f, .16f), "Released right body should reach the floor.");
            }
            finally
            {
                if (left) Object.Destroy(left.gameObject);
                if (right) Object.Destroy(right.gameObject);
                Object.Destroy(floor);
            }
        }

        static I10HandTarget MakeBody(Vector3 position)
        {
            var item = GameObject.CreatePrimitive(PrimitiveType.Cube);
            item.transform.position = position;
            item.transform.localScale = Vector3.one * .2f;
            var target = item.AddComponent<I10HandTarget>();
            if (target.EnableGravityOnRelease()) return target;
            Object.Destroy(item);
            Assert.Fail("A valid box collider must support gravity release.");
            return null;
        }
    }
}
