using System.IO;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

namespace MidiaViewer;

internal sealed partial class ShareServer
{
    void MapSubtitles()
    {
        var group = app.MapGroup("/v1/subtitles/{version}/{id:int}");
        group.MapGet("/sources", async (string version, int id, HttpContext ctx) =>
        {
            var catalog = current;
            if (SharedVideo(catalog, version, id) is not Entry item) return Results.NotFound();
            using var cancel = CancellationTokenSource.CreateLinkedTokenSource(ctx.RequestAborted, catalog.Token);
            var sources = await CaptionSources.List(item.Path, cancel.Token);
            if (catalog != current) return Results.Conflict();
            return Results.Json(new
            {
                sources = sources.Select(s => new { s.Key, s.Kind, s.Name, s.Language }),
                speech = CaptionSources.Speech,
                targets = CaptionSources.Targets,
                quality = new[] { "high", "fast" },
                reviewers = new[] { "qwen", "deepseek" }
            });
        });

        group.MapPost("/start", async (string version, int id, string source, string from, string to, string? quality, string? reviewer, HttpContext ctx) =>
        {
            if (quality is not (null or "high" or "fast")) return Results.BadRequest();
            if (reviewer is not (null or "qwen" or "deepseek")) return Results.BadRequest();
            var catalog = current;
            if (SharedVideo(catalog, version, id) is not Entry item) return Results.NotFound();
            using var cancel = CancellationTokenSource.CreateLinkedTokenSource(ctx.RequestAborted, catalog.Token);
            var options = await CaptionSources.List(item.Path, cancel.Token);
            var selected = options.Find(s => s.Key == source);
            if (selected == null || catalog != current) return Results.BadRequest();
            lock (catalog.Captions)
            {
                if (catalog.Captions.Count >= 32)
                    foreach (var key in catalog.Captions.Where(x => x.Value.Job.State.Finished).Take(8).Select(x => x.Key).ToArray())
                        catalog.Captions.Remove(key);
                try
                {
                    var job = CaptionJob.Start(item, selected, from, to, catalog.Token, remote: true, high: quality != "fast",
                        reviewer: reviewer == "deepseek" ? CaptionReviewer.DeepSeek : CaptionReviewer.Qwen);
                    catalog.Captions[job.Id] = (id, job);
                    return Results.Json(new { job = job.Id });
                }
                catch (ArgumentException) { return Results.BadRequest(); }
                catch (InvalidOperationException) { return Results.StatusCode(429); }
            }
        });

        group.MapGet("/{job}/status", (string version, int id, string job) =>
            FindJob(version, id, job) is { } task ? Results.Json(task.State) : Results.NotFound());
        group.MapPost("/{job}/cancel", (string version, int id, string job) =>
        {
            if (FindJob(version, id, job) is not { } task) return Results.NotFound();
            task.Cancel();
            return Results.NoContent();
        });
        group.MapMethods("/{job}/caption.srt", ["GET", "HEAD"], (string version, int id, string job) =>
        {
            if (FindJob(version, id, job) is not { Output: { } path } || !CaptionSources.SafeSrt(path))
                return Results.NotFound();
            return Results.File(path, "application/x-subrip", enableRangeProcessing: true);
        });
    }

    static Entry? SharedVideo(SharedCatalog catalog, string version, int id) =>
        version == catalog.Id && !catalog.Token.IsCancellationRequested &&
        catalog.Find(id) is { Video: true } item && SharedCatalog.SafeFile(item) ? item : null;

    CaptionJob? FindJob(string version, int id, string job)
    {
        var catalog = current;
        if (SharedVideo(catalog, version, id) == null) return null;
        lock (catalog.Captions)
            return catalog.Captions.TryGetValue(job, out var pair) && pair.Video == id ? pair.Job : null;
    }
}
