using System.Text;
using System.Text.RegularExpressions;
using Workshop.Core;
using static Workshop.Infrastructure.TableDigits;

namespace Workshop.Infrastructure;

/// <summary>仅调整现有装备效果中的正整数加值，保留阶位、套装和其他效果。</summary>
internal static class Equipment
{
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private const string Prefix = "([\"wigjj,sv\"]=";
    private static readonly Regex Amount = new(
        """(?<head>\((?:533\n"(?<stat>gppgwe|ygtsw|ygm,zc|ygm,yc|vfufrjf|gwwkbgwo|vdvtf)"|532\n"(?<floor>zc|yc|jfgbwz,cdsrp)"|456\n9)\n)(?<number>[0-9]{1,4})(?=\n-9\n\))""");

    public static EditTable Open(string root, byte[] bytes)
    {
        string text = Utf8.GetString(bytes);
        if (text.Contains('\0')) throw new InvalidDataException("装备表含有非法空字符。");
        string skeleton = Amount.Replace(text, m => m.Groups["head"].Value + "\0");
        GameTables.Check("装备", Utf8.GetBytes(skeleton),
            "f6c83b204fe383139c4fc01ec2ee54030e3a675f59d9eebdb38ec37efd92c06b");
        GameTables.Check("效果定义", GameTables.Dependency(root, "prop"),
            "f2f56340161ac128d8eadf03710407422d84d137ab2ca9571cbcf0f8a6d1a618");

        var names = Regex.Matches(Localization(root), """\["spfy,([0-9]+),9"\]="([^"]*)""")
            .ToDictionary(m => m.Groups[1].Value, m => Decode(m.Groups[2].Value).Replace("Tfpfb", "Peter"));
        string[] rows = text.Split(Prefix);
        var entries = new List<EditEntry>();
        foreach (string row in rows.Skip(1))
        {
            // 两条编号使用科学计数法，中文词条以完整整数为键。
            string id = row[..row.IndexOf('\n')] switch { "6f2" => "6333", "9f4" => "93333", var raw => raw };
            string rank = Decode(Regex.Match(row, """\["bgre"\]=([0-9]+)""").Groups[1].Value);
            var fields = Amount.Matches(row).Select(CreateField).ToArray();
            if (!names.TryGetValue(id, out string? name) || fields.Any(f => !f.IsValid))
                throw new InvalidDataException($"装备 {Decode(id)} 的名称或加值无效。");
            string hint = row.Contains("\n[\"pocf\"]=99\n", StringComparison.Ordinal)
                ? "要改局外证书带来的出战加成，请到「道具 · 证书累计加成」按冈布奥类型和阶位编辑。实测只改这里的冒险者之证Ⅰ，新档魔法上限没有改变。"
                : "调整该编号装备已有的加值。阶位、负面效果、套装及其他规则保持不变。";
            entries.Add(new($"{name}  ·  {Decode(id)}", $"{rank} 阶装备。"
                + (fields.Length == 0 ? "没有可编辑的效果。" : hint), fields));
        }

        return new(entries, () =>
        {
            var result = (string[])rows.Clone();
            for (int i = 0; i < entries.Count; i++)
            {
                var fields = entries[i].Fields;
                if (!fields.Any(f => f.Changed)) continue;
                int index = 0;
                result[i + 1] = Amount.Replace(rows[i + 1], m =>
                    m.Groups["head"].Value + Encode(fields[index++].Value));
            }
            return Utf8.GetBytes(string.Join(Prefix, result));
        });
    }

    private static EditField CreateField(Match match)
    {
        string value = Decode(match.Groups["number"].Value);
        string stat = match.Groups["stat"].Value;
        if (stat.Length != 0)
            return new(GameTables.Attribute(stat) + "加值", value, min: 1,
                max: stat is "vdvtf" or "gwwkbgwo" ? 100 : 9999);
        string floor = match.Groups["floor"].Value;
        if (floor.Length != 0)
            return new((floor == "jfgbwz,cdsrp" ? "每层获得" : "每层恢复") + GameTables.Attribute(floor),
                value, min: 1, max: 9999);
        return new("每层侦测敌人数", value, min: 1, max: 30);
    }
}
