using System.Text;
using System.Text.RegularExpressions;

namespace Workshop.Infrastructure;

/// <summary>按技能编号查找怪物图鉴和技能说明。无专属文案时，逐项读取本行的效果及参数。</summary>
internal sealed class MonsterSkillHints
{
    private static readonly Regex Reference = new(
        """\(\["jesii,sv"\]=([0-9]+)\n\["rgyf"\]="[^"]*"\n\["vfjw"\]="([^"]+)""");
    private static readonly Regex Effect = new("""\["gccio[0-9]"\]="([^"]+)""");
    private readonly Dictionary<(string, string), string> names;
    private readonly Dictionary<string, string> descriptions;
    private readonly Dictionary<string, string> properties;
    private readonly Dictionary<string, string> direct = [];

    internal MonsterSkillHints(string root, IEnumerable<string> monsters,
        Dictionary<(string, string), string> names, string localization)
    {
        this.names = names;
        descriptions = GameTables.SkillDescriptions(root);
        properties = Regex.Matches(localization, """\["cbdc,([0-9]+),9"\]="([^"]*)""")
            .ToDictionary(m => TableDigits.Decode(m.Groups[1].Value), m => m.Groups[2].Value);

        // 技能的说明可能在另一只怪物的图鉴里，例如蘑菇死亡后附加给首领的状态。
        string path = Path.Combine(root, "src", "game", "loc", "monster_loc_zh.luac");
        if (new FileInfo(path).Length != 168723) throw new InvalidDataException("怪物中文词条大小不匹配。");
        byte[] data = File.ReadAllBytes(path);
        GameTables.Check("怪物中文词条", data, "bac986b71d15a805c1ee063c9c945d2b5479d21df158eaac8b3a9a5ad588a7c9");
        var lore = Regex.Matches(Encoding.UTF8.GetString(data), """\["(vfjw,[^"]+)"\]="([^"]+)""")
            .ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value);
        foreach (string monster in monsters)
            foreach (Match link in Reference.Matches(monster))
                if (lore.TryGetValue(link.Groups[2].Value, out string? text))
                    direct.TryAdd(link.Groups[1].Value, text);
    }

    internal string Read(string id, string row)
    {
        var lines = new List<string>();
        string key = Regex.Match(row, """\["vfjw"\]="([^"]*)""").Groups[1].Value;
        string? text = direct.GetValueOrDefault(id) ?? descriptions.GetValueOrDefault(key);
        if (text != null) lines.Add(Plain(text));
        var slots = Effect.Matches(row);
        foreach (Match slot in slots)
        {
            string value = SkillTextCodec.Decode(slot.Groups[1].Value);
            if (!value.StartsWith("prop(", StringComparison.Ordinal) || !value.EndsWith(')'))
            {
                lines.Add("脚本效果 " + value);
                continue;
            }
            var args = value[5..^1].TrimEnd(',').Split(',');
            lines.Add(Describe(args, text != null && slots.Count == 1));
        }
        return lines.Count == 0 ? "本地配置未提供此技能的说明或效果参数。" : string.Join("\n", lines);
    }

    private string Describe(string[] args, bool hasDescription)
    {
        // 抗性、反伤和道具减伤均可与同版本图鉴的明确百分比对照。其他参数保留原单位。
        if (args is [var id, var target, var amount, "-1"] && int.TryParse(amount, out int n))
        {
            string percent = (n / 10m).ToString("0.#") + "%";
            switch (id)
            {
                case "207" when target is "attack" or "magic":
                    return (target == "attack" ? "物理" : "魔法") + "抗性 " + (n >= 0 ? "+" : "") + percent;
                case "508" when target == "1":
                    return $"受创时，反射 {percent} 敌人伤害";
                case "855" when target == "1":
                    return $"所受道具伤害降低 {percent}";
                case "524" or "744" or "893" when int.TryParse(target, out int turns) && turns > 0
                    && names.TryGetValue(("jesii", TableDigits.Encode(amount)), out string? name):
                    return $"每 {turns} 轮发动 {name} · {amount}" + (id == "744" ? "（无法被消除）" : "");
            }
        }
        string label = !hasDescription && properties.TryGetValue(args[0], out string? raw)
            ? Plain(raw) : $"效果 {args[0]}";
        return $"{label}（配置参数 {string.Join(" / ", args.Skip(1))}）";
    }

    private static string Plain(string raw)
    {
        string text = SkillTextCodec.Decode(raw).Replace("[blue]", "").Replace("[-]", "").Replace("【不显示】", "");
        return Regex.Replace(text, "⟦[^⟧]+⟧", "〈动态值〉");
    }
}
