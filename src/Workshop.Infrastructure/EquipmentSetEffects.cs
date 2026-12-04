using System.Text.RegularExpressions;
using Workshop.Core;
using static Workshop.Infrastructure.TableDigits;

namespace Workshop.Infrastructure;

internal static partial class EquipmentSets
{
    private static Group EffectList(string row) =>
        Regex.Match(row, """\["cbdc"\]=\((.*?)\)\n\["yfbtf,xdrkj"\]""", RegexOptions.Singleline).Groups[1];

    private static Slot ParseSlot(Match match) =>
        new(match.Groups[1].Value, match.Groups[2].Value, match.Groups[3].Value, match.Groups[4].Value);

    /// <summary>从原位效果生成候选。替换时保留原槽，读回时分别验证原表摘要和替换项的完整参数形状。</summary>
    private sealed class SetEffects
    {
        private const string Formula = "原套装公式";
        private const string Marker = "--[[WSE1:";
        private static readonly Regex Replaced = new(@"--\[\[WSE1:(?<hex>[0-9A-F]{2,512})\]\](?<formula>\()?"
            + Tuple + @"(?(formula)\))");
        private readonly Func<string, string, string> name;
        private readonly Dictionary<(int Row, int Offset), Slot> active = [];
        private readonly Dictionary<string, Slot> templates = [];
        private readonly Dictionary<string, string> shapes = [];
        private readonly Dictionary<string, string> hints = [];

        public SetEffects(Func<string, string, string> name, string[] rows)
        {
            this.name = name;
            for (int i = 1; i < rows.Length; i++)
            {
                // 替换注释中的原效果仍受整表摘要保护。按还原后的字符偏移匹配本行槽位。
                int delta = 0;
                rows[i] = Replaced.Replace(rows[i], m =>
                {
                    string hex = m.Groups["hex"].Value;
                    if (hex.Length % 2 != 0) throw new InvalidDataException("套装原槽信息不完整。");
                    string raw = Utf8.GetString(Convert.FromHexString(hex));
                    if (raw.Contains('\0') || (m.Groups["formula"].Success
                        ? !Regex.IsMatch(raw, "\\A\"EOUE,GZCF,[0-9]+,TIRT\"\\z")
                        : Tuple.Match(raw).Value != raw))
                        throw new InvalidDataException("套装原槽格式不匹配。");
                    active.Add((i, m.Index + delta), ParseSlot(m));
                    delta += raw.Length - m.Length;
                    return raw;
                });
                foreach (Match m in Tuple.Matches(EffectList(rows[i]).Value))
                    if (m.Groups[1].Value != "533") Register(ParseSlot(m));
            }
            // 原版装备的逐层状态，以及技能/装备的击杀施法。目标和尾标记均为本版已有组合。
            foreach (string id in new[] { "210", "211", "212", "498" })
                Register(new("022", Encode(id), Encode("10"), "-9"));
            foreach (string id in new[] { "24", "42", "25" })
                Register(new("028", Encode(id), Encode(id == "25" ? "30" : "100"), "-9"));
            hints[Formula] = "使用该套装原本的游戏公式。";
        }

        private void Register(Slot slot)
        {
            Bind(slot, name);
            string shape = slot.Format(true);
            if (shapes.ContainsKey(shape)) return;
            string spell = slot.Code is "022" or "028" or "45"
                ? name("jesii", slot.Target) + " · " + Decode(slot.Target) : "";
            string title = slot.Code switch
            {
                "022" => "每层赋予 " + spell,
                "028" => "击杀施放 " + spell,
                "45" => "攻击施放 " + spell,
                "025" or "668" => "每层随机卷轴 · " + Decode(slot.Target.Trim('"')) + " 阶",
                "085" => name("jkyydr", slot.Target) + "掌握自爆 · " + Decode(slot.Target),
                "450" => "掌握" + name("jesii", slot.Target),
                "2" when slot.Target.StartsWith('"') => "所受伤害降低 · 套装 101",
                "9542" => name("jesii", slot.Target),
                "9832" => "施法获得魔能护盾",
                _ => slot.First?.Field.Label ?? slot.Second?.Field.Label ?? ReadOnlyEffect(slot, name)
            };
            string key = title.Replace("（%）", "") + "  ·  原码 " + slot.Code;
            if (!templates.TryAdd(key, slot)) throw new InvalidDataException($"套装特殊效果名称重复（{key}）。");
            shapes.Add(shape, key);
            hints[key] = slot.Code switch
            {
                "022" => "进入新的一层时赋予该状态，可设置持续轮数。",
                "028" => "击败敌人时按所填概率施放该技能。持续时间由技能决定。",
                "45" => "攻击时按所填概率施放该技能。",
                "412" => "500 对应每两层 1 个，1000 对应每层 1 个。",
                _ => slot.Second == null ? ReadOnlyEffect(slot, name)
                    : string.Join("、", new[] { slot.First, slot.Second }.OfType<Scalar>().Select(s => s.Field.Label))
            };
        }

        public void CheckComplete()
        {
            if (active.Count > 0) throw new InvalidDataException("套装替换项不属于特殊效果槽。");
        }

        public Func<string> BindSlot(int row, int offset, Slot? origin, string raw, int index, List<EditField> fields)
        {
            string original = origin == null ? Formula : shapes[origin.Format(true)];
            string current = original;
            if (active.Remove((row, offset), out var replacement))
            {
                Bind(replacement, name);
                current = shapes.GetValueOrDefault(replacement.Format(true))
                    ?? throw new InvalidDataException("未知套装特殊效果或目标。");
                if (current == original) throw new InvalidDataException("套装效果记录重复。");
            }
            string label = $"特殊效果 {index}";
            string[] options = [original, .. templates.Keys.Where(k => k != original)];
            var choice = new EditField(label, current, options) { Group = "特殊效果", OptionHints = hints };
            fields.Add(choice);
            Slot? Lookup(string v) => v == original ? origin : v == current ? replacement : templates.GetValueOrDefault(v);
            EditField Parameter(Func<Slot, Scalar?> part, string suffix)
            {
                EditField? Get(string v) => Lookup(v) is { } selected ? part(selected)?.Field : null;
                var before = Get(current);
                string key = label + " · " + (before?.Label ?? suffix);
                var number = new EditField(key, before?.Original ?? "") { Group = choice.Group };
                number.SetParameterFrom(choice, Get);
                number.ShowWhen(choice, v => Get(v) != null);
                fields.Add(number);
                return number;
            }
            var first = Parameter(s => s.First, "参数 1");
            var second = Parameter(s => s.Second, "参数 2");
            return () =>
            {
                if (Lookup(choice.Value) is not { } selected) return raw;
                // 不修改共享模板。原值未变时保持原文件的科学计数法。
                var copy = selected with { };
                Bind(copy, name);
                if (copy.First != null) copy.First.Field.Value = first.Value;
                if (copy.Second != null) copy.Second.Field.Value = second.Value;
                if (copy.First?.Field.IsValid == false || copy.Second?.Field.IsValid == false)
                    throw new InvalidDataException($"{label}参数超出支持范围。");
                string tuple = copy.Format(false);
                if (choice.Value == original) return tuple;
                return Marker + Convert.ToHexString(Utf8.GetBytes(raw)) + "]]"
                    + (origin == null ? "(" + tuple + ")" : tuple);
            };
        }
    }
}
