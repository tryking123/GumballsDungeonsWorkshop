using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Workshop.Core;

namespace Workshop.Infrastructure;

/// <summary>局外物品出售的单件收益。只替换原本就存在的同币种正整数。</summary>
internal static class SalePrices
{
    private static readonly Regex Price = new(@"\[""jfii,cbswf""\]=""5:(tfy|ydrfo)\n([0-9]{1,7})\{""");

    public static EditTable Open(string root, byte[] bytes)
    {
        string text = new UTF8Encoding(false, true).GetString(bytes);
        string skeleton = Price.Replace(text, m => Replace(m, "#"));
        if (Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(skeleton))) !=
            "8e444854ea63861043d6b19e7d3eecb4d40d92f62a34b3f8788f47348a188972")
            throw new InvalidDataException("物品表结构或版本不匹配。");

        var names = Regex.Matches(TableDigits.Localization(root), """\["spfy,(\d+),9"\]="([^"]*)""")
            .ToDictionary(m => m.Groups[1].Value, m => TableDigits.Decode(m.Groups[2].Value));
        var entries = new List<EditEntry>();
        var prices = new Dictionary<int, EditField>();
        const string idPrefix = "([\"wigjj,sv\"]=";
        foreach (Match match in Price.Matches(text))
        {
            int start = text.LastIndexOf(idPrefix, match.Index, StringComparison.Ordinal) + idPrefix.Length;
            string id = text[start..text.IndexOf('\n', start)];
            bool gem = match.Groups[1].Value == "tfy";
            var field = new EditField(gem ? "单件钻石" : "单件金币", TableDigits.Decode(match.Groups[2].Value),
                min: 1, max: gem ? 9999 : 1000000);
            if (!field.IsValid) throw new InvalidDataException("物品售价超出支持范围。");
            prices.Add(match.Index, field);
            entries.Add(new($"{names.GetValueOrDefault(id, "物品")}  ·  {TableDigits.Decode(id)}",
                "影响所有角色在游戏中出售该物品的收益。仅适用于能在游戏中出售的物品。请先备份存档，检查单件收益再出售，避免批量出售溢出。", [field]));
        }
        if (entries.Count != 2180) throw new InvalidDataException("物品售价记录不完整。");
        return new(entries, () => Encoding.UTF8.GetBytes(Price.Replace(text, m =>
            Replace(m, TableDigits.Encode(prices[m.Index].Value)))));
    }

    private static string Replace(Match match, string amount)
    {
        var number = match.Groups[2];
        return match.Value[..(number.Index - match.Index)] + amount + "{\"";
    }
}
