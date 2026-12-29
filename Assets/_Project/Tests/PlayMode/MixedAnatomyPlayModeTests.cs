using System;
using System.Collections;
using System.Collections.Generic;
using AuraHands;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using V = System.Numerics.Vector2;

namespace CardboardXR.Hands.Tests
{
    public sealed class MixedAnatomyPlayModeTests
    {
        [UnityTest]
        public IEnumerator OpenHandPreservesOtherPartsDragAcrossEightRenderedFrames()
        {
            foreach (var owner in new[] { Side.Left, Side.Right })
            {
                using var target = new AnatomyHost();
                var pipeline = new HandPipeline("anatomy", target);
                var map = ImageMap.Crop(0, 0, 1, 1, 0, false, 1, false);
                bool left = owner == Side.Left;
                for (int i = 0; i < 18; i++)
                {
                    Assert.IsTrue(pipeline.Frame("anatomy", i + 1, (i + 1) * 40L, map,
                        Hand(left ? .30f : .70f, i < 5, left ? 0f : 1f)));
                    yield return null;
                }
                Assert.IsTrue(target.Intents.Exists(e =>
                    e.kind == Gesture.Drag && e.phase == Phase.Begin && e.hand == owner));
                target.Intents.Clear();
                for (int i = 0; i < 8; i++)
                {
                    int frame = 19 + i;
                    // Swap detector order independently of which side owns the drag.
                    var active = Hand(left ? .34f : .66f, false, left ? 0f : 1f);
                    var hover = Hand(left ? .72f : .28f, true, left ? 1f : 0f);
                    Assert.IsTrue(pipeline.Frame("anatomy", frame, frame * 40L, map,
                        i % 2 == 0 ? active : hover, i % 2 == 0 ? hover : active));
                    var updates = target.Intents.FindAll(e => e.kind == Gesture.Drag && e.phase == Phase.Update &&
                        e.timestampMs == frame * 40L);
                    Assert.That(updates.Count, Is.EqualTo(1), $"owner {owner}, frame {frame}");
                    Assert.That(updates[0].targetId, Is.EqualTo(owner.ToString()));
                    Assert.That(updates[0].hand, Is.EqualTo(owner));
                    yield return null;
                }
                Assert.IsFalse(target.Intents.Exists(e => e.kind == Gesture.Separate || e.kind == Gesture.Assemble ||
                    e.kind == Gesture.Drag && e.phase == Phase.Cancel));

                target.TouchOwnsInput = true;
                Assert.IsTrue(pipeline.Frame("anatomy", 27, 1080, map, Hand(.34f, false, 0f), Hand(.66f, false, 1f)));
                Assert.That(target.Intents.FindAll(e => e.kind == Gesture.Drag && e.phase == Phase.Cancel).Count,
                    Is.EqualTo(1));
                pipeline.Stop(1081);
            }
        }

        static Observation Hand(float x, bool open, float right)
        {
            var points = new V[21];
            Array.Fill(points, new V(x, .5f));
            points[0].Y = .62f;
            points[5].X -= .06f;
            points[17].X += .06f;
            points[6].Y = .43f;
            points[8].Y = .34f;
            points[4] = points[8];
            if (open) points[4].X += .10f;
            return new Observation(points, right, 1f);
        }

        // The fixture injects landmarks and target hits. It does not use the phone camera or H09 inference workers.
        sealed class AnatomyHost : IPlus, ICapturedHit, IDisposable
        {
            readonly GameObject model = new("heart");
            readonly GameObject leftPart = new("Left");
            readonly GameObject rightPart = new("Right");
            public readonly List<Intent> Intents = new();
            public bool TouchOwnsInput;

            public AnatomyHost()
            {
                leftPart.transform.SetParent(model.transform, false);
                rightPart.transform.SetParent(model.transform, false);
            }

            public Hit UI(Side side, V uv) => default;

            public Hit World(Side side, V uv)
            {
                var part = side == Side.Left ? leftPart : rightPart;
                return new Hit { Id = part.name, Parent = model.name, Socket = "heart-socket",
                    Can = Ability.Select | Ability.Move | Ability.Transform | Ability.Part };
            }

            public bool Alive(string id) =>
                id == model.name && model.activeInHierarchy ||
                id == leftPart.name && leftPart.activeInHierarchy ||
                id == rightPart.name && rightPart.activeInHierarchy;

            public Context Permissions(Hit left, Hit right)
            {
                bool related = left.Has(Ability.Part) && right.Has(Ability.Part) &&
                    left.Id != right.Id && left.Parent == right.Parent && left.Socket == right.Socket;
                return new Context { Mode = related ? Mode.Parts : Mode.Normal, Compatible = related, AllowPair = true,
                    Suspended = TouchOwnsInput };
            }

            public bool TryGetCaptured(Side side, string id, out Hit hit)
            {
                hit = World(side, default);
                return hit.Id == id && Alive(id);
            }

            public void Send(Intent intent) => Intents.Add(intent);
            public void Dispose() => UnityEngine.Object.Destroy(model);
        }
    }
}
