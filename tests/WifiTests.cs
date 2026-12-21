using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using MidiaViewer;

static class WifiTests
{
    static void Assert(bool ok, string name)
    {
        if (!ok) throw new Exception(name);
        Console.WriteLine("OK   " + name);
    }

    // Explicit opt-in only. Share exactly the five generated samples without discovery.
    public static async Task<int> Device(string dir)
    {
        var lan = Lan.Home() ?? throw new InvalidOperationException("No private network");
        string[] samples = ["frame.png", "sub/movie.mp4", "sub/loop.gif", "sub/short.mkv", "frame.tiff"];
        var entries = Library.Scan(dir, samples.Select(p => Path.Combine(dir, p)).ToArray(), default).ToList();
        Assert(entries.Count == samples.Length, "device fixtures present");
        await using var server = new ShareServer(lan, 48766);
        server.Reset(true);
        server.Append(entries);
        server.Complete();
        await server.StartAsync();
        Console.WriteLine("READY " + server.Address);
        bool switched = false;
        for (int i = 0; i < 300; i++)
        {
            if (File.Exists(Path.Combine(dir, "..", "end-device-test")) || i % 5 == 0 && Lan.Home() != lan) break;
            if (!switched && File.Exists(Path.Combine(dir, "..", "switch-device-test")))
            {
                switched = true;
                server.Reset(true);
                server.Append(entries.Take(1));
                server.Complete();
                Console.WriteLine("SWITCHED");
            }
            if (await Task.WhenAny(server.RemoteStop, Task.Delay(1000)) == server.RemoteStop)
            {
                Assert(await server.RemoteStop, "remote stop received from device");
                break;
            }
        }
        return 0;
    }

