using System.IO;
using System.Text.Json;

namespace MidiaViewer;

public enum FitMode { Fit, Fill, Stretch, Original }
public enum VideoEnd { Hold, Next, Repeat }
internal static class VideoEndLabels
{
    internal static string Label(this VideoEnd mode, bool compact = false) => Ui.Text(mode switch
    {
        VideoEnd.Hold => compact ? "end_hold_short" : "end_hold",
        VideoEnd.Repeat => compact ? "end_repeat_short" : "repeat_video",
        _ => "end_next"
    });
}
public sealed class Preferences
{
    public string? LastFolder { get; set; }
    public double Seconds { get; set; } = 3;
    public int MosaicCount { get; set; } = 4;
    public bool Gallery { get; set; }
    public bool Side { get; set; }
    public bool Shuffle { get; set; }
    public bool Automatic { get; set; }
    public VideoEnd ManualEnd { get; set; } = VideoEnd.Repeat;
    public VideoEnd SlideshowEnd { get; set; } = VideoEnd.Next;
    public VideoEnd MosaicEnd { get; set; } = VideoEnd.Next;
    [System.Text.Json.Serialization.JsonIgnore]
    public VideoEnd CurrentEnd
    {
        get => Automatic ? SlideshowEnd : ManualEnd;
        set { if (Automatic) SlideshowEnd = value; else ManualEnd = value; }
    }
    public bool Top { get; set; }
    public FitMode Fit { get; set; }
    public int Volume { get; set; } = 75;
    public bool Muted { get; set; }
    public float Speed { get; set; } = 1;
    static readonly string SettingsFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MidiaViewer", "preferences.json");
    public static Preferences Load()
    {
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(SettingsFile));
            var json = doc.RootElement;
            var p = json.Deserialize<Preferences>() ?? new();
            if (json.TryGetProperty("RepeatManual", out var manual))
                p.ManualEnd = manual.GetBoolean() ? VideoEnd.Repeat : VideoEnd.Hold;
            if (json.TryGetProperty("RepeatAutomatic", out var automatic))
                p.SlideshowEnd = automatic.GetBoolean() ? VideoEnd.Repeat : VideoEnd.Next;
            if (!Enum.IsDefined(p.ManualEnd)) p.ManualEnd = VideoEnd.Repeat;
            if (!Enum.IsDefined(p.SlideshowEnd)) p.SlideshowEnd = VideoEnd.Next;
            if (!Enum.IsDefined(p.MosaicEnd)) p.MosaicEnd = VideoEnd.Next;
            p.Volume = Math.Clamp(p.Volume, 0, 100);
            p.Seconds = Math.Clamp(p.Seconds, 0.1, 86400);
            p.Speed = Math.Clamp(p.Speed, .25f, 4f);
            if (!Enum.IsDefined(p.Fit)) p.Fit = FitMode.Fit;
            return p;
        }
        catch (Exception e) when (e is IOException or JsonException or InvalidOperationException or UnauthorizedAccessException) { return new(); }
    }
    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SettingsFile)!);
            string temp = SettingsFile + "." + Environment.ProcessId + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(temp, SettingsFile, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
