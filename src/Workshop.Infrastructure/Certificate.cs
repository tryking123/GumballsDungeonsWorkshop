using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Workshop.Core;
using static Workshop.Infrastructure.TableDigits;

namespace Workshop.Infrastructure;

/// <summary>按类型和阶位编辑已有的证书累计加成。</summary>
internal static class Certificate
{
    private static readonly Regex Amount = new(@"(?<=\(533\n""ygm,(zc|yc)""\n)[0-9]{1,3}(?=\n-9\n\))");
    private static readonly Regex Section = new(@"\[""wigjj,sv""\]=([0-9]+)|\[""ifafi([0-9])""\]=");

    public static EditTable Open(string root, byte[] bytes)
    {
        var text = new UTF8Encoding(false, true).GetString(bytes);
        string fixedText = Amount.Replace(text, "\0");
        if (text.Contains('\0') || Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(fixedText))) !=
            "c5c8a15a608655f6c67235f0e3f94d8e94788d9bb11ee6d0bde9184160c2d08c")
            throw new InvalidDataException("证书表结构或构建版本不符。");

        var names = Regex.Matches(Localization(root), """\["spfy,([0-9]+),9"\]="([^"]*)""")
            .ToDictionary(m => Decode(m.Groups[1].Value), m => Decode(m.Groups[2].Value));
        // 代表角色取自原版 pet 类型及五阶材料引用。其证书编号为 2、阶位、两位角色编号。
        var examples = new Dictionary<string, string> { ["1"] = "02", ["2"] = "01", ["4"] = "07", ["8"] = "03", ["16"] = "05" };
        var entries = new List<EditEntry>();
        var values = new Dictionary<int, EditField>();
        string type = "";
        var sections = Section.Matches(text);
        for (int i = 0; i < sections.Count; i++)
        {
            var section = sections[i];
            if (section.Groups[1].Success)
            {
                type = Decode(section.Groups[1].Value);
                continue;
            }
            string level = Decode(section.Groups[2].Value);
            string id = "2" + level + examples[type];
            var fields = new List<EditField>();
            int end = i + 1 < sections.Count ? sections[i + 1].Index : text.Length;
            for (var m = Amount.Match(text, section.Index, end - section.Index); m.Success; m = m.NextMatch())
            {
                var field = new EditField(m.Groups[1].Value == "zc" ? "生命上限" : "魔法上限", Decode(m.Value), min: 1, max: 200);
                if (!field.IsValid) throw new InvalidDataException("证书加成超出范围。");
                fields.Add(field);
                values.Add(m.Index, field);
            }
            entries.Add(new($"类型 {type} · {level} 阶 · {names[id]}等",
                $"对应证书示例编号 {id}。同类型同阶共用累计加成，其他阶位需单独修改。不会改变星级。具体角色及生效时机需在游戏中核对。", fields));
        }
        return new(entries, () => Encoding.UTF8.GetBytes(Amount.Replace(text, m => Encode(values[m.Index].Value))));
    }
}
