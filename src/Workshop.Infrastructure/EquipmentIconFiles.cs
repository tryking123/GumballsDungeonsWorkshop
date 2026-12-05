using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace Workshop.Infrastructure;

/// <summary>把作品的 64 像素图标写为独立、按内容编号的 PNG，供原生物品面板读取。</summary>
internal static class EquipmentIconFiles
{
    private const int Size = 64;
    private const int Stride = Size * 4;
    internal const int FirstIcon = 100_000_000;
    internal const int LastIcon = FirstIcon + 0x0FFF_FFFF;
    private static readonly string[] Folders = ["item", "item_small"];

    public static int Id(string icon) => FirstIcon + (int)(BinaryPrimitives.ReadUInt32BigEndian(
        SHA256.HashData(Convert.FromBase64String(icon))) & 0x0FFF_FFFF);

    public static Action? Preview(string root, string? icon, StringBuilder summary, out bool missing)
    {
        missing = false;
        if (string.IsNullOrEmpty(icon)) return null;
        var files = new LocalFiles(root, "item");
        int id = Id(icon);
        byte[] png = Png(Convert.FromBase64String(icon));
        foreach (string folder in Folders)
        {
            var path = files.CheckGeneratedIcon(folder, id, png);
            missing |= !File.Exists(path);
            summary.AppendLine($"装备图标  {path}");
        }
        summary.AppendLine("图标按内容编号存放。卸载时保留图片，以供配置备份恢复。");
        return () =>
        {
            foreach (string folder in Folders) files.InstallGeneratedIcon(folder, id, png);
        };
    }

    private static byte[] Png(byte[] rgba)
    {
        if (rgba.Length != Size * Stride) throw new InvalidDataException("装备图标尺寸不符。");
        using var png = new MemoryStream();
        png.Write([137, 80, 78, 71, 13, 10, 26, 10]);
        Span<byte> header = stackalloc byte[13];
        header.Clear();
        BinaryPrimitives.WriteInt32BigEndian(header, Size);
        BinaryPrimitives.WriteInt32BigEndian(header[4..], Size);
        header[8] = 8;
        header[9] = 6; // RGBA，每个通道 8 位。
        WriteChunk(png, "IHDR"u8, header);

        using var compressed = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
        {
            for (int offset = 0; offset < rgba.Length; offset += Stride)
            {
                zlib.WriteByte(0); // 逐行保留像素，无滤波。
                zlib.Write(rgba, offset, Stride);
            }
        }
        WriteChunk(png, "IDAT"u8, compressed.GetBuffer().AsSpan(0, checked((int)compressed.Length)));
        WriteChunk(png, "IEND"u8, []);
        return png.ToArray();
    }

    private static void WriteChunk(Stream output, ReadOnlySpan<byte> type, ReadOnlySpan<byte> data)
    {
        Span<byte> number = stackalloc byte[4];
        BinaryPrimitives.WriteInt32BigEndian(number, data.Length);
        output.Write(number);
        output.Write(type);
        output.Write(data);
        uint crc = UpdateCrc(UpdateCrc(uint.MaxValue, type), data) ^ uint.MaxValue;
        BinaryPrimitives.WriteUInt32BigEndian(number, crc);
        output.Write(number);
    }

    private static uint UpdateCrc(uint value, ReadOnlySpan<byte> data)
    {
        foreach (byte b in data)
        {
            value ^= b;
            for (int bit = 0; bit < 8; bit++)
                value = (value >> 1) ^ ((value & 1) == 0 ? 0u : 0xEDB88320u);
        }
        return value;
    }
}
