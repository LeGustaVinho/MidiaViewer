using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace MidiaViewer;

public partial class ShortcutGuide : UserControl
{
    public enum Category { General, Photos, Videos, Gallery, Playlist, Filters }
    static readonly string[] Names = [Ui.Text("general"), Ui.Text("photos"), Ui.Text("videos"), Ui.Text("gallery"), Ui.Text("playlist"), Ui.Text("filters")];
    // Spaces join simultaneous keys. Each additional binding is an alternative.
    sealed record Shortcut(string Action, string Primary, params string[] Alternatives);
    sealed record Group(Category Category, string Title, int Column, params Shortcut[] Items);
    sealed record Token(string Text, bool Separator = false);
    sealed record Row(string Action, List<Token> Tokens, string Description);
    sealed record Section(string Heading, Row[] Rows);
    static readonly Group[] Groups =
    [
        new(Category.General, Ui.Text("files"), 0,
            new(Ui.Text("open_folder"), "Ctrl A"),
            new(Ui.Text("open_files"), "Ctrl D"),
            new(Ui.Text("view_media_info"), "Ctrl E", "I"),
            new(Ui.Text("copy_file_path"), "Ctrl C"),
            new(Ui.Text("show_in_explorer"), "Ctrl R")),
        new(Category.General, Ui.Text("filters"), 0,
            new(Ui.Text("open_filters"), "V"),
            new(Ui.Text("clear_applied_filters"), "Ctrl V")),
        new(Category.General, Ui.Text("navigation"), 1,
            new(Ui.Text("previous_item"), "A"),
            new(Ui.Text("next_item"), "D"),
            new(Ui.Text("toggle_gallery"), "G"),
            new(Ui.Text("mosaic"), "M"),
            new(Ui.Text("show_thumbnail_sidebar"), "B"),
            new(Ui.Text("toggle_playlist"), "Shift G")),
        new(Category.General, Ui.Text("window_and_display"), 1,
            new(Ui.Text("toggle_full_screen"), "F", "F11"),
            new(Ui.Text("keep_window_on_top"), "Shift F"),
            new(Ui.Text("change_how_media_fits_the_window"), "C"),
            new(Ui.Text("close_panel_or_exit_full_screen"), "Esc")),
        new(Category.General, Ui.Text("application"), 0,
            new(Ui.Text("open_keyboard_shortcuts"), "F1", "Tab"),
            new(Ui.Text("close_midiaviewer"), "Ctrl W")),

        new(Category.Photos, Ui.Text("zoom_and_position"), 0,
            new(Ui.Text("zoom_in_on_photo"), "W", "+"),
            new(Ui.Text("zoom_out_of_photo"), "S", "−"),
            new(Ui.Text("pan_up"), "Shift W"),
            new(Ui.Text("pan_down"), "Shift S"),
            new(Ui.Text("pan_left"), "Shift A"),
            new(Ui.Text("pan_right"), "Shift D")),
        new(Category.Photos, Ui.Text("orientation_and_size"), 1,
            new(Ui.Text("rotate_90_clockwise"), "Z"),
            new(Ui.Text("flip_horizontally"), "Shift Z"),
            new(Ui.Text("flip_vertically"), "X"),
            new(Ui.Text("change_fit_mode"), "C"),
            new(Ui.Text("reset_photo"), "Ctrl S", "H", "Backspace")),
        new(Category.Photos, Ui.Text("slideshow"), 1,
            new(Ui.Text("start_or_pause_slideshow"), Ui.Text("space"), "Enter", "T"),
            new(Ui.Text("set_seconds_per_photo"), "Ctrl T"),
            new(Ui.Text("decrease_interval_by_1_second"), "1"),
            new(Ui.Text("increase_interval_by_1_second"), "2")),
        new(Category.Photos, Ui.Text("navigation"), 0,
            new(Ui.Text("previous_item"), "A"),
            new(Ui.Text("next_item"), "D"),
            new(Ui.Text("open_gallery"), "G")),

        new(Category.Videos, Ui.Text("playback"), 0,
            new(Ui.Text("pause_or_resume"), Ui.Text("space"), "Enter"),
            new(Ui.Text("restart_video"), "Ctrl S", "H", "Backspace"),
            new(Ui.Text("end_title"), "Shift T"),
            new(Ui.Text("pause_and_step_forward_one_frame"), "Ctrl F", "N")),
        new(Category.Videos, Ui.Text("audio_and_subtitles"), 0,
            new(Ui.Text("increase_volume"), "W"),
            new(Ui.Text("decrease_volume"), "S"),
            new(Ui.Text("mute_or_unmute"), "X"),
            new(Ui.Text("switch_audio_track"), "Ctrl X", "Y", "8"),
            new(Ui.Text("switch_subtitles"), "Ctrl Z", "U", "7")),
        new(Category.Videos, Ui.Text("seeking"), 1,
            new(Ui.Text("go_back_5_seconds"), "Q"),
            new(Ui.Text("skip_forward_5_seconds"), "E"),
            new(Ui.Text("go_back_10_seconds"), "Ctrl 1", "5"),
            new(Ui.Text("skip_forward_10_seconds"), "Ctrl 2", "6"),
            new(Ui.Text("go_back_30_seconds"), "Shift Q"),
            new(Ui.Text("skip_forward_30_seconds"), "Shift E")),
        new(Category.Videos, Ui.Text("speed"), 1,
            new(Ui.Text("decrease_speed"), "3"),
            new(Ui.Text("increase_speed"), "4")),

        new(Category.Gallery, Ui.Text("grid_selection"), 0,
            new(Ui.Text("move_up_one_row"), "W"),
            new(Ui.Text("move_down_one_row"), "S"),
            new(Ui.Text("select_item_on_the_left"), "A"),
            new(Ui.Text("select_item_on_the_right"), "D")),
        new(Category.Gallery, Ui.Text("viewing"), 1,
            new(Ui.Text("open_selected_item"), Ui.Text("space"), "Enter"),
            new(Ui.Text("mosaic"), "M"),
            new(Ui.Text("toggle_gallery"), "G"),
            new(Ui.Text("show_thumbnails_on_the_side"), "B"),
            new(Ui.Text("view_selection_info"), "Ctrl E", "I")),

        new(Category.Playlist, Ui.Text("play_queue"), 0,
            new(Ui.Text("toggle_playlist"), "Shift G"),
            new(Ui.Text("go_to_previous_item"), "A"),
            new(Ui.Text("go_to_next_item"), "D"),
            new(Ui.Text("close_the_playlist"), "Esc")),
        new(Category.Playlist, Ui.Text("order_and_progression"), 1,
            new(Ui.Text("toggle_shuffle"), "R"),
            new(Ui.Text("shuffle_again"), "Shift R"),
            new(Ui.Text("switch_between_auto_and_manual_modes"), "T"),
            new(Ui.Text("set_photo_interval"), "Ctrl T")),

        new(Category.Filters, Ui.Text("outside_the_panel"), 0,
            new(Ui.Text("open_filters"), "V"),
            new(Ui.Text("clear_applied_filters"), "Ctrl V")),
        new(Category.Filters, Ui.Text("inside_the_panel"), 0,
            new(Ui.Text("apply_filters"), "Ctrl S"),
            new(Ui.Text("cancel_changes"), "Esc")),
        new(Category.Filters, Ui.Text("panel_navigation"), 1,
            new(Ui.Text("go_to_next_field"), "Tab"),
            new(Ui.Text("go_to_previous_field"), "Shift Tab"),
            new(Ui.Text("choose_previous_option_in_group"), "A", "←"),
            new(Ui.Text("choose_next_option_in_group"), "D", "→"),
            new(Ui.Text("activate_focused_button"), Ui.Text("space"), "Enter"))
    ];

