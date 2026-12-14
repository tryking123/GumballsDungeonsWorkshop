using System.Text;
using System.Text.RegularExpressions;

namespace Workshop.Infrastructure;

/// <summary>空路径表示工坊记录与最新游戏日志的诊断摘要。</summary>
public sealed record LogSource(string Name, string? Path);

/// <summary>只读打开本机或外部文本日志，导出用户核对过的快照。</summary>
public static class WorkshopLogs
{
    private const int MaxBytes = 4 * 1024 * 1024;
    private const int MaxLines = 50000;
    private const int MaxMatches = 120;
    private const string Truncated = "（日志较大，仅读取末尾内容，上限 4 MiB、50,000 行）";
    private static readonly Regex Relevant = new(
        @"talent_pos|UITalentMain|TalentM\.lua|PetM\.lua|CampM\.lua|UIHeroMain|HeroDisplay|workshop_?dlc|WSDLC|traceback|exception|\berror\b|\bfailed\b|异常|错误",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex PrivateLine = new(
        """[a-z]:[/\\]|\\\\|https?://|/(?:Users|home)/|[0-9]{9,}|\S+@\S+|sk-[\w-]{12,}|\bBearer\s|(?:(?:steam|user|player|open|session)[\s_-]?id|(?:api|private)[\s_-]?key|user[\s_-]?name|uid|account|login|token|password|pwd|secret|authorization|cookie|账号|用户名|密钥|密码)["']?\s*[:=：]""",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    /// <summary>由桌面应用启动时启用，隔离校验工具的模拟导入不写入玩家的操作记录。</summary>
    public static void StartRecording() => DlcLog.Enabled = true;

    public static IReadOnlyList<LogSource> Sources()
    {
        var sources = new List<LogSource> { new("DLC 诊断 · 工坊记录与最新游戏日志摘要", null) };
        try
        {
            foreach (var file in GameLogs())
                sources.Add(new($"游戏日志 · {file.LastWriteTime:yyyy-MM-dd HH:mm:ss} · {file.Name}", file.FullName));
        }
        // 仍可查看工坊记录和手动打开文件。诊断摘要会给出目录读取失败的提示。
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return sources;
    }

    private static IEnumerable<FileInfo> GameLogs()
    {
        var folder = new DirectoryInfo(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "slime"));
        LocalFiles.CheckPath(folder.FullName, allowMissing: true);
        if (!folder.Exists) return [];
        return folder.EnumerateFiles("cclog_*.txt")
            .Where(file => !file.Attributes.HasFlag(FileAttributes.ReparsePoint) &&
                Regex.IsMatch(file.Name, @"\Acclog_[0-9]+\.txt\z", RegexOptions.IgnoreCase))
            .OrderByDescending(file => file.LastWriteTimeUtc);
    }

    public static string Read(string? path) => path == null ? Report() : ReadFile(path);

    private static string ReadFile(string path, bool summary = false)
    {
        CheckExtension(path);
        LocalFiles.CheckPath(path);
        // 游戏可能仍在追加，仅读取打开时的文件长度。大文件跳过开头不完整的一行。
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        long length = stream.Length;
        bool truncated = length > MaxBytes;
        if (truncated) stream.Position = length - MaxBytes;
        byte[] bytes = new byte[length - stream.Position];
        stream.ReadExactly(bytes);
        int start = truncated ? Array.IndexOf(bytes, (byte)'\n') + 1 : 0;
        if (truncated && start == 0) throw new InvalidDataException("日志单行超过 4 MiB，请选用较小的文本日志。");
        string content;
        try { content = new UTF8Encoding(false, true).GetString(bytes.AsSpan(start)).TrimStart('\uFEFF'); }
        catch (DecoderFallbackException) { throw new InvalidDataException("请打开 UTF-8 编码的文本日志。"); }
        if (content.Contains('\0')) throw new InvalidDataException("无法识别该文本日志，请选择 UTF-8 文本。");

        // 统一换行和隐藏敏感行可能增加字节数。限制转换后的快照，确保异机可完整复读。
        var lines = new Queue<string>();
        int size = truncated ? LineSize(Truncated) : 0;
        using var reader = new StringReader(content);
        while (reader.ReadLine() is { } line)
        {
            if (summary && !Relevant.IsMatch(line)) continue;
            if (PrivateLine.IsMatch(line)) line = "（已隐藏可能含个人信息的行）";
            else if (line.Length > 4096) line = "（单行超过 4096 个字符，已省略）";
            lines.Enqueue(line);
            if (summary)
            {
                if (lines.Count > MaxMatches) lines.Dequeue();
                continue;
            }
            size += LineSize(line);
            if (!truncated && (lines.Count > MaxLines || size > MaxBytes))
            {
                size += LineSize(Truncated);
                truncated = true;
            }
            while (truncated && (lines.Count >= MaxLines || size > MaxBytes))
                size -= LineSize(lines.Dequeue());
        }
        if (summary && lines.Count == 0) lines.Enqueue("未匹配到相关记录，可切换到游戏日志查看。");
        var result = new StringBuilder();
        if (truncated) result.AppendLine(Truncated);
        foreach (string line in lines) result.AppendLine(line);
        return result.ToString();

        static int LineSize(string line) => Encoding.UTF8.GetByteCount(line) + Environment.NewLine.Length;
    }

    private static string Report()
    {
        var text = new StringBuilder();
        text.AppendLine($"DLC 诊断  ·  工坊 v{OnlineUpdates.CurrentVersion}  ·  Windows {Environment.OSVersion.Version}");
        text.AppendLine($"读取时间  {DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz}");
        text.AppendLine().AppendLine("【工坊操作记录】").AppendLine(DlcLog.Read().TrimEnd());
        text.AppendLine().AppendLine("【最新游戏日志摘要】");
        try
        {
            var latest = GameLogs().FirstOrDefault();
            if (latest == null)
                return text.AppendLine("暂未找到游戏日志。运行游戏后请刷新，或手动打开日志文件。").ToString();
            text.AppendLine($"最后修改 {latest.LastWriteTime:yyyy-MM-dd HH:mm:ss}  ·  最多显示最近 {MaxMatches} 条世界树、角色和异常相关记录");
            text.AppendLine("仅凭 Missing .lua 无法判断游戏是否加载了 DLC。");
            text.Append(ReadFile(latest.FullName, summary: true));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            text.AppendLine($"无法读取最新游戏日志（{ex.GetType().Name}），请刷新或手动打开。");
        }
        return text.ToString();
    }

    public static void Export(string path, string text)
    {
        CheckExtension(path);
        if (string.IsNullOrWhiteSpace(text)) throw new InvalidDataException("暂无可导出的日志。");
        if (File.Exists(path)) throw new IOException("文件已存在，请换一个文件名。");
        LocalFiles.WriteNew(path, Encoding.UTF8.GetBytes(text));
    }

    private static void CheckExtension(string path)
    {
        if (Path.GetExtension(path).ToLowerInvariant() is not (".log" or ".txt"))
            throw new InvalidDataException("请选择 .log 或 .txt 文本日志。");
    }
}
