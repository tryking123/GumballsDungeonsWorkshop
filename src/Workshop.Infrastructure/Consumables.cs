using System.Text.RegularExpressions;
using Workshop.Core;
using static Workshop.Infrastructure.TableDigits;

namespace Workshop.Infrastructure;

/// <summary>局外喂食配置。仅开放已有的属性与出战探索点，保留技能等级及效果槽位。</summary>
internal static class Consumables
{
    private static readonly Regex Effect = new(@"\((533|563)\n""([^""]+)""\n([0-9]{1,3})\n-9\n\)");
    // 各上限取该版喂食表中对应属性的最大值。
    private static readonly Dictionary<string, (string Label, int Max)> Stats = new()
    {
        ["ygm,zc"] = ("生命上限", 80),
        ["ygm,yc"] = ("魔法上限", 60),
        ["gppgwe"] = ("攻击", 4),
        ["ygtsw"] = ("魔力", 4)
    };
    private static readonly Dictionary<string, string> Keys = Stats.ToDictionary(p => p.Value.Label, p => p.Key);
    private static readonly string[] Options = Keys.Keys.ToArray();

    public static EditTable Open(string root, byte[] bytes) =>
        InventoryItems.Parse(root, bytes, 39, "77d753acd811d47181772a03efa8c49a1d1e4ac08404bc2ad6a0cf2ca17a159f",
            Read, Check);

    private static string Read(string row, List<InventoryItems.Token> tokens)
    {
        int slot = 0;
        foreach (Match match in Effect.Matches(row))
        {
            var target = match.Groups[2];
            var number = match.Groups[3];
            if (match.Groups[1].Value == "563" && target.Value == "jfgbwz,cdsrp")
            {
                tokens.Add(new(number, new EditField("出战探索点", Decode(number.Value), min: 1, max: 200), Encode));
                continue;
            }
            if (match.Groups[1].Value != "533" || !Stats.TryGetValue(target.Value, out var stat))
                throw new InvalidDataException("喂食效果不在支持范围内。");
            var label = $"喂食属性 {++slot}";
            var choice = new EditField(label, stat.Label, Options);
            var amount = new EditField(label + " · 增加值", Decode(number.Value), min: 1);
            amount.SetLimitFrom(choice, name => Keys.TryGetValue(name, out var key) ? Stats[key].Max : 0);
            tokens.Add(new(target, choice, name => Keys[name]));
            tokens.Add(new(number, amount, Encode));
        }
        string description = "影响使用该食物的所有冈布奥。更换属性后请核对增加值。已喂食的加成是否重新计算尚未验证。";
        if (row.Contains("(593\n", StringComparison.Ordinal))
            description += "\n只读效果  专属技能等级 +1";
        return description;
    }

    private static void Check(EditEntry entry)
    {
        var selected = entry.Fields.Where(f => f.Options != null).Select(f => f.Value);
        if (selected.Distinct().Count() != selected.Count())
            throw new InvalidDataException($"{entry.Title} 的喂食属性重复，请选择不同的属性。");
    }
}
