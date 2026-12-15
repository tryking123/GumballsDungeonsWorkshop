using System.Security.Cryptography;
using System.Text;
using Workshop.Core;

namespace Workshop.Infrastructure;

/// <summary>将预览和写回绑定到同一个文件及同一份字节快照。</summary>
public sealed class EditSession
{
    private readonly string root;
    private readonly string key;
    private readonly byte[] original;
    private readonly PetSkillPicker? skills;
    private readonly DlcSession? dlc;
    private readonly DlcMapSession? maps;
    public string Key => key;
    public IReadOnlySet<string> CustomSkills => skills?.Custom ?? [];
    public string LibraryNotice => skills?.Notice ?? "";
    public bool NeedsRuntimeUpgrade => skills?.Table.NeedsRuntimeUpgrade == true;
    public void RefreshCustomSkills() => skills?.Refresh();
    public bool IsBoundSkill(EditField special, string label) => skills?.IsBound(special, label) == true;
    public string AssignedRoles(string label) => skills == null || Table == null ? "" :
        string.Join("、", Table.Entries.Where(e => e.Fields.Any(f => f.Label == "专属技能" && f.Original == label))
            .Select(e => e.Title));
    public (string Passive, string Active) SkillIcons(string option) => skills?.Icons(option) ?? ("", "");
    public string SkillOption(Creation work) => skills?.Option(work)
        ?? throw new InvalidOperationException("请先打开冈布奥的专属技能。");
    public LocalFiles Files { get; }
    public bool IsSave => char.IsAsciiDigit(key[0]);
    public EditTable? Table { get; }
    public string? ParseError { get; }
    public string Fingerprint => Describe(original);

    public EditSession(string root, string key) : this(root, key, null) { }

    public EditSession(string root, string key, string? packagePath)
    {
        this.root = root;
        this.key = key;
        Files = new(root, key);
        original = Files.Read();
        try
        {
            if (key == "dungeon")
            {
                maps = new(root, Files, original);
                Table = maps.Editor();
                return;
            }
            if (key == "talent_pos")
            {
                dlc = new(root, packagePath, original);
                Table = dlc.Editor();
                if (!Table.Render().AsSpan().SequenceEqual(original))
                    throw new InvalidDataException("DLC 配置无法无损还原。");
                return;
            }
            if (key == "pet") skills = new(root, new LocalFiles(root, "skill").Read());
            Table = Parse(original, skills);
        }
        catch (Exception ex) when (ex is InvalidDataException or FormatException or DecoderFallbackException)
        {
            // 损坏的当前文件也应能恢复到先前验证过的版本。
            ParseError = ex.Message;
        }
    }

    public string Snapshot(string label)
    {
        if (ParseError != null) throw new InvalidDataException(ParseError);
        return Files.Snapshot(original, label);
    }

    private EditTable? Parse(byte[] data, PetSkillPicker? picker = null)
    {
        if (IsSave)
        {
            // 仅验证外层封装。内部完整性未知，禁止生成或导入任意角色档。
            var encoded = Encoding.ASCII.GetString(data);
            if (encoded.Length == 0 || Convert.ToBase64String(Convert.FromBase64String(encoded)) != encoded)
                throw new InvalidDataException("无法识别该角色存档的外层格式。");
            return null;
        }
        var result = key switch
        {
            "skill" or "item" or "property" or "equip" when CreationTable.HasMounts(data) =>
                new CreationTable(root, key, data).Editable(),
            "item" => InventoryItems.Open(root, data),
            "property" => UsableItems.Open(root, data),
            "pet_food" => Consumables.Open(root, data),
            "equip" => Equipment.Open(root, data),
            "suit" => EquipmentSets.Open(root, data),
            "pet_certificate" => Certificate.Open(root, data),
            "monster" => MapBosses.Open(root, data),
            _ => GameTables.Open(root, key, data, picker)
        };
        if (!result.Render().AsSpan().SequenceEqual(data))
            throw new InvalidDataException("解析后无法无损还原，已停止编辑。");
        return result;
    }

