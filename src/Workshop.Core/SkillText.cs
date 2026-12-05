using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Text.RegularExpressions;

namespace Workshop.Core;

/// <summary>同名占位符共用一个值，数字和名称都可以作键。</summary>
public sealed record ParameterData(string Key, string Value, bool ShowKey, string Note = "");

/// <summary>已识别的原生 prop 引用。仅在效果类型一致时换算预览，写回仍由游戏计算。</summary>
public sealed record PropBinding(int Slot, string EffectCode, int Divisor, bool Estimate = false);

public sealed class TextParameter(ParameterData data) : INotifyPropertyChanged
{
    public string[] DynamicValues { get; init; } = [];
    public string Note
    {
        get;
        set { field = value; PropertyChanged?.Invoke(this, new(nameof(Note))); }
    } = data.Note;
    public string Token { get; private set; } = "{" + data.Key + "}";
    public string Key
    {
        get;
        set { field = value; PropertyChanged?.Invoke(this, new(nameof(Key))); }
    } = data.Key;
    internal void RenameToken()
    {
        Token = "{" + Key + "}";
        PropertyChanged?.Invoke(this, new(nameof(Token)));
    }
    public int DisplayIndex
    {
        get;
        set { field = value; PropertyChanged?.Invoke(this, new(nameof(DisplayIndex))); }
    } = data.ShowKey ? 1 : 0;
    public string Value
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            PropertyChanged?.Invoke(this, new(nameof(Value)));
        }
    } = data.Value;
    internal ParameterData Data => new(Key, Value, DisplayIndex == 1, Note);
    public event PropertyChangedEventHandler? PropertyChanged;
}

/// <summary>单个技能等级的描述草稿。只展开一遍，避免参数被当成另一个模板。</summary>
public sealed partial class SkillText : INotifyPropertyChanged
{
    private static readonly Regex TokenPattern = new(@"\{[\p{L}\p{N}_]{1,32}\}");
    private static readonly Regex PartPattern = new(@"⟦(?<native>[^⟧]+)⟧|\{(?<key>[\p{L}\p{N}_]{1,32})(?:-(?<mode>[kv]))?\}");
    private readonly PropBinding?[] bindings;
    public static string SlotKey(int slot) => SkillKey.Prop.Key(slot) + "-v";
    private readonly ParameterData[] initial;
    private readonly Dictionary<string, (EditField Choice, EditField Amount)> slots = [];
    private string template;
    public string Original { get; }
    public string OriginalPreview { get; }
    public string OriginalParameters => string.Join("\n    ", initial.Select(p =>
        $"{{{p.Key}}} = {p.Value}（显示{(p.ShowKey ? "键" : "值")}）{p.Note}"));
    public string Hint => "用“引用效果”插入当前槽的名称（-k）或值（-v）。{item-k} 显示“物品”，{item-v} 显示物品名，{prop2-v} 取效果 2 的输入值。自定义 {层数} 跟随显示选项，{层数-k} 和 {层数-v} 分别取键和值。⟦prop-v⟧ 按技能单位预览，保存后仍由游戏计算。";
    private readonly string[] dynamicValues;
    public ObservableCollection<TextParameter> Parameters { get; } = [];
    public event PropertyChangedEventHandler? PropertyChanged;

    public SkillText(string original, IReadOnlyList<EditField> fields, ParameterData[]? values = null, PropBinding?[]? binding = null)
    {
        bindings = binding ?? [];
        template = Original = WithAliases(original);
        initial = values ?? [];
        foreach (var amount in fields)
        {
            amount.PropertyChanged += EffectChanged;
            if (amount.NumericSlot == 0) continue;
            slots.Add($"=效果{amount.NumericSlot}", (amount.SlotChoice ?? amount, amount));
        }
        dynamicValues = slots.Keys.ToArray();
        foreach (var item in initial) Add(item);
        OriginalPreview = GameText;
    }

    public string Template
    {
        get => template;
        set
        {
            template = value.ReplaceLineEndings("\n");
            foreach (Match match in PartPattern.Matches(template))
            {
                if (Parameters.Count >= 64) break;
                string key = match.Groups["key"].Value;
                if (key.Length == 0 || BuiltIn(match, out _) != null) continue;
                if (Parameters.All(p => p.Token != "{" + key + "}")) Add(new(key, key, false));
            }
            Refresh();
        }
    }

