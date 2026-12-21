using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;

namespace MidiaViewer;

public partial class MainWindow
{
    // Discovery owns catalog. Filtering creates a view and reuses the same Entry metadata.
    readonly List<Entry> catalog = [];
    CancellationTokenSource? preview, filterJob;
    int notEvaluated;

    void Filters()
    {
        BeginSheet(Ui.Text("filter_media"));
        SheetScroll.Visibility = Visibility.Collapsed;
        Editor.Visibility = Visibility.Visible;
        accept = Editor.Confirm;
        Editor.Edit(filter);
    }

    static bool Matches(Entry item, Filter criteria, CancellationToken token, ref int skipped)
    {
        token.ThrowIfCancellationRequested();
        if (!criteria.MatchesFile(item)) return false;
        if (!criteria.Advanced) return true;
        try
        {
            var d = Decoders.Probe(item, token);
            if (d.Width > 0 && d.Height > 0 && (!criteria.Duration || d.Milliseconds > 0))
                return criteria.MatchesDetails(d);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Debug.WriteLine(ex.GetType().Name);
        }
        skipped++;
        return false;
    }

    // Snapshot only new paths on the dispatcher. Probe off the UI thread and throttle updates,
    // including stretches where no items match. A superseded request cannot publish a result.
    async Task Query(Filter criteria, CancellationToken token, Action<List<Entry>, int, int, bool> report)
    {
        int cursor = 0, skipped = 0;
        var elapsed = Stopwatch.StartNew();
        while (true)
        {
            token.ThrowIfCancellationRequested();
            var last = scan == null;
            var source = catalog.GetRange(cursor, catalog.Count - cursor);
            await Task.Run(async () =>
            {
                var batch = new List<Entry>();
                foreach (var item in source)
                {
                    if (Matches(item, criteria, token, ref skipped)) batch.Add(item);
                    cursor++;
                    if (elapsed.ElapsedMilliseconds < 160) continue;
                    await Dispatcher.InvokeAsync(() =>
                    {
                        if (!token.IsCancellationRequested) report(batch, cursor, skipped, false);
                    }, DispatcherPriority.Background, token);
                    batch.Clear();
                    elapsed.Restart();
                }
                await Dispatcher.InvokeAsync(() =>
                {
                    if (!token.IsCancellationRequested) report(batch, cursor, skipped, last);
                }, DispatcherPriority.Background, token);
            }, token);
            if (last) return;
            await Task.Delay(120, token);
        }
    }

    async void PreviewFilter(Filter? criteria)
    {
        preview?.Cancel();
        if (criteria == null) return;
        using var job = preview = new CancellationTokenSource();
        var token = job.Token;
        try
        {
            if (criteria.Equivalent(filter) && order.Complete)
            {
                Editor.SetCount(Ui.FileCount(entries.Count, catalog.Count), notEvaluated);
                return;
            }
            Editor.SetCount(Ui.Text("calculating"), 0);
            await Task.Delay(criteria.Advanced ? 380 : 110, token);
            int count = 0;
            await Query(criteria, token, (batch, examined, skipped, done) =>
            {
                count += batch.Count;
                Editor.SetCount(done ? Ui.FileCount(count, catalog.Count) :
                    Ui.Format("searching_found_scanned", count, examined), skipped);
            });
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        finally { if (preview == job) preview = null; }
    }

    async void ApplyFilter(Filter criteria)
    {
        if (criteria.Equivalent(filter))
        {
            CloseSheet();
            return;
        }
        var keep = Current;
        var target = gallery ? Tiles.SelectedItem as Entry : keep;
        filterJob?.Cancel();
        using var job = filterJob = new CancellationTokenSource();
        var token = job.Token;
        filter = criteria;
        CloseSheet(false);
        PauseForGrid();
        waiting = false;
        order.Complete = false;
        notEvaluated = 0;
        Refresh();
        bool replaced = false;
        try
        {
            // Retain the playing media if it still qualifies. Avoid jumping to the first
            // match just because orientation or duration hasn't been read yet.
            int preferred = target == null ? -1 : catalog.IndexOf(target);
            if (target != null && !await Task.Run(() =>
            {
                int ignored = 0;
                return Matches(target, criteria, token, ref ignored);
            }, token)) preferred = -1;
            Entry? promoted = null;
            await Query(criteria, token, (batch, examined, skipped, done) =>
            {
                notEvaluated = skipped;
                if (!replaced)
                {
                    // Keep the selection available even if a large metadata pass has
                    // not yet reached it. Never append that item a second time.
                    if (!done && preferred >= examined && target != null)
                    {
                        batch.Insert(0, target);
                        promoted = target;
                    }
                    replaced = true;
                    var retained = keep != null && keep == target && Current == keep ? batch.IndexOf(keep) : -1;
                    var highlighted = target == null ? -1 : batch.IndexOf(target);
                    if (retained < 0) StopItem();
                    entries = new ObservableCollection<Entry>(batch);
                    Tiles.ItemsSource = entries;
                    order.Reset(prefs.Shuffle);
                    foreach (var _ in entries) order.Append();
                    if (retained >= 0) order.Select(retained);
                    if (entries.Count > 0) Tiles.SelectedIndex = Math.Max(0, highlighted);
                    LayoutTiles();
                    if (retained >= 0) ResumeFromGrid();
                }
                else
                {
                    foreach (var file in batch)
                    {
                        if (file == promoted) continue;
                        entries.Add(file);
                        order.Append();
                    }
                    if (Tiles.SelectedIndex < 0 && entries.Count > 0) Tiles.SelectedIndex = 0;
                }
                order.Complete = done;
                if (!gallery && entries.Count > 0 && (order.Current < 0 || waiting)) Advance(1);
                Refresh();
            });
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        finally { if (filterJob == job) filterJob = null; }
    }
}
