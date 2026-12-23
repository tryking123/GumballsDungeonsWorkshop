namespace Workshop.Core;

/// <summary>战斗事件与端游状态的适配边界。无法确定作用对象或结算方式时只允许保存方案。</summary>
public static class CombatCards
{
    private static bool Enemy(SkillCard card) => card.Target == "敌方" && card.Scope switch
    {
        "全体可见敌人" => card.Count == 0,
        "当前目标" => card.Count == 1 && card.Trigger != "击杀",
        "随机可见敌人" or "最低生命者" => card.Count == 1,
        "攻击来源" => card.Count == 1 && card.Trigger is "受伤" or "致命",
        _ => false
    };

    private static bool EnemyFilter(string value) =>
        value is "" or "首领" or "普通怪" or "亡灵" or "野兽" or "元素" or "植物" or "人类" or "恶魔" or "机械";

    /// <summary>独立可用的单卡示例，不依赖其他卡片定义资源或触发链。</summary>
    public static IEnumerable<SkillCard> Examples()
    {
        yield return new("直接伤害", "主动", "敌方", "当前目标", "物理", "自身攻击", 150, 0, 0, TurnCost: 1);
        yield return new("生命流失", "主动", "友方", "仅自己", "当前生命", "至少保留1点", 10);
        yield return new("伤害修正", "普攻", "敌方", "当前目标", "普攻", "提高伤害", 50, 0, Reference: "亡灵");
        yield return new("暴击判定", "普攻", "敌方", "当前目标", "普攻", "原伤害", 35, 150, 0);
        yield return new("多段攻击", "主动", "敌方", "全体可见敌人", "可见敌人轮转", "攻击与魔力之和",
            12, 100, 0, "无敌斩", Count: 0, TurnCost: 1);
        yield return new("溅射伤害", "普攻", "敌方", "全体可见敌人", "全体", "排除原目标", 75, Count: 0);
        yield return new("斩杀或放逐", "主动", "敌方", "当前目标", "斩杀", "排除", 25, 100, TurnCost: 1);
        yield return new("伤害吸血", "普攻", "友方", "仅自己", "普攻", "实际生命损失", 40, 0);
        yield return new("减伤与格挡", "受伤", "友方", "仅自己", "所有伤害", "比例减免", 20, Value3: 0);
        yield return new("护盾", "入层", "友方", "仅自己", "固定值", "结束", 50, 0, 0, "护盾");
        yield return new("反击与反射", "受伤", "敌方", "攻击来源", "反射", "来袭伤害", 25, 1);
        yield return new("伤害转移", "受伤", "敌方", "攻击来源", "即时代受", "自身承伤", 30, 0);
        yield return new("免疫与必中", "主动", "友方", "仅自己", "全部伤害", "限时", 1, 0);
        yield return new("复活", "死亡", "友方", "仅自己", "生命上限", "每次探索", 50, 0, 1);
        yield return new("施加状态", "主动", "友方", "仅自己", "原生状态", "拒绝重复", 20, 5, Reference: "石肤术");
        yield return new("清除效果", "主动", "友方", "仅自己", "负面状态", "全部");
        yield return new("行动控制", "普攻", "敌方", "当前目标", "冰冻", "排除", 3, 0, Chance: 35);
    }

