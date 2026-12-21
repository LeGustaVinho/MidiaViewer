using System.Globalization;
using System.Resources;
using System.Windows.Markup;

namespace MidiaViewer;

public static class Ui
{
    static readonly ResourceManager Strings = new("MidiaViewer.I18n.Strings", typeof(Ui).Assembly);

    public static string Text(string key) => Strings.GetString(key, CultureInfo.CurrentUICulture)
        ?? throw new MissingManifestResourceException(key);

    public static string Format(string key, params object?[] args) =>
        string.Format(CultureInfo.CurrentCulture, Text(key), args);

    public static string FileCount(int count, int total) => total == 1
        ? Format("of_one_file", count) : Format("of_files", count, total);
}

[MarkupExtensionReturnType(typeof(string))]
public sealed class TrExtension(string key) : MarkupExtension
{
    public override object ProvideValue(IServiceProvider serviceProvider) => Ui.Text(key);
}
