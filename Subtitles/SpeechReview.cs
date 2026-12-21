using System.IO;
using System.Text.RegularExpressions;
using Whisper.net;

namespace MidiaViewer;

internal sealed partial class CaptionJob
{
    const int Rate = 16000;
    static TimeSpan At(long samples) => TimeSpan.FromTicks(samples * (TimeSpan.TicksPerSecond / Rate));
    static int Sample(TimeSpan time) => (int)(time.Ticks / (TimeSpan.TicksPerSecond / Rate));
    static readonly Regex Annotation = new(@"^(?:\[[^\]]*\]|\([^)]*\)|=.+?=)$");
    readonly record struct Region(int Start, int End);

    // Keep a whole utterance for the next read when it crosses the buffer boundary.
    // The overlap is consumed only once. All offsets are counts of PCM samples.
    internal static int Cut(int samples, IReadOnlyList<VadSegmentData> speech)
    {
        int limit = samples - Rate;
        foreach (var s in speech)
            if (Sample(s.Start) < limit && Sample(s.End) >= limit)
                return Math.Max(samples / 2, Sample(s.Start));
        return limit;
    }

    static List<Region> Windows(IReadOnlyList<VadSegmentData> speech, int limit)
    {
        var result = new List<Region>();
        foreach (var s in speech)
        {
            int start = Math.Max(0, Sample(s.Start)), end = Math.Min(limit, Sample(s.End));
            if (start >= end) continue;
            if (result.Count > 0 && start - result[^1].End < Rate * 2 && end - result[^1].Start <= Rate * 24)
                result[^1] = result[^1] with { End = end };
            else result.Add(new(start, end));
        }
        return result;
    }

    static string DetectLanguage(WhisperProcessor processor, float[] audio, List<Region> regions, CancellationToken ct)
    {
        // Vote using speech, not the opening music or the silence between lines.
        var scores = new Dictionary<string, float>();
        foreach (var region in regions.OrderByDescending(r => r.End - r.Start).Take(3))
        {
            ct.ThrowIfCancellationRequested();
            var (code, confidence) = processor.DetectLanguageWithProbability(audio.AsSpan(region.Start, region.End - region.Start), []);
            if (!string.IsNullOrEmpty(code)) scores[code] = scores.GetValueOrDefault(code) + confidence;
        }
        return scores.Count == 0 ? "auto" : scores.MaxBy(x => x.Value).Key;
    }

    internal static bool Repeated(IReadOnlyList<Cue> cues)
    {
        for (int i = 2; i < cues.Count; i++)
        {
            if (cues[i].Text == cues[i-1].Text && cues[i].Text == cues[i-2].Text) return true;
            if (i >= 5 && cues[i].Text == cues[i-2].Text && cues[i].Text == cues[i-4].Text &&
                cues[i-1].Text == cues[i-3].Text && cues[i-1].Text == cues[i-5].Text) return true;
        }
        return cues.Any(c => Loop.IsMatch(c.Text));
    }

    sealed record Reading(List<Cue> Cues, double Confidence, double Coverage)
    {
        public bool Suspect => Coverage < .78 || Confidence < .55 || Repeated(Cues);
        public double Score => Coverage + Confidence - (Repeated(Cues) ? 1 : 0);
    }

    static async Task<Reading> ReadSpeech(WhisperProcessor processor, ReadOnlyMemory<float> audio,
        TimeSpan origin, IReadOnlyList<VadSegmentData> speech, string language, CancellationToken ct)
    {
        List<Cue> lines = [];
        var end = origin + At(audio.Length);
        double confidence = 0;
        await foreach (var segment in processor.ProcessAsync(audio, ct))
        {
            string text = CleanGeneratedText(segment.Text);
            if (text.Length == 0 || Annotation.IsMatch(text) || !text.Any(char.IsLetterOrDigit)) continue;
            var start = origin + segment.Start;
            if (lines.Count > 0 && start < lines[^1].End) start = lines[^1].End;
            var finish = origin + segment.End;
            if (finish > end) finish = end;
            if (start >= finish) continue;
            lines.Add(new(start, finish, text, language == "auto" ? segment.Language : language));
            confidence += segment.Probability;
        }
        double spoken = 0, covered = 0;
        foreach (var s in speech)
        {
            var left = s.Start > origin ? s.Start : origin;
            var right = s.End < end ? s.End : end;
            if (right <= left) continue;
            spoken += (right - left).TotalSeconds;
            foreach (var line in lines)
                covered += Math.Max(0, (Math.Min(right.Ticks, line.End.Ticks) - Math.Max(left.Ticks, line.Start.Ticks)) / (double)TimeSpan.TicksPerSecond);
        }
        return new(lines, confidence / Math.Max(lines.Count, 1), covered / Math.Max(spoken, .001));
    }

