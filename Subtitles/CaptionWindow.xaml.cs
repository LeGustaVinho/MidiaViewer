using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using LibVLCSharp.Shared;
using Microsoft.Win32;

namespace MidiaViewer;

public partial class MainWindow
{
    readonly CancellationTokenSource captionLifetime = new();
    CaptionWindow? captions;

    void OpenCaptions(Entry video)
    {
        if (captions != null) { captions.Activate(); return; }
        captions = new CaptionWindow(video, captionLifetime.Token, path =>
        {
            if (closing || Current?.Path != video.Path || player == null) return;
            bool loaded = player.AddSlave(MediaSlaveType.Subtitle, new Uri(path).AbsoluteUri, true);
            Toast(loaded ? Ui.Text("cap_done") + " · " + System.IO.Path.GetFileName(path) : Ui.Text("cap_error_load"));
        })
        // LibVLC hosts the player controls in a second window above the video.
        { Owner = Window.GetWindow(Stage) ?? this };
        captions.Closed += (_, _) =>
        {
            captions = null;
            if (!closing) Reveal();
        };
        captions.Show();
    }
}

public partial class CaptionWindow : Window
{
    readonly Entry video;
    readonly Action<string> attach;
    readonly CancellationToken lifetime;
    readonly CancellationTokenSource probe = new();
    CaptionJob? job;
    record Choice(string Value, string Label)
    {
        public override string ToString() => Label;
    }
    readonly Dictionary<string, CaptionSource> available = new();
    readonly List<Choice> sources = [];
    readonly Choice[] targets = Languages(CaptionSources.Targets, new("original", Ui.Text("cap_original")));
    readonly Choice[] reviewers = [
        new(nameof(CaptionReviewer.Qwen), "Qwen3 8B · local"),
        new(nameof(CaptionReviewer.DeepSeek), "DeepSeek R1 8B · local"),
        new(nameof(CaptionReviewer.Codex), "Codex CLI · online"),
        new(nameof(CaptionReviewer.Antigravity), "Antigravity CLI · online")
    ];
    Choice reviewer;
    CaptionReviewer SelectedReviewer => Enum.Parse<CaptionReviewer>(reviewer.Value);
    bool Online => SelectedReviewer is CaptionReviewer.Codex or CaptionReviewer.Antigravity;
    Choice[] origins = [];
    Choice? source;
    Choice? origin;
    Choice target;
    Button? field;

    internal CaptionWindow(Entry video, CancellationToken lifetime, Action<string> attach)
    {
        this.video = video;
        this.attach = attach;
        this.lifetime = lifetime;
        InitializeComponent();
        reviewer = reviewers[0];
        target = targets[0];
        Target.Content = target.Label;
        FileLabel.Text = video.Name;
        FileLabel.ToolTip = video.Path;
        Loaded += LoadSources;
        Closed += (_, _) => { probe.Cancel(); job?.Cancel(); };
    }

    static Choice[] Languages(string[] codes, Choice first)
    {
        var local = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        return [first, .. codes.Select(code => new Choice(code, CaptionSources.LanguageName(code)))
            .OrderByDescending(c => c.Value == local)
            .ThenByDescending(c => c.Value is "pt" or "en" or "es")
            .ThenBy(c => c.Label)];
    }

    async void LoadSources(object sender, RoutedEventArgs e)
    {
        try
        {
            var items = await Task.Run(() => CaptionSources.List(video.Path, probe.Token));
            if (!IsLoaded) return;
            foreach (var item in items) Add(item);
            if (items.Count > 0) SelectSource(sources[0]);
            Status.Text = items.Count > 0 ? "" : Ui.Text("cap_none");
        }
        catch (Exception) { Status.Text = Ui.Text("cap_error_source"); }
        finally
        {
            Sources.IsEnabled = Origin.IsEnabled = sources.Count > 0;
            Form.IsEnabled = true;
            Progress.Visibility = Visibility.Collapsed;
        }
    }

