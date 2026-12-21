using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using MidiaViewer;

internal static class CaptionTests
{
    // Exercise the complete subprocess protocol without contacting a provider.
    public static int SimulateCli(string[] args)
    {
        Console.InputEncoding = Console.OutputEncoding = new System.Text.UTF8Encoding(false);
        bool agy = args.Contains("--input-format");
        string request = Console.In.ReadToEnd().Trim();
        if (agy)
        {
            if (!args.Contains("--sandbox") || !args.Contains("--disable-slash-commands")) return 2;
            request = JsonSerializer.Deserialize<JsonElement>(request).GetProperty("message").GetProperty("content").GetString()!;
        }
        else if (!args.Contains("--ephemeral") || !args.Contains("read-only") || args[^1] != "-") return 3;
        if (!request.Contains("早上好")) return 4;
        const string response = "```json\n[[0,\"早上好。\",\"Good morning.\"]]\n```";
        if (agy) Console.WriteLine(JsonSerializer.Serialize(new { @event = "result", result = new {status="SUCCESS", response} }));
        else Console.WriteLine(response);
        return 0;
    }

    static void Verify(bool pass, string label)
    {
        if (!pass) throw new Exception(label);
        Console.WriteLine("OK   " + label);
    }

    public static async Task<int> Coverage(string input, string[] args)
    {
        bool portuguese = args.Contains("--pt"), compare = args.Contains("--compare"), high = !args.Contains("--fast");
        var temp = Directory.CreateTempSubdirectory("MidiaCoverage");
        try
        {
            string path = Path.Combine(temp.FullName, Path.GetFileName(input));
            File.Copy(input, path);
            var entry = new Entry(path, Path.GetFileName(path), new FileInfo(path).Length, true);
            entry.Metadata = Decoders.Probe(entry, default);
            var audio = (await CaptionSources.List(path, default)).First(s => s.Kind == "audio");
            var job = CaptionJob.Start(entry, audio, "auto", portuguese ? "pt" : compare ? "en" : "original", default,
                high: high, reviewer: args.Contains("--deepseek") ? CaptionReviewer.DeepSeek : CaptionReviewer.Qwen);
            while (await Task.WhenAny(job.Completion, Task.Delay(5000)) != job.Completion)
                Console.WriteLine(job.State);
            await job.Completion;
            Verify(job.State.Stage == "done", job.State.ToString());
            Verify(job.ReviewRan == high, "expected semantic review mode");
            var cues = CaptionJob.Parse(await File.ReadAllTextAsync(job.Output!));
            Console.WriteLine($"Cues {cues.Count}");
            Verify(cues.Count > 0 && cues.Zip(cues.Skip(1)).All(pair => pair.First.End <= pair.Second.Start), "ordered, non-overlapping captions");
            Verify(!CaptionJob.Repeated(cues), "no repeated sequences");
            if (compare)
            {
                Console.WriteLine(await File.ReadAllTextAsync(job.Output!));
                return 0;
            }
            if (portuguese) Verify(cues.Any(c => c.Start.TotalHours > 1 && c.Text.Contains("bom dia", StringComparison.OrdinalIgnoreCase)), "translated final speech");
            foreach (var sec in new[] { 3, 301, 1982, 3904 })
                Verify(cues.Any(c => c.Start.TotalSeconds <= sec+4 && c.End.TotalSeconds >= sec-4), "speech near " + sec);
            Verify(cues.Count <= 12 && cues.All(c => new[] { 1, 298, 1980, 3902 }.Any(t => Math.Abs(t - c.Start.TotalSeconds) <= 7)), "silence has no invented speech");
            Verify(cues.Count(c => c.Start.TotalSeconds is > 295 and < 305 &&
                c.Text.Contains(portuguese ? "bom dia" : "good morning", StringComparison.OrdinalIgnoreCase)) == 1,
                "utterance across read boundary appears once");
            return 0;
        }
        finally { temp.Delete(true); }
    }

