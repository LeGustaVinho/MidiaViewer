using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace MidiaViewer;

public partial class MainWindow
{
    ShareServer? sharing;
    Lan? activeLan;
    bool changingWifi, checkingNetwork;
    readonly DispatcherTimer networkCheck = new() { Interval = TimeSpan.FromSeconds(5) };

    void WifiSheet(string? message = null)
    {
        if (changingWifi) return;
        BeginSheet(Ui.Text("share_over_wi_fi"));
        if (sharing != null)
        {
            Label(Ui.Text("sharing_active") + sharing.Address, true);
            Label(sharing.Announced ? Ui.Text("open_midiaviewer_on_an_android_device_connected")
                : Ui.Text("automatic_discovery_unavailable_enter_the_address_above"));
        }
        else
        {
            Label(Ui.Text("connect_your_phone_to_the_same_private"), true);
            Label(Ui.Text("sharing_is_off_each_time_you_open"));
        }
        Label(Ui.Text("any_device_on_the_local_network_can"));
        Label(Ui.Text("changing_folders_or_opening_individual_files_replaces"));
        if (message != null) Label(message, true);
        Submit(sharing == null ? Ui.Text("share_over_wi_fi") : Ui.Text("stop_sharing"), ToggleWifi);
    }

    async void ToggleWifi()
    {
        if (changingWifi) return;
        changingWifi = true;
        CloseSheet();
        string? error = null;
        ShareServer? pending = null;
        try
        {
            if (sharing != null)
            {
                await StopWifi();
                Toast(Ui.Text("sharing_stopped"));
                return;
            }
            var lan = await Task.Run(Lan.Home);
            if (closing) return;
            if (lan == null)
            {
                error = Ui.Text("no_private_home_network_found_on_a");
                return;
            }
            pending = new ShareServer(lan);
            await Task.Run(pending.StartAsync);
            if (closing) return;
            ActivateWifi(pending, lan);
            pending = null;
        }
        catch (Exception ex) { error = Ui.Text("could_not_start_or_stop_the_service") + ex.GetBaseException().Message; }
        finally
        {
            if (pending != null)
            {
                try { await pending.DisposeAsync(); } catch (Exception) { }
            }
            changingWifi = false;
            if (!closing && error != null)
            {
                if (Editing) Toast(error);
                else WifiSheet(error);
            }
        }
    }

    internal void ActivateWifi(ShareServer server, Lan lan)
    {
        sharing = server;
        activeLan = lan;
        sharing.Reset(paths != null);
        sharing.Append(catalog);
        if (scan == null) sharing.Complete();
        networkCheck.Tick += VerifyNetwork;
        networkCheck.Start();
        WifiBtn.Foreground = (Brush)FindResource("Ice");
        WifiBtn.ToolTip = Ui.Text("stop_sharing_hint") + sharing.Address;
        Toast(Ui.Text("wi_fi_on") + sharing.Address);
        WatchRemoteStop(sharing);
    }

    async void WatchRemoteStop(ShareServer server)
    {
        if (!await server.RemoteStop || closing || sharing != server) return;
        changingWifi = true;
        try
        {
            if (Editing && SheetTitle.Text == Ui.Text("share_over_wi_fi")) CloseSheet();
            await StopWifi();
            Toast(Ui.Text("sharing_stopped_from_the_phone"));
        }
        catch (Exception ex) { Toast(Ui.Text("could_not_stop_sharing") + ex.GetBaseException().Message); }
        finally { changingWifi = false; }
    }

    async void VerifyNetwork(object? sender, EventArgs e)
    {
        if (checkingNetwork || sharing == null) return;
        checkingNetwork = true;
        var server = sharing;
        Lan? lan = null;
        try { lan = await Task.Run(Lan.Home); }
        catch (Exception) { /* Fail closed if Windows can no longer identify the network. */ }
        checkingNetwork = false;
        if (server != sharing || lan == activeLan || closing) return;
        try { await StopWifi(); }
        catch (Exception ex) { System.Diagnostics.Debug.WriteLine(ex); }
        Toast(Ui.Text("network_changed_sharing_stopped"));
    }

    ValueTask StopWifi()
    {
        networkCheck.Stop();
        networkCheck.Tick -= VerifyNetwork;
        var old = sharing;
        sharing = null;
        activeLan = null;
        WifiBtn.ClearValue(ForegroundProperty);
        WifiBtn.ToolTip = Ui.Text("share_over_wi_fi");
        return old?.DisposeAsync() ?? ValueTask.CompletedTask;
    }

    void ShutdownWifi()
    {
        try { StopWifi().AsTask().Wait(TimeSpan.FromSeconds(3)); }
        catch (Exception ex) { System.Diagnostics.Debug.WriteLine(ex); }
    }
}
