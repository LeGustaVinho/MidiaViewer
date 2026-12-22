using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using LibVLCSharp.Shared;
using LibVLCSharp.WPF;
using XamlAnimatedGif;
using Player = LibVLCSharp.Shared.MediaPlayer;

namespace MidiaViewer;

public partial class MainWindow
{
    MosaicView? mosaic;
    void EnterMosaic()
    {
        PauseForGrid();
        Surface.Visibility = Stage.Visibility = Visibility.Collapsed;
        mosaic = new MosaicView(vlc, prefs, order, entries, ExitMosaic);
        Viewport.Children.Add(mosaic);
        mosaic.Focus();
    }
    void ExitMosaic()
    {
        if (mosaic == null) return;
        mosaic.Dispose();
        Viewport.Children.Remove(mosaic);
        mosaic = null;
        if (closing) return;
        Surface.Visibility = Stage.Visibility = Visibility.Visible;
        Stage.Focus();
        ResumeFromGrid();
        Reveal();
    }
    void MosaicSheet()
    {
        if (!order.HasPlayable) { Toast(Ui.Text("no_media_available_to_play")); return; }
        if (playlistOpen) TogglePlaylist();
        BeginSheet(Ui.Text("mosaic"));
        // Budget for native decoder buffers as well as the WPF visual tree.
        int limit = (int)Math.Clamp(GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / (256L << 20), 2, 64);
        var input = Field(Row(), Ui.Text("mosaic_count"), Math.Clamp(prefs.MosaicCount, 2, limit).ToString(), 130);
        string range = Ui.Format("mosaic_range", limit);
        Label(range);
        Label(Ui.Text("end_title"), true);
        var end = prefs.MosaicEnd;
        foreach (var mode in Enum.GetValues<VideoEnd>())
        {
            var choice = new RadioButton { Content = mode.Label(), IsChecked = mode == end,
                Foreground = Brushes.White, Margin = new Thickness(0, 4, 0, 5) };
            choice.Checked += (_, _) => end = mode;
            SheetBody.Children.Add(choice);
        }
        Label(Ui.Text("mosaic_keys"), true);
        Submit(Ui.Text("mosaic_start"), () =>
        {
            if (!int.TryParse(input.Text, out int count) || count < 2 || count > limit)
            {
                Toast(range);
                input.Focus();
                input.SelectAll();
                return;
            }
            prefs.MosaicCount = count;
            prefs.MosaicEnd = end;
            CloseSheet(false);
            EnterMosaic();
        });
        input.Focus();
        input.SelectAll();
    }
}

// Reserve a file before starting its asynchronous decoder. All changes run on the UI thread.
internal sealed class MosaicQueue
{
    readonly HashSet<string> failed = new(StringComparer.OrdinalIgnoreCase);
    Entry[] files = [];
    int cursor;
    public void Update(IEnumerable<Entry> source, string? start)
    {
        var next = cursor < files.Length ? files[cursor].Path : start;
        files = source.DistinctBy(x => x.Path, StringComparer.OrdinalIgnoreCase).ToArray();
        cursor = Math.Max(0, Array.FindIndex(files, x => x.Path == next));
    }
    public void Reject(Entry item) => failed.Add(item.Path);
    public Entry? Take(IEnumerable<Entry> occupied)
    {
        var busy = occupied.Select(x => x.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < files.Length; i++)
        {
            var entry = files[cursor];
            cursor = (cursor + 1) % files.Length;
            if (!busy.Contains(entry.Path) && !failed.Contains(entry.Path)) return entry;
        }
        return null;
    }
}

// Keep each native video host attached when the grid changes shape.
internal sealed class MosaicGrid : Panel
{
    protected override Size MeasureOverride(Size available)
    {
        LayoutCells(available, (child, rect) => child.Measure(rect.Size));
        return available;
    }
    protected override Size ArrangeOverride(Size size)
    {
        LayoutCells(size, (child, rect) => child.Arrange(rect));
        return size;
    }
    void LayoutCells(Size size, Action<UIElement, Rect> layout)
    {
        int n = Children.Count;
        if (n == 0 || size.Width == 0 || size.Height == 0) return;
        var ratios = Children.Cast<MosaicTile>().Select(t => t.Ratio).ToArray();
        var cells = Calculate(size, ratios);
        for (int i = 0; i < n; i++) layout(Children[i], cells[i]);
    }

