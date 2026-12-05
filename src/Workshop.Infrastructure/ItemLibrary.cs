using System.Security.Cryptography;
using System.Text;
using Workshop.Core;

namespace Workshop.Infrastructure;

/// <summary>供入场携带和掉落选择器共用的本机道具、装备作品库。</summary>
public static class ItemLibrary
{
    private const int Limit = 256;
    private const string HeartsteelFile = "心之钢.json";
    private const string LegacyHeartsteelDescription = "击杀会为本局的心之钢积累生命上限。";
    private const string HeartsteelDescription = "以龙鳞锻成的胸甲，胸口的赤红钢芯在每次击杀后跳动。\n"
        + "穿戴时积累本局的生命上限加成。换下时失去装备加成，重新穿戴时恢复本局累计值。"
        + "新开迷宫后从 1 星重新积累，达到 6 星后仍可继续增加生命上限。";
    private static string Personal => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GumballsWorkshop", "Items");

    public static Creation Heartsteel()
    {
        var equipment = new EquipmentDesign(EquipmentSlot.Chest, 10, 100) { GrowthRank = true };
        var preset = new Creation(1, CreationKind.Equipment, "心之钢", HeartsteelDescription, true, true, false,
            [new("hp", 100, 0)]) { Equipment = equipment };
        foreach (string folder in Templates())
        {
            if (TryLoad(Path.Combine(folder, HeartsteelFile))?.Equipment is { } design)
                return preset with { Equipment = equipment with { Icon = design.Icon } };
        }
        return preset;
    }

    internal static bool IsHeartsteelPreset(Creation work, bool legacy = false) =>
        work is { Version: 1, Kind: CreationKind.Equipment, Name: "心之钢", ShowEffects: true,
            Highlight: true, NeedsSpecialUi: false, Notice: "",
            Effects: [{ Code: "hp", Amount: 100, Growth: 0, ItemId: 0 }],
            Equipment: { Slot: EquipmentSlot.Chest, KillHealth: 10, BossHealth: 100 } gear }
        && gear.GrowthRank != legacy && work.Description == (legacy ? LegacyHeartsteelDescription : HeartsteelDescription);

    public static string Label(Creation work) => $"{work.Name} · {(work.Kind == CreationKind.Equipment ? "装备" : "道具")} · {Digest(work)[..6]}";

    public static void Save(Creation work)
    {
        if (work.Kind is not (CreationKind.Item or CreationKind.Equipment))
            throw new InvalidDataException("道具库只能保存道具或装备。");
        string folder = Personal;
        string path = Path.Combine(folder, Digest(work) + ".json");
        CheckPath(path);
        Directory.CreateDirectory(folder);
        if (File.Exists(path))
        {
            if (CreationSession.LoadDraft(path).ToJson() != work.ToJson())
                throw new IOException("道具库中同一摘要的文件已被改动，未覆盖。");
            return;
        }
        if (Directory.EnumerateFiles(folder, "*.json").Take(Limit).Count() == Limit)
            throw new IOException($"个人道具库已达到 {Limit} 个文件，请先整理道具库。");
        CreationSession.SaveDraft(path, work);
    }

    public static IReadOnlyList<Creation> Read()
    {
        var heartsteel = Heartsteel();
        var works = new Dictionary<string, Creation>(StringComparer.Ordinal) { [Digest(heartsteel)] = heartsteel };
        foreach (string folder in Templates().Prepend(Personal))
        {
            try
            {
                CheckPath(folder);
                if (!Directory.Exists(folder)) continue;
                foreach (string path in Directory.EnumerateFiles(folder, "*.json").Take(Limit))
                    if (TryLoad(path) is { NeedsSpecialUi: false } work && !IsHeartsteelPreset(work, legacy: true))
                        works.TryAdd(Digest(work), work);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException) { }
        }
        return works.Values.OrderBy(work => work.Name, StringComparer.Ordinal).ThenBy(Digest, StringComparer.Ordinal).ToArray();
    }

    private static string Digest(Creation work) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(work.ToJson())));

    private static Creation? TryLoad(string path)
    {
        try
        {
            CheckPath(path);
            if (!File.Exists(path)) return null;
            var work = CreationSession.LoadDraft(path);
            return work.Kind is CreationKind.Item or CreationKind.Equipment ? work : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or DecoderFallbackException)
        { return null; }
    }

    private static IEnumerable<string> Templates()
    {
        var app = new DirectoryInfo(AppContext.BaseDirectory);
        for (DirectoryInfo? dir = app; dir != null; dir = dir.Parent)
        {
            bool repository = File.Exists(Path.Combine(dir.FullName, "Workshop.slnx"));
            if (dir == app || repository) yield return Path.Combine(dir.FullName, "templates", "items");
            if (repository) yield break;
        }
    }

    private static void CheckPath(string path)
    {
        string root = Path.GetPathRoot(path) ?? "";
        if (!Path.IsPathFullyQualified(path) || root.Length != 3 || new DriveInfo(root).DriveType != DriveType.Fixed)
            throw new InvalidDataException("道具库只能使用本地固定磁盘。");
        for (string? current = path; current != null; current = Path.GetDirectoryName(current))
        {
            try
            {
                if (File.GetAttributes(current).HasFlag(FileAttributes.ReparsePoint))
                    throw new IOException("道具库不能使用链接或重解析点。");
            }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
        }
    }
}
