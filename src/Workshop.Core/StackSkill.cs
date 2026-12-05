using System.Text.Json;
using System.Text.Json.Serialization;

namespace Workshop.Core;

/// <summary>释放和命中共用的声明式特效。只允许固定图案，不加载外部代码。</summary>
public sealed record SkillFx(string Pattern, int R, int G, int B, int Duration, int Count)
{
    public void Validate()
    {
        if (Pattern is not ("ring" or "slash" or "burst") || R is < 0 or > 255 ||
            G is < 0 or > 255 || B is < 0 or > 255 || Duration is < 150 or > 1200 || Count is < 1 or > 12)
            throw new InvalidDataException("特效图案、颜色、时长或数量超出范围。");
    }

    public string ToJson()
    {
        Validate();
        return JsonSerializer.Serialize(this, Creation.Format);
    }

    public static SkillFx FromJson(string json)
    {
        if (json.Length > 4096) throw new InvalidDataException("特效文件过大。");
        try
        {
            var fx = JsonSerializer.Deserialize<SkillFx>(json, Creation.Format)
                ?? throw new InvalidDataException("特效为空。");
            fx.Validate();
            return fx;
        }
        catch (JsonException e) { throw new InvalidDataException("特效格式无效。", e); }
    }
}

public sealed record StateOption(int Id, string Name, string Unit, int Max);

/// <summary>复用玩家自身的原生战斗状态，名称只作用于当前施加的实例。</summary>
public sealed record ActiveState(int Cost, int StateId, string Name, int Turns, int Power)
{
    public static IReadOnlyList<StateOption> Options { get; } = [
        new(1, "祝福术", "攻击加值", 9999), new(2, "毁灭之刃", "攻击加值", 9999),
        new(3, "石肤术", "减伤百分比", 99)
    ];
    [JsonIgnore] public StateOption Option => Options.FirstOrDefault(o => o.Id == StateId)
        ?? throw new InvalidDataException("不支持此原生状态。");
    [JsonIgnore] public string Effect => StateId == 3 ? $"石肤术 · 减伤 {Power}%" : $"{Option.Name} · {Option.Unit} {Power}，" +
        (StateId == 1 ? "攻击必中" : "攻击时敌人无法反击");

    internal void Validate()
    {
        Creation.CheckName(Name);
        if (Cost is < 1 or > 9999 || Turns is < 1 or > 999 || Power < 1 || Power > Option.Max)
            throw new InvalidDataException($"消耗范围 1–9999，持续 1–999 轮，{Option.Unit}范围 1–{Option.Max}。");
    }
}

/// <summary>附属于同一被动的连斩，消耗独立剑气。攻击参数取包含被动加成的当前面板值。</summary>
public sealed record LinkedSlash([property: JsonRequired] string Name = "无敌斩",
    [property: JsonRequired] int Hits = 12, [property: JsonRequired] int BasePercent = 100,
    [property: JsonRequired] int PerStack = 2, [property: JsonRequired] int Cost = 0, string Icon = "")
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int LifeSteal { get; init; }

    public long DamageAt(long attack, long magic, int stacks)
    {
        var damage = ((decimal)attack + magic) * (BasePercent + (long)PerStack * stacks) / 100;
        return (long)Math.Clamp(damage, 0, long.MaxValue);
    }

    internal void Validate()
    {
        Creation.CheckName(Name);
        if (LifeSteal is < 0 or > 100) throw new InvalidDataException("连斩吸血率应为 0–100%。");
        if (Hits is < 1 or > 30 || BasePercent is < 1 or > 999 || PerStack is < 0 or > 999 || Cost is < 0 or > 100)
            throw new InvalidDataException("连斩次数限 1–30，基础倍率限 1–999，每层增幅限 0–999，剑气消耗限 0–100。");
        StackSkill.ValidateIcon(Icon);
    }
}

