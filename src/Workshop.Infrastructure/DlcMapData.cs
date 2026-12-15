using System.Text;

namespace Workshop.Infrastructure;

/// <summary>一个可选的无尽主图。BaseId 为端游提供区域和美术的来源，不改变主图编号。</summary>
internal sealed record MapDefinition(int Id, string Name, int X, int Y, int LayerFix, int BaseId,
    string Mechanic, string IntervalLabel, int Interval, string GainLabel, int Gain)
{
    public bool Native => BaseId != 1;

    // dungeon_element.args 中已核实的四组零件掉落和伊甸裂缝次数。保留端游原有的物品和加成公式。
    internal (int Element, int Monster, int Default)[] Parameters => Id switch
    {
        1003 => [(7601,6010,63), (7602,6011,30), (7603,6012,30), (7604,6013,35)],
        1004 => [(7001,6004,100), (7002,6005,60), (7003,6006,60), (7004,6007,60)],
        1008 => [(10001,6049,40), (10002,6050,100), (10004,6052,50), (10005,6053,50)],
        1011 => [(11033,0,5)],
        _ => []
    };
}

/// <summary>仅从本机读取核实过的表，按本轮解析缓存明文，不运行手游脚本。</summary>
internal static class DlcMapData
{
    internal static readonly MapDefinition[] Catalog =
    [
        new(1003, "蒸汽之都", 470, 3320, 37, 1003, "蒸汽机、零件和工程手册。可额外按击杀发放探索点。", "补给所需击杀", 10, "补给探索点", 0),
        new(1004, "阿瓦隆要塞", 240, 3508, 33, 1004, "阿瓦隆实验室、机甲与大炮。可额外按击杀恢复魔法。", "补给所需击杀", 10, "补给魔法", 0),
        new(1008, "埃拉西亚", 340, 3890, 40, 1005, "卫星、元件与魔法阵。可额外按层发放探索点。581 号首领无专用飞艇战配置。", "补给间隔层数", 5, "补给探索点", 0),
        new(1011, "伊甸之境", 332, 1599, 38, 1011, "伊甸机甲、主题轮换和主题首领。可额外按层恢复生命。", "补给间隔层数", 5, "补给生命", 0),
        new(1014, "斯多利卡", 125, 1460, 34, 1, "魂芯连消。击杀积攒魂芯，依次触发生命、魔法、探索点补给，首领直接消除一组。", "每组魂芯数", 4, "消除收益", 6),
        new(1024, "彼岸乐园", 588, 2780, 46, 1, "自然循环。每隔指定层数切换生长与凋零，下一阶段每次击杀分别回复生命或魔法。", "季节间隔层数", 5, "每次击杀回复", 2),
        new(1025, "观星回廊", 610, 3660, 46, 1, "点亮星座。每隔指定层数点亮一颗星，按已点亮数量恢复魔法。十二星集齐后重置，另获探索点。", "观星间隔层数", 3, "每颗星回复魔法", 2),
        new(1026, "九龙影城", 615, 1295, 46, 1, "拍摄剧本。每组击杀完成一场戏，首领结算已完成的场次，每场获得探索点。", "每场所需击杀", 5, "每场探索点", 12),
        new(1027, "沉眠小镇", 410, 1395, 46, 1, "梦境回响。击杀积攒回响，每隔指定层数唤醒，消耗回响恢复生命和魔法。", "唤醒间隔层数", 5, "每枚回响回复", 1)
    ];

    internal static string Name(int id) => Catalog.Single(m => m.Id == id).Name;

    internal static string? Locate(string? selected)
    {
        if (selected != null)
        {
            var dir = Path.GetFullPath(selected);
            if (File.Exists(dir)) return dir;
            foreach (string path in new[] { dir, Path.Combine(dir, "src/game"), Path.Combine(dir, "project/lua/src/game") })
                if (File.Exists(Path.Combine(path, "csv/dungeon_area.lua"))) return path;
            throw new InvalidDataException("请选含 csv 和 loc 的手游 src/game 目录或其解包根目录。");
        }
        string package = Path.Combine(AppContext.BaseDirectory, "地图.dlc");
        if (File.Exists(package)) return package;
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            var path = Path.Combine(dir.FullName, "手游/project/lua/src/game");
            if (File.Exists(Path.Combine(path, "csv/dungeon_area.lua"))) return path;
        }
        return null;
    }

    private static readonly UTF8Encoding Utf8 = new(false, true);
    [ThreadStatic] private static Dictionary<string, string>? tables;

    internal static T Reading<T>(Func<T> read)
    {
        var previous = tables;
        tables = [];
        try { return read(); }
        finally { tables = previous; }
    }

    internal static string Mobile(string mobileRoot, string file, string hash) =>
        Read(Path.Combine(mobileRoot, file), hash, false);

    internal static string Native(string root, string key, string hash) =>
        Read(Path.Combine(root, "src/game", key + ".luac"), hash, true);

    private static string Read(string path, string hash, bool native)
    {
        if (tables?.TryGetValue(hash, out var text) == true) return text;
        var bytes = LocalFiles.ReadFile(path);
        GameTables.Check(Path.GetFileName(path), bytes, hash);
        if (!native) text = Utf8.GetString(bytes);
        else
        {
            const string raw = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789\n,_ :{}()";
            const string plain = "vrpokeajlsuwxzytqnigfdcbmhQNIFCTSYRMHJBDAEGOKPLXWVZU5730428691,_ :().{}";
            var chars = Utf8.GetChars(bytes, 3, bytes.Length - 3);
            for (int i = 0; i < chars.Length; i++)
            {
                int index = raw.IndexOf(chars[i]);
                if (index >= 0) chars[i] = plain[index];
            }
            text = new string(chars);
        }
        tables?.Add(hash, text);
        return text;
    }
}
