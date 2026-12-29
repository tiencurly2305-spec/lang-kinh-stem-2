using System.Collections;
using AuraHands;
using CardboardXR.Gemini;
using CardboardXR.Gemini.MR01;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace CardboardXR.Hands.Tests
{
    public sealed class Mr01PalmPlayModeTests
    {
        [UnityTest]
        public IEnumerator AuthoredPalmCanvasIsInspectableOnlyWhileOpen()
        {
            var prefab = Mr01PrefabCatalog.Get("MR01_PalmMenu_3x4");
            Assert.IsNotNull(prefab);
            var root = new GameObject("H09 MR-01 palm test");
            try
            {
                var coordinator = root.AddComponent<Mr01WorkspaceCoordinator>();
                var panel = Object.Instantiate(prefab, root.transform, false);
                var adapter = panel.GetComponent<GeminiMr01UiAdapter>() ?? panel.AddComponent<GeminiMr01UiAdapter>();
                Assert.AreEqual(10, panel.GetComponentsInChildren<Button>(true).Length);
                coordinator.SetPalmMenuAdapter(adapter);
                yield return null;
                Assert.IsFalse(panel.activeInHierarchy);
                Assert.IsTrue(coordinator.DispatchHandIntent(new Intent { kind = Gesture.PalmMenu, phase = Phase.Begin }));
                yield return null;
                Assert.IsTrue(panel.activeInHierarchy);
                coordinator.TogglePalmMenu(false);
                yield return null;
                Assert.IsFalse(panel.activeInHierarchy);
            }
            finally { Object.Destroy(root); }
        }
    }
}
