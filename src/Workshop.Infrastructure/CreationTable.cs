using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Workshop.Core;

namespace Workshop.Infrastructure;

internal sealed record Carrier(int Id, string Label, int[] Rows);

/// <summary>末尾长注释保存被覆盖的行。先验证还原的底表，再从作品重新生成整表，与实读字节比较。</summary>
internal sealed class CreationTable
{
    private const string Marker = "--[[WSC1:";
    private const int MaxBytes = 8_000_000;
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private sealed record Saved(int Id, int[] Indices, string[] Originals, string Json)
    {
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int[]? Previous { get; init; }
    }
    private readonly Dictionary<int, int[]> previous = [];

    private readonly string key;
    private readonly string root;
    private readonly string separator;
    private readonly string[] rows;
    private readonly EditTable baseline;
    public byte[] Source { get; }
    private readonly int runtimeVersion;
    public bool NeedsRuntimeUpgrade => runtimeVersion is 2 or 3 || (runtimeVersion is >= 4 and < StackRuntime.SettledSlashVersion &&
        Mounted.Values.Concat(Bindings.Values).Any(w => w.Stack?.Slash != null));
    public Dictionary<int, Carrier> Carriers { get; }
    public Dictionary<int, Creation> Mounted { get; } = [];
    public Dictionary<int, Creation> Bindings { get; } = [];
    public static bool HasMounts(byte[] data) => data.AsSpan().IndexOf("--[[WSC1:"u8) >= 0;

    public CreationTable(string root, string key, byte[] data)
    {
        this.key = key;
        this.root = root;
        separator = key == "skill" ? "([\"jesii,sv\"]=" : "([\"wigjj,sv\"]=";
        if (data.Length > MaxBytes) throw new InvalidDataException("挂载配置超过大小限制。");
        string text = Utf8.GetString(data);
        int pos = text.LastIndexOf(Marker, StringComparison.Ordinal);
        int end = pos;
        if (key == "equip" && pos > 0)
        {
            int script = Math.Max(text.LastIndexOf(EquipmentGrowthRuntime.Marker, pos, StringComparison.Ordinal),
                text.LastIndexOf(EquipmentGrowthRuntime.RankedMarker, pos, StringComparison.Ordinal));
            if (script >= 0) end = script;
        }
        if (key == "skill" && pos > 0)
        {
            int cards = text.LastIndexOf(CardRuntime.Marker, pos, StringComparison.Ordinal);
            if (cards >= 0) end = cards;
            for (int version = StackRuntime.RatesVersion; version >= 2; version--)
            {
                int script = text.LastIndexOf(StackRuntime.Marker(version), pos, StringComparison.Ordinal);
                if (script < 0) continue;
                runtimeVersion = version;
                end = script;
                break;
            }
            int binding = text.LastIndexOf(SkillBindings.Marker, end, StringComparison.Ordinal);
            if (binding >= 0)
            {
                if (runtimeVersion is 2 or 3) throw BadData();
                Bindings = SkillBindings.Read(text, binding);
                end = binding;
            }
        }
        string body = end < 0 ? text : text[..end];
        Saved[] records = [];
        if (pos >= 0)
        {
            if (!text.EndsWith("]]", StringComparison.Ordinal)) throw BadData();
            try
            {
                records = JsonSerializer.Deserialize<Saved[]>(Convert.FromHexString(text[(pos + Marker.Length)..^2]))
                    ?? throw BadData();
            }
            catch (Exception ex) when (ex is JsonException or FormatException)
            {
                throw new InvalidDataException("自定义作品记录损坏。", ex);
            }
            int added = records.Count(r => r != null && Creation.IsCustomItemId(r.Id) && key != "skill");
            if (added > 0) body = ItemCreations.RemoveRows(body, added, separator);
        }
        rows = body.Split(separator);
        if (pos >= 0)
        {
            var indices = new HashSet<int>();
            foreach (var item in records)
            {
                if (item is not { Json: not null, Indices: not null, Originals: not null } ||
                    item.Indices.Length != (key == "skill" ? 5 : Creation.IsCustomItemId(item.Id) ? 0 : 1) ||
                    item.Originals.Length != item.Indices.Length ||
                    !Mounted.TryAdd(item.Id, Creation.FromJson(item.Json))) throw BadData();
                if (item.Previous is { } ids)
                {
                    if (key != "skill" || ids.Length is 0 or > 160 ||
                        ids.Any(n => n < 900001 || n > 900001 + 0xFFFFFF * 10 || n % 10 != 1) ||
                        !ids.SequenceEqual(ids.Distinct().Order())) throw BadData();
                    previous.Add(item.Id, ids);
                }
                foreach (var (index, original) in item.Indices.Zip(item.Originals))
                {
                    if (index <= 0 || index >= rows.Length || !indices.Add(index) || original == null ||
                        original.Contains(separator, StringComparison.Ordinal)) throw BadData();
                    rows[index] = original;
                }
            }
        }
        Source = pos < 0 ? data : Utf8.GetBytes(string.Join(separator, rows));
        baseline = key switch
        {
            "skill" => GameTables.Open(root, key, Source),
            "item" => InventoryItems.Open(root, Source),
            "property" => UsableItems.Open(root, Source),
            "equip" => Equipment.Open(root, Source),
            _ => throw BadData()
        };
        if (!baseline.Render().AsSpan().SequenceEqual(Source)) throw BadData();
        Carriers = key switch
        {
            "skill" => SkillCreations.Carriers(rows, baseline).ToDictionary(c => c.Id),
            "item" or "property" => ItemCreations.Carriers(key, rows, baseline).ToDictionary(c => c.Id),
            _ => []
        };
        if (pos >= 0 && !Render(rows, Mounted, runtimeVersion).AsSpan().SequenceEqual(data)) throw BadData();
    }

