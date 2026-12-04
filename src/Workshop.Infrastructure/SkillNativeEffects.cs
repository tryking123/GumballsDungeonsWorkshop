using System.Text.RegularExpressions;
using Workshop.Core;
using static Workshop.Infrastructure.TableDigits;

namespace Workshop.Infrastructure;

public static partial class GameTables
{
    // 本文件的规则编号、参数和词条均为解码值。原始槽仍由固定摘要保护。
    private sealed record NumericRange(string Unit, int Max, int? Divisor, int Min = 1);

    // 仅五类效果的首参明确是数值，其余规则仍按原目标和条件校验。
    private static (string Label, int Max)? ExtraParameter(string code) => code switch
    {
        "97" => ("额外伤害（‰）· rate", 9999),
        "486" => ("吸血比例（‰）· rate", 1000),
        "498" => ("溅射比例（‰）· rate", 1000),
        "094" => ("额外商品数 · amount", 99),
        "154" => ("生命增量 · amount", 9999),
        _ => null
    };

    private static NativeEffect CreateNativeEffect(string value, string[] numbers,
        Dictionary<(string, string), string> words, string[] replacements)
    {
        if (!value.StartsWith("cbdc:", StringComparison.Ordinal))
        {
            const string script = "原有效果 · 脚本";
            return new(script, [script, .. replacements], numbers, 1, 0, null, "脚本没有可编辑的数值，可以替换整项。");
        }
        var args = value[5..].Split('\n');
        string code = args[0], target = SkillTextCodec.Decode(args[1]);
        int id = Number(code);
        string topic = NativeTopic(id, target, words);
        string template = words.GetValueOrDefault(("cbdc", code), "");
        var range = NativeRange(id, int.Parse(numbers[0]), int.Parse(numbers[^1]), template);
        string name = id switch
        {
            14 => topic + "魔法效果提升",
            16 => "伤害类魔法暴击概率",
            23 => $"进入迷宫获得【{topic}】卷轴",
            37 => "反射伤害减免",
            185 => "伤害类专属技威力提升",
            200 => $"{topic}提升",
            215 => "炼金坊额外增加工匠",
            414 => "标记猎物，击败后额外获得探索点",
            419 => "黎明巨炮 · 攻击溅射概率",
            473 => $"逐层获得 · {topic}",
            493 => "半神巫妖雕像 · 初始信仰等级",
            496 when target == "332" => "梦魇 · 灵魂所受伤害传递给本体",
            498 => "攻击吸血概率",
            514 => "宝物及卷轴商店降价幅度",
            544 => $"逐层获得【{topic}】卷轴",
            597 => $"击败敌人累积能量 · {topic}",
            598 => $"掌握主动技能 · {topic}",
            603 => "技能描述数值",
            700 => "翻开格子累积洞察点",
            716 => "攻击敌人累积野性点",
            724 => "生命上限提升时增加攻击",
            753 => $"自动施放 · {topic}",
            758 => "每层获得龙血",
            815 => $"强化装备 · {topic}",
            829 => $"将【{topic}】转换为其他卷轴",
            842 => "元素球对亡灵生物伤害提升",
            923 => "泰坦护盾 · 每次受创降低所受伤害",
            1220 => $"强化道具 · {topic}",
            1528 => $"同阵营{topic}魔法效果提升",
            1765 => "怪物生命值低于阈值时进入血之饥渴",
            1799 => $"拾取道具时提升属性 · {topic}",
            1920 => $"概率免疫伤害并施放技能 · {topic}",
            1952 => "逐层消耗寿值",
            1953 => "拾取血瓶增加寿值",
            1954 => "每提升 1 点基础属性所需寿值",
            _ => FormatEffectName(template, topic)
        };
        string choice = $"{name}  ·  {range.Unit}  ·  原码 {code}";
        string hint = id switch
        {
            23 => "原表参数包括 0、1000、3000 和 5000。数量和概率的换算未确认，请填配置值。",
            544 => "配置每次获得的卷轴张数。实际发放间隔由游戏决定。",
            603 => "原表标记为“部分效果未开放”。此项用于描述，实际技能可能使用另一项参数。",
            _ when range.Max == 0 => "编号、固定标记或用途未明的参数只可选原表值，也可以替换整个效果。",
            _ when range.Divisor == 10 => "按千分比填写，100 对应 10%。预览按配置推算，实际效果需在游戏中确认。",
            _ => $"可填写{range.Unit}，范围为 {range.Min} 至 {range.Max}。"
        };
        var binding = new EffectTarget(code, Name: name, Unit: range.Unit, Divisor: range.Divisor, Topic: ExtraParameter(code) == null ? topic : null,
            Item: id is 23 or 251 or 273 or 294 or 310 or 463 or 544 or 815 or 1220 ? topic : null);
        return new(choice, [choice, .. replacements], numbers, range.Min, range.Max, binding, name + "\n" + hint);
    }