    /// <summary>校验战斗卡的单选项、参数与事件。其他模块的效果由对应适配器判断。</summary>
    public static void Validate(SkillCard card)
    {
        var c = card;
        string a = c.First, b = c.Second;
        int x = c.Value1 ?? 0, y = c.Value2 ?? 0, z = c.Value3 ?? 0;
        bool self = c.Target == "友方" && c.Scope == "仅自己" && c.Count == 1;
        bool current = c.Target == "敌方" && c.Scope == "当前目标" && c.Count == 1;
        bool incoming = c.Trigger == "受伤" && self;
        bool enemy = Enemy(c);
        bool passive = c.Trigger == "普攻" && current;
        void Require(bool valid, string hint)
        {
            if (!valid) throw new InvalidDataException($"{c.Effect} · {hint}");
        }
        void AttackTarget()
        {
            Require(enemy, "敌方单体可选当前目标、随机可见敌人、最低生命者或受伤时的攻击来源。全体可见敌人请填数量 0。");
            Require(c.Trigger is not ("常驻" or "死亡" or "致命"), "请选可结算攻击的事件。");
        }

        switch (c.Effect)
        {
            case "直接伤害":
                AttackTarget();
                Require(x is >= 1 and <= 999999 && y <= 999999 && z <= 999999, "点数或倍率为 1–999999，额外点数和上限各为 0–999999。");
                break;
            case "生命流失":
                Require(self && b == "至少保留1点", "只支持自身非致死扣血，保留至少 1 点生命。");
                Require(x >= 1 && x <= (a == "固定值" ? 999999 : 100), "固定值填 1–999999，百分比填 1–100。");
                break;
            case "伤害修正":
                Require(passive && a == "普攻" || incoming && a is "普攻" or "法术" or "所有伤害",
                    "普攻时选当前目标及普攻来源。受伤时选仅自己，来源为普攻、法术或所有伤害。");
                Require(b is "提高伤害" or "降低伤害" && x >= 1 && x <= (b == "降低伤害" ? 100 : 9999) && y == 0,
                    "支持本次伤害提高 1–9999% 或降低 1–100%，持续轮数填 0。");
                Require(EnemyFilter(c.Reference), "限定对象可留空，或填首领、普通怪及七类原生种族之一。");
                break;
            case "暴击判定":
                Require(passive && a == "普攻", "选择普攻事件、当前目标和普攻伤害。");
                Require(x <= 100 && y is >= 100 and <= 999 && z <= 999,
                    "暴击率填 0–100%，基础倍率填 100–999%，每层增幅填 0–999。");
                Require(z == 0 || c.Reference.Length > 0, "有增幅请引用层数名。");
                break;
            case "多段攻击":
                AttackTarget();
                Require((a == "集中同一目标") == (c.Count == 1), "集中攻击选单体，随机分配或轮转选全体可见敌人，数量为 0。");
                Require(x is >= 1 and <= 30 && y >= 1 && y <= (b == "固定值" ? 999999 : 9999) && z <= 999,
                    "段数 1–30，每段固定值 1–999999 或倍率 1–9999%，每层增幅 0–999。");
                break;
            case "溅射伤害":
                Require(c.Trigger == "普攻" && enemy && c.Scope == "全体可见敌人",
                    "选择普攻事件和全体可见敌人，数量填 0。扩散范围在卡内选择。");
                Require(x is >= 1 and <= 100 && (a is "十字" or "周围八格" ? y is >= 1 and <= 99 : y == 0),
                    "传递比例填 1–100%，十字、周围八格需填写半径 1–99。");
                break;
            case "斩杀或放逐":
                AttackTarget();
                Require(a == "斩杀" && b != "效果减半" && x is >= 1 and <= 100 && y is >= 1 and <= 100,
                    "仅支持斩杀，请指定首领范围，生命阈值和选取比例均填 1–100%。");
                break;
            case "伤害吸血":
                Require(self && (c.Trigger == "普攻" && a == "普攻" || c.Trigger == "主动" && a is "连斩" or "主动技"),
                    "选择仅自己，普攻吸血跟随普攻事件，连斩或主动技吸血跟随主动事件。");
                Require(x <= 100 && y <= 999999 && (c.Trigger == "普攻" ? EnemyFilter(c.Reference) : c.Reference == ""),
                    "比例填 0–100%，回复上限为 0–999999。仅普攻吸血可限定种族、首领或普通怪。");
                break;
            case "减伤与格挡":
                Require(incoming && a is "普攻" or "法术" or "所有伤害" && z == 0,
                    "受伤时对自身结算本次普攻、法术或所有伤害，持续轮数为 0。");
                Require(b == "完全格挡" || x is >= 1 and <= 999999 && (b != "比例减免" || x <= 100),
                    "减免量填正数，比例不超过 100%。");
                Require(b != "消耗魔法抵挡" || y is >= 1 and <= 9999, "请填写本次格挡消耗的魔法点数 1–9999。");
                break;
            case "护盾":
                Require(self && a != "原生护盾" && b is "结束" or "群体反射",
                    "请选择自身固定、生命或魔力护盾，破盾时结束或向全体可见敌人反射累计吸收量。");
                Require(x is >= 1 and <= 999999 && y <= 999 && z <= 100,
                    "盾值或倍率填 1–999999，持续轮数 0–999，跨层保留比例 0–100%。");
                break;
            case "反击与反射":
                Require(c.Trigger == "受伤" && enemy && c.Scope == "攻击来源" && a != "追加法术" &&
                    b is "来袭伤害" or "自身攻击", "受伤时对攻击来源反击或反射，以来袭伤害或自身攻击为基准。");
                Require(x is >= 1 and <= 9999 && y <= 999, "反击比例为 1–9999%，每轮次数上限 0–999。");
                break;
            case "伤害转移":
                Require(c.Trigger == "受伤" && enemy && a == "即时代受" && b == "自身承伤" &&
                    x is >= 1 and <= 100 && y == 0 && c.Reference == "" && c.Count == 1,
                    "受伤时将本次自身承伤的 1–100% 转移给单个敌人，持续填 0，不绑定持续目标。");
                break;
            case "免疫与必中":
                Require(self && y <= 999 && (a == "死亡" && c.Trigger == "致命" && b is "一次" or "条件成立时" ||
                    a == "全部伤害" && (incoming && b is "一次" or "条件成立时" || b == "限时" && x is >= 1 and <= 999)),
                    "自身致命免死、受伤免伤选一次或条件成立时。限时免伤填 1–999 轮。冷却为 0–999 层。");
                break;
            case "复活":
                Require(c.Trigger == "死亡" && self && b is "每次探索" or "每层" && c.Reference == "",
                    "复活仅在自身死亡时触发，按每次探索或每层独立计次，不能额外绑定资源。");
                Require(x >= 1 && x <= (a == "生命上限" ? 100 : 999999) && y <= 999999 && z is >= 1 and <= 999,
                    "生命点数须为正数，百分比不超过 100%，魔法回复 0–999999，次数上限 1–999。");
                break;
            case "施加状态":
                var state = ActiveState.Options.FirstOrDefault(s => s.Name == c.Reference);
                Require(self && a == "原生状态" && b is "拒绝重复" or "替换" && state != null,
                    "自身原生状态支持祝福术、毁灭之刃、石肤术，可替换或拒绝重复。");
                Require(x >= 1 && x <= state!.Max && y is >= 1 and <= 999, "持续 1–999 轮，攻击强度 1–9999，石肤术减伤 1–99%。");
                break;
            case "清除效果":
                Require(self || enemy, "请选仅自己或可见敌人。");
                Require(a is "有益状态" or "负面状态" || a == "指定状态" &&
                    c.Reference is "祝福术" or "毁灭之刃" or "石肤术" or "冰冻" or "麻痹",
                    "可清除有益、负面状态，或指定祝福术、毁灭之刃、石肤术、冰冻或麻痹。");
                Require(b != "指定数量" || x is >= 1 and <= 999, "指定数量请填 1–999。");
                break;
            case "行动控制":
                AttackTarget();
                Require(a is "冰冻" or "麻痹" && x is >= 1 and <= 999 && y == 0,
                    "支持冰冻或麻痹 1–999 轮，受击解除次数填 0。");
                break;
            default:
                return;
        }
        Require(c.Trigger != "常驻", "请选择实际触发事件，常驻效果不能代替单次战斗判定。");
        Require(c.Trigger != "死亡" || c.Effect == "复活", "死亡事件只允许自身复活。");
        Require(c.Interval >= 1, "战斗事件的触发间隔至少为 1。");
        Require(c.Trigger == "主动" || c.TurnCost == 0, "只有主动施放可以消耗回合。");
    }