    public static async Task<int> Run(string dir, bool emulator)
    {
        var lan = new Lan(IPAddress.Loopback, IPAddress.Parse("255.0.0.0"), "");
        Assert(!lan.Contains(IPAddress.Parse("192.168.1.1")), "remote subnet refused");
        var files = Library.Scan(dir, null, default).ToList();
        var server = new ShareServer(lan);
        using var http = new HttpClient { BaseAddress = new Uri("http://" + server.Address + "/v1/") };
        async Task<JsonElement> Read()
        {
            for (int n = 0; n < 200; n++)
            {
                var response = JsonSerializer.Deserialize<JsonElement>(await http.GetStringAsync("catalog"));
                if (response.GetProperty("complete").GetBoolean()) return response;
                await Task.Delay(50);
            }
            throw new Exception("catalog timeout");
        }
        await using (server)
        {
            server.Append(files);
            server.Complete();
            await server.StartAsync();
            var page = await Read();
            var ver = page.GetProperty("version").GetString();
            var rows = page.GetProperty("items").EnumerateArray().ToList();
            string Id(string name) => ver + "/" + rows.Single(r => r.GetProperty("name").GetString() == name).GetProperty("id");
            Assert(!page.ToString().Contains(dir, StringComparison.OrdinalIgnoreCase) &&
                !rows.Any(r => r.GetProperty("name").GetString() == "broken.jpg"), "no absolute paths, bad images hidden");
            var clip = Id("movie.mp4");
            var url = "media/" + clip;
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.Range = new RangeHeaderValue(125, 1124);
            using var bytes = await http.SendAsync(req);
            var source = await File.ReadAllBytesAsync(Path.Combine(dir, "sub", "movie.mp4"));
            Assert(bytes.StatusCode == HttpStatusCode.PartialContent && (await bytes.Content.ReadAsByteArrayAsync())
                .SequenceEqual(source.Skip(125).Take(1000)), "seek and 206 response");
            using var head = await http.SendAsync(new HttpRequestMessage(HttpMethod.Head, url));
            Assert(head.Content.Headers.ContentLength == source.Length && head.Headers.AcceptRanges.Contains("bytes") &&
                (await head.Content.ReadAsByteArrayAsync()).Length == 0, "HEAD reports size and seek support");
            using var suffix = new HttpRequestMessage(HttpMethod.Get, url);
            suffix.Headers.Range = new RangeHeaderValue(null, 64);
            Assert((await (await http.SendAsync(suffix)).Content.ReadAsByteArrayAsync()).SequenceEqual(source.TakeLast(64)),
                "suffix request reads trailer");
            using var invalid = new HttpRequestMessage(HttpMethod.Get, url);
            invalid.Headers.Range = new RangeHeaderValue(source.Length, null);
            Assert((await http.SendAsync(invalid)).StatusCode == HttpStatusCode.RequestedRangeNotSatisfiable,
                "out of bounds range refused");
            using var web = new HttpRequestMessage(HttpMethod.Get, "catalog");
            web.Headers.Add("Origin", "http://example.org");
            Assert((await http.SendAsync(web)).StatusCode == HttpStatusCode.Forbidden, "browser origin refused");
            Assert((await http.PostAsync(url, null)).StatusCode == HttpStatusCode.MethodNotAllowed, "read-only media endpoint");
            foreach (var name in new[]{"frame.png", "movie.mp4"})
                Assert((await http.GetByteArrayAsync("thumb/" + Id(name))).Length > 100, name + " thumbnail");
            using var foreign = new HttpRequestMessage(HttpMethod.Get, "catalog");
            foreign.Headers.Host = "example.org";
            Assert((await http.SendAsync(foreign)).StatusCode == HttpStatusCode.Forbidden, "foreign Host refused");
            Assert((await http.GetAsync("media/" + ver + "/-1")).StatusCode == HttpStatusCode.NotFound, "invalid ID refused");
            if (emulator)
            {
                Console.WriteLine("READY FOR EMULATOR");
                for (int i=0; i<1800 && !File.Exists(Path.Combine(dir, "..", "end-emulator-test")); i++)
                {
                    if (File.Exists(Path.Combine(dir,"..","switch-emulator-test"))) break;
                    await Task.Delay(1000);
                }
            }
            var pending = http.GetAsync($"catalog?version={ver}&cursor={rows.Count}&complete=true");
            await Task.Delay(100);
            var elapsed = System.Diagnostics.Stopwatch.StartNew();
            server.Reset(true);
            server.Append(files.Where(f => f.Name == "frame.png"));
            server.Complete();
            Assert((await pending).StatusCode == HttpStatusCode.Conflict, "selection change wakes long poll");
            Assert(elapsed.ElapsedMilliseconds < 1200, "switch does not wait for poll timeout");
            Assert((await http.GetAsync(url)).StatusCode == HttpStatusCode.NotFound &&
                (await http.GetAsync("thumb/" + clip)).StatusCode == HttpStatusCode.NotFound, "old links revoked");
            var selection = (await Read()).GetProperty("items");
            Assert(selection.GetArrayLength() == 1 && selection[0].GetProperty("name").GetString()=="frame.png" &&
                selection[0].GetProperty("folder").GetString()=="", "only selected file");
            if (emulator) await Task.Delay(12000);
            server.Reset(false);
            var single = files.Single(f => f.Name == "frame.png");
            single.Metadata = Decoders.Probe(single, default);
            server.Append(Enumerable.Repeat(single, 213));
            server.Complete();
            var first = JsonSerializer.Deserialize<JsonElement>(await http.GetStringAsync("catalog"));
            var version = first.GetProperty("version").GetString();
            var offset = 0;
            bool finished;
            do
            {
                var doc = JsonSerializer.Deserialize<JsonElement>(await http.GetStringAsync($"catalog?version={version}&cursor={offset}"));
                var items = doc.GetProperty("items");
                Assert(doc.GetProperty("cursor").GetInt32() == offset && items.GetArrayLength() <= 200 &&
                    items.EnumerateArray().All(row => row.GetProperty("id").GetInt32() == offset++), "ordered page");
                finished = doc.GetProperty("complete").GetBoolean();
            } while (!finished);
            Assert(offset == 213, "pagination includes every item");
            const string stop = "sharing/stop";
            Assert((await http.GetAsync(stop)).StatusCode == HttpStatusCode.MethodNotAllowed, "GET cannot stop sharing");
            Assert((await http.PostAsync(stop, null)).StatusCode == HttpStatusCode.Conflict, "missing version refused");
            using var stale = new HttpRequestMessage(HttpMethod.Post, stop);
            stale.Headers.Add("X-MidiaViewer-Version", ver);
            Assert((await http.SendAsync(stale)).StatusCode == HttpStatusCode.Conflict, "old selection cannot stop sharing");
            using var browser = new HttpRequestMessage(HttpMethod.Post, stop);
            browser.Headers.Add("X-MidiaViewer-Version", version);
            browser.Headers.Add("Origin", "http://example.org");
            Assert((await http.SendAsync(browser)).StatusCode == HttpStatusCode.Forbidden && !server.RemoteStop.IsCompleted,
                "browser cannot stop sharing");
            using var request = new HttpRequestMessage(HttpMethod.Post, stop);
            request.Headers.Add("X-MidiaViewer-Version", version);
            Assert((await http.SendAsync(request)).StatusCode == HttpStatusCode.NoContent &&
                await server.RemoteStop.WaitAsync(TimeSpan.FromSeconds(2)), "current selection can stop sharing");
        }
        try { await http.GetAsync("catalog"); throw new Exception("server still running"); }
        catch (HttpRequestException) { Console.WriteLine("OK   listener closed"); }
        return 0;
    }
}
