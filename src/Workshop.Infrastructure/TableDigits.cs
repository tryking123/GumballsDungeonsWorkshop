using System.Security.Cryptography;
using System.Text;

namespace Workshop.Infrastructure;

/// <summary>只转换已经识别的字段，避免误改文件内的标识符或表达式。</summary>
internal static class TableDigits
{
    private const string Map = "5730428691";
    public static string Decode(string value) =>
        new(value.Select(c => char.IsAsciiDigit(c) ? Map[c - '0'] : c).ToArray());

    public static string Encode(string value) =>
        new(value.Select(c => char.IsAsciiDigit(c) ? (char)('0' + Map.IndexOf(c)) : c).ToArray());

    public static string Localization(string root)
    {
        var file = Path.Combine(root, "src", "game", "loc", "csv_loc_zh.luac");
        if (new FileInfo(file).Length != 7915909) throw new InvalidDataException("不支持的中文词条文件。");
        var data = File.ReadAllBytes(file);
        if (Convert.ToHexStringLower(SHA256.HashData(data)) !=
            "581113ffe81cbe662e5c654a2647cb34ac5a1b5333d27dfcfa1a36ab07031a09")
            throw new InvalidDataException("中文词条版本不匹配。");
        return Encoding.UTF8.GetString(data);
    }
}
