using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace MidiaViewer;

public partial class FilterEditor : UserControl
{
    readonly Dictionary<string, TextBox> fields = [];
    readonly Dictionary<TextBox, TextBlock> errors = [];
    bool updating;
    TextBox? invalid;
    Filter? draft;
    public event Action<Filter?>? Changed;
    public event Action<Filter>? Applied;

    public FilterEditor()
    {
        InitializeComponent();
        Pair(Basic, "name", Ui.Text("file_name"), "ext", Ui.Text("extensions_jpg_mp4"));
        Pair(Duration, "from", Ui.Text("min_duration_s"), "to", Ui.Text("max_duration_s"));
        Pair(Extra, "include", Ui.Text("include_subfolders"), "exclude", Ui.Text("exclude_subfolders"));
        Extra.Children.Add(new TextBlock
        {
            Text = Ui.Text("separate_folders_with_commas_use_a_slash"),
            FontSize = 13,
            Foreground = (Brush)FindResource("Dim"),
            Margin = new Thickness(0, 0, 0, 12)
        });
        Pair(Extra, "small", Ui.Text("min_size_mb"), "large", Ui.Text("max_size_mb"));
        Pair(Extra, "narrow", Ui.Text("min_width_px"), "wide", Ui.Text("max_width_px"));
        Pair(Extra, "short", Ui.Text("min_height_px"), "tall", Ui.Text("max_height_px"));
        foreach (RadioButton b in Types.Children.Cast<RadioButton>().Concat(Shapes.Children.Cast<RadioButton>()))
        {
            b.Checked += (_, _) => UpdateDraft();
            b.PreviewKeyDown += ChoiceKey;
        }
    }

