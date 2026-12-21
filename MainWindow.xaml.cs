using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using LibVLCSharp.Shared;
using Microsoft.Win32;

namespace MidiaViewer;

public partial class MainWindow : Window
{
    readonly Preferences prefs;
    readonly LibVLC vlc = new("--no-video-title-show", "--no-osd", "--no-snapshot-preview", "--quiet");
    readonly Thumbs thumbs;
    ObservableCollection<Entry> entries = [];
    readonly PlaybackOrder order = new();
    readonly DispatcherTimer clock = new() { Interval = TimeSpan.FromMilliseconds(150) };
    readonly DispatcherTimer slide = new();
    readonly DispatcherTimer hideNotice = new() { Interval = TimeSpan.FromSeconds(2) };
    readonly Stopwatch idle = new();
    CancellationTokenSource? scan, display;
    string root = "";
    string[]? paths;
    Filter filter = new();
    bool gallery, waiting, closing;
    Entry? Current => order.Current >= 0 && order.Current < entries.Count ? entries[order.Current] : null;
    bool Editing => Sheet.IsVisible;
    static Visibility ShowIf(bool yes) => yes ? Visibility.Visible : Visibility.Collapsed;
    public MainWindow(string[] args, Preferences? preferences = null)
    {
        prefs = preferences ?? Preferences.Load();
        thumbs = new();
        InitializeComponent();
        SetupSliders();
        QueueList.SizeChanged += (_, _) => ScrollToCurrent();
        Editor.Changed += PreviewFilter;
        Editor.Applied += ApplyFilter;
        Tiles.ItemsSource = entries;
        Topmost = prefs.Top;
        Loaded += async (_, _) =>
        {
            AllowDrop = true;
            Drop += Dropped;
            PreviewDragOver += DragCheck;
            var overlay = Window.GetWindow(Stage);
            if (overlay != null && overlay != this) overlay.PreviewKeyDown += KeyInput;
            PreviewKeyDown += KeyInput;
            slide.Tick += (_, _) => { slide.Stop(); if (!gallery && !Editing && !MenuOpen && prefs.Automatic) Advance(1); };
            clock.Tick += Tick;
            hideNotice.Tick += (_, _) => { Notice.Visibility = Visibility.Collapsed; hideNotice.Stop(); };
            clock.Start();
            var inputs = args.Where(arg => !arg.Equals("--filters", StringComparison.OrdinalIgnoreCase)).ToArray();
            if (inputs is ["--explorer", var file] && File.Exists(file) && Library.Supported(file))
            {
                var selected = Path.GetFullPath(file);
                BeginLibrary(Path.GetDirectoryName(selected)!, null, selected);
            }
            else if (inputs.Length > 0) Open(inputs);
            else if (prefs.LastFolder is { Length: > 0 } last)
            {
                // An offline network or removable drive must not block the window or override a manual choice.
                var available = await Task.Run(() => Directory.Exists(last));
                if (closing || root != "") return;
                if (available) OpenFolder(last);
                else Toast(Ui.Text("last_folder_unavailable_choose_another_folder"));
            }
            if (root.Length > 0 && inputs.Length != args.Length) Filters();
        };
        Closing += (_, _) =>
        {
            closing = true;
            captionLifetime.Cancel();
            ShutdownWifi();
            if (preferences == null) prefs.Save();
            scan?.Cancel();
            filterJob?.Cancel();
            preview?.Cancel();
            clock.Stop();
            hideNotice.Stop();
            StopItem();
            Surface.Dispose();
            vlc.Dispose();
        };
    }
    void Choose(bool folders)
    {
        PauseForGrid();
        try
        {
            if (folders)
            {
                var d = new OpenFolderDialog { Title = Ui.Text("choose_a_photo_and_video_folder") };
                if (d.ShowDialog(this) == true) Open([d.FolderName]);
            }
            else
            {
                var d = new OpenFileDialog { Title = Ui.Text("choose_photos_and_videos"), Multiselect = true };
                if (d.ShowDialog(this) == true) Open(d.FileNames);
            }
        }
        finally { ResumeFromGrid(); }
    }
    void Dropped(object sender, DragEventArgs e)
    {
        e.Handled = true;
        if (e.Data.GetData(DataFormats.FileDrop) is string[] names) Open(names);
    }
    void DragCheck(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }
    void Open(string[] names)
    {
        var folder = names.FirstOrDefault(Directory.Exists);
        if (folder != null) { OpenFolder(folder); return; }
        var files = names.Where(n => File.Exists(n) && Library.Supported(n)).Select(Path.GetFullPath).ToArray();
        if (files.Length == 0) { Toast(Ui.Text("select_a_folder_or_a_supported_photo")); return; }
        BeginLibrary(Path.GetDirectoryName(files[0])!, files);
    }
    void OpenFolder(string folder)
    {
        prefs.LastFolder = Path.GetFullPath(folder);
        BeginLibrary(prefs.LastFolder, null);
    }
    void BeginLibrary(string folder, string[]? files, string? selected = null)
    {
        paths = files;
        root = folder;
        filter = new();
        CloseSheet();
        Start.Visibility = Visibility.Collapsed;
        gallery = selected == null && prefs.Gallery;
        Scan(selected);
    }
    async void Scan(string? selected)
    {
        scan?.Cancel();
        var request = scan = new CancellationTokenSource();
        var token = request.Token;
        var location = root;
        var list = paths;
        filterJob?.Cancel();
        filterJob = null;
        catalog.Clear();
        sharing?.Reset(list != null);
        notEvaluated = 0;
        StopItem();
        entries.Clear();
        thumbs.Reset();
        order.Reset(prefs.Shuffle);
        waiting = false;
        LayoutTiles();
        Reveal();
        Refresh();
        try
        {
            await Task.Run(async () =>
            {
                var batch = new List<Entry>();
                var elapsed = Stopwatch.StartNew();
                int batchSize = prefs.Shuffle && selected == null ? 64 : 1;
                async Task Send()
                {
                    await Dispatcher.InvokeAsync(() =>
                    {
                        if (token.IsCancellationRequested) return;
                        catalog.AddRange(batch);
                        sharing?.Append(batch);
                        if (filterJob != null || filter.Active) return;
                        foreach (var file in batch) { entries.Add(file); order.Append(); }
                        if (Tiles.SelectedIndex < 0) Tiles.SelectedIndex = 0;
                        if (!gallery && (order.Current < 0 || waiting)) Advance(1);
                        Refresh();
                    }, DispatcherPriority.Background, token);
                    batch.Clear();
                    elapsed.Restart();
                    batchSize = 256;
                }
                foreach (var file in Library.Scan(location, list, token, selected))
                {
                    batch.Add(file);
                    if (batch.Count >= batchSize || elapsed.ElapsedMilliseconds >= 100) await Send();
                }
                if (batch.Count > 0) await Send();
            }, token);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex) { if (!token.IsCancellationRequested) Toast(ex.Message); }
        finally
        {
            if (scan == request)
            {
                scan = null;
                sharing?.Complete();
            }
            request.Dispose();
            if (!token.IsCancellationRequested && filterJob == null && !filter.Active)
            {
                order.Complete = true;
                if (waiting && !gallery) Advance(1);
                Refresh();
            }
        }
    }
    void Advance(int dir)
    {
        if (gallery) { NavigateTile(dir); return; }
        waiting = false;
        var id = order.Move(dir);
        if (id < 0)
        {
            if (dir > 0 && !order.Complete) { waiting = true; Toast(Ui.Text("looking_for_more_media")); }
            else if (!order.HasPlayable && entries.Count > 0) Toast(Ui.Text("no_media_available_to_play"));
            else if (dir < 0) Toast(Ui.Text("start_of_history"));
            return;
        }
        ShowItem();
    }
    void LayoutTiles()
    {
        Header.Height = gallery ? 66 : 134;
        Footer.Height = gallery ? 68 : 135;
        Tiles.Visibility = ShowIf(gallery || prefs.Side);
        Tiles.HorizontalAlignment = gallery ? HorizontalAlignment.Stretch : HorizontalAlignment.Right;
        Tiles.Width = gallery ? double.NaN : 222;
        Tiles.Margin = gallery ? new Thickness(14, 69, 14, 73) : new Thickness(0, 102, 6, 101);
        GridShade.Visibility = ShowIf(gallery);
        if (Tiles.IsVisible && Tiles.SelectedItem != null) Tiles.ScrollIntoView(Tiles.SelectedItem);
    }
    void ToggleGallery(bool enable)
    {
        if (root == "" || enable == gallery) return;
        gallery = prefs.Gallery = enable;
        waiting = false;
        if (gallery) { slide.Stop(); PauseForGrid(); }
        LayoutTiles();
        if (!gallery)
        {
            if (Current == null) Advance(1);
            else { Tiles.SelectedIndex = order.Current; ResumeFromGrid(); }
        }
        else if (Tiles.SelectedIndex < 0 && entries.Count > 0) Tiles.SelectedIndex = 0;
        Reveal();
        Refresh();
    }
    void NavigateTile(int delta)
    {
        if (entries.Count == 0) return;
        Tiles.SelectedIndex = Math.Clamp(Tiles.SelectedIndex + delta, 0, entries.Count - 1);
        Tiles.ScrollIntoView(Tiles.SelectedItem);
        Refresh();
    }
    void OpenTile()
    {
        if (Tiles.SelectedIndex < 0) return;
        var index = Tiles.SelectedIndex;
        gallery = prefs.Gallery = false;
        LayoutTiles();
        order.Select(index);
        waiting = false;
        ShowItem();
        Stage.Focus();
    }
    void PickTile(object sender, MouseButtonEventArgs e)
    {
        if (ItemsControl.ContainerFromElement(Tiles, e.OriginalSource as DependencyObject) is ListBoxItem box && box.DataContext is Entry file)
        {
            Tiles.SelectedItem = file;
            OpenTile();
            e.Handled = true;
        }
    }
    void ThumbChanged(object sender, RoutedEventArgs e) => thumbs.Load((Image)sender);
    void ThumbData(object sender, DependencyPropertyChangedEventArgs e) => thumbs.Load((Image)sender);
    void ThumbUnloaded(object sender, RoutedEventArgs e) => Thumbs.Cancel((Image)sender);
    void Toast(string message)
    {
        Notice.Text = message;
        Notice.Visibility = Visibility.Visible;
        hideNotice.Stop();
        hideNotice.Start();
    }
    void Reveal()
    {
        idle.Restart();
        if (root != "" && !Editing) Hud.Visibility = Visibility.Visible;
        Stage.Cursor = null;
    }
    void Refresh()
    {
        if (root == "") return;
        var entry = gallery ? Tiles.SelectedItem as Entry : Current;
        Filename.Text = entry?.Name ?? new DirectoryInfo(root).Name;
        Filename.ToolTip = entry?.Path ?? root;
        var n = (gallery ? Tiles.SelectedIndex : order.Position) + 1;
        int total = gallery ? entries.Count : order.Playlist.Count;
        var summary = filter.Summary();
        var progress = order.Complete ? "" : Ui.Text("searching");
        var skipped = notEvaluated > 0 ? Ui.Format("without_metadata", notEvaluated) : "";
        var position = n > 0 ? $"{n:N0} / {total:N0}" : total == 1 ? Ui.Text("one_file") : Ui.Format("files_label", total);
        Count.Text = progress + position + skipped + (filter.Active ? "   ·   " + summary : "");
        Count.ToolTip = Count.Text;
        FilterBtn.ToolTip = filter.Active ? Ui.Text("edit_filters_v_hint") + summary : Ui.Text("filters_v_hint");
        ClearBtn.Visibility = ShowIf(filter.Active);
        Empty.Text = !order.Complete ? Ui.Text("searching_for_media") : filter.Active ? Ui.Text("no_matches_for_these_filters") : Ui.Text("no_supported_media_in_this_folder");
        EmptyDetail.Text = summary + skipped;
        EmptyActions.Visibility = ShowIf(filter.Active);
        EmptyPane.Visibility = ShowIf(entries.Count == 0 && !Editing);
        Footer.Visibility = ShowIf(entries.Count > 0);
        RefreshPlaylist();
        ShuffleBtn.ToolTip = prefs.Shuffle ? Ui.Text("restore_folder_order_r") : Ui.Text("shuffle_and_play_r");
        var video = !gallery && Current?.Video == true;
        Timeline.Visibility = VolumeTools.Visibility = VideoTools.Visibility =
            RestartBtn.Visibility = FrameBtn.Visibility = ShowIf(video);
        ZoomTools.Visibility = PhotoTools.Visibility = ShowIf(!video && !gallery);
        Transport.Visibility = ShowIf(!gallery);
        MediaTools.Visibility = ShowIf(!gallery && entry != null);
        SideBtn.Visibility = ShowIf(!gallery);
        var active = (Brush)FindResource("Ice");
        foreach (var (button, on) in new[] { (GridBtn, gallery), (FilterBtn, filter.Active), (PinBtn, Topmost), (ShuffleBtn, prefs.Shuffle), (AutoBtn, prefs.Automatic), (SideBtn, prefs.Side) })
            button.Foreground = on ? active : Brushes.White;
        Aspect.Content = FitNames[(int)prefs.Fit];
        Interval.Content = $"{prefs.Seconds:0.##} s";
        UpdateVolume();
        UpdateZoom();
        LoopTrack.Background = RepeatVideo ? active : Brushes.SlateGray;
        LoopDot.HorizontalAlignment = RepeatVideo ? HorizontalAlignment.Right : HorizontalAlignment.Left;
        LoopDot.Fill = RepeatVideo ? Brushes.MidnightBlue : Brushes.White;
        LoopBtn.ToolTip = (RepeatVideo ? Ui.Text("loop_video") : prefs.Automatic ? Ui.Text("play_next_when_finished") : Ui.Text("pause_at_the_start_when_finished")) + "  ·  Shift + T";
        AutoBtn.ToolTip = (prefs.Automatic ? Ui.Text("automatic_slideshow_on") : Ui.Text("manual_mode")) + "  ·  T";
        Speed.Content = $"{prefs.Speed:0.##}×";
        PlayBtn.Content = (video ? !paused : prefs.Automatic) ? "\uE769" : "\uE768";
        PlayBtn.ToolTip = (video ? paused ? Ui.Text("resume") : Ui.Text("pause") : prefs.Automatic ? Ui.Text("pause_slideshow") : Ui.Text("start_slideshow")) + Ui.Text("space_hint");
    }
    void Tick(object? sender, EventArgs e)
    {
        if (!gallery && Current != null && order.Complete && idle.ElapsedMilliseconds > 2600 && !Editing && !MenuOpen && !playlistOpen && !seeking &&
            !Header.IsMouseOver && !Footer.IsMouseOver && !Tiles.IsMouseOver && Mouse.LeftButton != MouseButtonState.Pressed)
        {
            Hud.Visibility = Visibility.Collapsed;
            Stage.Cursor = Cursors.None;
        }
        if (player == null || gallery || seeking) return;
        long len = player.Length, now = player.Time;
        if (len > 0) Seek.Value = Math.Clamp((double)now / len, 0, 1);
        Elapsed.Text = Details.Time(now);
        Total.Text = Details.Time(len);
    }
}


