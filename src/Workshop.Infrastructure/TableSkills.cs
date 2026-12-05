using System.Globalization;
using System.Text.RegularExpressions;
using Workshop.Core;
using static Workshop.Infrastructure.TableDigits;

namespace Workshop.Infrastructure;

public static partial class GameTables
{
    private static readonly Regex Slot = new("""(\["gccio[0-9]"\]=")([^"]*)"(?:--\[\[WSE1:((?:[0-9A-F]{2}){1,64})\]\])?""");
    // 严格限定可自由输入数值的参数形状。
    private static readonly Regex Editable = new(
        @"\Acbdc:(?:(?:51|540|547|697|456|9067|412|62|499)\n[0-9]{1,6}" +
        @"|533\n(?:gppgwe|ygtsw|ygm,zc|ygm,yc|vfufrjf|vdvtf|gwwkbgwo)" +
        @"|532\n(?:zc|yc|jfgbwz,cdsrp))\n[0-9]{1,6}\n-9\n?\{\z");
    private const string None = "不新增";
    // 无尽藤蔓枝条的道具表引用此技能，第二槽为前进层数。其他脚本保持原样。
    private const string Vine = "99546";
    private static readonly Regex Floors = new(@"\Arfmp,uiddb:([0-9]{1,2})\n9\{\z");

    private sealed record Effect(string Code, string Target, string Name, string Unit, int Max, bool Missing = false)
    {
        public string Choice => $"{Name}  ·  {Unit} 1–{Max}  ·  原码 {Code}";
        public bool IsItem => Code is "540" or "547" or "412";
        public string Family => IsItem ? "道具" : Code;
        public string Hint => Name + "\n" + (Code switch
        {
            _ when Missing => "此编号的自定义物品当前未安装。可替换为现有选项。",
            "499" => "每层有概率遇到村民或宝箱。原版 1 至 5 级参数依次为 80、120、160、200、240，实际概率未实测。",
            "412" => "输入千分量。1000 表示每层 1 件，300 约每 3 层 1 件。",
            "62" => "输入千分比。例如 600 表示 60%。",
            "697" => "输入套装强化等级。原版与当前天赋等级一致。",
            "9067" => "本版本无原表样例，实际减免数量未验证。",
            _ => $"可设置{Unit}，范围为 1 至 {Max}。"
        });
    }

    private static bool CanAdd(string row) =>
        row.Contains("\n[\"pocf\"]=0\n") || row.Contains("\n[\"pocf\"]=6\n");

    private static string EndSpacing(string value) => value.EndsWith("\n{", StringComparison.Ordinal) ? "\n" : "";

    private static string[] EffectRows(string text)
    {
        var rows = text.Split(SkillPrefix);
        if (rows.Length != 7081) throw new InvalidDataException("技能表记录数不匹配。");
        var variants = new List<(string Old, string Current)>();
        string skeleton = string.Join(SkillPrefix, rows.Select(row =>
        {
            bool add = CanAdd(row);
            return Slot.Replace(row, m =>
            {
                string value = m.Groups[2].Value;
                if (m.Groups[3].Success)
                {
                    string prior = NativeValue(m);
                    if (!add || prior.IndexOfAny(['"', '\0']) >= 0 || Editable.IsMatch(prior)
                        || value == prior || EndSpacing(value) != EndSpacing(prior))
                        throw new InvalidDataException("原有效果记录不匹配。");
                    if (!Editable.IsMatch(value)) variants.Add((prior, value));
                    return m.Groups[1].Value + prior + "\"";
                }
                if (row.StartsWith(Vine + "\n", StringComparison.Ordinal) && Floors.IsMatch(value))
                    return m.Groups[1].Value + "rfmp,uiddb:5\n9{\"";
                if ((add && value.Length == 0) || Editable.IsMatch(value))
                    return m.Groups[1].Value + "\0" + EndSpacing(value) + "\"";
                return add ? m.Value : MaskOtherSlot(m);
            });
        }));
        Check("技能", Utf8.GetBytes(skeleton), "a37a947038b374d66ac340c70bf6c7ac46105432397bac2254edb9988e6ec4b9");
        if (variants.Any(v => !Regex.IsMatch(v.Current, @"\Acbdc:[0-9]+\n[^\n]+\n[0-9]{1,6}\n")
            || NativeKey(v.Old) != NativeKey(v.Current)))
            throw new InvalidDataException("特殊效果的数值或目标不在支持范围内。");
        return rows;
    }

