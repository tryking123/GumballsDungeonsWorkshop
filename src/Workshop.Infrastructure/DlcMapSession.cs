using System.Text;
using System.Text.Json;
using Workshop.Core;
using Map = Workshop.Infrastructure.DlcMapMount.Map;

namespace Workshop.Infrastructure;

public sealed record DlcMapInfo(int Id, string Name, bool Imported, bool Available, string Category,
    string Location, string Mechanic, string Enemies, string Goals)
{
    public string Title => $"{Name}  ·  DLC {Id}";
    public string Status => Imported ? "已导入" : Available ? "可导入" : "需手游数据";
    public bool Selectable => Available && !Imported;
    public bool Matches(string search) => search.Split(' ', StringSplitOptions.RemoveEmptyEntries)
        .All(s => $"{Title} {Category} {Mechanic} {Enemies} {Goals}".Contains(s, StringComparison.OrdinalIgnoreCase));
}

/// <summary>地图入口、规则和新增敌人共用一个配置快照。端游已有敌人仍引用原怪物表。</summary>
public sealed class DlcMapSession
{
    private readonly string root;
    private readonly LocalFiles files;
    private readonly byte[] original;
    private readonly DlcMapMount mount;
    private readonly Map[] installed;
    private readonly bool damaged;
    private readonly Dictionary<int, Map> catalog = [];
    private byte[]? monster;
    public IReadOnlyList<DlcMapInfo> Maps { get; private set; } = [];
    public IReadOnlyList<LocalBackup> Backups => files.Backups();
    public IReadOnlySet<int> Imported => installed.Select(m => m.Id).ToHashSet();

    /// <summary>生成本机自用的五图数据包。只含校验过的默认配置，排除运行脚本与个人修改。</summary>
    public static byte[] CreatePackage(string root, string mobileDirectory) => DlcMapData.Reading(() =>
    {
        var mobile = DlcMapData.Locate(mobileDirectory);
        if (!Directory.Exists(mobile)) throw new InvalidDataException("请选择 M143679 解包目录。");
        var mount = new DlcMapMount(root, new LocalFiles(root, "dungeon").Read());
        var profiles = DlcMapData.Catalog.Where(m => !m.Native)
            .ToDictionary(m => m.Id, m => mount.Create(m, mobile).Profile!);
        return JsonSerializer.SerializeToUtf8Bytes(profiles);
    });

    public static DlcMapSession Open(string root, string? directory = null) =>
        DlcLog.Run("读取地图 DLC", () => DlcMapData.Reading(() =>
        {
            var files = new LocalFiles(root, "dungeon");
            var session = new DlcMapSession(root, files, files.Read());
            session.LoadCatalog(DlcMapData.Locate(directory));
            return session;
        }));

    internal DlcMapSession(string root, LocalFiles files, byte[] original, bool restoreOnly = false)
    {
        this.root = root;
        this.files = files;
        this.original = original;
        mount = new(root, original);
        damaged = restoreOnly;
        installed = restoreOnly ? [] : DlcMapData.Reading(() => mount.Read(original));
    }

    public static DlcPreview PreviewReset(string root)
    {
        var files = new LocalFiles(root, "dungeon");
        var current = files.Read();
        var session = new DlcMapSession(root, files, current, restoreOnly: true);
        return session.Prepare(session.mount.Recover(current), null, "恢复迷宫原表");
    }

    internal EditTable Editor() => new(installed.SelectMany(m => m.Entries).ToArray(), () => mount.Render(installed));

