using System.Text.RegularExpressions;
using Workshop.Core;
using static Workshop.Infrastructure.TableDigits;

namespace Workshop.Infrastructure;

/// <summary>迷宫道具的使用效果。仅编辑顶层固定奖励或对敌伤害，保留条件分支和附带状态。</summary>
internal static class UsableItems
{
    private static readonly Regex Damage = new(@"\[""vgygtf""\]=([0-9]{1,4}|[92]f2)\n");
    private static readonly Regex Bonus = new(@"\[""xdrkj""\]=\((?:[^()]|\([^()]*\))*\)");
    private static readonly Regex Value = new(@"\(5\n""([^""]+)""\n([0-9]{1,4}|[92]f2)\n\)");
    private static readonly Dictionary<string, (string Label, int Max)> Stats = new()
    {
        ["gppgwe"] = ("攻击", 550), ["ygtsw"] = ("魔力", 250),
        ["ygm,zc"] = ("生命上限", 1000), ["ygm,yc"] = ("魔法上限", 300)
    };
    private static readonly Dictionary<string, string> Keys = Stats.ToDictionary(p => p.Value.Label, p => p.Key);
    private static readonly string[] Choices = Keys.Keys.ToArray();
    private static readonly Dictionary<string, (string Label, int Max)> Rewards = new()
    {
        ["zc"] = ("生命恢复", 9999), ["isysp,zc"] = ("生命恢复", 500), ["isysp,yc"] = ("魔法恢复", 100),
        ["cfb,zc"] = ("生命恢复（%）", 100), ["cfb,yc"] = ("魔法恢复（%）", 100),
        ["cfb,gppgwe"] = ("攻击提升（%）", 20), ["cfb,ygtsw"] = ("魔力提升（%）", 20),
        ["cfb,ygm,zc"] = ("生命上限提升（%）", 5), ["cfb,ygm,yc"] = ("魔法上限提升（%）", 5),
        ["vdvtf"] = ("闪避提升（%）", 15), ["jesii,frfbto"] = ("专属技能能量恢复", 100),
        ["jfgbwz,cdsrp"] = ("获得探索点", 1500), ["tfy"] = ("获得钻石", 10)
    };

    public static EditTable Open(string root, byte[] bytes) =>
        InventoryItems.Parse(root, bytes, 3664, "38b539615e61854a6344f24f0a38c97d00081e5886aabe91484b6123820b60af",
            Read, Check);

    private static string Read(string row, List<InventoryItems.Token> tokens)
    {
        int end = row.IndexOf("[\"vxgjf\"]=", StringComparison.Ordinal);
        if (end < 0) throw new InvalidDataException("道具使用条件缺失。");
        if (row.Contains("[\"pgbtfp\"]=5\n", StringComparison.Ordinal))
        {
            // 同名字段出现在自身目标时表示流失生命，保持只读。
            var damage = Damage.Match(row, 0, end);
            if (damage.Success && damage.Groups[1].Value != "3")
                tokens.Add(Number(damage.Groups[1], "直接伤害", 9999));
        }
        else if (row.Contains("[\"pgbtfp\"]=4\n", StringComparison.Ordinal))
        {
            int slot = 0;
            for (var bonus = Bonus.Match(row, 0, end); bonus.Success; bonus = bonus.NextMatch())
            {
                var before = row.AsSpan(0, bonus.Index);
                if (before.Count('(') - before.Count(')') != 1) continue;
                for (var m = Value.Match(row, bonus.Index, bonus.Length); m.Success; m = m.NextMatch())
                {
                    var key = m.Groups[1];
                    var amount = m.Groups[2];
                    if (amount.Value == "3") continue;
                    if (Stats.TryGetValue(key.Value, out var stat))
                    {
                        var label = $"属性 {++slot}";
                        var choice = new EditField(label, stat.Label, Choices);
                        var number = Number(amount, label + " · 增加值", stat.Max);
                        number.Field.SetLimitFrom(choice, n => Keys.TryGetValue(n, out var k) ? Stats[k].Max : 0);
                        tokens.Add(new(key, choice, n => Keys[n]));
                        tokens.Add(number);
                    }
                    else if (Rewards.TryGetValue(key.Value, out var reward))
                        tokens.Add(Number(amount, reward.Label, reward.Max, key.Value.StartsWith("cfb,", StringComparison.Ordinal)));
                }
            }
        }
        return tokens.Count == 0
            ? "尚未识别可编辑的固定效果。"
            : "修改该道具使用时的基础效果。条件、状态、特殊角色加成和说明文本保持原样。实际效果需在游戏中核对。";
    }

    // 原表部分整千值使用科学计数法。比例按千分比存储，界面按整数百分比显示。
    private static InventoryItems.Token Number(Group group, string label, int max, bool perMille = false)
    {
        string raw = Decode(group.Value.Replace("f2", "333"));
        if (perMille)
        {
            if (!raw.EndsWith('0')) throw new InvalidDataException("道具效果不是整数百分比。");
            raw = raw[..^1];
        }
        var field = new EditField(label, raw, min: 1, max: max);
        return new(group, field, value => Encode(perMille ? value + "0" : value));
    }

    private static void Check(EditEntry entry)
    {
        var attributes = entry.Fields.Where(f => f.Options != null).Select(f => f.Value);
        if (attributes.Distinct().Count() != attributes.Count())
            throw new InvalidDataException($"{entry.Title} 的属性重复，请选择不同的属性。");
    }
}
