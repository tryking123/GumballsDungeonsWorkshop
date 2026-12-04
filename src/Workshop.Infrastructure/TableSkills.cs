using System.Text.RegularExpressions;
using Workshop.Core;
using static Workshop.Infrastructure.TableDigits;

namespace Workshop.Infrastructure;

public static partial class GameTables
{
    private static readonly Regex Slot = new("""(\["gccio[0-9]"\]=")([^"]*)""" + "\"");
    // 严格限定参数形状，带范围、脚本或条件表达式的效果仍参与固定内容摘要。
    private static readonly Regex Editable = new(
        @"\Acbdc:(?:(?:51|540|547|697|456|9067|412|62)\n[0-9]{1,6}" +
        @"|533\n(?:gppgwe|ygtsw|ygm,zc|ygm,yc|vfufrjf|vdvtf|gwwkbgwo)" +
        @"|532\n(?:zc|yc|jfgbwz,cdsrp))\n[0-9]{1,6}\n-9\n?\{\z");
    private const string None = "不新增";
    // 无尽藤蔓枝条的道具表引用此技能，第二槽为前进层数。其他脚本保持原样。
    private const string Vine = "99546";
    private static readonly Regex Floors = new(@"\Arfmp,uiddb:([0-9]{1,2})\n9\{\z");

    private sealed record Effect(string Code, string Target, string Name, string Unit, int Max)
    {
        public string Choice => $"{Name}  ·  {Unit} 1–{Max}  ·  原码 {Code}";
        public string Family => Code is "540" or "547" or "412" ? "道具" : Code;
    }

    private static bool CanAdd(string row) =>
        row.Contains("\n[\"pocf\"]=0\n") || row.Contains("\n[\"pocf\"]=6\n");

    private static string EndSpacing(string value) => value.EndsWith("\n{", StringComparison.Ordinal) ? "\n" : "";

    internal static string[] SkillRows(string text)
    {
        var rows = text.Split(SkillPrefix);
        if (rows.Length != 7081) throw new InvalidDataException("技能表记录数不匹配。");
        string skeleton = string.Join(SkillPrefix, rows.Select(row =>
        {
            bool add = CanAdd(row);
            return Slot.Replace(row, m =>
            {
                string value = m.Groups[2].Value;
                if (row.StartsWith(Vine + "\n", StringComparison.Ordinal) && Floors.IsMatch(value))
                    return m.Groups[1].Value + "rfmp,uiddb:5\n9{\"";
                return (add && value.Length == 0) || Editable.IsMatch(value)
                    ? m.Groups[1].Value + "\0" + EndSpacing(value) + "\"" : m.Value;
            });
        }));
        Check("技能", Utf8.GetBytes(skeleton), "ac53c08b91d54a8499a479f902f313a67529a8fbd207812bfc57fc6c9a949faa");
        return rows;
    }

    private static List<Effect> Effects(string[] rows, Dictionary<(string, string), string> words)
    {
        // 无尽藤蔓枝条、蜂巢和火把均有对应的迷宫道具配置。
        var items = new HashSet<string> { Encode("15594"), Encode("7288"), Encode("7000") };
        var suits = new HashSet<string>();
        foreach (var row in rows.Skip(1))
            foreach (Match match in Slot.Matches(row))
            {
                string value = match.Groups[2].Value;
                if (!Editable.IsMatch(value)) continue;
                var parts = value[5..].Split('\n');
                if (parts[0] is "540" or "547" or "412") items.Add(parts[1]);
                if (parts[0] == "697") suits.Add(parts[1]);
            }

        var effects = new List<Effect>();
        for (int tier = 1; tier <= 6; tier++)
            effects.Add(new("51", Encode(tier.ToString()), $"初始随机宝物 · {tier} 阶", "件数", 20));
        effects.Add(new("9067", "9", "套装减件（参考写法，未验证）", "第二参数", 5));
        effects.Add(new("456", "9", "每层侦测敌人位置", "敌人数", 30));
        effects.Add(new("62", "9", "斯巴达战吼 · 技能及能量加成", "千分比", 9999));
        foreach (string stat in new[] { "gppgwe", "ygtsw", "ygm,zc", "ygm,yc", "vfufrjf", "vdvtf", "gwwkbgwo" })
            effects.Add(new("533", stat, Attribute(stat) + "提升", "增加值", 9999));
        foreach (string stat in new[] { "zc", "yc", "jfgbwz,cdsrp" })
            effects.Add(new("532", stat, (stat == "jfgbwz,cdsrp" ? "每层获得" : "每层恢复") + Attribute(stat), "增加值", 9999));
        foreach (string suit in suits.OrderBy(Number))
            effects.Add(new("697", suit, "强化 " + Title(words, "jksp", suit), "天赋等级", 6));
        foreach (string item in items.OrderBy(Number))
        {
            string title = Title(words, "spfy", item);
            effects.Add(new("547", item, "进入迷宫携带 " + title, "件数", 99));
            effects.Add(new("540", item, "出战携带 " + title, "件数", 99));
            effects.Add(new("412", item, "逐层获得 " + title, "千分量", 9999));
        }
        return effects;
    }