    private static InvalidDataException BadData() => new("自定义配置与原表、作品或挂载目标不匹配。");

    public byte[] Change(int id, Creation? content)
    {
        if (!Carriers.ContainsKey(id) && (key == "skill" || !Creation.IsCustomItemId(id) ||
            content == null && !Mounted.ContainsKey(id))) throw BadData();
        var next = new Dictionary<int, Creation>(Mounted);
        if (content == null) next.Remove(id);
        else next[id] = content;
        return Render(rows, next);
    }

    public byte[] UpgradeRuntime() => NeedsRuntimeUpgrade ? Render(rows, Mounted)
        : throw new InvalidOperationException("当前没有需要修复的旧版技能。");

    public byte[] Bind(Dictionary<int, Creation> assignments)
    {
        if (key != "skill") throw BadData();
        return Render(rows, Mounted, assignments: assignments);
    }

    // 只在用户明确选中同步时合并。旧作正文和图标不再入表，仅记原个人编号以接续当局进度。
    public byte[] Merge(int id, Creation content)
    {
        if (key != "skill" || !Mounted.TryGetValue(id, out var old) || old.Name != content.Name ||
            !CanMerge(content) || !SkillLibrary.CanEquip(content)) throw BadData();
        if (Mounted.Any(p => p.Key != id && p.Value.ToJson() == content.ToJson()))
            throw new InvalidDataException("该作品已挂载到其他全局编号，请先核对目标。");
        var assignments = new Dictionary<int, Creation>(Bindings);
        var prior = new SortedSet<int>(previous.GetValueOrDefault(id) ?? []);
        var global = Mounted.Values.Select(w => w.ToJson()).ToHashSet(StringComparer.Ordinal);
        foreach (var (role, work) in Bindings)
        {
            if (work.Name != content.Name || work.Stack?.Slash?.Name != content.Stack!.Slash!.Name) continue;
            if (!global.Contains(work.ToJson())) prior.Add(SkillBindings.PersonalId(work));
            assignments[role] = content;
        }
        if (prior.Count > 160) throw new InvalidDataException("该技能记录的个人版本已超过 160 个。");
        var history = new Dictionary<int, int[]>(previous);
        if (prior.Count > 0) history[id] = prior.ToArray();
        return Render(rows, new(Mounted) { [id] = content }, assignments: assignments, history: history);
    }

    private static bool CanMerge(Creation work) => work.Stack is { Slash: not null } stack &&
        (stack.CritChance.HasValue || stack.Slash.LifeSteal > 0);

