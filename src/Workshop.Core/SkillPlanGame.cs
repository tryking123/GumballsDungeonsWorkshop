using System.Text.RegularExpressions;

namespace Workshop.Core;

/// <summary>独立于表单格式的端游规则检查。每张卡都须有对应的结算入口。</summary>
public sealed partial record SkillPlan
{
    private static readonly string[] StatEffects = ["属性增减", "属性换算", "资源恢复", "探索点变动", "能量收支",
        "层数变化", "层数加成", "时间调整", "添加印记", "形态与光环"];
    private static readonly string[] CombatEffects = ["直接伤害", "生命流失", "伤害修正", "暴击判定", "多段攻击",
        "溅射伤害", "斩杀或放逐", "伤害吸血", "减伤与格挡", "护盾", "反击与反射", "伤害转移", "免疫与必中",
        "复活", "施加状态", "清除效果", "行动控制"];

    internal void ValidateForGame()
    {
        Validate();
        if (Cards.Length == 0) throw new InvalidDataException("请先添加一项效果。");
        var grants = Cards.Where(c => c.Effect == "授予招式").ToArray();
        var names = grants.Select(c => c.Reference).ToHashSet();
        var counters = Cards.Where(c => c.Effect == "层数变化").Select(c => c.Reference).ToHashSet();
        if (names.Count != grants.Length) throw new InvalidDataException("多个独立招式请使用不同的招式名。");
        for (int i = 0; i < Cards.Length; i++)
        {
            var card = Cards[i];
            try
            {
                if (card.Reference.IndexOfAny(['[', ']', '⟦', '⟧', '"', '\\', '{', '}']) >= 0 ||
                    card.Condition.IndexOfAny(['[', ']', '⟦', '⟧', '"', '\\', '{', '}']) >= 0)
                    throw new InvalidDataException("条件和引用不能包含脚本、格式标记或参数。");
                if (card.Rounds > 100 || card.TurnCost > 1)
                    throw new InvalidDataException("单次最多执行 100 轮，主动施放可消耗 0 或 1 回合。");
                bool grouped = card.Trigger == "主动" && card.Condition.StartsWith("招式=", StringComparison.Ordinal);
                if (grouped && !names.Contains(card.Condition[3..]))
                    throw new InvalidDataException("这个效果没有对应的授予招式卡。");
                var check = grouped ? card with { Condition = "" } : card;
                if (card.Effect == "层数加成" && !counters.Contains(card.Reference))
                    throw new InvalidDataException("请添加同名的层数变化效果。");
                if (StatEffects.Contains(card.Effect)) StatCards.Validate(check);
                else if (CombatEffects.Contains(card.Effect)) CombatCards.Validate(check);
                else if (card.Effect == "授予招式") ValidateGrant(check);
                else if (card.Effect == "分支结算")
                {
                    if (card.First != "加权随机" || card.Second != "随机取一" || card.Trigger == "常驻" ||
                        card.Scope != "技能自身" || card.Value1 is not (>= 1 and <= 9999) ||
                        string.IsNullOrWhiteSpace(card.Reference) || card.Chance != 100 || card.Rounds != 1 ||
                        card.Count != 1 || card.Interval != 1 || card.Condition != "" || card.TurnCost != 0 ||
                        i + 1 >= Cards.Length || Cards[i+1].Trigger != card.Trigger ||
                        Cards[i+1].Effect is "分支结算" or "授予招式" || WorldCards.Native(Cards[i+1]) != "nil")
                        throw new InvalidDataException("选技能自身、加权随机、随机取一，填组名和 1–9999 权重。紧接一张同触发的事件效果卡。");
                    continue;
                }
                else WorldCards.Validate(check);
                if (WorldCards.Native(check) != "nil") continue;
                if (card.Trigger is not ("常驻" or "入场" or "入层" or "击杀" or "普攻" or "主动" or "回合" or
                    "受伤" or "致命") && !(card.Trigger == "死亡" && card.Effect == "复活"))
                    throw new InvalidDataException($"未接入“{card.Trigger}”的游戏事件。");
                if (!grouped && card.Condition.Length > 0 && !StatCards.SupportsCondition(card.Condition) &&
                    !(card.Trigger == "击杀" && card.Condition is "普通怪" or "首领"))
                    throw new InvalidDataException("条件请用普通怪、首领、印记=名称、形态=名称、层数=名称或招式=名称。");
            }
            catch (InvalidDataException ex)
            {
                throw CardError(i, ex.Message);
            }
        }
        CombatCards.ValidatePlan(Cards);
        foreach (var grant in grants)
        {
            if (!Cards.Any(c => c.Trigger == "主动" && (!c.Condition.StartsWith("招式=", StringComparison.Ordinal)
                || c.Condition == "招式=" + grant.Reference)))
                throw new InvalidDataException($"招式“{grant.Reference}”缺少主动触发的效果。");
            if (grant.Second == "技能能量" && grant.Value1 > 0 && !Cards.Any(c => c.Effect == "能量收支"
                && c.First == "获得" && (c.Reference == "技能能量" || c.Reference == "" && c.Second == "技能能量")))
                throw new InvalidDataException("请添加资源名为“技能能量”的获得规则。");
        }
        if (Cast != null && !Cards.Any(c => c.Trigger == "主动"))
            throw new InvalidDataException("释放特效需要主动触发的效果。");
    }

