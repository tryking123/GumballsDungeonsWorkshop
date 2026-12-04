using System.Globalization;
using System.Text.RegularExpressions;
using Workshop.Core;
using static Workshop.Infrastructure.TableDigits;

namespace Workshop.Infrastructure;

public static partial class GameTables
{
    // 本版效果定义中第二参数明确标为 {1}% 的编号（玩家编号，排除仅有开关取值的项）。
    private static readonly HashSet<int> PercentageProperties =
    [
        3,8,9,14,15,16,32,36,38,39,41,42,43,44,46,51,53,54,64,67,68,73,81,84,86,95,
        102,103,129,136,137,145,152,154,158,173,174,178,186,189,190,191,198,207,223,224,
        276,278,402,408,412,433,434,438,444,458,482,508,513,525,539,540,542,547,548,555,
        557,558,559,562,565,715,729,731,739,757,761,762,764,770,777,784,794,798,807,884,
        931,1223,1226,1227,1237,1241,1245,1246,1252,1253,1259,1260,1261,1303,1335,1337,
        1343,1344,1361,1362,1379,1396,1404,1411,1428,1467,1479,1500,1525,1537,1561,1562,
        1573,1574,1578,1605,1620,1629,1633,1641,1643,1697,1699,1701,1733,1740,1747,1751,
        1796,1801,1802,1828,1833,1837,1861,1872,1877,1884,1912,1914,1915,1918
    ];

    private sealed record OtherNumber(int Start, string Value, int Bound, string Code, string Topic, string Unit, int? Divisor)
    {
        public string Put(string slot, string replacement) => slot.Remove(Start, Value.Length).Insert(Start, replacement);
    }

