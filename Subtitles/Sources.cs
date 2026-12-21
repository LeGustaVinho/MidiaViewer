using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace MidiaViewer;

internal record CaptionSource(string Key, string Kind, string Name, string Language, string? File = null)
{
    public static CaptionSource External(string path) =>
        new("file-" + Convert.ToHexString(Encoding.UTF8.GetBytes(Path.GetFileName(path))), "srt",
            Path.GetFileName(path), "", path);
}

internal static class CaptionSources
{
    // Whisper short codes. MADLAD accepts a target prefix only and infers the source text.
    internal static readonly string[] Speech = ("en zh de es ru ko fr ja pt tr pl ca nl ar sv it id hi fi vi he uk el ms cs ro da hu ta no th ur hr bg lt la mi ml cy sk te fa lv bn sr az sl kn et mk br eu is hy ne mn bs kk sq sw gl mr pa si km sn yo so af oc ka be tg sd gu am yi lo uz fo ht ps tk nn mt sa lb my bo tl mg as tt haw ln ha ba jw su yue").Split(' ');
    internal static readonly string[] Targets = LoadTargets();
    static string[] LoadTargets()
    {
        using var reader = new StreamReader(typeof(CaptionSources).Assembly.GetManifestResourceStream("MidiaViewer.Subtitles.targets.txt")!);
        return reader.ReadToEnd().Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
    }

    internal static string LanguageName(string code)
    {
        try
        {
            var name = CultureInfo.GetCultureInfo(code.Replace('_', '-')).DisplayName;
            if (name != code && name.Length > 0) return name + " (" + code + ")";
        }
        catch (CultureNotFoundException) { }
        return code;
    }

    static readonly HashSet<string> Suffixes = new(Targets.Concat(Speech).Concat(
        CultureInfo.GetCultures(CultureTypes.NeutralCultures).Select(c => c.ThreeLetterISOLanguageName))
        .Concat(["forced", "sdh", "cc", "default", "original"]), StringComparer.OrdinalIgnoreCase);

    internal static bool Associated(string video, string path)
    {
        if (!Path.GetExtension(path).Equals(".srt", StringComparison.OrdinalIgnoreCase)) return false;
        string stem = Path.GetFileNameWithoutExtension(video), name = Path.GetFileNameWithoutExtension(path);
        if (name.Equals(stem, StringComparison.OrdinalIgnoreCase)) return true;
        if (!name.StartsWith(stem + ".", StringComparison.OrdinalIgnoreCase)) return false;
        return name[(stem.Length + 1)..].Split('.').All(tag =>
            Suffixes.Contains(tag) || Regex.IsMatch(tag, @"^[1-9][0-9]{0,3}$") ||
            (Regex.IsMatch(tag, @"^[a-zA-Z]{2,3}-[a-zA-Z]{2,4}$") && Suffixes.Contains(tag.Split('-')[0])));
    }

    internal static bool SafeSrt(string path)
    {
        var file = new FileInfo(path);
        return file.Exists && !file.Attributes.HasFlag(FileAttributes.ReparsePoint)
            && file.Length is > 0 and <= 16 * 1024 * 1024;
    }

    internal static Process Launch(string tool, params string[] args)
    {
        var start = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "SubtitleTools", tool + ".exe"))
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            StandardOutputEncoding = Encoding.UTF8,
            RedirectStandardError = true,
            RedirectStandardInput = tool == "midia-translate" || tool == "Reviewer/midia-review"
        };
        foreach (var arg in args) start.ArgumentList.Add(arg);
        if (start.RedirectStandardInput)
        {
            start.StandardInputEncoding = new UTF8Encoding(false);
            start.Environment["RAYON_NUM_THREADS"] = Math.Clamp(Environment.ProcessorCount / 2, 1, 12).ToString();
        }
        var process = Process.Start(start)!;
        process.ErrorDataReceived += (_, e) => Debug.WriteLine(e.Data);
        process.BeginErrorReadLine();
        return process;
    }

    internal static void Stop(Process p)
    {
        try { if (!p.HasExited) p.Kill(true); }
        catch (Exception ex) { Debug.WriteLine(ex.Message); }
    }

    static readonly SemaphoreSlim Probes = new(2);
    internal static async Task<List<CaptionSource>> List(string video, CancellationToken ct)
    {
        await Probes.WaitAsync(ct);
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(20));
            using var p = Launch("ffprobe", "-v", "error", "-protocol_whitelist", "file", "-show_entries",
                "stream=index,codec_type,codec_name,channels:stream_tags=language,title", "-of", "json", "-i", video);
            using var cancel = timeout.Token.Register(() => Stop(p));
            var json = await p.StandardOutput.ReadToEndAsync(timeout.Token);
            await p.WaitForExitAsync(timeout.Token);
            List<CaptionSource> sources = [];
            if (p.ExitCode == 0)
            {
                using var doc = JsonDocument.Parse(json);
                foreach (var track in doc.RootElement.GetProperty("streams").EnumerateArray())
                {
                    string kind = track.GetProperty("codec_type").GetString() ?? "";
                    if (kind != "audio" && kind != "subtitle") continue;
                    var codec = track.TryGetProperty("codec_name", out var c) ? c.GetString() : "";
                    if (kind == "subtitle" && codec is not ("subrip" or "ass" or "ssa" or "webvtt" or "mov_text" or "text" or "microdvd" or "sami" or "srt")) continue;
                    string Tag(string key) => track.TryGetProperty("tags", out var tags) && tags.TryGetProperty(key, out var tag) ? tag.GetString() ?? "" : "";
                    var id = track.GetProperty("index").GetInt32().ToString(CultureInfo.InvariantCulture);
                    var channels = track.TryGetProperty("channels", out var ch) ? ch.ToString() + "ch" : "";
                    var name = string.Join(" · ", new[] { "#" + id, Tag("language"), Tag("title"), channels, codec }.Where(t => !string.IsNullOrWhiteSpace(t)));
                    sources.Add(new(id, kind, name, Tag("language")));
                }
            }
            foreach (var path in Directory.EnumerateFiles(Path.GetDirectoryName(video)!, "*.srt"))
                if (Associated(video, path) && SafeSrt(path)) sources.Add(CaptionSource.External(path));
            return sources;
        }
        finally { Probes.Release(); }
    }
}