    private static EditTable Skills(string root, string[] rows, Dictionary<(string, string), string> words)
    {
        Check("效果定义", Dependency(root, "prop"), "f2f56340161ac128d8eadf03710407422d84d137ab2ca9571cbcf0f8a6d1a618");
        var effects = Effects(rows, words);
        var byTarget = effects.ToDictionary(e => (e.Code, e.Target));
        var byName = effects.ToDictionary(e => e.Choice);
        var choices = effects.GroupBy(e => e.Family)
            .ToDictionary(g => g.Key, g => g.Select(e => e.Choice).ToArray());
        string[] additions = [None, .. byName.Keys];
        var entries = new List<EditEntry>();
        var groups = LevelGroups(rows);
        var edits = new Dictionary<int, List<SlotEdit>>();
        EditField? vine = null;
        int vineRow = 0;
        for (int i = 1; i < rows.Length; i++)
        {
            string row = rows[i];
            var fields = new List<EditField>();
            var slots = new List<SlotEdit>();
            var locked = new List<string>();
            bool blank = false;
            int index = 0;
            foreach (Match match in Slot.Matches(row))
            {
                index++;
                string value = match.Groups[2].Value;
                if (Id(row) == Vine && Floors.Match(value) is { Success: true } jump)
                {
                    vineRow = i;
                    vine = new EditField("使用后前进层数", Decode(jump.Groups[1].Value), min: 1, max: 29);
                    if (!vine.IsValid) throw new InvalidDataException("无尽藤蔓枝条层数超出范围。");
                    fields.Add(vine);
                    continue;
                }
                string label = $"效果 {index}";
                EditField choice, amount;
                if (value.Length == 0)
                {
                    if (blank) continue;
                    blank = true;
                    if (!CanAdd(row)) continue;
                    choice = new("新增" + label, None, additions);
                    amount = new("新增数值（单位见选项）", "1", min: 1, max: 9999);
                }
                else
                {
                    if (blank) throw new InvalidDataException("技能效果槽不连续。");
                    if (!Editable.IsMatch(value))
                    {
                        locked.Add($"{index} · " + DescribeLocked(words, value));
                        continue;
                    }
                    var parts = value[5..].Split('\n');
                    if (!byTarget.TryGetValue((parts[0], parts[1]), out var effect))
                        throw new InvalidDataException("技能效果参数不在支持范围内。");
                    choice = new(label, effect.Choice, choices[effect.Family]);
                    amount = new($"{label} · 数值（单位见选项）", Decode(parts[2]),
                        min: 1, max: effect.Family == "道具" ? 9999 : effect.Max);
                    if (!amount.IsValid || Number(parts[2]) > effect.Max)
                        throw new InvalidDataException("技能效果数值超出支持范围。");
                }
                amount.SetLimitFrom(choice, name => byName.TryGetValue(name, out var selected) ? selected.Max : 1);
                fields.Add(choice);
                fields.Add(amount);
                slots.Add(new(match.Groups[2].Index, value, choice, amount));
            }
            var kind = Scalar(row, "pocf") switch { "6" => "天赋", "0" => "专属技能", _ => "其他技能" };
            string title = $"{Title(words, "jesii", Id(row))}  ·  {Number(Scalar(row, "ifafi"))} 级";
            string description = kind + "。修改只作用于本行，影响所有使用该编号的角色。";
            if (Id(row) == Vine) description += "道具 15594 的前进层数。特殊层可能无效，跳层可能错过地图事件。";
            else if (fields.Count == 0) description += "此行没有可编辑的效果。";
            else
            {
                description += "逐层获得按千分量填写，1000 为每层 1 件，300 约每 3 层 1 件。战吼填写 600 表示 60%。";
                if (CanAdd(row)) description += blank ? "写入后可继续添加下一项。" : "效果槽已满。";
                description += "技能搭配、套装减件及超出原表的取值未经游戏验证。";
            }
            if (locked.Count > 0) description += "\n只读效果  " + string.Join("  /  ", locked);
            entries.Add(new(title, description, fields) { LevelGroup = groups.GetValueOrDefault(Id(row)) });
            if (slots.Count > 0) edits.Add(i, slots);
        }
        return new(entries, () =>
        {
            var output = (string[])rows.Clone();
            if (vine?.Changed == true)
                output[vineRow] = output[vineRow].Replace("rfmp,uiddb:" + Encode(vine.Original) + "\n",
                    "rfmp,uiddb:" + Encode(vine.Value) + "\n", StringComparison.Ordinal);
            foreach (var (i, slots) in edits)
                // 从右向左替换，原始位置不受长度变化影响。
                for (int j = slots.Count - 1; j >= 0; j--)
                {
                    var slot = slots[j];
                    if (!slot.Choice.Changed && !slot.Amount.Changed) continue;
                    if (!byName.TryGetValue(slot.Choice.Value, out var effect))
                        throw new InvalidDataException($"{entries[i - 1].Title} 请先选择新增效果。");
                    if (int.Parse(slot.Amount.Value) > effect.Max)
                        throw new InvalidDataException($"{effect.Name} 的{effect.Unit}必须为 1 至 {effect.Max}。");
                    string number = Encode(slot.Amount.Value);
                    string args = effect.Target + "\n" + number;
                    string next = $"cbdc:{effect.Code}\n{args}\n-9" + EndSpacing(slot.Original) + "{";
                    output[i] = output[i].Remove(slot.Start, slot.Original.Length).Insert(slot.Start, next);
                }
            return Utf8.GetBytes(string.Join(SkillPrefix, output));
        });
    }

