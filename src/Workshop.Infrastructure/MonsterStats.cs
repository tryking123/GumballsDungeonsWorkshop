using System.Globalization;
using System.Text.RegularExpressions;
using Workshop.Core;
using static Workshop.Infrastructure.TableDigits;

namespace Workshop.Infrastructure;

/// <summary>读取直接基础属性，转配使用相同输入字段的迷宫成长规则。</summary>
internal static class MonsterStats
{
    private static readonly Regex Stat = new(
        """\["(zc|gppgwe|gwwkbgwo|vdvtf|vfgpz,fmc|bgre)"\]=(-?[0-9]{1,6}(?:\}[0-9]{1,2}|f[240])?)\n""");
    private static readonly Dictionary<string, string> Rules = new()
    {
        ["rdbygi"] = "普通成长", ["rdbygi5"] = "普通成长（含阶位计算）",
        ["jcfwsgi"] = "特殊成长", ["xdjj"] = "首领成长", ["jw,xdjj"] = "飞艇首领成长",
        ["jeo"] = "天空战", ["jisyf"] = "冈布奥", ["jisyf5"] = "冈布奥（含阶位计算）",
        ["gkvsfrwf"] = "观众", ["ydrjpfb"] = "伊甸主题成长"
    };
    private static readonly string[] Ordinary = [Rules["rdbygi"], Rules["jcfwsgi"]];
    private static readonly string[] Ranked = [.. Ordinary, Rules["rdbygi5"]];

    public static string Read(string row, Group rule, List<MonsterToken> tokens)
    {
        if (!Rules.TryGetValue(rule.Value, out string? name)) throw new InvalidDataException("未知的怪物成长规则。");
        int start = row.IndexOf("[\"vxgjf\"]=(", StringComparison.Ordinal);
        int end = row.IndexOf("[\"cgwegtf\"]=", StringComparison.Ordinal);
        if (start < 0 || end < start) throw new InvalidDataException("缺少怪物属性配置。");
        var stats = new Dictionary<string, Group>();
        for (var m = Stat.Match(row, start, end - start); m.Success; m = m.NextMatch())
        {
            var before = row.AsSpan(start, m.Index - start);
            // 嵌套战斗效果包含同名攻击字段，仍参与固定内容摘要。
            if (before.Count('(') - before.Count(')') == 1 && !stats.TryAdd(m.Groups[1].Value, m.Groups[2]))
                throw new InvalidDataException("怪物属性重复。");
        }

        bool basic = stats.TryGetValue("zc", out var hp) && hp.Value != "3" && !hp.Value.StartsWith('-');
        bool boss = rule.Value is "xdjj" or "jw,xdjj";
        if (basic)
        {
            Add("zc", "基础生命值", 1, boss ? 99999 : 999999, !boss);
            Add("gppgwe", "基础攻击", 0, 99999, !boss);
        }
        Add("gwwkbgwo", "命中", 0, 200);
        Add("vdvtf", "闪避", 0, 100);
        Add("vfgpz,fmc", "死亡经验值", 1, 9999);

        string note = row.Contains("[\"usm,srsp,gppbsx\"]") || row.Contains("[\"rdp,srsp,zc\"]") ||
            row.Contains("[\"strdbf,krbfgi,srsp\"]") ? "此编号另有专用初始化设置，可能覆盖基础属性。" : "";
        if (basic && (rule.Value is "rdbygi" or "rdbygi5" or "jcfwsgi") &&
            (rule.Value != "rdbygi5" || stats.ContainsKey("bgre")) &&
            (row.Contains("[\"ydrjpfb,pocf\"]=9\n") || row.Contains("[\"ydrjpfb,pocf\"]=5\n")))
        {
            var choice = new EditField("成长规则", name, stats.ContainsKey("bgre") ? Ranked : Ordinary);
            tokens.Add(new(rule.Index, rule.Length, choice, value => Rules.First(p => p.Value == value).Key));
            return note + "普通与特殊成长使用不同的生命、攻击公式。含阶位的规则额外计算阶位。具体倍率和适用楼层待游戏验证。";
        }
        return $"成长规则（只读）  {name}。" + note + (basic ? "" : "生命与攻击缺失或使用特殊值，保持原样。");

        void Add(string key, string label, int min, int max, bool fractional = false)
        {
            if (!stats.TryGetValue(key, out var group)) return;
            string raw = Decode(group.Value).Replace('}', '.').Replace('f', 'E');
            if (!decimal.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var n))
                throw new InvalidDataException("无法识别怪物属性。");
            var field = new EditField(label, n.ToString(CultureInfo.InvariantCulture),
                min: min, max: max, allowDecimal: fractional);
            tokens.Add(new(group.Index, group.Length, field, value => Encode(value.Replace('.', '}'))));
        }
    }
}
