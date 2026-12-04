using System.Text.RegularExpressions;
using Workshop.Core;
using static Workshop.Infrastructure.TableDigits;

namespace Workshop.Infrastructure;

/// <summary>局外和迷宫中的单件价格。原币种、零值、空值和复合价格保持不变。</summary>
internal static class SalePrices
{
    private static readonly Regex Price = new(
        @"\[""(jfii|xko),cbswf""\]=""5:(tfy|ydrfo|yc|jfgbwz,cdsrp)\n([0-9]{1,7})\{""");

    internal static string Read(string row, List<InventoryItems.Token> tokens)
    {
        foreach (Match match in Price.Matches(row))
        {
            var group = match.Groups[3];
            string value = Decode(group.Value);
            if (value == "0") continue;
            var (label, max) = (match.Groups[1].Value, match.Groups[2].Value) switch
            {
                ("jfii", "ydrfo") => ("单件金币", 1000000),
                ("jfii", "tfy") => ("单件钻石", 9999),
                ("jfii", "jfgbwz,cdsrp") => ("卖价 · 探索点", 3000),
                ("jfii", "yc") => ("卖价 · 魔法值", 8),
                ("xko", "jfgbwz,cdsrp") => ("买价 · 探索点", 3000),
                ("xko", "ydrfo") => ("买价 · 金币", 25000),
                _ => throw new InvalidDataException("不支持的物品价格类型。")
            };
            tokens.Add(new(group, new EditField(label, value, min: 1, max: max), Encode));
        }
        return tokens.Count == 0
            ? "此项没有可编辑的单件价格。使用脚本、空值和原生零价保留。"
            : "单件金币和单件钻石均为卖价。商店或回收时可能采用其他规则。请先备份存档，再核对单次交易，避免批量出售溢出。";
    }
}
