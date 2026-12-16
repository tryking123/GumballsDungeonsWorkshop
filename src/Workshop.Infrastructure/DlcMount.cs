using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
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

/// <summary>各版挂载均从可信数据包重建，复读时逐字节校验包含脚本在内的完整文件。</summary>
internal sealed class DlcMount
{
    private const int BaseLength = 15466;
    private const string BaseHash = "a140c8e17072a2e55e452e9a994faa9e5d7e98f09c64b1e09e5a3eeac321b695";
    private const string Prefix = "--[[WSDLC1:";
    private const string Playable = "--[[WSDLC2:";
    private const string Trained = "--[[WSDLC3:";
    private readonly Lazy<DlcSkillOptions> choices;
    private readonly Dictionary<int, DlcHero> heroes;
    private readonly Dictionary<int, DlcHero> trained;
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
        if (Version(original) == 0)
            throw new InvalidDataException("未找到工坊 DLC 标记，已停止恢复。");
        return data;
    }

    internal DlcMount(string root, byte[] original, DlcHero[] catalog, DlcHero[] defaults)
    {
        choices = new(() => new(root));
        source = ReadBase(original);
        heroes = catalog.ToDictionary(h => h.Id);
        trained = defaults.ToDictionary(h => h.Id);
        pictures = catalog.ToDictionary(h => h.Id, h => new DlcImage[] {
            new("hero", h.Icon), new("hero_anima", h.Portrait), new("skill", h.SkillIcon)
        });
    }

    internal IEnumerable<DlcImage> Pictures(IEnumerable<int> ids) =>
        ids.SelectMany(id => pictures[id]).DistinctBy(image => image.Path);

    internal DlcRole Default(int id) => trained.TryGetValue(id, out var h) ? DlcRole.Default(h) : throw Invalid();

    // 旧版没有逐字段的修改标记。只升级仍等于包内初始值的字段，手动调整的数值原样保留。
    internal DlcRole Upgrade(DlcRole role)
    {
        var old = heroes[role.Id];
        var next = trained[role.Id];
        return role with
        {
            Hp = role.Hp == old.Hp ? next.Hp : role.Hp,
            Mp = role.Mp == old.Mp ? next.Mp : role.Mp,
            Attack = role.Attack == old.Attack ? next.Attack : role.Attack,
            Magic = role.Magic == old.Magic ? next.Magic : role.Magic
        };
    }

    internal EditTable Editor(DlcRole[] roles)
    {
        var edits = roles.Select(r => r.Edit(heroes[r.Id], choices.Value)).ToArray();
        return new(edits.Select(e => e.Entry).ToArray(), () => Render(edits.Select(e => e.Collect()).ToArray()));
    }

    internal static int Version(byte[] data)
    {
        var tail = data.AsSpan(BaseLength);
        if (tail.StartsWith("--[[WSDLC1:"u8)) return 1;
        if (tail.StartsWith("--[[WSDLC2:"u8)) return 2;
        if (tail.StartsWith("--[[WSDLC3:"u8)) return 3;
        return 0;
    }

    internal DlcRole[] Read(byte[] data)
    {
        if (!data.AsSpan().StartsWith(source)) throw Invalid();
        if (data.Length == BaseLength) return [];
        if (data.Length > 2_000_000) throw Invalid();
        var tail = data.AsSpan(BaseLength);
        int end = tail.IndexOf("]]"u8);
        int version = Version(data);
        if (version >= 2)
        {
            if (end <= Playable.Length || end > 150000) throw Invalid();
            DlcRole[]? roles;
            try { roles = JsonSerializer.Deserialize<DlcRole[]>(Convert.FromHexString(tail[Playable.Length..end])); }
            catch (Exception ex) when (ex is JsonException or FormatException) { throw Invalid(); }
            if (roles == null || roles.Length == 0 || roles.Length > heroes.Count ||
                roles.Any(r => r == null || !heroes.ContainsKey(r.Id)) ||
                roles.DistinctBy(r => r.Id).Count() != roles.Length ||
                !data.AsSpan().SequenceEqual(Render(roles, version))) throw Invalid();
            return roles;
        }
        if (version != 1 || end <= Prefix.Length || end > 2048) throw Invalid();
        var tokens = Encoding.ASCII.GetString(tail[Prefix.Length..end]).Split(',');
        var ids = new List<int>();
        foreach (string token in tokens)
        {
            if (!int.TryParse(token, NumberStyles.None, CultureInfo.InvariantCulture, out int id)
                || !heroes.ContainsKey(id) || ids.Contains(id)) throw Invalid();
            ids.Add(id);
        }
        var legacy = ids.Select(id => DlcRole.Default(heroes[id])).ToArray();
        if (!data.AsSpan().SequenceEqual(Render(legacy, 1))) throw Invalid();
        return legacy;
    }

    private static InvalidDataException Invalid() =>
        new("世界树配置与本机差异包或内置逻辑不符，已停止写入。");

    internal byte[] Render(DlcRole[] roles, int version = 3)
    {
        if (version is < 1 or > 3) throw Invalid();
        if (roles.Length == 0) return source;
        bool legacy = version == 1;
        var text = new StringBuilder();
        foreach (var r in roles)
        {
            int id = r.Id;
            if (!heroes.TryGetValue(id, out var h)) throw new InvalidDataException("未知的 DLC 角色。");
            var images = pictures[id];
            r.Validate(choices);
            text.Append(CultureInfo.InvariantCulture,
                $"{{id={id},hp={r.Hp},mp={r.Mp},attack={r.Attack},magic={r.Magic},");
            Field("name", h.Name);
            if (legacy) Field("camp", h.Camp);
            else
            {
                text.Append(CultureInfo.InvariantCulture, $"role={60000+id},camp={r.Camp},job={r.Job},accuracy={r.Accuracy},dodge={r.Dodge},");
                text.Append(CultureInfo.InvariantCulture, $"talentOverride={r.Talent},specialOverride={r.Special},passive={(r.Passive ? "true" : "false")},");
                if (version == 3) text.Append(CultureInfo.InvariantCulture, $"growth={DlcTraining.Growth(id)},");
                text.Append(DlcSkills.Fields(h));
            }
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
        var marker = legacy
            ? Prefix + string.Join(",", roles.Select(r => r.Id.ToString(CultureInfo.InvariantCulture))) + "]]"
            : (version == 2 ? Playable : Trained) + Convert.ToHexString(JsonSerializer.SerializeToUtf8Bytes(roles)) + "]]";
        var runtime = legacy ? DlcTree.Source : DlcRuntime.Source(version == 3);
        var tail = StackRuntime.Script(" do local heroes = {" + text + "} " + runtime + " end");
        return [.. source, .. Encoding.UTF8.GetBytes(marker + tail)];

        void Field(string name, string value)
        {
            if (value.Length == 0 || value.Any(c => c is '"' or '\\' || char.IsControl(c)))
                throw new InvalidDataException("展示文字包含不支持的字符。");
            text.Append(name).Append("=\"").Append(value).Append("\",");
        }
    }
}
