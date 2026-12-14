using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Workshop.Core;
using static Workshop.Infrastructure.TableDigits;

namespace Workshop.Infrastructure;

/// <summary>编辑构建 25202915 的文本配置。固定内容校验 SHA-256，可变内容单独验证取值和引用。</summary>
public static partial class GameTables
{
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private static readonly Regex Words = new("""\["(cfp|jesii|jisyf,jesii|wgyc|spfy|jksp|cbdc),([0-9]+),9"\]="([^"]*)""");
    private static readonly Regex PetValue = new(
        """^(?<prefix>\["(?<key>zc|yc|gppgwe|ygtsw|gwwkbgwo|vdvtf|pgifrp|jcfwsgi)"\]=)(?<value>[0-9]{1,6})$""" +
        """|(?<prefix>\[(?<key>[9524])\]="5:ydrfo\n)(?<value>[0-9]{1,6})(?=\{")""",
        RegexOptions.Multiline);
    private static readonly Regex Members = new("""(\["cfpj"\]=\()((?:[0-9]{1,6}\n)+)\)""");
    private const string SkillPrefix = "([\"jesii,sv\"]=";

    public static EditTable Open(string root, string name, byte[] bytes) => Open(root, name, bytes, null);

    internal static EditTable Open(string root, string name, byte[] bytes, PetSkillPicker? picker,
        DlcSkillOptions? dlc = null)
    {
        var text = ReadText(bytes);
        var words = Words.Matches(Localization(root)).ToDictionary(
            match => (match.Groups[1].Value, match.Groups[2].Value),
            match => Decode(match.Groups[3].Value).Replace("Tfpfb", "Peter"));
        // 该条目的名称直接写在 pet 表中，词条 1 实际是介绍。
        words[("cfp", "996")] = "Peter";
        return name switch
        {
            "pet" => Pets(root, text, words, picker, dlc),
            "skill" => SkillsWithText(root, text, words),
            "camp" => Camps(text, words),
            _ => throw new ArgumentException("不支持的配置表。", nameof(name))
        };
    }

    private static string ReadText(byte[] bytes)
    {
        string text = Utf8.GetString(bytes);
        // 校验时用空字符标记可编辑区域，原文件中禁止出现同样的标记。
        if (text.Contains('\0')) throw new InvalidDataException("配置表包含非法空字符。");
        return text;
    }

    internal static byte[] Dependency(string root, string name)
    {
        string file = Path.Combine(root, "src", "game", "csv", name + ".luac");
        if (!File.Exists(file) || new FileInfo(file).Length > 8_000_000)
            throw new InvalidDataException($"缺少或无法识别 {name} 配置表。");
        return File.ReadAllBytes(file);
    }

    internal static void Check(string name, byte[] bytes, string hash)
    {
        if (Convert.ToHexStringLower(SHA256.HashData(bytes)) != hash)
            throw new InvalidDataException($"{name}表结构或版本不匹配。");
    }

    private static string Id(string row) => row[..row.IndexOf('\n')];
    private static string Scalar(string row, string key)
    {
        string prefix = $"[\"{key}\"]=";
        int start = row.IndexOf(prefix, StringComparison.Ordinal) + prefix.Length;
        return row[start..row.IndexOf('\n', start)];
    }

    private static string Title(Dictionary<(string, string), string> words, string group, string id)
    {
        // 技能表内有两行使用科学计数法，中文名仍按整数编号查找。
        id = id switch { "5f2" => "5333", "2f2" => "2333", _ => id };
        if (!words.TryGetValue((group, id), out var name))
            throw new InvalidDataException("无法找到对应的中文名称。");
        return $"{name}  ·  {Decode(id)}";
    }

    private static int Number(string raw) => int.Parse(Decode(raw), CultureInfo.InvariantCulture);

    private const string PetPrefix = "([\"wigjj,sv\"]=";

    internal static Dictionary<int, string> SkillOwners(string root, byte[] pets, Dictionary<int, Creation> bindings,
        out Dictionary<int, string> roleNames)
    {
        var entries = Open(root, "pet", pets).Entries;
        // 从已校验的配置读编号，不依赖下拉选项的显示格式。
        var roles = RoleBattleItems.Read(root, ReadText(pets)).Source.Split(PetPrefix).Skip(1).Zip(entries).ToArray();
        roleNames = roles.ToDictionary(p => Number(Id(p.First)), p => p.Second.Title);
        return roles.Where(p => !bindings.ContainsKey(Number(Id(p.First))))
            .GroupBy(p => Number(Scalar(p.First, "jcfwsgi")))
            .ToDictionary(g => g.Key, g => string.Join("、", g.Select(p => p.Second.Title.Split("  ·  ")[0])));
    }

    internal static void ValidateBindingIds(string root, IEnumerable<int> ids)
    {
        string text = RoleBattleItems.Read(root, ReadText(Dependency(root, "pet"))).Source;
        CheckPetStructure(text);
        var valid = text.Split(PetPrefix).Skip(1).Select(row => Number(Id(row))).ToHashSet();
        if (ids.Any(id => !valid.Contains(id))) throw new InvalidDataException("角色绑定含有未知的冈布奥。");
    }