    public IEnumerable<ParameterData> Values => Parameters.Select(p => p.Data);
    public bool Changed => Template != Original || !Values.SequenceEqual(initial);
    public string Preview => string.Concat(Parts().Select(p => p.Text));
    public string StoredTemplate => PropToken.Replace(Template, "⟦prop⟧");
    public string GameText => string.Concat(Parts(false).Select(p => p.Text));

    private static SkillKey? BuiltIn(Match match, out int index)
    {
        index = 0;
        return match.Groups["mode"].Success ? SkillKey.Parse(match.Groups["key"].Value, out index) : null;
    }

    public IEnumerable<SkillReference> GetReferences()
    {
        foreach (var (choice, amount) in slots.Values)
        {
            if (choice.Value == "不新增") continue;
            foreach (var kind in SkillKey.All)
            {
                if (kind.Read(amount) is not { } value) continue;
                string key = kind.Key(amount.NumericSlot);
                yield return new($"{{{key}-v}}", $"效果 {amount.NumericSlot} · {kind.Name}值 · {value}");
                yield return new($"{{{key}-k}}", $"效果 {amount.NumericSlot} · 名称 · {kind.Name}");
            }
        }
    }

    /// <summary>自定义参数在保存时展开。原生参数只在预览时展开，保留游戏自己的计算逻辑。</summary>
    public IEnumerable<(string Text, string Note)> Parts(bool preview = true)
    {
        if (preview && Template.Length == 0 && Original.Length == 0)
        {
            foreach (var part in EffectParts()) yield return part;
            yield break;
        }
        int offset = 0;
        int propIndex = 0, attributeIndex = 0;
        foreach (Match match in PartPattern.Matches(Template))
        {
            yield return (Template[offset..match.Index], "");
            offset = match.Index + match.Length;
            if (match.Groups["native"].Success)
            {
                if (PropToken.IsMatch(match.Value))
                    yield return preview ? NativeProp(propIndex++) : ("⟦prop⟧", "");
                else
                {
                    string name = match.Groups["native"].Value;
                    yield return preview ? NativeName(name, name == "attrib" ? ++attributeIndex : 1) : (match.Value, "");
                }
                continue;
            }
            string mode = match.Groups["mode"].Value;
            if (BuiltIn(match, out int index) is { } kind)
            {
                string? current = slots.TryGetValue($"=效果{index}", out var slot) && slot.Choice.Value != "不新增"
                    ? kind.Read(slot.Amount) : null;
                string? resolved = mode == "k" && index is >= 1 and <= 8 ? kind.Name : current;
                yield return (resolved ?? (preview ? $"〔缺少{kind.Name}值〕" : match.Value),
                    $"效果 {index} · {match.Value} · {kind.Name}" + (current == null ? "" : $" = {current}"));
                continue;
            }
            if (Parameters.FirstOrDefault(p => p.Token == "{" + match.Groups["key"].Value + "}") is not { } p)
            {
                yield return (match.Value, "");
                continue;
            }
            var value = Display(p, mode);
            bool alreadyBlue = Template.LastIndexOf("[blue]", match.Index, StringComparison.Ordinal)
                > Template.LastIndexOf("[-]", match.Index, StringComparison.Ordinal);
            yield return (string.IsNullOrWhiteSpace(p.Note) || alreadyBlue ? value : $"[blue]{value}[-]", p.Note);
        }
        yield return (Template[offset..], "");
    }

    private string? Resolve(string value)
    {
        if (!value.StartsWith("=效果", StringComparison.Ordinal)) return value;
        return slots.TryGetValue(value, out var slot) && slot.Choice.Value != "不新增"
            && int.TryParse(slot.Amount.Value, out _) ? slot.Amount.Value : null;
    }

    private string Display(TextParameter p, string mode) =>
        mode == "k" || (mode == "" && p.DisplayIndex == 1) ? p.Key : Resolve(p.Value) ?? "〔无数值〕";

    private string Rewrite(TextParameter p, Func<string, string> replace) => PartPattern.Replace(Template, m =>
        BuiltIn(m, out _) == null && "{" + m.Groups["key"].Value + "}" == p.Token
            ? replace(m.Groups["mode"].Value) : m.Value);

