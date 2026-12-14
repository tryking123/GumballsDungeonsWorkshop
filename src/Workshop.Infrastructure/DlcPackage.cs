using System.Text.Json;
using Workshop.Core;

namespace Workshop.Infrastructure;

/// <summary>只接受本机已审查的手游差异包，不从游戏目录加载任意脚本。</summary>
internal sealed record DlcPackage(int Version, DlcHero[] Heroes)
{
    private const string FileName = "世界树.dlc";
    private const string Hash = "d244179ce7e5f3e64de5cbb5bbec888c8c539de729b5659171668c67bbe9d00d";

    internal static string Locate()
    {
        string adjacent = Path.Combine(AppContext.BaseDirectory, FileName);
        if (File.Exists(adjacent)) return adjacent;
        // 源码运行、bin/latest 和本地便携包都可以直接使用同一份本机数据。
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            string candidate = Path.Combine(dir.FullName, "手游", "file", FileName);
            if (File.Exists(candidate)) return candidate;
        }
        throw new FileNotFoundException("未找到世界树.dlc。请选择本机差异包，或将其放在工坊程序旁。");
    }

    internal static DlcHero[] Read(string path)
    {
        var bytes = LocalFiles.ReadFile(path);
        GameTables.Check("世界树 DLC 数据包", bytes, Hash);
        var package = JsonSerializer.Deserialize<DlcPackage>(bytes);
        if (package is not { Version: 1, Heroes.Length: 264 }
            || package.Heroes.DistinctBy(h => h.Id).Count() != package.Heroes.Length
            || package.Heroes.Any(h => !DlcHero.Camps.Contains(h.Camp)))
            throw new InvalidDataException("DLC 角色、阵营或数据版本不符。");
        return package.Heroes;
    }
}
