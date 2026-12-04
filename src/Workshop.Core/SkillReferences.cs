using System.Text.RegularExpressions;

namespace Workshop.Core;

/// <summary>由配置表适配器根据目标编号解析，避免从界面选项的显示文字截取名称。</summary>
public sealed record EffectTarget(string Code, string? Item = null, string? Tier = null, string? Suit = null,
    int? Divisor = null, string? Topic = null, string? ExtraValue = null, string Name = "", string Unit = "");

public sealed record SkillReference(string Token, string Label);

/// <summary>效果引用的键、中文名和取值规则。编辑菜单、预览和保存共用此表。</summary>
internal sealed record SkillKey(string Id, string Name, Func<EditField, string?> Read)
{
    public static readonly SkillKey Prop = new("prop", "效果", f => int.TryParse(f.Value, out _) ? f.Value : null);
    public static readonly SkillKey[] All =
    [
        Prop,
        new("item", "物品", f => f.Target?.Invoke()?.Item),
        new("tier", "阶位", f => f.Target?.Invoke()?.Tier),
        new("suit", "套装", f => f.Target?.Invoke()?.Suit)
    ];

    public string Key(int index) => index == 1 ? Id : Id + index;

    public static SkillKey? Parse(string key, out int index)
    {
        var match = Regex.Match(key, @"\A([a-z]+)([0-9]*)\z");
        string suffix = match.Groups[2].Value;
        index = suffix.Length == 0 ? 1 :
            suffix.Length == 1 && suffix[0] is >= '1' and <= '8' ? suffix[0] - '0' : 0;
        return All.FirstOrDefault(k => k.Id == match.Groups[1].Value);
    }
}
