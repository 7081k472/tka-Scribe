using System.Net.Http;
namespace TkaScribe;

// HTTP client for the local model servers (llama-server, whisper-server) on 127.0.0.1. Every request uses a fresh connection:
// the servers close an idle keep-alive connection on their own, and a request that the client sends on such a pooled connection
// at that moment fails with "response ended prematurely" although the server is fine. Measured 2026-11-21 with the translation
// server: a streaming client failed after 34 requests (408 s) while llama-server kept running; the app then restarted the model and,
// after two of these in a row, moved the translation to the CPU for the rest of the meeting. Connecting over loopback costs well
// under a millisecond.
internal static class LocalHttp
{
    internal static HttpClient Create(string baseAddress,TimeSpan timeout){
        var http=new HttpClient(new HttpClientHandler{UseProxy=false,AllowAutoRedirect=false}){BaseAddress=new Uri(baseAddress),Timeout=timeout};
        http.DefaultRequestHeaders.ConnectionClose=true;return http;
    }
}
