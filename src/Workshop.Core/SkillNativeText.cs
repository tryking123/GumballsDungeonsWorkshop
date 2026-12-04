using System.Globalization;
using System.Text.RegularExpressions;

namespace Workshop.Core;

public sealed partial class SkillText
{
    private static readonly Regex PropToken = new(@"⟦prop(?:[1-8]?-v)?⟧");

    /// <summary>无独立文案时从当前槽生成展示文本。没有换算规则的数值保留配置单位。</summary>
    private IEnumerable<(string Text, string Note)> EffectParts()
    {
        bool first = true;
        foreach (var (choice, amount) in slots.Values)
        {
            if (!amount.Visible || choice.Value == "不新增" || amount.Target?.Invoke() is not { } target) continue;
            if (!first) yield return ("，", "");
            first = false;

            string name = target.Name.Length == 0 ? target.Unit : target.Name;
            string? suffix = null;
            if (name.Contains('V'))
            {
                // 词条中的 V 是数值位置，原始参数尚未确认比例时不能直接拼上百分号。
                if (target.Divisor == null) name = name.Replace("V%", "一定比例").Replace("V", "一定数值");
                else
                {
                    int at = name.IndexOf('V');
                    suffix = name[(at + 1)..];
                    name = name[..at];
                }
            }
            string note = $"效果 {amount.NumericSlot} · {SlotKey(amount.NumericSlot)} = {amount.Value}（{target.Unit}）";
            string text;
            if (!amount.IsValid || !int.TryParse(amount.Value, out int number))
            {
                text = "〔待填写〕";
                note = $"请填写有效数值（{amount.Hint}）。";
            }
            else
            {
                text = (number / (decimal)(target.Divisor ?? 1)).ToString("0.##", CultureInfo.InvariantCulture);
                if (target.Divisor == 10 || target.Unit == "百分点")
                {
                    if (suffix?.StartsWith('%') == true) suffix = suffix[1..];
                    text += "%";
                    if (target.Divisor == 10) note += $"，按千分比换算为 {text}";
                }
                if (suffix == null && number > 0 && (name is "魔法抗性" or "物理抗性" || target.Unit is "增量" or "永久增量"))
                    text = "+" + text;
                if (target.Code == "499") { text = "≈" + text; note += "（预估）"; }
                if (target.Divisor == null) note += "，显示配置值，实际效果由游戏计算";
            }
            if (suffix == null)
            {
                if (target.Divisor == null && !name.EndsWith("参数", StringComparison.Ordinal)) name += "（配置值）";
                if (target.Unit == "间隔轮数") name += " · 间隔";
                yield return (name + " ", "");
                suffix = target.Unit switch { "间隔轮数" or "轮数" => " 轮", "件数" => " 件", "张数" => " 张", _ => "" };
            }
            else yield return (name, "");
            yield return (text, note);
            yield return (suffix, "");
        }
    }

    private string WithAliases(string text)
    {
        int index = 0;
        return PropToken.Replace(text, m => bindings.ElementAtOrDefault(index++) is { } binding
            ? $"⟦{SlotKey(binding.Slot)}⟧" : m.Value);
    }

    private (string Text, string Note) NativeProp(int position)
    {
        if (bindings.ElementAtOrDefault(position) is not { } binding)
        {
            var first = slots.GetValueOrDefault("=效果1").Amount;
            var target = first?.Target?.Invoke();
            if (target?.Code == "697")
                return ("〔按等级计算〕", $"套装强化等级为 {first!.Value}，实际加成由游戏公式决定。");
            if (position == 1 && target?.Code == "9549" && target.Topic is { } topic &&
                topic.StartsWith("mp+", StringComparison.Ordinal))
                return (topic[3..], "由效果 1 的魔法恢复目标指定。");
            return Dynamic("prop");
        }
        int index = binding.Slot;
        string key = SlotKey(index);
        if (!slots.TryGetValue($"=效果{index}", out var slot) || slot.Amount.Target?.Invoke()?.Code != binding.EffectCode)
            return ("〔效果已变更〕", $"效果 {index} 已变更，原描述的单位可能不再适用。可改写描述并用 {{{key}}} 引用输入值。");
        if (!slot.Amount.IsValid || !int.TryParse(slot.Amount.Value, out int value))
            return ("〔待填写〕", $"请在效果 {index} 的 {key} 栏输入有效数值。");
        string display = ((decimal)value / binding.Divisor).ToString("0.##", CultureInfo.InvariantCulture);
        string note = $"效果 {index} · {key} = {value}";
        if (binding.Divisor == 10) note += $"，按千分比换算为 {display}%";
        if (binding.Estimate) note += "（预估，游戏内未验证）";
        return ((binding.Estimate ? "≈" : "") + display, note + "。保存时保留游戏动态标记。");
    }

    private (string Text, string Note) NativeName(string name, int index)
    {
        var target = slots.GetValueOrDefault($"=效果{index}").Amount?.Target?.Invoke();
        if (name == "rate" && target?.Code is "97" or "486" or "498" && int.TryParse(target.ExtraValue, out int n))
            return ((n / 10m).ToString("0.#", CultureInfo.InvariantCulture), $"效果 {index} · 附加比例 {n}，按千分比换算。");
        string? label = name switch
        {
            "amount" when target?.Code is "094" or "154" => target.ExtraValue,
            "amount" => target?.Tier,
            "suit" => target?.Suit,
            "item" => target?.Item,
            "skill" when target?.Code is "6" or "534" => target.Topic,
            "property" when target?.Code == "9553" => target.Topic,
            "equip" when target?.Code == "690" => target.Topic,
            "attrib" when target?.Code is "533" or "9" => target.Topic,
            _ => null
        };
        return label == null ? Dynamic(name) : (label, $"效果 {index} · {name}，由游戏读取当前目标。");
    }

    private static (string Text, string Note) Dynamic(string name)
    {
        string label = name switch
        {
            "damage" or "area_damage" or "extra_damage" => "伤害",
            "round" or "roundBoss" or "boss_round" => "轮数",
            "rate" => "概率", "cure" => "治疗量", "mp" => "魔法值",
            "attrib" => "属性", "skill" => "技能", "talent" => "天赋加成",
            "suit" => "套装", "equip" => "装备", "item" or "property" => "物品",
            "num" or "count" or "amount" => "数量", "status" => "状态",
            _ => "游戏计算"
        };
        return ($"〔{label}〕", $"原生参数 {name} 由游戏计算，未确认能从本行直接取值。可保留标记或用“引用效果”指定来源。");
    }
}
