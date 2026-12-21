using System.IO;

namespace MidiaViewer;

public sealed class Entry(string path, string relative, long bytes, bool video) : System.ComponentModel.INotifyPropertyChanged
{
    public string Path { get; } = path;
    public string Relative { get; } = relative;
    public long Bytes { get; } = bytes;
    public bool Video { get; } = video;
    public string Name => System.IO.Path.GetFileName(Path);
    public string Extension => System.IO.Path.GetExtension(Path).TrimStart('.').ToLowerInvariant();
    public string Kind => Video ? Ui.Text("video") : Extension.ToUpperInvariant();
    public string Folder => System.IO.Path.GetDirectoryName(Relative) ?? "";
    Details? metadata;
    public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
    public string DurationLabel => Video && Metadata is { Milliseconds: > 0 } d ? Details.Time(d.Milliseconds) : "";
    public Details? Metadata
    {
        get => metadata;
        set
        {
            metadata = value;
            if (Video) PropertyChanged?.Invoke(this, new(nameof(DurationLabel)));
        }
    }
}

public sealed record Details(int Width, int Height, long Milliseconds = 0, string Exif = "")
{
    public string Codec { get; init; } = "";
    public string Orientation => Width == Height ? Ui.Text("square") : Width > Height ? Ui.Text("landscape") : Ui.Text("portrait");
    public static string Time(long ms) => TimeSpan.FromMilliseconds(Math.Max(0, ms))
        .ToString(ms >= 3600000 ? @"h\:mm\:ss" : @"mm\:ss");
}

public sealed record Filter
{
    public int Kind { get; init; }
    public string Search { get; init; } = "";
    public string[] Extensions { get; init; } = [];
    public string[] Include { get; init; } = [];
    public string[] Exclude { get; init; } = [];
    public double? MinMb { get; init; }
    public double? MaxMb { get; init; }
    public int MinWidth { get; init; }
    public int MaxWidth { get; init; }
    public int MinHeight { get; init; }
    public int MaxHeight { get; init; }
    public double? MinSeconds { get; init; }
    public double? MaxSeconds { get; init; }
    public int Orientation { get; init; }
    public bool Duration => MinSeconds.HasValue || MaxSeconds.HasValue;
    public bool Advanced => Duration || Orientation > 0 || MinWidth + (long)MaxWidth + MinHeight + MaxHeight > 0;
    public bool Active => Advanced || Kind > 0 || Search.Length > 0 || MinMb.HasValue || MaxMb.HasValue ||
        Extensions.Length + Include.Length + Exclude.Length > 0;

