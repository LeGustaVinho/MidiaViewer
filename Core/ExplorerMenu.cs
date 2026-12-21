using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace MidiaViewer;

internal static class ExplorerMenu
{
    [DllImport("shell32.dll")]
    static extern void SHChangeNotify(int eventId, uint flags, nint item1, nint item2);

    static IEnumerable<(string Key, string Arguments)> Commands()
    {
        yield return ("Directory", "\"%1\"");
        // The trailing dot also keeps a drive root's backslash from escaping the closing quote.
        yield return (@"Directory\Background", "\"%V\\.\"");
        foreach (var extension in Library.SupportedExtensions)
            yield return (@"SystemFileAssociations\" + extension, "--explorer \"%1\"");
    }

    public static void Configure(bool install)
    {
        var exe = Environment.ProcessPath ?? throw new InvalidOperationException();
        var label = Ui.Text("open_in_midiaviewer");
        using var classes = Registry.CurrentUser.CreateSubKey(@"Software\Classes");
        foreach (var (key, arguments) in Commands())
        {
            var path = $@"{key}\shell\MidiaViewer.Open";
            var command = $"\"{exe}\" {arguments}";
            if (!install)
            {
                using var existing = classes.OpenSubKey(path + @"\command");
                if (string.Equals(existing?.GetValue(null) as string, command, StringComparison.OrdinalIgnoreCase))
                    classes.DeleteSubKeyTree(path, false);
                continue;
            }

            using var verb = classes.CreateSubKey(path);
            verb.SetValue(null, label);
            verb.SetValue("Icon", $"\"{exe}\",0");
            verb.SetValue("MultiSelectModel", "Single");
            using var action = verb.CreateSubKey("command");
            action.SetValue(null, command);
        }
        const int SHCNE_ASSOCCHANGED = 0x08000000;
        SHChangeNotify(SHCNE_ASSOCCHANGED, 0, 0, 0);
    }
}
