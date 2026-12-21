using System.Windows;
using LibVLCSharp.Shared;

namespace MidiaViewer;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (e.Args is ["--install-context-menu" or "--uninstall-context-menu"])
        {
            try
            {
                ExplorerMenu.Configure(e.Args[0] == "--install-context-menu");
                Shutdown(0);
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "MidiaViewer", MessageBoxButton.OK, MessageBoxImage.Error);
                Shutdown(1);
            }
            return;
        }
        Core.Initialize();
        var window = new MainWindow(e.Args);
        MainWindow = window;
        window.Show();
    }
}
