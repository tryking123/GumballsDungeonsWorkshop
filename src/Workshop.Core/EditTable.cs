using System.ComponentModel;
using System.Globalization;

namespace Workshop.Core;

/// <summary>一个选项或受范围限制的数字字段。草稿始终使用玩家看到的数值。</summary>
public sealed class EditField(string label, string original, IReadOnlyList<string>? options = null,
    int min = 0, int max = 999999, bool allowDecimal = false) : INotifyPropertyChanged
{
    public string Label => label;
    public string Group { get; set; } = "";
    public string Original { get; } = original;
    public IReadOnlyList<string>? Options => options;
    private Func<int>? limit;
    public string Hint => options != null ? "从列表选择" :
        $"{min} 至 {Maximum}" + (allowDecimal ? "，最多 2 位小数" : "");
    private int Maximum => limit?.Invoke() ?? max;

    public void SetLimitFrom(EditField choice, Func<string, int> lookup)
    {
        limit = () => lookup(choice.Value);
        choice.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(Value)) PropertyChanged?.Invoke(this, new(nameof(Hint)));
        };
    }
    public bool Changed => Original != Value;
    public string Value
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            PropertyChanged?.Invoke(this, new(nameof(Value)));
            PropertyChanged?.Invoke(this, new(nameof(Changed)));
        }
    } = original;
    public event PropertyChangedEventHandler? PropertyChanged;

    public bool IsValid => Options != null ? Options.Contains(Value)
        : allowDecimal ? decimal.TryParse(Value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value)
            && value >= min && value <= Maximum && value.Scale <= 2
            && Value == value.ToString(CultureInfo.InvariantCulture)
        : int.TryParse(Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int n)
            && n >= min && n <= Maximum && Value == n.ToString(CultureInfo.InvariantCulture);
}

public sealed record EditEntry(string Title, string Description, IReadOnlyList<EditField> Fields)
{
    public string? LevelGroup { get; init; }
    public bool IsBoss { get; init; }
    public bool Matches(string query) => Title.Contains(query, StringComparison.OrdinalIgnoreCase)
        || Description.Contains(query, StringComparison.OrdinalIgnoreCase)
        || Fields.Any(f => f.Label.Contains(query, StringComparison.OrdinalIgnoreCase)
            || f.Options != null && f.Value.Contains(query, StringComparison.OrdinalIgnoreCase));
}

public sealed class EditTable(IReadOnlyList<EditEntry> entries, Func<byte[]> render)
{
    public IReadOnlyList<EditEntry> Entries => entries;
    public bool Changed => entries.Any(e => e.Fields.Any(f => f.Changed));

    /// <summary>将当前等级已改动的字段复制到同一技能的其他等级。槽位或效果类型不同则整组停止。</summary>
    public int CopyToOtherLevels(EditEntry source)
    {
        if (source.LevelGroup == null || !entries.Contains(source))
            throw new InvalidOperationException("没有可关联的技能等级。");
        if (!source.Fields.Any(f => f.Changed)) throw new InvalidOperationException("请先修改当前等级。");
        var targets = entries.Where(e => e != source && e.LevelGroup == source.LevelGroup).ToArray();
        foreach (var target in targets)
        {
            if (target.Fields.Any(f => f.Changed))
                throw new InvalidOperationException($"{target.Title} 已有草稿，请逐级修改。");
            if (source.Fields.Count != target.Fields.Count || source.Fields.Zip(target.Fields)
                .Any(pair => pair.First.Label != pair.Second.Label || pair.First.Options != pair.Second.Options))
                throw new InvalidOperationException("不同等级的效果槽位或类型不一致，请逐级修改。");
        }
        foreach (var target in targets)
            foreach (var (from, to) in source.Fields.Zip(target.Fields))
                if (from.Changed) to.Value = from.Value;
        return targets.Length;
    }

    public byte[] Render()
    {
        foreach (var e in entries)
            foreach (var f in e.Fields)
                if (f.Changed && !f.IsValid)
                    throw new InvalidDataException($"{e.Title} · {f.Label} 请填写有效值（{f.Hint}）。");
        return render();
    }
}
