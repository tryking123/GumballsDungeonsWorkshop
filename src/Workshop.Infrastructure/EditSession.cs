using System.Security.Cryptography;
using System.Text;
using Workshop.Core;

namespace Workshop.Infrastructure;

/// <summary>将预览和写回绑定到同一个文件及同一份字节快照。</summary>
public sealed class EditSession
{
    private readonly string root;
    private readonly string key;
    private readonly byte[] original;
    public LocalFiles Files { get; }
    public bool IsSave => char.IsAsciiDigit(key[0]);
    public EditTable? Table { get; }
    public string? ParseError { get; }
    public string Fingerprint => Describe(original);

    public EditSession(string root, string key)
    {
        this.root = root;
        this.key = key;
        Files = new(root, key);
        original = Files.Read();
        try { Table = Parse(original); }
        catch (Exception ex) when (ex is InvalidDataException or FormatException or DecoderFallbackException)
        {
            // 损坏的当前文件也应能恢复到先前验证过的版本。
            ParseError = ex.Message;
        }
    }

    public string Snapshot(string label)
    {
        if (ParseError != null) throw new InvalidDataException(ParseError);
        return Files.Snapshot(original, label);
    }

    private EditTable? Parse(byte[] data)
    {
        if (IsSave)
        {
            // 仅验证外层封装。内部完整性未知，禁止生成或导入任意角色档。
            var encoded = Encoding.ASCII.GetString(data);
            if (encoded.Length == 0 || Convert.ToBase64String(Convert.FromBase64String(encoded)) != encoded)
                throw new InvalidDataException("无法识别该角色存档的外层格式。");
            return null;
        }
        var result = key == "item" ? SalePrices.Open(root, data) : GameTables.Open(root, key, data);
        if (!result.Render().AsSpan().SequenceEqual(data))
            throw new InvalidDataException("解析后无法无损还原，已停止编辑。");
        return result;
    }

    public PendingEdit Preview(LocalBackup? backup)
    {
        var updated = backup != null ? Files.ReadBackup(backup)
            : Table?.Render() ?? throw new InvalidOperationException("请选择要恢复的快照。");
        if (original.AsSpan().SequenceEqual(updated))
            throw new InvalidOperationException("与当前内容相同，无需写入。");
        var next = Parse(updated);
        var summary = new StringBuilder();
        if (backup != null) summary.AppendLine($"恢复来源  {backup.Display}\n{backup.Path}\n");
        summary.AppendLine($"当前文件  {Fingerprint}\n写入内容  {Describe(updated)}\n");
        if (IsSave) summary.AppendLine("整份角色进度将被替换。无法比较内部字段，恢复后请在游戏中核对。");
        else if (Table == null) summary.AppendLine("当前内容无法解析，将整表恢复为所选备份。");
        else
        {
            int count = 0;
            if (Table.Entries.Count != next!.Entries.Count)
                throw new InvalidDataException("条目数量不一致，无法预览。");
            foreach (var (before, after) in Table.Entries.Zip(next.Entries))
            {
                var oldFields = Values(before);
                var newFields = Values(after);
                foreach (var label in oldFields.Keys.Union(newFields.Keys))
                {
                    string? old = oldFields.GetValueOrDefault(label);
                    string? current = newFields.GetValueOrDefault(label);
                    if (old == current) continue;
                    summary.AppendLine($"{before.Title}  ·  {label}\n    {old ?? "无"}  →  {current ?? "无"}\n");
                    count++;
                }
            }
            if (count == 0 && backup == null) throw new InvalidDataException("未找到有效的字段变化。");
            summary.Insert(0, $"全局配置  ·  {count:N0} 项字段变化\n\n");
        }
        return new(summary.ToString(), () => Files.Apply(original, updated, data => Parse(data), backup));
    }

    private static Dictionary<string, string> Values(EditEntry entry) => entry.Fields
        .Where(f => !f.Label.StartsWith("新增", StringComparison.Ordinal))
        .ToDictionary(f => f.Label, f => f.Original);

    private static string Describe(byte[] data) =>
        $"{data.Length:N0} 字节  ·  SHA-256  {Convert.ToHexStringLower(SHA256.HashData(data))}";
}

public sealed record PendingEdit(string Summary, Func<string> Apply);
