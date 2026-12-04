using System.Text.RegularExpressions;
using Workshop.Core;

namespace Workshop.Infrastructure;

/// <summary>以套装 ID 保存例外规则。只接收工坊内置的固定逻辑和经范围检查的件数、开关。</summary>
internal sealed class EquipmentSetTriggers
{
    private const string Worn = "仅穿戴";
    private const string Bag = "穿戴 + 背包";
    private static readonly string Header = Encode(" local workshopSuitRules = {");
    private static readonly string Footer = Encode("} " + SuitTriggerLogic.Source);
    private static readonly Regex Rule = new(@"\G\[([0-9]{1,3})\]=\(([0-9])\n([39])\)\n");
    private readonly Dictionary<string, (string Count, bool Bag)> rules = [];
    private readonly List<(string Id, string Max, EditField Count, EditField Mode)> fields = [];

    public EquipmentSetTriggers(ref string text)
    {
        int start = text.IndexOf(Header, StringComparison.Ordinal);
        if (start < 0) return;
        if (!text.EndsWith(Footer, StringComparison.Ordinal) || text.Length <= start + Header.Length + Footer.Length)
            throw new InvalidDataException("无法识别套装触发规则的版本或内容。");
        string data = text[(start + Header.Length)..^Footer.Length];
        int length = 0;
        foreach (Match match in Rule.Matches(data))
        {
            if (!rules.TryAdd(match.Groups[1].Value, (TableDigits.Decode(match.Groups[2].Value), match.Groups[3].Value == "9")))
                throw new InvalidDataException("套装触发规则编号重复。");
            length += match.Length;
        }
        if (length != data.Length) throw new InvalidDataException("套装触发规则格式无效。");
        text = text[..start];
    }

    public void Bind(string id, string[] members, List<EditField> target)
    {
        string max = members.Length.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var rule = rules.Remove(id, out var saved) ? saved : (Count: max, Bag: false);
        var count = new EditField("触发套装件数", rule.Count, min: 1, max: members.Length) { Group = "触发条件" };
        if (!count.IsValid) throw new InvalidDataException("触发件数超出套装组成范围。");
        var mode = new EditField("计入套装的装备", rule.Bag ? Bag : Worn, [Worn, Bag])
        {
            Group = count.Group,
            InlineChoice = true,
            OptionHints = new Dictionary<string, string>
            {
                [Worn] = "只计算已穿戴的不同套装部件。",
                [Bag] = "迷宫背包内的部件也计入。同一编号只算一件，背包中的单件装备属性不因此生效。"
            }
        };
        fields.Add((id, max, count, mode));
        target.Add(count);
        target.Add(mode);
    }

    public string Render(string root)
    {
        if (rules.Count != 0) throw new InvalidDataException("套装规则引用了未知编号。");
        string data = string.Concat(fields.Where(f => f.Count.Value != f.Max || f.Mode.Value != Worn)
            .Select(f => $"[{f.Id}]=({TableDigits.Encode(f.Count.Value)}\n{(f.Mode.Value == Bag ? "9" : "3")})\n"));
        if (data.Length == 0) return "";
        foreach (var (module, hash) in Modules)
        {
            string path = Path.Combine(root, "src", "game", "logic", "module", module + ".luac");
            if (!File.Exists(path) || new FileInfo(path).Length > 500_000)
                throw new InvalidDataException($"缺少或无法识别套装计数模块 {module}。");
            GameTables.Check(module, File.ReadAllBytes(path), hash);
        }
        return Header + data + Footer;
    }

    internal static bool HasRules(byte[] data) =>
        data.AsSpan().EndsWith(System.Text.Encoding.UTF8.GetBytes(Footer));

    private static readonly (string Name, string Hash)[] Modules =
    [
        ("SuitM", "5b3a67216b9424449c68bdf878bdd7ef33b07f4b316516d42c7339949adecb85"),
        ("EquipM", "2bfc0da6347e7d8aada5c610f4dd7d3ce036d87ab2574b687fec7dc6e64bb5da"),
        ("ItemM", "e0baac656d2514867943047614dac95e5b4ab95c8648c632224ca1ae429bd14a"),
        ("PropM", "f0609f37461aa65c77128140499250f631ae01621a8a9311b505076c8a13682e")
    ];

    // 仅供内置 Lua 常量使用。输入框中的文本绝不进入这段逻辑。
    private static string Encode(string source)
    {
        const string plain = "vrpokeajlsuwxzytqnigfdcbmhQNIFCTSYRMHJBDAEGOKPLXWVZU5730428691,_ :().{}";
        const string raw = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789\n,_ :{}()";
        return new string(Regex.Replace(source, @"\s+", " ").Select(c =>
        {
            int i = plain.IndexOf(c);
            return i < 0 ? c : raw[i];
        }).ToArray());
    }
}
