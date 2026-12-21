using System.IO;
using System.Threading.Channels;

namespace MidiaViewer;

// One generation per PC selection. IDs are meaningful only within that generation.
internal sealed class SharedCatalog : IDisposable
{
    public string Id { get; } = Guid.NewGuid().ToString("N");
    internal readonly Dictionary<string,(int Video, CaptionJob Job)> Captions = new();
    readonly object gate = new();
    readonly List<(Entry file, Details metadata)> ready = [];
    readonly Channel<Entry[]> batches = Channel.CreateUnbounded<Entry[]>();
    readonly CancellationTokenSource lifetime = new();
    public CancellationToken Token { get; }
    bool done;
    TaskCompletionSource changed = Signal();
    static TaskCompletionSource Signal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    readonly bool selection;
    public SharedCatalog(bool selection = false)
    {
        this.selection = selection;
        Token = lifetime.Token;
        _ = Task.Run(Index);
    }

    public void Append(IEnumerable<Entry> entries) => batches.Writer.TryWrite(entries.ToArray());
    public void Complete() => batches.Writer.TryComplete();
    public void Dispose()
    {
        lifetime.Cancel();
        Complete();
        lock (gate) Pulse();
    }

    public static bool SafeFile(Entry item)
    {
        // Never follow a junction or symbolic link introduced after the initial scan.
        for (string? p = item.Path; p != null; p = Path.GetDirectoryName(p))
            if (File.GetAttributes(p).HasFlag(FileAttributes.ReparsePoint)) return false;
        return Library.Supported(item.Path) && new FileInfo(item.Path).Length == item.Bytes;
    }

    async Task Index()
    {
        try
        {
            await foreach (var batch in batches.Reader.ReadAllAsync(Token))
            {
                foreach (var source in batch)
                {
                    Token.ThrowIfCancellationRequested();
                    try
                    {
                        if (!SafeFile(source)) continue;
                        var item = new Entry(source.Path, source.Relative, source.Bytes, source.Video);
                        var info = source.Metadata ?? Decoders.Probe(item, Token);
                        if (info.Width <= 0 || info.Height <= 0) continue;
                        item.Metadata = info;
                        lock (gate)
                        {
                            ready.Add((item, info));
                            Pulse();
                        }
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        System.Diagnostics.Debug.WriteLine(ex.Message);
                    }
                }
            }
        }
        catch (OperationCanceledException) { }
        finally { lock (gate) { done = true; Pulse(); } }
    }

    void Pulse()
    {
        changed.TrySetResult();
        changed = Signal();
    }

    public Entry? Find(int id)
    {
        lock (gate) return id >= 0 && id < ready.Count ? ready[id].file : null;
    }

    public async Task<object> Page(string? version, int cursor, bool wasDone, CancellationToken cancel)
    {
        Task? wait;
        lock (gate)
        {
            if (version != Id || cursor < 0 || cursor > ready.Count) cursor = 0;
            wait = !Token.IsCancellationRequested && version == Id && cursor == ready.Count && done == wasDone ? changed.Task : null;
        }
        if (wait != null)
        {
            try { await wait.WaitAsync(TimeSpan.FromSeconds(2), cancel); }
            catch (TimeoutException) { }
        }
        lock (gate)
        {
            var segment = ready.GetRange(cursor, Math.Min(200, ready.Count - cursor));
            return new {
                version = Id, cursor, complete = done && cursor + segment.Count == ready.Count,
                items = segment.Select((pair, i) => new {
                    id = cursor + i, name = pair.file.Name, folder = selection ? "" : pair.file.Folder.Replace('\\','/'),
                    video = pair.file.Video, bytes = pair.file.Bytes, width = pair.metadata.Width, height = pair.metadata.Height,
                    duration = pair.metadata.Milliseconds, codec = pair.metadata.Codec
                })
            };
        }
    }
}
