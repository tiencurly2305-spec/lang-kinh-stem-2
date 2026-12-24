using System;
using System.Globalization;
using System.Security.Cryptography;
using UnityEngine;

namespace CardboardXR.Demos
{
    // Development identity for a specific classroom relay provisioned by this build.
    public sealed class I10LanTrust
    {
        [Serializable] sealed class Identity
        {
            public string host, sha256, notBefore, notAfter;
        }

        readonly byte[] fingerprint;
        readonly DateTimeOffset notBefore, notAfter;

        I10LanTrust(Identity id, DateTimeOffset from, DateTimeOffset to)
        {
            fingerprint = new byte[32];
            for (var i = 0; i < fingerprint.Length; i++)
                fingerprint[i] = byte.Parse(id.sha256.Substring(i * 2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            notBefore = from;
            notAfter = to;
        }

        static TextAsset LoadIdentity(int port)
        {
            if (port == 8788)
            {
                var auraIdentity = Resources.Load<TextAsset>("I10AuraLanIdentity");
                if (auraIdentity) return auraIdentity;
            }
            return Resources.Load<TextAsset>("I10LanIdentity");
        }

        public static string Address(int port)
        {
            var asset = LoadIdentity(port);
            if (!asset) return "";
            var id = JsonUtility.FromJson<Identity>(asset.text);
            return id == null || string.IsNullOrEmpty(id.host) ? "" : $"https://{id.host}:{port}";
        }

        public static I10LanTrust For(Uri endpoint, int port)
        {
            if (endpoint == null || endpoint.Scheme != Uri.UriSchemeHttps || endpoint.Port != port)
                return null;
            var asset = LoadIdentity(port);
            if (!asset) return null;
            var id = JsonUtility.FromJson<Identity>(asset.text);
            if (id == null || endpoint.Host != id.host || id.sha256?.Length != 64 ||
                !DateTimeOffset.TryParseExact(id.notBefore, "O", CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out var from) ||
                !DateTimeOffset.TryParseExact(id.notAfter, "O", CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out var to))
                return null;
            return new I10LanTrust(id, from, to);
        }

        public bool Match(byte[] certificateDer)
        {
            var now = DateTimeOffset.UtcNow;
            if (certificateDer == null || now < notBefore || now >= notAfter)
                return false;
            using var sha = SHA256.Create();
            var actual = sha.ComputeHash(certificateDer);
            return CryptographicOperations.FixedTimeEquals(actual, fingerprint);
        }
    }
}


