using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using WpfToolkit.Controls;

namespace MidiaViewer;

public partial class MainWindow
{
    bool fullscreen;
    WindowState previous;
    void Fullscreen()
    {
        if (!fullscreen)
        {
            previous = WindowState;
            WindowState = WindowState.Normal;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            WindowState = WindowState.Maximized;
        }
        else
        {
            WindowState = WindowState.Normal;
            ResizeMode = ResizeMode.CanResize;
            WindowStyle = WindowStyle.SingleBorderWindow;
            WindowState = previous;
        }
        fullscreen = !fullscreen;
    }

    void KeyInput(object sender, KeyEventArgs e)
    {
        var key = e.Key;
        bool ctrl = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
        bool shift = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
        if (key == Key.System) return;
        if (mosaic != null)
        {
            if (!e.IsRepeat)
            {
                if (key is Key.Escape or Key.M) ExitMosaic();
                else if (key is Key.F or Key.F11) Fullscreen();
                else if (key == Key.Space) mosaic.TogglePause();
                else if (key == Key.C) mosaic.ToggleFit();
                else if (ctrl && key == Key.W) Close();
            }
            e.Handled = true;
            return;
        }
        if (Editing)
        {
            if (Guide.IsVisible)
            {
                if (key is Key.Escape or Key.F1) CloseSheet();
                else if (ctrl && key == Key.F) Guide.FocusSearch();
                else if (key == Key.PageDown) Guide.Results.PageDown();
                else if (key == Key.PageUp) Guide.Results.PageUp();
                else return;
                e.Handled = true;
                return;
            }
            if (key == Key.Escape) CloseSheet();
            else if (key == Key.Return && e.OriginalSource is RadioButton choice) choice.IsChecked = true;
            else if (key == Key.Return && e.OriginalSource is Button button)
            {
                if (button.IsEnabled) button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }
            else if (key == Key.Return || (ctrl && key == Key.S)) accept?.Invoke();
            else return;
            e.Handled = true;
            return;
        }
        if (gallery && !ctrl && key is Key.W or Key.A or Key.S or Key.D)
        {
            int cols = Math.Max(1, (int)(Tiles.ActualWidth - 18) / 190);
            var first = Tiles.ItemContainerGenerator.ContainerFromIndex(Tiles.SelectedIndex) as ListBoxItem;
            if (first != null && VisualTreeHelper.GetParent(first) is VirtualizingWrapPanel panel)
                cols = Math.Max(1, (int)(panel.ActualWidth / 190));
            NavigateTile(key switch { Key.A => -1, Key.D => 1, Key.S => cols, _ => -cols });
            e.Handled = true;
            return;
        }
        string command = ctrl ? key switch
        {
            Key.A => "folder",
            Key.D => "files",
            Key.E => "info",
            Key.C => "copy",
            Key.R => "locate",
            Key.V => "clear",
            Key.T => "interval",
            Key.W => "exit",
            Key.Z => "sub",
            Key.X => "audio",
            Key.F => "frame",
            Key.S => "reset",
            Key.D1 => "back10",
            Key.D2 => "forward10",
            _ => ""
        } : key switch
        {
            Key.F1 => "help",
            Key.F11 => "full",
            Key.F => shift ? "pin" : "full",
            Key.Escape => "escape",
            Key.G => shift ? "playlist" : "gallery",
            Key.M => "mosaic",
            Key.B => "side",
            Key.V => "filter",
            Key.I => "info",
            Key.Space or Key.Return => "play",
            Key.T => shift ? "loop" : "auto",
            Key.R => shift ? "reshuffle" : "shuffle",
            Key.C => "aspect",
            Key.A => shift ? "left" : "prev",
            Key.D => shift ? "right" : "next",
            Key.W => shift ? "up" : player == null ? "in" : "louder",
            Key.S => shift ? "down" : player == null ? "out" : "quieter",
            Key.Q => shift ? "back30" : "back5",
            Key.E => shift ? "forward30" : "forward5",
            Key.Z => shift ? "flip" : "rotate",
            Key.X => player == null ? "vertical" : "mute",
            Key.Back or Key.H => "reset",
            Key.Y => "audio",
            Key.U => "sub",
            Key.N => "frame",
            Key.D1 => "shorter",
            Key.D2 => "longer",
            Key.D3 => "slower",
            Key.D4 => "faster",
            Key.D5 => "back10",
            Key.D6 => "forward10",
            Key.D7 => "sub",
            Key.D8 => "audio",
            Key.Tab => "help",
            Key.OemPlus => "in",
            Key.OemMinus => "out",
            _ => ""
        };
        if (command == "") return;
        e.Handled = true;
        if (e.IsRepeat && command is "play" or "full" or "gallery" or "playlist" or "auto" or "loop" or "shuffle" or "reshuffle" or "folder" or "files") return;
        Run(command);
    }
    void ActionClick(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource is Button { Tag: string action }) Run(action);
    }
    void Run(string command)
    {
        Reveal();
        if (command is "endMenu" or "audioMenu" or "subMenu" or "aspectMenu" or "speedMenu")
        {
            ToggleMenu(command);
            return;
        }
        if (MenuOpen)
        {
            HideMenu();
            if (command is "escape" or "dismiss") return;
        }
        var item = gallery ? Tiles.SelectedItem as Entry : Current;
        if (root == "" && command == "gallery")
        {
            var last = prefs.Gallery;
            prefs.Gallery = true;
            Choose(true);
            if (root == "") prefs.Gallery = last;
            return;
        }
        if (root == "" && command is not ("folder" or "files" or "full" or "help" or "close" or "escape" or "exit")) return;
        switch (command)
        {
            case "folder": Choose(true); return;
            case "files": Choose(false); return;
            case "mosaic": MosaicSheet(); return;
            case "wifi": WifiSheet(); return;
            case "exit": Close(); return;
            case "close": CloseSheet(); return;
            case "help": Help(); return;
            case "info": Info(item); return;
            case "locate":
            case "copy":
                if (item == null) return;
                try
                {
                    if (command == "copy") { Clipboard.SetText(item.Path); Toast(Ui.Text("path_copied")); }
                    else Process.Start("explorer.exe", "/select,\"" + item.Path + "\"");
                }
                catch (Exception ex) { Toast(ex.Message); }
                return;
            case "escape":
                if (playlistOpen) TogglePlaylist();
                else if (gallery) ToggleGallery(false);
                else if (fullscreen) Fullscreen();
                else if (prefs.Side) { prefs.Side = false; LayoutTiles(); }
                return;
            case "full": Fullscreen(); break;
            case "pin": prefs.Top = Topmost = !Topmost; break;
            case "gallery": ToggleGallery(!gallery); break;
            case "playlist": TogglePlaylist(); return;
            case "closePlaylist": if (playlistOpen) TogglePlaylist(); return;
            case "current": ScrollToCurrent(); return;
            case "side":
                if (gallery) { ToggleGallery(false); prefs.Side = true; }
                else prefs.Side = !prefs.Side;
                LayoutTiles(); break;
            case "filter": Filters(); return;
            case "clear": ApplyFilter(new()); return;
            case "interval": IntervalSheet(); return;
            case "prev": Advance(-1); break;
            case "next": Advance(1); break;
            case "shuffle":
            case "reshuffle":
                prefs.Shuffle = command == "reshuffle" || !prefs.Shuffle;
                order.ChangeShuffle(prefs.Shuffle, Tiles.SelectedIndex);
                Toast(command == "reshuffle" ? Ui.Text("new_shuffle_order") : prefs.Shuffle ? Ui.Text("shuffle_on") : Ui.Text("folder_order"));
                if (prefs.Shuffle && order.HasPlayable)
                {
                    if (gallery)
                    {
                        gallery = prefs.Gallery = false;
                        LayoutTiles();
                    }
                    if (order.Playlist.Count > 1 || order.Current < 0 || !order.Complete) Advance(1);
                    else ResumeFromGrid();
                }
                break;
            case "play":
                if (gallery) OpenTile();
                else if (heldAtEnd) ShowItem(replay:true);
                else if (player != null) { paused = !paused; player.SetPause(paused); }
                else goto case "auto";
                break;
            case "auto":
                prefs.Automatic = !prefs.Automatic;
                if (gallery && prefs.Automatic && item != null) OpenTile();
                StartSlide();
                Toast(prefs.Automatic ? Ui.Format("automatic_s", prefs.Seconds) : Ui.Text("manual"));
                break;
            case "loop":
                if (player == null || gallery) return;
                prefs.CurrentEnd = (VideoEnd)(((int)prefs.CurrentEnd + 1) % 3);
                Toast(prefs.CurrentEnd.Label());
                break;
            case "shorter":
            case "longer":
                SetInterval(Math.Clamp(prefs.Seconds + (command == "longer" ? 1 : -1), .1, 86400)); break;
            case "aspect":
                SetFit((FitMode)(((int)prefs.Fit + 1) % FitNames.Length)); break;
            case "zoomReset": zoom = 1; Pan.X = Pan.Y = 0; ApplyFit(); break;
            case "rotate": angle = (angle + 90) % 360; ApplyFit(); break;
            case "flip": flipX *= -1; ApplyFit(); break;
            case "vertical": flipY *= -1; ApplyFit(); break;
            case "in": Magnify(1.2); break;
            case "out": Magnify(1 / 1.2); break;
            case "left": Pan.X += 50; ApplyFit(); break;
            case "right": Pan.X -= 50; ApplyFit(); break;
            case "up": Pan.Y += 50; ApplyFit(); break;
            case "down": Pan.Y -= 50; ApplyFit(); break;
            case "reset": if (heldAtEnd) ShowItem(replay:true); else if (player != null) player.Time = 0; else { ResetView(); prefs.Fit = FitMode.Fit; ApplyFit(); } break;
            case "back5": Jump(-5); break;
            case "forward5": Jump(5); break;
            case "back10": Jump(-10); break;
            case "forward10": Jump(10); break;
            case "back30": Jump(-30); break;
            case "forward30": Jump(30); break;
            case "frame": if (player != null) { paused = true; player.SetPause(true); player.NextFrame(); } break;
            case "mute": prefs.Muted = !prefs.Muted; if (player != null) player.Mute = prefs.Muted; break;
            case "louder": Volume(5); break;
            case "quieter": Volume(-5); break;
            case "speed": if (prefs.Speed >= 4) prefs.Speed = 0; Rate(1); break;
            case "slower": Rate(-1); break;
            case "faster": Rate(1); break;
            case "audio":
            case "sub":
                if (player == null || gallery) return;
                bool audio = command == "audio";
                var tracks = audio ? player.AudioTrackDescription : player.SpuDescription;
                if (tracks == null || tracks.Length == 0) { Toast(Ui.Text("no_tracks_available")); break; }
                int now = audio ? player.AudioTrack : player.Spu;
                var track = tracks[(Array.FindIndex(tracks, t => t.Id == now) + 1) % tracks.Length];
                SelectTrack(audio, track.Id, track.Name);
                break;
        }
        Refresh();
    }
}

