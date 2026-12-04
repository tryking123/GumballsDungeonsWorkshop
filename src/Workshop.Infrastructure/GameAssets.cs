using Workshop.Core;

namespace Workshop.Infrastructure;

public sealed class GameAssets : IAssetSource
{
    private static readonly (string Category, string[] Folders)[] Groups = [
        ("图片与图集", ["images", "Default"]), ("音频", ["audio"]),
        ("动画", ["anim", "animation", "slime_animation"]),
        ("特效", ["effects", "effect_anim", "sky_city_effects", "slg_effects"]),
        ("字体", ["fonts"]), ("界面布局", ["layout", "layout_editor"])
    ];

    public static bool IsGameFolder(string root) =>
        Path.IsPathFullyQualified(root) && Directory.Exists(Path.Combine(root, "images"))
        && Directory.Exists(Path.Combine(root, "audio"));

    public Catalog Scan(string root, CancellationToken token, IProgress<int> progress)
    {
        token.ThrowIfCancellationRequested();
        if (!IsGameFolder(root))
            throw new InvalidDataException("请选择同时包含 images 和 audio 的游戏目录。");

        var assets = new List<Asset>();
        var options = new EnumerationOptions {
            RecurseSubdirectories = true, IgnoreInaccessible = false,
            AttributesToSkip = FileAttributes.ReparsePoint
        };
        foreach (var group in Groups)
        foreach (string folder in group.Folders)
        {
            var dir = new DirectoryInfo(Path.Combine(root, folder));
            if (!dir.Exists || dir.Attributes.HasFlag(FileAttributes.ReparsePoint)) continue;
            foreach (var file in dir.EnumerateFiles("*", options))
            {
                token.ThrowIfCancellationRequested();
                var extension = file.Extension.ToLowerInvariant();
                string path = Path.GetRelativePath(root, file.FullName).Replace('\\', '/');
                if (extension is not (".png" or ".jpg" or ".gif" or ".mp3" or ".ttf" or ".plist" or ".csb")
                    && path != "images/images_list.json") continue;
                bool image = extension is ".png" or ".jpg" or ".gif" && MatchesHeader(file, extension);
                assets.Add(new Asset(group.Category, path, file.Length, image));
                if (assets.Count % 256 == 0) progress.Report(assets.Count);
            }
        }
        if (assets.Count == 0) throw new InvalidDataException("此目录没有可识别的素材。");
        // 标准图片优先，确保打开素材库时就能看到可预览的内容。
        return new Catalog(assets.OrderByDescending(a => a.StandardImage)
            .ThenBy(a => a.RelativePath, StringComparer.OrdinalIgnoreCase).ToArray());
    }

    private static bool MatchesHeader(FileInfo file, string extension)
    {
        Span<byte> header = stackalloc byte[8];
        using var stream = new FileStream(file.FullName, FileMode.Open, FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete, 1);
        if (stream.ReadAtLeast(header, header.Length, false) != header.Length) return false;
        return extension switch {
            ".png" => header.SequenceEqual((ReadOnlySpan<byte>)[137,80,78,71,13,10,26,10]),
            ".jpg" => header[0] == 255 && header[1] == 216 && header[2] == 255,
            ".gif" => header.StartsWith("GIF87a"u8) || header.StartsWith("GIF89a"u8),
            _ => false
        };
    }
}
