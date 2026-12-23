using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Workshop.Core;

namespace Workshop.Infrastructure;

/// <summary>按角色绑定个人作品。用内置规则扩展加载后的技能列表，保留原技能表行及原有角色引用。</summary>
internal static class SkillBindings
{
    public const string Marker = "--[[WSB1:";
    private sealed record Saved(int[] Classes, string Json);
    private static InvalidDataException BadData() => new("角色技能绑定记录损坏或作品不可装备。");

    public static Dictionary<int, Creation> Read(string text, int start)
    {
        if (start < 0 || start >= text.Length || !text.AsSpan(start).StartsWith(Marker, StringComparison.Ordinal))
            throw BadData();
        int offset = start + Marker.Length;
        int end = text.IndexOf("]]", offset, StringComparison.Ordinal);
        if (end <= offset || end - offset > 8_000_000) throw BadData();
        Saved[]? entries;
        try
        {
            entries = JsonSerializer.Deserialize<Saved[]>(Convert.FromHexString(text.AsSpan(offset, end - offset)));
        }
        catch (Exception ex) when (ex is FormatException or JsonException)
        {
            throw new InvalidDataException("无法读取角色技能绑定记录。", ex);
        }
        if (entries is not { Length: >= 1 and <= 160 }) throw BadData();
        var bindings = new Dictionary<int, Creation>();
        var unique = new HashSet<string>(StringComparer.Ordinal);
        foreach (var record in entries)
        {
            if (record is not { Classes.Length: >= 1 and <= 160, Json: not null } ||
                bindings.Count + record.Classes.Length > 160) throw BadData();
            var work = Creation.FromJson(record.Json);
            if (!SkillLibrary.CanEquip(work) || !unique.Add(work.ToJson())) throw BadData();
            foreach (int id in record.Classes)
                if (id is < 1 or > 390 || !bindings.TryAdd(id, work)) throw BadData();
        }
        return bindings;
    }

    public static string Render(Dictionary<int, Creation> bindings, string[] originals, List<(Creation Work, int[] Ids)> rules)
    {
        if (bindings.Count == 0) return "";
        if (originals.Length != 5 || bindings.Count > 160 ||
            bindings.Any(p => p.Key is < 1 or > 390 || !SkillLibrary.CanEquip(p.Value))) throw BadData();
        var records = new List<Saved>();
        var links = new List<string>();
        var rows = new StringBuilder();
        var added = new List<(Creation Work, int[] Ids)>();
        var used = rules.SelectMany(r => r.Ids).ToHashSet();
        // 已有全局挂载时复用其五级链。多个全局挂载内容相同则固定取最小编号。
        var existing = rules.OrderBy(r => r.Ids[0]).ToLookup(r => r.Work.ToJson(), r => r.Ids, StringComparer.Ordinal);
        foreach (var group in bindings.OrderBy(p => p.Key).GroupBy(p => p.Value.ToJson(), StringComparer.Ordinal))
        {
            var work = group.First().Value;
            int[] classes = group.Select(p => p.Key).ToArray();
            records.Add(new(classes, group.Key));
            int[]? ids = existing[group.Key].FirstOrDefault();
            if (ids == null)
            {
                ids = Enumerable.Range(PersonalId(work), 5).ToArray();
                for (int i = 0; i < 5; i++)
                {
                    if (!used.Add(ids[i])) throw new InvalidDataException("技能编号冲突。若只调整了暴击率或吸血率，请给使用旧作的角色一起更换版本，或将新作品改名。");
                    rows.Append(StackRuntime.Script(" rows[#rows+1] = ")).Append(Row(originals[i], work, i, ids[i]));
                }
                if (work.Stack != null || work.Plan != null) added.Add((work, ids));
            }
            foreach (int id in classes) links.Add($"[{id}]={ids[0]}");
        }
        var output = new StringBuilder(Marker)
            .Append(Convert.ToHexString(JsonSerializer.SerializeToUtf8Bytes(records))).Append("]]")
            .Append(StackRuntime.Script(" do local bindings = {" + string.Join(",", links) +
                "} local sourceSkills = get_skill_CSV function get_skill_CSV() local rows = sourceSkills()"))
            .Append(rows)
            .Append(StackRuntime.Script(" " + SkillBindingLogic.Source + " return rows end end"));
        rules.AddRange(added);
        return output.ToString();
    }

    // 摘要前 24 位确定十位段。仅调暴击率或吸血率时沿用原编号，保留叠层和使用记录。
    internal static int PersonalId(Creation work)
    {
        if (work.Stack is { } stack && (stack.CritChance.HasValue || stack.Slash?.LifeSteal > 0))
        {
            var slash = stack.Slash == null ? null : stack.Slash with { LifeSteal = 0 };
            work = work with { Stack = stack with { CritChance = null, Slash = slash } };
        }
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(work.ToJson()));
        return 900001 + ((hash[0] << 16) | (hash[1] << 8) | hash[2]) * 10;
    }

    private static string Row(string original, Creation work, int i, int id)
    {
        static string Raw(int value) => TableDigits.Encode(value.ToString(CultureInfo.InvariantCulture));
        string row = SkillCreations.Render(original, work, i + 1);
        string from = Raw(511 + i) + "\n";
        string next = "\n[\"rfmp\"]=" + Raw(i == 4 ? -1 : 512 + i) + "\n";
        if (!row.StartsWith(from, StringComparison.Ordinal) || !row.Contains(next, StringComparison.Ordinal) ||
            !row.EndsWith(")\n", StringComparison.Ordinal)) throw BadData();
        // 原码中的 LF 解码为逗号。去掉行尾分隔符，末级 next 保持 -1，图标仍用原版 511。
        return "([\"jesii,sv\"]=" + Raw(id) + "\n" + row[from.Length..].TrimEnd('\n')
            .Replace(next, "\n[\"rfmp\"]=" + Raw(i == 4 ? -1 : id + 1) + "\n", StringComparison.Ordinal);
    }
}
