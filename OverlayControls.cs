using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace MidiaViewer;

public partial class MainWindow
{
    static readonly string[] FitNames = [Ui.Text("fit"), Ui.Text("fill"), Ui.Text("stretch"), Ui.Text("original")];
    string? menu;
    bool MenuOpen => menu != null;
    bool updatingSliders;

    void SetupSliders()
    {
        // Treat a press anywhere along the track as the start of a drag.
        foreach (var slider in new[] { Seek, VolumeBar, ZoomBar })
        {
            void MoveTo(MouseEventArgs e)
            {
                const double radius = 6;
                double fraction = Math.Clamp((e.GetPosition(slider).X - radius) / Math.Max(1, slider.ActualWidth - 2 * radius), 0, 1);
                slider.Value = slider.Minimum + fraction * (slider.Maximum - slider.Minimum);
                if (slider == Seek && player != null) Elapsed.Text = Details.Time((long)(player.Length * fraction));
            }
            slider.PreviewMouseLeftButtonDown += (_, e) =>
            {
                e.Handled = true;
                if (!slider.CaptureMouse()) return;
                if (slider == Seek) seeking = true;
                MoveTo(e);
            };
            slider.PreviewMouseMove += (_, e) =>
            {
                if (slider.IsMouseCaptured && e.LeftButton == MouseButtonState.Pressed) MoveTo(e);
            };
            slider.PreviewMouseLeftButtonUp += (_, e) =>
            {
                if (!slider.IsMouseCaptured) return;
                e.Handled = true;
                MoveTo(e);
                if (slider == Seek && player is { IsSeekable: true }) { heldAtEnd = false; player.Position = (float)Seek.Value; }
                slider.ReleaseMouseCapture();
            };
            slider.LostMouseCapture += (_, _) => { if (slider == Seek) seeking = false; };
        }
    }