    private sealed record SlotEdit(int Start, string Original, EditField Choice, EditField Amount);

    private static Dictionary<string, string> LevelGroups(string[] rows)
    {
        var levels = rows.Skip(1).Where(CanAdd).ToDictionary(Id);
        var groups = new Dictionary<string, string>();
        foreach (var (id, row) in levels.Where(p => Scalar(p.Value, "ifafi") == "9"))
        {
            string type = Scalar(row, "pocf");
            int count = type == "6" ? 6 : 5;
            var chain = new List<string>();
            string next = id;
            while (chain.Count < count && levels.TryGetValue(next, out var current)
                && Scalar(current, "pocf") == type && Number(Scalar(current, "ifafi")) == chain.Count + 1)
            {
                chain.Add(next);
                next = Scalar(current, "rfmp");
            }
            if (chain.Count == count && next == "-9")
                foreach (string member in chain) groups.Add(member, id);
        }
        return groups;
    }

    private static string DescribeLocked(Dictionary<(string, string), string> words, string value)
    {
        if (!value.StartsWith("cbdc:", StringComparison.Ordinal)) return "脚本或复合效果";
        string code = value[5..].Split('\n')[0];
        string template = words.GetValueOrDefault(("cbdc", code), "复杂参数").Replace("【不显示】", "");
        template = Regex.Replace(template, @"\([^)]*\)|\[[^\]]*\]", "…");
        return $"{template}（原码 {code}）";
    }
}
