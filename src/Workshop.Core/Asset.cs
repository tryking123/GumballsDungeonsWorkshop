namespace Workshop.Core;

public sealed record Asset(string Category, string RelativePath, long Bytes, bool StandardImage)
{
    public string Name => Path.GetFileName(RelativePath);
    public string Folder => RelativePath[..RelativePath.LastIndexOf('/')];
    public string Format => Path.GetExtension(Name)[1..].ToUpperInvariant();
    public string Size => Bytes switch
    {
        < 1024 => $"{Bytes} B",
        < 1048576 => $"{Bytes / 1024.0:0.#} KB",
        _ => $"{Bytes / 1048576.0:0.##} MB"
    };
}

public sealed record Category(string Name, string Glyph, int Count);

public sealed class Catalog(IReadOnlyList<Asset> assets)
{
    public const string All = "全部素材";
    public const string Images = "标准图片";

    public Category[] Categories { get; } = BuildCategories(assets);

    private static Category[] BuildCategories(IReadOnlyList<Asset> assets)
    {
        var counts = assets.GroupBy(a => a.Category).ToDictionary(g => g.Key, g => g.Count());
        Category Group(string name, string glyph) => new(name, glyph, counts.GetValueOrDefault(name));
        return [
            new(All, "\uE80A", assets.Count), Group("图片与图集", "\uEB9F"),
            Group("音频", "\uE8D6"), Group("动画", "\uE714"), Group("特效", "\uE945"),
            Group("字体", "\uE8D2"), Group("界面布局", "\uE8A1"),
            new(Images, "\uE91B", assets.Count(a => a.StandardImage))
        ];
    }

    public Asset[] Filter(string category, string query)
    {
        string term = query.Trim().Replace('\\', '/');
        return assets.Where(a =>
            (category == All || category == a.Category || category == Images && a.StandardImage)
            && a.RelativePath.Contains(term, StringComparison.OrdinalIgnoreCase)).ToArray();
    }
}

public interface IAssetSource
{
    Catalog Scan(string root, CancellationToken token, IProgress<int> progress);
}
