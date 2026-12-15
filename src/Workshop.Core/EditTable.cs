using System.ComponentModel;
using System.Globalization;

namespace Workshop.Core;

/// <summary>指向物品表编号的选项。技能效果通过动作区分引用同一道具的多个选项。</summary>
public sealed record ItemOption(int Id, string Action = "", Creation? Work = null);

/// <summary>由所选出战冈布奥提供的一组迷宫初始道具。</summary>
public sealed record BattleItemSlot(EditField Item, EditField Amount)
{
    public const string Empty = "不携带";
}

/// <summary>一个选项或受范围限制的数字字段。草稿始终使用玩家看到的数值。</summary>
public sealed class EditField(string label, string original, IReadOnlyList<string>? options = null,
    int min = 0, int max = 999999, bool allowDecimal = false, int decimalPlaces = 2) : INotifyPropertyChanged
{
    public string Label => label;
    public bool InlineChoice { get; init; }
    public IReadOnlyDictionary<string, string>? OptionHints { get; init; }
    public IReadOnlyDictionary<string, ItemOption>? ItemOptions { get; init; }
    public string? SelectedHint => OptionHints?.GetValueOrDefault(Value);
    public string Group { get; set; } = "";
    /// <summary>可在技能文案中引用的效果槽编号，从 1 开始。其他字段为 0。</summary>
    public int NumericSlot { get; init; }
    public EditField? SlotChoice { get; init; }
    private EditField? parameter;
    public string ResetValue => parameter?.Original ?? Original;
    public bool CanReset => Value != ResetValue;
    public string DisplayLabel => NumericSlot == 0 ? parameter?.Label ?? Label :
        $"效果 {NumericSlot} · {SkillText.SlotKey(NumericSlot)}";
    public string? EffectHeading => NumericSlot > 0 && SlotChoice == null && Target?.Invoke() is { } target
        ? (target.Name.Length == 0 ? target.Unit : target.Name + " · " + target.Unit) : null;
    public Func<EffectTarget?>? Target { get; init; }
    public string Original { get; } = original;
    internal IReadOnlyList<string>? ChoiceSet => options;
    public IReadOnlyList<string>? Options => activeOptions?.Invoke() ?? options;
    public bool FixedValue => NumericSlot > 0 && Options?.Count == 1;
    private Func<IReadOnlyList<string>?>? activeOptions;
    private Func<int>? limit;
    private Func<int>? lowerLimit;
    public string Hint => parameter?.Hint ?? (Options != null ? "从列表选择" :
        $"{Minimum} 至 {Maximum}" + (allowDecimal ? $"，最多 {decimalPlaces} 位小数" : ""));
    public (int Min, int Max, bool Fractional, int Places) NumericRange =>
        (Minimum, Maximum, allowDecimal, decimalPlaces);
    private int Minimum => lowerLimit?.Invoke() ?? min;
    private int Maximum => limit?.Invoke() ?? max;
    public bool Visible { get; private set; } = true;
    public bool OriginallyVisible { get; private set; } = true;

    /// <summary>切换套装效果时，使用该效果参数的名称、范围、精度和初始值。</summary>
    public void SetParameterFrom(EditField choice, Func<string, EditField?> lookup)
    {
        parameter = lookup(choice.Value);
        choice.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(Value)) return;
            parameter = lookup(choice.Value);
            Value = parameter?.Original ?? Original;
            PropertyChanged?.Invoke(this, new(nameof(DisplayLabel)));
            PropertyChanged?.Invoke(this, new(nameof(Hint)));
            PropertyChanged?.Invoke(this, new(nameof(ResetValue)));
            PropertyChanged?.Invoke(this, new(nameof(CanReset)));
        };
    }

    /// <summary>关联仅在指定效果下适用的参数。选择不新增时撤销新增数值。</summary>
    public void ShowWhen(EditField choice, Predicate<string> applies, bool resetWhenHidden = false)
    {
        OriginallyVisible = Visible = applies(choice.Value);
        choice.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(Value)) return;
            Visible = applies(choice.Value);
            if (!Visible && resetWhenHidden) Value = Original;
            PropertyChanged?.Invoke(this, new(nameof(Visible)));
            PropertyChanged?.Invoke(this, new(nameof(Changed)));
        };
    }

    /// <summary>特殊效果仅允许本版已有参数，切换为普通效果时恢复数值输入。</summary>
    public void SetOptionsFrom(EditField choice, string special, IReadOnlyList<string> values, string fallback)
    {
        activeOptions = () => choice.Value == special ? values : null;
        choice.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(Value)) return;
            if (!IsValid) Value = choice.Value == special ? fallback : Original;
            if (!IsValid) Value = min.ToString(CultureInfo.InvariantCulture);
            PropertyChanged?.Invoke(this, new(nameof(Options)));
            PropertyChanged?.Invoke(this, new(nameof(FixedValue)));
            PropertyChanged?.Invoke(this, new(nameof(Hint)));
        };
    }

    public void SetLimitFrom(EditField choice, Func<string, int> lookup, Func<string, int>? minimum = null)
    {
        limit = () => lookup(choice.Value);
        if (minimum != null) lowerLimit = () => minimum(choice.Value);
        choice.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(Value)) PropertyChanged?.Invoke(this, new(nameof(Hint)));
        };
    }
    public bool Changed => Visible && Original != Value;
    public string Value
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            PropertyChanged?.Invoke(this, new(nameof(Value)));
            PropertyChanged?.Invoke(this, new(nameof(SelectedHint)));
            PropertyChanged?.Invoke(this, new(nameof(CanReset)));
            PropertyChanged?.Invoke(this, new(nameof(Changed)));
        }
    } = original;
    public event PropertyChangedEventHandler? PropertyChanged;

    public bool IsValid => (parameter ?? this).ValidateValue(Value);

    private bool ValidateValue(string text) => Options != null ? Options.Contains(text)
        : allowDecimal ? decimal.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value)
            && value >= Minimum && value <= Maximum && value.Scale <= decimalPlaces
            && text == value.ToString(CultureInfo.InvariantCulture)
        : int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int n)
            && n >= Minimum && n <= Maximum && text == n.ToString(CultureInfo.InvariantCulture);
}

