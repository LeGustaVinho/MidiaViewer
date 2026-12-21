using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace MidiaViewer;

public partial class MainWindow
{
    sealed record PlaylistRow(int Number, Entry Media);
    bool playlistOpen;
    int playlistRevision = -1;
    int highlightedPosition = -1;

    void TogglePlaylist()
    {
        playlistOpen = !playlistOpen;
        RefreshPlaylist();
        Reveal();
    }

    void RefreshPlaylist()
    {
        bool show = playlistOpen && order.HasPlayable && !Editing;
        Notice.Margin = new Thickness(show ? 382 : 20, 105, 20, 0);
        PlaylistBtn.Foreground = playlistOpen ? (Brush)FindResource("Ice") : Brushes.White;
        PlaylistBtn.IsEnabled = order.HasPlayable;
        PlaylistPane.Visibility = ShowIf(show);
        if (!show)
        {
            QueueList.ItemsSource = null;
            playlistRevision = highlightedPosition = -1;
            return;
        }

        var position = order.Position;
        var count = order.Playlist.Count;
        var progress = position >= 0 ? $"{position + 1:N0} / {count:N0}" : count == 1 ? Ui.Text("one_item") : Ui.Format("items", count);
        PlaylistCount.Text = (order.Shuffle ? Ui.Text("shuffled") : Ui.Text("folder")) + "  ·  " + progress + (order.Complete ? "" : " …");
        CurrentBtn.Visibility = ShowIf(position >= 0);
        // Only materialize rows while the panel is open. Ordinary navigation just moves the highlight.
        bool changed = playlistRevision != order.Revision;
        if (changed)
        {
            QueueList.ItemsSource = order.Playlist.Select((id, i) => new PlaylistRow(i + 1, entries[id])).ToArray();
            playlistRevision = order.Revision;
        }
        QueueList.SelectedIndex = position;
        if (changed || highlightedPosition != position)
        {
            highlightedPosition = position;
            ScrollToCurrent();
        }
    }

    void ScrollToCurrent()
    {
        if (QueueList.SelectedItem == null) return;
        // Keep the following row in view as well when advancing near the bottom of the panel.
        int next = QueueList.SelectedIndex + 1;
        if (next < QueueList.Items.Count) QueueList.ScrollIntoView(QueueList.Items[next]);
        QueueList.ScrollIntoView(QueueList.SelectedItem);
    }

    void PlayFromQueue(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left || ItemsControl.ContainerFromElement(QueueList, e.OriginalSource as DependencyObject) is not
            ListBoxItem { DataContext: PlaylistRow row }) return;
        e.Handled = true;
        PlayPosition(row.Number - 1);
    }

    void PlayPosition(int position)
    {
        if (order.GoTo(position) < 0) return;
        waiting = false;
        if (gallery)
        {
            gallery = prefs.Gallery = false;
            LayoutTiles();
        }
        ShowItem();
        Stage.Focus();
    }
}
