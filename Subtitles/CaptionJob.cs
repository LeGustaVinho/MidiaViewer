using System.IO;
using System.Net;
using System.Runtime.Intrinsics.X86;
using System.Text;
using System.Text.RegularExpressions;

namespace MidiaViewer;

internal enum CaptionReviewer { Qwen, DeepSeek, Codex, Antigravity }

internal record CaptionState(string Stage, int Percent = -1, string? Name = null)
{
    public bool Finished => Stage is "done" or "cancelled" || Stage.StartsWith("error_");
}

internal sealed partial class CaptionJob
{
    static readonly object Gate = new();
    static readonly SemaphoreSlim Single = new(1);
    static readonly List<CaptionJob> Jobs = [];
    readonly CancellationTokenSource stop;
    readonly CancellationToken owner;
    readonly bool remote, high;
    readonly CaptionReviewer reviewer;
    internal bool UsedDraft { get; private set; }
    readonly Entry video;
    readonly CaptionSource source;
    readonly string from, to;
    readonly long videoStamp, fileStamp;
    public string Id { get; } = Guid.NewGuid().ToString("N");
    public string? Output { get; private set; }
    volatile CaptionState state = new("queued");
    public CaptionState State => state;
    public Task Completion { get; private set; } = Task.CompletedTask;
    public void Cancel() { try { stop.Cancel(); } catch (ObjectDisposedException) { } }

    CaptionJob(Entry video, CaptionSource source, string from, string to, CancellationToken lifetime, bool remote, bool high, CaptionReviewer reviewer)
    {
        this.video = video;
        this.source = source;
        this.from = from;
        this.to = to;
        this.remote = remote;
        this.high = high;
        this.reviewer = reviewer;
        owner = lifetime;
        videoStamp = File.GetLastWriteTimeUtc(video.Path).Ticks;
        fileStamp = source.File == null ? 0 : File.GetLastWriteTimeUtc(source.File).Ticks;
        stop = CancellationTokenSource.CreateLinkedTokenSource(lifetime);
    }

    internal static CaptionJob Start(Entry video, CaptionSource source, string from, string to, CancellationToken lifetime,
        bool remote = false, bool high = true, CaptionReviewer reviewer = CaptionReviewer.Qwen)
    {
        if (!Enum.IsDefined(reviewer) || (remote && reviewer is not (CaptionReviewer.Qwen or CaptionReviewer.DeepSeek)))
            throw new ArgumentException(nameof(reviewer));
        if (!high) reviewer = CaptionReviewer.Qwen;
        if ((from != "auto" && !(source.Kind == "audio" ? CaptionSources.Speech : CaptionSources.Targets).Contains(from))
            || (to != "original" && !CaptionSources.Targets.Contains(to))) throw new ArgumentException();
        lock (Gate)
        {
            var match = Jobs.Find(j => j.owner == lifetime && j.video.Path == video.Path && j.source == source &&
                j.from == from && j.to == to && j.high == high && j.reviewer == reviewer && j.remote == remote && !j.stop.IsCancellationRequested);
            if (match != null) return match;
            if (Jobs.Count >= 4) throw new InvalidOperationException();
            var job = new CaptionJob(video, source, from, to, lifetime, remote, high, reviewer);
            Jobs.Add(job);
            job.Completion = Task.Run(job.Run);
            return job;
        }
    }

    void CheckFiles()
    {
        if ((remote && !SharedCatalog.SafeFile(video)) ||
            new FileInfo(video.Path).Length != video.Bytes || File.GetLastWriteTimeUtc(video.Path).Ticks != videoStamp ||
            (source.File != null && (!CaptionSources.SafeSrt(source.File) || File.GetLastWriteTimeUtc(source.File).Ticks != fileStamp)))
            throw new IOException();
    }

    async Task Run()
    {
        var ct = stop.Token;
        var failure = "error_source";
        try
        {
            await Single.WaitAsync(ct);
            try
            {
                ct.ThrowIfCancellationRequested();
                CheckFiles();
                List<Cue> cues;
                if (source.Kind == "audio")
                {
                    failure = "error_download";
                    state = new("checking");
                    var detector = await CaptionModels.VoiceDetector(ct);
                    async Task<List<Cue>> Recognize(bool large)
                    {
                        failure = "error_download";
                        var model = await CaptionModels.Speech(large, n => state = new(large ? "large_download" : "speech_download", n), ct);
                        failure = "error_speech";
                        try { return await Transcribe(model, detector, true, ct); }
                        catch (Exception e) when (!ct.IsCancellationRequested && e is not IOException)
                        {
                            state = new("retry_cpu");
                            return await Transcribe(model, detector, false, ct);
                        }
                    }
                    try { cues = await Recognize(high); }
                    catch (Exception e) when (high && !ct.IsCancellationRequested && (failure == "error_download" || e is not IOException))
                    {
                        cues = await Recognize(false);
                    }
                }
                else
                {
                    state = new("extract");
                    cues = await Extract(ct);
                }
                if (cues.Count == 0) { state = new("error_empty"); return; }
                var pending = Enumerable.Range(0, cues.Count).Where(i => NeedsTranslation(cues[i], from, to)).ToArray();
                if (pending.Length > 0)
                {
                    if (!Avx2.IsSupported || !Fma.IsSupported) { state = new("error_cpu"); return; }
                    failure = "error_download";
                    state = new("checking");
                    await CaptionModels.Translation(n => state = new("translation_download", n), ct);
                    failure = "error_translation";
                    await Translate(cues, pending, ct);
                }
                if (high && (source.Kind == "audio" || pending.Length > 0))
                    await Review(cues, ct);
                failure = "error_save";
                CheckFiles();
                string result = to == "original" ? Language(cues[0], from) : to;
                if (to == "original" && cues.Any(c => Language(c, from) != result)) result = "original";
                if (!CaptionSources.Targets.Contains(result) && !CaptionSources.Speech.Contains(result)) result = "original";
                // Opening a matching sidecar in its original language must not create a copy on every viewing.
                var existing = source.File;
                if (existing != null && (to == "original" || from == to) &&
                    Path.GetDirectoryName(existing) == Path.GetDirectoryName(video.Path) && CaptionSources.Associated(video.Path, existing))
                    Output = existing;
                else Output = await Save(video.Path, result, cues, ct);
                state = new("done", 100, Path.GetFileName(Output));
            }
            finally { Single.Release(); }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine(ex);
            state = new(ct.IsCancellationRequested ? "cancelled" : failure);
        }
        finally
        {
            lock (Gate) Jobs.Remove(this);
            stop.Dispose();
        }
    }

