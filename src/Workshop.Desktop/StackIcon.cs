using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Workshop.Desktop;

/// <summary>将图片转换为固定尺寸的 RGBA 图标。作品不记录原始路径或图片元数据。</summary>
internal static class StackIcon
{
    private const int Size = 64;
    private const int Stride = Size * 4;

    public static string Load(string path, bool round = true)
    {
        using var file = File.OpenRead(path);
        return Decode(file, Path.GetExtension(path).ToLowerInvariant(), round);
    }

    public static string FromImage(byte[] image)
    {
        using var stream = new MemoryStream(image, writable: false);
        return Decode(stream, image is [0xFF, 0xD8, ..] ? ".jpg" : ".png");
    }

    public static byte[] ToPng(string icon)
    {
        var source = Preview(icon) ?? throw new InvalidDataException("请先选择图标。");
        using var stream = new MemoryStream();
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(source));
        encoder.Save(stream);
        return stream.ToArray();
    }

    private static string Decode(Stream file, string extension, bool round = true)
    {
        if (file.Length > 16 * 1024 * 1024)
            throw new InvalidDataException("请选择不超过 16 MiB 的图片。");
        const BitmapCreateOptions options = BitmapCreateOptions.IgnoreColorProfile;
        BitmapDecoder decoder = extension switch
        {
            ".png" => new PngBitmapDecoder(file, options, BitmapCacheOption.OnDemand),
            ".jpg" or ".jpeg" => new JpegBitmapDecoder(file, options, BitmapCacheOption.OnDemand),
            _ => throw new InvalidDataException("请选择 PNG 或 JPG 图片。")
        };
        var frame = decoder.Frames[0];
        int w = frame.PixelWidth, h = frame.PixelHeight;
        if (w > 4096 || h > 4096) throw new InvalidDataException("图片长宽均不能超过 4096 像素。");
        int side = Math.Min(w, h);
        var crop = new CroppedBitmap(frame, new Int32Rect((w - side) / 2, (h - side) / 2, side, side));
        var drawing = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(drawing, BitmapScalingMode.HighQuality);
        using (var dc = drawing.RenderOpen())
        {
            Rect bounds = new(0, 0, Size, Size);
            if (round) dc.PushClip(new EllipseGeometry(bounds));
            dc.DrawImage(crop, bounds);
            if (round) dc.Pop();
        }
        var bitmap = new RenderTargetBitmap(Size, Size, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(drawing);
        // 游戏使用非预乘 RGBA。先取消 alpha 预乘，再对调红蓝通道。
        byte[] pixels = new byte[Size * Stride];
        new FormatConvertedBitmap(bitmap, PixelFormats.Bgra32, null, 0).CopyPixels(pixels, Stride, 0);
        SwapChannels(pixels);
        if (!pixels.Where((_, i) => i % 4 == 3).Any(a => a > 0))
            throw new InvalidDataException("裁剪后图标完全透明，请选择其他图片。");
        return Convert.ToBase64String(pixels);
    }

    public static BitmapSource? Preview(string icon)
    {
        if (icon.Length == 0) return null;
        var pixels = Convert.FromBase64String(icon);
        if (pixels.Length != Size * Stride) throw new InvalidDataException("图标尺寸不符。");
        SwapChannels(pixels);
        var source = BitmapSource.Create(Size, Size, 96, 96, PixelFormats.Bgra32, null, pixels, Stride);
        source.Freeze();
        return source;
    }

    private static void SwapChannels(byte[] data)
    {
        for (int i = 0; i < data.Length; i += 4)
            (data[i], data[i + 2]) = (data[i + 2], data[i]);
    }
}