    private byte[] Render(string[] source, Dictionary<int, Creation> mounts, int version = 0,
        Dictionary<int, Creation>? assignments = null, Dictionary<int, int[]>? history = null)
    {
        var output = (string[])source.Clone();
        var records = new List<Saved>();
        var added = new List<string>();
        foreach (var (id, content) in mounts.OrderBy(pair => pair.Key))
        {
            string json = content.ToJson();
            if (content.NeedsSpecialUi)
                throw new InvalidDataException("尚未挂载所需的特殊界面，不能应用此作品。");
            if (content.Effects.Any(e => e.Code == "carry" && !ItemCreations.SupportsCarry(e.ItemId)))
                throw new InvalidDataException("携带道具请选择自定义道具列表中支持的编号。");
            if (key != "skill" && Creation.IsCustomItemId(id))
            {
                added.Add(ItemCreations.RenderNew(key, source, id, content));
                records.Add(new(id, [], [], json));
                continue;
            }
            if ((key == "skill") != (content.Kind == CreationKind.Skill) ||
                key != "skill" && content.Kind != CreationKind.Item ||
                !Carriers.TryGetValue(id, out var target) || target.Rows.Length != content.Levels)
                throw BadData();
            var ids = CanMerge(content) && Mounted.GetValueOrDefault(id)?.Name == content.Name
                ? (history ?? previous).GetValueOrDefault(id) : null;
            records.Add(new(id, target.Rows, target.Rows.Select(i => source[i]).ToArray(), json) { Previous = ids });
            for (int level = 1; level <= content.Levels; level++)
            {
                int i = target.Rows[level - 1];
                output[i] = key == "skill" ? SkillCreations.Render(source[i], content, level)
                    : ItemCreations.Render(key, source[i], content);
            }
        }
        string text = string.Join(separator, output);
        if (added.Count > 0) text = ItemCreations.AppendRows(text, separator, added);
        assignments ??= Bindings;
        if (key == "skill")
        {
            var rules = records.Where(record => mounts[record.Id].Stack != null || mounts[record.Id].Plan != null)
                .Select(record => (mounts[record.Id], record.Originals.Select(row =>
                    int.Parse(TableDigits.Decode(row[..row.IndexOf('\n')]))).ToArray())).ToList();
            if (assignments.Count > 0)
            {
                GameTables.ValidateBindingIds(root, assignments.Keys);
                text += SkillBindings.Render(assignments, Carriers[511].Rows.Select(i => source[i]).ToArray(), rules);
            }
            var merged = records.Where(r => r.Previous != null).ToDictionary(r => r.Id, r => r.Previous!);
            if (merged.Values.SelectMany(ids => ids).Distinct().Count() != merged.Values.Sum(ids => ids.Length))
                throw new InvalidDataException("同一个个人编号不能合并到多个全局技能。");
            text += StackRuntime.RenderMerged(root, rules.Where(r => r.Item1.Stack != null), version, assignments.Count > 0, merged);
            text += CardRuntime.Render(root, rules.Where(r => r.Item1.Plan != null));
        }
        if (key == "equip")
            text += EquipmentGrowthRuntime.Render(root, mounts.Select(pair =>
                (pair.Key, pair.Value.Equipment!.KillHealth, pair.Value.Equipment!.BossHealth, pair.Value.Equipment!.GrowthRank)));
        if (records.Count > 0 || assignments.Count > 0)
            text += Marker + Convert.ToHexString(JsonSerializer.SerializeToUtf8Bytes(records)) + "]]";
        if (Utf8.GetByteCount(text) > MaxBytes) throw new InvalidDataException("配置过大，请缩短说明或减少作品。");
        return Utf8.GetBytes(text);
    }

    public static string Details(Creation content, int level)
    {
        string extra = content.Notice.Length == 0 ? "" : "\n附加文案  " + content.NoticeAt(level);
        if (level == 1 && content.Stack is { } stack)
        {
            string icon = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Convert.FromBase64String(stack.Icon)));
            extra += $"\n状态图标 SHA-256  {icon}";
            if (stack.Slash is { } slash)
            {
                var hash = System.Security.Cryptography.SHA256.HashData(Convert.FromBase64String(slash.Icon));
                extra += $"\n{slash.Name}图标 SHA-256  {Convert.ToHexString(hash)}";
            }
            if (stack.Cast != null) extra += $"\n释放特效  {stack.Cast}";
            if (stack.Hit != null) extra += $"\n命中特效  {stack.Hit}";
        }
        string type = content.Equipment is { } gear ? EquipmentDesign.SlotName(gear.Slot) : $"{level} 级";
        return $"{content.Name} · {type}\n说明  {content.Display(level)}{extra}\n配置效果\n{content.EffectsAt(level)}";
    }

    public string Describe(int id) => Creation.IsCustomItemId(id) && key != "skill"
        ? Mounted.TryGetValue(id, out var added) ? Details(added, 1) : "未登记此编号。"
        : string.Join("\n\n", Carriers[id].Rows.Select((row, index) =>
    {
        if (Mounted.TryGetValue(id, out var content)) return Details(content, index + 1);
        var entry = baseline.Entries[row - 1];
        var values = entry.Fields.Where(f => f.OriginallyVisible && !f.Label.StartsWith("新增"))
            .Select(f => f.Label + "  " + f.Original);
        return $"{entry.Title}\n{entry.SkillText?.OriginalPreview ?? entry.Description}\n{string.Join("\n", values)}";
    }));

    /// <summary>普通编辑器仍能修改其他行。已挂载的行集中在创作窗口编辑，避免修改隐藏的底表。</summary>
    public EditTable Editable()
    {
        var entries = baseline.Entries.ToList();
        foreach (var (id, content) in Mounted.OrderBy(pair => pair.Key))
        {
            if (key != "skill" && Creation.IsCustomItemId(id))
            {
                string detail = Details(content, 1);
                entries.Add(new($"{content.Name}  ·  {id}", "请在自定义窗口编辑或卸载。\n" + detail, [])
                { MountedDetails = detail + "\n" + content.WithoutIcon().ToJson() });
                continue;
            }
            for (int level = 1; level <= content.Levels; level++)
            {
                int i = Carriers[id].Rows[level - 1] - 1;
                string detail = Details(content, level);
                entries[i] = new($"{content.Name} · 原 {entries[i].Title}", "请在自定义窗口编辑或卸载。\n" + detail, [])
                {
                    MountedDetails = level == 1 ? detail + "\n" + content.WithoutIcon().ToJson() : detail
                };
            }
        }
        return new(entries, () => Render(Utf8.GetString(baseline.Render()).Split(separator), Mounted, runtimeVersion));
    }
}
