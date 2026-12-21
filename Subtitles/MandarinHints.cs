using System.IO;
using System.Text;
using System.Text.Json;

namespace MidiaViewer;

// Pronunciation matches are suggestions for the reviewer, never substitutions.
// Use two-character words, retaining tones to limit unrelated candidates.
internal sealed class MandarinHints
{
    readonly Dictionary<int, string> syllables;
    readonly Dictionary<(string, string), HashSet<string>> words = new();
    readonly Dictionary<(string, string), List<string>> shortFinals = new();
    readonly Dictionary<string, string[]> cache = new();
    public List<string[]> Ambiguities { get; } = [];

    public MandarinHints()
    {
        string folder = Path.Combine(AppContext.BaseDirectory, "SubtitleTools", "Pinyin");
        using var chars = File.OpenRead(Path.Combine(folder, "pinyin_dict.json"));
        syllables = JsonSerializer.Deserialize<Dictionary<int, string>>(chars)!;
        using var phrases = File.OpenRead(Path.Combine(folder, "phrases_dict.json"));
        using var json = JsonDocument.Parse(phrases);
        foreach (var pair in json.RootElement.EnumerateObject())
            if (pair.Name.Length == 2 && pair.Value.GetArrayLength() == 2)
            {
                string first = pair.Value[0][0].GetString()!, last = pair.Value[1][0].GetString()!;
                Add(pair.Name, (first, last));
                // A clipped final vowel can make two otherwise distinct syllables sound alike.
                string plain = Plain(last);
                if (plain.Length < 3 || !"aeiou".Contains(plain[^1])) continue;
                var key = (first, plain[..^1]);
                if (!shortFinals.TryGetValue(key, out var list)) shortFinals[key] = list = [];
                list.Add(pair.Name);
            }
    }

    static string Plain(string text) => new(text.Normalize(NormalizationForm.FormD).Where(char.IsLetter).ToArray());

    void Add(string word, (string, string) sound)
    {
        if (!words.TryGetValue(sound, out var set)) words[sound] = set = [];
        set.Add(word);
    }

    IEnumerable<(string Word, (string, string) Sound)> Pairs(string text)
    {
        for (int i = 1; i < text.Length; i++)
            if (syllables.TryGetValue(text[i-1], out var a) && syllables.TryGetValue(text[i], out var b))
                yield return (text.Substring(i-1, 2), (a.Split(',')[0], b.Split(',')[0]));
    }

    // Recurring terms in the episode supplement the general dictionary.
    public void Learn(IEnumerable<string> lines)
    {
        var repeated = lines.SelectMany(line => Pairs(line).Distinct()).GroupBy(p => p).ToArray();
        foreach (var group in repeated.Where(g => g.Count() >= 2)) Add(group.Key.Word, group.Key.Sound);
        foreach (var group in repeated.GroupBy(g => g.Key.Sound).Where(g => g.Count() > 1 && g.Sum(w => w.Count()) >= 4)
            .OrderByDescending(g => g.Sum(w => w.Count())).Take(8))
            Ambiguities.Add(group.Select(w => w.Key.Word).ToArray());
        cache.Clear();
    }

    public string[] Candidates(string original, string? alternative)
    {
        string first = original, second = alternative ?? "";
        IEnumerable<string> Lookup(string text, string other)
        {
            foreach (var (word, sound) in Pairs(text))
            {
                // Adjacent characters can straddle a word boundary at a grammatical particle.
                if ("的了着过吗吧呢啊".Contains(word[1])) continue;
                if (!cache.TryGetValue(word, out var options))
                {
                    options = words.TryGetValue(sound, out var set) ? set.Where(x => x != word).Take(3).ToArray() : [];
                    if (options.Length == 0 && shortFinals.TryGetValue((sound.Item1, Plain(sound.Item2)), out var near)
                        && near.Count <= 2) options = near.ToArray();
                    cache[word] = options;
                }
                foreach (var option in options)
                    if ((!other.Contains(word) && other.Contains(option)) ||
                        (word.Zip(option).All(pair => pair.First != pair.Second) &&
                            (text.EndsWith(word, StringComparison.Ordinal) || text.Contains(word + " ") || !other.Contains(word))))
                        yield return word + " ≈ " + option;
            }
        }
        return Lookup(first, second).Concat(Lookup(second, first)).Distinct().Take(4).ToArray();
    }
}
