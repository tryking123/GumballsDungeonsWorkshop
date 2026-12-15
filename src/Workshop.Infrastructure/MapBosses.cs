using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Workshop.Core;
using static Workshop.Infrastructure.TableDigits;

namespace Workshop.Infrastructure;

/// <summary>一处可变值，位置相对去掉公共前缀后的记录。技能列表整段替换。</summary>
internal sealed record MonsterToken(int Start, int Length, EditField Field, Func<string, string> Encode)
{
    public IReadOnlyList<EditField> Fields { get; init; } = [Field];
}

/// <summary>迷宫怪物和首领共用同一张表。通过整表固定内容摘要及各项范围、引用验证后才能编辑。</summary>
internal static class MapBosses
{
    private const string Prefix = "([\"wigjj,sv\"]=";
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private static readonly Regex Rule = new("""\["srsp,bkif"\]="(?:vkrtfdr|fvfr),([^"]+)""");

    public static EditTable Open(string root, byte[] bytes)
    {
        if (bytes.Length > 5_500_000) throw new InvalidDataException("怪物表大小异常。");
        string text = Utf8.GetString(bytes);
        var rows = text.Split(Prefix);
        if (rows.Length != 4127 || text.Contains('\0') || rows.Any(row => row.Length > 4096))
            throw new InvalidDataException("怪物表格式不匹配。");

        string localization = Localization(root);
        var words = Regex.Matches(localization, """\["(ydrjpfb|vkrtfdr,gbfg|jesii),([0-9]+),9"\]="([^"]*)""")
            .ToDictionary(m => (m.Groups[1].Value, m.Groups[2].Value), m => Decode(m.Groups[3].Value));
        var maps = References(root, words, out var areas);
        var skills = new MonsterSkills(root, rows.Where(row => row.Contains("[\"srsp,bkif\"]=\"vkrtfdr,")), words, localization);
        var drops = new MonsterDrops(root, rows);
        var entries = new List<(int Id, EditEntry Entry)>();
        var edits = new Dictionary<int, List<MonsterToken>>();
        for (int i = 1; i < rows.Length; i++)
        {
            string row = rows[i];
            var rule = Rule.Match(row);
            if (!rule.Success) continue;
            int end = row.IndexOf('\n');
            if (end < 1) throw new InvalidDataException("怪物编号缺失。");
            string id = row[..end].Replace("f2", "333");
            bool eden = rule.Value.Contains("\"fvfr,");
            var mapIds = areas.GetValueOrDefault(id)?.Order().ToArray() ?? [];
            if (eden && !mapIds.Contains(1011)) continue;
            if (!int.TryParse(Decode(id), out int number)) throw new InvalidDataException("怪物编号无效。");
            string title = words.GetValueOrDefault(("ydrjpfb", id), "怪物（无中文名）") + $"  ·  {number}";
            string info = "未找到直接关联的地图。";
            if (maps.TryGetValue(id, out var refs))
            {
                title += $"  ·  {refs.Keys.First()}";
                info = "关联地图  " + string.Join("、", refs.Select(p => p.Value.Count == 0
                    ? p.Key : $"{p.Key}（首领槽 {string.Join("/", p.Value)}）"));
            }
            var tokens = new List<MonsterToken>();
            info += "\n地图按静态引用列出。同一编号的改动影响所有引用它的地图，楼层和特殊机制可能改变实战数值。";
            info += "\n" + MonsterStats.Read(row, rule.Groups[1], tokens);
            int skillStart = tokens.Count;
            info += "\n" + (eden ? "伊甸主题的技能与掉落由端游控制。" : skills.Read(row, tokens));
            int dropStart = tokens.Count;
            if (!eden) info += "\n" + drops.Read(row, tokens);
            for (int t = 0; t < tokens.Count; t++)
                foreach (var field in tokens[t].Fields)
                    field.Group = t < skillStart ? "基础与成长" : t < dropStart ? "技能" : "掉落与包裹";
            var fields = tokens.SelectMany(t => t.Fields).ToArray();
            if (fields.Any(f => !f.IsValid)) throw new InvalidDataException($"{title} 含有无效的怪物配置。");
            entries.Add((number, new EditEntry(title, info.TrimEnd(), fields)
            {
                IsBoss = rule.Groups[1].Value is "xdjj" or "jw,xdjj",
                MapIds = mapIds, Section = MapSection.Enemy
            }));
            tokens.Sort((a, b) => a.Start.CompareTo(b.Start));
            edits.Add(i, tokens);
        }
        if (entries.Count != 3972 || Hash(Render(mask: true)) !=
            "6f71edc37b405a76289fa5baa8ce42fd11fe98c39f92fb854152603725659b29")
            throw new InvalidDataException("怪物表结构或版本不匹配。");

        return new(entries.OrderBy(p => p.Id).Select(p => p.Entry).ToArray(), () => Render(mask: false));

        byte[] Render(bool mask)
        {
            var result = new StringBuilder(text.Length).Append(rows[0]);
            for (int i = 1; i < rows.Length; i++)
            {
                result.Append(Prefix);
                int start = 0;
                if (edits.TryGetValue(i, out var tokens))
                    foreach (var t in tokens)
                    {
                        if (!mask && !t.Fields.Any(f => f.Changed)) continue;
                        result.Append(rows[i], start, t.Start - start);
                        result.Append(mask ? "\0" : t.Encode(t.Field.Value));
                        start = t.Start + t.Length;
                    }
                result.Append(rows[i], start, rows[i].Length - start);
            }
            return Utf8.GetBytes(result.ToString());
        }
    }

