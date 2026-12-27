using System;
using System.Net.Http;
using System.Net.Security;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace CardboardXR.Demos
{
    internal static class AuraBridge
    {
        static HttpClient client;
        static Uri endpoint;
        static string session;
        internal static bool LanEnabled => client != null;

        internal static void ClearLan()
        {
            var previous = client;
            endpoint = null;
            session = null;
            client = null;
            previous?.Dispose();
        }

        internal static bool ConfigureLan(string origin,string token,bool optedIn)
        {
            ClearLan();
            if(!optedIn || string.IsNullOrEmpty(token) || token.Length<32 ||
                !Uri.TryCreate(origin, UriKind.Absolute,out var uri) || uri.Scheme!="https" ||
                uri.Port!=8788 || uri.UserInfo!="" || uri.AbsolutePath!="/" || uri.Query!="" || uri.Fragment!="" ||
                !System.Net.IPAddress.TryParse(uri.Host,out var ip)) return false;
            var a=ip.GetAddressBytes();
            if(a.Length!=4 || !(a[0]==10 || a[0]==192 && a[1]==168 || a[0]==172 && a[1]>=16 && a[1]<=31)) return false;
            var trust = I10LanTrust.For(uri, 8788);
            if (trust == null) return false;
            var handler = new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false };
            handler.ServerCertificateCustomValidationCallback = (request, cert, chain, errors) =>
                request.RequestUri.Host == uri.Host && request.RequestUri.Port == uri.Port &&
                (errors & (SslPolicyErrors.RemoteCertificateNameMismatch | SslPolicyErrors.RemoteCertificateNotAvailable)) == 0 &&
                cert != null && trust.Match(cert.GetRawCertData());
            client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(18), MaxResponseContentBufferSize = 4096 };
            endpoint = new Uri(uri, "/ask");
            session = token;
            return true;
        }

        internal static async Task<string> Ask(string topic, CancellationToken token, string offlineAnswer = null)
        {
            string Fallback(string reason) => string.IsNullOrEmpty(offlineAnswer) ? reason :
                "Thẻ học liệu ngoại tuyến\n" + offlineAnswer + "\n" + reason;
            try
            {
                if (token.IsCancellationRequested) return "";
                var current = client;
                if (current == null || endpoint == null)
                    return Fallback("AURA chưa ghép qua Wi-Fi.");
                using var request = new HttpRequestMessage(HttpMethod.Post, endpoint);
                request.Headers.Authorization=new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer",session);
                request.Content = new StringContent(topic, Encoding.UTF8, "text/plain");
                using var response = await current.SendAsync(request, token);
                switch ((int)response.StatusCode)
                {
                    case 200:
                        var reply = await response.Content.ReadAsStringAsync();
                        return string.IsNullOrWhiteSpace(reply) ? Fallback("Máy chủ chưa có câu trả lời.") : reply;
                    case 429: return Fallback("Đang giới hạn lượt hỏi. Có thể thử lại sau.");
                    case 403: return Fallback("Ghép lại phiên AURA trên laptop.");
                    case 400: return Fallback("Kiểm tra phiên bản bộ thẻ và cấu hình AURA.");
                    default: return Fallback("Máy chủ AURA chưa trả lời.");
                }
            }
            catch (OperationCanceledException) { return token.IsCancellationRequested ? "" : Fallback("Đã hết thời gian chờ."); }
            catch (Exception) { return Fallback("Kiểm tra máy chủ AURA và kết nối Wi-Fi."); }
        }
    }
}
