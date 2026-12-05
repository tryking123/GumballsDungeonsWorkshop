using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Workshop.Core;
using static Workshop.Infrastructure.TableDigits;

namespace Workshop.Infrastructure;

/// <summary>读取迷宫怪物的两种包裹和道具掉落。掉落条件、概率与脚本不参与写回。</summary>
internal sealed class MonsterDrops
{
    private static readonly Regex Tuple = new(@"\(([0-9]+)\n([0-9]{1,6}|1f2|""jfgbwz,cdsrp"")\n([0-9]{1,4}|9f2)\n\)");
    private readonly Dictionary<string, string> names = new();
    private readonly Dictionary<string, string> ids;
    private readonly Dictionary<string, ItemOption> options = [];
    private readonly Dictionary<string, string> hints = [];
    private readonly Dictionary<(string Id, bool Direct), string[]> missingChoices = [];
    private readonly string[] packageChoices;
    private readonly string[] dropChoices;

    public MonsterDrops(string root, string[] rows)
    {
        if (rows.Length != 4127) throw new InvalidDataException("怪物表条目数量不符。");
        // 独立校验物品编号和类别。修改售价或替换最后一条掉落引用均不影响选项。
        var (data, mounted) = CreationSession.ReadItemChoices(root, GameTables.Dependency(root, "item"));
        if (data.Length > 3_100_000) throw new InvalidDataException("物品表过大。");
        var items = Regex.Matches(Encoding.UTF8.GetString(data), """\(\["wigjj,sv"\]=([0-9f]+)\n\["pocf"\]=([0-9]+)\n""");
        string index = string.Concat(items.Select(m => $"{m.Groups[1].Value}|{m.Groups[2].Value}\n"));
        if (Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(index))) !=
            "e586c9d34c48fc0af679930b85503c869940f8b2362ca456b1f9dba65c0d323c")
            throw new InvalidDataException("怪物掉落引用的物品编号或类别不匹配。");
        var words = Regex.Matches(Localization(root), """\["spfy,([0-9]+),9"\]="([^"]*)""")
            .ToDictionary(m => m.Groups[1].Value, m => Decode(m.Groups[2].Value));
        var direct = new List<string>();
        foreach (Match item in items)
        {
            string type = Decode(item.Groups[2].Value);
            if (type is not ("3" or "8" or "9" or "10")) continue;
            string id = Expand(item.Groups[1].Value);
            string name = words[id];
            if (name is "个" or "副" or "颗" || name.Contains("不显示")) continue;
            int number = int.Parse(Decode(id));
            Add(id, number, name, mounted.GetValueOrDefault(number), type == "8");
        }
        foreach (var (number, content) in mounted.OrderBy(p => p.Key))
        {
            string id = Encode(number.ToString(CultureInfo.InvariantCulture));
            if (Creation.IsCustomItemId(number)) Add(id, number, "", content, true);
        }
        ids = names.ToDictionary(p => p.Value, p => p.Key);
        packageChoices = names.Values.ToArray();
        dropChoices = direct.ToArray();

        void Add(string id, int number, string original, Creation? content, bool directDrop)
        {
            string name = content == null ? original : content.Name;
            string title = $"{name} · {number}";
            names.Add(id, title);
            options.Add(title, new(number, Work: content));
            if (content != null) hints.Add(title, content.Display(1) + "\n" + content.EffectsAt(1));
            if (directDrop) direct.Add(title);
        }
    }

    private static string Expand(string value) => value.Replace("f2", "333").Replace("f4", "3333");

    public string Read(string row, List<MonsterToken> tokens)
    {
        int count = tokens.Count;
        Add("rdbygi", "普通包", 20);
        Add("xfppfb", "优质包", 30);
        Add("cbdcfbpo,vbdcfv", "道具掉落", 5, direct: true);
        return count == tokens.Count ? "没有可编辑的掉落项。" :
            "包内序号对应候选项。包裹可能与偷窃有关，道具掉落可能要求特定击杀方式。击败怪物不保证获得这些物品。触发条件和概率保持原样，跨地图物品可能无法使用。";

        void Add(string key, string label, int limit, bool direct = false)
        {
            string prefix = $"[\"{key}\"]=";
            int start = row.IndexOf(prefix, StringComparison.Ordinal);
            if (start < 0) return;
            start += prefix.Length;
            int end = row.IndexOf('[', start);
            if (end < 0) throw new InvalidDataException("怪物掉落字段不完整。");
            int slot = 0;
            for (var m = Tuple.Match(row, start, end - start); m.Success; m = m.NextMatch())
            {
                string title = direct ? label : $"{label} {++slot}";
                var target = m.Groups[2];
                var amount = m.Groups[3];
                string code = m.Groups[1].Value;
                if (code == "5" && !direct && target.Value == "\"jfgbwz,cdsrp\"")
                    Number(amount, title + " · 探索点", 1000);
                else if (code == "9")
                {
                    string id = Expand(target.Value);
                    string[] choices = direct ? dropChoices : packageChoices;
                    if (!names.TryGetValue(id, out var name))
                    {
                        if (!int.TryParse(Decode(id), CultureInfo.InvariantCulture, out int number) ||
                            !Creation.IsCustomItemId(number)) continue;
                        name = $"未安装的自定义物品 · {number}";
                        if (!missingChoices.TryGetValue((id, direct), out var fallback))
                        {
                            missingChoices.Add((id, direct), fallback = [name, .. choices]);
                            options.TryAdd(name, new(number));
                            ids.TryAdd(name, id);
                            hints.TryAdd(name, "此编号的自定义物品当前未安装。可替换为现有选项。");
                        }
                        choices = fallback;
                    }
                    var choice = new EditField(title + " · 道具", name, choices)
                    {
                        ItemOptions = options,
                        OptionHints = hints
                    };
                    if (direct && !choice.IsValid) throw new InvalidDataException("道具掉落类型不符。");
                    tokens.Add(new(target.Index, target.Length, choice, value => ids[value]));
                    Number(amount, title + " · 数量", limit);
                }
            }
        }

        void Number(Group group, string label, int max)
        {
            var field = new EditField(label, Decode(Expand(group.Value)), min: 1, max: max);
            if (!field.IsValid) throw new InvalidDataException($"{label}超出支持范围。");
            tokens.Add(new(group.Index, group.Length, field, Encode));
        }
    }
}
