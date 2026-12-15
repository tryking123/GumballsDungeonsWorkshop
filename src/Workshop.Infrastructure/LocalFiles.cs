using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Workshop.Infrastructure;

public sealed record LocalBackup(string Display, string Path);

/// <summary>在已核实的 Steam 构建中按固定路径读取、备份和替换单个文件。</summary>
public sealed class LocalFiles
{
    private const string App = "3112010";
    internal const string Build = "25202915";
    private const int MaxSize = 64 * 1024 * 1024;
    private const string Stamp = "yyyyMMdd-HHmmss-fffffff";
    private static readonly Regex BackupName = new(
        @"\A([0-9]{8}-[0-9]{6}-[0-9]{7})_([\p{L}0-9 _-]{1,32})_([0-9A-F]{64})\.bak\z");

    private static string LocalData => LocalPath(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
    private static string SaveRoot => Path.Combine(LocalData, "slime");
    private readonly string root;
    private readonly string backups;
    private readonly byte[] identity;
    private readonly bool save;
    public string Target { get; }

    public LocalFiles(string root, string key)
    {
        this.root = LocalPath(root);
        save = IsAccount(key);
        if (!save && key is not ("pet" or "skill" or "camp" or "item" or "property" or "equip"
            or "pet_certificate" or "pet_food" or "monster" or "suit" or "talent_pos" or "dungeon"))
            throw new ArgumentException("不支持此文件类型。", nameof(key));
        Target = save ? Path.Combine(SaveRoot, key, "gumball.txt")
            : Path.Combine(this.root, "src", "game", "csv", key + ".luac");
        identity = SHA256.HashData(Encoding.UTF8.GetBytes($"{App}/{Build}/{Target.ToUpperInvariant()}"));
        backups = Path.Combine(LocalData, "GumballsWorkshop", "Backups", Build, Convert.ToHexString(identity));
        CheckInstallation();
        CheckPath(Target);
    }

    private static bool IsAccount(string key) => !string.IsNullOrEmpty(key) && key.All(char.IsAsciiDigit);

    public static string[] Saves()
    {
        CheckPath(SaveRoot, allowMissing: true);
        if (!Directory.Exists(SaveRoot)) return [];
        return new DirectoryInfo(SaveRoot).EnumerateDirectories()
            .Where(d => IsAccount(d.Name) && !d.Attributes.HasFlag(FileAttributes.ReparsePoint))
            .Where(d => {
                var file = new FileInfo(Path.Combine(d.FullName, "gumball.txt"));
                return file.Exists && !file.Attributes.HasFlag(FileAttributes.ReparsePoint);
            })
            .Select(d => d.Name).Order(StringComparer.Ordinal).ToArray();
    }

    public byte[] Read()
    {
        CheckInstallation();
        return ReadFile(Target);
    }

    internal string CheckGeneratedIcon(string folder, int id, byte[] png)
    {
        if (folder is not ("item" or "item_small") || id is < EquipmentIconFiles.FirstIcon or > EquipmentIconFiles.LastIcon)
            throw new InvalidDataException("装备图标路径不受支持。");
        return CheckImage(folder, id.ToString(CultureInfo.InvariantCulture), png);
    }

    internal string CheckDlcImage(DlcImage image)
    {
        if (Path.GetFileName(Target) != "talent_pos.luac"
            || image.Folder is not ("hero" or "hero_anima" or "skill"))
            throw new InvalidDataException("不支持此 DLC 图片目标。");
        return CheckImage(image.Folder, image.Stem, image.Bytes);
    }

    private string CheckImage(string folder, string stem, byte[] png)
    {
        CheckInstallation();
        string directory = Path.Combine(root, "images", folder);
        CheckPath(directory);
        string path = Path.Combine(directory, stem + ".png");
        CheckPath(path, allowMissing: true);
        if (Path.Exists(path) && (!File.Exists(path) || !ReadFile(path).AsSpan().SequenceEqual(png)))
            throw new IOException($"图片位置已被其他内容占用。\n{path}");
        return path;
    }

    internal void InstallGeneratedIcon(string folder, int id, byte[] png) =>
        InstallImage(() => CheckGeneratedIcon(folder, id, png), png);

    internal void InstallDlcImage(DlcImage image) =>
        InstallImage(() => CheckDlcImage(image), image.Bytes);

    private void InstallImage(Func<string> check, byte[] png)
    {
        CheckOffline();
        string path = check();
        if (File.Exists(path))
        {
            RequireMatch(png, ReadFile(path));
            return;
        }
        string temp = Path.Combine(Path.GetDirectoryName(path)!, $"workshop-{Guid.NewGuid():N}.tmp");
        WriteNew(temp, png);
        try
        {
            RequireMatch(png, ReadFile(temp));
            CheckOffline();
            check();
            try { File.Move(temp, path); }
            catch (IOException) when (File.Exists(path)) { check(); }
            RequireMatch(png, ReadFile(path));
        }
        finally
        {
            CheckPath(temp, allowMissing: true);
            File.Delete(temp);
        }
    }

    /// <summary>只枚举同账号游戏自动档的文件名，不推断载入顺序，也不把历史档当作工坊快照。</summary>
    public string HistoryNotice()
    {
        if (!save) return "";
        string path = Path.Combine(Path.GetDirectoryName(Target)!, "gumball_backup");
        try
        {
            CheckPath(path, allowMissing: true);
            int count = Directory.Exists(path) ? Directory.EnumerateFiles(path, "gumball_back*.txt")
                .Count(f => Regex.IsMatch(Path.GetFileName(f), @"\Agumball_back[0-9]+\.txt\z")) : 0;
            return count == 0 ? "未检测到游戏历史自动档。" :
                $"发现 {count} 个游戏历史自动档文件。恢复当前档后，载入列表仍可能出现较新的历史进度。";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return "无法检查游戏历史自动档。请在游戏中核对载入的进度。";
        }
    }

    public string Snapshot(byte[] original, string label)
    {
        CheckOffline();
        using var current = OpenRead(Target);
        byte[] data = ReadBytes(current);
        RequireMatch(original, data);
        return Store(data, string.IsNullOrWhiteSpace(label) ? "手动快照" : label.Trim());
    }

    public IReadOnlyList<LocalBackup> Backups()
    {
        CheckInstallation();
        CheckPath(backups, allowMissing: true);
        if (!Directory.Exists(backups)) return [];
        var result = new List<LocalBackup>();
        foreach (var file in new DirectoryInfo(backups).EnumerateFiles("*.bak").OrderByDescending(f => f.Name, StringComparer.Ordinal))
        {
            var match = BackupName.Match(file.Name);
            if (match.Success && !file.Attributes.HasFlag(FileAttributes.ReparsePoint)
                && DateTime.TryParseExact(match.Groups[1].Value, Stamp, CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
                result.Add(new LocalBackup($"{time:yyyy-MM-dd HH:mm:ss}  {match.Groups[2].Value}", file.FullName));
        }
        return result;
    }

    public byte[] ReadBackup(LocalBackup backup)
    {
        CheckInstallation();
        string name = Path.GetFileName(backup.Path);
        var match = BackupName.Match(name);
        if (!match.Success || !Path.Combine(backups, name).Equals(backup.Path, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("备份不属于当前目标或版本。");
        byte[] data = ReadFile(backup.Path);
        if (Digest(data) != match.Groups[3].Value)
            throw new InvalidDataException("备份校验失败。请另选备份。");
        return data;
    }

    /// <summary>恢复和编辑都先保存当前版本。角色档只接受同目标备份的完整内容。</summary>
    internal string Apply(byte[] original, byte[] updated, Action<byte[]> validate, LocalBackup? backup = null,
        Action? prepare = null)
    {
        CheckOffline();
        if (updated.Length is 0 or > MaxSize || original.AsSpan().SequenceEqual(updated))
            throw new InvalidDataException("没有改动或文件大小超出支持范围。");
        if (save && backup == null)
            throw new InvalidDataException("角色档只能恢复本账号、本版本的完整备份。");
        if (backup != null) RequireMatch(updated, ReadBackup(backup));

        EnsureBackupDirectory();
        using var guard = new FileStream(Path.Combine(backups, "writing.lock"), FileMode.CreateNew,
            FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose);
        string recovery = Snapshot(original, "写入前");
        string temp = Path.Combine(Path.GetDirectoryName(Target)!, $"workshop-{Guid.NewGuid():N}.tmp");
        string displaced = temp + ".old";
        try
        {
            prepare?.Invoke();
            WriteNew(temp, updated);
            try
            {
                var staged = ReadFile(temp);
                RequireMatch(updated, staged);
                validate(staged);
                // 保持只读句柄以阻止原地修改，允许系统原子替换，并保留实际被换下的文件。
                using var current = OpenRead(Target, FileShare.Read | FileShare.Delete);
                RequireMatch(original, ReadBytes(current));
                RequireMatch(updated, ReadFile(temp));
                CheckOffline();
                CheckPath(Target);
                CheckPath(temp);
                CheckPath(displaced, allowMissing: true);
                if (Path.Exists(displaced)) throw new IOException("临时路径已被占用。");
                File.Replace(temp, Target, displaced);
                RequireMatch(original, ReadFile(displaced));
                RequireMatch(updated, ReadFile(Target));
                File.Delete(displaced);
            }
            finally
            {
                CheckPath(temp, allowMissing: true);
                File.Delete(temp);
            }
        }
        catch (Exception error)
        {
            // 外部程序可能已写入新内容。保留现场，避免自动回滚覆盖后续改动。
            string extra = File.Exists(displaced) ? $"\n替换时保存的原件位于 {displaced}" : "";
            throw new IOException($"未能完成写入和验证。请重新读取文件后核对。\n写入前备份位于 {recovery}{extra}\n{error.Message}", error);
        }
        return recovery;
    }

    private string Digest(byte[] data)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(identity);
        hash.AppendData(data);
        return Convert.ToHexString(hash.GetHashAndReset());
    }

    private void EnsureBackupDirectory()
    {
        CheckPath(backups, allowMissing: true);
        Directory.CreateDirectory(backups);
        CheckPath(backups);
    }

    private string Store(byte[] data, string label)
    {
        string name = $"{DateTime.Now.ToString(Stamp, CultureInfo.InvariantCulture)}_{label}_{Digest(data)}.bak";
        if (!BackupName.IsMatch(name))
            throw new ArgumentException("快照名称最多 32 个字符，仅支持汉字、字母、数字、空格、下划线和短横线。", nameof(label));
        EnsureBackupDirectory();
        string path = Path.Combine(backups, name);
        string temp = path + ".tmp";
        WriteNew(temp, data);
        try
        {
            RequireMatch(data, ReadFile(temp));
            File.Move(temp, path);
            RequireMatch(data, ReadBackup(new LocalBackup(label, path)));
        }
        finally
        {
            CheckPath(temp, allowMissing: true);
            File.Delete(temp);
        }
        return path;
    }

    internal static void WriteNew(string path, byte[] data)
    {
        CheckPath(Path.GetDirectoryName(path)!);
        var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        try
        {
            using (file)
            {
                file.Write(data);
                file.Flush(flushToDisk: true);
            }
        }
        catch
        {
            CheckPath(path);
            File.Delete(path);
            throw;
        }
    }

    private static FileStream OpenRead(string path, FileShare share = FileShare.Read)
    {
        CheckPath(path);
        return new FileStream(path, FileMode.Open, FileAccess.Read, share);
    }

    internal static byte[] ReadFile(string path)
    {
        using var file = OpenRead(path);
        return ReadBytes(file);
    }

    private static byte[] ReadBytes(FileStream file)
    {
        // 损坏的当前文件可能已被截短为零字节。保留现场并允许从有效备份恢复。
        if (file.Length > MaxSize)
            throw new InvalidDataException("文件超过 64 MiB，已停止操作。");
        byte[] result = new byte[file.Length];
        file.ReadExactly(result);
        return result;
    }

    private static void RequireMatch(byte[] expected, byte[] actual)
    {
        if (!expected.AsSpan().SequenceEqual(actual))
            throw new IOException("文件内容已变化或校验失败。请重新读取并预览。");
    }

    private static string LocalPath(string path)
    {
        if (!OperatingSystem.IsWindows() || !Path.IsPathFullyQualified(path) || !char.IsAsciiLetter(path[0])
            || path[2..].Split('\\', '/').Any(p => p.EndsWith('.') || p.EndsWith(' ') || p.Contains(':'))
            || new DriveInfo(path[..3]).DriveType != DriveType.Fixed)
            throw new InvalidDataException("仅支持 Windows 本地磁盘上的绝对路径。");
        return Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
    }

    internal static void CheckPath(string path, bool allowMissing = false)
    {
        if (Path.GetDirectoryName(path) is { } parent) CheckPath(parent, allowMissing);
        try
        {
            if (File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
                throw new IOException("为保护原件，不能使用链接或重解析点。");
        }
        catch (FileNotFoundException) when (allowMissing) { }
        catch (DirectoryNotFoundException) when (allowMissing) { }
    }

    private void CheckOffline()
    {
        CheckInstallation();
        foreach (string name in new[] { "slime", "PrebuiltRuntimeLua", "verify_client", "steam", "steamwebhelper" })
        {
            var running = Process.GetProcessesByName(name);
            foreach (var process in running) process.Dispose();
            if (running.Length != 0)
                throw new IOException("请先退出游戏，等待云同步完成并完全退出 Steam，再保存或恢复。");
        }
    }

    private void CheckInstallation()
    {
        var game = new DirectoryInfo(root);
        if (!game.Name.Equals("slime", StringComparison.OrdinalIgnoreCase)
            || game.Parent?.Name.Equals("common", StringComparison.OrdinalIgnoreCase) != true
            || game.Parent.Parent?.Name.Equals("steamapps", StringComparison.OrdinalIgnoreCase) != true)
            throw new InvalidDataException("请选择 Steam 安装目录 steamapps\\common\\slime。");
        string executable = Path.Combine(root, "slime.exe");
        CheckPath(executable);
        if (!File.Exists(executable)) throw new InvalidDataException("游戏目录缺少 slime.exe。");
        string manifest = Path.Combine(game.Parent.Parent.FullName, $"appmanifest_{App}.acf");
        using var file = OpenRead(manifest);
        if (file.Length > 1024 * 1024) throw new InvalidDataException("Steam 安装清单过大。");
        using var reader = new StreamReader(file);
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (reader.ReadLine()?.Trim() != "\"AppState\"" || reader.ReadLine()?.Trim() != "{")
            throw new InvalidDataException("无法识别 Steam 安装清单。");
        int depth = 1;
        while (depth > 0 && reader.ReadLine() is { } line)
        {
            line = line.Trim();
            if (line == "{") depth++;
            else if (line == "}") depth--;
            else if (depth == 1)
            {
                var pair = Regex.Match(line, "^\"([^\"]+)\"\\s+\"([^\"]*)\"$");
                if (pair.Success && !values.TryAdd(pair.Groups[1].Value, pair.Groups[2].Value))
                    throw new InvalidDataException("Steam 安装清单存在重复字段。");
            }
        }
        if (depth != 0 || !string.IsNullOrWhiteSpace(reader.ReadToEnd())
            || values.GetValueOrDefault("appid") != App || values.GetValueOrDefault("buildid") != Build
            || values.GetValueOrDefault("installdir") != "slime" || values.GetValueOrDefault("StateFlags") != "4"
            || values.GetValueOrDefault("TargetBuildID", Build) != Build)
            throw new InvalidDataException($"仅支持安装完整且无待更新的 Steam 游戏 {App}，构建号 {Build}。");
    }
}