    // Compare rows and columns. Weight by media aspect, with a penalty for tiny tiles.
    internal static Rect[] Calculate(Size size, double[] ratios)
    {
        int n = ratios.Length;
        var best = new Rect[n];
        var cells = new Rect[n];
        double lowest = double.MaxValue;
        foreach (bool vertical in new[] { false, true })
        {
            double span = vertical ? size.Height : size.Width, depth = vertical ? size.Width : size.Height;
            var weights = ratios.Select(r => Math.Pow(Math.Clamp(r, .35, 3), vertical ? -.8 : .8)).ToArray();
            var sums = new double[n];
            for (int groups = 1; groups <= n; groups++)
            {
                int Boundary(int g) => (g * n + groups / 2) / groups;
                double total = 0, offset = 0, cost = 0;
                for (int g = 0; g < groups; g++)
                {
                    sums[g] = 0;
                    for (int i = Boundary(g); i < Boundary(g + 1); i++) sums[g] += weights[i];
                    total += 1 / sums[g];
                }
                for (int g = 0; g < groups; g++)
                {
                    double thickness = depth / (sums[g] * total), start = 0;
                    for (int i = Boundary(g); i < Boundary(g + 1); i++)
                    {
                        double length = span * weights[i] / sums[g];
                        var r = cells[i] = vertical ? new Rect(offset, start, thickness, length)
                                                    : new Rect(start, offset, length, thickness);
                        double area = r.Width * r.Height * n / (size.Width * size.Height);
                        cost += Math.Abs(Math.Log(r.Width / r.Height / ratios[i])) + .48 * Math.Abs(Math.Log(area));
                        start += length;
                    }
                    offset += thickness;
                }
                if (cost < lowest)
                {
                    lowest = cost;
                    (best, cells) = (cells, best);
                }
            }
        }
        return best;
    }
}

internal sealed class MosaicView : DockPanel, IDisposable
{
    readonly MosaicGrid grid = new();
    readonly List<MosaicTile> tiles = [];
    readonly MosaicQueue queue = new();
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(100) };
    readonly LibVLC vlc;
    readonly Preferences prefs;
    readonly PlaybackOrder order;
    readonly IReadOnlyList<Entry> entries;
    readonly TextBlock status = new() { Foreground = Brushes.White, Margin = new Thickness(12, 6, 12, 6) };
    int revision = -1;
    bool paused, closed, fill = true;
    readonly DockPanel toolbar = new();
    readonly Button fit = new() { Content = Ui.Text("fit") };
    readonly Button pause = new() { Content = Ui.Text("pause") };
    Point pointer;
    long lastInput, lastTick;
    public MosaicView(LibVLC vlc, Preferences prefs, PlaybackOrder order, IReadOnlyList<Entry> entries, Action exit)
    {
        this.vlc = vlc;
        this.prefs = prefs;
        this.order = order;
        this.entries = entries;
        Focusable = true;
        Background = Brushes.Black;
        toolbar.Background = new SolidColorBrush(Color.FromRgb(16, 30, 43));
        var back = new Button { Content = "\uE72B", Style = (Style)FindResource("Icon"), ToolTip = "Esc" };
        back.Click += (_, _) => exit();
        fit.Click += (_, _) => ToggleFit();
        pause.Click += (_, _) => TogglePause();
        var end = new Button { Content = prefs.MosaicEnd.Label(true), ToolTip = Ui.Text("end_title") };
        end.Click += (_, _) =>
        {
            prefs.MosaicEnd = (VideoEnd)(((int)prefs.MosaicEnd + 1) % 3);
            end.Content = prefs.MosaicEnd.Label(true);
        };
        SetDock(end, Dock.Right);
        SetDock(pause, Dock.Right);
        SetDock(fit, Dock.Right);
        toolbar.Children.Add(back);
        toolbar.Children.Add(pause);
        toolbar.Children.Add(fit);
        toolbar.Children.Add(end);
        status.VerticalAlignment = VerticalAlignment.Center;
        status.TextTrimming = TextTrimming.CharacterEllipsis;
        toolbar.Children.Add(status);
        SetDock(toolbar, Dock.Top);
        Children.Add(toolbar);
        Children.Add(grid);
        Loaded += (_, _) =>
        {
            lastInput = lastTick = Environment.TickCount64;
            Sync();
            timer.Start();
        };
        timer.Tick += (_, _) =>
        {
            var now = Environment.TickCount64;
            var pos = Mouse.GetPosition(this);
            if (pos != pointer || Mouse.LeftButton == MouseButtonState.Pressed) lastInput = now;
            pointer = pos;
            bool show = paused || tiles.Count == 0 || now - lastInput < 2600;
            toolbar.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            Cursor = show ? null : Cursors.None;
            Sync();
            foreach (var tile in tiles.ToArray()) tile.Tick(now - lastTick, show);
            lastTick = now;
        };
    }
    internal void TogglePause()
    {
        lastInput = Environment.TickCount64;
        paused = !paused;
        pause.Content = Ui.Text(paused ? "resume" : "pause");
        foreach (var tile in tiles) tile.Pause(paused);
    }
    internal void ToggleFit()
    {
        lastInput = Environment.TickCount64;
        fill = !fill;
        fit.Content = Ui.Text(fill ? "fit" : "fill");
        foreach (var tile in tiles) tile.SetFill(fill);
    }
    public void Dispose()
    {
        closed = true;
        timer.Stop();
        foreach (var tile in tiles) tile.Dispose();
        tiles.Clear();
    }
    Entry? Next() => queue.Take(tiles.Select(x => x.Item));
    void Sync()
    {
        if (order.Revision == revision) return;
        revision = order.Revision;
        queue.Update(order.Playlist.Select(i => entries[i]), order.Current >= 0 ? entries[order.Current].Path : null);
        while (tiles.Count < prefs.MosaicCount && Next() is { } file)
        {
            var tile = new MosaicTile(vlc, prefs, Advance);
            tiles.Add(tile);
            grid.Children.Add(tile);
            tile.SetFill(fill);
            tile.Pause(paused);
            tile.LoadFile(file);
        }
        UpdateStatus();
    }
    void UpdateStatus() => status.Text = tiles.Count == 0 ? Ui.Text("no_media_available_to_play")
        : $"{tiles.Count} / {prefs.MosaicCount}     ·     " + Ui.Text("mosaic_keys");
    void Advance(MosaicTile tile, bool failed)
    {
        if (closed || !tiles.Contains(tile)) return;
        if (failed) queue.Reject(tile.Item);
        if (Next() is { } next) tile.LoadFile(next);
        else if (!failed) tile.LoadFile(tile.Item);
        else
        {
            tile.Dispose();
            tiles.Remove(tile);
            grid.Children.Remove(tile);
            UpdateStatus();
        }
    }
}

