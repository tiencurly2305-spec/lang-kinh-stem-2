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
        static readonly TimeSpan RequestBudget = TimeSpan.FromSeconds(8);
        static HttpClient client;
        static Uri endpoint;
        static string session;
        internal static bool LanEnabled => client != null;
        internal static int PairingRevision { get; private set; }

        internal static void ClearLan()
        {
            PairingRevision++;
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
            client = new HttpClient(handler) { Timeout = RequestBudget, MaxResponseContentBufferSize = 4096 };
            endpoint = new Uri(uri, "/ask");
            session = token;
            return true;
        }

        internal static async Task<string> Ask(string topic, CancellationToken token, string offlineAnswer = null)
        {
            string Fallback(string reason) => string.IsNullOrEmpty(offlineAnswer) ? reason :
                "Thẻ học liệu ngoại tuyến\n" + offlineAnswer + "\n" + reason;
            const string PairingChanged = "Phiên AURA đã đổi. Có thể hỏi lại trong phiên hiện tại.";
            var current = client;
            var address = endpoint;
            var bearer = session;
            try
            {
                if (token.IsCancellationRequested) return "";
                if (current == null || address == null)
                    return Fallback("AURA chưa ghép qua Wi-Fi.");
                using var request = new HttpRequestMessage(HttpMethod.Post, address);
                request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", bearer);
                request.Content = new StringContent(topic, Encoding.UTF8, "text/plain");
                using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
                var pending = current.SendAsync(request, limit.Token);
                var timeout = Task.Delay(RequestBudget, limit.Token);
                if (await Task.WhenAny(pending, timeout) != pending)
                {
                    limit.Cancel();
                    _ = DiscardReply(pending);
                    return token.IsCancellationRequested ? "" :
                        Fallback(ReferenceEquals(current, client) ? "Đã hết thời gian chờ." : PairingChanged);
                }
                using var response = await pending;
                limit.Cancel();
                if (token.IsCancellationRequested) return "";
                if (!ReferenceEquals(current, client)) return Fallback(PairingChanged);
                switch ((int)response.StatusCode)
                {
                    case 200:
                        var reply = await response.Content.ReadAsStringAsync();
                        if (token.IsCancellationRequested) return "";
                        if (!ReferenceEquals(current, client)) return Fallback(PairingChanged);
                        return string.IsNullOrWhiteSpace(reply) ? Fallback("Máy chủ chưa có câu trả lời.") : reply;
                    case 429: return Fallback("Đang giới hạn lượt hỏi. Có thể thử lại sau.");
                    case 403: return Fallback("Ghép lại phiên AURA trên laptop.");
                    case 400: return Fallback("Kiểm tra phiên bản bộ thẻ và cấu hình AURA.");
                    default: return Fallback("Máy chủ AURA chưa trả lời.");
                }
            }
            catch (OperationCanceledException)
            {
                if (token.IsCancellationRequested) return "";
                return Fallback(ReferenceEquals(current, client) ? "Đã hết thời gian chờ." : PairingChanged);
            }
            catch (Exception)
            {
                if (token.IsCancellationRequested) return "";
                return Fallback(ReferenceEquals(current, client) ? "Kiểm tra máy chủ AURA và kết nối Wi-Fi." : PairingChanged);
            }
        }
        static async Task DiscardReply(Task<HttpResponseMessage> pending)
        {
            try { (await pending.ConfigureAwait(false)).Dispose(); }
            catch (Exception) { /* Timeout or cancellation was already handled by the request owner. */ }
        }
    }
}