    private void LoadCatalog(string? mobile)
    {
        CheckDependencies();
        monster = new LocalFiles(root, "monster").Read();
        var enemies = MapBosses.Open(root, monster).Entries;
        Dictionary<int, byte[]>? profiles = null;
        string? packageError = null;
        if (File.Exists(mobile))
        {
            try
            {
                var bytes = LocalFiles.ReadFile(mobile);
                if (bytes.Length > 2_000_000) throw new InvalidDataException("地图数据包过大。");
                profiles = JsonSerializer.Deserialize<Dictionary<int, byte[]>>(bytes);
                if (profiles == null || !profiles.Keys.Order().SequenceEqual(DlcMapData.Catalog.Where(d => !d.Native).Select(d => d.Id)))
                    throw new InvalidDataException("地图数据包清单不完整。");
            }
            catch (Exception ex) when (ex is JsonException or InvalidDataException or IOException or UnauthorizedAccessException)
            {
                packageError = "无法校验地图数据包，请重新选择匹配的地图.dlc 或解包目录。";
            }
        }
        var list = new List<DlcMapInfo>();
        foreach (var def in DlcMapData.Catalog)
        {
            var map = installed.SingleOrDefault(m => m.Id == def.Id);
            bool imported = map != null;
            string kind = def.Native ? "端游已有规则" : "手游数据 · 端游适配";
            string location = $"主地图 ({def.X}, {def.Y})";
            if (map == null)
            {
                try
                {
                    if (!def.Native && packageError != null) throw new InvalidDataException(packageError);
                    map = !def.Native && profiles != null ? mount.FromPackage(def, profiles[def.Id]) : mount.Create(def, mobile);
                }
                catch (Exception ex) when (!def.Native && ex is InvalidDataException or IOException or UnauthorizedAccessException)
                {
                    list.Add(new(def.Id, def.Name, false, false, kind, location, def.Mechanic, ex.Message, ""));
                    continue;
                }
            }
            catalog.Add(def.Id, map);
            var fields = map.Area.Fields;
            location = $"主地图 ({fields[0].Value}, {fields[1].Value})  ·  楼层修正 {fields[2].Value}  ·  直接进入无尽";
            var units = def.Native ? enemies.Where(e => e.MapIds.Contains(def.Id)).ToArray() : map.Enemies;
            string goals = string.Join("\n", map.Dp.Select(Goal));
            list.Add(new(def.Id, def.Name, imported, true, kind, location, def.Mechanic, DescribeEnemies(units),
                $"{map.Dp.Length} 项  ·  共 {map.Dp.Sum(e => int.Parse(e.Fields[3].Value))} DP\n{goals}"));
        }
        Maps = list;
    }

    private static string DescribeEnemies(EditEntry[] units)
    {
        string Names(bool boss) => string.Join("、", units.Where(e => e.IsBoss == boss)
            .Select(e => e.Title.Split("  ·  ")[0]).Distinct());
        var count = units.Count(e => e.IsBoss);
        return $"怪物 {units.Length - count} 条  ·  {Names(false)}\nBoss {count} 条  ·  {Names(true)}";
    }

    private static string Goal(EditEntry entry)
    {
        var f = entry.Fields;
        string condition = f[0].Value switch
        {
            "通关指定层" => $"通关第 {f[1].Value} 层",
            "到达指定层" => $"到达第 {f[1].Value} 层",
            _ => f[0].Value
        };
        return $"{entry.Title.Split("  ·  ", 2)[^1]} → {condition} × {f[2].Value}（{f[3].Value} DP）";
    }

    public DlcPreview Preview(int[] ids)
    {
        if (ids.Length == 0 || ids.Distinct().Count() != ids.Length ||
            ids.Any(id => !catalog.ContainsKey(id) || Imported.Contains(id)))
            throw new InvalidDataException("请选择尚未导入且数据完整的地图，不可重复选择。");
        return Prepare(mount.Render([.. installed, .. ids.Select(id => catalog[id])]), null, "导入地图");
    }

    public DlcPreview PreviewRestore(LocalBackup backup) =>
        Prepare(files.ReadBackup(backup), backup, "恢复地图");

    internal DlcPreview PreviewEdit(byte[] updated) => Prepare(updated, null, "编辑地图");