    void Pair(Panel host, string key1, string label1, string key2, string label2)
    {
        var row = new UniformGrid { Rows = 1, Margin = new Thickness(-7, 0, -7, 12) };
        host.Children.Add(row);
        foreach (var (key, label) in new[] { (key1, label1), (key2, label2) })
        {
            var col = new StackPanel { Margin = new Thickness(7, 0, 7, 0) };
            var caption = new TextBlock { Text = label, Style = (Style)FindResource("Caption") };
            var box = new TextBox { MaxLength = 1024 };
            AutomationProperties.SetName(box, label);
            AutomationProperties.SetLabeledBy(box, caption);
            var error = new TextBlock
            {
                Foreground = new SolidColorBrush(Color.FromRgb(255, 190, 151)),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 4, 0, 0),
                Visibility = Visibility.Collapsed
            };
            AutomationProperties.SetLiveSetting(error, AutomationLiveSetting.Assertive);
            box.TextChanged += (_, _) => UpdateDraft();
            col.Children.Add(caption); col.Children.Add(box); col.Children.Add(error);
            fields.Add(key, box); errors.Add(box, error);
            row.Children.Add(col);
        }
    }
    void ChoiceKey(object sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.A or Key.D or Key.Left or Key.Right) || Keyboard.Modifiers != ModifierKeys.None) return;
        var b = (RadioButton)sender;
        var group = (Panel)b.Parent;
        int count = group.Children.Count, index = group.Children.IndexOf(b);
        var next = (RadioButton)group.Children[(index + count + (e.Key is Key.A or Key.Left ? -1 : 1)) % count];
        next.IsChecked = true;
        next.Focus();
        e.Handled = true;
    }

    public void Edit(Filter original)
    {
        SetExpanded(false);
        Scroll.ScrollToTop();
        Populate(original);
        ((RadioButton)Types.Children[original.Kind]).Focus();
    }
    void Populate(Filter f)
    {
        updating = true;
        ((RadioButton)Types.Children[f.Kind]).IsChecked = true;
        ((RadioButton)Shapes.Children[f.Orientation]).IsChecked = true;
        fields["name"].Text = f.Search;
        fields["ext"].Text = string.Join(", ", f.Extensions);
        fields["include"].Text = string.Join(", ", f.Include);
        fields["exclude"].Text = string.Join(", ", f.Exclude);
        void Put(string key, double? value) => fields[key].Text = value?.ToString("0.################", CultureInfo.CurrentCulture) ?? "";
        Put("from", f.MinSeconds); Put("to", f.MaxSeconds); Put("small", f.MinMb); Put("large", f.MaxMb);
        Put("narrow", f.MinWidth == 0 ? null : f.MinWidth); Put("wide", f.MaxWidth == 0 ? null : f.MaxWidth);
        Put("short", f.MinHeight == 0 ? null : f.MinHeight); Put("tall", f.MaxHeight == 0 ? null : f.MaxHeight);
        updating = false;
        UpdateDraft();
    }

    void Problem(string key, string text)
    {
        var box = fields[key];
        invalid ??= box;
        box.Tag = "error";
        AutomationProperties.SetHelpText(box, text);
        errors[box].Text = text;
        errors[box].Visibility = Visibility.Visible;
    }
    double? Number(string key, bool pixels)
    {
        var text = fields[key].Text.Trim().Replace(',', '.');
        if (text == "") return null;
        if (!double.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double n) || !double.IsFinite(n)
            || (pixels && (n < 1 || n > int.MaxValue || n != Math.Truncate(n))))
        {
            Problem(key, pixels ? Ui.Text("enter_a_whole_number_of_at_least") : Ui.Text("enter_a_number_greater_than_or_equal"));
            return null;
        }
        return n;
    }

    void UpdateDraft()
    {
        if (updating) return;
        invalid = null;
        foreach (var (box, error) in errors)
        {
            if (error.Visibility != Visibility.Visible) continue;
            error.Visibility = Visibility.Collapsed;
            box.Tag = null;
            AutomationProperties.SetHelpText(box, "");
        }
        static int Selected(Panel p) => p.Children.Cast<RadioButton>().ToList().FindIndex(r => r.IsChecked == true);
        var kind = Selected(Types);
        Duration.Visibility = kind == 2 ? Visibility.Visible : Visibility.Collapsed;
        bool suspended = fields["from"].Text.Trim() != "" || fields["to"].Text.Trim() != "";
        Hint.Text = kind == 2 ? Ui.Text("leave_both_fields_empty_to_include_any") :
            suspended ? Ui.Text("duration_filter_paused_select_videos_to_restore") : Ui.Text("select_videos_to_filter_by_duration");
        (double? lo, double? hi) Limits(string first, string last, string unit)
        {
            var lo = Number(first, unit == "px");
            var hi = Number(last, unit == "px");
            if (lo > hi) Problem(last, Ui.Format("maximum_must_be_at_least", lo, unit));
            return (lo, hi);
        }
        (double? lo, double? hi) time = kind == 2 ? Limits("from", "to", "s") : (null, null);
        var size = Limits("small", "large", "MB");
        var width = Limits("narrow", "wide", "px");
        var height = Limits("short", "tall", "px");
        string[] Terms(string key) => Filter.Split(fields[key].Text)
            .Select(v => key == "ext" ? v.TrimStart('.') : v.Replace('\\', '/').Trim('/'))
            .Where(v => v.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var include = Terms("include");
        var exclude = Terms("exclude");
        if (include.Intersect(exclude, StringComparer.OrdinalIgnoreCase).Any())
            Problem("exclude", Ui.Text("remove_the_folder_that_is_also_included"));
        int extra = fields.Values.Count(b => Extra.IsAncestorOf(b) && !string.IsNullOrWhiteSpace(b.Text));
        MoreCaption.Text = extra == 0 ? Ui.Text("folders_size_and_resolution") : extra == 1 ? Ui.Text("one_field_filled_in") : Ui.Format("fields_filled_in", extra);
        draft = invalid == null ? new Filter
        {
            Kind = kind,
            Orientation = Selected(Shapes),
            Search = fields["name"].Text.Trim(),
            Extensions = Terms("ext"),
            Include = include,
            Exclude = exclude,
            MinMb = size.lo,
            MaxMb = size.hi,
            MinSeconds = time.lo,
            MaxSeconds = time.hi,
            MinWidth = (int)(width.lo ?? 0),
            MaxWidth = (int)(width.hi ?? 0),
            MinHeight = (int)(height.lo ?? 0),
            MaxHeight = (int)(height.hi ?? 0)
        } : null;
        Apply.Content = invalid == null ? Ui.Text("apply_filters_ctrl_s") : Ui.Text("check_field");
        if (invalid != null) SetCount(Ui.Text("check_the_fields"), 0);
        Changed?.Invoke(draft);
    }

    public void SetCount(string text, int skipped)
    {
        Total.Text = text;
        Skipped.Text = skipped == 1 ? Ui.Text("one_file_without_metadata") : Ui.Format("files_without_metadata", skipped);
        Skipped.Visibility = skipped > 0 ? Visibility.Visible : Visibility.Collapsed;
    }
    void SetExpanded(bool show)
    {
        Extra.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        Chevron.Text = show ? "\uE70E" : "\uE70D";
        AutomationProperties.SetHelpText(More, show ? Ui.Text("collapse_options") : Ui.Text("expand_options"));
    }
    void Expand(object sender, RoutedEventArgs e)
    {
        SetExpanded(Extra.Visibility != Visibility.Visible);
        if (Extra.IsVisible)
            ShowField(fields["include"]);
    }
    void ShowField(TextBox field)
    {
        Dispatcher.InvokeAsync(() =>
        {
            if (!field.IsVisible) return;
            Scroll.UpdateLayout();
            var row = (FrameworkElement)field.Parent;
            var top = row.TranslatePoint(new Point(), Scroll).Y;
            var bottom = top + row.ActualHeight;
            if (bottom > Scroll.ViewportHeight - 8)
                Scroll.ScrollToVerticalOffset(Scroll.VerticalOffset + bottom - Scroll.ViewportHeight + 12);
            else if (top < 0)
                Scroll.ScrollToVerticalOffset(Scroll.VerticalOffset + top - 8);
        }, System.Windows.Threading.DispatcherPriority.ContextIdle);
    }
    void ResetDraft(object sender, RoutedEventArgs e)
    {
        Populate(new());
        Scroll.ScrollToTop();
        All.Focus();
    }
    void Submit(object sender, RoutedEventArgs e) => Confirm();
    public void Confirm()
    {
        if (invalid != null)
        {
            if (Extra.IsAncestorOf(invalid)) SetExpanded(true);
            invalid.Focus();
            invalid.SelectAll();
            ShowField(invalid);
        }
        else if (draft != null) Applied?.Invoke(draft);
    }
}
