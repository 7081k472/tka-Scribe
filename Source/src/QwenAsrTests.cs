using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;

namespace TkaScribe;
// Qwen3-ASR is tested without the real weights: options, response cleanup and the HTTP client against a simulated local server.
// Real-weight behaviour (accuracy, speed) is NOT covered here; it was checked by hand on 2026-11-16 (see models/qwen3-asr-MODEL-CARD.md).
internal static class QwenAsrTests
{
    internal static void Run(){
        void Check(bool value,string message){if(!value)throw new Exception(message);}
        var config=new ModelOptions{SelectedModel="qwen3-asr"};config.Validate();
        Check(Models.IsQwenAsr("qwen3-asr")&&Models.IsChunked("qwen3-asr")&&Models.IsChunked("whisper")&&!Models.IsChunked("parakeet")&&!Models.IsWhisper("qwen3-asr"),"Qwen3-ASR is a chunked model but not a Whisper translation model");
        Check(config.TranslationOptions.WindowSeconds==10&&config.TranslationOptions.EndpointSilenceMs==1000&&config.Whisper.WindowSeconds==6,"Qwen3-ASR has its own window defaults");
        var restored=JsonSerializer.Deserialize<ModelOptions>(JsonSerializer.Serialize(config))!;restored.Validate();Check(restored.SelectedModel=="qwen3-asr"&&restored.QwenAsr.WindowSeconds==10,"Qwen3-ASR selection survives settings reload");
        var package=ModelStore.Get("qwen3-asr");Check(package.Kind==ModelStore.Recognition&&package.Files.Length==3&&package.Files[0].Name=="Qwen3-ASR-1.7B-Q8_0.gguf"&&package.Files[1].Name.StartsWith("mmproj-")&&package.Files.All(f=>f.Sha256.Length==64&&f.Url.StartsWith("https://huggingface.co/")),"Qwen3-ASR package lists weights, projector and VAD with checksums");
        Check(Models.Name("qwen3-asr")=="Qwen3-ASR 1.7B"&&Models.IdFor(Models.PathFor("qwen3-asr"))=="qwen3-asr"&&!ModelCatalog.Get("qwen3-asr").Translates&&ModelCatalog.Get("qwen3-asr").Output=="Original language","Qwen3-ASR identity and original-language output");
        Check(QwenAsrClient.CleanText("language German<asr_text>Guten Tag.")=="Guten Tag."&&QwenAsrClient.CleanText("  Hello there ")=="Hello there"&&QwenAsrClient.CleanText("language None<asr_text>")==""&&QwenAsrClient.CleanText("[BLANK_AUDIO]")=="","Qwen3-ASR response prefix and markers are removed");
        // Simulated server: checks the request shape and answers like llama-server.
        using var listener=new HttpListener();int port=Free();listener.Prefixes.Add($"http://127.0.0.1:{port}/");listener.Start();string? seen=null;
        var serve=Task.Run(()=>{var context=listener.GetContext();using var reader=new StreamReader(context.Request.InputStream,Encoding.Latin1);seen=context.Request.HttpMethod+" "+context.Request.Url!.AbsolutePath+" "+context.Request.ContentType+" "+reader.ReadToEnd();
            var body=Encoding.UTF8.GetBytes("{\"text\":\"language English<asr_text>Hello from the fake server.\"}");context.Response.ContentType="application/json";context.Response.OutputStream.Write(body);context.Response.Close();});
        using var client=new QwenAsrClient(new HttpClient(new HttpClientHandler{UseProxy=false}){BaseAddress=new Uri($"http://127.0.0.1:{port}/")});
        string text=client.TranscribeAsync(new float[16000]).GetAwaiter().GetResult();serve.Wait(5000);
        Check(text=="Hello from the fake server."&&seen!=null&&seen.StartsWith("POST /v1/audio/transcriptions multipart/form-data")&&seen.Contains("RIFF")&&seen.Replace("\"","").Contains("name=model")&&seen.Replace("\"","").Contains("name=response_format"),"Qwen3-ASR client sends a WAV multipart request and reads the text");
    }
    static int Free(){var l=new System.Net.Sockets.TcpListener(IPAddress.Loopback,0);l.Start();int p=((IPEndPoint)l.LocalEndpoint).Port;l.Stop();return p;}
}