    public TextParameter AddParameter()
    {
        int id = 1;
        while (Parameters.Any(p => p.Token == $"{{{id}}}")) id++;
        var parameter = Add(new(id.ToString(), id.ToString(), false));
        Refresh();
        return parameter;
    }

    private TextParameter Add(ParameterData data)
    {
        var parameter = new TextParameter(data) { DynamicValues = dynamicValues };
        parameter.PropertyChanged += ValueChanged;
        Parameters.Add(parameter);
        return parameter;
    }

    public void RemoveParameter(TextParameter parameter)
    {
        if (!Parameters.Remove(parameter)) return;
        parameter.PropertyChanged -= ValueChanged;
        Template = Rewrite(parameter, mode => Display(parameter, mode));
    }

    public void Reset() => Load(Original, initial);
    /// <summary>以另一份草稿的描述正文和参数更新当前编辑内容。</summary>
    public void CopyFrom(SkillText source) => Load(source.Template, source.Values);

    private void Load(string text, IEnumerable<ParameterData> values)
    {
        foreach (var parameter in Parameters) parameter.PropertyChanged -= ValueChanged;
        Parameters.Clear();
        foreach (var item in values) Add(item);
        template = text;
        Refresh();
    }

    public void Validate()
    {
        if (Parameters.Any(p => p.Note.Length > 500))
            throw new InvalidDataException("每个词条的说明最多 500 字。");
        if (Parameters.Select(p => p.Key).Distinct().Count() != Parameters.Count ||
            Parameters.Any(p => p.Token != "{" + p.Key + "}" || TokenPattern.Match(p.Token).Value != p.Token))
            throw new InvalidDataException("参数键不能重复，请用 1 至 32 个文字、数字或下划线命名。");
        bool UsesValue(TextParameter p) => p.DisplayIndex == 0 || Template.Contains("{" + p.Key + "-v}", StringComparison.Ordinal);
        if (Parameters.Any(p => UsesValue(p) && Resolve(p.Value) == null))
            throw new InvalidDataException("参数引用的效果没有数值，请先设置对应效果或改用固定值。");
        if (Template.Length > 2048 || Parameters.Count > 64 ||
            Parameters.Any(p => (UsesValue(p) && string.IsNullOrWhiteSpace(p.Value)) || p.Value.Length > 128 ||
                p.Value.Any(c => c is '{' or '}' || char.IsControl(c))))
            throw new InvalidDataException("描述最多 2048 字，最多 64 个参数，每个值限 1 至 128 字，不能含大括号或控制字符。");
        if (PropToken.Matches(Template).Any(m => m.Value.Contains("-v")) && WithAliases(StoredTemplate) != Template)
            throw new InvalidDataException("原生数值按技能的原有顺序取值。要单独指定效果槽，请用 {prop-v} 或 {prop2-v} 等引用。");
        var result = GameText;
        if (PartPattern.Matches(result).FirstOrDefault(m => BuiltIn(m, out _) != null) is { } missing)
            throw new InvalidDataException($"{missing.Value} 找不到对应的效果或目标，请选择匹配的效果或修改占位符。");
        if (result.Contains('{') || result.Contains('}'))
            throw new InvalidDataException("请检查占位符是否成对，并用 1 至 32 个文字、数字或下划线命名。");
        if (string.IsNullOrWhiteSpace(result) || result.Length > 2048)
            throw new InvalidDataException("填入参数后的描述需为 1 至 2048 字。");
    }

    private void ValueChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(TextParameter.Token)) return;
        if (e.PropertyName == nameof(TextParameter.Key) && sender is TextParameter p)
        {
            var token = "{" + p.Key + "}";
            if (TokenPattern.Match(token).Value == token && !Parameters.Any(other => other != p && other.Token == token))
            {
                template = Rewrite(p, mode => mode == "" ? token : "{" + p.Key + "-" + mode + "}");
                p.RenameToken();
            }
        }
        Refresh();
    }

    private void EffectChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(EditField.Value)) PropertyChanged?.Invoke(this, new(nameof(Preview)));
    }
    private void Refresh()
    {
        PropertyChanged?.Invoke(this, new(nameof(Template)));
        PropertyChanged?.Invoke(this, new(nameof(Preview)));
        PropertyChanged?.Invoke(this, new(nameof(Changed)));
    }
}
