using System.Security.Cryptography;
using System.Text;
using Workshop.Core;

namespace Workshop.Infrastructure;

/// <summary>仅收录本地技能。以完整作品的摘要去重，同名作品的图标、参数或说明不同可同时保留。</summary>
public static class SkillLibrary
{
    private const int Limit = 256;
    private static string Personal => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GumballsWorkshop", "Skills");

    public static bool CanEquip(Creation work)
    {
        if (work.Kind != CreationKind.Skill || work.NeedsSpecialUi ||
            work.Stack?.Icon == "" || work.Stack?.Slash?.Icon == "") return false;
        try { work.Validate(); }
        catch (InvalidDataException) { return false; }
        return work.Effects.All(e => e.Code != "carry" || ItemCreations.SupportsCarry(e.ItemId));
    }

    private static string Digest(string json) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(json)));

    public static string Label(Creation work)
    {
        string? linked = work.Stack?.Slash?.Name ?? work.Stack?.Active?.Name;
        string name = linked == null || linked == work.Name ? work.Name : $"{work.Name} ＋ {linked}";
        return $"{name}  ·  个人版 {Digest(work.ToJson())[..6].ToUpperInvariant()}";
    }

    /// <summary>保留合法但尚未齐图的个人作品。不会覆盖同名的其他技能或相邻模板。</summary>
    public static string Save(Creation work) => SaveTo(Personal, work);

    private static string SaveTo(string folder, Creation work)
    {
        if (work.Kind != CreationKind.Skill) throw new InvalidDataException("技能库只能保存技能。");
        string json = work.ToJson();
        var bytes = Encoding.UTF8.GetBytes(json);
        if (bytes.Length > Creation.MaxDraftBytes) throw new InvalidDataException("技能文件过大。");
        CheckPath(folder);
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, Digest(json) + ".json");
        CheckPath(path);
        if (File.Exists(path))
        {
            if (CreationSession.LoadDraft(path).ToJson() != json)
                throw new IOException("技能库中同一摘要的文件已被改动，未覆盖。");
            return Label(work);
        }
        if (Directory.EnumerateFiles(folder, "*.json").Take(Limit).Count() == Limit)
            throw new IOException($"个人技能库已达到 {Limit} 个文件，请先整理技能库。");
        string temp = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".tmp");
        var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        try
        {
            using (file)
            {
                file.Write(bytes);
                file.Flush(true);
            }
            CheckPath(temp);
            File.Move(temp, path);
        }
        finally
        {
            CheckPath(temp);
            File.Delete(temp);
        }
        return Label(work);
    }

    internal static IReadOnlyList<Creation> Load(out string notice) =>
        LoadFrom(Personal, AppContext.BaseDirectory, out notice);

    private static IReadOnlyList<Creation> LoadFrom(string personal, string app, out string notice)
    {
        var works = new Dictionary<string, Creation>();
        var warnings = new List<string>();
        int invalid = 0, unavailable = 0;

        void Scan(string folder, string source, bool skipBuiltIn = false)
        {
            try
            {
                CheckPath(folder);
                if (!Directory.Exists(folder)) return;
                int count = 0;
                foreach (string path in Directory.EnumerateFiles(folder, "*.json"))
                {
                    if (skipBuiltIn && Path.GetFileName(path).Equals(BuiltInTemplates.LinkedSkillFile, StringComparison.OrdinalIgnoreCase))
                        continue;
                    if (++count > Limit)
                    {
                        warnings.Add($"{source}只读取前 {Limit} 个 JSON 文件。");
                        break;
                    }
                    try
                    {
                        CheckPath(path);
                        var work = CreationSession.LoadDraft(path);
                        if (!CanEquip(work)) { unavailable++; continue; }
                        works.TryAdd(Digest(work.ToJson()), work);
                    }
                    catch (Exception ex) when (ReadError(ex)) { invalid++; }
                }
            }
            catch (Exception ex) when (ReadError(ex)) { warnings.Add($"{source}无法完整读取。"); }
        }

        Scan(personal, "个人技能库");
        try
        {
            CheckPath(app);
            var start = new DirectoryInfo(app);
            for (DirectoryInfo? dir = start; dir != null; dir = dir.Parent)
            {
                string marker = Path.Combine(dir.FullName, "Workshop.slnx");
                bool repository = File.Exists(marker);
                if (repository) CheckPath(marker);
                if (dir == start || repository)
                    Scan(Path.Combine(dir.FullName, "templates", "gumballs"), "技能模板目录", skipBuiltIn: true);
                if (repository) break;
            }
        }
        catch (Exception ex) when (ReadError(ex)) { warnings.Add("无法定位技能模板目录。"); }
        if (invalid > 0) warnings.Add($"跳过 {invalid} 个损坏、过大或无法安全读取的技能文件。");
        if (unavailable > 0) warnings.Add($"跳过 {unavailable} 个不可装备的作品，请检查作品类型、图标、界面和携带道具。");
        notice = string.Join("\n", warnings);
        return works.OrderBy(p => p.Value.Name, StringComparer.Ordinal).ThenBy(p => p.Key, StringComparer.Ordinal)
            .Select(p => p.Value).ToArray();
    }

    private static bool ReadError(Exception ex) =>
        ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or FormatException;

    // 输入仅为固定子目录、摘要文件名或单层枚举结果。从磁盘根逐级核对，拒绝重解析点和越界路径。
    private static void CheckPath(string path)
    {
        if (!Path.IsPathFullyQualified(path) || !char.IsAsciiLetter(path[0]) || path[1] != ':' ||
            new DriveInfo(path[..3]).DriveType != DriveType.Fixed)
            throw new InvalidDataException("技能库只能使用本地固定磁盘。");
        string current = path[..3];
        foreach (string segment in path[3..].Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries))
        {
            if (segment.EndsWith('.') || segment.EndsWith(' ') || segment.Contains(':'))
                throw new InvalidDataException("技能库路径不合法。");
            current = Path.Combine(current, segment);
            try
            {
                if (File.GetAttributes(current).HasFlag(FileAttributes.ReparsePoint))
                    throw new IOException("技能库不能使用链接或重解析点。");
            }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
        }
    }
}