    private static void CheckPetStructure(string text)
    {
        Check("冈布奥", Utf8.GetBytes(PetValue.Replace(text, m => m.Groups["prefix"].Value + "\0")),
            "4e75c4df9280ed43ac588468d9e4cc883d77c7d98a7623c307100ff3998fb887");
    }

    private static EditTable Pets(string root, string text, Dictionary<(string, string), string> words,
        PetSkillPicker? picker, DlcSkillOptions? dlc)
    {
        var (source, battleItems) = RoleBattleItems.Read(root, text);
        text = source;
        CheckPetStructure(text);
        // 从固定的技能头生成选项，以免转配后原技能从列表消失。排除同类中原版未分配的技能。
        var drafts = new Dictionary<string, (TextData Data, string Line)>();
        var skillBytes = picker?.Original ?? Dependency(root, "skill");
        var mounts = picker?.Table ?? (CreationTable.HasMounts(skillBytes) ? new CreationTable(root, "skill", skillBytes) : null);
        var skills = ReadSkills(ReadText(mounts?.Source ?? skillBytes), drafts);
        if (mounts != null)
            foreach (var (id, content) in mounts.Mounted)
                words[("jesii", Encode(id.ToString(CultureInfo.InvariantCulture)))] = PetSkillPicker.Name(content) + "（自定义）";
        var descriptions = SkillDescriptions(root);
        var hints = new Dictionary<string, string>();
        var pools = new Dictionary<string, Dictionary<string, string>>();
        foreach (var (key, type) in new[] { ("pgifrp", "6"), ("jcfwsgi", "0") })
        {
            var pool = skills.Skip(1).Where(row => Scalar(row, "pocf") == type &&
                Scalar(row, "bgre") == "9" && Scalar(row, "ifafi") == "9" && Scalar(row, "pgbtfp") == "9")
                .Select(Id).Where(id => Number(id) is not (841 or 3681 or 9111 or 9121 or 9131 or 9311 or 9321
                    or >= 7501 and <= 7791 or >= 21321 and <= 21341 or >= 22321 and <= 22341))
                .ToDictionary(id => Title(words, "jesii", id), id => id);
            if (pool.Count != 160) throw new InvalidDataException("可转配的技能不完整。");
            pools.Add(key, pool);
            if (dlc != null)
                foreach (var (label, raw) in pool)
                    (key == "pgifrp" ? dlc.Talents : dlc.Specials).Add(label, Number(raw));
        }
        var options = pools.ToDictionary(p => p.Key, p => p.Value.Keys.ToArray());
        foreach (var row in skills.Skip(1).Where(r => CanAdd(r) && Scalar(r, "ifafi") == "9"))
        {
            string id = Id(row);
            if (mounts?.Mounted.TryGetValue(Number(id), out var content) == true)
            {
                hints[Title(words, "jesii", id)] = PetSkillPicker.Hint(content);
                continue;
            }
            var raw = drafts.TryGetValue(id, out var saved) ? DescriptionField.Match(saved.Line).Groups[1].Value
                : descriptions.GetValueOrDefault(DescriptionField.Match(row).Groups[1].Value, "");
            var hint = SkillTextCodec.Decode(raw).Replace("[blue]", "").Replace("[-]", "");
            hints[Title(words, "jesii", id)] = hint.Length == 0 ? "此编号没有中文技能描述。" :
                Regex.Replace(hint, "⟦[^⟧]+⟧", "〔随等级变化〕");
        }
        if (dlc != null) dlc.Hints = hints;
        var entries = new List<EditEntry>();
        var roles = new List<int>();
        RoleBattleItems.Catalog? items = null;
        string carryNotice = "";
        if (picker != null)
        {
            try { items = new(root, words); }
            catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
            {
                items = new();
                carryNotice = "\n暂时无法读取出战携带的道具列表。" + ex.Message;
            }
        }
        picker?.Initialize(pools["jcfwsgi"].ToDictionary(p => p.Key, p => Number(p.Value)), hints);
        var values = new Dictionary<int, (string Key, EditField Field)>();
        int offset = text.IndexOf(PetPrefix, StringComparison.Ordinal) + PetPrefix.Length;
        foreach (var row in text.Split(PetPrefix).Skip(1))
        {
            int role = Number(Id(row));
            roles.Add(role);
            var fields = new List<EditField>();
            foreach (Match match in PetValue.Matches(row))
            {
                string key = match.Groups["key"].Value, raw = match.Groups["value"].Value;
                var field = key switch
                {
                    "jcfwsgi" when picker != null => picker.Field(role, Title(words, "jesii", raw)),
                    "pgifrp" or "jcfwsgi" => new EditField(key == "pgifrp" ? "天赋" : "专属技能",
                        Title(words, "jesii", raw), options[key]) { OptionHints = hints },
                    "9" or "5" or "2" or "4" => new EditField($"升阶金币 · 第 {Decode(key)} 档",
                        Decode(raw), min: 1, max: 500000),
                    _ => new EditField(Attribute(key), Decode(raw),
                        min: key == "zc" ? 1 : 0, max: key is "gwwkbgwo" or "vdvtf" ? 100 : 99999)
                };
                if (!field.IsValid) throw new InvalidDataException("冈布奥属性或技能引用无效。");
                fields.Add(field);
                values.Add(offset + match.Index, (key, field));
            }
            entries.Add(new(Title(words, "cfp", Id(row)),
                $"类型 {Decode(Scalar(row, "pocf"))}。转配选择技能的起始等级。可在技能表按名称或编号编辑效果。升阶费用保留原材料需求，不改当前星级。" +
                (Id(row) == "9" ? "\n新档请先保持攻击为 1。教学要求多次攻击野猪，一击击败会卡住引导。" : "") + carryNotice,
                fields.OrderBy(f => f.Options != null ? 0 : f.Label.StartsWith("升阶") ? 2 : 1)
                    .ThenBy(f => f.Label.StartsWith("升阶") ? f.Label : "").ToArray())
            { BattleItems = items?.Fields(battleItems.GetValueOrDefault(role) ?? []) ?? [] });
            offset += row.Length + PetPrefix.Length;
        }
        if (battleItems.Keys.Except(roles).Any()) throw new InvalidDataException("出战携带配置含有未知的冈布奥。");
        return new(entries, () =>
        {
            string updated = PetValue.Replace(text, match =>
            {
                var (key, field) = values[match.Index];
                if (!field.Changed) return match.Value;
                if (key == "jcfwsgi" && picker?.Custom.Contains(field.Value) == true) return match.Value;
                return match.Groups["prefix"].Value + (pools.TryGetValue(key, out var pool)
                    ? pool[field.Value] : Encode(field.Value));
            });
            var bindings = new Dictionary<int, RoleBattleItem[]>(battleItems);
            foreach (var (role, entry) in roles.Zip(entries))
            {
                if (!entry.BattleItems.Any(slot => slot.Item.Changed || slot.Amount.Changed)) continue;
                var carry = RoleBattleItems.FromFields(entry);
                if (carry.Length == 0) bindings.Remove(role);
                else bindings[role] = carry;
            }
            return Utf8.GetBytes(RoleBattleItems.Render(root, updated, bindings));
        });
    }