/// <summary>同一套积累规则用于被动层数或主动技能能量。五个技能等级共用规则。</summary>
public sealed record StackSkill([property: JsonRequired] int Initial = 0, [property: JsonRequired] int Interval = 10,
    [property: JsonRequired] int FloorGain = 3, [property: JsonRequired] int MonsterGain = 1,
    [property: JsonRequired] int BossGain = 5, [property: JsonRequired] int Attack = 10,
    [property: JsonRequired] int CritBase = 100, [property: JsonRequired] int CritGain = 2, string Icon = "")
{
    [JsonRequired]
    public bool Critical { get; init; } = true;
    // 未设置时沿用旧作的必定触发，同时保留原作品的字节和编号。
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? CritChance { get; init; }
    [JsonRequired]
    public int Cap { get; init; }
    public ActiveState? Active { get; init; }
    public SkillFx? Cast { get; init; }
    public SkillFx? Hit { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public LinkedSlash? Slash { get; init; }

    public int Stacks(int descended, int kills, int bosses)
    {
        long total = Initial + (long)kills * MonsterGain + (long)bosses * BossGain;
        if (Interval > 0) total += (long)(descended / Interval) * FloorGain;
        return (int)Math.Clamp(total, 0L, Cap == 0 ? int.MaxValue : Cap);
    }
    public long AttackAt(int stacks) => (long)stacks * Attack;
    public long CritAt(int stacks) => CritBase + (long)stacks * CritGain;

    public void Validate()
    {
        if (CritChance is < 0 or > 100) throw new InvalidDataException("暴击率应为 0–100%。");
        if (Initial is < 0 or > 9999 || Interval is < 0 or > 999 ||
            FloorGain is < 0 or > 999 || MonsterGain is < 0 or > 999 || BossGain is < 0 or > 999 ||
            Attack is < 0 or > 999 || CritBase is < 100 or > 999 || CritGain is < 0 or > 999 ||
            Cap is < 0 or > 999999 || Cap != 0 && Initial > Cap)
            throw new InvalidDataException("初始值限 0–9999，间隔和增量限 0–999，基础倍率限 100–999，上限须为 0 或在初始值与 999999 之间。");
        bool gains = Interval * FloorGain + MonsterGain + BossGain > 0;
        if (Slash is { } slash)
        {
            slash.Validate();
            if (Active != null || !gains && slash.Cost > 0)
                throw new InvalidDataException("连斩须绑定叠层被动。设置剑气消耗时，至少启用一项剑气来源。");
        }
        if (Active is { } active)
        {
            active.Validate();
            if (Attack != 0 || Critical || Cap > 0 && active.Cost > Cap || !gains && Initial < active.Cost)
                throw new InvalidDataException("主动技能不能带被动攻击加成，且能量必须能达到释放消耗。");
        }
        else
        {
            bool canStack = gains || Initial > 0;
            bool buffsAttack = canStack && Attack > 0;
            bool buffsDamage = Critical && CritChance != 0 && (CritBase > 100 || canStack && CritGain > 0);
            if (Cast != null && Slash == null || !(buffsAttack || buffsDamage))
                throw new InvalidDataException("被动技能需要有效的攻击或暴击配置。释放特效仅用于主动技能。");
        }
        Cast?.Validate();
        Hit?.Validate();
        ValidateIcon(Icon);
    }

    internal static void ValidateIcon(string icon)
    {
        if (icon == "") return;
        Span<byte> bytes = stackalloc byte[64 * 64 * 4];
        if (icon == null || icon.Length != 21848 || !Convert.TryFromBase64String(icon, bytes, out int length) ||
            length != bytes.Length) throw new InvalidDataException("图标需要 64×64 的 RGBA 数据。");
        for (int i = 3; i < bytes.Length; i += 4)
            if (bytes[i] > 0) return;
        throw new InvalidDataException("图标完全透明。");
    }

    internal string Expand(string value, Func<string, string> paint)
    {
        var parameters = new Dictionary<string, object>
        {
            ["初始层数"] = Initial, ["间隔"] = Interval, ["下楼"] = FloorGain, ["小怪"] = MonsterGain,
            ["首领"] = BossGain, ["上限"] = Cap == 0 ? "不限" : Cap
        };
        if (Active is { } active)
        {
            parameters["消耗"] = active.Cost;
            parameters["状态"] = active.Name;
            parameters["回合"] = active.Turns;
            parameters["强度"] = active.Power;
        }
        else
        {
            parameters["攻击"] = Attack;
            parameters["基础倍率"] = CritBase;
            parameters["暴击"] = CritGain;
            parameters["暴击率"] = Critical ? CritChance ?? 100 : 0;
            if (Slash is { } slash)
            {
                parameters["招式"] = slash.Name;
                parameters["斩数"] = slash.Hits;
                parameters["斩击倍率"] = slash.BasePercent;
                parameters["斩击增幅"] = slash.PerStack;
                parameters["斩击消耗"] = slash.Cost;
                parameters["吸血率"] = slash.LifeSteal;
            }
        }
        foreach (var (key, v) in parameters) value = value.Replace("{" + key + "}", paint(v.ToString()!));
        return value;
    }

    public string Summary()
    {
        string unit = Active == null ? "层" : "点能量";
        var lines = new List<string> { $"入场 {Initial} {unit}" + (Cap == 0 ? "" : $"，上限 {Cap}") };
        if (Interval > 0 && FloorGain > 0) lines.Add($"每下 {Interval} 层 +{FloorGain} {unit}");
        if (MonsterGain > 0) lines.Add($"击杀普通怪 +{MonsterGain} {unit}");
        if (BossGain > 0) lines.Add($"击杀首领 +{BossGain} {unit}");
        if (Active is { } a) lines.Add($"消耗 {a.Cost} 点，获得「{a.Name}」{a.Turns} 轮\n{a.Effect}");
        if (Attack > 0) lines.Add($"每层攻击 +{Attack}");
        if (Critical && CritChance.HasValue) lines.Add($"普攻暴击率 {CritChance}%");
        if (Critical) lines.Add($"普攻暴击伤害（{CritBase} + 层数 × {CritGain}）%");
        if (Slash is { } slash)
        {
            lines.Add($"{slash.Name} · 每层限 1 次" + (slash.Cost > 0 ? $"，消耗 {slash.Cost} 剑气" : ""));
            lines.Add($"本回合无敌，对可见敌人共斩击 {slash.Hits} 次");
            lines.Add($"每击（攻击 + 魔力）×（{slash.BasePercent} + 层数 × {slash.PerStack}）%");
            if (slash.LifeSteal > 0) lines.Add($"吸血 {slash.LifeSteal}% · 按敌人实际损失的生命计算，可超过面板最大生命");
        }
        return string.Join("\n", lines);
    }
}
