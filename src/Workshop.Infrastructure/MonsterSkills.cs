using System.Text;
using System.Text.RegularExpressions;
using Workshop.Core;
using static Workshop.Infrastructure.TableDigits;

namespace Workshop.Infrastructure;

/// <summary>怪物仅引用技能，不改写共享的技能定义。以怪物表中现存的怪物技能为候选。</summary>
internal sealed class MonsterSkills
{
    private const string Empty = "无";
    private const int Limit = 7;
    private static readonly Regex List = new("""\["jesiij"\]=\(((?:(?:[0-9]{1,6}|[25]f2)\n){0,7})\)""");
    private readonly Dictionary<string, string> names = [];
    private readonly Dictionary<string, string> hints = new() { [Empty] = "移除该槽位的技能，后续技能依次前移。" };
    private readonly Dictionary<string, string> ids;
    private readonly string[] choices;

    public MonsterSkills(string root, IEnumerable<string> monsters, Dictionary<(string, string), string> words, string localization)
    {
        var data = GameTables.Dependency(root, "skill");
        if (CreationTable.HasMounts(data)) data = new CreationTable(root, "skill", data).Source;
        string text = new UTF8Encoding(false, true).GetString(data);
        if (text.Contains('\0')) throw new InvalidDataException("技能表格式不匹配。");
        var skills = GameTables.SkillRows(text).Skip(1).ToDictionary(row => row[..row.IndexOf('\n')]);
        var descriptions = new MonsterSkillHints(root, monsters, words, localization);
        foreach (string id in monsters.SelectMany(row => Values(Slots(row))).Distinct())
        {
            string key = id.Replace("f2", "333");
            // 30399 是原表三个怪物使用的例外。其余技能均为同一类型。
            if (!skills.TryGetValue(id, out string? skill) ||
                !skill.Contains("\n[\"pocf\"]=1\n") && Decode(id) != "30399" ||
                !words.TryGetValue(("jesii", key), out string? name))
                throw new InvalidDataException("怪物技能编号或类型无效。");
            names.Add(id, $"{name} · {Decode(key)}");
            hints.Add(names[id], descriptions.Read(id, skill));
        }
        ids = names.ToDictionary(p => p.Value, p => p.Key);
        choices = [Empty, .. ids.Keys.Order(StringComparer.Ordinal)];
    }

    private static Group Slots(string row)
    {
        var match = List.Match(row);
        if (!match.Success) throw new InvalidDataException("怪物技能列表无效。");
        return match.Groups[1];
    }

    private static string[] Values(Group slots) => slots.Value.Split('\n', StringSplitOptions.RemoveEmptyEntries);

    public string Read(string row, List<MonsterToken> tokens)
    {
        var slots = Slots(row);
        var values = Values(slots);
        if (values.Distinct().Count() != values.Length) throw new InvalidDataException("怪物技能重复。");
        var fields = values.Select((id, i) => new EditField($"技能 {i + 1}", names[id], choices) { OptionHints = hints }).ToList();
        if (fields.Count < Limit) fields.Add(new("新增技能", Empty, choices) { OptionHints = hints });
        tokens.Add(new(slots.Index, slots.Length, fields[0], _ => Render()) { Fields = fields });
        return "技能选“无”可移除，后续技能依次前移。每次可追加一项，最多 7 项。" +
            "选项限当前怪物使用的技能，移除最后一处引用后需靠备份找回。技能可能依赖原怪物的脚本或形态。";

        string Render()
        {
            var selected = fields.Where(f => f.Value != Empty).Select(f => ids[f.Value]).ToArray();
            if (selected.Distinct().Count() != selected.Length)
                throw new InvalidDataException("同一怪物不能重复选择相同技能。");
            return string.Concat(selected.Select(id => id + "\n"));
        }
    }
}