public sealed record EditEntry(string Title, string Description, IReadOnlyList<EditField> Fields)
{
    public IReadOnlyList<BattleItemSlot> BattleItems { get; init; } = [];
    public IEnumerable<EditField> AllFields => BattleItems.Count == 0 ? Fields
        : Fields.Concat(BattleItems.SelectMany(slot => new[] { slot.Item, slot.Amount }));
    public string? MountedDetails { get; init; }
    public string? LevelGroup { get; init; }
    public SkillText? SkillText { get; init; }
    // 无独立描述时，仅为选中的记录创建效果预览。生成内容不参与游戏描述写入。
    public SkillText? PreviewText => SkillText ?? (Fields.Any(f => f.NumericSlot > 0)
        ? field ??= new SkillText("", Fields) : null);
    public string Summary { get; init; } = "";
    public bool Changed => SkillText?.Changed == true || AllFields.Any(f => f.Changed);
    public bool IsBoss { get; init; }
    public IReadOnlyList<int> MapIds { get; init; } = [];
    public MapSection Section { get; init; }
    public bool Matches(string query) => Title.Contains(query, StringComparison.OrdinalIgnoreCase)
        || MapIds.Count > 0 && int.TryParse(query, out int area) && MapIds.Contains(area)
        || Section != MapSection.Dp && Description.Contains(query, StringComparison.OrdinalIgnoreCase)
        || Summary.Contains(query, StringComparison.OrdinalIgnoreCase)
        || SkillText?.Preview.Contains(query, StringComparison.OrdinalIgnoreCase) == true
        || AllFields.Any(f => f.Label.Contains(query, StringComparison.OrdinalIgnoreCase)
            || f.Options != null && f.Value.Contains(query, StringComparison.OrdinalIgnoreCase));
}

public enum MapSection { None, Area, Enemy, Dp }

public sealed class EditTable(IReadOnlyList<EditEntry> entries, Func<byte[]> render)
{
    public IReadOnlyList<EditEntry> Entries => entries;
    public bool Changed => entries.Any(e => e.Changed);

    /// <summary>将当前等级已改动的字段复制到同一技能的其他等级。槽位或效果类型不同则整组停止。</summary>
    public int CopyToOtherLevels(EditEntry source)
    {
        if (source.LevelGroup == null || !entries.Contains(source))
            throw new InvalidOperationException("没有可关联的技能等级。");
        if (!source.Changed) throw new InvalidOperationException("请先修改当前等级。");
        bool effects = source.Fields.Any(f => f.Changed);
        bool description = source.SkillText?.Changed == true;
        var targets = entries.Where(e => e != source && e.LevelGroup == source.LevelGroup).ToArray();
        foreach (var target in targets)
        {
            if (target.Changed)
                throw new InvalidOperationException($"{target.Title} 已有草稿，请逐级修改。");
            if (description && target.SkillText == null)
                throw new InvalidOperationException("目标等级的描述不可编辑。");
            if (effects && (source.Fields.Count != target.Fields.Count || source.Fields.Zip(target.Fields)
                .Any(pair => pair.First.Label != pair.Second.Label || pair.First.ChoiceSet != pair.Second.ChoiceSet)))
                throw new InvalidOperationException("不同等级的效果槽位或类型不一致，请逐级修改。");
        }
        foreach (var target in targets)
        {
            if (description) target.SkillText!.CopyFrom(source.SkillText!);
            foreach (var (from, to) in source.Fields.Zip(target.Fields))
                if (from.Changed) to.Value = from.Value;
        }
        return targets.Length;
    }

    public byte[] Render()
    {
        foreach (var e in entries)
            foreach (var f in e.AllFields)
                if (f.Changed && !f.IsValid)
                    throw new InvalidDataException($"{e.Title} · {f.Label} 请填写有效值（{f.Hint}）。");
        return render();
    }
}
