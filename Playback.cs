using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using LibVLCSharp.Shared;
using XamlAnimatedGif;
using Player = LibVLCSharp.Shared.MediaPlayer;

namespace MidiaViewer;

public partial class MainWindow
{
    Player? player;
    bool paused, ready, seeking, resumeVideo;
    bool heldAtEnd;
    int? selectedAudio, selectedSub;
    int angle;
    double zoom = 1, flipX = 1, flipY = 1;
    Point? drag;
    void StopItem()
    {
        HideMenu(false);
        slide.Stop();
        display?.Cancel();
        display?.Dispose();
        display = null;
        ready = seeking = paused = resumeVideo = heldAtEnd = false;
        if (player is { } p)
        {
            player = null;
            p.Stop();
            Surface.MediaPlayer = null;
            p.Dispose();
        }
        AnimationBehavior.SetSourceUri(Photo, null);
        Photo.Source = null;
        ResetView();
    }
    async void ShowItem(bool replay = false)
    {
        if (Current is not { } item || closing) return;
        StopItem();
        if (!replay) selectedAudio = selectedSub = null;
        var ct = (display = new CancellationTokenSource()).Token;
        Tiles.SelectedIndex = order.Current;
        if (Tiles.IsVisible) Tiles.ScrollIntoView(item);
        CanvasView.Visibility = ShowIf(!item.Video);
        Refresh();
        // Input and library changes reveal the HUD. Playback events preserve its idle timer.
        try
        {
            if (item.Video) PlayVideo(item, ct);
            else
            {
                var bitmap = await Decoders.Read(item, false, ct);
                if (ct.IsCancellationRequested) return;
                Photo.Source = bitmap;
                if (item.Extension == "gif")
                {
                    AnimationBehavior.SetRepeatBehavior(Photo, System.Windows.Media.Animation.RepeatBehavior.Forever);
                    AnimationBehavior.SetSourceUri(Photo, new Uri(item.Path));
                }
                ready = true;
                ApplyFit();
                StartSlide();
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine(ex);
            if (!ct.IsCancellationRequested) Failed();
        }
    }
    async void Failed()
    {
        if (closing || display == null) return;
        var token = display.Token;
        order.MarkFailed();
        Toast(Ui.Text("could_not_open") + Current?.Name);
        await Task.Delay(650);
        if (!token.IsCancellationRequested && !gallery && !Editing)
        {
            StopItem();
            Advance(1);
        }
    }
    void VideoEnded()
    {
        if (mosaic != null || gallery || Editing) { resumeVideo = true; return; }
        switch (prefs.CurrentEnd)
        {
            case VideoEnd.Next: Advance(1); break;
            case VideoEnd.Repeat: ShowItem(replay: true); break;
            case VideoEnd.Hold:
                heldAtEnd = paused = true;
                Refresh();
                break;
        }
    }
    void PlayVideo(Entry item, CancellationToken ct)
    {
        Seek.Value = 0;
        Elapsed.Text = Total.Text = "00:00";
        var p = player = new Player(vlc) { EnableKeyInput = false, EnableMouseInput = false };
        Surface.MediaPlayer = p;
        // LibVLC notifications run on native threads. Always return to the dispatcher before touching playback.
        void Post(Action action)
        {
            if (!ct.IsCancellationRequested)
                Dispatcher.InvokeAsync(() => { if (!ct.IsCancellationRequested && player == p) action(); });
        }
        // VLC pauses at EOF with the decoded frame still attached. Ignore explicit UI pauses.
        p.Paused += (_, _) => Post(() =>
        {
            if (!paused && !resumeVideo && p.State == VLCState.Paused) VideoEnded();
        });
        p.EndReached += (_, _) => Post(VideoEnded);
        p.EncounteredError += (_, _) => Post(Failed);
        p.Playing += (_, _) => Post(() =>
        {
            if (!ready)
            {
                ready = true;
                p.Volume = prefs.Volume;
                p.Mute = prefs.Muted;
                p.SetRate(prefs.Speed);
                if (selectedAudio is int audio) p.SetAudioTrack(audio);
                if (selectedSub is int sub) p.SetSpu(sub);
                if (menu is "audioMenu" or "subMenu") PopulateMenu();
                ApplyFit();
            }
            if (mosaic != null || gallery || Editing || paused)
            {
                if (!paused) resumeVideo = true;
                p.SetPause(true);
            }
        });
        p.Vout += (_, e) => { if (e.Count > 0) Post(ApplyFit); };
        using var media = new Media(vlc, item.Path, FromType.FromPath);
        media.AddOption(":play-and-pause");
        if (prefs.Muted) p.Mute = true;
        if (!p.Play(media)) Failed();
    }
    void StartSlide()
    {
        slide.Stop();
        if (!ready || player != null || mosaic != null || gallery || Editing || MenuOpen || !prefs.Automatic || waiting || closing) return;
        slide.Interval = TimeSpan.FromSeconds(prefs.Seconds);
        slide.Start();
    }
    void PauseForGrid()
    {
        slide.Stop();
        if (player != null && !paused) { resumeVideo = true; player.SetPause(true); }
    }
    void ResumeFromGrid()
    {
        if (mosaic != null || gallery || Editing || closing) return;
        if (player != null && resumeVideo)
        {
            resumeVideo = false;
            if (player.State == VLCState.Ended) VideoEnded();
            else player.SetPause(false);
        }
        StartSlide();
    }
    void ResetView()
    {
        angle = 0;
        zoom = flipX = flipY = 1;
        Pan.X = Pan.Y = 0;
        Photo.LayoutTransform = Transform.Identity;
    }
    void ApplyFit()
    {
        if (Stage.ActualWidth <= 0 || Stage.ActualHeight <= 0) return;
        var dpi = VisualTreeHelper.GetDpi(Stage);
        double w = Stage.ActualWidth, h = Stage.ActualHeight;
        if (player is { } p)
        {
            string ratio = $"{Math.Round(w * dpi.DpiScaleX)}:{Math.Round(h * dpi.DpiScaleY)}";
            p.AspectRatio = prefs.Fit == FitMode.Stretch ? ratio : null;
            p.CropGeometry = prefs.Fit == FitMode.Fill ? ratio : "";
            p.Scale = prefs.Fit == FitMode.Original ? 1 : 0;
            return;
        }
        if (Current?.Metadata is not { } d || d.Width <= 0 || d.Height <= 0) return;
        var rotated = angle % 180 != 0;
        var px = (rotated ? d.Height : d.Width) / dpi.DpiScaleX;
        var py = (rotated ? d.Width : d.Height) / dpi.DpiScaleY;
        var scale = prefs.Fit switch
        {
            FitMode.Fit => Math.Min(w / px, h / py),
            FitMode.Fill => Math.Max(w / px, h / py),
            _ => 1
        };
        double width = zoom * (prefs.Fit == FitMode.Stretch ? w : px * scale);
        double height = zoom * (prefs.Fit == FitMode.Stretch ? h : py * scale);
        Photo.Width = rotated ? height : width;
        Photo.Height = rotated ? width : height;
        var transform = new TransformGroup();
        transform.Children.Add(new RotateTransform(angle));
        transform.Children.Add(new ScaleTransform(flipX, flipY));
        Photo.LayoutTransform = transform;
        var x = Math.Max(0, (width - w) / 2); var y = Math.Max(0, (height - h) / 2);
        Pan.X = Math.Clamp(Pan.X, -x, x);
        Pan.Y = Math.Clamp(Pan.Y, -y, y);
    }
    void Resized(object sender, SizeChangedEventArgs e) { if (IsLoaded) ApplyFit(); }
    void PanStart(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2) { Run("full"); return; }
        drag = e.GetPosition(Stage);
        CanvasView.CaptureMouse();
    }
    void PointerMove(object sender, MouseEventArgs e)
    {
        Reveal();
        if (drag is { } origin && e.LeftButton == MouseButtonState.Pressed)
        {
            var point = e.GetPosition(Stage);
            Pan.X += point.X - origin.X; Pan.Y += point.Y - origin.Y;
            drag = point;
            ApplyFit();
        }
    }
    void PointerUp(object sender, MouseButtonEventArgs e)
    {
        drag = null;
        CanvasView.ReleaseMouseCapture();
    }
    void Magnify(double factor)
    {
        zoom = Math.Clamp(zoom * factor, .05, 32);
        ApplyFit();
        UpdateZoom();
        Toast($"Zoom   {zoom:P0}");
    }
    void Wheel(object sender, MouseWheelEventArgs e)
    {
        if (Editing || Flyout.IsMouseOver || PlaylistPane.IsMouseOver || Tiles.IsMouseOver || gallery || Current == null) return;
        Reveal();
        if (player == null) Magnify(e.Delta > 0 ? 1.2 : 1 / 1.2);
        else Volume(Math.Sign(e.Delta) * 5);
        e.Handled = true;
    }
    void Jump(int seconds)
    {
        if (player is not { IsSeekable: true } p) return;
        heldAtEnd = false;
        p.Time = Math.Clamp(p.Time + seconds * 1000L, 0, Math.Max(0, p.Length - 1));
    }
    void Volume(int change)
    {
        SetVolume(prefs.Volume + change);
        Toast(Ui.Format("volume_label", prefs.Volume));
    }
    void SetVolume(int value)
    {
        prefs.Volume = Math.Clamp(value, 0, 100);
        prefs.Muted = false;
        if (player != null) { player.Mute = false; player.Volume = prefs.Volume; }
        UpdateVolume();
    }
    static readonly float[] Speeds = [.25f, .5f, .75f, 1, 1.25f, 1.5f, 1.75f, 2, 2.5f, 3, 3.5f, 4];
    void Rate(int direction)
    {
        int next = Math.Clamp(Array.IndexOf(Speeds, prefs.Speed) + direction, 0, Speeds.Length - 1);
        SetRate(Speeds[next]);
    }
    void SetRate(float speed)
    {
        prefs.Speed = speed;
        player?.SetRate(prefs.Speed);
        Toast($"{prefs.Speed:0.##}×");
        Refresh();
    }
}