    void Add(CaptionSource source)
    {
        available[source.Key] = source;
        string type = source.Kind switch { "audio" => Ui.Text("audio"), "srt" => "SRT", _ => Ui.Text("subtitles") };
        sources.Add(new Choice(source.Key, type + " · " + source.Name));
    }

    void Choose(object sender, RoutedEventArgs e)
    {
        var picker = new OpenFileDialog { Filter = "SubRip (*.srt)|*.srt", InitialDirectory = System.IO.Path.GetDirectoryName(video.Path) };
        if (picker.ShowDialog(this) != true) return;
        Add(CaptionSource.External(picker.FileName) with { Key = Guid.NewGuid().ToString("N") });
        SelectSource(sources[^1]);
        Status.Text = "";
    }

    void SelectSource(Choice choice)
    {
        if (source == choice) return;
        source = choice;
        Sources.Content = choice.Label;
        Sources.IsEnabled = Origin.IsEnabled = true;
        bool audio = available[choice.Value].Kind == "audio";
        origins = Languages(audio ? CaptionSources.Speech : CaptionSources.Targets, new("auto", Ui.Text("cap_auto")));
        origin = origins[0];
        Origin.Content = origin.Label;
        Detection.Visibility = audio ? Visibility.Collapsed : Visibility.Visible;
        StartButton.IsEnabled = true;
        UpdateAction();
    }

    void UpdateAction()
    {
        QualityPanel.Visibility = source != null && available[source.Value].Kind != "audio" &&
            (target.Value == "original" || target.Value == origin?.Value) ? Visibility.Collapsed : Visibility.Visible;
        ReviewerPanel.Visibility = High.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        if (Online && (ReviewerPanel.Visibility != Visibility.Visible || QualityPanel.Visibility != Visibility.Visible))
            reviewer = reviewers[0];
        Reviewer.Content = reviewer.Label;
        LocalInfo.Visibility = Online ? Visibility.Collapsed : Visibility.Visible;
        QualityHint.Text = Ui.Text(High.IsChecked != true ? "cap_fast_info" : SelectedReviewer switch
        {
            CaptionReviewer.Qwen => "cap_high_info",
            CaptionReviewer.DeepSeek => "cap_deepseek_info",
            _ => "cap_cli_info"
        });
        StartButton.Content = Ui.Text(source != null && available[source.Value].Kind == "srt" && target.Value == "original"
            ? "cap_load" : "cap_begin");
    }

    void QualityChanged(object sender, RoutedEventArgs e)
    {
        if (IsLoaded) UpdateAction();
    }

    // Keep the list in this window. A separate WPF popup can lose the click to the video overlay.
    void OpenPicker(object sender, RoutedEventArgs e)
    {
        field = (Button)sender;
        Heading.Text = AutomationProperties.GetName(field);
        Editor.Visibility = Visibility.Collapsed;
        Picker.Visibility = Visibility.Visible;
        bool searchable = field == Origin || field == Target;
        SearchBox.Visibility = searchable ? Visibility.Visible : Visibility.Collapsed;
        Search.Clear();
        RefreshChoices();
        if (!searchable) Choices.Focus();
        else Search.Focus();
    }

    void FilterChoices(object sender, TextChangedEventArgs e) => RefreshChoices();

    void RefreshChoices()
    {
        if (field == null) return;
        var query = Search.Text.Trim();
        Hint.Visibility = Search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        IEnumerable<Choice> items = field == Sources ? sources : field == Reviewer ? reviewers : field == Origin ? origins : targets;
        var current = field == Sources ? source : field == Reviewer ? reviewer : field == Origin ? origin : target;
        if (query.Length > 0)
        {
            var comparer = CultureInfo.CurrentUICulture.CompareInfo;
            const CompareOptions options = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;
            items = items.Where(c => comparer.IndexOf(c.Label, query, options) >= 0)
                .OrderByDescending(c => c.Value.Equals(query, StringComparison.OrdinalIgnoreCase))
                .ThenByDescending(c => comparer.IsPrefix(c.Label, query, options));
        }
        Choices.ItemsSource = items.ToArray();
        Empty.Visibility = Choices.Items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        Choices.SelectedItem = query.Length == 0 ? current : Choices.Items.Cast<Choice>().FirstOrDefault();
        if (Choices.SelectedItem != null) Choices.ScrollIntoView(Choices.SelectedItem);
    }

