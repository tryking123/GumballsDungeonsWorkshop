using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Workshop.Core;
using static Workshop.Infrastructure.TableDigits;

namespace Workshop.Infrastructure;

/// <summary>按迷宫元素和首领表查找共享的怪物配置，仅替换首领初始化规则下的基础属性。</summary>
internal static class MapBosses
{
    private const string Prefix = "([\"wigjj,sv\"]=";
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private static readonly Regex Stat = new("""\["(zc|gppgwe|gwwkbgwo|vdvtf)"\]=([0-9]{1,5})\n""");
    private sealed record Change(int Offset, int Length, EditField Field);

    public static EditTable Open(string root, byte[] bytes)
    {
        if (bytes.Length > 4_600_000) throw new InvalidDataException("怪物表大小异常。");
        string text = Utf8.GetString(bytes);
        if (text.Contains('\0')) throw new InvalidDataException("怪物表含有非法空字符。");
        var records = new List<(string Id, EditField[] Fields)>();
        var changes = new List<Change>();
        int offset = text.IndexOf(Prefix, StringComparison.Ordinal) + Prefix.Length;
        foreach (string row in text.Split(Prefix).Skip(1))
        {
            if (row.Contains("[\"srsp,bkif\"]=\"vkrtfdr,xdjj\"\n") ||
                row.Contains("[\"srsp,bkif\"]=\"vkrtfdr,jw,xdjj\"\n"))
            {
                // 固定版本的 14 行在基础属性前另有嵌套战斗效果，内含同名攻击字段。
                // 最后四项为 dbase 的直接属性。前面的嵌套字段仍参与整表摘要。
                var fields = new Dictionary<string, EditField>();
                foreach (Match match in Stat.Matches(row).TakeLast(4))
                {
                    var value = match.Groups[2];
                    string key = match.Groups[1].Value;
                    var (label, min, max) = key switch
                    {
                        "zc" => ("基础生命值", 1, 99999),
                        "gppgwe" => ("基础攻击", 0, 99999),
                        "gwwkbgwo" => ("命中", 0, 200),
                        _ => ("闪避", 0, 100)
                    };
                    var field = new EditField(label, Decode(value.Value), min: min, max: max);
                    if (!field.IsValid || !fields.TryAdd(key, field))
                        throw new InvalidDataException("首领属性无效。");
                    changes.Add(new(offset + value.Index, value.Length, field));
                }
                if (fields.Count == 4)
                    records.Add((row[..row.IndexOf('\n')], [fields["zc"], fields["gppgwe"], fields["gwwkbgwo"], fields["vdvtf"]]));
                else if (fields.Count != 0) throw new InvalidDataException("首领属性不完整。");
            }
            offset += row.Length + Prefix.Length;
        }
        if (records.Count != 273 || Hash(Replace(text, changes, mask: true)) !=
            "9f06482939af77cac9385acf3a7d3253405bab52603feac4db281ab8b7aea45d")
            throw new InvalidDataException("怪物表结构或版本不匹配。");

        var words = Regex.Matches(Localization(root), """\["(ydrjpfb|vkrtfdr,gbfg),([0-9]+),9"\]="([^"]*)""")
            .ToDictionary(m => (m.Groups[1].Value, m.Groups[2].Value), m => Decode(m.Groups[3].Value));
        var maps = References(root, words);
        var entries = new List<EditEntry>();
        foreach (var (id, fields) in records.OrderByDescending(r => maps.ContainsKey(r.Id)))
        {
            string title = $"{words[("ydrjpfb", id)]}  ·  {Decode(id)}";
            string info = "未找到直接关联的地图。";
            if (maps.TryGetValue(id, out var refs))
            {
                title += $"  ·  {refs.Keys.First()}";
                info = "关联地图  " + string.Join("、", refs.Select(p => p.Value.Count == 0
                    ? p.Key + "（元素引用）" : $"{p.Key}（首领槽 {string.Join("/", p.Value)}）"));
            }
            entries.Add(new(title, info + "\n所有使用该编号的地图都会受影响，同名但不同编号的配置各自独立。" +
                "这里列出静态引用。出场条件和楼层加成可能改变实战数值。", fields));
        }
        return new(entries, () => Replace(text, changes, mask: false));
    }

    private static byte[] Replace(string text, List<Change> changes, bool mask)
    {
        var result = new StringBuilder(text.Length);
        int start = 0;
        foreach (var c in changes)
        {
            if (!mask && !c.Field.Changed) continue;
            result.Append(text, start, c.Offset - start);
            result.Append(mask ? "\0" : Encode(c.Field.Value));
            start = c.Offset + c.Length;
        }
        result.Append(text, start, text.Length - start);
        return Utf8.GetBytes(result.ToString());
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
        string root, Dictionary<(string, string), string> words)
    {
        string area = Read(root, "dungeon_area", 242911, "f8db74d7fdb164a47a48f4c8fd1bc40ebb808480e1c9c110eadf6723f4f2b36c");
        string element = Read(root, "dungeon_element", 2649942, "896a458693acee3933946441e7d25d82e413374a362cbd2e93cc56f0f7de8b2a");
        string boss = Read(root, "dungeon_boss", 55519, "5a631433af0906c68b200243032d73ad50cd6606ab82945df0da061c0952f829");
        var parents = Regex.Matches(area,
            """\(\["sv"\]=([0-9]+)\n\["rgyf"\]=[^\n]+\n\["pocf"\]=[^\n]+\n\["cgbfrp,sv"\]=([0-9]+)\n""")
            .ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value);
        var links = new Dictionary<string, Dictionary<string, SortedSet<int>>>();
        void Add(string id, string map, int slot = 0)
        {
            string name = words.GetValueOrDefault(("vkrtfdr,gbfg", map), "地图");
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
            var match = Regex.Match(row, """\A([0-9]+)\n\["vkrtfdr"\]=([0-9]+)\n\["wigjj"\]=98\n""");
            if (!match.Success) continue;
            var ids = Regex.Match(row, """\["wigjj,sv"\]=([0-9]+|\([0-9\n]+\))""");
            if (!ids.Success) throw new InvalidDataException("地图首领元素缺少怪物编号。");
            var targets = ids.Groups[1].Value.Trim('(', ')', '\n').Split('\n');
            elements.Add(match.Groups[1].Value, targets);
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
