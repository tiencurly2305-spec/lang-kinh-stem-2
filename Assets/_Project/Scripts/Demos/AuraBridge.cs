using System;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace CardboardXR.Demos
{
    internal static class AuraBridge
    {
        static readonly Lazy<HttpClient> Client = new(() => new HttpClient(
            new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false }) {
                Timeout = TimeSpan.FromSeconds(40), MaxResponseContentBufferSize = 4096
            });

        internal static async Task<string> Ask(string topic, CancellationToken token)
        {
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, "http://127.0.0.1:8787/ask");
                request.Headers.Add("X-Aura", "university-1");
                request.Content = new StringContent(topic, Encoding.UTF8, "text/plain");
                using var response = await Client.Value.SendAsync(request, token);
                switch ((int)response.StatusCode)
                {
                    case 200: return "Gemini · Tham khảo\n" + await response.Content.ReadAsStringAsync();
                    case 429: return "Đang giới hạn lượt hỏi. Thử lại sau hoặc xem lời giải.";
                    case 403: return "Kiểm tra quyền API trên laptop.";
                    case 400: return "Kiểm tra phiên bản bộ thẻ và cấu hình Gemini.";
                    default: return "Gemini chưa trả lời. Ông có thể xem lời giải có sẵn.";
                }
            }
            catch (OperationCanceledException) { return "Đã hết thời gian chờ."; }
            catch (Exception) { return "Kiểm tra máy chủ AURA và kết nối USB. Lời giải có sẵn vẫn dùng được."; }
        }
    }
}