    // 特殊效果被替换时，把原槽写入紧邻它的 Lua 注释。复读时连原槽一起校验固定摘要。
    private static string NativeValue(Match slot) => slot.Groups[3].Success
        ? Utf8.GetString(Convert.FromHexString(slot.Groups[3].Value)) : slot.Groups[2].Value;

    private static string NativeNumber(string value) => value.StartsWith("cbdc:", StringComparison.Ordinal)
        ? Decode(value.Split('\n')[2]) : "无数值";

    private static string NativeKey(string value)
    {
        if (!value.StartsWith("cbdc:", StringComparison.Ordinal)) return value;
        var parts = value.Split('\n');
        if (ExtraParameter(parts[0][5..]) != null && parts[1].Length is > 0 and <= 4
            && parts[1].All(char.IsAsciiDigit)) parts[1] = "";
        parts[2] = "";
        return string.Join('\n', parts);
    }

    private sealed record NativeEffect(string Name, string[] Choices, string[] Numbers,
        int Min, int Max, EffectTarget? Target, string Hint)
    {
        public static string Render(string original, string number, string? extra)
        {
            if (extra == null && number == NativeNumber(original)) return original;
            var parts = original.Split('\n');
            if (extra != null) parts[1] = Encode(extra);
            parts[2] = Encode(number);
            return string.Join('\n', parts);
        }
    }

    // 特殊槽按原码、目标与尾标分组；数值的编辑规则由参数含义决定。
    private static Dictionary<string, NativeEffect> NativeEffects(string[] rows,
        Dictionary<(string, string), string> words, string[] replacements)
    {
        var result = new Dictionary<string, NativeEffect>();
        var groups = rows.Skip(1).Where(CanAdd).SelectMany(row => Slot.Matches(row).Cast<Match>())
            .Select(NativeValue).Where(v => v.Length > 0 && !Editable.IsMatch(v)).Distinct().GroupBy(NativeKey);
        foreach (var group in groups)
        {
            var numbers = group.Select(NativeNumber).OrderBy(n => int.TryParse(n, out int number) ? number : 0).ToArray();
            result.Add(group.Key, CreateNativeEffect(group.First(), numbers, words, replacements));
        }
        return result;
    }

    private static List<Effect> Effects(string[] rows, Dictionary<(string, string), string> words,
        IReadOnlyDictionary<int, Creation> mounted)
    {
        // 无尽藤蔓枝条、蜂巢和火把均有对应的迷宫道具配置。
        var items = new HashSet<string> { Encode("15594"), Encode("7288"), Encode("7000") };
        items.UnionWith(mounted.Keys.Select(id => Encode(id.ToString(CultureInfo.InvariantCulture))));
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
        effects.Add(new("499", "9", "英雄的足迹 · 遇到村民或宝箱", "概率参数", 1000));
        foreach (string stat in new[] { "gppgwe", "ygtsw", "ygm,zc", "ygm,yc", "vfufrjf", "vdvtf", "gwwkbgwo" })
            effects.Add(new("533", stat, Attribute(stat) + "提升", "增加值", 9999));
        foreach (string stat in new[] { "zc", "yc", "jfgbwz,cdsrp" })
            effects.Add(new("532", stat, (stat == "jfgbwz,cdsrp" ? "每层获得" : "每层恢复") + Attribute(stat), "增加值", 9999));
        foreach (string suit in suits.OrderBy(Number))
            effects.Add(new("697", suit, "强化 " + Title(words, "jksp", suit), "天赋等级", 6));
        foreach (string item in items.OrderBy(Number))
        {
            int id = Number(item);
            var work = mounted.GetValueOrDefault(id);
            bool missing = work == null && Creation.IsCustomItemId(id);
            string title = missing ? $"未安装的自定义物品  ·  {id}" :
                work != null ? $"{work.Name}  ·  {id}" : Title(words, "spfy", item);
            effects.Add(new("547", item, "进入迷宫携带 " + title, "件数", 99, missing));
            effects.Add(new("540", item, "出战携带 " + title, "件数", 99, missing));
            effects.Add(new("412", item, "逐层获得 " + title, "千分量", 9999, missing));
        }
        return effects;
    }