    // All writes go to disposable copies, including duplicate-output tests.
    public static async Task<int> Run(string input, bool models, bool phone)
    {
        var temp = Directory.CreateTempSubdirectory("MidiaCaption");
        try
        {
            var path = Path.Combine(temp.FullName, "Vídeo 1.mkv");
            var srt = Path.ChangeExtension(path, "en.srt");
            File.Copy(Path.Combine(input, "speech.mkv"), path);
            File.Copy(Path.Combine(input, "speech.en.srt"), srt);
            File.Copy(srt, Path.Combine(temp.FullName, "Vídeo 12.srt"));
            var contents = await File.ReadAllTextAsync(srt);
            var original = CaptionJob.Parse(contents);
            const string artifact = "E assim entramos na era do &quot; &quot; Big Bang &quot; &quot; .";
            Verify(CaptionJob.CleanGeneratedText(artifact) == "E assim entramos na era do \"Big Bang\".",
                "decode and deduplicate escaped quotes from translated subtitles");
            Verify(CaptionJob.CleanGeneratedText("Ele disse &amp;quot; Olá &amp;quot; e &#34;até logo&#x22; .") ==
                "Ele disse \"Olá\" e \"até logo\".", "nested and numeric quotes, separate quotations");
            Verify(CaptionJob.CleanGeneratedText("A &amp; B&nbsp;na rua d&#39;Água. AT&T") ==
                "A & B na rua d'Água. AT&T", "ampersands, nonbreaking space and apostrophe");
            Verify(CaptionJob.CleanGeneratedText("um&#13;&#10;&#10;dois") == "um dois",
                "entities cannot insert subtitle boundaries");
            Verify(CaptionJob.CleanGeneratedText("3.14, 2 < 3 & 7 > 5") == "3.14, 2 < 3 & 7 > 5",
                "preserve literal punctuation and comparisons");
            var english = original[0] with { Language = "en" };
            var chinese = original[1] with { Language = "zh", Text = "早上好。" };
            var payload = CaptionJob.CliPrompt([chinese], 0, 1, "zh", "en");
            Verify(payload.Contains("早上好") && !payload.Contains(path) && !payload.Contains("00:00:"),
                "CLI prompt contains dialogue without file or timestamps");
            foreach (var provider in new[] { CaptionReviewer.Codex, CaptionReviewer.Antigravity })
            {
                var config = CaptionCli.StartInfo(provider, "stub.exe", temp.FullName);
                Verify(!config.UseShellExecute && config.RedirectStandardInput &&
                    !config.ArgumentList.Any(a => a.Contains("早上好") || a.Contains("dangerously")),
                    $"{provider} keeps dialogue out of arguments");
                var request = CaptionCli.Input(provider, payload);
                const string rows = """[[0,"早上好。","Good morning."]]""";
                string output = rows;
                if (provider == CaptionReviewer.Antigravity)
                {
                    var message = JsonSerializer.Deserialize<JsonElement>(request);
                    Verify(message.GetProperty("event").GetString() == "user" &&
                        message.GetProperty("message").GetProperty("content").GetString() == payload, "agy user event");
                    output = "{\"event\":\"init\"}\n" + JsonSerializer.Serialize(new { @event="result", result=new {status="SUCCESS", response=rows} });
                }
                else Verify(request == payload, "Codex stdin");
                Verify(CaptionCli.Answer(provider, output) == rows, $"{provider} parses the final reply");
                var fake = CaptionCli.StartInfo(provider, Path.Combine(AppContext.BaseDirectory, "Smoke.exe"), temp.FullName);
                fake.Environment["MIDIA_TEST_CLI"] = "fixture";
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
                Verify(await CaptionCli.Exchange(provider, fake, payload, timeout.Token) == rows,
                    $"{provider} UTF-8 subprocess round trip without online requests");
            }
            List<CaptionJob.Cue> lines = [english with { Text = "Hello.", Transcript = "你好。", Spoken = "zh" },
                chinese with { Text = "Room 15", Transcript = "15号房间", Spoken = "zh", Language = "en" }];
            var initial = lines.ToArray();
            foreach (var bad in new[] { "[]", "[", """[[0,"好","Hi"]]""", """[[1,"好","Hi"],[0,"好","Hi"]]""",
                """[[0,"好","Hi"],[0,"好","Hi"]]""" })
                Verify(!CaptionJob.ApplyReview(lines, 0, 2, bad, "en") && lines.SequenceEqual(initial),
                    "reject malformed, missing, reordered and duplicate IDs atomically");
            Verify(CaptionJob.ApplyReview(lines, 0, 2, """[[0,"你好。",": Hi!"],[1,"15号房间","Room 16"]]""", "en")
                && lines[0] == (initial[0] with { Text = "Hi!" }) && lines[1] == initial[1],
                "review keeps times and rejects changed numbers");
            Verify(CaptionJob.ApplyReview(lines, 0, 1, """[[0,"你好。","你好。"]]""", "en") && lines[0].Text == "Hi!",
                "review cannot leak Chinese into English");
            Verify(CaptionJob.ApplyReview(lines, 0, 1, """[[0,"您好。","Hello."]]""", "original") && lines[0].Text == "您好。",
                "original mode uses corrected transcript");
            var joined = english with { End = chinese.End };
            Verify(CaptionJob.Align([joined], [english, chinese]).Single() == english.Text + " " + chinese.Text &&
                CaptionJob.Align([english, chinese], [joined]).Count(s => !string.IsNullOrEmpty(s)) == 1,
                "split translations use each source line once");
            var aligned = CaptionJob.AlignMandarin([chinese with { Text = "档案编号" },
                chinese with { Text = "欢迎钓鱼 请跟我来" }, chinese with { Text = "请看这里" }],
                ["档案编号，欢迎调阅，请跟我来。请看这里。"]);
            Verify(aligned.SequenceEqual(["档案编号", "欢迎调阅请跟我来", "请看这里"]),
                "one continuous Mandarin reading is aligned across the three original cues");
            var attempts = new List<bool>();
            await CaptionJob.TryReview(gpu =>
            {
                attempts.Add(gpu);
                return gpu ? Task.FromException(new IOException()) : Task.CompletedTask;
            }, default);
            Verify(attempts.SequenceEqual([true, false]), "GPU failure retries review on CPU");
            attempts.Clear();
            await CaptionJob.TryReview(gpu => { attempts.Add(gpu); throw new IOException(); }, default);
            Verify(attempts.SequenceEqual([true, false]), "unavailable reviewer allows draft to finish");
            Verify(CaptionJob.Repeated([english, chinese, english, chinese, english, chinese]) &&
                !CaptionJob.Repeated([english, chinese, english]), "recognition loops trigger review");
            string[] source = ["We have 25", "new books."], draft = ["Temos 25", "livros novos."];
            Verify(CaptionJob.ReviewGroup(source, draft, "Temos 25 livros novos.", "pt") == draft &&
                CaptionJob.ReviewGroup(source, draft, "Temos 20 | livros novos.", "pt") == draft,
                "reject lost boundaries and changed numbers");
            Verify(CaptionJob.ReviewGroup(["早上好。", "今天"], ["早上好。", "hoje"], "Bom dia. | Hoje", "pt")
                .SequenceEqual(["Bom dia.", "Hoje"]), "context review repairs untranslated text");
            Verify(!CaptionJob.NeedsTranslation(english, "auto", "en") &&
                CaptionJob.NeedsTranslation(chinese, "auto", "en"), "opening English cannot suppress later Chinese translation");
            Verify(CaptionJob.NeedsTranslation(chinese with { Language = "en" }, "auto", "en"),
                "retry Chinese text left in English audio translation");
            Verify(!CaptionJob.NeedsTranslation(chinese, "auto", "original") &&
                CaptionJob.NeedsTranslation(english, "auto", "zh") && !CaptionJob.NeedsTranslation(chinese, "auto", "zh"),
                "keep original and translate mixed blocks individually");
            Verify(CaptionJob.Parse("1\n25:04:00.001 --> 25:05:00.002\n東京\nOlá\n")[0].Text.Contains("Olá"), "multiline Unicode, long timestamp");
            var existing = await CaptionJob.Save(path, "en", original, default);
            Verify(existing.EndsWith("en.2.srt") && await File.ReadAllTextAsync(srt) == contents, "preserve source on collision");
            File.Delete(existing);
            using var cancelled = new CancellationTokenSource();
            cancelled.Cancel();
            try { await CaptionJob.TryReview(_ => Task.CompletedTask, cancelled.Token); throw new Exception("review ignored cancellation"); }
            catch (OperationCanceledException) { }
            try { await CaptionJob.Save(path, "pt", original, cancelled.Token); throw new Exception("cancel ignored"); }
            catch (OperationCanceledException) { }
            Verify(temp.GetFiles("*.tmp").Length == 0, "no partial results");
            var lan = new Lan(IPAddress.Loopback, IPAddress.Parse("255.0.0.0"), "");
            await using var server = new ShareServer(lan, 48769);
            server.Append([new Entry(path, "Vídeo 1.mkv", new FileInfo(path).Length, true)]);
            server.Complete();
            await server.StartAsync();
            using var http = new HttpClient { BaseAddress = new Uri("http://" + server.Address + "/v1/") };
            JsonElement page = default;
            for (int i = 0; i < 100; i++)
            {
                page = JsonSerializer.Deserialize<JsonElement>(await http.GetStringAsync("catalog"));
                if (page.GetProperty("complete").GetBoolean()) break;
                await Task.Delay(40);
            }
            string root = "subtitles/" + page.GetProperty("version") + "/0/";
            var json = await http.GetStringAsync(root + "sources");
            var data = JsonSerializer.Deserialize<JsonElement>(json);
            var sources = data.GetProperty("sources").EnumerateArray().ToArray();
            if (phone)
            {
                Console.WriteLine("READY FOR CAPTION TEST");
                await server.RemoteStop.WaitAsync(TimeSpan.FromMinutes(3));
                return 0;
            }
            Verify(!json.Contains(temp.Name) && !json.Contains("12.srt") && sources.Length == 3, "three linked sources, no paths or unrelated files");
            Verify(data.GetProperty("targets").GetArrayLength() > 400, "target language list");
            Verify((await http.PostAsync(root + "start?source=..&from=auto&to=pt", null)).StatusCode == HttpStatusCode.BadRequest, "unknown source refused");
            Verify((await http.PostAsync(root + "start?source=1&from=auto&to=..", null)).StatusCode == HttpStatusCode.BadRequest, "invalid language refused");
            Verify(data.GetProperty("quality").EnumerateArray().Select(q => q.GetString()).SequenceEqual(["high", "fast"]),
                "PC advertises quality choices");
            Verify(data.GetProperty("reviewers").EnumerateArray().Select(q => q.GetString()).SequenceEqual(["qwen","deepseek"]),
                "only local reviewers advertised");
            foreach (string forbidden in new[] {"codex", "antigravity", "unknown"})
            {
                var key = sources[0].GetProperty("key").GetString();
                Verify((await http.PostAsync(root + $"start?source={key}&from=auto&to=pt&reviewer={forbidden}", null))
                    .StatusCode == HttpStatusCode.BadRequest, "remote reviewer blocked " + forbidden);
            }
            Verify((await http.PostAsync(root + "start?source=1&from=auto&to=pt&quality=invalid", null)).StatusCode == HttpStatusCode.BadRequest,
                "invalid quality refused");
            async Task<string> Request(string kind, string to, string quality = "fast")
            {
                string key = sources.Single(s => s.GetProperty("kind").GetString() == kind).GetProperty("key").GetString()!;
                using var start = await http.PostAsync(root + $"start?source={key}&from=auto&to={to}&quality={quality}", null);
                start.EnsureSuccessStatusCode();
                string job = root + JsonSerializer.Deserialize<JsonElement>(await start.Content.ReadAsStringAsync()).GetProperty("job");
                string last = "";
                for (int i = 0; i < 1800; i++)
                {
                    var status = JsonSerializer.Deserialize<JsonElement>(await http.GetStringAsync(job + "/status"));
                    var stage = status.GetProperty("stage").GetString()!;
                    if (stage != last) Console.WriteLine(last = stage);
                    if (status.GetProperty("finished").GetBoolean())
                    {
                        Verify(stage == "done", kind + " " + to + " completed");
                        var output = await http.GetStringAsync(job + "/caption.srt");
                        Console.WriteLine(output);
                        var result = CaptionJob.Parse(output);
                        Verify(result.Count > 0, "playable subtitle file");
                        if (kind != "audio") Verify(original.Select(c => (c.Start, c.End)).SequenceEqual(result.Select(c => (c.Start, c.End))), "timestamps preserved");
                        if (to == "pt") Verify(result[0].Text != original[0].Text, "translated");
                        return job;
                    }
                    await Task.Delay(150);
                }
                throw new TimeoutException();
            }
            var job = await Request("subtitle", "original");
            await Request("srt", "original");
            Verify(temp.GetFiles("*.srt").Length == 3, "existing SRT loaded without an extra copy");
            if (models || Directory.Exists(Path.Combine(AppContext.BaseDirectory, "SubtitleTools", "Pinyin")))
            {
                var hints = new MandarinHints();
                hints.Learn(["武者来了", "成为武者", "武者", "舞者"]);
                Verify(hints.Candidates("歡迎釣魚", "欢迎钓月").Any(s => s.EndsWith("调阅")) &&
                    hints.Candidates("欢迎钓鱼 请跟我来", null).Any(s => s.EndsWith("调阅")) &&
                    hints.Ambiguities.Any(group => group.Contains("武者") && group.Contains("舞者")), "dictionary and episode homophones");
            }
            if (models)
            {
                await Request("srt", "pt");
                await Request("subtitle", "pt", "high");
                await Request("audio", "original");
                await Request("audio", "en");
                await Request("audio", "pt");
                var zh = await CaptionJob.Save(path, "zh", [chinese], default);
                var entry = new Entry(path, Path.GetFileName(path), new FileInfo(path).Length, true);
                var translate = CaptionJob.Start(entry, CaptionSource.External(zh), "auto", "en", default);
                await translate.Completion;
                Verify(translate.State.Stage == "done" && translate.ReviewRan &&
                    (await File.ReadAllTextAsync(translate.Output!)).Contains("morning", StringComparison.OrdinalIgnoreCase),
                    "Chinese text translated into English locally");
            }
            server.Reset(false);
            Verify((await http.GetAsync(job + "/caption.srt")).StatusCode == HttpStatusCode.NotFound, "old session revoked");
            return 0;
        }
        finally { temp.Delete(true); }
    }
}
