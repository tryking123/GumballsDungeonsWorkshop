using System.Text.Json;
using System.Text.RegularExpressions;
using Workshop.Core;

namespace Workshop.Infrastructure;

public static partial class GameTables
{
    private const string TextMarker = "--[[WST1:";
    private static readonly Regex DescriptionField = new(
        """^\["vfjw"\]="([^"]*)"(?:--\[\[WST1:([0-9A-F]{2,600000})\]\])?$""", RegexOptions.Multiline);
    private sealed record TextData(string Key, string Template, ParameterData[] Values);

    // 对照本版多参数描述与目标顺序。只在原码组合匹配时绑定，单位分别读取各槽规则。
    private static readonly HashSet<string> OrderedProps =
    [
        "49/494", "49/440", "855/855", "533/832", "428/443", "533/891", "153/153", "413/419",
        "471/476", "94/542", "161/102", "9559/9555", "102/901", "45/904", "93/969", "732/732",
        "732/9188", "9686/732/732", "9853/732/732", "9802/9804/9805",
        "012/064", "6/534", "065/062", "6/236", "012/016", "109/141", "6/231", "080/016",
        "6/293", "579/579", "533/533", "148/141", "57/08", "6/073", "011/018", "6/512",
        "103/146", "6/010", "547/21", "94/532", "152/152", "532/804", "533/533/495",
        "533/533/436", "533/543", "533/073", "533/533/533", "533/990", "42/42", "533/552",
        "426/436", "9/9513/9519", "533/2/9518", "9/533/9512"
    ];

    private static PropBinding?[] BindNativeProps(string row, string key, string description, EditEntry entry)
    {
        var tokens = Regex.Matches(description.Replace("[-]", ""), @"⟦prop⟧(?<percent>%)?");
        if (tokens.Count == 0) return [];
        var codes = Slot.Matches(row).Select(m => NativeValue(m).Split('\n')[0])
            .Select(s => s.StartsWith("cbdc:", StringComparison.Ordinal) || s.StartsWith("xsjzdc,cbdc:", StringComparison.Ordinal)
                ? s[(s.IndexOf(':') + 1)..] : "").ToArray();
        // 特殊技能会跳过中间的附加效果。0 表示该位置由目标参数或游戏公式决定。
        int[] order = codes switch
        {
            ["9", "9576", "9578", ..] => [1, 3],
            ["9", "579", "579", "579", "579", "9515", ..] => [1, 6],
            ["9", "9", "9511", "9516", ..] => [1, 3, 4],
            ["9549", "533", "533", ..] => [1, 0],
            _ when tokens.Count == 1 || OrderedProps.Contains(string.Join('/', codes.Take(tokens.Count)))
                => Enumerable.Range(1, tokens.Count).ToArray(),
            _ => []
        };
        if (order.Length != tokens.Count || order.Any(index => index > codes.Length)) return [];
        // 常规效果替换后不再带原槽注释。已知的专用词条继续按原码检查，防止显示错误单位。
        if (tokens.Count == 1)
            codes[0] = key switch
            {
                "vfjw,039" => "499", "vfjw,8549" => "62", "vfjw,9169" => "51",
                "vfjw,1749" => "532", "vfjw,1070" or "vfjw,1719" => "547", _ => codes[0]
            };
        var bindings = new PropBinding?[tokens.Count];
        for (int i = 0; i < tokens.Count; i++)
        {
            int index = order[i];
            if (index == 0) continue;
            var code = codes[index - 1];
            var field = entry.Fields.FirstOrDefault(f => f.NumericSlot == index);
            var target = field?.Target?.Invoke();
            if (code is "" or "697" or "690" or "9553" || target == null) continue;
            bool percent = tokens[i].Groups["percent"].Success;
            if (target.Code != code)
            {
                bindings[i] = new(index, code, 1);
                continue;
            }
            int? scale = code == "804" && key == "vfjw,94339" ? 1 : target.Divisor;
            if (scale is not { } divisor || (divisor == 10 && !percent)) continue;
            bindings[i] = new(index, code, divisor, code == "499");
        }
        return bindings;
    }

    // 共用的本地化键不能直接改。游戏在中英文表中都找不到键时返回原文本。
    // 仅在改过的行写入展开的描述，原键和工坊草稿保存在同一行的 Lua 长注释内。
    private static string DescriptionLine(string key, SkillText draft, string original)
    {
        draft.Validate();
        string preview = draft.GameText;
        int offset = 0;
        foreach (Match token in Regex.Matches(preview, "⟦[^⟧]+⟧"))
        {
            int position = original.IndexOf(token.Value, offset, StringComparison.Ordinal);
            if (position < 0) throw new InvalidDataException("只能按原顺序保留原有的游戏动态标记。自定义参数请用大括号。");
            offset = position + token.Length;
        }
        string raw = SkillTextCodec.Encode(preview);
        if (Regex.IsMatch(preview, @"\A[a-zA-Z0-9_]*desc_[a-zA-Z0-9_]+\z"))
            throw new InvalidDataException("描述不能与游戏词条编号相同。");
        var data = new TextData(key, draft.StoredTemplate, draft.Values.ToArray());
        return $"[\"vfjw\"]=\"{raw}\"{TextMarker}{Convert.ToHexString(JsonSerializer.SerializeToUtf8Bytes(data))}]]";
    }