    // 与固定摘要共用唯一的定位规则。只取声明过的位置，绝不将整个调用内的数字依次当成数值。
    private static OtherNumber? IdentifyNumber(string value)
    {
        int open = value.IndexOf(':');
        if (open < 1 || !value.EndsWith('{') || Editable.IsMatch(value)) return null;
        string method = SkillTextCodec.Decode(value[..open]);
        var parts = value[(open + 1)..^1].TrimEnd('\n').Split('\n');
        OtherNumber? At(int index, int bound, string unit, int? divisor = null, string topic = "")
        {
            string number = Decode(parts[index]);
            if (!int.TryParse(number, out int n) || n == 0 || n < -bound || n > bound ||
                n.ToString(CultureInfo.InvariantCulture) != number) return null;
            int start = open + 1;
            for (int j = 0; j < index; j++) start += parts[j].Length + 1;
            return new(start, number, bound, method is "prop" or "bishop_prop" ? parts[0] : method, topic, unit, divisor);
        }
        if (method == "bishop_prop" && parts.Length == 4 && parts[3] == "-9")
            return Decode(parts[0]) switch
            {
                "200" => At(2, 9999, "增量", 1, SkillTextCodec.Decode(parts[1])),
                "114" => At(2, 1000, "首领伤害减免千分比", 10),
                _ => null
            };
        if (method == "prop" && parts.Length is 3 or 4 && int.TryParse(Decode(parts[0]), out int id))
        {
            string target = SkillTextCodec.Decode(parts[1]);
            return id switch
            {
                524 or 744 or 776 or 893 => At(1, 99, "间隔轮数", 1, Decode(parts[2])),
                503 => At(1, 99, "远程攻击间隔轮数", 1),
                207 when target is "attack" or "magic" => At(2, 1000, "千分比", 10, target == "attack" ? "物理抗性" : "魔法抗性"),
                508 or 855 => At(2, 1000, "千分比", 10, id == 508 ? "反射伤害" : "道具减伤"),
                826 when target == "16" => At(2, 150, "魔藤攻击损血参数"),
                204 or 253 or 254 => At(2, 99, "轮数", 1, target),
                240 => At(2, 5, "幽灵船冷却减免轮数", 1),
                223 or 224 => At(2, 100, "百分点", 1, target),
                468 => At(2, 100, "闪避值", 1, target),
                560 => At(2, 5, "魔龙炮弹数量", 1),
                1270 => At(2, 9999, "每层恢复魔法值", 1),
                200 or 203 or 226 or 261 or 502 or 510 or 526 or 787 or 1341 => At(2, 9999, "增量", 1, target),
                538 => At(2, 9999, "击败敌人攻击增量", 1),
                843 => At(2, 9999, "发射后威力增量", 1),
                849 or 1244 => At(2, 999, "所需击败数", 1),
                1343 => At(2, 9999, "额外伤害", 1),
                1 or 3 or 8 or 14 or 16 or 36 or 37 or 38 or 41 or 42 or 43 or 44 or 46 or 51
                    or 102 or 103 or 115 or 154 or 408 or 412 or 413 or 438 or 439 or 457 or 539 or 540
                    or 541 or 542 or 558 or 559 or 764 or 798 or 807 or 844 or 1241 or 1245 or 1246
                    or 1259 or 1260 or 1261 or 1269 or 1271 or 1272 or 1273 or 1277 or 1278 or 1279
                    or 1340 or 1344 => At(2, 1000, "千分比", 10, target),
                762 or 854 => At(2, 3000, "千分比", 10, target),
                _ when PercentageProperties.Contains(id) => At(2, id is 129 or 1620 ? 3000 : 1000, "比例参数", topic: target),
                _ => null
            };
        }
        // 首参数为纯数值的伤害/治疗等内置指令。保留所有模式标记和附加参数。
        return method switch
        {
            "damage_mon" or "physic_attack" or "vertical_damage" or "element_damage" when parts.Length == 1
                => At(0, 99999, "伤害参数"),
            "damage" or "global_damage" when parts.Length is 1 or 3 => At(0, 99999, "伤害参数"),
            "chain_damage" or "star_damage" when parts.Length == 2 => At(0, 99999, "伤害参数"),
            "area_damage2" when parts.Length == 4 => At(0, 99999, "范围伤害参数"),
            "open_grid" when parts.Length == 1 => At(0, 9999, "翻开石板参数"),
            "acc_prop" when parts.Length == 2 && SkillTextCodec.Decode(parts[0]) is "ice_shield" or "light_shield"
                => At(1, 99999, "护盾吸收参数"),
            "value_damage" when parts.Length == 1 => At(0, 99999, "固定伤害", 1),
            "global_value_damage" when parts.Length == 1 => At(0, 99999, "全体固定伤害", 1),
            "hero_damage" when parts.Length == 3 => At(2, 99999, "伤害参数"),
            "self_damage" when parts.Length == 2 => At(0, 1000, "自身受伤参数"),
            "cure" when parts.Length == 1 => At(0, 9999, "治疗参数"),
            "cure_hp" when parts.Length == 2 => At(0, 9999, "治疗参数"),
            "stop_action" when parts.Length == 2 => At(0, 99, "停止行动时长参数"),
            "stone_skin" or "lost_light" or "transfiguration" when parts.Length == 2 => Duration(1),
            "buff" or "improve_attack_status" or "curse_weaken" or "weaken_by_floor" or "absorb"
                when parts.Length == 3 => Duration(2),
            "common_status" when parts.Length >= 4 => Duration(3),
            "weaken_mon" when parts.Length == 4 => Duration(3),
            "weaken" or "weaken_mon1" or "global_damage_status" or "spray_status" or "arhat_body"
                when parts.Length == 5 => Duration(4),
            "frost_nova" or "franken_buff" when parts.Length == 6 => Duration(5),
            "back_floor" when parts.Length <= 2 && !parts[0].StartsWith('-') => At(0, 99, "回退层数参数"),
            "add_attrib_forever" when parts.Length == 2 => At(1, 9999, "永久增量", 1, SkillTextCodec.Decode(parts[0])),
            "skill_bonus" or "bonus" when parts.Length == 3 && Decode(parts[0]) == "2"
                && SkillTextCodec.Decode(parts[1]) is "attack" or "magic" or "max_hp" or "max_mp"
                => At(2, 9999, "增量", 1, SkillTextCodec.Decode(parts[1])),
            _ => null
        };

        // 负数是整层/永久标记。计时结算可能包含施放当轮，故不直接替换游戏的动态轮数。
        OtherNumber? Duration(int index) => parts[index].StartsWith('-') ? null : At(index, 99, "持续时间参数");
    }

    private static string MaskOtherSlot(Match slot)
    {
        string value = slot.Groups[2].Value;
        if (IdentifyNumber(value) is not { } number) return slot.Value;
        return slot.Groups[1].Value + number.Put(value, number.Value.StartsWith('-') ? "-\0" : "\0") + "\"";
    }

