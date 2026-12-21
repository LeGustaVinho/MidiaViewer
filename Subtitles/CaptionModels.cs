using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;

namespace MidiaViewer;

internal static class CaptionModels
{
    internal static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "MidiaViewer", "Models");
    const string Madlad = "google/madlad400-3b-mt/resolve/fa184c675da0b5c9e1c8694fccd4e12e2d422094/";
    record Asset(string Url, string Name, long Bytes, string Hash);
    static readonly Asset Whisper = new("ggerganov/whisper.cpp/resolve/5359861c739e955e79d9a303bcbc70fb988958b1/",
        "ggml-small.bin", 487601967, "1be3a9b2063867b937e64e2ec7483364a79917e157fa98c5d94b5c1fffea987b");
    static readonly Asset Large = new(Whisper.Url, "ggml-large-v3.bin", 3095033483,
        "64d182b440b98d5203c4f9bd541544d84c605196c4f7b845dfa11fb23594d1e2");
    static readonly Asset Qwen = new("Qwen/Qwen3-8B-GGUF/resolve/7c41481f57cb95916b40956ab2f0b139b296d974/",
        "Qwen3-8B-Q4_K_M.gguf", 5027783488, "d98cdcbd03e17ce47681435b5150e34c1417f50b5c0019dd560e4882c5745785");
    static readonly Asset DeepSeek = new("unsloth/DeepSeek-R1-0528-Qwen3-8B-GGUF/resolve/eb48357c179d34dbf515983f798dfb8752a0f261/",
        "DeepSeek-R1-0528-Qwen3-8B-Q4_K_M.gguf", 5027785216, "a86349a4180c4e6bb43f874c29c404fa2be3f90b15509bd6d86f697dba724ec1");
    static readonly Asset Silero = new("ggml-org/whisper-vad/resolve/9ffd54a1e1ee413ddf265af9913beaf518d1639b/",
        "ggml-silero-v6.2.0.bin", 885098, "2aa269b785eeb53a82983a20501ddf7c1d9c48e33ab63a41391ac6c9f7fb6987");
    static readonly Asset[] Translator = [
        new(Madlad,"tokenizer.json",16629031,"a2799ccc696b752ba00c34f58726bfe253a04921ceb6cfc620400f560474790b"),
        new(Madlad,"model-q4k.gguf",1654597280,"ea6e5531a3e95213c7f0635988d119e078a655c09306e47851e15d4c0c3f9c37")
    ];
    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(45) };

    internal static Task<string> Speech(bool high, Action<int> progress, CancellationToken ct) => Fetch(high ? Large : Whisper, progress, ct);
    internal static Task<string> Review(CaptionReviewer reviewer, Action<int> progress, CancellationToken ct) =>
        Fetch(reviewer switch
        {
            CaptionReviewer.Qwen => Qwen, CaptionReviewer.DeepSeek => DeepSeek,
            _ => throw new ArgumentException(nameof(reviewer))
        }, progress, ct);
    internal static Task<string> VoiceDetector(CancellationToken ct) => Fetch(Silero, _ => { }, ct);
    internal static async Task Translation(Action<int> progress, CancellationToken ct)
    {
        foreach (var asset in Translator)
            await Fetch(asset, n => progress(asset == Translator[0] ? n / 100 : 1 + n * 99 / 100), ct);
    }

    static async Task<bool> Valid(string path, Asset asset, CancellationToken ct)
    {
        if (!File.Exists(path) || new FileInfo(path).Length != asset.Bytes) return false;
        await using var file = File.OpenRead(path);
        return Convert.ToHexString(await SHA256.HashDataAsync(file, ct)).Equals(asset.Hash, StringComparison.OrdinalIgnoreCase);
    }

    static async Task<string> Fetch(Asset asset, Action<int> progress, CancellationToken ct)
    {
        Directory.CreateDirectory(Folder);
        var path = Path.Combine(Folder, asset.Name);
        if (await Valid(path, asset, ct)) return path;
        var part = path + ".part";
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                await using var output = new FileStream(part, FileMode.OpenOrCreate, FileAccess.Write, FileShare.None, 65536, true);
                if (output.Length > asset.Bytes) output.SetLength(0);
                output.Position = output.Length;
                if (output.Length == asset.Bytes) break;
                using var request = new HttpRequestMessage(HttpMethod.Get, "https://huggingface.co/" + asset.Url + asset.Name);
                if (output.Position > 0) request.Headers.Range = new RangeHeaderValue(output.Position, null);
                using var reply = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
                reply.EnsureSuccessStatusCode();
                if (reply.StatusCode == HttpStatusCode.OK) { output.SetLength(0); output.Position = 0; }
                else if (reply.Content.Headers.ContentRange?.From != output.Position) throw new InvalidDataException();
                await using var input = await reply.Content.ReadAsStreamAsync(ct);
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
                var buffer = new byte[131072];
                while (output.Position < asset.Bytes)
                {
                    timeout.CancelAfter(TimeSpan.FromSeconds(45));
                    int count = await input.ReadAsync(buffer, timeout.Token);
                    if (count == 0 || output.Position + count > asset.Bytes) throw new EndOfStreamException();
                    await output.WriteAsync(buffer.AsMemory(0, count), ct);
                    progress((int)(output.Position * 100 / asset.Bytes));
                }
                break;
            }
            catch (Exception ex) when (!ct.IsCancellationRequested && ex is HttpRequestException or IOException or OperationCanceledException)
            {
                if (attempt >= 3) throw new IOException(asset.Name, ex);
                await Task.Delay(1000 * (attempt + 1), ct);
            }
        }
        if (!await Valid(part, asset, ct))
        {
            File.Delete(part);
            throw new InvalidDataException(asset.Name);
        }
        File.Move(part, path, true);
        return path;
    }
}
