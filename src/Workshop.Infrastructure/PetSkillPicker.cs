using Workshop.Core;

namespace Workshop.Infrastructure;

/// <summary>将已挂载作品与个人技能库合并。专属技能字段仍是草稿，直到预览才生成按角色绑定的技能表。</summary>
internal sealed class PetSkillPicker(string root, byte[] bytes)
{
    public byte[] Original { get; } = bytes;
    public CreationTable Table { get; } = new(root, "skill", bytes);
    public HashSet<string> Custom { get; } = [];
    public string Notice { get; private set; } = "";
    private readonly List<string> options = [];
    private readonly Dictionary<string, Creation> works = [];
    private readonly Dictionary<string, string> labels = [];
    private readonly Dictionary<int, (string Native, EditField Field)> slots = [];
    private Dictionary<string, string> hints = [];

    public static string Name(Creation work) => work.Stack?.Slash is { } slash
        ? $"{work.Name} ＋ {slash.Name}" : work.Name;

    public static string Hint(Creation work)
    {
        string text = work.Display(1).Replace("[blue]", "").Replace("[-]", "");
        string effects = work.EffectsAt(1);
        if (!text.Contains(effects, StringComparison.Ordinal)) text += "\n" + effects;
        if (work.Stack?.Hit != null || work.Plan?.Hit != null) text += "\n附带命中特效";
        if (work.Stack?.Cast != null || work.Plan?.Cast != null) text += "\n附带施放特效";
        return Name(work) + " · 1 级\n" + text;
    }

    public void Initialize(Dictionary<string, int> native, Dictionary<string, string> descriptions)
    {
        hints = descriptions;
        options.AddRange(native.Keys);
        foreach (var (label, id) in native)
            if (Table.Mounted.TryGetValue(id, out var work))
            {
                Custom.Add(label);
                works.Add(label, work);
                labels.TryAdd(work.ToJson(), label);
            }
        foreach (var work in Table.Bindings.Values.Distinct()) Add(work);
    }

    public EditField Field(int id, string native)
    {
        string current = Table.Bindings.TryGetValue(id, out var work) ? Option(work) : native;
        var field = new EditField("专属技能", current, options) { OptionHints = hints };
        slots.Add(id, (native, field));
        return field;
    }

    public string Option(Creation work) => labels.GetValueOrDefault(work.ToJson())
        ?? throw new InvalidDataException("技能未收录或尚不能装备，请检查图标、携带道具和界面。");

    public (string Passive, string Active) Icons(string option)
    {
        var work = works.GetValueOrDefault(option);
        return (work?.Plan?.Icon ?? work?.Stack?.Icon ?? "", work?.Plan?.SlashIcon ?? work?.Stack?.Slash?.Icon ?? "");
    }

    public bool IsBound(EditField field, string option)
    {
        var slot = slots.FirstOrDefault(p => p.Value.Field == field);
        if (slot.Value.Field == null) return false;
        return option == field.Original ? Table.Bindings.ContainsKey(slot.Key)
            : option != slot.Value.Native && Custom.Contains(option);
    }

    public void Refresh()
    {
        // 保留当前会话已经选择的版本，即使同名模板随后被编辑也不会改变草稿。
        var available = SkillLibrary.Load(out var notice);
        foreach (var work in available) Add(work);
        Notice = notice;
    }

    private void Add(Creation work)
    {
        string json = work.ToJson();
        if (labels.ContainsKey(json)) return;
        string label = SkillLibrary.Label(work);
        if (options.Contains(label)) throw new InvalidDataException("同名技能版本冲突，请更改作品名。");
        labels.Add(json, label);
        works.Add(label, work);
        options.Add(label);
        Custom.Add(label);
        hints[label] = Hint(work);
    }

    public byte[] Render()
    {
        var bindings = new Dictionary<int, Creation>(Table.Bindings);
        bool changed = false;
        foreach (var (id, slot) in slots)
        {
            if (!slot.Field.Changed) continue;
            string value = slot.Field.Value;
            if (value != slot.Native && works.TryGetValue(value, out var work))
            {
                bindings[id] = work;
                changed = true;
            }
            else changed |= bindings.Remove(id);
        }
        return changed ? Table.Bind(bindings) : Original;
    }
}
