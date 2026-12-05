using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Text.Unicode;

namespace Workshop.Core;

public enum CreationKind { Skill, Item }

public sealed record EffectRule(string Code, string Label, int Max, bool RequiresItem = false);

public sealed record CreationEffect(string Code, int Amount, int Growth, int ItemId = 0)
{
    public int At(int level) => checked(Amount + Growth * (level - 1));
}

/// <summary>独立于游戏文件的个人作品。展示模板只引用效果，不能执行脚本。</summary>
public sealed record Creation(int Version, CreationKind Kind, string Name, string Description,
    bool ShowEffects, bool Highlight, bool NeedsSpecialUi, CreationEffect[] Effects, string Notice = "")
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public StackSkill? Stack { get; init; }
    public const int MaxDraftBytes = 384 * 1024;
    public Creation WithoutIcon() => Stack == null ? this : this with
    {
        Stack = Stack with { Icon = "", Slash = Stack.Slash is { } slash ? slash with { Icon = "" } : null }
    };
    public static IReadOnlyList<int> CarriedItems { get; } = [7258, 7215, 7219, 7255, 7777, 17713];

    internal static readonly JsonSerializerOptions Format = new()
    {
        WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        RespectRequiredConstructorParameters = true, RespectNullableAnnotations = true,
        AllowDuplicateProperties = false, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        Converters = { new JsonStringEnumConverter<CreationKind>(allowIntegerValues: false) },
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All), MaxDepth = 6
    };

    private static readonly IReadOnlyList<EffectRule> Skills = [
        new("attack", "攻击", 9999), new("magic", "魔力", 9999),
        new("hp", "生命上限", 9999), new("mp", "魔法上限", 9999), new("defense", "防御", 9999),
        new("healHp", "每层恢复生命", 9999), new("healMp", "每层恢复魔法", 9999),
        new("points", "每层获得探索点", 9999), new("carry", "进入迷宫携带道具", 99, true)
    ];
    private static readonly IReadOnlyList<EffectRule> Items = [
        new("healHp", "恢复生命", 500), new("healMp", "恢复魔法", 100), new("points", "获得探索点", 1500),
        new("attack", "攻击", 550), new("magic", "魔力", 250),
        new("hp", "生命上限", 1000), new("mp", "魔法上限", 300)
    ];

    [JsonIgnore] public int Levels => Kind == CreationKind.Skill ? 5 : 1;
    public static IReadOnlyList<EffectRule> Rules(CreationKind kind) => kind switch
    {
        CreationKind.Skill => Skills, CreationKind.Item => Items,
        _ => throw new InvalidDataException("未知作品类型。")
    };

    public static Creation New(CreationKind kind) => kind == CreationKind.Skill
        ? new(1, kind, "坚韧意志", "专属技能 · 第 {等级} 级", true, true, false, [new("attack", 1, 1)])
        : new(1, kind, "清泉露", "使用后生效", true, true, false, [new("healHp", 20, 0)]);

    public static Creation NewStackSkill() =>
        new(2, CreationKind.Skill, "剑心犹在", "剑意随探索和战斗积累。", true, true, false, [])
        { Stack = new() { CritChance = 35 } };

    public static Creation NewLinkedSkill()
    {
        var passive = NewStackSkill();
        return passive with
        {
            Version = 3, Stack = passive.Stack! with { Slash = new() { LifeSteal = 40 }, Hit = new("slash", 255, 195, 73, 360, 2) }
        };
    }

    public static Creation NewPassive() => NewStackSkill() with
    {
        Name = "新叠层被动", Description = "",
        Stack = new(FloorGain: 0, BossGain: 1, Attack: 1) { Critical = false }
    };

    public static Creation NewActive() => NewPassive() with
    {
        Name = "新主动技能",
        Stack = new(Initial: 10, Attack: 0) { Critical = false, Cap = 30, Active = new(10, 1, "剑意", 5, 20) }
    };

    private EffectRule Rule(CreationEffect effect) => Rules(Kind).FirstOrDefault(r => r.Code == effect.Code)
        ?? throw new InvalidDataException($"当前类型不支持效果 {effect.Code}。");

    internal static void CheckName(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 32 || name != name.Trim() ||
            name.Any(char.IsControl) || name.IndexOfAny(['{', '}', '"', '\\', '[', ']', '⟦', '⟧']) >= 0)
            throw new InvalidDataException("名称需为单行 1–32 字，不含参数和首尾空白。");
    }

    public void Validate()
    {
        if (Version != (Stack == null ? 1 : Stack.Slash == null ? 2 : 3))
            throw new InvalidDataException("作品格式版本与技能类型不一致。");
        CheckName(Name);
        if (Description == null || Description.Length > 1024 || Notice == null || Notice.Length > 128)
            throw new InvalidDataException("说明限 1024 字，提示限 128 字。");
        foreach (var input in new[] { Name, Description, Notice })
            if (input.IndexOfAny(['"', '\\', '[', ']', '⟦', '⟧']) >= 0 ||
                input.Any(c => char.IsControl(c) && c is not ('\r' or '\n')))
                throw new InvalidDataException("请用中文引号，移除反斜杠、方括号、游戏标记或控制字符。");
        if (Stack != null)
        {
            if (Kind != CreationKind.Skill || Effects is not { Length: 0 } || Notice.Length != 0)
                throw new InvalidDataException("叠层和主动技能不能混用普通效果槽或入场说明。");
            Stack.Validate();
        }
        else if (Effects is not { Length: >= 1 and <= 4 })
            throw new InvalidDataException("请配置 1–4 项效果。");
        var codes = new HashSet<string>();
        foreach (var effect in Effects)
        {
            if (effect == null) throw new InvalidDataException("效果不能为空。");
            var rule = Rule(effect);
            if (!codes.Add(rule.Code)) throw new InvalidDataException($"重复效果 · {rule.Label}");
            if (effect.Amount < 1 || effect.Amount > rule.Max ||
                effect.Growth < 0 || effect.Growth > rule.Max || effect.At(Levels) > rule.Max ||
                Levels == 1 && effect.Growth != 0)
                throw new InvalidDataException($"{rule.Label} 每级范围为 1–{rule.Max}。成长须非负，道具成长须为 0。");
            if (rule.RequiresItem ? effect.ItemId is < 1 or > 999999 : effect.ItemId != 0)
                throw new InvalidDataException("只有携带效果需要填写道具编号。");
        }
        if (Kind == CreationKind.Skill && Notice.Length > 0 && !codes.Contains("carry"))
            throw new InvalidDataException("入场附加说明需要携带道具效果。");
        for (int level = 1; level <= Levels; level++)
        {
            string body = Display(level);
            if (string.IsNullOrWhiteSpace(body) || body.Length > 2048)
                throw new InvalidDataException("请填写说明或展示效果，展开后限 2048 字。");
            if (NoticeAt(level).Length > 256) throw new InvalidDataException("提示展开后限 256 字。");
        }
    }

    private string Summary(CreationEffect e, int level)
    {
        var rule = Rule(e);
        return rule.RequiresItem ? $"{rule.Label} #{e.ItemId} × {e.At(level)}" : $"{rule.Label} +{e.At(level)}";
    }

    public string EffectsAt(int level) => Stack?.Summary() ?? string.Join("\n", Effects.Select(e => Summary(e, level)));
    private string Paint(string value) => Highlight ? "[blue]" + value + "[-]" : value;

    private string Expand(string input, int level, bool color)
    {
        if (level < 1 || level > Levels) throw new ArgumentOutOfRangeException(nameof(level));
        var result = input.ReplaceLineEndings("\n").Replace("{等级}", level.ToString());
        if (Stack != null) result = Stack.Expand(result, color ? Paint : v => v);
        for (int i = 0; i < Effects.Length; i++)
        {
            string value = Effects[i].At(level).ToString(), line = Summary(Effects[i], level);
            result = result.Replace("{" + (i + 1) + "}", color ? Paint(value) : value)
                .Replace("{效果" + (i + 1) + "}", color ? Paint(line) : line);
        }
        if (result.IndexOfAny(['{', '}']) >= 0)
            throw new InvalidDataException("说明或提示中有未识别的参数。请从“插入参数”选择。");
        if (Regex.IsMatch(result, @"\A[a-zA-Z0-9_]*desc_[a-zA-Z0-9_]+\z"))
            throw new InvalidDataException("文案不能使用游戏词条编号。");
        return result;
    }

    public string NoticeAt(int level) => Expand(Notice, level, false);
    public string Display(int level)
    {
        string body = Expand(Description, level, true);
        if (!ShowEffects) return body;
        var lines = EffectsAt(level).Split('\n').Select(Paint);
        return string.Join("\n", body.Length == 0 ? lines : lines.Prepend(body));
    }

    public string ToJson()
    {
        Validate();
        return JsonSerializer.Serialize(this, Format);
    }

    public static Creation FromJson(string json)
    {
        if (json.Length > MaxDraftBytes || System.Text.Encoding.UTF8.GetByteCount(json) > MaxDraftBytes)
            throw new InvalidDataException("作品文件过大。");
        try
        {
            var result = JsonSerializer.Deserialize<Creation>(json, Format)
                ?? throw new InvalidDataException("作品为空。");
            result.Validate();
            return result;
        }
        catch (JsonException e) { throw new InvalidDataException("作品格式错误 · " + e.Message, e); }
    }
}
