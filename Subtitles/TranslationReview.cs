using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace MidiaViewer;

internal sealed partial class CaptionJob
{
    static readonly Regex Number = new(@"\p{Nd}+");
    static readonly Regex Loop = new(@"(?:^|\s)([\p{L}\p{M}-]{2,})(?:\s+\1){3,}(?:\s|$)", RegexOptions.IgnoreCase);

    // Prefer the contextual reading for fragments, but don't let a model move
    // numbers, leave source script behind, or collapse two different lines.
    static int TranslationIssues(string source, string text, string target)
    {
        if (string.IsNullOrWhiteSpace(text) || (source.Any(char.IsLetter) && !text.Any(char.IsLetter))) return 100;
        int issues = 0;
        if (target is ("pt" or "en" or "es" or "fr" or "it" or "de") && Han.IsMatch(text)) issues += 8;
        if (!Number.Matches(source).Select(m => m.Value).SequenceEqual(Number.Matches(text).Select(m => m.Value))) issues += 3;
        if (text.Length > 6 * source.Length + 24 || text.Length * 8 < source.Length) issues += 3;
        if (source == text && source.Length > 10) issues++;
        if (Loop.IsMatch(text) && !Loop.IsMatch(source)) issues += 6;
        return issues;
    }

    internal static string[] ReviewGroup(string[] source, string[] draft, string candidate, string target)
    {
        var parts = candidate.Split('|', StringSplitOptions.TrimEntries);
        if (parts.Length != source.Length || parts.Any(string.IsNullOrWhiteSpace)) return draft;
        int before = 0, after = 0;
        for (int i = 0; i < parts.Length; i++)
        {
            int originalIssues = TranslationIssues(source[i], draft[i], target);
            int revisedIssues = TranslationIssues(source[i], parts[i], target);
            if (revisedIssues > originalIssues) return draft;
            before += originalIssues;
            after += revisedIssues;
            if (i > 0 && source[i] != source[i-1])
            {
                if (parts[i] == parts[i-1]) after += 4;
                if (draft[i] == draft[i-1]) before += 4;
            }
        }
        return after < before || (after == 0 && source.Length > 1) ? parts : draft;
    }

    async Task Translate(List<Cue> cues, int[] pending, CancellationToken ct)
    {
        state = new("translate", 0);
        using var p = CaptionSources.Launch("midia-translate", CaptionModels.Folder, to);
        using var cancel = ct.Register(() => CaptionSources.Stop(p));
        async Task<string> Predict(string text)
        {
            ct.ThrowIfCancellationRequested();
            await p.StandardInput.WriteLineAsync(JsonSerializer.Serialize(text));
            var response = await p.StandardOutput.ReadLineAsync(ct) ?? throw new EndOfStreamException();
            return CleanGeneratedText(JsonSerializer.Deserialize<string>(response) ?? "");
        }

        async Task<string> TranslateLine(string text, int depth = 0)
        {
            string output = await Predict(text);
            if (output.Length != 0) return output;
            if (depth >= 8 || text.Length < 2) throw new InvalidDataException();
            int cut = text.LastIndexOf(' ', text.Length / 2);
            if (cut < text.Length / 4 || cut <= 0) cut = text.Length / 2;
            if (char.IsLowSurrogate(text[cut])) cut--;
            if (cut == 0) throw new InvalidDataException();
            return await TranslateLine(text[..cut].Trim(), depth + 1) + " " + await TranslateLine(text[cut..].Trim(), depth + 1);
        }

        try
        {
            var cache = new Dictionary<string, string>();
            var source = new string[pending.Length];
            for (int n = 0; n < pending.Length; n++)
            {
                ct.ThrowIfCancellationRequested();
                int i = pending[n];
                string text = source[n] = CleanGeneratedText(Regex.Replace(cues[i].Text, @"<[^>]*>|\{\\[^}]*\}", ""));
                if (text.Length == 0) continue;
                if (!cache.TryGetValue(text, out var translated))
                    cache[text] = translated = await TranslateLine(text);
                cues[i] = cues[i] with { Text = translated, Transcript = text };
                state = new("translate", (n + 1) * 100 / pending.Length);
            }

            // Second pass over nearby cues only. Reject a combined answer if
            // the translator loses a separator, leaving every timestamp intact.
            state = new("translation_review", 0);
            for (int n = 0; n < pending.Length;)
            {
                ct.ThrowIfCancellationRequested();
                int end = n + 1, size = source[n].Length;
                while (end < pending.Length && end - n < 3 && pending[end] == pending[end-1] + 1 &&
                    (cues[pending[end]].Start - cues[pending[end-1]].End).TotalSeconds < 2 &&
                    size + source[end].Length <= 220 && !source[end-1].Contains('|') && !source[end].Contains('|') &&
                    source[end-1].Length > 0 && source[end].Length > 0)
                {
                    size += source[end].Length;
                    end++;
                }
                var group = source[n..end];
                var draft = pending[n..end].Select(i => cues[i].Text).ToArray();
                if (group.Length > 1 || (size > 0 && TranslationIssues(group[0], draft[0], to) > 0))
                {
                    var prompt = group.Length > 1 ? string.Join(" | ", group) : group[0].TrimEnd('.', '!', '?', '。') + ".";
                    var reviewed = ReviewGroup(group, draft, await Predict(prompt), to);
                    for (int j = 0; j < reviewed.Length; j++)
                    {
                        int i = pending[n+j];
                        cues[i] = cues[i] with { Text = reviewed[j] };
                    }
                }
                n = end;
                state = new("translation_review", n * 100 / pending.Length);
            }
            p.StandardInput.Close();
            await p.WaitForExitAsync(ct);
            if (p.ExitCode != 0) throw new InvalidDataException();
        }
        finally { CaptionSources.Stop(p); }
    }
}
