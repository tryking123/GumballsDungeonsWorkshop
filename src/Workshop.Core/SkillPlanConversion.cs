using System.Globalization;
using System.Text.Json.Serialization;

namespace Workshop.Core;

public sealed partial record SkillPlan
{
    // 原模板即使关闭暴击也能保留编辑过的三个数值。不要为此生成一张会生效的暴击卡。
    public sealed record DisabledCritical(int BasePercent, int PerStack, int? Chance = null);

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DisabledCritical? InactiveCritical { get; init; }

    /// <summary>将旧版专属技能展开为独立的单选效果，保留旧版缺省值和素材。</summary>
    public static SkillPlan FromCreation(Creation work)
    {
        if (work.Kind != CreationKind.Skill) throw new InvalidDataException("只能导入专属技能作品。");
        work.Validate();
        if (work.Plan != null) return work.Plan;
        var stack = work.Stack;
        var cards = stack == null ? work.Effects.Select(OrdinaryCard)
            : StackCards(stack, stack.Active == null ? "被动层数" : "技能能量");
        return new(work.Name, work.Description, cards.ToArray())
        {
            ShowEffects = work.ShowEffects, Highlight = work.Highlight, NeedsSpecialUi = work.NeedsSpecialUi,
            Notice = work.Notice, Icon = stack?.Icon ?? "", SlashIcon = stack?.Slash?.Icon ?? "",
            Hit = stack?.Hit, Cast = stack?.Cast,
            InactiveCritical = stack is { Critical: false } &&
                (stack.CritChance != null || stack.CritBase != 100 || stack.CritGain != 2)
                ? new(stack.CritBase, stack.CritGain, stack.CritChance) : null
        };
    }

    /// <summary>仅转换现有游戏写入器可完整表达的配置，未支持的方案保留在编辑器中。</summary>
    public Creation ToCreation()
    {
        Validate();
        if (Cards.Length == 0) throw new InvalidDataException("请先添加一项效果。");
        // 优先复用老作品，保留旧编号、图标和已积累的叠层进度。
        try
        {
            var classic = ToClassic();
            var restored = FromCreation(classic);
            if (restored.Cards.SequenceEqual(Cards) && restored.InactiveCritical == InactiveCritical)
                return classic;
        }
        catch (InvalidDataException)
        {
            // 旧格式不能完整表达时，改用逐卡校验，错误定位到实际输入的卡片。
        }
        var cards = new Creation(5, CreationKind.Skill, Name, Description, ShowEffects, Highlight,
            NeedsSpecialUi, [], Notice) { Plan = this };
        _ = cards.ToJson(); // 包含完整作品的字节上限检查，超限时仍可另存方案。
        return cards;
    }

    private Creation ToClassic()
    {
        bool ordinary = IsOrdinaryCard(Cards[0]);
        for (int i = 0; i < Cards.Length; i++)
        {
            var card = Cards[i];
            if (!IsOrdinaryCard(card) && card.Effect is not ("层数变化" or "层数加成" or "暴击判定" or
                "能量收支" or "授予招式" or "施加状态" or "多段攻击" or "免疫与必中" or "伤害吸血"))
                throw CardError(i, "当前版本尚未支持此效果。");
            if (ordinary != IsOrdinaryCard(card))
                throw CardError(i, "普通效果暂时不能与叠层、耗能或连斩效果混用。");
        }

        var stack = ordinary ? null : ReadStackCards();
        var work = new Creation(stack == null ? 1 : stack.Slash == null ? 2 : 3, CreationKind.Skill,
            Name, Description, ShowEffects, Highlight, NeedsSpecialUi, ordinary ? ReadOrdinaryCards() : [], Notice)
            { Stack = stack };
        work.Validate();
        return work;
    }

    private static bool IsOrdinaryCard(SkillCard card) =>
        card.Effect is "属性增减" or "资源恢复" or "探索点变动" or "入场携带";

    private static SkillCard OrdinaryCard(CreationEffect e) => e.Code switch
    {
        "healHp" or "healMp" => new("资源恢复", "入层", "友方", "仅自己",
            e.Code == "healHp" ? "生命" : "魔法", "固定点数", e.Amount, e.Growth, 1),
        "points" => new("探索点变动", "入层", "友方", "仅自己", "获得", "固定点数", e.Amount, e.Growth),
        "carry" => new("入场携带", "入场", "规则对象", "背包", "主战或链接", "指定道具", e.Amount, e.Growth,
            Reference: e.ItemId.ToString(CultureInfo.InvariantCulture)),
        _ => new("属性增减", "常驻", "友方", "仅自己",
            Creation.Rules(CreationKind.Skill).Single(r => r.Code == e.Code).Label, "增加点数", e.Amount, e.Growth, 0)
    };

