using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Workshop.Core;
using static Workshop.Infrastructure.TableDigits;

namespace Workshop.Infrastructure;

internal sealed record RoleBattleItem(int ItemId, int Amount);

/// <summary>保存按出战冈布奥编号配置的迷宫初始物品，保留角色表原有行。</summary>
internal static partial class RoleBattleItems
{
    private const string Marker = "--[[WSPI1:";
    private const string End = "]]";
    public const int MaxPerRole = 4;
    private const int MaxRoles = 160;
    private sealed record Saved(int RoleId, RoleBattleItem[] Items);

    public static (string Source, Dictionary<int, RoleBattleItem[]> Bindings) Read(string root, string text)
    {
        int start = text.IndexOf(Marker, StringComparison.Ordinal);
        if (start < 0) return (text, []);
        int end = text.IndexOf(End, start + Marker.Length, StringComparison.Ordinal);
        int length = end - start - Marker.Length;
        if (length is < 1 or > 120_000) throw BadData();
        Saved[]? records;
        try { records = JsonSerializer.Deserialize<Saved[]>(Convert.FromHexString(text.AsSpan(start + Marker.Length, length))); }
        catch (Exception ex) when (ex is FormatException or JsonException)
        { throw new InvalidDataException("出战携带配置损坏。", ex); }
        if (records is not { Length: >= 1 and <= MaxRoles }) throw BadData();
        var bindings = new Dictionary<int, RoleBattleItem[]>();
        foreach (var record in records)
            if (record is not { Items: not null } || !bindings.TryAdd(record.RoleId, record.Items)) throw BadData();
        string source = text[..start];
        if (!text.Equals(Render(root, source, bindings), StringComparison.Ordinal)) throw BadData();
        return (source, bindings);
    }

    public static string Render(string root, string source, IReadOnlyDictionary<int, RoleBattleItem[]> bindings)
    {
        if (bindings.Count == 0) return source;
        if (bindings.Count > MaxRoles || bindings.Any(p => p.Key is < 1 or > 390 ||
            p.Value is not { Length: >= 1 and <= MaxPerRole } ||
            p.Value.Any(item => item is not { ItemId: >= 1 and <= 999999, Amount: >= 1 and <= 99 }) ||
            p.Value.Select(item => item.ItemId).Distinct().Count() != p.Value.Length)) throw BadData();
        var records = bindings.OrderBy(p => p.Key).Select(p => new Saved(p.Key, p.Value)).ToArray();
        return source + Marker + Convert.ToHexString(JsonSerializer.SerializeToUtf8Bytes(records)) + End +
            RoleBattleItemsRuntime.Render(root, bindings);
    }

    public static RoleBattleItem[] FromFields(EditEntry entry)
    {
        var items = entry.BattleItems.Where(slot => slot.Item.Value != BattleItemSlot.Empty)
            .Select(slot => new RoleBattleItem(slot.Item.ItemOptions![slot.Item.Value].Id,
                int.Parse(slot.Amount.Value, CultureInfo.InvariantCulture))).ToArray();
        if (items.Select(item => item.ItemId).Distinct().Count() != items.Length)
            throw new InvalidDataException($"{entry.Title} · 同一道具请合并数量。");
        return items;
    }

    private static InvalidDataException BadData() => new("出战携带配置与角色编号、道具参数或游戏规则不匹配。");

    /// <summary>列出迷宫内可获得的道具类别，复用已验证的挂载作品和中文名称。</summary>
    internal sealed class Catalog
    {
        private readonly Dictionary<string, ItemOption> choices = new(StringComparer.Ordinal);
        private readonly Dictionary<int, string> labels = [];
        private readonly Dictionary<string, string> hints = new(StringComparer.Ordinal);
        private readonly string[] names = [BattleItemSlot.Empty];

        public Catalog() { }

        public Catalog(string root, Dictionary<(string, string), string> words)
        {
            var (source, mounted) = CreationSession.ReadItemChoices(root, GameTables.Dependency(root, "item"));
            foreach (Match row in NativeItems().Matches(Encoding.UTF8.GetString(source)))
            {
                string type = Decode(row.Groups[2].Value);
                if (type is not ("3" or "8" or "9" or "10")) continue;
                string raw = row.Groups[1].Value.Replace("f2", "333").Replace("f4", "3333");
                string? name = words.GetValueOrDefault(("spfy", raw));
                if (string.IsNullOrEmpty(name) || name is "个" or "副" or "颗" || name.Contains("不显示")) continue;
                int id = int.Parse(Decode(raw), CultureInfo.InvariantCulture);
                Add(id, name, mounted.GetValueOrDefault(id));
            }
            foreach (var (id, work) in mounted.Where(p => Creation.IsCustomItemId(p.Key)).OrderBy(p => p.Key))
                Add(id, work.Name, work);
            names = [BattleItemSlot.Empty, .. choices.Keys];
        }

        private void Add(int id, string name, Creation? work)
        {
            string label = $"{work?.Name ?? name} · {id}";
            labels.Add(id, label);
            choices.Add(label, new(id, Work: work));
            if (work != null) hints.Add(label, work.Display(1) + "\n" + work.EffectsAt(1));
        }

        public BattleItemSlot[] Fields(RoleBattleItem[] equipped) => Enumerable.Range(0, MaxPerRole).Select(index =>
        {
            var record = index < equipped.Length ? equipped[index] : null;
            string label = record == null ? BattleItemSlot.Empty : labels.GetValueOrDefault(record.ItemId)
                ?? $"未找到物品 · {record.ItemId}";
            bool missing = record != null && !labels.ContainsKey(record.ItemId);
            var item = new EditField($"出战携带 {index + 1} · 道具", label, missing ? [.. names, label] : names)
            {
                ItemOptions = missing ? new Dictionary<string, ItemOption>(choices) { [label] = new(record!.ItemId) } : choices,
                OptionHints = hints
            };
            var amount = new EditField($"出战携带 {index + 1} · 数量", (record?.Amount ?? 1).ToString(CultureInfo.InvariantCulture), min: 1, max: 99);
            amount.ShowWhen(item, selected => selected != BattleItemSlot.Empty);
            return new BattleItemSlot(item, amount);
        }).ToArray();
    }

    [GeneratedRegex("""\(\["wigjj,sv"\]=([0-9f]+)\n\["pocf"\]=([0-9]+)\n""")]
    private static partial Regex NativeItems();
}
