using System;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace CardboardXR.Demos
{
    internal static class AuraAudio
    {
        internal static AudioClip LoadClip(string message)
        {
            if (string.IsNullOrEmpty(message)) return null;
            using var hash = SHA256.Create();
            string key = BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(message)))
                .Replace("-", string.Empty).ToLowerInvariant();
            return Resources.Load<AudioClip>("AURA/Voice/" + key);
        }

        internal static string OutputProblem(AuraSpeechPort speech)
        {
            if (AudioListener.pause || AudioListener.volume <= 0) return "Loa đang tắt trong ứng dụng.";
            return speech?.MediaVolume() == 0 ? AuraSpeechPort.PlaybackProblem(AuraPlayback.Muted) : null;
        }

        internal static AudioSource AddSource(GameObject host)
        {
            var source = host.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0;
            return source;
        }

        internal static void BindClips(RectTransform root, AuraConsole console)
        {
            AudioSource source = null;
            console.BindSavedNarration(message =>
            {
                var clip = LoadClip(message);
                if (!clip) return false;
                if (!source) source = AddSource(root.gameObject);
                source.clip = clip;
                source.Play();
                return true;
            }, () => source && source.isPlaying, () =>
            {
                if (!source) return;
                source.Stop();
                source.clip = null;
            });
        }
    }
}