    private CreationEffect[] ReadOrdinaryCards()
    {
        if (Cards.Length > 4) throw CardError(4, "普通技能当前最多转换 4 项效果，完整组合可保存为方案。");
        if (Icon != "" || SlashIcon != "" || Cast != null || Hit != null)
            throw new InvalidDataException("普通技能暂不支持独立图标和特效，请移除素材或保存为方案。");
        var result = new CreationEffect[Cards.Length];
        var rules = Creation.Rules(CreationKind.Skill);
        var used = new HashSet<string>();
        for (int i = 0; i < Cards.Length; i++)
        {
            var card = Cards[i];
            string code = card.Effect switch
            {
                "属性增减" => rules.Take(5).FirstOrDefault(r => r.Label == card.First)?.Code
                    ?? throw CardError(i, "普通技能只能增加攻击、魔力、生命上限、魔法上限或防御。"),
                "资源恢复" => card.First == "生命" ? "healHp" : "healMp",
                "探索点变动" => "points",
                "入场携带" => "carry",
                _ => throw CardError(i, "无法转换为普通效果。")
            };
            int item = 0;
            if (code == "carry" && (!int.TryParse(card.Reference, NumberStyles.None, CultureInfo.InvariantCulture,
                out item) || item is < 1 or > 999999))
                throw CardError(i, "请填写 1–999999 的道具编号。");
            if (!used.Add(code)) throw CardError(i, "当前普通技能不支持同一效果键重复出现。");
            var rule = rules.Single(r => r.Code == code);
            if (card.Value1 is not > 0 || card.Value2 is not >= 0 || card.Value1 + 4L * card.Value2 > rule.Max)
                throw CardError(i, $"初值须为正整数，成长须非负，第五级不得超过 {rule.Max}。");
            result[i] = new(code, card.Value1.Value, card.Value2.Value, item);
            RequireMatch(i, OrdinaryCard(result[i]));
        }
        return result;
    }

    private static IEnumerable<SkillCard> StackCards(StackSkill stack, string counter, bool includeZeroAttack = false)
    {
        SkillCard Gain(string trigger, int amount, string condition = "", int interval = 1) =>
            stack.Active == null
                ? new("层数变化", trigger, "规则对象", "技能自身", trigger == "入场" ? "设定" : "增加",
                    "本次探索结束", amount, trigger == "入场" ? stack.Cap : null,
                    Reference: counter, Interval: interval, Condition: condition)
                : new("能量收支", trigger, "规则对象", "技能自身", "获得", "技能能量",
                    trigger == "入场" ? 0 : amount, trigger == "入场" ? amount : null,
                    trigger == "入场" ? stack.Cap : null, counter, Interval: interval, Condition: condition);

        yield return Gain("入场", stack.Initial);
        yield return Gain("入层", stack.FloorGain, interval: stack.Interval);
        yield return Gain("击杀", stack.MonsterGain, "普通怪");
        yield return Gain("击杀", stack.BossGain, "首领");
        if (stack.Active is { } active)
        {
            yield return new("授予招式", "常驻", "规则对象", "技能自身", "自定义招式", "技能能量",
                active.Cost, 0, 0, active.Name);
            yield return new("施加状态", "主动", "友方", "仅自己", "原生状态", "拒绝重复",
                active.Power, active.Turns, Reference: active.Option.Name);
            yield break;
        }

        if (stack.Attack != 0 || includeZeroAttack)
            yield return new("层数加成", "常驻", "友方", "仅自己", "攻击", "每层", stack.Attack, 1, 0, counter);
        if (stack.Critical)
            yield return new("暴击判定", "普攻", "敌方", "当前目标", "普攻", "原伤害",
                stack.CritChance, stack.CritBase, stack.CritGain, counter);
        if (stack.Slash is not { } slash) yield break;
        yield return new("授予招式", "常驻", "规则对象", "技能自身", "自定义招式",
            slash.Cost == 0 ? "无消耗" : "技能能量", slash.Cost, 1, 0, slash.Name);
        yield return new("多段攻击", "主动", "敌方", "全体可见敌人", "可见敌人轮转", "攻击与魔力之和",
            slash.Hits, slash.BasePercent, slash.PerStack, slash.Name, Count: 0, TurnCost: 1);
        yield return new("免疫与必中", "主动", "友方", "仅自己", "全部伤害", "限时", 1, 0);
        yield return new("伤害吸血", "主动", "友方", "仅自己", "连斩", "实际生命损失", slash.LifeSteal, 0);
    }

