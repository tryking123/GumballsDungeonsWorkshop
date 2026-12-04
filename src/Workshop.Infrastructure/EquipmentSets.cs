using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Workshop.Core;
using static Workshop.Infrastructure.TableDigits;

namespace Workshop.Infrastructure;

/// <summary>编辑套装条件、加值和特殊效果。用原槽校验整表固定内容，另行核对替换效果与计数规则。</summary>
internal static partial class EquipmentSets
{
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private const string Prefix = "([\"sv\"]=";
    private static readonly Regex Tuple = new(@"\((\d+)\n([^\n]+)\n([^\n]+)\n([^\n]+)\n\)\n");
    private static readonly string[] Stats = ["gppgwe", "ygtsw", "ygm,zc", "ygm,yc", "vfufrjf", "gwwkbgwo", "vdvtf"];
    private static readonly CultureInfo Culture = CultureInfo.InvariantCulture;

    private sealed record Scalar(EditField Field, int Scale);
    private sealed record Slot(string Code, string Target, string Amount, string Tail)
    {
        public Scalar? First { get; set; }
        public Scalar? Second { get; set; }
        public bool Optional { get; set; }

        public string Format(bool skeleton)
        {
            if (Optional && (skeleton || Second!.Field.Value == "0")) return "";
            string Value(string raw, Scalar? scalar)
            {
                if (scalar == null) return raw;
                if (skeleton) return "\0";
                if (!scalar.Field.Changed) return raw;
                decimal value = decimal.Parse(scalar.Field.Value, Culture) * scalar.Scale;
                return Encode(value.ToString("0", Culture));
            }
            return $"({Code}\n{Value(Target, First)}\n{Value(Amount, Second)}\n{Tail}\n)\n";
        }
    }

    private static Scalar Number(string label, string raw, int max = 9999, bool percent = false, bool optional = false)
    {
        string value = raw switch { "9f2" => "1000", "5f2" => "2000", _ => Decode(raw) };
        if (!int.TryParse(value, NumberStyles.None, Culture, out int n) || value != n.ToString(Culture))
            throw new InvalidDataException("套装属性数值格式无效。");
        if (percent) value = (n / 10m).ToString("0.#", Culture);
        var field = new EditField(label + (percent ? "（%）" : ""), value, min: optional || percent ? 0 : 1,
            max: max, allowDecimal: percent, decimalPlaces: 1)
        {
            Group = optional ? "可选加值（0 不添加）" : "原有套装属性"
        };
        if (!field.IsValid) throw new InvalidDataException($"套装{label}超出支持范围。");
        return new(field, percent ? 10 : 1);
    }

    internal static EditTable Open(string root, byte[] bytes)
    {
        var text = Utf8.GetString(bytes);
        var trigger = new EquipmentSetTriggers(ref text);
        var rows = text.Split(Prefix);
        if (rows.Length != 75 || text.Contains('\0')) throw new InvalidDataException("装备套装表结构不匹配。");
        GameTables.Check("效果定义", GameTables.Dependency(root, "prop"),
            "f2f56340161ac128d8eadf03710407422d84d137ab2ca9571cbcf0f8a6d1a618");
        var words = Regex.Matches(Localization(root), """\["((?:jksp|spfy|jesii|jkyydr|ydrjpfb),[0-9]+,9|jksp,[0-9]+,5)"\]="([^"]*)""")
            .ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value);
        string Name(string kind, string id) => words.TryGetValue($"{kind},{id},9", out string? name)
            ? SkillTextCodec.Decode(name) : $"编号 {Decode(id)}";