    private static EditTable OtherSkills(string[] rows, EditTable effects, Dictionary<(string, string), string> words)
    {
        var entries = effects.Entries.ToArray();
        var changes = new Dictionary<int, Dictionary<string, (OtherNumber Number, EditField Field)>>();
        for (int i = 1; i < rows.Length; i++)
        {
            string row = rows[i];
            if (CanAdd(row) || Id(row) == Vine) continue;
            var entry = entries[i - 1];
            var fields = entry.Fields.ToList();
            var fixedSlots = new List<string>();
            foreach (Match slot in Slot.Matches(row))
            {
                string prefix = slot.Groups[1].Value, value = slot.Groups[2].Value;
                if (value == "" || Editable.IsMatch(value)) continue;
                int index = Number(prefix.Substring(7, 1));
                if (IdentifyNumber(value) is not { } number)
                {
                    string script = SkillTextCodec.Decode(value);
                    string detail = value.StartsWith("cbdc:", StringComparison.Ordinal)
                        ? DescribeSpecial(words, value) + " · " + script : "脚本 " + script;
                    fixedSlots.Add($"效果 {index} · 只读 · {detail}");
                    continue;
                }
                var (name, topic) = OtherTopic(number, words);
                var effect = new EffectTarget(number.Code, Divisor: number.Divisor, Topic: topic, Name: name, Unit: number.Unit);
                string label = $"效果 {index} · " + (name == "" ? "" : name + " · ") + number.Unit;
                bool negative = number.Value.StartsWith('-');
                var field = new EditField(label, number.Value, min: negative ? -number.Bound : 1, max: negative ? -1 : number.Bound)
                {
                    NumericSlot = index,
                    Target = () => effect
                };
                fields.Add(field);
                if (!changes.TryGetValue(i, out var map)) changes.Add(i, map = []);
                map.Add(prefix, (number, field));
            }
            if (fixedSlots.Count == 0 && fields.Count == 0) fixedSlots.Add("本行没有配置效果参数。");
            entries[i - 1] = entry with
            {
                Fields = fields.OrderBy(f => f.NumericSlot == 0
                    ? fields.First(n => n.SlotChoice == f).NumericSlot : f.NumericSlot).ToArray(),
                Summary = string.Join("\n", fixedSlots),
                Description = "同一编号的改动影响所有引用者。比例和伤害参数按配置单位输入，实际数值由游戏计算。"
                    + (fixedSlots.Count == 0 ? "" : "只读项涉及脚本、编号、条件或尚未确认含义的参数。")
            };
        }
        return new(entries, () =>
        {
            byte[] bytes = effects.Render();
            string[]? output = null;
            foreach (var (i, map) in changes)
            {
                if (!map.Values.Any(v => v.Field.Changed)) continue;
                output ??= ReadText(bytes).Split(SkillPrefix);
                output[i] = Slot.Replace(output[i], m =>
                {
                    string prefix = m.Groups[1].Value;
                    return map.TryGetValue(prefix, out var edit) && edit.Field.Changed
                        ? prefix + edit.Number.Put(m.Groups[2].Value, Encode(edit.Field.Value)) + "\"" : m.Value;
                });
            }
            return output == null ? bytes : Utf8.GetBytes(string.Join(SkillPrefix, output));
        });
    }

    private static (string Name, string Topic) OtherTopic(OtherNumber number, Dictionary<(string, string), string> words)
    {
        string target = number.Topic;
        if (!int.TryParse(Decode(number.Code), out int id))
        {
            string attribute = target == "" ? "" : NativeTopic(200, target, words);
            return (attribute, attribute);
        }
        if (id is 524 or 744 or 776 or 893)
        {
            string spell = words.GetValueOrDefault(("jesii", Encode(target)), "远程技能");
            return (spell + " " + target, spell);
        }
        if (target == "" || id is 207 or 508 or 855) return (target, target);
        string topic = NativeTopic(id is 43 or 44 or 540 ? 8 : id, target, words);
        if (id is 1 or 200 or 1340 or 1341) return (topic, topic);
        string name = id switch
        {
            37 => "降低反射伤害",
            541 => "气系魔法令时间停止",
            1241 when target.StartsWith("mp+", StringComparison.Ordinal) => $"击败敌人恢复 {target[3..]} 点魔法值的概率",
            1269 => "天眼光束额外施放概率",
            1271 => "攻击时施放天外梵音概率",
            1272 => "攻击时施放蛇骨盾概率",
            1273 => "攻击时召唤分身概率",
            1277 => "斩杀生命阈值",
            1278 => "首领斩杀生命阈值",
            1279 => "抵挡致命伤害概率",
            _ => FormatEffectName(words.GetValueOrDefault(("cbdc", number.Code), $"效果 {id}"), topic)
        };
        return (name, topic);
    }
}