    public static string[] Split(string value) => value.Split([',', ';'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
    public bool Equivalent(Filter other)
    {
        static bool Same(string[] a, string[] b) => a.ToHashSet(StringComparer.OrdinalIgnoreCase).SetEquals(b);
        return (this with { Extensions = other.Extensions, Include = other.Include, Exclude = other.Exclude, Search = other.Search }) == other
            && Search.Equals(other.Search, StringComparison.OrdinalIgnoreCase)
            && Same(Extensions, other.Extensions) && Same(Include, other.Include) && Same(Exclude, other.Exclude);
    }

    public string Summary()
    {
        var parts = new List<string>();
        void Range(string label, double? min, double? max, string unit)
        {
            if (min == null && max == null) return;
            var range = min == null ? $"≤ {max}" : max == null ? $"≥ {min}" : $"{min}–{max}";
            parts.Add($"{label}{range} {unit}");
        }
        if (Kind > 0) parts.Add(Kind == 1 ? Ui.Text("photos") : Ui.Text("videos"));
        if (Orientation > 0) parts.Add(new[] { "", Ui.Text("landscape"), Ui.Text("portrait"), Ui.Text("square") }[Orientation]);
        Range("", MinSeconds, MaxSeconds, "s");
        if (Search.Length > 0) parts.Add($"“{Search}”");
        if (Extensions.Length > 0) parts.Add(string.Join(", ", Extensions));
        if (Include.Length > 0) parts.Add(Ui.Text("label_in") + string.Join(", ", Include));
        if (Exclude.Length > 0) parts.Add(Ui.Text("except") + string.Join(", ", Exclude));
        Range("", MinMb, MaxMb, "MB");
        Range(Ui.Text("width"), MinWidth == 0 ? null : MinWidth, MaxWidth == 0 ? null : MaxWidth, "px");
        Range(Ui.Text("height"), MinHeight == 0 ? null : MinHeight, MaxHeight == 0 ? null : MaxHeight, "px");
        return string.Join("  ·  ", parts);
    }
    public bool MatchesFile(Entry file)
    {
        bool MatchesFolder(string term) => ("/" + file.Folder.Replace('\\', '/') + "/")
            .Contains("/" + term.Replace('\\', '/').Trim('/') + "/", StringComparison.OrdinalIgnoreCase);
        return (Kind != 1 || !file.Video) && (Kind != 2 || file.Video) && (!Duration || file.Video)
            && file.Name.Contains(Search, StringComparison.OrdinalIgnoreCase)
            && (Extensions.Length == 0 || Extensions.Any(e => e.TrimStart('.').Equals(file.Extension, StringComparison.OrdinalIgnoreCase)))
            && (Include.Length == 0 || Include.Any(MatchesFolder)) && !Exclude.Any(MatchesFolder)
            && !(file.Bytes < MinMb * 1048576 || file.Bytes > MaxMb * 1048576);
    }
    public bool MatchesDetails(Details d) =>
        (Orientation == 0 || Orientation == (d.Width == d.Height ? 3 : d.Width > d.Height ? 1 : 2))
        && d.Width >= MinWidth && d.Height >= MinHeight
        && (MaxWidth == 0 || d.Width <= MaxWidth) && (MaxHeight == 0 || d.Height <= MaxHeight)
        && (!Duration || (d.Milliseconds > 0 && !(d.Milliseconds < MinSeconds * 1000 || d.Milliseconds > MaxSeconds * 1000)));
}

public static class Library
{
    static readonly HashSet<string> Photos = new(".jpg .jpeg .jfif .png .bmp .gif .webp .tiff .tif .heic .heif .avif".Split(), StringComparer.OrdinalIgnoreCase);
    static readonly HashSet<string> Videos = new(".mp4 .mkv .avi .mov .wmv .webm .m4v .flv .mpeg .mpg .ts .m2ts .3gp .vob .ogv .mts .m2v .3g2 .asf".Split(), StringComparer.OrdinalIgnoreCase);
    internal static IEnumerable<string> SupportedExtensions => Photos.Concat(Videos);
    public static bool Supported(string path) => Photos.Contains(Path.GetExtension(path)) || Videos.Contains(Path.GetExtension(path));

    static readonly EnumerationOptions ScanOptions = new() { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };

    // Start immediately at the clicked file. Wrap at the end so Next and Back keep folder order.
    static IEnumerable<FileInfo> FromExplorer(string root, string selected, CancellationToken token)
    {
        yield return new FileInfo(selected);
        var earlier = new List<FileInfo>();
        bool found = false;
        foreach (var file in new DirectoryInfo(root).EnumerateFiles("*", ScanOptions))
        {
            token.ThrowIfCancellationRequested();
            if (file.FullName.Equals(selected, StringComparison.OrdinalIgnoreCase)) found = true;
            else if (found) yield return file;
            else if (Supported(file.Name)) earlier.Add(file);
        }
        foreach (var file in earlier) yield return file;
    }

    // Enumerate each directory separately so a removed or inaccessible folder cannot abort its siblings.
    public static IEnumerable<Entry> Scan(string root, string[]? files, CancellationToken token, string? selected = null)
    {
        IEnumerable<FileInfo> Walk()
        {
            if (files != null)
            {
                foreach (var path in files.Distinct(StringComparer.OrdinalIgnoreCase)) yield return new FileInfo(path);
                yield break;
            }
            var folders = new Stack<DirectoryInfo>();
            folders.Push(new(root));
            while (folders.TryPop(out var folder))
            {
                token.ThrowIfCancellationRequested();
                IEnumerator<FileSystemInfo> source;
                try { source = folder.EnumerateFileSystemInfos("*", ScanOptions).GetEnumerator(); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { continue; }
                using (source)
                {
                    while (true)
                    {
                        token.ThrowIfCancellationRequested();
                        try { if (!source.MoveNext()) break; }
                        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { break; }
                        if (source.Current is DirectoryInfo sub) folders.Push(sub);
                        else if (source.Current is FileInfo file) yield return file;
                    }
                }
            }
        }
        foreach (var file in selected == null ? Walk() : FromExplorer(root, selected, token))
        {
            token.ThrowIfCancellationRequested();
            if (!Supported(file.Name)) continue;
            long length;
            try { length = file.Length; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { continue; }
            yield return new(file.FullName, Path.GetRelativePath(root, file.FullName), length, Videos.Contains(file.Extension));
        }
    }
}