    public PendingEdit Preview(LocalBackup? backup)
    {
        if (key == "dungeon")
        {
            if (maps == null && backup == null) throw new InvalidDataException(ParseError);
            var preview = backup != null
                ? (maps ?? new DlcMapSession(root, Files, original, restoreOnly: true)).PreviewRestore(backup)
                : maps!.PreviewEdit(Table!.Render());
            return new(preview.Summary, preview.Apply);
        }
        if (key == "talent_pos")
        {
            if (dlc == null) throw new InvalidDataException("请在 DLC 导入中重新选择数据包或恢复原表。");
            var preview = backup != null ? dlc.PreviewRestore(backup) :
                dlc.PreviewEdit(Table?.Render() ?? throw new InvalidDataException(ParseError));
            return new(preview.Summary, preview.Apply);
        }
        var updated = backup != null ? Files.ReadBackup(backup)
            : Table?.Render() ?? throw new InvalidOperationException("请选择要恢复的快照。");
        bool same = original.AsSpan().SequenceEqual(updated);
        byte[]? skillBytes = backup == null ? skills?.Render() : skills?.Original;
        bool binding = skillBytes != null && !skillBytes.AsSpan().SequenceEqual(skills!.Original);
        if (same && !binding)
            throw new InvalidOperationException("与当前内容相同，无需写入。");
        var mapped = skillBytes == null ? null : new PetSkillPicker(root, skillBytes);
        var next = Parse(updated, mapped);
        var summary = new StringBuilder();
        var contentChecks = new Dictionary<string, byte[]>();
        bool itemTable = key is "item" or "property" or "equip";
        foreach (int id in CustomItemReferences.InTable(key, updated).Except(CustomItemReferences.InTable(key, original)))
            CreationSession.CheckCarry(root, id, summary, contentChecks, key == "monster" ? "地图掉落" : "技能引用");
        if (key == "pet" && !same)
        {
            var previous = Table == null ? [] : RoleBattleItems.Read(root, Encoding.UTF8.GetString(original)).Bindings;
            var incoming = RoleBattleItems.Read(root, Encoding.UTF8.GetString(updated)).Bindings;
            var changedRoles = previous.Keys.Union(incoming.Keys).Where(id =>
                !(previous.GetValueOrDefault(id) ?? []).SequenceEqual(incoming.GetValueOrDefault(id) ?? [])).ToArray();
            if (changedRoles.Length > 0)
            {
                summary.AppendLine("出战携带按冈布奥编号生效。该角色领队新开迷宫时，额外发放所选道具。天赋与专属技能照常结算。");
                var grants = changedRoles.SelectMany(role => (incoming.GetValueOrDefault(role) ?? [])
                    .Except(previous.GetValueOrDefault(role) ?? [])).Select(item => item.ItemId).Distinct().ToArray();
                if (grants.Length > 0) contentChecks.Add("item", new LocalFiles(root, "item").Read());
                foreach (int id in grants.Where(Creation.IsCustomItemId))
                    CreationSession.CheckCarry(root, id, summary, contentChecks, "出战携带引用");
            }
        }
        if (key == "suit")
        {
            if (EquipmentSetTriggers.HasRules(updated))
                summary.AppendLine("此套装表含工坊内置的计数逻辑，游戏加载后按套装编号应用触发条件。只改 suit.luac。背包部件按编号去重，单件属性和融合要求保持原样。\n");
            else if (EquipmentSetTriggers.HasRules(original))
                summary.AppendLine("将移除工坊套装计数逻辑，全部套装恢复游戏原有触发条件。\n");
        }
        if (backup != null) summary.AppendLine($"恢复来源  {backup.Display}\n{backup.Path}\n");
        if (backup != null && itemTable &&
            (CreationTable.HasMounts(original) || CreationTable.HasMounts(updated)))
        {
            summary.AppendLine("单表恢复可能使自定义物品的文案与效果不一致。请同步恢复另一张表，或在创作窗口重新挂载或卸载后再启动游戏。\n");
            if (Table != null && CreationTable.HasMounts(original))
            {
                var incoming = CreationTable.HasMounts(updated) ? new CreationTable(root, key, updated).Mounted.Keys.ToHashSet() : [];
                var outgoing = new CreationTable(root, key, original).Mounted.Keys;
                foreach (int id in outgoing.Where(Creation.IsCustomItemId).Except(incoming))
                    CustomItemReferences.RequireUnused(root, id, contentChecks);
            }
        }
        if (!same) summary.AppendLine($"{Files.Target}\n当前文件  {Fingerprint}\n写入内容  {Describe(updated)}\n");
        if (backup != null && key == "pet")
            summary.AppendLine("恢复角色表不移除技能表里的自定义绑定。需要取消绑定时请在专属技能中选回游戏技能。");
        if (backup != null && key == "skill" && Table != null)
        {
            var before = new CreationTable(root, key, original).Bindings;
            var after = new CreationTable(root, key, updated).Bindings;
            foreach (int id in before.Keys.Union(after.Keys))
            {
                var a = before.GetValueOrDefault(id);
                var b = after.GetValueOrDefault(id);
                if (a?.ToJson() != b?.ToJson())
                    summary.AppendLine($"角色 {id} 专属技能  {(a == null ? "未绑定" : SkillLibrary.Label(a))} → {(b == null ? "未绑定" : SkillLibrary.Label(b))}");
            }
        }
        if (IsSave)
        {
            summary.AppendLine("替换当前角色档 gumball.txt，游戏内历史自动档保持原样。无法比较内部字段，恢复后请在游戏中核对。");
            summary.AppendLine(Files.HistoryNotice());
        }
        else if (Table == null) summary.AppendLine("当前内容无法解析，将整表恢复为所选备份。");
        else if (backup != null && itemTable && Table.Entries.Count != next!.Entries.Count)
            summary.AppendLine($"整表恢复将调整条目数量  {Table.Entries.Count:N0}  →  {next.Entries.Count:N0}。");
        else
        {
            int count = 0;
            if (Table.Entries.Count != next!.Entries.Count)
                throw new InvalidDataException("条目数量不一致，无法预览。");
            foreach (var (before, after) in Table.Entries.Zip(next.Entries))
            {
                var oldFields = Values(before);
                var newFields = Values(after);
                foreach (var label in oldFields.Keys.Union(newFields.Keys))
                {
                    string? old = oldFields.GetValueOrDefault(label);
                    string? current = newFields.GetValueOrDefault(label);
                    if (old == current) continue;
                    // 调整数值而未更改选项时，仍显示该槽位对应的属性或效果。
                    var slot = label.Split(" · ", 2)[0];
                    string contextLabel = label.EndsWith(" · 数量", StringComparison.Ordinal)
                        ? slot + " · 道具" : slot;
                    var option = contextLabel != label ? newFields.GetValueOrDefault(contextLabel) : null;
                    string context = option != null && oldFields.GetValueOrDefault(contextLabel) == option
                        ? $"（{option}）" : "";
                    summary.AppendLine($"{before.Title}  ·  {label}{context}\n    {old ?? "无"}  →  {current ?? "无"}\n");
                    count++;
                }
            }
            if (count == 0 && backup == null) throw new InvalidDataException("未找到有效的字段变化。");
            if (key == "monster") summary.Insert(0, "地图怪物和 Boss 共用同一文件。改动影响所有引用对应编号的地图，恢复将还原整表。\n\n");
            summary.Insert(0, $"全局配置  ·  {count:N0} 项字段变化\n\n");
        }
        if (skills != null && backup == null)
        {
            var changes = new List<CreationSession.Change>();
            var checks = contentChecks;
            if (binding)
            {
                var file = new LocalFiles(root, "skill");
                changes.Add(new("skill", file, skills.Original, skillBytes!));
                summary.AppendLine("按冈布奥编号绑定迷宫专属技能，保留原技能等级和存档编号。不同账号的同一角色共用绑定。"
                    + "选回游戏技能即可解除。请重启游戏，局外面板可能仍显示原技能。");
                if (skills.Table.NeedsRuntimeUpgrade)
                    summary.AppendLine("同时修复旧版迷宫技能的加载、连斩入口与击杀结果延迟显示。");
                if (same) summary.AppendLine("仅写入技能表。角色表保持不变。");
                summary.AppendLine($"{file.Target}\n当前文件  {Describe(skills.Original)}\n写入内容  {Describe(skillBytes!)}");
                foreach (var (id, work) in mapped!.Table.Bindings)
                    if (work.ToJson() != skills.Table.Bindings.GetValueOrDefault(id)?.ToJson())
                        summary.AppendLine($"\n角色 {id}  {PetSkillPicker.Hint(work)}");
                foreach (int item in mapped.Table.Bindings.Values.SelectMany(w => w.Effects)
                    .Where(e => e.Code == "carry").Select(e => e.ItemId).Distinct())
                    CreationSession.CheckCarry(root, item, summary, checks);
            }
            else checks.Add("skill", skills.Original);
            if (same) checks.Add(key, original);
            else changes.Add(new(key, Files, original, updated));
            return new(summary.ToString(), () => CreationSession.Apply(root, changes, checks));
        }
        string Write() => Files.Apply(original, updated, data => Parse(data), backup);
        if (!itemTable && key is not ("skill" or "monster" or "pet")) return new(summary.ToString(), Write);
        return new(summary.ToString(), () => CreationSession.WriteContent(root, () =>
        {
            CreationSession.RequireDependencies(root, contentChecks);
            return Write();
        }));
    }

    private static Dictionary<string, string> Values(EditEntry entry)
    {
        var values = entry.AllFields.Where(f => f.OriginallyVisible && !f.Label.StartsWith("新增", StringComparison.Ordinal))
            .ToDictionary(f => f.Label, f => f.Original);
        if (entry.MountedDetails != null) values.Add("自定义作品", entry.MountedDetails);
        if (entry.SkillText is { } text)
        {
            values.Add("游戏描述", text.OriginalPreview);
            if (text.OriginalParameters.Length > 0 || text.Original.Contains('{'))
                values.Add("描述模板", (text.Original + "\n    " + text.OriginalParameters).TrimEnd());
        }
        return values;
    }

    private static string Describe(byte[] data) =>
        $"{data.Length:N0} 字节  ·  SHA-256  {Convert.ToHexStringLower(SHA256.HashData(data))}";
}

public sealed record PendingEdit(string Summary, Func<string> Apply);
