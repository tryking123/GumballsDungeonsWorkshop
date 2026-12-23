using System.Text;
using System.Text.Json;

namespace Workshop.Core;

/// <summary>表单、离线导入和模型共用的单选目录。安装后无需读取工作簿或项目目录。</summary>
public static class SkillCatalog
{
    private sealed record Catalog(SkillMode[] Modes, Dictionary<string, string> Triggers,
        Dictionary<string, string[]> Choices);

    private static readonly Catalog Data = Load();
    private static readonly Dictionary<string, SkillMode> ByName = Data.Modes.ToDictionary(m => m.Name);
    public static IReadOnlyList<SkillMode> Modes => Data.Modes;
    public static string AiGuide => Guide();

    private static Catalog Load()
    {
        using var stream = typeof(SkillCatalog).Assembly.GetManifestResourceStream("SkillCatalog")
            ?? throw new InvalidOperationException("安装包缺少技能效果目录。");
        var data = JsonSerializer.Deserialize<Catalog>(stream, Creation.Format)
            ?? throw new InvalidDataException("技能效果目录为空。");
        data.Choices.Add("触发时点", data.Triggers.Keys.ToArray());
        foreach (var m in data.Modes)
            if (m.Labels.Length != 3 || !data.Choices.ContainsKey(m.First) || !data.Choices.ContainsKey(m.Second))
                throw new InvalidDataException($"技能目录字段缺失：{m.Name}");
        return data;
    }

    public static SkillMode Mode(string effect) => ByName.GetValueOrDefault(effect)
        ?? throw new InvalidDataException($"不认识效果“{effect}”，请从效果目录选择。");

    public static string[] Options(string key) => Data.Choices.GetValueOrDefault(key)
        ?? throw new InvalidDataException($"缺少“{key}”的选项。");

    public static string TriggerHint(string trigger) => Data.Triggers.GetValueOrDefault(trigger, "");

    public static string Label(SkillMode mode, string first, string second, int field) => (mode.Name, field) switch
    {
        ("属性增减" or "探索点变动" or "资源恢复", 1 or 2) when second.Contains("百分比") =>
            field == 1 ? "初值（%）" : "每级成长（百分点）",
        ("直接伤害", 1) => second == "固定值" ? "伤害点数" : "伤害倍率（%）",
        ("多段攻击", 2) => second == "固定值" ? "每段伤害点数" : "每段倍率（%）",
        ("生命流失" or "复活", 1) => first == "固定值" ? "生命点数" : "生命比例（%）",
        ("护盾", 1) => first == "固定值" ? "护盾点数" : "护盾倍率（%）",
        ("减伤与格挡", 1) => second == "比例减免" ? "减免比例（%）" : "减免点数",
        ("魔法强化", 1) => second switch { "降低耗魔" => "减少魔法点数", "延长持续" => "额外轮数", _ => "增幅（%）" },
        ("层数变化", 1) when first == "设定" => "初始层数",
        ("商店与交易", 1) when second == "价格折扣" => "折扣（%）",
        _ => mode.Labels[field - 1]
    };

    /// <summary>对不适用的字段不显示输入框，导入时也不得保留其历史值。</summary>
    public static bool Visible(string effect, string first, string second, int field)
    {
        SkillMode m = Mode(effect);
        if ((field == 4 ? m.Reference : m.Labels[field - 1]) == "—") return false;
        return (effect, field) switch
        {
            ("属性换算", 4) => first == "专用计数",
            ("层数变化", 1 or 2) => first != "清空",
            ("层数变化", 3) => first == "按阈值结算",
            ("溅射伤害", 2) => first is "周围八格" or "十字",
            ("减伤与格挡", 1) => second != "完全格挡",
            ("减伤与格挡", 2) => second == "消耗魔法抵挡",
            ("护盾", 1) => first != "原生护盾",
            ("反击与反射", 4) => first == "追加法术" || second == "指定法术",
            ("免疫与必中", 1) => second == "限时",
            ("复活", 4) => second == "资源足够时",
            ("施加状态", 3) => second == "叠加",
            ("添加印记", 2) => first == "叠加",
            ("清除效果", 1) => second == "指定数量",
            ("清除效果", 4) => first is "指定状态" or "印记",
            ("形态与光环", 1) => second == "轮数到期",
            ("形态与光环", 2) => second == "能量耗尽",
            ("追加施法", 4) => first != "重复原法术",
            ("魔法强化", 4) => first == "指定法术",
            ("卷轴转换", 1) => first == "指定阶位",
            ("召唤单位", 3) => second == "限时",
            ("召唤物强化", 1) => second is not ("立即攻击" or "分裂"),
            ("召唤物强化", 2) => second is "立即攻击" or "分裂",
            ("召唤物强化", 4) => first != "全部召唤物",
            ("敌方转化", 1) => first == "临时控制",
            ("敌方转化", 3) => first == "驯服",
            ("道具补给", 2) => second is "按层补给" or "按轮补给",
            ("掉落与夺取", 2) => first == "开箱加权",
            ("制作与兑换", 1) => second != "无",
            ("装备与道具强化", 1) => second == "升级",
            ("装备与道具强化", 2) => second is "属性放大" or "威力提升",
            ("称号调整", 4) => first == "指定称号",
            ("石板与楼层", 4) => first == "开启通道",
            ("分支结算", 1) => first == "加权随机" || second == "随机取一",
            ("分支结算", 2) => first == "条件优先级",
            _ => true
        };
    }

    private static readonly Dictionary<string, SkillCard> Presets = StatCards.Examples()
        .Concat(CombatCards.Examples()).Concat(WorldCards.Examples())
        .Append(new("授予招式", "常驻", "规则对象", "技能自身", "自定义招式", "无消耗", 0, 1, 0, "无敌斩"))
        .Append(new("分支结算", "入层", "规则对象", "技能自身", "加权随机", "随机取一", 1, Reference: "补给"))
        .ToDictionary(c => c.Effect);

    public static SkillCard Default(string effect) => Presets[Mode(effect).Name];

    public static string Usage(string effect)
    {
        var c = Default(effect);
        string hint = $"{c.Trigger} · {c.Scope} · {c.First} / {c.Second}";
        if (c.Reference != "") hint += $" · {c.Reference}";
        return effect switch
        {
            "分支结算" => "同名组内按权重选一项，每张分支卡后面紧跟一张同触发的事件卡。",
            "授予招式" => "需要主动触发卡。多招式可在效果条件填写“招式=名称”，空条件对所有招式生效。",
            "层数加成" => "先添加同名的层数变化，实际加成将随计数变化。",
            _ => hint
        };
    }

    private static string Guide()
    {
        var text = new StringBuilder("单选字典（字段名=候选项）\n");
        foreach (var (key, values) in Data.Choices)
            text.AppendLine($"{key}={string.Join('/', values)}");
        text.AppendLine("每行依次为 effect、first选项组、second选项组、value1、value2、value3、reference、规则。— 表示不传。");
        foreach (var mode in Modes)
            text.AppendLine($"{mode.Name}|{mode.First}|{mode.Second}|{string.Join('|', mode.Labels)}|{mode.Reference}|{mode.Hint} 可用搭配：{Usage(mode.Name)}");
        return text.ToString();
    }
}
