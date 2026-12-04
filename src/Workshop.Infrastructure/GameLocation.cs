using Microsoft.Win32;
using System.Runtime.Versioning;
using System.Text.RegularExpressions;

namespace Workshop.Infrastructure;

[SupportedOSPlatform("windows")]
public static class GameLocation
{
    private static readonly string Settings = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "GumballsWorkshop", "game-directory.txt");

    public static void Remember(string root)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Settings)!);
        File.WriteAllText(Settings, root);
    }

    public static string? Discover()
    {
        if (File.Exists(Settings))
        {
            var saved = File.ReadAllText(Settings).Trim();
            if (GameAssets.IsGameFolder(saved)) return saved;
        }
        var steam = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string;
        if (steam == null) return null;
        var roots = new List<string> { steam };
        var vdf = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
        if (File.Exists(vdf))
            foreach (Match match in Regex.Matches(File.ReadAllText(vdf), @"""path""\s+""([^""]+)"""))
                roots.Add(match.Groups[1].Value.Replace(@"\\", @"\"));
        return roots.Select(p => Path.GetFullPath(Path.Combine(p, "steamapps", "common", "slime")))
            .FirstOrDefault(GameAssets.IsGameFolder);
    }
}
