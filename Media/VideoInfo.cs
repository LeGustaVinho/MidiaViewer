using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;

namespace MidiaViewer;

// Keep metadata scans independent from the active LibVLC player.
static class VideoInfo
{
    const string Dll = "libmediainfo.dll";
    [DllImport(Dll)] static extern nint MediaInfo_New();
    [DllImport(Dll)] static extern void MediaInfo_Delete(nint handle);
    [DllImport(Dll, ExactSpelling = true, CharSet = CharSet.Unicode)]
    static extern nuint MediaInfo_Open(nint handle, string path);
    [DllImport(Dll, ExactSpelling = true, CharSet = CharSet.Unicode)]
    static extern nint MediaInfo_Get(nint handle, nuint streamKind, nuint streamIndex, string field, nuint infoKind, nuint searchKind);

    public static Details Read(string file)
    {
        var handle = MediaInfo_New();
        if (handle == 0) throw new InvalidDataException();
        try
        {
            if (MediaInfo_Open(handle, file) == 0) throw new InvalidDataException();
            int Value(string name, nuint kind = 1)
            {
                var text = Marshal.PtrToStringUni(MediaInfo_Get(handle, kind, 0, name, 1, 0));
                return double.TryParse(text, CultureInfo.InvariantCulture, out var v) ? (int)Math.Round(v) : 0;
            }
            int w = Value("Width"), h = Value("Height");
            if (Math.Abs(Value("Rotation") % 180) == 90) (w, h) = (h, w);
            return new(w, h, Value("Duration", 0))
            {
                Codec = Marshal.PtrToStringUni(MediaInfo_Get(handle, 1, 0, "Format", 1, 0)) ?? ""
            };
        }
        finally { MediaInfo_Delete(handle); }
    }
}
