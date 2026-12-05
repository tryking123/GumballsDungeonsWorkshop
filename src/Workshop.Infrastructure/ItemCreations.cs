using System.Globalization;
using System.Text.RegularExpressions;
using Workshop.Core;

namespace Workshop.Infrastructure;

/// <summary>只在已核对的自用消耗品上挂载作品。调用方先验证两张底表，保留原行以便卸载。</summary>
internal static class ItemCreations
{
    // 原技能表均有携带或逐层获得引用。使用条件、附带事件和文案参数均为空。
    private static IReadOnlyList<int> Ids => Creation.CarriedItems;
    private static readonly Regex Words = new(
        """(\["(rgyf|vfjw|vfpgsi)"\]=)tfpEjaUdwGpb:"spfy,[0-9]+,[924]"\{""");
    private static readonly Regex Bonus = new("""\["xdrkj"\]=\((?:[^()]|\([^()]*\))*\)""");
    private const string Tip = "[\"jkww,psc\"]=";
    private const string End = ")frv";
    private const int BasicConsumable = 7258;

    public static bool Supports(int id) => Ids.Contains(id);

    public static bool SupportsCarry(int id) => Supports(id) || Creation.IsCustomItemId(id);

    public static IEnumerable<Carrier> Carriers(string key, string[] rows, EditTable table)
    {
        if (key is not ("item" or "property")) throw new InvalidDataException("该表不能挂载道具。");
        foreach (int id in Ids)
        {
            string prefix = Number(id) + "\n";
            int index = Array.FindIndex(rows, 1, row => row.StartsWith(prefix, StringComparison.Ordinal));
            if (index < 1) throw new InvalidDataException($"找不到可挂载道具 {id}。");
            yield return new(id, table.Entries[index - 1].Title, [index]);
        }
    }

    public static string Render(string key, string row, Creation content)
    {
        if (!Ids.Any(id => row.StartsWith(Number(id) + "\n", StringComparison.Ordinal)))
            throw new InvalidDataException("不支持在该道具上挂载作品。");

        if (key == "item")
        {
            if (Words.Count(row) != 3) throw new InvalidDataException("道具文案格式不匹配。");
            // desc 是原物品的背景故事，detail 才是背包中的使用说明。
            return Words.Replace(row, m => m.Groups[1].Value + Quote(m.Groups[2].Value switch
            {
                "rgyf" => content.Name,
                "vfpgsi" => content.Display(1),
                _ => ""
            }));
        }

        if (key != "property" || Bonus.Count(row) != 1 || !row.Contains(Tip + "\"\"", StringComparison.Ordinal))
            throw new InvalidDataException("道具使用效果或提示格式不匹配。");
        // 单项原表直接写三元组，多项为三元组列表。保留原来的目标、延迟和批量使用开关。
        var effects = content.Effects.Select(e => $"(5\n\"{Attribute(e.Code)}\"\n{Number(e.Amount)}\n)").ToArray();
        var bonus = effects.Length == 1 ? effects[0] : "(" + string.Join("\n", effects) + "\n)";
        return Bonus.Replace(row, _ => "[\"xdrkj\"]=" + bonus)
            .Replace(Tip + "\"\"", Tip + Quote(content.NoticeAt(1)), StringComparison.Ordinal);
    }

    public static string RemoveRows(string original, int count, string separator)
    {
        var rows = original.Split(separator);
        if (count >= rows.Length - 1 || !rows[^1].EndsWith(End, StringComparison.Ordinal))
            throw new InvalidDataException("新增道具行与表尾不匹配。");
        return string.Join(separator, rows[..^count]) + End;
    }

    public static string AppendRows(string text, string separator, IEnumerable<string> rows)
    {
        if (!text.EndsWith(End, StringComparison.Ordinal)) throw new InvalidDataException("找不到道具表尾。");
        return text[..^End.Length] + string.Concat(rows.Select(row => separator + row)) + End;
    }

    public static bool Matches(string key, CreationKind kind) => key switch
    {
        "item" => kind is CreationKind.Item or CreationKind.Equipment,
        "property" => kind == CreationKind.Item,
        "equip" => kind == CreationKind.Equipment,
        _ => false
    };

