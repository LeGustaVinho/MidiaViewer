using System.IO;
using System.Text.Json;

namespace MidiaViewer;

public enum FitMode { Fit, Fill, Stretch, Original }
public sealed class Preferences
{
    public string? LastFolder { get; set; }
    public double Seconds { get; set; } = 3;
    public bool Gallery { get; set; }
    public bool Side { get; set; }
    public bool Shuffle { get; set; }
    public bool Automatic { get; set; }
    public bool RepeatManual { get; set; } = true;
    public bool RepeatAutomatic { get; set; }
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
            var p = JsonSerializer.Deserialize<Preferences>(File.ReadAllText(SettingsFile)) ?? new();
            p.Volume = Math.Clamp(p.Volume, 0, 100);
            p.Seconds = Math.Clamp(p.Seconds, 0.1, 86400);
            p.Speed = Math.Clamp(p.Speed, .25f, 4f);
            if (!Enum.IsDefined(p.Fit)) p.Fit = FitMode.Fit;
            return p;
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return new(); }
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
