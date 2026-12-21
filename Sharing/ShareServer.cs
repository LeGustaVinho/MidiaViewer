using System.IO;
using System.Net;
using System.Windows.Media.Imaging;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.Logging;

namespace MidiaViewer;

internal sealed partial class ShareServer : IAsyncDisposable
{
    readonly WebApplication app;
    readonly Lan lan;
    readonly FileExtensionContentTypeProvider mime = new();
    readonly SemaphoreSlim thumbnailSlots = new(3);
    readonly TaskCompletionSource<bool> remoteStop = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public Task<bool> RemoteStop => remoteStop.Task;
    volatile SharedCatalog current = new();
    Beacon? beacon;
    public const ushort Port = 48765;
    readonly ushort port;
    public bool Announced => beacon != null;
    public string Address => $"{lan.Address}:{port}";

    public ShareServer(Lan network, ushort port = Port)
    {
        lan = network;
        this.port = port;
        var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions {
            Args = [], ContentRootPath = AppContext.BaseDirectory
        });
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(k =>
        {
            k.AddServerHeader = false;
            k.Limits.MaxConcurrentConnections = 48;
            k.Limits.MaxRequestBodySize = 0;
            k.Listen(lan.Address, port);
        });
        app = builder.Build();
        app.Use(async (ctx, next) =>
        {
            if (!lan.Contains(ctx.Connection.RemoteIpAddress) ||
                !ctx.Request.Host.Host.Equals(lan.Address.ToString(), StringComparison.OrdinalIgnoreCase) ||
                ctx.Request.Headers.ContainsKey("Origin") || ctx.Request.Headers.ContainsKey("Sec-Fetch-Site"))
            {
                ctx.Response.StatusCode = 403;
                return;
            }
            ctx.Response.Headers.CacheControl = "no-store";
            ctx.Response.Headers.XContentTypeOptions = "nosniff";
            try { await next(ctx); }
            catch (OperationCanceledException) { ctx.Abort(); }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(ex.Message);
                if (!ctx.Response.HasStarted) ctx.Response.StatusCode = 404;
                else ctx.Abort();
            }
        });
        app.MapGet("/v1/catalog", async (string? version, int? cursor, bool? complete, HttpContext ctx) =>
        {
            var catalog = current;
            var page = await catalog.Page(version, cursor ?? 0, complete == true, ctx.RequestAborted);
            if (catalog != current || catalog.Token.IsCancellationRequested) return Results.StatusCode(409);
            return Results.Json(page);
        });
        MapSubtitles();
        app.MapMethods("/v1/{kind}/{version}/{id:int}", ["GET", "HEAD"], Serve);
        app.MapPost("/v1/sharing/stop", (HttpContext ctx) =>
        {
            var catalog = current;
            if (catalog.Token.IsCancellationRequested ||
                ctx.Request.Headers["X-MidiaViewer-Version"].ToString() != catalog.Id)
                return Results.Conflict();

            // Let Kestrel send the acknowledgement before its owner closes the listener.
            ctx.Response.OnCompleted(() =>
            {
                remoteStop.TrySetResult(true);
                return Task.CompletedTask;
            });
            return Results.NoContent();
        });
    }

    async Task Serve(HttpContext ctx, string kind, string version, int id)
    {
        var catalog = current;
        if (catalog.Token.IsCancellationRequested || version != catalog.Id || kind is not ("thumb" or "media") ||
            catalog.Find(id) is not Entry item || !SharedCatalog.SafeFile(item))
        {
            ctx.Response.StatusCode = 404;
            return;
        }
        using var registration = catalog.Token.Register(ctx.Abort);
        if (kind == "media")
        {
            if (!mime.TryGetContentType(item.Name, out var type)) type = "application/octet-stream";
            var file = new FileStream(item.Path, FileMode.Open, FileAccess.Read, FileShare.Read,
                64 * 1024, FileOptions.Asynchronous);
            await using (file)
            {
                if (file.Length != item.Bytes) { ctx.Response.StatusCode = 409; return; }
                await Results.Stream(file, type, enableRangeProcessing: true).ExecuteAsync(ctx);
            }
            return;
        }
        var ct = ctx.RequestAborted;
        await thumbnailSlots.WaitAsync(ct);
        try
        {
            ct.ThrowIfCancellationRequested();
            if (!SharedCatalog.SafeFile(item)) { ctx.Response.StatusCode = 404; return; }
            var bitmap = item.Video ? await Decoders.VideoThumb(item, ct) : await Decoders.Read(item, true, ct);
            var encoder = new JpegBitmapEncoder { QualityLevel = 83 };
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var data = new MemoryStream();
            encoder.Save(data);
            ctx.Response.ContentType = "image/jpeg";
            ctx.Response.ContentLength = data.Length;
            data.Position = 0;
            await data.CopyToAsync(ctx.Response.Body, ct);
        }
        finally { thumbnailSlots.Release(); }
    }

    public async Task StartAsync()
    {
        await app.StartAsync().ConfigureAwait(false);
        if (!IPAddress.IsLoopback(lan.Address) && port == Port)
        {
            try { beacon = new Beacon(lan, port); }
            catch (Exception e) { System.Diagnostics.Debug.WriteLine(e.Message); }
        }
    }

    public void Reset(bool selected)
    {
        var old = current;
        current = new SharedCatalog(selected);
        old.Dispose();
    }

    public void Append(IEnumerable<Entry> batch) => current.Append(batch);
    public void Complete() => current.Complete();

    public async ValueTask DisposeAsync()
    {
        remoteStop.TrySetResult(false);
        current.Dispose();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        try { await app.StopAsync(timeout.Token).ConfigureAwait(false); }
        finally
        {
            try { beacon?.Dispose(); }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine(ex.Message); }
            await app.DisposeAsync().ConfigureAwait(false);
        }
    }
}
