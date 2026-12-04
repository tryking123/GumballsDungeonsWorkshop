using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Workshop.Core;
using static Workshop.Infrastructure.TableDigits;

namespace Workshop.Infrastructure;

/// <summary>按物品编号展示中文名称和说明。各道具表共享按字段位置写回的流程。</summary>
internal static class InventoryItems
{
    private const string Prefix = "([\"wigjj,sv\"]=";
    private static readonly Regex Words = new("""\["spfy,([0-9]+),([9524])"\]="([^"]*)""");

    public static EditTable Open(string root, byte[] bytes) =>
        Parse(root, bytes, 7497, "da9d3ee20cbbbc5287f97bbd79b718bd7c5fe514b09474e080efc3d6a578d0f8",
            SalePrices.Read);

    internal sealed record Token(Group Position, EditField Field, Func<string, string> Encode);

    internal static EditTable Parse(string root, byte[] bytes, int count, string hash,
        Func<string, List<Token>, string> read, Action<EditEntry>? check = null)
    {
        var text = new UTF8Encoding(false, true).GetString(bytes);
        var rows = text.Split(Prefix);
        if (rows.Length != count + 1 || text.Contains('\0'))
            throw new InvalidDataException("物品条目数量或格式不匹配。");

        var words = Words.Matches(Localization(root)).ToDictionary(
            m => (m.Groups[1].Value, m.Groups[2].Value),
            m => Decode(m.Groups[3].Value).Replace(@"\r", "\n"));
        var entries = new List<EditEntry>(count);
        var edits = new List<Token>[rows.Length];
        for (int i = 1; i < rows.Length; i++)
        {
            string row = rows[i];
            int end = row.IndexOf('\n');
            if (end < 1) throw new InvalidDataException("物品编号缺失。");
            // 8 个编号使用科学计数法，中文词条仍按十进制整数索引。
            string id = row[..end].Replace("f2", "333").Replace("f4", "3333");
            // 物品名称直接写在行内时，第一条中文词条实际为量词。
            var name = words.GetValueOrDefault((id, "9"));
            bool inlineName = name is "个" or "副" or "颗";
            if (inlineName || name == null) name = "物品（无中文名）";
            string title = $"{name}  ·  {Decode(id)}";
            edits[i] = [];
            string description = read(row, edits[i]);
            string? detail = words.GetValueOrDefault((id, "4")) ?? words.GetValueOrDefault((id, "2"));
            if (inlineName) detail ??= words.GetValueOrDefault((id, "5"));
            if (!string.IsNullOrWhiteSpace(detail) && detail != name)
                description += "\n原版说明  " + detail;
            entries.Add(new(title, description, edits[i].Select(e => e.Field).ToArray()));
        }

        // 仅用空字符替代已识别的可变字段。币种、物品编号、效果种类和其他内容均参与摘要。
        if (Convert.ToHexStringLower(SHA256.HashData(Render(mask: true))) != hash)
            throw new InvalidDataException("物品表固定内容或构建版本不匹配。");
        return new(entries, () => Render(mask: false));

        byte[] Render(bool mask)
        {
            var result = new StringBuilder(text.Length).Append(rows[0]);
            for (int i = 1; i < rows.Length; i++)
            {
                var entry = entries[i - 1];
                check?.Invoke(entry);
                result.Append(Prefix);
                int start = 0;
                foreach (var token in edits[i])
                {
                    var field = token.Field;
                    if (!field.IsValid)
                        throw new InvalidDataException($"{entry.Title} · {field.Label} 超出范围（{field.Hint}）。");
                    result.Append(rows[i], start, token.Position.Index - start);
                    result.Append(mask ? "\0" : field.Changed ? token.Encode(field.Value) : token.Position.Value);
                    start = token.Position.Index + token.Position.Length;
                }
                result.Append(rows[i], start, rows[i].Length - start);
            }
            return Encoding.UTF8.GetBytes(result.ToString());
        }
    }
}