    // Assign each hypothesis once. A translation may span several original lines or
    // split one line. Do not duplicate the original when two translations touch it.
    internal static string[] Align(List<Cue> lines, List<Cue> hypotheses)
    {
        var result = new string[lines.Count];
        foreach (var h in hypotheses)
        {
            int best = -1;
            long overlap = 0;
            for (int i = 0; i < lines.Count; i++)
            {
                long duration = Math.Min(lines[i].End.Ticks, h.End.Ticks) - Math.Max(lines[i].Start.Ticks, h.Start.Ticks);
                if (duration > overlap) { best = i; overlap = duration; }
            }
            if (best >= 0) result[best] = string.IsNullOrEmpty(result[best]) ? h.Text : result[best] + " " + h.Text;
        }
        return result;
    }

    // Beam search may emit one sentence covering the entire audio window. Align the
    // characters first so that an alternative can never bring a whole scene into one cue.
    internal static string[] AlignMandarin(List<Cue> lines, IEnumerable<string> alternative)
    {
        static string Words(string s) => new(s.Where(char.IsLetterOrDigit).ToArray());
        var parts = lines.Select(c => Words(c.Text)).ToArray();
        string a = string.Concat(parts), b = Words(string.Concat(alternative));
        var result = new string[parts.Length];
        if (a.Length == 0 || b.Length == 0 || a.Length > 512 || b.Length > 512) return result;
        var cost = new int[a.Length + 1, b.Length + 1];
        for (int i = 0; i <= a.Length; i++) cost[i,0] = i;
        for (int j = 0; j <= b.Length; j++) cost[0,j] = j;
        for (int i = 1; i <= a.Length; i++)
            for (int j = 1; j <= b.Length; j++)
                cost[i,j] = Math.Min(cost[i-1,j-1] + (a[i-1] == b[j-1] ? 0 : 1),
                    Math.Min(cost[i-1,j], cost[i,j-1]) + 1);
        int x = a.Length, y = b.Length;
        for (int k = parts.Length - 1; k >= 0; k--)
        {
            int start = x - parts[k].Length, end = y;
            while (x > start)
            {
                if (y > 0 && cost[x,y] == cost[x-1,y-1] + (a[x-1] == b[y-1] ? 0 : 1)) { x--; y--; }
                else if (cost[x,y] == cost[x-1,y] + 1) x--;
                else y--;
            }
            if (k == 0) y = 0;
            if (Math.Abs(end - y - parts[k].Length) <= Math.Max(2, parts[k].Length / 3))
                result[k] = b[y..end];
        }
        return result;
    }

