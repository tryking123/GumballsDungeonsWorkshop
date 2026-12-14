using System.Security.Cryptography;
using System.Text.Json;
using Workshop.Core;

namespace Workshop.Infrastructure;

/// <summary>打包脚本和工坊使用同一份发布清单，下载的文件不能自行声明可信摘要。</summary>
internal static class ReleaseDlc
{
    internal static IReadOnlyDictionary<string, string> Files { get; } = Load();

    private static Dictionary<string, string> Load()
    {
        using var stream = typeof(ReleaseDlc).Assembly.GetManifestResourceStream("ReleaseDlc.json")
            ?? throw new InvalidDataException("缺少 DLC 发布清单。");
        return JsonSerializer.Deserialize<Dictionary<string, string>>(stream)
            ?? throw new InvalidDataException("无法读取 DLC 发布清单。");
    }

    internal static bool Matches(string path, string hash) =>
        Convert.ToHexStringLower(SHA256.HashData(LocalFiles.ReadFile(path))) == hash;
}

/// <summary>只接受与工坊版本匹配的世界树差异包。</summary>
internal sealed record DlcPackage(int Version, DlcHero[] Heroes)
{
    private const string FileName = "世界树.dlc";

    internal static string Locate()
    {
        string cached = Path.Combine(OnlineUpdates.DlcDirectory, FileName);
        if (File.Exists(cached))
        {
            // 单独下载的副本损坏时仍可读取便携包中的原件。
            try { if (ReleaseDlc.Matches(cached, ReleaseDlc.Files[FileName])) return cached; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException) { }
        }
        string adjacent = Path.Combine(AppContext.BaseDirectory, FileName);
        if (File.Exists(adjacent)) return adjacent;
        // 源码运行、bin/latest 和本地便携包都可以直接使用同一份本机数据。
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            string candidate = Path.Combine(dir.FullName, "手游", "file", FileName);
            if (File.Exists(candidate)) return candidate;
        }
        throw new FileNotFoundException("未找到世界树.dlc。请完整解压便携包，或通过“在线更新”获取最新 DLC。");
    }

    internal static DlcHero[] Read(string path)
    {
        var bytes = LocalFiles.ReadFile(path);
        GameTables.Check("世界树 DLC 数据包", bytes, ReleaseDlc.Files[FileName]);
        var package = JsonSerializer.Deserialize<DlcPackage>(bytes);
        if (package is not { Version: 1, Heroes.Length: 264 }
            || package.Heroes.DistinctBy(h => h.Id).Count() != package.Heroes.Length
            || package.Heroes.Any(h => !DlcHero.Camps.Contains(h.Camp)))
            throw new InvalidDataException("DLC 角色、阵营或数据版本不符。");
        return package.Heroes;
    }
}