    private static EditTable Skills(string root, string[] rows, Dictionary<(string, string), string> words)
    {
        Check("效果定义", Dependency(root, "prop"), "f2f56340161ac128d8eadf03710407422d84d137ab2ca9571cbcf0f8a6d1a618");
        var itemData = Dependency(root, "item");
        var mounted = CreationTable.HasMounts(itemData)
            ? CreationSession.ReadItemChoices(root, itemData).Mounted : new Dictionary<int, Creation>();
        var effects = Effects(rows, words, mounted);
        var byTarget = effects.ToDictionary(e => (e.Code, e.Target));
        var byName = effects.ToDictionary(e => e.Choice);
        var itemOptions = effects.Where(e => e.IsItem).ToDictionary(e => e.Choice,
            e => new ItemOption(Number(e.Target), e.Code, mounted.GetValueOrDefault(Number(e.Target))));
        var targets = effects.ToDictionary(e => e.Choice, e => (e.Code switch
        {
            // 描述参数由编号决定，避免道具改名、挂载或卸载后无法复读已写入的技能文字。
            "540" or "547" or "412" => new EffectTarget(e.Code,
                Item: words.GetValueOrDefault(("spfy", e.Target)) ?? $"物品 #{Number(e.Target)}",
                Divisor: e.Code == "412" ? null : 1),
            "697" => new EffectTarget(e.Code, Suit: words[("jksp", e.Target)], Divisor: 1),
            "51" => new EffectTarget(e.Code, Tier: Decode(e.Target), Divisor: 1),
            "532" or "533" => new EffectTarget(e.Code, Divisor: 1, Topic: Attribute(e.Target)),
            _ => new EffectTarget(e.Code, Divisor: e.Code is "499" or "62" ? 10 : e.Code == "456" ? 1 : null)
        }) with { Name = e.Name, Unit = e.Unit });
        var selectable = effects.Where(e => !e.Missing).ToArray();
        var choices = selectable.GroupBy(e => e.Family)
            .ToDictionary(g => g.Key, g => g.Select(e => e.Choice).ToArray());
        string[] replacements = selectable.Select(e => e.Choice).ToArray();
        string[] additions = [None, .. replacements];
        var nativeEffects = NativeEffects(rows, words, replacements);
        var hints = effects.ToDictionary(e => e.Choice, e => e.Hint);
        foreach (var (name, option) in itemOptions)
            if (option.Work is { } work) hints[name] += $"\n\n{work.Display(1)}\n{work.EffectsAt(1)}";
        foreach (var native in nativeEffects.Values)
            hints[native.Name] = native.Hint;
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
                string prior = NativeValue(match);
                var native = CanAdd(row) ? nativeEffects.GetValueOrDefault(NativeKey(prior)) : null;
                if (value.Length == 0)
                {
                    if (blank) continue;
                    blank = true;
                    if (!CanAdd(row)) continue;
                    choice = new("新增" + label, None, additions) { OptionHints = hints, ItemOptions = itemOptions };
                }
                else
                {
                    if (blank) throw new InvalidDataException("技能效果槽不连续。");
                    if (Editable.IsMatch(value))
                    {
                        var parts = value[5..].Split('\n');
                        if (!byTarget.TryGetValue((parts[0], parts[1]), out var effect))
                            throw new InvalidDataException("技能效果参数不在支持范围内。");
                        string[] options = native?.Choices ?? (CanAdd(row) ? replacements : choices[effect.Family]);
                        if (effect.Missing) options = [effect.Choice, .. options];
                        choice = new(label, effect.Choice, options)
                        {
                            OptionHints = hints,
                            ItemOptions = native != null || CanAdd(row) || effect.IsItem ? itemOptions : null
                        };
                    }
                    else if (native != null)
                        choice = new(label, native.Name, native.Choices) { OptionHints = hints, ItemOptions = itemOptions };
                    else
                    {
                        locked.Add($"{index} · " + DescribeSpecial(words, value));
                        continue;
                    }
                }
                EditField? extra = null;
                if (native?.Target is { } target && ExtraParameter(target.Code) is { } parameter)
                {
                    string active = choice.Value == native.Name ? value : prior;
                    extra = new($"{label} · {parameter.Label}", Decode(active.Split('\n')[1]), min: 1, max: parameter.Max);
                    extra.ShowWhen(choice, name => name == native.Name);
                    if (!extra.IsValid) throw new InvalidDataException("技能的附加参数超出支持范围。");
                }
                amount = new(blank ? "新增数值" : $"{label} · 数值", blank ? "1" : NativeNumber(value), min: 1)
                {
                    NumericSlot = index,
                    SlotChoice = choice,
                    Target = () => choice.Value != native?.Name ? targets.GetValueOrDefault(choice.Value)
                        : extra == null ? native.Target : native.Target! with { ExtraValue = extra.Value }
                };
                if (blank) amount.ShowWhen(choice, name => name != None, resetWhenHidden: true);
                amount.SetLimitFrom(choice, name => byName.TryGetValue(name, out var selected)
                    ? selected.Max : native?.Max ?? 1, name => name == native?.Name ? native.Min : 1);
                if (native is { Max: 0 })
                    amount.SetOptionsFrom(choice, native.Name, native.Numbers, NativeNumber(prior));
                if (!amount.IsValid) throw new InvalidDataException("技能效果数值超出支持范围。");
                fields.Add(choice);
                fields.Add(amount);
                if (extra != null) fields.Add(extra);
                slots.Add(new(match.Groups[2].Index, match.Length - match.Groups[1].Length, prior, native, choice, amount, extra));
            }
            var kind = Scalar(row, "pocf") switch { "6" => "天赋", "0" => "专属技能", _ => "其他技能" };
            string title = $"{Title(words, "jesii", Id(row))}  ·  {Number(Scalar(row, "ifafi"))} 级";
            string description = kind + "。修改只作用于本行，影响所有使用该编号的角色。";
            if (Id(row) == Vine) description += "道具 15594 的前进层数。特殊层可能无效，跳层可能错过地图事件。";
            else if (fields.Count == 0) description += "此行没有可编辑的效果。";
            else
            {
                description += "逐层获得按千分量填写，1000 为每层 1 件，300 约每 3 层 1 件。战吼填写 600 表示 60%。";
                if (slots.Any(s => s.Native is { Max: 0 }))
                    description += "编号、固定标记和未确定用途的参数限原表选项，仍可替换整个效果。";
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
                    if (!slot.Choice.Changed && !slot.Amount.Changed && slot.Extra?.Changed != true) continue;
                    string next;
                    if (!slot.Amount.IsValid)
                        throw new InvalidDataException($"{entries[i - 1].Title} · {slot.Choice.Label} 数值无效（{slot.Amount.Hint}）。");
                    if (slot.Native is { } native && native.Name == slot.Choice.Value)
                        next = NativeEffect.Render(slot.Original, slot.Amount.Value, slot.Extra?.Value);
                    else
                    {
                        if (!byName.TryGetValue(slot.Choice.Value, out var effect))
                            throw new InvalidDataException($"{entries[i - 1].Title} 请先选择新增效果。");
                        string number = Encode(slot.Amount.Value);
                        next = $"cbdc:{effect.Code}\n{effect.Target}\n{number}\n-9" + EndSpacing(slot.Original) + "{";
                    }
                    string note = slot.Native != null && next != slot.Original
                        ? "--[[WSE1:" + Convert.ToHexString(Utf8.GetBytes(slot.Original)) + "]]" : "";
                    output[i] = output[i].Remove(slot.Start, slot.Length).Insert(slot.Start, next + "\"" + note);
                }
            return Utf8.GetBytes(string.Join(SkillPrefix, output));
        });
    }

    private sealed record SlotEdit(int Start, int Length, string Original, NativeEffect? Native, EditField Choice,
        EditField Amount, EditField? Extra);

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

    private static string DescribeSpecial(Dictionary<(string, string), string> words, string value)
    {
        if (!value.StartsWith("cbdc:", StringComparison.Ordinal)) return "脚本或复合效果";
        string code = value[5..].Split('\n')[0];
        string template = words.GetValueOrDefault(("cbdc", code), "复杂参数").Replace("【不显示】", "");
        template = Regex.Replace(template, @"\[[^\]]*\]", "");
        template = Regex.Replace(template, @"\([^)]*\)", "…");
        return $"{template}（原码 {code}）";
    }
}