    internal record Cue(TimeSpan Start, TimeSpan End, string Text, string? Language = null,
        string? Transcript = null, string? Spoken = null, string? Alternative = null);
    static string Language(Cue cue, string from) => (cue.Language ?? from) switch
    {
        "jw" => "jv", "tl" => "fil", var code => code
    };

    static readonly Regex Han = new(@"[\u3400-\u9fff\uf900-\ufaff]");
    internal static bool NeedsTranslation(Cue cue, string from, string to) =>
        to != "original" && (Language(cue, from) != to ||
            (to == "en" && cue.Language != null && Han.IsMatch(cue.Text)));

    static readonly Regex Timestamp = new(@"^\s*(\d{1,4}:\d\d:\d\d)[,.](\d{3})\s*-->\s*(\d{1,4}:\d\d:\d\d)[,.](\d{3})(?:\s.*)?$");
    internal static List<Cue> Parse(string srt)
    {
        List<Cue> cues = [];
        using var reader = new StringReader(srt.TrimStart('\uFEFF'));
        while (reader.ReadLine() is { } line)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            if (int.TryParse(line, out _)) line = reader.ReadLine() ?? "";
            var m = Timestamp.Match(line);
            if (!m.Success) throw new InvalidDataException();
            TimeSpan Time(int i)
            {
                var parts = m.Groups[i].Value.Split(':').Select(int.Parse).ToArray();
                if (parts[1] >= 60 || parts[2] >= 60) throw new InvalidDataException();
                return new TimeSpan(0, parts[0], parts[1], parts[2], int.Parse(m.Groups[i + 1].Value));
            }
            var start = Time(1);
            var end = Time(3);
            var body = new StringBuilder();
            while (reader.ReadLine() is { } row && !string.IsNullOrWhiteSpace(row)) body.AppendLine(row);
            var text = body.ToString().Trim();
            if (text.Length > 0 && end > start) cues.Add(new(start, end, text));
        }
        return cues;
    }

    async Task<List<Cue>> Extract(CancellationToken ct)
    {
        if (source.File != null)
            return Parse(await File.ReadAllTextAsync(source.File, new UTF8Encoding(false, true), ct));
        using var p = CaptionSources.Launch("ffmpeg", "-v", "error", "-nostdin", "-protocol_whitelist", "file",
            "-i", video.Path, "-map", "0:" + source.Key, "-f", "srt", "pipe:1");
        using var cancel = ct.Register(() => CaptionSources.Stop(p));
        var data = await p.StandardOutput.ReadToEndAsync(ct);
        await p.WaitForExitAsync(ct);
        if (p.ExitCode != 0) throw new InvalidDataException();
        return Parse(data);
    }

    // Speech and translation models sometimes emit HTML entities as literal text.
    // Clean generated cues only. Imported SRTs keep their formatting and line breaks.
    internal static string CleanGeneratedText(string text)
    {
        if (text.Contains('&'))
        {
            text = WebUtility.HtmlDecode(text);
            if (text.Contains('&')) text = WebUtility.HtmlDecode(text);
        }
        // Encoded line breaks must not introduce new SRT records.
        text = Regex.Replace(text, @"\s+", " ").Trim();
        if (text.Contains('"'))
        {
            // A model can produce two opening and two closing quotes around a title.
            text = Regex.Replace(text, "\" ?\" *([^\"\\n]+?) *\" ?\"", "\"$1\"");
            text = Regex.Replace(text, "(?<!\\w)\" *([^\"]+?) *\"(?!\\w)", "\"$1\"");
        }
        return Regex.Replace(text, @" +([.,…])(?=\s|$)", "$1");
    }

    internal static async Task<string> Save(string video, string lang, List<Cue> cues, CancellationToken ct)
    {
        static string Stamp(TimeSpan t) => FormattableString.Invariant($"{(int)t.TotalHours:00}:{t.Minutes:00}:{t.Seconds:00},{t.Milliseconds:000}");
        var stem = Path.Combine(Path.GetDirectoryName(video)!, Path.GetFileNameWithoutExtension(video) + "." + lang);
        string tmp = Path.Combine(Path.GetDirectoryName(video)!, Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            await using (var writer = new StreamWriter(new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, true), new UTF8Encoding(false)))
            {
                int number = 0;
                foreach (var cue in cues)
                {
                    ct.ThrowIfCancellationRequested();
                    await writer.WriteAsync($"{++number}\r\n{Stamp(cue.Start)} --> {Stamp(cue.End)}\r\n{cue.Text}\r\n\r\n");
                }
            }
            for (int n = 1; n <= 9999; n++)
            {
                ct.ThrowIfCancellationRequested();
                var path = stem + (n == 1 ? "" : "." + n) + ".srt";
                try { File.Move(tmp, path); return path; }
                catch (IOException) when (File.Exists(path)) { }
            }
            throw new IOException();
        }
        finally { File.Delete(tmp); }
    }
}