    internal static string[] SkillRows(string text) => ReadSkills(text, []);

    private static string[] ReadSkills(string text, Dictionary<string, (TextData Data, string Line)> drafts)
    {
        if (!text.Contains(TextMarker, StringComparison.Ordinal)) return EffectRows(text);
        var rows = text.Split(SkillPrefix);
        for (int i = 1; i < rows.Length; i++)
        {
            if (!rows[i].Contains(TextMarker, StringComparison.Ordinal)) continue;
            var match = DescriptionField.Match(rows[i]);
            if (!match.Groups[2].Success)
                throw new InvalidDataException("技能描述格式不匹配。");
            TextData? data;
            try
            {
                data = JsonSerializer.Deserialize<TextData>(Convert.FromHexString(match.Groups[2].Value));
            }
            catch (Exception ex) when (ex is FormatException or JsonException)
            {
                throw new InvalidDataException("技能描述参数损坏。", ex);
            }
            if (data is not { Key: not null, Template.Length: <= 2048, Values.Length: <= 64 }
                || !Regex.IsMatch(data.Key, @"\A(?:gccfrv,)?vfjw,[0-9]{1,6}\z")
                || data.Values.Any(p => p is not { Key.Length: <= 32, Value.Length: <= 128, Note.Length: <= 500 }))
                throw new InvalidDataException("无法识别技能描述参数。");
            var raw = match.Groups[1].Value;
            if (SkillTextCodec.Encode(SkillTextCodec.Decode(raw)) != raw || !drafts.TryAdd(Id(rows[i]), (data, match.Value)))
                throw new InvalidDataException("技能描述与参数不一致。");
            rows[i] = rows[i].Remove(match.Index, match.Length).Insert(match.Index, $"[\"vfjw\"]=\"{data.Key}\"");
        }
        // 原始引用仍受整表摘要保护，无法将注释中的键移到不对应的技能上。
        return EffectRows(string.Join(SkillPrefix, rows));
    }

    internal static Dictionary<string, string> SkillDescriptions(string root)
    {
        var folder = Path.Combine(root, "src", "game", "loc");
        var loc = File.ReadAllBytes(Path.Combine(folder, "skill_loc_zh.luac"));
        Check("技能中文描述", loc, "00383cc13a37a6fc308f8b4c2b8a0d068646ed61500f62eb2c49eeb558eed819");
        Check("技能词条读取", File.ReadAllBytes(Path.Combine(folder, "localization.luac")),
            "fb1c0e619fe94352f29b518aa881662ae18897d0f758f11c3d2f184101b04cc1");
        return Regex.Matches(ReadText(loc), """\["([^"]+)"\]="([^"]*)""")
            .ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value);
    }

    private static EditTable SkillsWithText(string root, string text, Dictionary<(string, string), string> words)
    {
        var descriptions = SkillDescriptions(root);
        var drafts = new Dictionary<string, (TextData Data, string Line)>();
        var rows = ReadSkills(text, drafts);
        var effects = OtherSkills(rows, Skills(root, rows, words), words);
        var entries = effects.Entries.ToArray();
        var defaults = new Dictionary<string, string>();
        for (int i = 1; i < rows.Length; i++)
        {
            string key = DescriptionField.Match(rows[i]).Groups[1].Value;
            if (!Regex.IsMatch(key, @"\A(?:gccfrv,)?vfjw,[0-9]{1,6}\z")) continue;
            if (!defaults.ContainsKey(key))
                defaults.Add(key, SkillTextCodec.Decode(descriptions.GetValueOrDefault(key, "")));
            var entry = entries[i - 1];
            var binding = BindNativeProps(rows[i], key, defaults[key], entry);
            SkillText draft;
            if (drafts.TryGetValue(Id(rows[i]), out var saved))
            {
                draft = new SkillText(saved.Data.Template, entry.Fields, saved.Data.Values, binding);
                if (DescriptionLine(key, draft, defaults[key]) != saved.Line)
                    throw new InvalidDataException($"{entry.Title} 的描述与参数不一致。");
            }
            else draft = new SkillText(defaults[key], entry.Fields, binding: binding);
            entries[i - 1] = entry with { SkillText = draft };
        }
        return new(entries, () =>
        {
            var bytes = effects.Render();
            if (drafts.Count == 0 && !entries.Any(e => e.SkillText?.Changed == true)) return bytes;
            var output = ReadText(bytes).Split(SkillPrefix);
            for (int i = 1; i < output.Length; i++)
            {
                var entry = entries[i - 1];
                if (entry.SkillText is not { } draft || (!draft.Changed && !drafts.ContainsKey(Id(output[i]))))
                    continue;
                var match = DescriptionField.Match(output[i]);
                string key = match.Groups[1].Value;
                if (draft.StoredTemplate == defaults[key] && draft.Parameters.Count == 0) continue;
                try
                {
                    var line = DescriptionLine(key, draft, defaults[key]);
                    output[i] = output[i].Remove(match.Index, match.Length).Insert(match.Index, line);
                }
                catch (InvalidDataException e) { throw new InvalidDataException($"{entry.Title} · {e.Message}", e); }
            }
            var updated = Utf8.GetBytes(string.Join(SkillPrefix, output));
            if (updated.Length > 8_000_000) throw new InvalidDataException("技能配置过大，请缩短描述或减少参数。");
            return updated;
        });
    }
}