    void PickRow(object sender, MouseButtonEventArgs e)
    {
        if (ItemsControl.ContainerFromElement(Choices, e.OriginalSource as DependencyObject) is ListBoxItem { Content: Choice item })
        {
            e.Handled = true;
            ApplyChoice(item);
        }
    }

    void PickerKey(object sender, KeyEventArgs e)
    {
        if (field == null) return;
        if (e.Key == Key.Escape) ClosePicker();
        else if (e.Key == Key.Enter && Choices.SelectedItem is Choice item) ApplyChoice(item);
        else if (Search.IsKeyboardFocused && e.Key is Key.Up or Key.Down && Choices.Items.Count > 0)
        {
            Choices.SelectedIndex = Math.Clamp(Choices.SelectedIndex + (e.Key == Key.Up ? -1 : 1), 0, Choices.Items.Count - 1);
            Choices.ScrollIntoView(Choices.SelectedItem);
        }
        else return;
        e.Handled = true;
    }

    void ApplyChoice(Choice item)
    {
        if (field == Sources) SelectSource(item);
        else if (field == Origin) { origin = item; Origin.Content = item.Label; }
        else if (field == Target) { target = item; Target.Content = item.Label; }
        else if (field == Reviewer) reviewer = item;
        UpdateAction();
        ClosePicker();
    }

    void DismissPicker(object sender, RoutedEventArgs e) => ClosePicker();

    void ClosePicker()
    {
        Picker.Visibility = Visibility.Collapsed;
        Editor.Visibility = Visibility.Visible;
        field?.Focus();
        field = null;
    }

    void Cancel(object sender, RoutedEventArgs e) => job?.Cancel();

    async void Begin(object sender, RoutedEventArgs e)
    {
        if (field != null || source == null || origin == null) return;
        try { job = CaptionJob.Start(video, available[source.Value], origin.Value, target.Value, lifetime,
            high: High.IsChecked == true, reviewer: SelectedReviewer); }
        catch (InvalidOperationException) { Status.Text = Ui.Text("cap_busy"); return; }
        catch (Exception) { Status.Text = Ui.Text("cap_error_source"); return; }
        Form.IsEnabled = StartButton.IsEnabled = false;
        CancelButton.Visibility = Progress.Visibility = Visibility.Visible;
        void Update()
        {
            var state = job.State;
            Progress.IsIndeterminate = state.Percent < 0;
            Progress.Value = Math.Max(0, state.Percent);
            Status.Text = Ui.Text("cap_" + state.Stage) + (state.Percent >= 0 ? $"  {state.Percent}%" : "") +
                (state.Name == null ? "" : " · " + state.Name);
        }
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        timer.Tick += (_, _) => Update();
        Update();
        timer.Start();
        await job.Completion;
        timer.Stop();
        if (!IsLoaded) return;
        Update();
        Form.IsEnabled = StartButton.IsEnabled = true;
        if (Online) { reviewer = reviewers[0]; UpdateAction(); }
        if (job.UsedDraft && job.Output != null) Status.Text += " · " + Ui.Text("cap_cli_fallback");
        CancelButton.Visibility = Progress.Visibility = Visibility.Collapsed;
        if (job.Output is string path)
        {
            if (available.Values.All(s => s.File != path)) Add(CaptionSource.External(path));
            attach(path);
        }
        job = null;
    }
}
