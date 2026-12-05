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

    public static bool Supports(int id) => Ids.Contains(id);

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

    private static string Attribute(string code) => code switch
    {
        "attack" => "gppgwe",
        "magic" => "ygtsw",
        "hp" => "ygm,zc",
        "mp" => "ygm,yc",
        "healHp" => "isysp,zc",
        "healMp" => "isysp,yc",
        "points" => "jfgbwz,cdsrp",
        _ => throw new InvalidDataException("该道具效果没有对应的游戏字段。")
    };

    private static string Number(int value) => TableDigits.Encode(value.ToString(CultureInfo.InvariantCulture));
    private static string Quote(string text) => "\"" + SkillTextCodec.Encode(text) + "\"";
}
