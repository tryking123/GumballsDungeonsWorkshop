namespace Workshop.Core;

/// <summary>校验本局属性、资源、计数与状态联动。未接入的目标和结算路径不能挂载。</summary>
public static class StatCards
{
    public static IEnumerable<SkillCard> Examples()
    {
        yield return new("属性增减", "常驻", "友方", "仅自己", "攻击", "增加点数", 1, 0, 0);
        yield return new("属性换算", "常驻", "友方", "仅自己", "生命上限", "攻击", 20, 1, 0);
        yield return new("资源恢复", "入层", "友方", "仅自己", "生命", "固定点数", 5, 0, 1);
        yield return new("探索点变动", "入层", "友方", "仅自己", "获得", "固定点数", 20, 0);
        yield return new("能量收支", "入层", "规则对象", "技能自身", "获得", "技能能量", 1, Reference: "技能能量");
        yield return new("层数变化", "击杀", "规则对象", "技能自身", "增加", "本次探索结束", 1,
            Reference: "被动层数", Condition: "普通怪");
        yield return new("层数加成", "常驻", "友方", "仅自己", "攻击", "每层", 10, 1, 0, "被动层数");
        yield return new("时间调整", "主动", "敌方", "全体可见敌人", "两种沙漏", "延长", 5, Count: 0, TurnCost: 1);
        yield return new("添加印记", "普攻", "敌方", "当前目标", "叠加", "自然到期", 1, 5, 3, "破绽");
        yield return new("形态与光环", "主动", "友方", "仅自己", "限时变形", "轮数到期", 5, Reference: "石像形态");
    }

    public static bool SupportsCondition(string text)
    {
        int split = text.IndexOf('=');
        if (split < 0 || text[..split] is not ("层数" or "印记" or "形态")) return false;
        string name = text[(split + 1)..];
        return name.Length is > 0 and <= 128 && name.Trim() == name && !name.Contains('=');
    }