    internal static string Attribute(string key) => key switch
    {
        "zc" => "生命值", "yc" => "魔法值", "gppgwe" => "攻击", "ygtsw" => "魔力",
        "ygm,zc" => "生命上限", "ygm,yc" => "魔法上限", "vfufrjf" => "防御",
        "gwwkbgwo" => "命中", "vdvtf" => "闪避", "jfgbwz,cdsrp" => "探索点",
        _ => throw new InvalidDataException("未知属性。")
    };

    private static EditTable Camps(string text, Dictionary<(string, string), string> words)
    {
        var pets = words.Keys.Where(k => k.Item1 == "cfp").Select(k => k.Item2).OrderBy(Number).ToArray();
        // 校验时保留所有无法关联冈布奥的编号及其所属阵营。
        string skeleton = Members.Replace(text, m => m.Groups[1].Value +
            string.Join('\n', m.Groups[2].Value.Split('\n').Where(id => !words.ContainsKey(("cfp", id)))) + ")");
        Check("阵营", Utf8.GetBytes(skeleton), "885c2ca5dcc014e76b757c96d1dbc21913c5b960601f96c6e200b813353f6120");
        var names = text.Split("([\"sv\"]=").Skip(1).Select(r => words[("wgyc", Id(r))]).ToArray();
        var lists = Members.Matches(text).Select((m, i) => (m.Index, Name: names[i],
            Ids: m.Groups[2].Value.TrimEnd('\n').Split('\n'))).ToDictionary(c => c.Index);
        var membership = new Dictionary<string, string>();
        foreach (var list in lists.Values)
            foreach (string id in list.Ids)
                if (!membership.TryAdd(id, list.Name)) throw new InvalidDataException("阵营成员有重复编号。");
        if (!pets.All(membership.ContainsKey)) throw new InvalidDataException("阵营缺少冈布奥成员。");
        var fields = pets.ToDictionary(id => id, id => new EditField("所属阵营", membership[id], names));
        var entries = pets.Select(id => new EditEntry(Title(words, "cfp", id),
            "移出原阵营后加入目标阵营末尾。已有编队和灵魂链接请在游戏中核对。", [fields[id]])).ToList();
        return new(entries, () => Utf8.GetBytes(Members.Replace(text, match =>
        {
            var list = lists[match.Index];
            var kept = list.Ids.Where(id => !fields.TryGetValue(id, out var field) || !field.Changed);
            var added = pets.Where(id => fields[id].Changed && fields[id].Value == list.Name);
            var ids = kept.Concat(added).ToArray();
            if (!ids.Any(fields.ContainsKey)) throw new InvalidDataException($"{list.Name}至少保留一名冈布奥。");
            return match.Groups[1].Value + string.Join('\n', ids) + "\n)";
        })));
    }
}
