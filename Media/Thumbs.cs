using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;

namespace MidiaViewer;

// Only realized WPF containers request images. Recycling cancels stale requests.
sealed class Thumbs
{
    readonly Dictionary<string, (BitmapSource Image, LinkedListNode<string> Node)> cache = new(StringComparer.OrdinalIgnoreCase);
    readonly LinkedList<string> recent = new();

    public void Reset()
    {
        cache.Clear();
        recent.Clear();
    }

    public static void Cancel(Image image)
    {
        if (image.Tag is CancellationTokenSource old) old.Cancel();
        image.Tag = null;
        image.Source = null;
    }

    public async void Load(Image image)
    {
        Cancel(image);
        if (!image.IsLoaded || !image.IsVisible || image.DataContext is not Entry item) return;
        if (cache.TryGetValue(item.Path, out var cached))
        {
            recent.Remove(cached.Node);
            recent.AddFirst(cached.Node);
            image.Source = cached.Image;
            return;
        }
        using var request = new CancellationTokenSource();
        image.Tag = request;
        try
        {
            var token = request.Token;
            await Task.Delay(65, token);
            var bitmap = await (item.Video ? Decoders.VideoThumb(item, token) : Decoders.Read(item, true, token));
            if (token.IsCancellationRequested || !ReferenceEquals(image.DataContext, item)) return;
            image.Source = bitmap;
            if (!cache.ContainsKey(item.Path)) cache.Add(item.Path, (bitmap, recent.AddFirst(item.Path)));
            if (recent.Count > 160)
            {
                cache.Remove(recent.Last!.Value);
                recent.RemoveLast();
            }
        }
        catch (Exception e) { System.Diagnostics.Debug.WriteLine(e.Message); }
        finally { if (ReferenceEquals(image.Tag, request)) image.Tag = null; }
    }
}