    private static string Hash(byte[] data) => Convert.ToHexStringLower(SHA256.HashData(data));

    private static string Read(string root, string file, int length, string digest)
    {
        string path = Path.Combine(root, "src", "game", "csv", file + ".luac");
        if (!File.Exists(path) || new FileInfo(path).Length != length)
            throw new InvalidDataException($"缺少或无法识别 {file} 地图配置。");
        byte[] data = File.ReadAllBytes(path);
        if (Hash(data) != digest) throw new InvalidDataException($"{file} 地图配置版本不匹配。");
        return Utf8.GetString(data);
    }

    /// <summary>按怪物编号合并地图和首领槽。仅跟随显式引用，跳过脚本公式和动态迷宫。</summary>
    private static Dictionary<string, Dictionary<string, SortedSet<int>>> References(
        string root, Dictionary<(string, string), string> words, out Dictionary<string, HashSet<int>> areas)
    {
        string area = Read(root, "dungeon_area", 242911, "f8db74d7fdb164a47a48f4c8fd1bc40ebb808480e1c9c110eadf6723f4f2b36c");
        string element = Read(root, "dungeon_element", 2649942, "896a458693acee3933946441e7d25d82e413374a362cbd2e93cc56f0f7de8b2a");
        string boss = Read(root, "dungeon_boss", 55519, "5a631433af0906c68b200243032d73ad50cd6606ab82945df0da061c0952f829");
        Read(root, "monster_init", 8478, "f4202d75751c9409f992b065390c413f496735c2f05927afa22776413ba075de");
        var parents = Regex.Matches(area,
            """\(\["sv"\]=([0-9]+)\n\["rgyf"\]=[^\n]+\n\["pocf"\]=[^\n]+\n\["cgbfrp,sv"\]=([0-9]+)\n""")
            .ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value);
        var links = new Dictionary<string, Dictionary<string, SortedSet<int>>>();
        var idsByMonster = new Dictionary<string, HashSet<int>>();
        areas = idsByMonster;
        void Add(string id, string map, int slot = 0)
        {
            int number = int.Parse(Decode(map));
            if (!idsByMonster.TryGetValue(id, out var ids)) idsByMonster.Add(id, ids = []);
            ids.Add(number);
            string name = words.GetValueOrDefault(("vkrtfdr,gbfg", map),
                DlcMapData.Catalog.FirstOrDefault(m => m.Id == number)?.Name ?? "地图");
            if (parents.TryGetValue(map, out var parent) && parent != "3" &&
                words.TryGetValue(("vkrtfdr,gbfg", parent), out var main))
                name = main + " / " + name;
            name += " " + Decode(map);
            if (!links.TryGetValue(id, out var refs)) links[id] = refs = [];
            if (!refs.TryGetValue(name, out var slots)) refs[name] = slots = [];
            if (slot > 0) slots.Add(slot);
        }

        var elements = new Dictionary<string, string[]>();
        foreach (string row in Regex.Split(element, """\(\["sv"\]=(?=[0-9f]+\n\["vkrtfdr"\])"""))
        {
            var match = Regex.Match(row, """\A([0-9f]+)\n\["vkrtfdr"\]=([0-9]+)\n\["wigjj"\]=(98|5)\n""");
            if (!match.Success) continue;
            // args.bonus 中的 class_id 指向掉落物。怪物身份取自 dbase。
            int start = row.IndexOf("[\"vxgjf\"]=(", StringComparison.Ordinal);
            if (start < 0) continue;
            var ids = Regex.Match(row[start..], """\["wigjj,sv"\]=([0-9f]+|\([0-9f\n]+\))\n""");
            if (!ids.Success) continue; // 脚本生成的怪物没有固定编号。
            var targets = ids.Groups[1].Value.Trim('(', ')', '\n').Replace("f2", "333").Split('\n');
            if (match.Groups[3].Value == "98") elements.Add(match.Groups[1].Value, targets);
            foreach (string id in targets) Add(id, match.Groups[2].Value);
        }
        foreach (Match match in Regex.Matches(boss,
            """\(\["sv"\]=([0-9]+)\n\["xdjj,tbsv"\]=[^\n]+\n\["xdjj,fify"\]=\(([0-9\n]+)\)"""))
        {
            int slot = 0;
            foreach (string key in match.Groups[2].Value.TrimEnd('\n').Split('\n'))
            {
                slot++;
                if (elements.TryGetValue(key, out var ids))
                    foreach (string id in ids) Add(id, match.Groups[1].Value, slot);
            }
        }
        return links;
    }
}
