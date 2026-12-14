using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Workshop.Core;

namespace Workshop.Infrastructure;

/// <summary>工坊专用图片，固定目录、按内容摘要命名，保持端游同号图像不变。</summary>
internal sealed class DlcImage(string folder, byte[] bytes)
{
    internal string Folder { get; } = folder;
    internal byte[] Bytes { get; } = bytes;
    internal string Stem { get; } = "workshop_dlc_" + Convert.ToHexStringLower(SHA256.HashData(bytes));
    internal string Path => $"images/{Folder}/{Stem}.png";
}

/// <summary>端游世界树位置表只追加展示逻辑。复读时从本地数据包重建并逐字节校验。</summary>
internal sealed class DlcMount
{
    private const int BaseLength = 15466;
    private const string BaseHash = "a140c8e17072a2e55e452e9a994faa9e5d7e98f09c64b1e09e5a3eeac321b695";
    private const string Prefix = "--[[WSDLC1:";
    private readonly Dictionary<int, DlcHero> heroes;
    private readonly Dictionary<int, DlcImage[]> pictures;
    private readonly byte[] source;

    private static byte[] ReadBase(byte[] original)
    {
        if (original.Length < BaseLength) throw new InvalidDataException("世界树位置表不完整。");
        var data = original[..BaseLength];
        CheckBase(data);
        return data;
    }

    internal static void CheckBase(byte[] data) => GameTables.Check("世界树位置", data, BaseHash);

    // 没有数据包时只允许移除工坊标记后的追加内容，绝不加载或执行追加脚本。
    internal static byte[] RecoverBase(byte[] original)
    {
        var data = ReadBase(original);
        if (!original.AsSpan(BaseLength).StartsWith("--[[WSDLC1:"u8))
            throw new InvalidDataException("未找到工坊 DLC 标记，已停止恢复。");
        return data;
    }

    internal DlcMount(byte[] original, DlcHero[] catalog)
    {
        source = ReadBase(original);
        heroes = catalog.ToDictionary(h => h.Id);
        pictures = catalog.ToDictionary(h => h.Id, h => new DlcImage[] {
            new("hero", h.Icon), new("hero_anima", h.Portrait), new("skill", h.SkillIcon)
        });
    }

    internal IEnumerable<DlcImage> Pictures(IEnumerable<int> ids) =>
        ids.SelectMany(id => pictures[id]).DistinctBy(image => image.Path);

    internal int[] Read(byte[] data)
    {
        if (!data.AsSpan().StartsWith(source)) throw Invalid();
        if (data.Length == BaseLength) return [];
        if (data.Length > 2_000_000) throw Invalid();
        var tail = data.AsSpan(BaseLength);
        int end = tail.IndexOf("]]"u8);
        if (end <= Prefix.Length || end > 2048 || !tail.StartsWith("--[[WSDLC1:"u8)) throw Invalid();
        var tokens = Encoding.ASCII.GetString(tail[Prefix.Length..end]).Split(',');
        var ids = new List<int>();
        foreach (string token in tokens)
        {
            if (!int.TryParse(token, NumberStyles.None, CultureInfo.InvariantCulture, out int id)
                || !heroes.ContainsKey(id) || ids.Contains(id)) throw Invalid();
            ids.Add(id);
        }
        if (!data.AsSpan().SequenceEqual(Render(ids))) throw Invalid();
        return ids.ToArray();
    }

    private static InvalidDataException Invalid() =>
        new("世界树展示配置与本机差异包或内置逻辑不符，已停止写入。");

    internal byte[] Render(IReadOnlyList<int> ids)
    {
        if (ids.Count == 0) return source;
        var text = new StringBuilder();
        foreach (int id in ids)
        {
            if (!heroes.TryGetValue(id, out var h)) throw new InvalidDataException("未知的 DLC 角色。");
            var images = pictures[id];
            text.Append(CultureInfo.InvariantCulture,
                $"{{id={id},hp={h.Hp},mp={h.Mp},attack={h.Attack},magic={h.Magic},");
            Field("name", h.Name);
            Field("camp", h.Camp);
            Field("talent", h.Talent);
            Field("special", h.Special);
            Field("talentText", h.TalentText);
            Field("specialText", h.SpecialText);
            Field("certificate", h.Certificate);
            Field("icon", images[0].Path);
            Field("portrait", images[1].Path);
            Field("skillIcon", images[2].Path);
            text.Append("},");
        }
        var marker = Prefix + string.Join(",", ids.Select(i => i.ToString(CultureInfo.InvariantCulture))) + "]]";
        var tail = StackRuntime.Script(" do local heroes = {" + text + "} " + DlcTree.Source + " end");
        return [.. source, .. Encoding.UTF8.GetBytes(marker + tail)];

        void Field(string name, string value)
        {
            if (value.Length == 0 || value.Any(c => c is '"' or '\\' || char.IsControl(c)))
                throw new InvalidDataException("展示文字包含不支持的字符。");
            text.Append(name).Append("=\"").Append(value).Append("\",");
        }
    }
}
