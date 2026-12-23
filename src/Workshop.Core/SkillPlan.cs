using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Workshop.Core;

/// <summary>独立保存页面配置，不把尚未支持的组合传给游戏。</summary>
public sealed partial record SkillPlan(string Name, string Description, SkillCard[] Cards)
{
    [JsonRequired] public int Version { get; init; } = 4;
    public bool ShowEffects { get; init; } = true;
    public bool Highlight { get; init; } = true;
    public bool NeedsSpecialUi { get; init; }
    public string Notice { get; init; } = "";
    public string Icon { get; init; } = "";
    public string SlashIcon { get; init; } = "";
    public SkillFx? Hit { get; init; }
    public SkillFx? Cast { get; init; }

    public const int MaxBytes = 2 * 1024 * 1024;
    private static readonly JsonSerializerOptions Format = new(Creation.Format)
        { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    public SkillPlan WithoutIcons() => this with { Icon = "", SlashIcon = "" };

    public void Validate()
    {
        if (Version != 4 || Cards == null) throw new InvalidDataException("请使用第 4 版技能方案。");
        Creation.CheckName(Name);
        CheckText(Description, 1024, "说明", true);
        CheckText(Notice, 128, "入场提示", true);
        StackSkill.ValidateIcon(Icon);
        StackSkill.ValidateIcon(SlashIcon);
        Hit?.Validate();
        Cast?.Validate();
        if (InactiveCritical is { } crit && (crit.Chance is < 0 or > 100 ||
            crit.BasePercent is < 100 or > 999 || crit.PerStack is < 0 or > 999))
            throw new InvalidDataException("保留的暴击参数越界。");
        for (int i = 0; i < Cards.Length; i++)
        {
            try { ValidateCard(Cards[i]); }
            catch (InvalidDataException ex) { throw new InvalidDataException($"效果 {i + 1} · {ex.Message}", ex); }
        }
    }

    private static void CheckText(string value, int limit, string label, bool multiline = false)
    {
        if (value == null || value.Length > limit ||
            value.Any(c => char.IsControl(c) && !(multiline && c is '\r' or '\n')))
            throw new InvalidDataException($"{label}限 {limit} 字，不能含控制字符。");
    }

    private static void ValidateCard(SkillCard c)
    {
        static void Choice(string key, string value)
        {
            if (!SkillCatalog.Options(key).Contains(value))
                throw new InvalidDataException($"请从“{key}”下拉中选择一项，无法匹配“{value}”。");
        }
        if (c?.Effect == null) throw new InvalidDataException("请选择效果。");
        var m = SkillCatalog.Mode(c.Effect);
        Choice("触发时点", c.Trigger);
        Choice("对象", c.Target);
        Choice(c.Target, c.Scope);
        Choice(m.First, c.First);
        Choice(m.Second, c.Second);
        CheckText(c.Reference, 128, "名称或编号");
        CheckText(c.Condition, 256, "补充条件");
        if (c.Count < 0 || c.Chance is < 0 or > 100 || c.Rounds < 1 || c.TurnCost < 0 || c.Interval < 0)
            throw new InvalidDataException("概率须为 0–100，轮次至少为 1，数量、消耗与间隔不得为负。");
        if (c.Trigger != "主动" && c.TurnCost != 0)
            throw new InvalidDataException("仅主动施放可消耗行动回合。");
        int?[] values = [c.Value1, c.Value2, c.Value3];
        for (int i = 0; i < values.Length; i++)
        {
            if (!values[i].HasValue) continue;
            if (!SkillCatalog.Visible(c.Effect, c.First, c.Second, i + 1))
                throw new InvalidDataException($"当前选项不使用 value{i + 1}，请移除此字段。");
            bool limited = m.Labels[i] is "暴击率%" or "生命阈值%" or "选取比例%" or "吸取比例%" or "跨层保留%"
                || i == 0 && (c.Effect == "生命流失" && c.First != "固定值"
                    || c.Effect == "复活" && c.First == "生命上限" || c.Effect == "减伤与格挡" && c.Second == "比例减免");
            if (values[i] < 0 || limited && values[i] > 100)
                throw new InvalidDataException($"请核对“{m.Labels[i]}”的范围。");
        }
        if (c.Reference != "" && !SkillCatalog.Visible(c.Effect, c.First, c.Second, 4))
            throw new InvalidDataException("当前选项不使用名称或编号。");
    }

    public string ToJson()
    {
        Validate();
        return JsonSerializer.Serialize(this, Format);
    }

    public static SkillPlan FromJson(string json)
    {
        if (Encoding.UTF8.GetByteCount(json) > MaxBytes) throw new InvalidDataException("方案文件不能超过 2 MiB。");
        try
        {
            var plan = JsonSerializer.Deserialize<SkillPlan>(json, Format)
                ?? throw new InvalidDataException("方案为空。");
            plan.Validate();
            return plan;
        }
        catch (JsonException e) { throw new InvalidDataException($"技能方案格式错误，请检查 {e.Path}。", e); }
    }

    public string Summary()
    {
        var text = new StringBuilder();
        for (int i = 0; i < Cards.Length; i++)
        {
            var c = Cards[i];
            var mode = SkillCatalog.Mode(c.Effect);
            var parts = new List<string> { c.First, c.Second };
            int?[] values = [c.Value1, c.Value2, c.Value3];
            for (int j = 0; j < values.Length; j++)
                if (values[j].HasValue) parts.Add($"{SkillCatalog.Label(mode, c.First, c.Second, j + 1)} {values[j]}");
            if (c.Reference != "") parts.Add(c.Reference);
            if (c.Chance != 100) parts.Add($"概率 {c.Chance}%");
            if (c.Count != 1) parts.Add(c.Count == 0 ? "全部目标" : $"目标 {c.Count}");
            if (c.Rounds != 1) parts.Add($"执行 {c.Rounds} 次");
            if (c.TurnCost != 0) parts.Add($"消耗 {c.TurnCost} 回合");
            if (c.Interval != 1) parts.Add($"间隔 {c.Interval}");
            if (c.Condition != "") parts.Add(c.Condition);
            text.AppendLine($"{i + 1:00}  {c.Effect}  ·  {c.Trigger} / {c.Scope}")
                .AppendLine(string.Join(" · ", parts)).AppendLine();
        }
        return text.ToString().TrimEnd();
    }
}

/// <summary>一个触发条件和目标下的一项单选效果。字段含义由内置目录提供。</summary>
public sealed record SkillCard(string Effect, string Trigger, string Target, string Scope,
    string First, string Second, int? Value1 = null, int? Value2 = null, int? Value3 = null,
    string Reference = "", int Count = 1, int Chance = 100, int Rounds = 1, int TurnCost = 0,
    int Interval = 1, string Condition = "");

public sealed record SkillMode(string Name, string Group, string First, string Second, string[] Labels,
    string Reference, string Hint, string Example);