    public static void Validate(SkillCard card)
    {
        var c = card;
        int x = c.Value1 ?? 0, y = c.Value2 ?? 0, z = c.Value3 ?? 0;
        bool self = c.Target == "友方" && c.Scope == "仅自己" && c.Count == 1;
        bool pool = c.Target == "规则对象" && c.Scope is "技能自身" or "资源池" && c.Count == 1;
        bool all = c.Target == "敌方" && c.Scope == "全体可见敌人" && c.Count == 0;
        bool single = c.Target == "敌方" && c.Count == 1 &&
            (c.Scope == "当前目标" || c.Scope == "攻击来源" && c.Trigger == "受伤");
        bool named = !string.IsNullOrWhiteSpace(c.Reference) && c.Reference.Trim() == c.Reference;
        void Require(bool valid, string message)
        {
            if (!valid) throw new InvalidDataException($"{c.Effect} · {message}");
        }
        void Passive()
        {
            Require(c.Trigger == "常驻" && self && c.Rounds == 1 && c.Interval == 1 && c.Chance == 100,
                "请选择常驻、友方仅自己、数量 1、执行 1 轮、间隔 1、概率 100%。");
            Require(c.Condition == "" || SupportsCondition(c.Condition) && !c.Condition.StartsWith("印记=", StringComparison.Ordinal),
                "常驻条件可填「层数=计数名」或「形态=形态名」。");
        }
        void Growth() => Require(x > 0 && y >= 0 && x + 4L * y <= int.MaxValue,
            "初值须为正整数，成长须非负，第五级不可超出整数范围。");

        switch (c.Effect)
        {
            case "属性增减":
                Require(self, "请选择友方仅自己，数量 1。");
                Require(c.First is not ("物理抗性" or "魔法抗性"), "当前不支持直接修改玩家抗性。");
                Require(c.First is not ("防御" or "闪避" or "闪避上限") || c.Second is "增加点数" or "减少点数",
                    "防御、闪避与闪避上限仅支持增减点数。");
                Growth();
                if (c.Trigger == "常驻")
                {
                    Passive();
                    Require(z == 0, "常驻加成持续轮数填 0，限时加成请选择具体触发事件。");
                }
                break;
            case "属性换算":
                Passive();
                Require(c.Second is not ("物理抗性" or "魔法抗性"), "当前不支持换算为玩家抗性。");
                Require(x > 0 && y > 0, "每份来源和加值须为正整数。");
                Require(c.First != "专用计数" || named, "请填写共用的计数名。");
                break;
            case "资源恢复":
                Require(self && c.Trigger != "常驻", "请选择具体触发事件与友方仅自己，数量 1。");
                Require(z > 0, "持续轮数至少为 1，立即恢复填 1。");
                Growth();
                break;
            case "探索点变动":
                Require(self && c.Trigger != "常驻", "请选择具体触发事件与友方仅自己，数量 1。");
                Require(c.Second != "奖励百分比", "奖励基数尚未接入，请选固定点数或当前值百分比。");
                Growth();
                break;
            case "能量收支":
                Require((pool || self) && c.Trigger != "常驻", "请选择具体触发事件与技能自身、资源池或仅自己，数量 1。");
                Require(x > 0 || c.Trigger == "入场" && c.First == "获得", "每次点数须为正整数。");
                if (c.Second is "生命" or "魔法" or "探索点")
                    Require(y == 0 && z == 0 && c.Reference == "", "使用角色已有资源时，请留空资源名、初始点数和上限。");
                else
                {
                    Require(named || c.Reference == "" && c.Second != "独立计数", "请填写资源名，不含首尾空格。");
                    Require(z == 0 || y <= z, "初始点数不能超过存量上限。");
                }
                break;
            case "层数变化":
                Require((pool || self) && c.Trigger != "常驻" && named, "请选择具体事件与技能自身、资源池或仅自己，并填写层数名。");
                Require(c.First != "按阈值结算", "请单独设置层数变化和按每若干层结算的层数加成。");
                Require(c.First is "清空" or "设定" || x > 0, "增减的单次层数须为正整数。");
                Require(c.First != "设定" || y == 0 || x <= y, "设定层数不能超过上限。");
                Require(c.Second != "状态结束", "暂不能关联原生状态结束事件。");
                break;
            case "层数加成":
                Passive();
                Require(named && x > 0, "请填写层数名与正整数加值。");
                Require(c.Second == "每层" ? y == 1 : y > 0, "每份层数须为正整数，按每层加成时填 1。");
                break;
            case "时间调整":
                Require(c.Trigger != "常驻" && x > 0 && all,
                    "请选择具体触发事件、敌方全体可见敌人、数量 0 和正整数轮数。");
                Require((c.First, c.Second) is ("两种沙漏", "延长") or ("全场", "暂停"),
                    "只支持同时延长两种沙漏，或按原生时间停止暂停全场。");
                break;
            case "添加印记":
                Require(c.Trigger is not ("常驻" or "击杀" or "死亡") && (all || single),
                    "请选择存活的当前目标、受伤时攻击来源，或全体可见敌人（数量 0）。");
                Require(named && !c.Reference.Contains('=') && x > 0, "请填写印记名与正整数层数，名称不能含等号。");
                Require(c.Second != "引爆", "尚未接入印记引爆事件。");
                Require(c.Second != "自然到期" || z > 0, "自然到期须填写持续轮数。");
                break;
            case "形态与光环":
                Require(c.Trigger != "常驻" && (self || pool) && named && !c.Reference.Contains('='),
                    "请选择具体事件，目标为自身或技能自身，填写不含等号的形态名。");
                Require(c.First != "固定宿体", "缺少宿体技能的原生绑定。");
                Require(c.First != "限时变形" || c.Second == "轮数到期", "限时变形须选择轮数到期。");
                Require(c.Second != "轮数到期" || x > 0, "持续轮数须为正整数。");
                Require(c.Second != "能量耗尽" || y > 0, "每轮须消耗正整数点技能能量。");
                Require(c.Second != "主动关闭" || c.Trigger == "主动" && c.First == "切换",
                    "主动关闭需要选择主动触发与切换。");
                break;
        }
    }
}
