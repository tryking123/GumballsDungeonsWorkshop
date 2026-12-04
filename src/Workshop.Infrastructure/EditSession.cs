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
    public LocalFiles Files { get; }
    public bool IsSave => char.IsAsciiDigit(key[0]);
    public EditTable? Table { get; }
    public string? ParseError { get; }
    public string Fingerprint => Describe(original);

    public EditSession(string root, string key)
    {
        this.root = root;
        this.key = key;
        Files = new(root, key);
        original = Files.Read();
        try { Table = Parse(original); }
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

    private EditTable? Parse(byte[] data)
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
            "item" => InventoryItems.Open(root, data),
            "property" => UsableItems.Open(root, data),
            "pet_food" => Consumables.Open(root, data),
            "equip" => Equipment.Open(root, data),
            "suit" => EquipmentSets.Open(root, data),
            "pet_certificate" => Certificate.Open(root, data),
            "monster" => MapBosses.Open(root, data),
            _ => GameTables.Open(root, key, data)
        };
        if (!result.Render().AsSpan().SequenceEqual(data))
            throw new InvalidDataException("解析后无法无损还原，已停止编辑。");
        return result;
    }

    public PendingEdit Preview(LocalBackup? backup)
    {
        var updated = backup != null ? Files.ReadBackup(backup)
            : Table?.Render() ?? throw new InvalidOperationException("请选择要恢复的快照。");
        if (original.AsSpan().SequenceEqual(updated))
            throw new InvalidOperationException("与当前内容相同，无需写入。");
        var next = Parse(updated);
        var summary = new StringBuilder();
        if (key == "suit")
        {
            if (EquipmentSetTriggers.HasRules(updated))
                summary.AppendLine("此套装表含工坊内置的计数逻辑，游戏加载后按套装编号应用触发条件。只改 suit.luac。背包部件按编号去重，单件属性和融合要求保持原样。\n");
            else if (EquipmentSetTriggers.HasRules(original))
                summary.AppendLine("将移除工坊套装计数逻辑，全部套装恢复游戏原有触发条件。\n");
        }
        if (backup != null) summary.AppendLine($"恢复来源  {backup.Display}\n{backup.Path}\n");
        summary.AppendLine($"当前文件  {Fingerprint}\n写入内容  {Describe(updated)}\n");
        if (IsSave)
        {
            summary.AppendLine("替换当前角色档 gumball.txt，游戏内历史自动档保持原样。无法比较内部字段，恢复后请在游戏中核对。");
            summary.AppendLine(Files.HistoryNotice());
        }
        else if (Table == null) summary.AppendLine("当前内容无法解析，将整表恢复为所选备份。");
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
        return new(summary.ToString(), () => Files.Apply(original, updated, data => Parse(data), backup));
    }

    private static Dictionary<string, string> Values(EditEntry entry)
    {
        var values = entry.Fields.Where(f => f.OriginallyVisible && !f.Label.StartsWith("新增", StringComparison.Ordinal))
            .ToDictionary(f => f.Label, f => f.Original);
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
