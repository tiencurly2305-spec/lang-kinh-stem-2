using System;
using System.Security.Cryptography;
using System.Text;
using CardboardXR.Demos;
using CardboardXR.UI;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using Object = UnityEngine.Object;

namespace CardboardXR.Stereo.Tests
{
    public class AuraWorkspaceTests
    {
        [Test]
        public void AuthoredPrefabBindsOneOrbAndRevealsOneMenuAtATime()
        {
            var prefab = I13Prefab.Get("MR01_Aura_OrbAnd8StatesPanel");
            Assert.IsNotNull(prefab);
            var asset = Object.Instantiate(prefab);
            try
            {
                var root = (RectTransform)asset.transform;
                var output = root.Find("Subtitle2LineCard/SubtitleText").GetComponent<TMP_Text>();
                var orb = root.Find("AURA_3D_CyanOrb");
                var state = AuraPanelState.Error;
                bool closed = false;
                Assert.IsTrue(AuraCards.BindPanel(root, output, -138, value => state = value, (_, __) => false,
                    close: () => closed = true));
                Assert.AreEqual(AuraPanelState.Idle, state);
                Assert.IsTrue(orb.GetComponent<MeshRenderer>().enabled);
                Assert.IsFalse(orb.GetComponent<Collider>().enabled);
                Assert.IsFalse(root.Find("ExecuteConfirmCard").gameObject.activeSelf);
                Assert.IsFalse(root.Find("Xác nhận AURA").gameObject.activeSelf);

                var text = root.Find("Văn bản AURA").gameObject;
                var commands = root.Find("Lệnh AURA").gameObject;
                var help = root.Find("Trợ giúp AURA").gameObject;
                Assert.IsFalse(text.activeSelf || commands.activeSelf || help.activeSelf);
                Click(root, "Nhóm AURA/Văn bản");
                Assert.IsTrue(text.activeSelf);
                Click(root, "Nhóm AURA/Lệnh");
                Assert.IsFalse(text.activeSelf);
                Assert.IsTrue(commands.activeSelf);
                Click(root, "Nhóm AURA/Lệnh");
                Assert.IsFalse(commands.activeSelf);
                Click(root, "Nhóm AURA/Trợ giúp");
                Assert.IsTrue(help.activeSelf);
                Click(root, "Đóng");
                Assert.IsTrue(closed);
                Assert.IsFalse(AuraCards.BindPanel(root, output, -138, _ => { }, (_, __) => false));
            }
            finally
            {
                Object.DestroyImmediate(asset);
            }
        }

        [Test]
        public void TimHasAPackagedOfflineNarrationClip()
        {
            var library = new AuraLibrary();
            Assert.IsTrue(library.TryAnswer(5, "AURA giải thích trái tim", out var answer));
            using var hash = SHA256.Create();
            var key = BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(answer)))
                .Replace("-", "").ToLowerInvariant();
            var clip = Resources.Load<AudioClip>("AURA/Voice/" + key);
            Assert.IsNotNull(clip);
            Assert.AreEqual(1, clip.channels);
            Assert.Greater(clip.length, 1f);
        }

        static void Click(Transform root, string path) =>
            root.Find(path).GetComponent<M3Button>().Button.onClick.Invoke();
    }
}