    // 同一技能五级都给一张卷轴，仍然是数量。相反，主动技、装备强化等有等级索引，不能外推。
    private static NumericRange NativeRange(int id, int min, int max, string template) => id switch
    {
        23 => new("卷轴参数", 9999, null, 0),
        200 => new("增加值", 9999, 1),
        473 => new("千分量", 9999, null),
        603 => new("文案参数", 9999, 1),
        544 or 1486 => new("张数", 99, 1),
        251 or 294 or 463 or 472 or 486 or 1288 => new("件数", 99, 1),
        204 or 753 => new("轮数", 99, 1),
        948 or 949 or 1630 => new("层数", 999, 1),
        59 or 947 => new("阶位", max, 1, min),
        598 or 815 or 1220 or 1405 or 247 or 206 when min != max => new("等级", max, 1, min),
        477 or 478 or 480 or 492 or 493 or 494 or 812 or 912 or 913 or 914 or 915 or 921
            or 927 or 928 or 937 or 943 or 962 or 972 or 1532 or 496 when min != max && max <= 10 =>
            new("强化等级", max, id == 493 ? 1 : null, min),
        496 when min >= 1000 => new("千分比", 9999, 10),
        829 => new("卷轴编号", 0, null),
        1210 => new("技能编号", 0, null),
        37 or 514 => new("千分比", 1000, 10),
        241 or 302 or 417 or 979 or 1309 => new("配置值", 9999, null),
        468 or 582 or 583 or 925 => new("闪避值", 100, 1),
        157 or 209 or 215 or 216 or 239 or 243 or 261 or 273 or 281 or 307 or 310 or 414
            or 445 or 456 or 470 or 560 or 573 or 577 or 578 or 579 or 595 or 597 or 599 or 628
            or 700 or 716 or 717 or 718 or 719 or 720 or 723 or 724 or 747 or 748 or 749 or 750
            or 751 or 758 or 786 or 787 or 873 or 916 or 1222 or 1266 or 1304 or 1496 or 1696
            or 1799 or 1898 or 1952 or 1953 or 1954 => new("数值", 9999, 1),
        133 or 181 or 290 or 413 or 419 or 422 or 448 or 467 or 575 or 800 or 804 or 821 or 901
            or 934 or 939 or 1212 or 1221 or 1420 or 1920 or 1950 => new("概率千分比", 1000, 10),
        185 or 439 or 471 or 703 or 842 or 922 or 923 => new("千分比", 9999, 10),
        _ when template.Contains("(1)%", StringComparison.Ordinal) =>
            new("千分比", template.Contains("概率", StringComparison.Ordinal) ? Math.Max(1000, max) : 9999, 10),
        _ => new(min == max ? "固定参数" : "原表选项", 0, null)
    };

    private static string NativeTopic(int id, string target, Dictionary<(string, string), string> words)
    {
        string? group = id switch
        {
            8 or 42 or 204 or 241 or >= 300 and <= 309 or 539 or 560 or 574 or 575 or 576
                or 753 or 785 or 985 or 1266 or 1336 or 1379 or 1420 or 1920 => "jesii",
            23 or 247 or 251 or 273 or 294 or 310 or 447 or 463 or 472 or 473 or 486 or 544 or 804 or 815
                or 829 or 873 or 1220 or 1630 => "spfy",
            628 or 838 => "jksp",
            625 => "cfp",
            598 => "jisyf,jesii",
            573 or 577 or 578 or 579 or 582 or 583 or 584 or 595 or 717 or 718 or 719 => "wgyc",
            _ => null
        };
        if (group != null && words.TryGetValue((group, Encode(target)), out var reference)) return reference;
        if (group == "spfy" && target.Split('~') is [var first, var last]
            && words.TryGetValue((group, Encode(first)), out var start)
            && words.TryGetValue((group, Encode(last)), out var end)) return start + " 至 " + end;
        if (id is 14 or 905 or 1309 or 1528)
        {
            string element = target.Split('+')[^1];
            return element switch
            {
                "1" => "火系", "2" => "水系", "4" => "气系", "8" => "光系", "16" => "暗系",
                "32" => "土系", "all" => "所有", "cure" => "恢复类", "assist" => "辅助类",
                "damage" => "伤害类", _ => target
            };
        }
        if (id is >= 747 and <= 751)
            return target switch { "1" => "战斗系", "2" => "魔法系", "4" => "冒险系", _ => target };
        return target switch
        {
            "attack" => "攻击", "magic" => "魔力", "hp" => "生命值", "mp" => "魔法值",
            "cannon" => "陷阱威力",
            "max_hp" => "生命上限", "max_mp" => "魔法上限", "defense" => "降低敌人攻击",
            "accuracy" => "命中", "dodge" => "闪避", "search_point" => "探索点", "money" => "金币",
            "all" => "所有魔法", "burn" => "燃烧", "curse" => "诅咒", "poisoned" or "poisoned3" => "中毒",
            "track" => "猎物", "boss" => "首领", "round_hp" => "每轮恢复生命值", "equip" => "装备",
            _ => target
        };
    }

    private static string FormatEffectName(string template, string topic)
    {
        if (template.Length == 0) return "特殊效果 · " + topic;
        template = Regex.Replace(template.Replace("【不显示】", ""), @"\[[^\]]*\]", "");
        var plain = SkillTextCodec.Decode(Encode(template));
        // 目标也可能是阈值、倍率或编号，不能直接把目标原值拼进百分比。
        plain = plain.Replace("⟦0⟧%", "一定比例").Replace("⟦1⟧%", "V%");
        var result = Regex.Replace(plain, "⟦([^⟧]+)⟧", m => m.Groups[1].Value switch
        {
            "0" => topic, "1" => "V", "2" => "N", "floor" => "指定", "resist" => "抗性",
            "recover" => "恢复", "unit" => "个", "sign" => "+", _ => m.Value
        });
        return plain.Contains("⟦0⟧", StringComparison.Ordinal) || topic == "1" ? result : result + " · " + topic;
    }
}