    Category selected;
    public ShortcutGuide()
    {
        InitializeComponent();
        foreach (var name in Names) Categories.Children.Add(new RadioButton { Content = name });
        SizeChanged += (_, e) =>
        {
            if (Alternatives.IsChecked == true && (e.PreviousSize.Width < 850) != (e.NewSize.Width < 850)) Render();
        };
    }

    public void Open(Category category)
    {
        Search.Clear();
        selected = category;
        var tab = (RadioButton)Categories.Children[(int)category];
        if (tab.IsChecked == true) Render();
        else tab.IsChecked = true;
        Search.Focus();
    }

    public void FocusSearch()
    {
        Search.Focus();
        Search.SelectAll();
    }

    void CategoryChanged(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource is not RadioButton tab) return;
        selected = (Category)Categories.Children.IndexOf(tab);
        if (Search.Text.Length > 0) Search.Clear();
        else Render();
    }
    void SearchChanged(object sender, TextChangedEventArgs e)
    {
        Placeholder.Visibility = Search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        ClearSearch.Visibility = Search.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        Render();
    }
    void ClearQuery(object sender, RoutedEventArgs e) { Search.Clear(); Search.Focus(); }
    void ToggleAlternatives(object sender, RoutedEventArgs e) => Render();

    static bool Matches(string term, Shortcut item, string context)
    {
        var compare = CultureInfo.CurrentUICulture.CompareInfo;
        const CompareOptions options = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;
        string[] bindings = [item.Primary, .. item.Alternatives];
        if (term == "-") term = "−";
        if (term.Length == 1)
            return bindings.Any(binding => compare.Compare(binding, term, options) == 0);
        string keys = term.Replace(" ", "").Replace("+", "");
        if (keys.Length > 0 && bindings.Any(b => compare.Compare(b.Replace(" ", ""), keys, options) == 0)) return true;
        if (term.Contains('+') || term.StartsWith("Ctrl ", StringComparison.OrdinalIgnoreCase)
            || term.StartsWith("Shift ", StringComparison.OrdinalIgnoreCase)) return false;
        string description = $"{context} {item.Action} {string.Join(' ', bindings)}";
        if (item.Action == Ui.Text("toggle_shuffle")) description += " shuffle aleatorio";
        if (item.Action == Ui.Text("mute_or_unmute")) description += " mudo mute silencio";
        if (item.Action == Ui.Text("change_fit_mode") || item.Action == Ui.Text("change_how_media_fits_the_window")) description += " aspecto proporção aspect ratio";
        return term.Split([' ', '+'], StringSplitOptions.RemoveEmptyEntries).All(word => compare.IndexOf(description, word, options) >= 0);
    }

    static Row CreateRow(Shortcut item, bool alternatives)
    {
        var tokens = new List<Token>();
        string[] bindings = alternatives ? [item.Primary, .. item.Alternatives] : [item.Primary];
        foreach (string binding in bindings)
        {
            if (tokens.Count > 0) tokens.Add(new(Ui.Text("label_or"), true));
            foreach (var key in binding.Split(' '))
            {
                if (tokens.Count > 0 && !tokens[^1].Separator) tokens.Add(new("+", true));
                tokens.Add(new(key));
            }
        }
        return new(item.Action, tokens, item.Action + ", " + string.Join(" ", tokens.Select(t => t.Text)));
    }

    void Render()
    {
        string term = Search.Text.Trim();
        bool searching = term.Length > 0;
        var tab = (RadioButton)Categories.Children[(int)selected];
        if (searching) tab.IsChecked = false;
        else if (tab.IsChecked != true) { tab.IsChecked = true; return; }
        var left = new List<Section>();
        var right = new List<Section>();
        bool oneColumn = searching || (ActualWidth < 850 && Alternatives.IsChecked == true);
        int total = 0;
        foreach (var group in Groups)
        {
            if (!searching && group.Category != selected) continue;
            var title = searching ? Names[(int)group.Category] + "   ·   " + group.Title : group.Title;
            var rows = group.Items.Where(item => !searching || Matches(term, item, title))
                .Select(item => CreateRow(item, searching || Alternatives.IsChecked == true)).ToArray();
            if (rows.Length == 0) continue;
            total += rows.Length;
            (oneColumn || group.Column == 0 ? left : right).Add(new(title, rows));
        }
        LeftColumn.ItemsSource = left;
        RightColumn.ItemsSource = right;
        Grid.SetColumnSpan(LeftColumn, oneColumn ? 3 : 1);
        NoResults.Visibility = total == 0 ? Visibility.Visible : Visibility.Collapsed;
        Alternatives.Visibility = searching ? Visibility.Collapsed : Visibility.Visible;
        Status.Text = searching ? (total == 1 ? Ui.Text("one_shortcut_found_across_all_categories") : Ui.Format("shortcuts_found_across_all_categories", total))
                                : Ui.Text("press_keys_joined_by_together");
        Results.ScrollToTop();
    }
}
