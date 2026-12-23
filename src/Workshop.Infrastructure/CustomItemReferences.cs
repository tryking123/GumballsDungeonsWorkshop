using System.Text;
using System.Text.RegularExpressions;
using Workshop.Core;
using static Workshop.Infrastructure.TableDigits;

namespace Workshop.Infrastructure;

/// <summary>卸载独立编号前检查工坊开放的引用入口，并将检查依赖绑定到写入预览。</summary>
internal static class CustomItemReferences
{
    private static readonly Regex SkillItems = new(@"cbdc:(?:540|547|412)\n([0-9]+)\n");
    private static readonly Regex DropFields = new("""\["(?:rdbygi|xfppfb|cbdcfbpo,vbdcfv)"\]=([^\[]*)""");
    private static readonly Regex DropItems = new(@"\(9\n([0-9]+)\n");

    public static IEnumerable<int> InWork(Creation work)
    {
        foreach (var e in work.Effects)
            if (e.Code == "carry") yield return e.ItemId;
        if (work.Plan == null) yield break;
        foreach (var c in work.Plan.Cards)
            if (c.Effect is "入场携带" or "道具补给" or "掉落与夺取" &&
                int.TryParse(c.Reference, out int id) && (Creation.IsCustomItemId(id) || Creation.CarriedItems.Contains(id)))
                yield return id;
    }

    public static IEnumerable<int> InTable(string key, byte[] bytes)
    {
        if (key is not ("skill" or "monster")) return [];
        string text = Encoding.UTF8.GetString(bytes);
        var matches = key == "skill" ? SkillItems.Matches(text).Cast<Match>() :
            DropFields.Matches(text).SelectMany(field => DropItems.Matches(field.Groups[1].Value));
        return matches.Select(match => int.TryParse(Decode(match.Groups[1].Value), out int id) ? id : 0)
            .Where(Creation.IsCustomItemId).Distinct();
    }

    public static void RequireUnused(string root, int itemId, Dictionary<string, byte[]> checks)
    {
        var skill = Read("skill");
        bool referenced = InTable("skill", skill).Contains(itemId);
        if (!referenced && CreationTable.HasMounts(skill))
        {
            var table = new CreationTable(root, "skill", skill);
            referenced = table.Mounted.Values.Concat(table.Bindings.Values).SelectMany(InWork).Contains(itemId);
        }
        if (referenced)
            throw new InvalidDataException($"物品 {itemId} 正被技能携带或获得效果引用，请先解除引用。");

        if (InTable("monster", Read("monster")).Contains(itemId))
            throw new InvalidDataException($"物品 {itemId} 正被地图怪物或 Boss 的掉落引用，请先解除引用。");

        var roleItems = RoleBattleItems.Read(root, Encoding.UTF8.GetString(Read("pet"))).Bindings;
        if (roleItems.Values.SelectMany(items => items).Any(item => item.ItemId == itemId))
            throw new InvalidDataException($"物品 {itemId} 正被冈布奥的出战携带引用，请先解除引用。");

        byte[] Read(string key)
        {
            if (checks.TryGetValue(key, out var bytes)) return bytes;
            bytes = GameTables.Dependency(root, key);
            checks.Add(key, bytes);
            return bytes;
        }
    }
}