    /// <summary>检查跨卡引用，避免多个资源池或多次攻击共用一个无法区分的结算值。</summary>
    public static void ValidatePlan(SkillCard[] cards)
    {
        var stacks = cards.Where(c => c.Effect == "层数变化").Select(c => c.Reference).Distinct().ToArray();
        var energy = cards.Where(c => c.Effect == "能量收支" && c.Second is "技能能量" or "独立计数" or "连斩剑气")
            .Select(c => c.Reference.Length > 0 ? c.Reference : c.Second).Distinct().ToArray();
        for (int i = 0; i < cards.Length; i++)
        {
            var c = cards[i];
            void Require(bool valid, string message)
            {
                if (!valid) throw new InvalidDataException($"效果 {i + 1}「{c.Effect}」{message}");
            }
            if (c.Effect == "暴击判定" && c.Reference != "")
                Require(stacks.Contains(c.Reference), "请引用已定义的层数名。");
            if (c.Effect is "直接伤害" or "多段攻击")
            {
                if (c.Second == "层数" || c.Effect == "多段攻击" && c.Value3 > 0)
                    Require(stacks.Length == 1 && stacks[0] != "", "按层数结算时需要唯一的层数定义。");
                if (c.Second == "能量")
                    Require(energy.Length == 1 && energy[0] != "", "按能量结算时需要唯一的资源池。");
            }
            if (c is { Effect: "伤害吸血", Trigger: "主动" })
            {
                string source = c.First == "连斩" ? "多段攻击" : "直接伤害";
                bool applies = c.Condition.StartsWith("招式=", StringComparison.Ordinal);
                int last = Array.FindLastIndex(cards, a => a.Trigger == "主动" && a.Effect == source &&
                    (!applies || !a.Condition.StartsWith("招式=", StringComparison.Ordinal) || a.Condition == c.Condition));
                Require(last >= 0 && last < i, $"请把吸血放在同次主动施放的所有「{source}」卡后面。");
            }
        }
    }
}