    private static void ValidateGrant(SkillCard c)
    {
        Creation.CheckName(c.Reference);
        if (c.Trigger != "常驻" || c.Target != "规则对象" || c.Scope != "技能自身" || c.First != "自定义招式" ||
            c.Second is not ("无消耗" or "技能能量" or "魔法" or "生命" or "探索点") ||
            c.Second == "无消耗" && c.Value1 > 0 || c.Second != "无消耗" && c.Value1 is not (> 0 and <= 99999) ||
            c.Chance != 100 || c.Interval != 1 || c.Rounds != 1 || c.Count != 1 || c.Condition != "")
            throw new InvalidDataException("请选择常驻、自定义招式、技能自身，填写费用和每层次数。无消耗时费用填 0。");
    }

    private static long Amount(SkillCard c, int level) =>
        (c.Value1 ?? 0) + (c.Effect is "属性增减" or "资源恢复" or "探索点变动" or "入场携带" ? (level - 1L) * (c.Value2 ?? 0) : 0);

    private static string GameLine(SkillCard c, int level)
    {
        string suffix = c.Reference == "" ? "" : $" · {c.Reference}";
        if (c.Condition != "") suffix += $" · {c.Condition}";
        if (c.Chance != 100) suffix += $" · 概率{c.Chance}%";
        if (c.Interval != 1) suffix += $" · 间隔{c.Interval}";
        if (c.Rounds != 1) suffix += $" · {c.Rounds}轮";
        var mode = SkillCatalog.Mode(c.Effect);
        string values = c.Value1 == null ? "" : $" {SkillCatalog.Label(mode, c.First, c.Second, 1)}{Amount(c,level)}";
        if (c.Value2 != null && c.Effect is not ("属性增减" or "资源恢复" or "探索点变动" or "入场携带"))
            values += $" {SkillCatalog.Label(mode, c.First, c.Second, 2)}{c.Value2}";
        if (c.Value3 > 0) values += $" {SkillCatalog.Label(mode, c.First, c.Second, 3)}{c.Value3}";
        return $"{c.Trigger} · {c.Effect} · {c.First} / {c.Second}{values}{suffix}";
    }

    internal string GameSummary(int level) => string.Join("\n", Cards.Select(c => GameLine(c, level)));

    internal string ExpandCards(string input, int level, Func<string, string> paint) =>
        Regex.Replace(input, @"\{(效果)?([1-9][0-9]*)\}", m =>
        {
            if (!int.TryParse(m.Groups[2].Value, out int n) || n > Cards.Length) return m.Value;
            var c = Cards[n - 1];
            return paint(m.Groups[1].Success ? GameLine(c, level) : Amount(c, level).ToString());
        });
}