    void UpdateVolume()
    {
        updatingSliders = true;
        VolumeBar.Value = prefs.Volume;
        updatingSliders = false;
        Sound.Content = prefs.Muted || prefs.Volume == 0 ? "\uE74F" : prefs.Volume switch
        {
            <= 33 => "\uE993", <= 66 => "\uE994", _ => "\uE995"
        };
        Sound.ToolTip = prefs.Muted ? Ui.Text("unmute_x") : Ui.Text("mute_x");
        VolumeValue.Text = prefs.Muted ? Ui.Text("muted") : $"{prefs.Volume}%";
        VolumeBar.Opacity = prefs.Muted ? .55 : 1;
    }
    void VolumeChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!updatingSliders && IsLoaded) SetVolume((int)Math.Round(e.NewValue));
    }
    void UpdateZoom()
    {
        // A logarithmic scale keeps small adjustments near 100% practical up to 32×.
        updatingSliders = true;
        ZoomBar.Value = Math.Log2(zoom);
        updatingSliders = false;
        ZoomValue.Content = $"{zoom * 100:0}%";
        var accent = (Brush)FindResource("Ice");
        FlipX.Foreground = flipX < 0 ? accent : Brushes.White;
        FlipY.Foreground = flipY < 0 ? accent : Brushes.White;
    }
    void ZoomChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (updatingSliders || !IsLoaded) return;
        zoom = Math.Abs(e.NewValue) < .09 ? 1 : Math.Clamp(Math.Pow(2, e.NewValue), .05, 32);
        ApplyFit();
        UpdateZoom();
    }
    void SetFit(FitMode mode)
    {
        prefs.Fit = mode;
        zoom = 1;
        Pan.X = Pan.Y = 0;
        ApplyFit();
    }

    Button MenuAnchor => menu switch
    {
        "endMenu" => LoopBtn,
        "audioMenu" => AudioBtn,
        "subMenu" => SubtitleBtn,
        "speedMenu" => Speed,
        _ => Aspect
    };
    void DismissMenu(object sender, MouseButtonEventArgs e)
    {
        if (MenuOpen && !Flyout.IsMouseOver && !MenuAnchor.IsMouseOver) HideMenu();
    }
    void HideMenu(bool resume = true)
    {
        if (!MenuOpen) return;
        MenuAnchor.ClearValue(BackgroundProperty);
        menu = null;
        Flyout.Visibility = Visibility.Collapsed;
        Choices.Children.Clear();
        if (resume) { Reveal(); StartSlide(); }
    }
    void ToggleMenu(string command)
    {
        if (menu == command) { HideMenu(); return; }
        HideMenu(false);
        Notice.Visibility = Visibility.Collapsed;
        slide.Stop();
        menu = command;
        var anchor = MenuAnchor;
        anchor.Background = new SolidColorBrush(Color.FromArgb(55, 130, 229, 211));
        var right = Stage.ActualWidth - anchor.TranslatePoint(new Point(anchor.ActualWidth, 0), Stage).X;
        Flyout.Margin = new Thickness(0, 97, Math.Clamp(right, 15, Math.Max(15, Stage.ActualWidth - Flyout.Width - 15)), 112);
        Flyout.Visibility = Visibility.Visible;
        PopulateMenu();
    }
    void PopulateMenu()
    {
        Choices.Children.Clear();
        MenuScroll.ScrollToTop();
        void Option(Panel panel, string title, bool active, Action select)
        {
            var button = new Button
            {
                Content = new TextBlock
                {
                    Text = (active ? "✓  " : "") + title,
                    TextTrimming = TextTrimming.CharacterEllipsis
                },
                ToolTip = title,
                Padding = new Thickness(6, 4, 6, 4)
            };
            AutomationProperties.SetName(button, title);
            if (active)
            {
                button.Foreground = (Brush)FindResource("Ice");
                button.Background = new SolidColorBrush(Color.FromArgb(44, 130, 229, 211));
            }
            button.Click += (_, _) => { HideMenu(); select(); Refresh(); };
            panel.Children.Add(button);
        }
        if (menu == "endMenu")
        {
            MenuTitle.Text = Ui.Text("end_title");
            foreach (var mode in Enum.GetValues<VideoEnd>())
                Option(Choices, mode.Label(), prefs.CurrentEnd == mode, () => prefs.CurrentEnd = mode);
        }
        else if (menu == "aspectMenu")
        {
            MenuTitle.Text = Ui.Text("aspect_ratio");
            foreach (var mode in Enum.GetValues<FitMode>())
                Option(Choices, FitNames[(int)mode], prefs.Fit == mode, () => SetFit(mode));
        }
        else if (menu == "speedMenu")
        {
            MenuTitle.Text = Ui.Text("speed");
            var grid = new UniformGrid { Columns = 3 };
            Choices.Children.Add(grid);
            foreach (var rate in Speeds)
                Option(grid, $"{rate:0.##}×", prefs.Speed == rate, () => SetRate(rate));
        }
        else if (player != null)
        {
            bool audio = menu == "audioMenu";
            MenuTitle.Text = audio ? Ui.Text("audio_track") : Ui.Text("subtitles");
            if (!audio && Current is { Video:true } video)
                Option(Choices, Ui.Text("cap_create") + "…", false, () => OpenCaptions(video));
            var tracks = audio ? player.AudioTrackDescription : player.SpuDescription;
            if (tracks == null || !tracks.Any(t => t.Id >= 0))
            {
                Choices.Children.Add(new TextBlock
                {
                    Text = !ready ? Ui.Text("loading_tracks") : audio ? Ui.Text("no_audio_track") : Ui.Text("no_subtitles_available"),
                    Margin = new Thickness(8, 6, 8, 12)
                });
                return;
            }
            int current = audio ? player.AudioTrack : player.Spu;
            if (!audio || tracks.Any(t => t.Id == -1))
                Option(Choices, Ui.Text("turn_off"), current == -1, () => SelectTrack(audio, -1, ""));
            foreach (var track in tracks.Where(t => t.Id >= 0))
                Option(Choices, track.Name, current == track.Id, () => SelectTrack(audio, track.Id, track.Name));
        }
    }
    void SelectTrack(bool audio, int id, string title)
    {
        if (player == null) return;
        if (!(audio ? player.SetAudioTrack(id) : player.SetSpu(id)))
        {
            Toast(Ui.Text("could_not_select_track"));
            return;
        }
        if (audio) selectedAudio = id;
        else selectedSub = id;
        Toast((audio ? Ui.Text("audio") : Ui.Text("subtitles")) + "   ·   " + (id < 0 ? Ui.Text("off") : title));
    }
}