    async Task<List<Cue>> Transcribe(string model, string detector, bool gpu, CancellationToken ct)
    {
        state = new("speech", 0);
        using var factory = WhisperFactory.FromPath(model, new WhisperFactoryOptions { UseGpu = gpu });
        using var vadFactory = WhisperVadFactory.FromPath(detector);
        using var vad = vadFactory.CreateBuilder().WithUseGpu(false).WithThreads(1).WithThreshold(.35f)
            .WithSpeechPadding(TimeSpan.FromMilliseconds(240)).WithMinSpeechDuration(TimeSpan.FromMilliseconds(150))
            .WithMinSilenceDuration(TimeSpan.FromMilliseconds(450)).WithMaxSpeechDuration(TimeSpan.FromSeconds(18))
            .WithSamplesOverlap(TimeSpan.Zero).Build();
        WhisperProcessor CreateProcessor(bool review, bool english = false)
        {
            var builder = factory.CreateBuilder().WithNoContext().WithProbabilities().WithTokenTimestamps().WithMaxSegmentLength(84).SplitOnWord();
            if (english) builder.WithTranslate();
            if (review) builder.WithBeamSearchSamplingStrategy(b => b.WithBeamSize(3));
            return builder.Build();
        }
        using var processor = CreateProcessor(false);
        using var reviewer = CreateProcessor(true);
        using var english = to == "en" && from != "en" ? CreateProcessor(false, true) : null;
        using var p = CaptionSources.Launch("ffmpeg", "-v", "error", "-nostdin", "-protocol_whitelist", "file",
            "-i", video.Path, "-map", "0:" + source.Key, "-af", "aresample=16000:async=1:first_pts=0",
            "-ac", "1", "-ar", "16000", "-f", "f32le", "pipe:1");
        using var cancel = ct.Register(() => CaptionSources.Stop(p));
        var cues = new List<Cue>();
        var audio = new float[Rate * 300];
        var buffer = new byte[audio.Length * sizeof(float)];
        long offset = 0, length = video.Metadata?.Milliseconds ?? 0;
        int carried = 0;
        void Progress(string stage, int position) => state = new(stage, length <= 0 ? -1 :
            (int)Math.Min(99, At(offset + position).TotalMilliseconds * 100 / length));
        try
        {
            while (true)
            {
                Progress("speech", 0);
                int wanted = (audio.Length - carried) * sizeof(float);
                int bytes = await p.StandardOutput.BaseStream.ReadAtLeastAsync(buffer.AsMemory(0, wanted), wanted, false, ct);
                if (bytes % sizeof(float) != 0) throw new InvalidDataException();
                Buffer.BlockCopy(buffer, 0, audio, carried * sizeof(float), bytes);
                int samples = carried + bytes / sizeof(float);
                if (samples == 0) break;
                bool last = bytes < wanted;
                var speech = await vad.DetectSpeechAsync(audio.AsMemory(0, samples), ct);
                int consumed = last ? samples : Cut(samples, speech);
                var regions = Windows(speech, consumed);
                if (regions.Count > 0)
                {
                    string language = from == "auto" ? DetectLanguage(processor, audio, regions, ct) : from;
                    processor.ChangeLanguage(language);
                    reviewer.ChangeLanguage(language);
                    english?.ChangeLanguage(language);
                    // A second decoding with punctuation and simplified script provides
                    // independent evidence for Mandarin homophones, without a title-specific vocabulary.
                    using var mandarin = high && language == "zh" ? factory.CreateBuilder().WithLanguage("zh")
                        .WithPrompt("以下是简体中文影视对白，包含标点符号。").WithNoContext()
                        .WithBeamSearchSamplingStrategy(b => b.WithBeamSize(4)).Build() : null;
                    foreach (var region in regions)
                    {
                        ct.ThrowIfCancellationRequested();
                        Progress("speech", region.Start);
                        var memory = audio.AsMemory(region.Start, region.End - region.Start);
                        var reading = await ReadSpeech(processor, memory, At(region.Start), speech, language, ct);
                        Progress("speech_review", region.End);
                        if (reading.Suspect)
                        {
                            var alternative = await ReadSpeech(reviewer, memory, At(region.Start), speech, language, ct);
                            if (alternative.Score > reading.Score) reading = alternative;
                        }
                        if (mandarin != null)
                        {
                            var second = await ReadSpeech(mandarin, memory, At(region.Start), speech, language, ct);
                            var alternatives = AlignMandarin(reading.Cues, second.Cues.Select(c => c.Text));
                            for (int i = 0; i < alternatives.Length; i++)
                                if (!string.IsNullOrEmpty(alternatives[i]) && alternatives[i] != reading.Cues[i].Text)
                                    reading.Cues[i] = reading.Cues[i] with { Alternative = alternatives[i] };
                        }
                        // Check direct English against the reviewed source. When it loses
                        // dialogue or repeats, keep the source for the text translator.
                        if (english != null && language != "en")
                        {
                            Progress("translation_review", region.End);
                            var translated = await ReadSpeech(english, memory, At(region.Start), speech, "en", ct);
                            if (translated.Cues.Count > 0 && !Repeated(translated.Cues) &&
                                translated.Coverage >= reading.Coverage - .12 &&
                                !translated.Cues.Any(c => Han.IsMatch(c.Text)))
                            {
                                if (!high || reading.Cues.Count == 0) reading = translated;
                                else
                                {
                                    var drafts = Align(reading.Cues, translated.Cues);
                                    // When English combines two lines, map in the other direction.
                                    // If neither pairing covers every line, translate from text.
                                    if (drafts.All(s => !string.IsNullOrEmpty(s)))
                                        for (int i = 0; i < drafts.Length; i++)
                                        {
                                            var line = reading.Cues[i];
                                            reading.Cues[i] = line with { Text = drafts[i], Language = "en",
                                                Transcript = line.Text, Spoken = language };
                                        }
                                    else
                                    {
                                        var originals = Align(translated.Cues, reading.Cues);
                                        var second = Align(translated.Cues, reading.Cues.Where(c => c.Alternative != null)
                                            .Select(c => c with { Text = c.Alternative! }).ToList());
                                        if (originals.All(s => !string.IsNullOrEmpty(s)))
                                        {
                                            for (int i = 0; i < originals.Length; i++)
                                                translated.Cues[i] = translated.Cues[i] with { Transcript = originals[i],
                                                    Alternative = second[i], Spoken = language };
                                            reading = translated;
                                        }
                                    }
                                }
                            }
                        }
                        var time = At(offset);
                        foreach (var cue in reading.Cues)
                            cues.Add(cue with { Start = time + cue.Start, End = time + cue.End });
                    }
                }
                offset += consumed;
                if (last) break;
                carried = samples - consumed;
                Array.Copy(audio, consumed, audio, 0, carried);
            }
            await p.WaitForExitAsync(ct);
            if (p.ExitCode != 0) throw new IOException();
        }
        finally { CaptionSources.Stop(p); }
        return cues;
    }
}