        var effects = new SetEffects(Name, rows);
        var entries = new List<EditEntry>();
        var skeleton = (string[])rows.Clone();
        var writers = new Dictionary<int, Func<string>>();
        for (int i = 1; i < rows.Length; i++)
        {
            string row = rows[i];
            string id = row.Split('\n', 2)[0];
            string title = $"{Name("jksp", id)}  ·  {Decode(id)}";
            string[] members = Regex.Match(row, """\["gwpsaf"\]=\(([\d\n]+)\)""").Groups[1].Value
                .Split('\n', StringSplitOptions.RemoveEmptyEntries);
            string summary = string.Join("、", members.Select(item => Name("spfy", item)));
            string info = "套装组成  " + string.Join("、", members
                .Select(item => words.ContainsKey($"spfy,{item},9") ? $"{Name("spfy", item)}（{Decode(item)}）" : Name("spfy", item)));
            var fields = new List<EditField>();
            trigger.Bind(id, members, fields);
            info += "\n按套装中的不同部件编号计数。同一件即使穿戴和背包都有，也只算一件。游戏原有减件效果仍适用。";
            if (Decode(id) == "68") info += "\n本版装备表找不到这些部件，尚未确认能否在迷宫中获得。";
            var list = EffectList(row);
            info += "\n替换特殊效果后请核对数值。跨套装效果组合未在游戏内验证。";
            if (words.TryGetValue($"jksp,{id},5", out string? fixedText))
                info += "\n固定说明不会随效果变化。\n" + SkillTextCodec.Decode(fixedText);
            if (!list.Success)
            {
                var formula = Regex.Match(row, """\["cbdc"\]=("EOUE,GZCF,\d+,TIRT")""").Groups[1];
                if (!formula.Success) throw new InvalidDataException("未知套装公式。");
                var render = effects.BindSlot(i, formula.Index, null, formula.Value, 1, fields);
                writers[i] = () => row[..formula.Index] + render() + row[(formula.Index + formula.Length)..];
                entries.Add(new(title, info + "\n选择其他效果将替换整套公式。可选回原套装公式。", fields)
                    { Summary = "原生公式套装  |  " + summary });
                continue;
            }
            var matches = Tuple.Matches(list.Value);
            var slots = matches.Select(ParseSlot).ToList();
            if (slots.Count == 0 || string.Concat(slots.Select(s => s.Format(false))) != list.Value)
                throw new InvalidDataException("装备套装效果格式不匹配。");

            // 原版的基础属性都在特殊效果前面。三套仅有基础属性，按编号确定原槽数量。
            int original = Decode(id) switch { "23" or "69" => 2, "26" => 1, _ => slots.FindLastIndex(s => s.Code != "533") + 1 };
            var stats = new HashSet<string>();
            for (int j = 0; j < slots.Count; j++)
            {
                var slot = slots[j];
                slot.Optional = j >= original;
                if (slot.Optional && (slot.Code != "533" || slot.Tail != "-9" || slot.Amount == Encode("0")))
                    throw new InvalidDataException("套装额外加值格式不匹配。");
                if (slot.Code == "533")
                {
                    string key = slot.Target.Trim('"');
                    if (!Stats.Contains(key) || slot.Target != $"\"{key}\"" || !stats.Add(key))
                        throw new InvalidDataException("套装属性无效或重复。");
                }
            }
            foreach (string stat in Stats.Except(stats))
                slots.Add(new("533", $"\"{stat}\"", Encode("0"), "-9") { Optional = true });

            info += "\n可选加值填 0 时不添加，已添加的可选加值填 0 可移除。";
            if (slots.Any(slot => slot.Code == "412"))
                info += "\n逐层魂芯填 500 对应每两层获得 1 个，1000 对应每层 1 个。";
            var renderers = new List<Func<string>>();
            int special = 0;
            for (int j = 0; j < slots.Count; j++)
            {
                var slot = slots[j];
                Bind(slot, Name);
                if (slot.Code == "533")
                {
                    fields.Add(slot.Second!.Field);
                    renderers.Add(() => slot.Format(false));
                }
                else renderers.Add(effects.BindSlot(i, list.Index + matches[j].Index, slot,
                    matches[j].Value, ++special, fields));
            }
            string ReplaceList(string value) => row[..list.Index] + value + row[(list.Index + list.Length)..];
            skeleton[i] = ReplaceList(string.Concat(slots.Select(s => s.Format(true))));
            writers[i] = () => ReplaceList(string.Concat(renderers.Select(render => render())));
            entries.Add(new(title, info, fields) { Summary = summary });
        }
        effects.CheckComplete();
        GameTables.Check("装备套装", Utf8.GetBytes(string.Join(Prefix, skeleton)),
            "f38430252e917b64f6e0eddd3273dd1275b8e0a7db192409b49d164bb9a1895a");
        return new(entries, () =>
        {
            var result = (string[])rows.Clone();
            foreach (var (index, render) in writers) result[index] = render();
            return Utf8.GetBytes(string.Join(Prefix, result) + trigger.Render(root));
        });
    }

    private static void Bind(Slot slot, Func<string, string, string> name)
    {
        string target = slot.Target.Trim('"');
        string id = Decode(target);
        string Stat() => GameTables.Attribute(target);
        Scalar Percent(string label, int max = 100) => Number(label, slot.Amount, max, percent: true);
        Scalar Amount(string label, int max = 9999) => Number(label, slot.Amount, max);
        string element = id switch
        {
            "1" => "火系", "2" => "水系", "4" => "气系", "8" => "光系", "16" => "暗系", "32" => "土系",
            "gii" => "所有", _ => "伤害类"
        };
        string race = id switch { "1" => "亡灵", "2" => "野兽", "32" => "恶魔", _ => "种族 " + id };

        // 这四种效果的第一参数是独立数值，其余目标、编号和脚本不重写。
        slot.First = slot.Code switch
        {
            "495" => Number("攻击伤害加成", slot.Target, 999, percent: true),
            "460" => Number("攻击额外伤害", slot.Target),
            "9543" => Number("复活恢复生命", slot.Target, 100, percent: true),
            "963" => Number("心智值低于", slot.Target),
            _ => null
        };
        slot.Second = slot.Code switch
        {
            "533" => Number(Stat() + "加值", slot.Amount, target is "gwwkbgwo" or "vdvtf" ? 100 : 9999,
                optional: slot.Optional),
            "532" => Amount("每层恢复" + Stat()),
            "022" => Amount("持续轮数"),
            "028" => Percent("击杀施法概率"),
            "94" => Percent(element + "魔法效果", 999),
            "093" => Amount("击杀恢复" + Stat()),
            "036" => Percent("反射伤害", 999),
            "495" or "460" => Percent("额外伤害概率"),
            "45" => Percent("攻击施法概率"),
            "505" => Amount(Stat() + "消耗加值"),
            "170" => Amount("击杀" + name("ydrjpfb", target) + "本层加攻"),
            "177" => Amount("击杀" + name("ydrjpfb", target) + "获探索点"),
            "790" => Percent("额外探索点", 999),
            "14" => Percent("专属掉率加成", 999),
            "932" => Percent("敌人攻击降低"),
            "41" => Percent("对" + name("ydrjpfb", target) + "额外伤害", 999),
            "189" => Amount("翻板本层" + Stat() + "加值"),
            "797" => Amount("套件额外轮数"),
            "9" => Percent(Stat() + "提升", 999),
            "943" => Percent(name("jkyydr", target) + " " + id + " 提升", 999),
            "8" or "2" => Percent("所受伤害降低"),
            "92" => Percent(Stat() + "消耗调整"),
            "49" => Percent("对" + race + "额外伤害", 999),
            "9549" => Percent("击杀提升" + Stat() + "概率"),
            "97" => Percent("伤害魔法加成概率"),
            "9543" => Percent("复活概率"),
            "156" => Amount("结算奖励数量"),
            "42" => Percent((target == "gppgwe" ? "攻击" : "魔法") + "忽视抗性"),
            "520" => Amount("每 10 层果实数", 99),
            "9243" => Percent("机甲" + Stat() + "提升", 999),
            "9200" => Percent("伙伴攻击提升", 999),
            "648" => Amount(GameTables.Attribute(target.Split('+')[0]) + "+1 所需击杀数"),
            "963" => Percent("低心智魔法提升", 999),
            "9268" => Amount("首次获得" + name("spfy", target) + "数量", 99),
            "413" => Amount("每件装备" + Stat() + "加值"),
            "419" => Percent("穿齐装备" + Stat() + "提升", 999),
            "9462" => Percent("出战英雄" + GameTables.Attribute(target.Split(',')[^1]) + "提升", 999),
            "412" => Amount("逐层魂芯（千分量）"),
            "5934" => Amount("触发败血伤害阈值"),
            _ => null
        };
    }

    private static string ReadOnlyEffect(Slot slot, Func<string, string, string> name) => slot.Code switch
    {
        "025" or "668" => "每层获得 " + Decode(slot.Target.Trim('"')) + " 阶随机卷轴。",
        "450" => "掌握" + name("jesii", slot.Target) + "。这是技能引用。",
        "085" => name("jkyydr", slot.Target) + "掌握自爆。这是召唤物引用。",
        "9542" => "奖励间隔和内容由引用的技能决定。",
        "9832" => "魔能护盾由状态脚本控制。",
        _ => "未知效果 " + slot.Code
    };
}
