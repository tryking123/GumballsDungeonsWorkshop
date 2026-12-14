using System.Text;

namespace Workshop.Infrastructure;

/// <summary>仅记录工坊生成的操作名、校验结果和编号。预览正文和异常原文可能含个人路径。</summary>
internal static class DlcLog
{
    internal static bool Enabled { get; set; }
    private static readonly Lock Gate = new();
    private static readonly Queue<string> Unsaved = new();
    private static string DirectoryPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GumballsWorkshop", "Logs");

    internal static T Run<T>(string operation, Func<T> work)
    {
        try
        {
            var result = work();
            Record($"{operation}成功");
            return result;
        }
        catch (Exception error)
        {
            Failed(operation, error);
            throw;
        }
    }

    internal static void Failed(string operation, Exception error)
    {
        var cause = error.GetBaseException();
        string reason = cause switch
        {
            UnauthorizedAccessException => "没有访问权限",
            FileNotFoundException or DirectoryNotFoundException => "找不到文件或目录",
            InvalidDataException => "格式或版本校验未通过",
            IOException when cause.Message.StartsWith("请先退出游戏", StringComparison.Ordinal) => "游戏或 Steam 仍在运行",
            IOException when cause.Message.StartsWith("图片位置", StringComparison.Ordinal) => "同名图片冲突",
            IOException => "文件状态变化或读写失败",
            _ => "操作未完成"
        };
        Record($"{operation}失败 · {reason}（{cause.GetType().Name} 0x{cause.HResult:X8}）");
    }

    internal static void Record(string message)
    {
        if (!Enabled) return;
        lock (Gate)
        {
            // 日志目录不可写时保留有限的会话记录，日志故障不能改变写入和恢复结果。
            string line = $"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss.fff zzz}  v{OnlineUpdates.CurrentVersion}  {message}";
            Unsaved.Enqueue(line);
            if (Unsaved.Count > 100) Unsaved.Dequeue();
            try
            {
                var path = Path.Combine(DirectoryPath, "dlc.log");
                LocalFiles.CheckPath(path, allowMissing: true);
                Directory.CreateDirectory(DirectoryPath);
                if (File.Exists(path) && new FileInfo(path).Length >= 128 * 1024)
                {
                    var previous = Path.Combine(DirectoryPath, "dlc-previous.log");
                    LocalFiles.CheckPath(previous, allowMissing: true);
                    File.Move(path, previous, overwrite: true);
                }
                File.AppendAllLines(path, Unsaved);
                Unsaved.Clear();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException) { }
        }
    }

    internal static string Read()
    {
        lock (Gate)
        {
            var text = new StringBuilder();
            foreach (var name in new[] { "dlc-previous.log", "dlc.log" })
            {
                var path = Path.Combine(DirectoryPath, name);
                if (!File.Exists(path)) continue;
                try { text.AppendLine(WorkshopLogs.Read(path).TrimEnd()); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
                {
                    text.AppendLine($"无法读取 {name}（{ex.GetType().Name}）。");
                }
            }
            if (Unsaved.Count > 0)
            {
                text.AppendLine("以下记录暂时无法保存，关闭工坊前请导出。");
                foreach (string line in Unsaved) text.AppendLine(line);
            }
            return text.Length > 0 ? text.ToString() : "暂无工坊记录。打开“DLC 导入”并重新读取后，再刷新日志。";
        }
    }
}
