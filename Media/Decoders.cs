using System.IO;
using System.Diagnostics;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ImageMagick;

using System.IO.Pipes;

namespace MidiaViewer;

public static class Decoders
{
    static readonly SemaphoreSlim PhotoSlots = new(2);
    static readonly SemaphoreSlim VideoSlots = new(2);

    public static Details Probe(Entry item, CancellationToken ct)
    {
        if (item.Metadata is { } known) return known;
        ct.ThrowIfCancellationRequested();
        if (!item.Video)
        {
            using var stream = File.OpenRead(item.Path);
            var info = new MagickImageInfo(stream);
            int w = (int)info.Width, h = (int)info.Height;
            if ((int)info.Orientation is >= 5 and <= 8) (w, h) = (h, w);
            return item.Metadata = new(w, h);
        }
        return item.Metadata = VideoInfo.Read(item.Path);
    }

    public static Task<BitmapSource> Read(Entry item, bool thumb, CancellationToken ct, uint maxEdge = 0) => Task.Run(async () =>
    {
        await PhotoSlots.WaitAsync(ct);
        try
        {
            ct.ThrowIfCancellationRequested();
            using var stream = File.OpenRead(item.Path);
            var settings = new MagickReadSettings { FrameCount = 1 };
            if (thumb && item.Extension is "jpg" or "jpeg" or "jfif")
                settings.SetDefine(MagickFormat.Jpeg, "size", "480x320");
            using var image = new MagickImage(stream, settings);
            ct.ThrowIfCancellationRequested();
            image.AutoOrient();
            if (!thumb)
            {
                var exif = image.GetExifProfile();
                var tags = exif?.Values.Where(t => t.Tag.ToString() is "Make" or "Model" or "DateTimeOriginal" or
                    "FNumber" or "ExposureTime" or "FocalLength" or "ISOSpeedRatings" or "LensModel" or "PhotographicSensitivity")
                    .Select(t => $"{t.Tag}   {t}").Take(10) ?? [];
                item.Metadata = new((int)image.Width, (int)image.Height, 0, string.Join(Environment.NewLine, tags));
            }
            if (thumb) image.Thumbnail(352, 256);
            else if (maxEdge > 0 && Math.Max(image.Width, image.Height) > maxEdge) image.Resize(maxEdge, maxEdge);
            if (image.ColorSpace == ColorSpace.CMYK) image.ColorSpace = ColorSpace.sRGB;
            ct.ThrowIfCancellationRequested();
            using var pixels = image.GetPixels();
            var data = pixels.ToByteArray(PixelMapping.BGRA) ?? throw new InvalidDataException();
            return Bitmap(data, (int)image.Width, (int)image.Height, PixelFormats.Bgra32);
        }
        finally { PhotoSlots.Release(); }
    }, ct);

    static BitmapSource Bitmap(byte[] bytes, int w, int h, PixelFormat format)
    {
        var src = BitmapSource.Create(w, h, 96, 96, format, null, bytes, w * 4);
        src.Freeze();
        return src;
    }

    // Run the packaged thumbnail decoder separately. A local pipe keeps frames off disk.
    public static Task<BitmapSource> VideoThumb(Entry item, CancellationToken ct) => Task.Run(async () =>
    {
        await VideoSlots.WaitAsync(ct);
        try
        {
            var info = Probe(item, ct);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(8));
            var token = timeout.Token;
            var id = "midia-" + Guid.NewGuid().ToString("N");
            using var pipe = new NamedPipeServerStream(id, PipeDirection.In, 1, PipeTransmissionMode.Byte,
                PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            var start = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "ffmpeg.exe"))
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardError = true
            };
            foreach (var arg in new[]{"-v","error","-nostdin","-y","-protocol_whitelist","file",
                "-ss",info.Milliseconds>5000?"1":"0","-threads","2","-i",item.Path,
                "-frames:v","1","-vf","scale=352:256:force_original_aspect_ratio=decrease",
                "-f","image2","-c:v","png","-update","1",@"\\.\pipe\"+id})
                start.ArgumentList.Add(arg);
            token.ThrowIfCancellationRequested();
            using var proc = Process.Start(start) ?? throw new IOException();
            try
            {
                proc.BeginErrorReadLine();
                var connect = pipe.WaitForConnectionAsync(token);
                var exit = proc.WaitForExitAsync(token);
                await Task.WhenAny(connect, exit);
                if (!connect.IsCompleted && proc.HasExited) throw new InvalidDataException();
                await connect;
                using var bytes = new MemoryStream();
                await pipe.CopyToAsync(bytes, token);
                await exit;
                bytes.Position = 0;
                var frame = BitmapFrame.Create(bytes, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                frame.Freeze();
                return (BitmapSource)frame;
            }
            finally { if (!proc.HasExited) proc.Kill(); }
        }
        finally { VideoSlots.Release(); }
    }, ct);
}


