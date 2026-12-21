using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Media;

namespace MidiaViewer;

public partial class MainWindow
{
    Action? accept;
    UIElement? previousFocus;
    void BeginSheet(string title)
    {
        previousFocus = Keyboard.FocusedElement as UIElement;
        Notice.Visibility = Visibility.Collapsed;
        Hud.Visibility = Visibility.Collapsed;
        PlaylistPane.Visibility = Visibility.Collapsed;
        EmptyPane.Visibility = Visibility.Collapsed;
        PauseForGrid();
        SheetTitle.Text = title;
        SheetBody.Children.Clear();
        Sheet.Visibility = Visibility.Visible;
        SheetScroll.ScrollToTop();
        SheetScroll.Focus();
        accept = () => CloseSheet();
    }
    void CloseSheet(bool resume = true)
    {
        if (!Editing) return;
        preview?.Cancel();
        Editor.Visibility = Visibility.Collapsed;
        Guide.Visibility = Visibility.Collapsed;
        SheetScroll.Visibility = Visibility.Visible;
        accept = null;
        Sheet.Visibility = Visibility.Collapsed;
        SheetBody.Children.Clear();
        if (resume) ResumeFromGrid();
        Refresh();
        Reveal();
        if (previousFocus is not { IsVisible: true } || !previousFocus.Focus()) Stage.Focus();
        previousFocus = null;
    }
    TextBlock Label(string text, bool accent = false)
    {
        var b = new TextBlock
        {
            Text = text,
            TextWrapping = TextWrapping.Wrap,
            FontSize = 15,
            Margin = new Thickness(0, 5, 0, 6),
            Foreground = (Brush)FindResource(accent ? "Ice" : "Dim")
        };
        SheetBody.Children.Add(b);
        return b;
    }
    StackPanel Row()
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 5, 0, 8) };
        SheetBody.Children.Add(panel); return panel;
    }
    static TextBox Field(StackPanel row, string title, string value, double width = 295)
    {
        var box = new TextBox { Text = value, Width = width };
        AutomationProperties.SetName(box, title);
        var panel = new StackPanel { Margin = new Thickness(0, 0, 12, 0) };
        panel.Children.Add(new TextBlock { Text = title, Margin = new Thickness(0, 0, 0, 5) });
        panel.Children.Add(box);
        row.Children.Add(panel);
        return box;
    }
    void Submit(string label, Action action)
    {
        var row = Row();
        var button = new Button { Content = label, Style = (Style)FindResource("Action") };
        accept = action;
        button.Click += (_, _) => action();
        row.Children.Add(button);
        row.Children.Add(new Button { Content = Ui.Text("cancel"), Tag = "close" });
    }
    static double? Numeric(TextBox box)
    {
        var s = box.Text.Trim().Replace(',', '.');
        if (s == "") return null;
        if (double.TryParse(s, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var d) && double.IsFinite(d)) return d;
        box.Focus(); throw new FormatException(Ui.Text("enter_positive_numbers_only"));
    }
    void SetInterval(double seconds)
    {
        prefs.Seconds = Math.Round(seconds, 2);
        StartSlide();
        Refresh();
        Toast(Ui.Format("photos_s", prefs.Seconds));
    }
    void IntervalSheet()
    {
        BeginSheet(Ui.Text("photo_display_time"));
        var input = Field(Row(), Ui.Text("seconds_per_photo"), prefs.Seconds.ToString("0.##"));
        Label(Ui.Text("from_0_1_to_86_400_seconds"));
        Submit(Ui.Text("save"), () =>
        {
            try
            {
                var seconds = Numeric(input);
                if (seconds is not (>= 0.1 and <= 86400)) throw new FormatException(Ui.Text("invalid_interval"));
                CloseSheet();
                SetInterval(seconds.Value);
            }
            catch (FormatException e) { Toast(e.Message); }
        });
        input.Focus(); input.SelectAll();
    }
    async void Info(Entry? item)
    {
        if (item == null) return;
        BeginSheet(Ui.Text("media_info"));
        Label(item.Name, true);
        Label(item.Path);
        Label($"{item.Bytes / 1048576d:N2} MB    ·    {item.Kind}");
        var status = Label(Ui.Text("reading_metadata"));
        var row = Row();
        row.Children.Add(new Button { Tag = "locate", Content = Ui.Text("show_in_explorer") });
        row.Children.Add(new Button { Tag = "copy", Content = Ui.Text("copy_path") });
        try
        {
            var d = await Task.Run(() => Decoders.Probe(item, default));
            status.Text = $"{d.Width} × {d.Height} px    ·    {d.Orientation}" + (item.Video ? "    ·    " + Details.Time(d.Milliseconds) : "") + "\n\n" + d.Exif;
        }
        catch (Exception) { status.Text = Ui.Text("metadata_unavailable"); }
    }
    void Help()
    {
        BeginSheet(Ui.Text("keyboard_shortcuts"));
        SheetScroll.Visibility = Visibility.Collapsed;
        Guide.Visibility = Visibility.Visible;
        Guide.Open(playlistOpen ? ShortcutGuide.Category.Playlist :
            gallery ? ShortcutGuide.Category.Gallery :
            Current == null ? ShortcutGuide.Category.General :
            Current.Video ? ShortcutGuide.Category.Videos : ShortcutGuide.Category.Photos);
    }
}