    private DlcPreview Prepare(byte[] updated, LocalBackup? backup, string action)
    {
        if (updated.AsSpan().SequenceEqual(original)) throw new InvalidOperationException("与当前配置相同，无需写入。");
        var next = DlcMapData.Reading(() => mount.Read(updated));
        if (next.Length > 0) CheckDependencies();
        var summary = new StringBuilder();
        summary.AppendLine($"目标文件  {files.Target}");
        if (damaged) summary.AppendLine("已核对原表摘要。将先备份再整体替换当前文件，移除原表之后的全部内容，包括手动追加的修改。");
        else summary.AppendLine($"地图 DLC  {installed.Length} → {next.Length} 张，安装目录内所有账号共用。");
        if (backup != null) summary.AppendLine($"恢复来源  {backup.Display}\n{backup.Path}");
        summary.AppendLine("请先结束探索、备份存档并退出游戏和 Steam。恢复整张地图配置不会回退已结算的进度，也不会还原原生怪物表。");
        summary.AppendLine("仅开放无尽。端游缺少的剧情、专用建筑和技能未完整移植，改编图使用端游场景及替代规则。游戏内效果待实测。");
        foreach (var removed in installed.Where(m => next.All(n => n.Id != m.Id)))
            summary.AppendLine($"－ {removed.Area.Title}");
        foreach (var map in next)
        {
            var old = installed.SingleOrDefault(m => m.Id == map.Id);
            if (old == null)
            {
                var info = Maps.SingleOrDefault(m => m.Id == map.Id);
                summary.AppendLine($"\n＋ {map.Area.Title}  ·  ({map.Area.Fields[0].Value}, {map.Area.Fields[1].Value})");
                summary.AppendLine(map.Definition.Mechanic);
                if (!map.Definition.Native) summary.AppendLine(DescribeEnemies(map.Enemies));
                else summary.AppendLine(info?.Enemies ?? "怪物与首领引用当前端游怪物表。");
                summary.AppendLine($"共 {map.Dp.Length} 项 DP");
                foreach (var e in map.Dp.Where(e => e.Fields[0].Value != "端游原条件")) summary.AppendLine(Goal(e));
            }
            else
            {
                foreach (var (before, after) in old.Entries.Zip(map.Entries))
                    foreach (var (a, b) in before.Fields.Zip(after.Fields))
                        if (a.Original != b.Original)
                            summary.AppendLine($"{before.Title} · {a.Label}  {a.Original} → {b.Original}");
            }
        }
        return new DlcPreview(action, summary.ToString(), updated, () => files.Apply(original, updated, data =>
        {
            DlcMapData.Reading(() => mount.Read(data));
            if (next.Length == 0) return;
            CheckDependencies();
            if (monster != null && !new LocalFiles(root, "monster").Read().AsSpan().SequenceEqual(monster))
                throw new IOException("怪物表已变化，请重新读取并核对地图。");
        }, backup));
    }

    private void CheckDependencies()
    {
        foreach (var (file, hash) in Dependencies)
            GameTables.Check(file, LocalFiles.ReadFile(Path.Combine(root, "src/game", file + ".luac")), hash);
    }

    private static readonly (string File, string Hash)[] Dependencies =
    [
        ("formula/CALC_DUNGEON_ELEMENT_ATTRIB", "12070c672b1bb35a3603362bccbadf04ca948cb82aba818c10ff0b391928ee10"),
        ("logic/startLogic", "e0ee59c16448e3bd6d27c9f5e62443a27e666f5c4f24c167790c3bfdeb7b0491"),
        ("logic/module/DungeonM", "1ae2b7799d6ed12987efc04e269043624d9ae1f0116de79968793889a7336241"),
        ("logic/module/DungeonAreaM", "3533596083ca69a6cef8137a380f39ab564a97532dc1e18faf57ecc289d7db88"),
        ("logic/module/DungeonBossM", "6c9610e1d3d4f8e2ef911ef8101d63a3572b009fd12b84d45258c79a1308777a"),
        ("logic/module/MonsterM", "1dc8183f20eaa912b64664f2cbeae5304bcdbf86c156169182badd1495f198a9"),
        ("logic/module/AchievementM", "7a60fcf9e13f4167097ed2982c46fd79699f6a0ed2b6418a194a47bb5a74affc"),
        ("ui/form/main/UIMainMap", "0f3de561bba276af894937e586bc1601ad852b7c1c911c898a8297b4f5dfd748"),
        ("csv/dungeon_area", "f8db74d7fdb164a47a48f4c8fd1bc40ebb808480e1c9c110eadf6723f4f2b36c"),
        ("csv/dungeon_boss", "5a631433af0906c68b200243032d73ad50cd6606ab82945df0da061c0952f829"),
        ("csv/dungeon_element", "896a458693acee3933946441e7d25d82e413374a362cbd2e93cc56f0f7de8b2a"),
        ("csv/dungeon_theme", "0d0392e137e685e4d824061a26c979e64e0c883bbcdc80fdccb0e54ccb8c2a84"),
        ("csv/dungeon_theme_boss", "11aadb558b755302f390b13a511d86f9058ab187f87a8373c847220f504c8a50"),
        ("csv/achievement", "7cb7490ffcf0ea024fb255a95ffb6626734974701163490d45e533f17c5c3964"),
        ("csv/achievement_bonus", "0736f0e9a5f2884a6ed4de07321910591193bdaee8e260f07d920f18f6acbe8d")
    ];
}
