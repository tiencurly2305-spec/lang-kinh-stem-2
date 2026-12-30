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
            host = id.host;
            fingerprint = new byte[32];
            for (var i = 0; i < fingerprint.Length; i++)
                fingerprint[i] = byte.Parse(id.sha256.Substring(i * 2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            notBefore = from;
            notAfter = to;
        }

        // Discovery alone only permits the TLS handshake. No AURA trust until
        // both screens have confirmed the same session. Never persist a pin.
        static I10LanTrust approved;
        readonly string host;
        public static I10LanTrust Candidate(string host, string pin)
        {
            if (!System.Net.IPAddress.TryParse(host, out var ip) || ip.GetAddressBytes().Length != 4 ||
                pin == null || pin.Length != 64) return null;
            var b = ip.GetAddressBytes();
            if (!(b[0] == 10 || b[0] == 192 && b[1] == 168 || b[0] == 172 && b[1] >= 16 && b[1] <= 31)) return null;
            foreach (char c in pin) if (!Uri.IsHexDigit(c)) return null;
            var now = DateTimeOffset.UtcNow;
            return new I10LanTrust(new Identity { host = host, sha256 = pin }, now.AddMinutes(-1), now.AddMinutes(91));
        }
        public void ApproveForAura() => approved = this;
        public void Forget() { if (approved == this) approved = null; }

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
            if (port == 8788 && approved != null)
                return endpoint.Host == approved.host ? approved : null;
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
            if (!CryptographicOperations.FixedTimeEquals(actual, fingerprint)) return false;
            try
            {
                using var cert = new System.Security.Cryptography.X509Certificates.X509Certificate2(certificateDer);
                return now.UtcDateTime >= cert.NotBefore.ToUniversalTime() && now.UtcDateTime < cert.NotAfter.ToUniversalTime();
            }
            catch (CryptographicException) { return false; }
        }
    }
}


