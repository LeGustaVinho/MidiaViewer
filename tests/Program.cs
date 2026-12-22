using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using LibVLCSharp.Shared;
using MidiaViewer;
using Player = LibVLCSharp.Shared.MediaPlayer;

public static class Program
{
    static void Check(bool success, string what)
    {
        if (!success) throw new Exception(what);
        Console.WriteLine("OK   " + what);
    }
    static void CoreTests()
    {
        var order = new PlaybackOrder(new Random(7));
        order.Reset(true);
        order.Append();
        Check(order.Move(1) == 0 && order.Move(1) == -1, "waiting for additional items");
        for (int i = 1; i < 500; i++) order.Append();
        var seen = new HashSet<int> { 0 };
        var second = order.Move(1);
        Check(order.Move(-1) == 0 && order.Move(1) == second, "back and forward");
        seen.Add(second);
        for (int i = 2; i < 500; i++) seen.Add(order.Move(1));
        Check(seen.Count == 500 && !seen.Contains(-1) && order.Move(1) == -1, "first incremental cycle");
        order.Complete = true;
        for (int i = 0; i < 5; i++)
        {
            var previous = order.Current;
            var cycle = Enumerable.Range(0, 500).Select(_ => order.Move(1)).ToArray();
            Check(cycle.Distinct().Count() == 500 && cycle[0] != previous, "shuffle cycle " + i);
            Check(cycle.SequenceEqual(order.Playlist), "published cycle matches actual playback");
        }
        int last = order.Current;
        int first = order.Move(1);
        Check(order.Move(-1) == last && order.Move(1) == first && order.Position == 0, "back/forward across cycle boundary");
        order.ChangeShuffle(true);
        Check(order.Move(1) != first && order.Playlist[order.Position] == order.Current, "reshuffle now");
        var direct = order.Playlist[50];
        Check(order.GoTo(50) == direct && order.Move(1) == order.Playlist[51], "jump within playlist");
        var prefix = order.Playlist.Take(52).ToArray();
        order.Append();
        Check(order.Playlist.Take(52).SequenceEqual(prefix), "new media inserted after current");
        var bad = order.Current;
        order.MarkFailed();
        Check(!order.Playlist.Contains(bad) && order.Move(1) == order.Playlist[51], "failed entry removed");
        int keep = order.Current;
        order.ChangeShuffle(false);
        Check(order.Current == keep && order.Playlist[order.Position] == keep && order.Playlist.SequenceEqual(order.Playlist.Order()), "disable shuffle without jumping");
        order.Reset(false);
        order.Append();
        order.Move(1); order.MarkFailed();
        Check(order.Move(1) == -1, "failed only item");
        var pool = new MosaicQueue();
        var clips = Enumerable.Range(0, 5).Select(i => new Entry($"{i}.mp4", $"{i}.mp4", 100, true)).ToArray();
        pool.Update(clips, null);
        var visible = clips.Take(4).ToList();
        Check(pool.Take(visible) == clips[4], "mosaic takes only free file");
        visible[0] = clips[4];
        Check(pool.Take(visible) == clips[0], "mosaic wraps without duplicates");
        pool.Reject(clips[0]);
        Check(pool.Take(visible) == null, "repeat current when all playable items are busy");
        var video = new Entry(@"D:\test\clip.mkv", @"test\clip.mkv", 1048576, true);
        var f = new Filter { Kind = 2, Extensions = ["MKV"], MinSeconds = 30, Orientation = 2, Include = ["test"], MaxMb = 2 };
        Check(f.MatchesFile(video) && f.MatchesDetails(new(720, 1280, 31000)) && !f.MatchesDetails(new(720, 1280, 20000)) && !f.MatchesDetails(new(1280, 720, 31000)), "combined filters");
    }
    [STAThread]
    static int Main(string[] args)
    {
        if (Environment.GetEnvironmentVariable("MIDIA_TEST_CLI") == "fixture")
            return CaptionTests.SimulateCli(args);
        var locale = args.FirstOrDefault(a => a.StartsWith("--culture="))?.Split('=')[1];
        if (locale != null)
        {
            var culture = System.Globalization.CultureInfo.GetCultureInfo(locale);
            System.Globalization.CultureInfo.CurrentUICulture = culture;
            System.Globalization.CultureInfo.CurrentCulture = culture;
            var expected = culture.TwoLetterISOLanguageName switch
            {
                "en" => "Open folder", "es" => "Abrir carpeta", _ => "Abrir pasta"
            };
            Check(Ui.Text("open_folder") == expected, "locale " + locale);
        }
        CoreTests();
        if (args.Contains("--coverage") || args.Contains("--compare"))
            return CaptionTests.Coverage(Path.GetFullPath(args[0]), args).GetAwaiter().GetResult();
        if (args.Contains("--captions"))
            return CaptionTests.Run(Path.GetFullPath(args[0]),args.Contains("--models"),args.Contains("--phone")).GetAwaiter().GetResult();
        if (args.Contains("--device"))
            return WifiTests.Device(Path.GetFullPath(args[0])).GetAwaiter().GetResult();
        if (args.Contains("--wifi") || args.Contains("--emulator"))
            return WifiTests.Run(Path.GetFullPath(args[0]), args.Contains("--emulator")).GetAwaiter().GetResult();
        if (args.Length == 0) return 0;
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Resources = new ResourceDictionary { Source = new Uri("pack://application:,,,/MidiaViewer;component/Theme.xaml") };
        Core.Initialize();
        var dir = Path.GetFullPath(args[0]);
        bool fixtures = args.Contains("--fixtures");
        var prefs = new Preferences { Muted = true };
        var w = new MidiaViewer.MainWindow([], prefs) { ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -5000, Top = 130, Width = 1000, Height = 640 };
        const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
        T Field<T>(string name) => (T)w.GetType().GetField(name, flags)!.GetValue(w)!;
        void Call(string method, object arg) => w.GetType().GetMethod(method, flags)!.Invoke(w, [arg]);
        void Run(string cmd) => Call("Run", cmd);
        IEnumerable<T> Children<T>(DependencyObject parent) where T : DependencyObject
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                if (child is T match) yield return match;
                foreach (var sub in Children<T>(child)) yield return sub;
            }
        }
        void Click(string command)
        {
            w.UpdateLayout();
            var button = Children<Button>(Field<Grid>("Stage")).Single(b => b.IsVisible && b.Tag as string == command);
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        void ChooseOption(int index)
        {
            Field<Border>("Flyout").UpdateLayout();
            var button = Children<Button>(Field<StackPanel>("Choices")).ElementAt(index);
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(!Field<Border>("Flyout").IsVisible, "close menu on selection");
        }
        void CheckButtons()
        {
            var stage = Field<Grid>("Stage");
            stage.UpdateLayout();
            foreach (var b in Children<Control>(Field<Grid>("Hud")).Where(c => c.IsVisible && c is Button or Slider))
            {
                var pos = b.TranslatePoint(new Point(b.ActualWidth / 2, b.ActualHeight / 2), stage);
                var hit = stage.InputHitTest(pos) as DependencyObject;
                if (hit == null || (hit != b && !b.IsAncestorOf(hit))) throw new Exception("Unreachable control " + b.Name + " " + b.Tag);
            }
            Console.WriteLine("OK   overlay hit targets " + stage.ActualWidth);
        }
        var editor = Field<FilterEditor>("Editor");
        var guide = Field<ShortcutGuide>("Guide");
        T GuidePart<T>(string name) where T : FrameworkElement => (T)guide.FindName(name);
        RadioButton CategoryTab(ShortcutGuide.Category category) =>
            (RadioButton)GuidePart<Panel>("Categories").Children[(int)category];
        async Task CheckGuide()
        {
            Run("help");
            var search = GuidePart<TextBox>("Search");
            var results = GuidePart<ScrollViewer>("Results");
            await Task.Delay(100);
            Check(guide.IsVisible && CategoryTab(ShortcutGuide.Category.General).IsChecked == true, "general shortcuts");
            Capture("help-general");
            CategoryTab(ShortcutGuide.Category.Videos).IsChecked = true;
            await Task.Delay(100);
            Capture("help-video");
            search.Text = "W";
            await Task.Delay(100);
            var labels = Children<TextBlock>(results).Select(t => t.Text).ToList();
            Check(labels.Contains(Ui.Text("increase_volume")) && labels.Contains(Ui.Text("zoom_in_on_photo")) && labels.Contains(Ui.Text("move_up_one_row")), "cross-context key lookup");
            Capture("help-search");
            search.Text = "audio";
            guide.UpdateLayout();
            Check(Children<TextBlock>(results).Any(t => t.Text == Ui.Text("switch_audio_track")), "accent independent search");
            search.Text = "Ctrl + S";
            guide.UpdateLayout();
            var matches = Children<TextBlock>(results).Select(t => t.Text).ToList();
            Check(matches.Contains(Ui.Text("restart_video")) && matches.Contains(Ui.Text("reset_photo")) && matches.Contains(Ui.Text("apply_filters")) &&
                  !matches.Contains(Ui.Text("show_in_explorer")), "specific chord search");
            search.Text = "no-such-shortcut";
            Check(GuidePart<StackPanel>("NoResults").IsVisible, "shortcut search empty state");
            CategoryTab(ShortcutGuide.Category.Photos).IsChecked = true;
            await Task.Delay(80);
            Check(search.Text.Length == 0 && results.VerticalOffset == 0, "switch sections from search");
            Capture("help-photo");
            w.Width = 740; w.Height = 490;
            await Task.Delay(150);
            CategoryTab(ShortcutGuide.Category.Videos).IsChecked = true;
            guide.UpdateLayout();
            Capture("help-small");
            var alt = GuidePart<CheckBox>("Alternatives");
            alt.IsChecked = true; alt.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(80);
            Capture("help-alt-small");
            Check(results.ScrollableHeight > 0 && results.ExtentWidth <= results.ViewportWidth + 1, "small shortcuts scroll vertically");
            KeyAt(search, Key.Escape);
            Check(!guide.IsVisible, "close shortcuts");
            w.Width = 1000; w.Height = 640;
        }
        T Widget<T>(string name) where T : FrameworkElement => (T)editor.FindName(name);
        var fields = (Dictionary<string, TextBox>)typeof(FilterEditor).GetField("fields", flags)!.GetValue(editor)!;
        void ButtonClick(string name) => Widget<Button>(name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        void KeyAt(UIElement target, Key key)
        {
            var evt = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(target), Environment.TickCount, key)
            { RoutedEvent = Keyboard.PreviewKeyDownEvent };
            target.RaiseEvent(evt);
            Check(evt.Handled, "handled " + key + " on " + ((FrameworkElement)target).Name + " modifiers " + Keyboard.Modifiers);
        }
        void KeyPress(Key key)
        {
            var stage = Field<Grid>("Stage");
            var keyEvent = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(stage), Environment.TickCount, key)
            { RoutedEvent = Keyboard.PreviewKeyDownEvent };
            stage.RaiseEvent(keyEvent);
            Check(keyEvent.Handled, "key " + key);
        }
        void Capture(string name)
        {
            if (!fixtures) return;
            var stage = Field<Grid>("Stage");
            var target = new RenderTargetBitmap((int)stage.ActualWidth, (int)stage.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            target.Render(stage);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(target));
            using var output = File.Create(Path.Combine(dir, "..", name + ".png"));
            png.Save(output);
        }
        async Task Until(Func<bool> ok, string msg)
        {
            for (int i = 0; i < 100 && !ok(); i++) await Task.Delay(100);
            Check(ok(), msg);
        }
        w.ContentRendered += async (_, _) =>
        {
            try
            {
                await Task.Delay(550);
                Check(Window.GetWindow(Field<Grid>("Stage")) != null, "overlay host");
                Check(w.Icon is BitmapFrame icon && icon.Decoder?.Frames.Any(f => f.PixelWidth == 256) == true, "multi-resolution window icon");
                Check(Children<Image>(Field<Welcome>("Start")).Any(img => img.Source is BitmapSource { PixelWidth: >= 48 }), "sharp welcome icon");
                Check(Children<TextBlock>(Field<Welcome>("Start")).Any(b => b.Text == Ui.Text("open_folder")), "localized welcome action");
                Capture("welcome");
                if (fixtures) await CheckGuide();
                prefs.Gallery = true;
                var timer = System.Diagnostics.Stopwatch.StartNew();
                Call("Open", new[] { dir });
                var order = Field<PlaybackOrder>("order");
                var tiles = Field<ListBox>("Tiles");
                await Until(() => order.Count > 0, "first result");
                Console.WriteLine("First detected by " + timer.ElapsedMilliseconds + " ms");
                await Until(() => order.Complete && order.Count >= 4, "recursive gallery");
                Check(prefs.LastFolder == dir, "remember folder");
                if (fixtures)
                {
                    Check(Field<object?>("sharing") == null, "Wi-Fi off by default");
                    Click("wifi");
                    Check(Field<Grid>("Sheet").IsVisible && Field<TextBlock>("SheetTitle").Text.Contains("Wi-Fi"),
                        "Wi-Fi panel reachable");
                    await Task.Delay(100);
                    Capture("wifi");
                    Run("close");
                    Check(Field<object?>("sharing") == null, "closing panel does not start sharing");
                    var loopback = new Lan(System.Net.IPAddress.Loopback, System.Net.IPAddress.Parse("255.0.0.0"), "");
                    var host = new ShareServer(loopback, 48767);
                    await host.StartAsync();
                    w.ActivateWifi(host, loopback);
                    Click("wifi");
                    using var client = new System.Net.Http.HttpClient { BaseAddress = new Uri("http://" + host.Address + "/v1/") };
                    using var page = System.Text.Json.JsonDocument.Parse(await client.GetStringAsync("catalog"));
                    client.DefaultRequestHeaders.Add("X-MidiaViewer-Version", page.RootElement.GetProperty("version").GetString());
                    using var stop = await client.PostAsync("sharing/stop", null);
                    Check(stop.StatusCode == System.Net.HttpStatusCode.NoContent, "phone receives stop acknowledgement");
                    await Until(() => Field<object?>("sharing") == null && !Field<bool>("changingWifi"), "remote stop completed");
                    Check(!Field<Grid>("Sheet").IsVisible && Field<Button>("WifiBtn").ToolTip as string == Ui.Text("share_over_wi_fi") &&
                        !Field<System.Windows.Threading.DispatcherTimer>("networkCheck").IsEnabled, "remote stop resets PC controls");
                    try { await client.GetAsync("catalog"); throw new Exception("listener still open after phone stop"); }
                    catch (System.Net.Http.HttpRequestException) { Check(true, "remote stop closed the listener"); }
                }
                var queue = Field<ListBox>("QueueList");
                Entry At(int i) => (Entry)queue.Items[i].GetType().GetProperty("Media")!.GetValue(queue.Items[i])!;
                Click("playlist");
                await Task.Delay(300);
                Check(queue.IsVisible && queue.Items.Count == order.Count && At(0) == tiles.Items[0], "playlist in gallery");
                Check(queue.ItemContainerGenerator.ContainerFromIndex(order.Count - 1) == null, "virtualized playlist");
                Capture("playlist-gallery");
                Click("closePlaylist");
                Console.WriteLine("Scan finished by " + timer.ElapsedMilliseconds + " ms, " + order.Count + " items");
                if (!fixtures)
                {
                    var list = tiles.Items.Cast<Entry>().ToArray();
                    Console.WriteLine("Photos " + list.Count(x => !x.Video) + " videos " + list.Count(x => x.Video));
                    await Task.Delay(1200);
                    Check(tiles.ItemContainerGenerator.ContainerFromIndex(list.Length - 1) == null, "virtualized gallery");
                    foreach (var group in list.GroupBy(x => x.Extension))
                    {
                        int count = 0, ok = 0, preview = 0;
                        foreach (var item in group.Take(3))
                        {
                            count++;
                            try
                            {
                                var d = Decoders.Probe(item, default);
                                if (d.Width > 0 && d.Height > 0) ok++;
                                var bitmap = item.Video ? await Decoders.VideoThumb(item, default) : await Decoders.Read(item, false, default);
                                if (bitmap.PixelWidth > 0) preview++;
                            }
                            catch (Exception ex) { Console.WriteLine(group.Key + " " + ex.GetType().Name); }
                        }
                        Console.WriteLine(group.Key + " meta " + ok + "/" + count + " pixels " + preview + "/" + count);
                    }
                    foreach (var item in list.GroupBy(x => x.Extension).Select(g => g.First()).Append(list.Last(x => !x.Video)))
                    {
                        if (!prefs.Gallery) Run("gallery");
                        tiles.SelectedItem = item;
                        Run("play");
                        await Until(() => Field<bool>("ready") && list[order.Current] == item, "open " + item.Extension);
                        if (item.Video)
                        {
                            await Until(() => Field<Player>("player") is { Time: > 0 }, "playback " + item.Extension);
                        }
                    }
                    int beforeShuffle = order.Current;
                    Click("playlist");
                    Click("shuffle"); int initial = order.Current;
                    Check(initial != beforeShuffle && queue.SelectedIndex == order.Position, "shuffle changes media immediately");
                    Check(At(order.Position) == list[initial] && queue.Items.Count == list.Length, "current item in large playlist");
                    var upcoming = At(order.Position + 1);
                    Run("next"); await Until(() => Field<bool>("ready"), "advance");
                    Check(list[order.Current] == upcoming, "next matches playlist");
                    Run("prev"); Check(initial == order.Current, "history");
                    Run("gallery");
                    var selected = tiles.SelectedItem;
                    Run("filter");
                    Widget<RadioButton>("Videos").IsChecked = true;
                    int videoCount = list.Count(i => i.Video);
                    await Until(() => Widget<TextBlock>("Total").Text.StartsWith(Ui.Format("of_files",videoCount,list.Length)), "live count in gallery");
                    Widget<RadioButton>("Portrait").IsChecked = true;
                    await Task.Delay(550);
                    Widget<RadioButton>("AnyShape").IsChecked = true;
                    Widget<RadioButton>("Photos").IsChecked = true;
                    await Until(() => Widget<TextBlock>("Total").Text.StartsWith(Ui.Format("of_files",list.Length-videoCount,list.Length)), "superseded query");
                    ButtonClick("Apply");
                    await Until(() => order.Complete && order.Count == list.Length - videoCount, "apply photos from catalog");
                    Check(queue.Items.Count == order.Count && !At(0).Video, "filtered playlist");
                    if (selected is Entry { Video: false }) Check(tiles.SelectedItem == selected, "retain gallery selection");
                    Run("clear");
                    await Until(() => order.Complete && order.Count == list.Length, "restore all files");
                    w.Close(); app.Shutdown(0); return;
                }
                await Task.Delay(1800);
                Capture("gallery");
                KeyPress(Key.D);
                Check(tiles.SelectedIndex == 1, "keyboard gallery");
                KeyPress(Key.A);
                KeyPress(Key.Space);
                await Until(() => Field<bool>("ready"), "open selected by keyboard");
                Field<Button>("GridBtn").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(prefs.Gallery, "gallery button");
                var files = tiles.Items.Cast<Entry>().ToArray();
                foreach (var file in files.Where(x => !x.Video && x.Name != "broken.jpg"))
                {
                    try { var bmp = await Decoders.Read(file, false, default); Console.WriteLine(file.Name + " " + bmp.PixelWidth + "x" + bmp.PixelHeight); }
                    catch (Exception ex) { Console.WriteLine(file.Name + " ERROR " + ex.Message); }
                }
                var clip = files.First(x => x.Extension == "mp4");
                if (fixtures)
                {
                    Click("mosaic");
                    Check(Field<Grid>("Sheet").IsVisible, "mosaic action");
                    Run("close");
                    var sample = new[] { clip, files.First(f => f.Extension=="mkv"), files.First(f => f.Extension=="png") };
                    var mosaicPrefs = new Preferences { Muted=true, Gallery=true, MosaicCount=2, MosaicEnd=VideoEnd.Hold };
                    var host = new MainWindow(sample.Select(f=>f.Path).ToArray(), mosaicPrefs)
                    {
                        ShowActivated=false, ShowInTaskbar=false,
                        WindowStartupLocation=WindowStartupLocation.Manual, Width=740, Height=490, Left=-5000
                    };
                    try
                    {
                        host.Show();
                        var sequence = (PlaybackOrder)typeof(MainWindow).GetField("order",flags)!.GetValue(host)!;
                        await Until(() => sequence.Complete && sequence.Count==3, "mosaic sample scanned");
                        typeof(MainWindow).GetMethod("EnterMosaic",flags)!.Invoke(host,null);
                        await Until(() => Children<MosaicTile>(host).Count()==2, "mosaic inside main window");
                        var mosaic=Children<MosaicView>(host).Single();
                        Check(Window.GetWindow(mosaic)==host && !host.Surface.IsVisible, "mosaic shares main viewport");
                        var views = Children<MosaicTile>(mosaic).ToList();
                        Player? Active(MosaicTile tile) => Children<LibVLCSharp.WPF.VideoView>(tile).First().MediaPlayer;
                        await Until(() => views.Count==2 && views.All(t=>Active(t)?.IsPlaying==true), "two simultaneous videos");
                        var firstPlayer = Active(views[0]);
                        await Until(() => !string.IsNullOrEmpty(Active(views[0])?.CropGeometry), "mosaic fills video frame");
                        mosaic.ToggleFit();
                        mosaic.ToggleFit();
                        var secondPlayer = Active(views[1])!;
                        await Until(() => secondPlayer.State==VLCState.Paused && secondPlayer.Time>900,
                            "mosaic holds last frame");
                        Check(secondPlayer.VoutCount>0 && firstPlayer!.IsPlaying, "hold keeps video surface and sibling running");
                        mosaicPrefs.MosaicEnd = VideoEnd.Repeat;
                        await Until(() => Active(views[1])!=secondPlayer && Active(views[1])?.IsPlaying==true,
                            "mosaic replays same video");
                        mosaicPrefs.MosaicEnd = VideoEnd.Next;
                        await Until(() => views[1].Item.Path==sample[2].Path && Children<Image>(views[1]).Any(i=>i.Source!=null),
                            "short mosaic clip advances to a new photo");
                        Check(Active(views[0])==firstPlayer && firstPlayer!.IsPlaying, "longer clip stays playing");
                        Children<Slider>(views[1]).First().Value=30;
                        Check(Children<Slider>(views[0]).First().Value!=30, "independent mosaic levels");
                    }
                    finally
                    {
                        typeof(MainWindow).GetMethod("ExitMosaic",flags)!.Invoke(host,null);
                        Check(!Children<MosaicView>(host).Any() && host.Surface.IsVisible, "exit mosaic restores viewer");
                        host.Close();
                    }
                }
                var info = Decoders.Probe(clip, default);
                Check(info.Width > 0 && info.Milliseconds > 0, "video metadata " + info);
                var thumb = await Decoders.VideoThumb(clip, default);
                Check(thumb.PixelWidth > 0, "video thumbnail");
                void Select(Entry item)
                {
                    if (!prefs.Gallery) Run("gallery");
                    tiles.SelectedItem = item;
                    Console.WriteLine("Selected " + tiles.SelectedIndex + " for " + item.Extension + " gallery " + prefs.Gallery);
                    Run("play");
                    Console.WriteLine("Current " + order.Current + " " + files[order.Current].Extension);
                }
                var photo = files.First(x => x.Extension == "png");
                Select(photo);
                await Until(() => Field<bool>("ready"), "photo");
                Run("help"); Check(CategoryTab(ShortcutGuide.Category.Photos).IsChecked == true, "photo shortcuts by context");
                KeyAt(GuidePart<TextBox>("Search"), Key.F1);
                await Task.Delay(200); Capture("photo");
                CheckButtons();
                Click("flip"); Click("vertical"); Click("in");
                Check(Field<double>("flipX") < 0 && Field<double>("flipY") < 0 && Field<double>("zoom") > 1, "mirror and zoom");
                Click("out"); Field<Slider>("ZoomBar").Value = 2;
                Check(Field<Button>("ZoomValue").Content.ToString() == "400%", "zoom slider readout");
                Click("zoomReset"); Click("rotate"); Click("reset");
                Check(Field<int>("angle") == 0 && Field<double>("flipX") == 1 && Field<double>("zoom") == 1, "restore photo");
                Click("aspectMenu"); await Task.Delay(120); Capture("aspect"); ChooseOption(1);
                Check(prefs.Fit == FitMode.Fill, "aspect menu");
                w.Width = 740; w.Height = 490;
                await Task.Delay(200); CheckButtons(); Capture("photo-small");
                Click("aspectMenu"); ChooseOption(0);
                w.Width = 1000; w.Height = 640;
                Run("rotate"); Run("in"); Run("aspect"); Run("reset");
                Run("filter"); await Task.Delay(200); Capture("filters");
                Check(Widget<TextBlock>("Total").Text.StartsWith(Ui.Format("of_files",10,10)), "initial preview");
                Check(!Field<Grid>("Hud").IsVisible, "hidden media controls");
                Check(System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(fields["name"])!.GetName() == Ui.Text("file_name"), "accessible name");
                var before = Field<CancellationTokenSource>("display");
                fields["name"].Text = "clip";
                KeyAt(Widget<Button>("Cancel"), Key.Return);
                Check(!Field<Filter>("filter").Active && Field<CancellationTokenSource>("display") == before, "Enter on Cancel discards edit");
                Run("filter"); ButtonClick("Apply");
                Check(files[order.Current] == photo && Field<CancellationTokenSource>("display") == before, "unchanged selection");
                Run("filter");
                await Until(() => Keyboard.Modifiers == ModifierKeys.None, "unmodified filter shortcut");
                KeyAt(Widget<RadioButton>("All"), Key.D);
                Check(Widget<RadioButton>("Photos").IsChecked == true, "direct group key");
                Widget<RadioButton>("Videos").IsChecked = true;
                fields["from"].Text = "1";
                Widget<RadioButton>("Portrait").IsChecked = true;
                await Until(() => Widget<TextBlock>("Total").Text.StartsWith(Ui.Format("of_files",1,10)), "video count");
                Capture("videos");
                Widget<RadioButton>("Photos").IsChecked = true;
                Check(!fields["from"].IsVisible, "photo duration hidden");
                await Until(() => Widget<TextBlock>("Total").Text.StartsWith(Ui.Format("of_files",1,10)), "duration suspended");
                Widget<RadioButton>("Videos").IsChecked = true;
                Check(fields["from"].Text == "1", "restore draft duration");
                ButtonClick("Reset");
                w.Width = 740; w.Height = 490;
                ButtonClick("More");
                fields["small"].Text = "50"; fields["large"].Text = "1";
                ButtonClick("Apply");
                await Task.Delay(2150);
                var apply = Widget<Button>("Apply");
                Check(apply.TranslatePoint(new Point(0, apply.ActualHeight), editor).Y <= editor.ActualHeight + 1 && apply.IsVisible, "pinned actions");
                Check(editor.IsVisible && fields["large"].Tag as string == "error", "persistent error");
                var invalidRow = (FrameworkElement)fields["large"].Parent;
                var scroller = Widget<ScrollViewer>("Scroll");
                Check(invalidRow.TranslatePoint(new Point(0, invalidRow.ActualHeight), scroller).Y <= scroller.ViewportHeight + 1, "error in view");
                Capture("invalid-small");
                fields["large"].Text = "75";
                fields["include"].Text = "sub";
                fields["exclude"].Text = "SUB/";
                ButtonClick("Apply");
                Check(editor.IsVisible && fields["exclude"].Tag as string == "error", "conflicting folders");
                ButtonClick("Reset");
                await Task.Delay(180);
                Capture("small");
                fields["name"].Text = "impossible";
                ButtonClick("Apply");
                await Until(() => order.Complete && order.Count == 0, "empty results");
                Check(Field<StackPanel>("EmptyActions").IsVisible && !Field<Grid>("Footer").IsVisible, "empty recovery");
                Capture("empty-filter");
                Run("clear");
                await Until(() => order.Complete && order.Count == 10, "clear");
                w.Width = 1000; w.Height = 640;
                Select(photo);
                await Until(() => Field<bool>("ready"), "photo ready again");
                Run("filter"); Widget<RadioButton>("Photos").IsChecked = true;
                ButtonClick("Apply");
                await Until(() => order.Complete && order.Count == 8, "photo filter");
                Check(tiles.Items[order.Current] == photo, "keep valid photo");
                Run("clear");
                await Until(() => order.Complete && order.Count == 10, "clear photos");
                XamlAnimatedGif.AnimationBehavior.AddErrorHandler(Field<Image>("Photo"), (_, e) => Console.WriteLine(e.Exception));
                Select(files.First(x => x.Extension == "gif"));
                await Task.Delay(400);
                Check(XamlAnimatedGif.AnimationBehavior.GetAnimator(Field<Image>("Photo")) != null, "animated GIF");
                Select(clip);
                await Until(() => Field<bool>("ready"), "playing");
                await Task.Delay(550);
                var p = Field<Player>("player");
                await Until(() => p.Time > 0, "video time advances");
                Run("help"); Check(CategoryTab(ShortcutGuide.Category.Videos).IsChecked == true, "video shortcuts by context");
                await Until(() => !p.IsPlaying, "help pauses playback");
                KeyAt(GuidePart<TextBox>("Search"), Key.Escape);
                await Until(() => p.IsPlaying, "help resumes playback");
                CheckButtons(); Capture("movie");
                var volume = Field<Slider>("VolumeBar");
                volume.Value = 35;
                Check(!prefs.Muted && prefs.Volume == 35 && Field<TextBlock>("VolumeValue").Text == "35%", "volume slider unmutes");
                await Until(() => Keyboard.Modifiers == ModifierKeys.None, "unmodified volume shortcut");
                KeyPress(Key.W);
                Check(volume.Value == 40, "volume hotkey sync");
                Click("mute"); Check(prefs.Muted, "mute button");
                Click("audioMenu"); await Task.Delay(150); Capture("audio");
                Check(p.AudioTrackDescription.Count(t => t.Id >= 0) == 2, "two audio tracks");
                var secondTrack = p.AudioTrackDescription.Last().Id;
                ChooseOption(p.AudioTrackDescription.Length - 1);
                await Until(() => p.AudioTrack == secondTrack, "select second audio");
                Click("subMenu"); ChooseOption(0);
                var subtitleDialog = Field<CaptionWindow>("captions");
                Button CaptionButton(string name) => (Button)subtitleDialog.FindName(name);
                void CaptionClick(string name) => CaptionButton(name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                var choices = (ListBox)subtitleDialog.FindName("Choices");
                var languageSearch = (TextBox)subtitleDialog.FindName("Search");
                await Until(() => CaptionButton("StartButton").IsEnabled, "caption sources ready");
                var high = (System.Windows.Controls.RadioButton)subtitleDialog.FindName("High");
                var fast = (System.Windows.Controls.RadioButton)subtitleDialog.FindName("Fast");
                Check(high.IsVisible && high.IsChecked == true, "high quality is the default for speech");
                Check(CaptionButton("Reviewer").Content.ToString()!.Contains("Qwen"), "local reviewer by default");
                CaptionClick("Reviewer");
                Check(choices.Items.Count == 4, "local and opt-in CLI choices");
                choices.SelectedIndex=2;
                KeyAt(choices,Key.Enter);
                Check(CaptionButton("Reviewer").Content.ToString()!.Contains("Codex") &&
                    !((TextBlock)subtitleDialog.FindName("LocalInfo")).IsVisible, "CLI uses online disclosure");
                fast.IsChecked = true;
                Check(high.IsChecked == false && fast.IsChecked == true, "fast quality selectable");
                high.IsChecked = true;
                Check(CaptionButton("Reviewer").Content.ToString()!.Contains("Qwen"), "switching modes clears CLI consent");
                CaptionClick("Reviewer");
                choices.SelectedIndex=1;
                KeyAt(choices,Key.Enter);
                Check(CaptionButton("Reviewer").Content.ToString()!.Contains("DeepSeek"), "DeepSeek selectable");
                CaptionClick("Target");
                Check(choices.IsVisible && choices.Items.Count>400, "subtitle target languages visible");
                if (System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName=="pt")
                {
                    foreach (string query in new[] { "portugues", "PORTUGUÊS" })
                    {
                        languageSearch.Text=query;
                        Check(choices.SelectedItem?.ToString()?.Contains("(pt)")==true, "Portuguese search: "+query);
                    }
                }
                languageSearch.Text="pt";
                KeyAt(languageSearch, Key.Enter);
                Check(CaptionButton("Target").Content.ToString()!.Contains("(pt)"), "Portuguese selected by code");
                CaptionClick("Origin");
                languageSearch.Text="zh";
                KeyAt(languageSearch, Key.Enter);
                Check(CaptionButton("Origin").Content.ToString()!.Contains("(zh)"), "Chinese source selected");
                CaptionClick("Target");
                languageSearch.Text="es";
                KeyAt(languageSearch, Key.Escape);
                Check(CaptionButton("Target").Content.ToString()!.Contains("(pt)"), "cancel keeps previous language");
                CaptionClick("Target");
                choices.SelectedIndex=0;
                KeyAt(choices,Key.Enter);
                CaptionClick("Sources");
                Check(choices.Items.Count>=3, "caption sources from both audio streams and text");
                int originalTracks=p.SpuCount;
                choices.SelectedIndex=2;
                KeyAt(choices,Key.Enter);
                Check(!high.IsVisible, "plain extraction skips model selection");
                CaptionClick("StartButton");
                await Until(() => p.SpuCount>originalTracks && p.Spu>=0, "load newly extracted SRT without restarting playback");
                subtitleDialog.Close();
                Click("subMenu"); ChooseOption(2);
                await Until(() => p.Spu >= 0, "enable embedded subtitles");
                Click("subMenu"); ChooseOption(1);
                await Until(() => p.Spu == -1, "disable subtitles");
                w.Width = 740; w.Height = 490;
                await Task.Delay(200); CheckButtons();
                Click("speedMenu"); await Task.Delay(100); Capture("speed-small"); ChooseOption(5);
                Check(prefs.Speed == 1.5f, "speed menu");
                Click("speedMenu"); ChooseOption(3);
                Click("endMenu"); ChooseOption(1);
                Check(prefs.ManualEnd==VideoEnd.Next, "manual advance selectable");
                Click("endMenu"); ChooseOption(2);
                Click("frame"); Check(Field<bool>("paused"), "frame pauses");
                Click("play");
                foreach (var seconds in new[] { 5, 10, 30 })
                {
                    var old = p.Time;
                    Click("forward" + seconds);
                    await Until(() => p.Time >= old + seconds * 1000 - 500, "forward " + seconds);
                    Click("back" + seconds);
                    await Until(() => p.Time <= old + 1300, "back " + seconds);
                }
                Click("reset"); await Until(() => p.Time < 1000, "restart video");
                w.Width = 1000; w.Height = 640;
                for (int step = 0; step < 4; step++) Run("slower");
                Check(Math.Abs(p.Rate - 0.25) < 0.01, "0.25x rate reported");
                for (int step = 0; step < 12; step++) Run("faster");
                Check(Math.Abs(p.Rate - 4) < 0.01, "4x rate reported");
                Run("speed"); Run("faster"); Run("faster"); Run("faster");
                for (int i = 0; i < 4; i++) { Run("aspect"); await Task.Delay(80); }
                Run("play"); Run("frame"); Run("play");
                Run("gallery"); await Task.Delay(250);
                Check(!p.IsPlaying, "pause when browsing gallery");
                Run("gallery"); await Task.Delay(300);
                Check(p.IsPlaying, "resume when leaving gallery");
                Select(photo);
                await Until(() => Field<bool>("ready"), "video to photo");
                int n = order.Current;
                Run("auto"); await Task.Delay(2350);
                Check(order.Current == n, "no early slideshow");
                await Until(() => order.Current != n, "slideshow");
                Run("auto");
                Run("side"); await Task.Delay(300); Capture("side");
                Run("full"); await Task.Delay(250); Run("full");
                Select(files.First(x => x.Extension == "mkv"));
                await Until(() => Field<bool>("ready"), "short video");
                Field<Grid>("Hud").Visibility=Visibility.Collapsed;
                var original = Field<Player>("player");
                await Until(() => Field<bool>("ready") && Field<Player>("player") != original, "manual loop");
                Check(files[order.Current].Extension == "mkv", "same video on loop");
                Check(!Field<Grid>("Hud").IsVisible, "loop preserves hidden controls");
                w.GetType().GetMethod("Reveal", flags)!.Invoke(w,null);
                Click("endMenu"); ChooseOption(0);
                var lastFrame = Field<Player>("player");
                Field<Grid>("Hud").Visibility=Visibility.Collapsed;
                await Until(() => Field<bool>("heldAtEnd") && lastFrame.State==VLCState.Paused, "hold at video end");
                Check(lastFrame.Time>900 && lastFrame.VoutCount>0 && !Field<Grid>("Hud").IsVisible, "last frame stays visible without controls");
                Run("auto");
                Check(prefs.SlideshowEnd==VideoEnd.Next, "automatic mode has separate end setting");
                Click("endMenu"); ChooseOption(2); Click("play");
                var repeating = Field<Player>("player");
                await Until(() => Field<bool>("ready") && Field<Player>("player") != repeating, "repeat in automatic mode");
                Check(files[order.Current].Extension == "mkv", "same clip in automatic repeat");
                Click("endMenu"); ChooseOption(1);
                Field<Grid>("Hud").Visibility=Visibility.Collapsed;
                await Until(() => files[order.Current].Extension != "mkv" && Field<bool>("ready"), "automatic end");
                Check(!Field<Grid>("Hud").IsVisible, "automatic advance preserves hidden controls");
                Run("auto");
                Select(files.First(x => x.Name == "broken.jpg"));
                await Until(() => Field<bool>("ready") && files[order.Current].Name != "broken.jpg", "skip corrupt photo");
                Run("gallery");
                Run("filter");
                Widget<RadioButton>("Videos").IsChecked = true;
                Widget<RadioButton>("Landscape").IsChecked = true;
                Field<Action>("accept")();
                await Until(() => order.Complete && order.Count == 1, "videos + horizontal filter");
                Check(((Entry)tiles.Items[0]).Extension == "mp4", "filtered result");
                Click("reshuffle"); Check(prefs.Shuffle && order.Shuffle, "new shuffle order");
                Run("clear");
                await Until(() => order.Complete && order.Count == 10, "queue restored after filters");
                Run("shuffle");
                Select(photo);
                await Until(() => Field<bool>("ready"), "playlist photo ready");
                // Simulate pointer input before trying to click an auto-hidden toolbar.
                w.GetType().GetMethod("Reveal", flags)!.Invoke(w,null);
                Click("playlist");
                await Task.Delay(350); Capture("playlist");
                Check(At(queue.SelectedIndex) == photo, "playlist current");
                int desired = Array.IndexOf(files, clip);
                queue.ScrollIntoView(queue.Items[desired]); queue.UpdateLayout();
                var container = (ListBoxItem)queue.ItemContainerGenerator.ContainerFromIndex(desired);
                container.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left)
                    { RoutedEvent = Mouse.PreviewMouseDownEvent });
                Check(order.Current == desired && queue.SelectedIndex == desired, "play from playlist");
                await Until(() => Field<bool>("ready"), "playlist video ready");
                w.Width = 740; w.Height = 490;
                await Task.Delay(300); Capture("playlist-small");
                var playingRow = (ListBoxItem)queue.ItemContainerGenerator.ContainerFromIndex(queue.SelectedIndex);
                var rowTop = playingRow.TranslatePoint(new Point(0,0), queue).Y;
                Check(rowTop >= -1 && rowTop + playingRow.ActualHeight <= queue.ActualHeight + 1, "current row visible after resize");
                Click("shuffle");
                Check(order.Current != desired && At(queue.SelectedIndex) == files[order.Current], "shuffle overlay");
                Click("closePlaylist");
                Run("gallery");
                int prior = order.Current;
                Click("reshuffle");
                Check(!prefs.Gallery && prior != order.Current, "shuffle from gallery");
                Call("Open", new[] { clip.Path });
                await Until(() => order.Complete && order.Count == 1, "single file");
                Check(prefs.LastFolder == dir, "file selection preserves folder");
                prefs.Gallery = true;
                prefs.Shuffle = true;
                foreach (var target in new[] { files.Single(x => x.Extension == "png"), clip })
                {
                    var siblings = files.Where(x => x.Folder == target.Folder).Select(x => x.Path).ToArray();
                    int start = Array.IndexOf(siblings, target.Path);
                    var fromMenu = new MainWindow(["--explorer", target.Path], prefs)
                    {
                        ShowActivated = false, ShowInTaskbar = false,
                        WindowStartupLocation = WindowStartupLocation.Manual, Left = -5000
                    };
                    fromMenu.Show();
                    var menuOrder = (PlaybackOrder)typeof(MainWindow).GetField("order", flags)!.GetValue(fromMenu)!;
                    var items = (ListBox)typeof(MainWindow).GetField("Tiles", flags)!.GetValue(fromMenu)!;
                    await Until(() => menuOrder.Complete && (bool)typeof(MainWindow).GetField("ready", flags)!.GetValue(fromMenu)!,
                        "Explorer playback " + target.Name);
                    Check(menuOrder.Current == 0 && items.Items.Cast<Entry>().Select(x => x.Path)
                        .SequenceEqual(siblings.Skip(start).Concat(siblings.Take(start))), "Explorer selection and folder order");
                    Check(prefs.Gallery && prefs.LastFolder == dir, "Explorer preserves gallery and last folder");
                    fromMenu.Close();
                }
                var restored = new MainWindow([], prefs) { ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -5000 };
                restored.Show();
                var restoredOrder = (PlaybackOrder)typeof(MainWindow).GetField("order", flags)!.GetValue(restored)!;
                await Until(() => restoredOrder.Complete && restoredOrder.Count == 10, "restore last folder on launch");
                restored.Close();
                Console.WriteLine("OK   UI");
                w.Close(); app.Shutdown(0);
            }
            catch (Exception ex) { Console.WriteLine(ex); w.Close(); app.Shutdown(1); }
        };
        w.Show();
        return app.Run();
    }
}