    public static string RenderNew(string key, string[] source, int id, Creation content)
    {
        if (!Creation.IsCustomItemId(id) || !Matches(key, content.Kind) ||
            source.Skip(1).Any(row => row.StartsWith(Number(id) + "\n", StringComparison.Ordinal)))
            throw new InvalidDataException("新增道具编号或类型无效。");
        string prefix = Number(id) + "\n";
        if (content.Equipment is not { } gear)
        {
            string original = FindRow(BasicConsumable);
            return prefix + Render(key, original, content)[(Number(BasicConsumable).Length + 1)..];
        }

        if (key == "equip")
        {
            var props = content.Effects.Select(e => $"(533\n\"{Attribute(e.Code)}\"\n{Number(e.Amount)}\n-9\n)\n");
            return prefix + $"[\"pocf\"]={Number((int)gear.Slot)}\n[\"jpoif\"]=\"\"\n[\"bgre\"]=9\n"
                + "[\"bfqksbf\"]=()\n[\"vxgjf\"]=()\n[\"cbdc\"]=(" + string.Concat(props) + ")\n"
                + "[\"jksp\"]=3\n[\"rfmp,wigjj,sv\"]=\"\"\n[\"ifafi\"]=\"\"\n[\"vfpgsi\"]=\"\"\n"
                + "[\"jcfwsgi,cbdc,vfjw\"]=\"\"\n[\"jcisp,xdrkj\"]=\"\"\n)\n";
        }

        int sprite = gear.Slot switch
        {
            EquipmentSlot.Helmet => 5011, EquipmentSlot.Chest => 5042,
            EquipmentSlot.Gloves => 5013, EquipmentSlot.Belt => 5014,
            EquipmentSlot.Necklace => 5061, EquipmentSlot.Ring => 5063,
            EquipmentSlot.Boots => 5062, EquipmentSlot.Cloak => 5064,
            _ => throw new InvalidDataException("装备槽位无效。")
        };
        string item = FindRow(sprite);
        item = prefix + item[(Number(sprite).Length + 1)..];
        if (gear.Icon.Length != 0) item = ReplaceField(item, "swdr", Number(EquipmentIconFiles.Id(gear.Icon)));
        item = ReplaceField(item, "bgre", "9");
        item = ReplaceField(item, "rgyf", Quote(content.Name));
        item = ReplaceField(item, "vfjw", gear.GrowthRank ? Quote(content.EquipmentTooltip()) : "\"\"");
        item = ReplaceField(item, "vfpgsi", Quote(content.Display(1)));
        item = ReplaceField(item, "jfii,cbswf", "\"\"");
        item = ReplaceField(item, "xko,cbswf", "\"\"");
        return ReplaceField(item, "jsycif", "\"\"");

        string FindRow(int example)
        {
            string sample = Number(example) + "\n";
            return source.Skip(1).FirstOrDefault(row => row.StartsWith(sample, StringComparison.Ordinal))
                ?? throw new InvalidDataException($"找不到用于新增道具的示例编号 {example}。");
        }
    }

    private static string ReplaceField(string row, string key, string value)
    {
        string field = $"[\"{key}\"]=";
        int fieldStart = row.IndexOf("\n" + field, StringComparison.Ordinal);
        int nextField = row.IndexOf("\n[\"", fieldStart + 1, StringComparison.Ordinal);
        if (nextField < 0) nextField = row.IndexOf("\n)\n", fieldStart + 1, StringComparison.Ordinal);
        if (fieldStart < 0 || nextField < 0) throw new InvalidDataException("示例道具字段缺失。");
        return row[..(fieldStart + 1 + field.Length)] + value + row[nextField..];
    }

    private static string Attribute(string code) => code switch
    {
        "attack" => "gppgwe",
        "magic" => "ygtsw",
        "hp" => "ygm,zc",
        "mp" => "ygm,yc",
        "defense" => "vfufrjf",
        "healHp" => "isysp,zc",
        "healMp" => "isysp,yc",
        "points" => "jfgbwz,cdsrp",
        _ => throw new InvalidDataException("该道具效果没有对应的游戏字段。")
    };

    private static string Number(int value) => TableDigits.Encode(value.ToString(CultureInfo.InvariantCulture));
    private static string Quote(string text) => "\"" + SkillTextCodec.Encode(text) + "\"";
}