internal sealed class MosaicTile : DockPanel, IDisposable
{
    readonly VideoView video = new();
    readonly Image photo = new() { Stretch = Stretch.Uniform };
    readonly DockPanel controls = new() { Background = new SolidColorBrush(Color.FromRgb(16, 30, 43)) };
    readonly LibVLC vlc;
    readonly Preferences prefs;
    readonly Action<MosaicTile, bool> advance;
    readonly Button mute, restart;
    readonly Slider volume;
    Player? player;
    CancellationTokenSource? load;
    bool muted, paused, ended;
    double remaining;
    internal Entry Item { get; private set; } = null!;
    internal double Ratio => Item?.Metadata is { Width: > 0, Height: > 0 } d ? (double)d.Width / d.Height : 1;
    bool fill;
    internal void SetFill(bool useFill)
    {
        fill = useFill;
        photo.Stretch = fill ? Stretch.UniformToFill : Stretch.Uniform;
        CropVideo();
    }
    void CropVideo()
    {
        if (player == null || video.ActualWidth < 1 || video.ActualHeight < 1) return;
        player.CropGeometry = fill ? $"{Math.Round(video.ActualWidth)}:{Math.Round(video.ActualHeight)}" : "";
    }

    public MosaicTile(LibVLC vlc, Preferences prefs, Action<MosaicTile, bool> advance)
    {
        this.vlc = vlc;
        this.prefs = prefs;
        this.advance = advance;
        Margin = new Thickness(1);
        ClipToBounds = true;
        video.SizeChanged += (_, _) => CropVideo();
        muted = prefs.Muted;
        Button Icon(string glyph, string label)
        {
            var button = new Button { Content = glyph, ToolTip = Ui.Text(label), Style = (Style)FindResource("Icon") };
            controls.Children.Add(button);
            return button;
        }
        mute = Icon("", "mosaic_mute");
        mute.Click += (_, _) => { muted = !muted; Audio(); };
        restart = Icon("\uE72C", "restart_video");
        restart.Visibility = Visibility.Collapsed;
        restart.Click += (_, _) => LoadFile(Item);
        var next = Icon("\uE893", "mosaic_next");
        SetDock(next, Dock.Right);
        next.Click += (_, _) => advance(this, false);
        volume = new Slider { Style = (Style)FindResource("MediaSlider"), IsMoveToPointEnabled = true, Maximum = 100, Value = prefs.Volume, VerticalAlignment = VerticalAlignment.Center,
            ToolTip = Ui.Text("volume"), Margin = new Thickness(5, 0, 5, 0) };
        volume.ValueChanged += (_, _) => { muted = false; Audio(); };
        controls.Children.Add(volume);
        SetDock(controls, Dock.Bottom);
        Children.Add(controls);
        Children.Add(new Grid { ClipToBounds = true, Children = { photo, video } });
        Audio();
    }
    void Audio()
    {
        mute.Content = muted ? "\uE74F" : "\uE995";
        if (player == null) return;
        player.Volume = (int)volume.Value;
        player.Mute = muted;
    }
    internal void Pause(bool value)
    {
        paused = value;
        if (!ended) player?.SetPause(value);
    }
    internal void Tick(long elapsed, bool show)
    {
        controls.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (paused) return;
        if (remaining > 0 && (remaining -= elapsed) <= 0) ended = true;
        if (!ended) return;
        if (!Item.Video || prefs.MosaicEnd == VideoEnd.Next) advance(this, false);
        else if (prefs.MosaicEnd == VideoEnd.Repeat) LoadFile(Item);
        else restart.Visibility = Visibility.Visible;
    }
    internal async void LoadFile(Entry item)
    {
        Stop();
        restart.Visibility = Visibility.Collapsed;
        Item = item;
        (Parent as MosaicGrid)?.InvalidateMeasure();
        var token = (load = new()).Token;
        video.Visibility = item.Video ? Visibility.Visible : Visibility.Collapsed;
        photo.Visibility = item.Video ? Visibility.Collapsed : Visibility.Visible;
        void Post(Action action) => Dispatcher.InvokeAsync(() => { if (!token.IsCancellationRequested) action(); });
        try
        {
            // Let WPF create the native child handle before starting VLC.
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Loaded, token);
            if (token.IsCancellationRequested) return;
            if (item.Video)
            {
                if (item.Metadata == null)
                {
                    try { await Task.Run(() => Decoders.Probe(item, token), token); }
                    catch (Exception ex) { System.Diagnostics.Debug.WriteLine(ex); }
                    if (token.IsCancellationRequested) return;
                    (Parent as MosaicGrid)?.InvalidateMeasure();
                }
                var p = player = new Player(vlc) { EnableKeyInput = false, EnableMouseInput = false };
                video.MediaPlayer = p;
                CropVideo();
                p.Vout += (_, e) => { if (e.Count > 0) Post(CropVideo); };
                p.Paused += (_, _) => Post(() =>
                {
                    if (!paused && p.State == VLCState.Paused) ended = true;
                });
                p.EndReached += (_, _) => Post(() => ended = true);
                p.EncounteredError += (_, _) => Post(() => advance(this, true));
                p.Playing += (_, _) => Post(() =>
                {
                    Audio();
                    CropVideo();
                    p.SetRate(prefs.Speed);
                    if (paused) p.SetPause(true);
                });
                using var media = new Media(vlc, item.Path, FromType.FromPath);
                media.AddOption(":play-and-pause");
                Audio();
                if (!p.Play(media)) Post(() => advance(this, true));
            }
            else
            {
                var edge = (uint)Math.Clamp(Math.Max(ActualWidth, ActualHeight) * VisualTreeHelper.GetDpi(this).DpiScaleX, 720, 3840);
                var bitmap = await Decoders.Read(item, false, token, edge);
                if (token.IsCancellationRequested) return;
                photo.Source = bitmap;
                (Parent as MosaicGrid)?.InvalidateMeasure();
                if (item.Extension == "gif")
                {
                    AnimationBehavior.SetRepeatBehavior(photo, System.Windows.Media.Animation.RepeatBehavior.Forever);
                    AnimationBehavior.SetSourceUri(photo, new Uri(item.Path));
                }
                remaining = prefs.Seconds * 1000;
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex) { System.Diagnostics.Debug.WriteLine(ex); Post(() => advance(this, true)); }
    }
    void Stop()
    {
        load?.Cancel();
        load?.Dispose();
        load = null;
        ended = false;
        remaining = 0;
        if (player != null)
        {
            player.Stop();
            video.MediaPlayer = null;
            player.Dispose();
            player = null;
        }
        AnimationBehavior.SetSourceUri(photo, null);
        photo.Source = null;
    }
    public void Dispose() { Stop(); video.Dispose(); }
}