    private StackSkill ReadStackCards()
    {
        // 同类卡以触发与击杀对象区分。按语义取值，允许用户调整卡片顺序。
        static string Key(SkillCard c) => c.Effect is "层数变化" or "能量收支"
            ? c.Effect + "/" + c.Trigger + "/" + c.Condition : c.Effect;
        var slots = new Dictionary<string, int>();
        for (int i = 0; i < Cards.Length; i++)
        {
            var card = Cards[i];
            if (card.Effect is "层数变化" or "能量收支" &&
                (card.Trigger, card.Condition) is not (("入场" or "入层", "") or ("击杀", "普通怪" or "首领")))
                throw CardError(i, "计数只支持入场、入层和击杀。击杀条件填“普通怪”或“首领”，其余留空。");
            if (!slots.TryAdd(Key(card), i))
                throw CardError(i, "同一规则当前只能配置一次，请检查触发和击杀条件。");
        }
        SkillCard? Find(string key) => slots.TryGetValue(key, out int i) ? Cards[i] : null;
        SkillCard Require(string key) => Find(key) ?? throw new InvalidDataException($"当前组合缺少「{key}」效果。");

        bool active = Cards.Any(c => c.Effect is "能量收支" or "施加状态");
        string resource = active ? "能量收支/" : "层数变化/";
        var entry = Find(resource + "入场/");
        var floor = Find(resource + "入层/");
        var monster = Find(resource + "击杀/普通怪");
        var boss = Find(resource + "击杀/首领");
        var attack = Find("层数加成");
        var crit = Find("暴击判定");
        string counter = (entry ?? floor ?? monster ?? boss ?? attack ?? crit)?.Reference ?? "";
        if (string.IsNullOrWhiteSpace(counter)) throw new InvalidDataException("请为计数规则填写共用的资源名或层数名。");

        ActiveState? state = null;
        LinkedSlash? slash = null;
        if (active)
        {
            var grant = Require("授予招式");
            var status = Require("施加状态");
            var option = ActiveState.Options.FirstOrDefault(o => o.Name == status.Reference)
                ?? throw CardError(slots["施加状态"], "原生状态只支持祝福术、毁灭之刃或石肤术。");
            state = new(grant.Value1 ?? 0, option.Id, grant.Reference, status.Value2 ?? 0, status.Value1 ?? 0);
        }
        else if (Cards.Any(c => c.Effect is "授予招式" or "多段攻击" or "免疫与必中" or "伤害吸血"))
        {
            var grant = Require("授予招式");
            var strike = Require("多段攻击");
            Require("免疫与必中");
            slash = new(grant.Reference, strike.Value1 ?? 0, strike.Value2 ?? 0,
                strike.Value3 ?? 0, grant.Value1 ?? 0, SlashIcon)
                { LifeSteal = Find("伤害吸血")?.Value1 ?? 0 };
        }
        if (slash == null && SlashIcon != "") throw new InvalidDataException("未绑定连斩，请移除招式图标或保存为方案。");

        var disabled = crit == null ? InactiveCritical : null;
        var stack = new StackSkill((active ? entry?.Value2 : entry?.Value1) ?? 0, floor?.Interval ?? 0,
            floor?.Value1 ?? 0, monster?.Value1 ?? 0, boss?.Value1 ?? 0, attack?.Value1 ?? 0,
            crit?.Value2 ?? disabled?.BasePercent ?? 100, crit?.Value3 ?? disabled?.PerStack ?? 2, Icon)
        {
            Cap = (active ? entry?.Value3 : entry?.Value2) ?? 0,
            Critical = crit != null, CritChance = crit?.Value1 ?? disabled?.Chance,
            Active = state, Slash = slash, Cast = Cast, Hit = Hit
        };

        // 将结果按同一规则反向展开，逐字段比较。禁止忽略额外条件、目标、消耗或未适配的参数。
        var supported = StackCards(stack, counter, includeZeroAttack: attack != null).ToDictionary(Key);
        foreach (var (key, index) in slots)
        {
            if (!supported.TryGetValue(key, out var expected))
                throw CardError(index, "当前组合无法表达此条件、目标或加成，请保留为方案。");
            RequireMatch(index, expected);
        }
        return stack;
    }

    private void RequireMatch(int index, SkillCard expected)
    {
        var card = Cards[index];
        if (card == expected) return;
        string hint = card.Trigger != expected.Trigger ? $"触发须为「{expected.Trigger}」"
            : card.Target != expected.Target || card.Scope != expected.Scope ? $"目标须为「{expected.Target} · {expected.Scope}」"
            : card.First != expected.First || card.Second != expected.Second ? $"选项须为「{expected.First} · {expected.Second}」"
            : card.Reference != expected.Reference ? $"引用须与「{expected.Reference}」一致"
            : card.Condition != expected.Condition ? "不支持额外的触发条件"
            : card.TurnCost != expected.TurnCost ? $"行动消耗须为 {expected.TurnCost} 回合"
            : card.Interval != expected.Interval ? $"间隔须为 {expected.Interval}"
            : card.Count != expected.Count ? $"目标数量须为 {expected.Count}"
            : card.Chance != expected.Chance || card.Rounds != expected.Rounds
                ? "须按 100% 概率执行一轮" : "请检查数值、持续时间、上限及冷却参数";
        throw CardError(index, hint + "。");
    }

    private InvalidDataException CardError(int index, string message) =>
        new($"效果 {index + 1}「{Cards[index].Effect}」{message}");
}
