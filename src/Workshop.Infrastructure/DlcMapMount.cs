using System.Globalization;
using System.Text;
using System.Text.Json;
using Workshop.Core;

namespace Workshop.Infrastructure;

/// <summary>用固定版本的字段定义还原每张图。手游来源仅在首次导入时读取，后续不依赖原目录。</summary>
internal sealed class DlcMapMount
{
    private const int BaseLength = 386955;
    private const string BaseHash = "cb35ab8078f67af2ca6b9fca9c0e590642bac900ae0a3869bb36abdc0094d625";
    private const string Marker = "--[[WSMAP1:";
    private readonly byte[] source;
    private readonly string root;

    // 只允许本机 M143679 经固定规则提取的字段、范围、默认值和选项。
    private static readonly Dictionary<int, string> Profiles = new()
    {
        [1014] = "15937ec8a8db1a0d033982b476f47b1568a0ce81a741f007b3dc45a85a103a54",
        [1024] = "526dbc7ef9d92ef36f2d53489142bfcf1e408d6c600fc903f40ef984ecc435cd",
        [1025] = "53b47c0a289d804e1a132137678e2d194f9e3e242cb505dc44599d1203fad933",
        [1026] = "e7e92c6be2a929e1eb527f2b3ab0e47ddf95ba80597669e20a62c21da17a8a9e",
        [1027] = "b6fad8bd6e8bf49f2299c558f56fc1bbc779ed073671a19d9d76c7ef5ea4c303"
    };

    private sealed record Field(string Label, string Original, IReadOnlyList<string>? Options,
        int Min, int Max, bool Fractional, int Places, bool Inline, string Group)
    {
        internal static Field From(EditField f)
        {
            var (min, max, fractional, places) = f.NumericRange;
            return new(f.Label, f.Original, f.Options, min, max, fractional, places, f.InlineChoice, f.Group);
        }

        internal EditField Open(string value)
        {
            var field = new EditField(Label, value, Options, Min, Max, Fractional, Places)
                { InlineChoice = Inline, Group = Group };
            if (value == null || !field.IsValid) throw Invalid();
            return field;
        }
    }

    private sealed record Row(string Title, string Description, string Summary, bool Boss, Field[] Fields)
    {
        public static Row From(EditEntry entry) => new(entry.Title, entry.Description, entry.Summary,
            entry.IsBoss, entry.Fields.Select(Field.From).ToArray());
    }

    private sealed record Profile(Row[] Enemies, Row[] Dp);
    private sealed record State(int Id, byte[]? Profile, string[] Values);

    internal sealed record Map(MapDefinition Definition, byte[]? Profile, EditEntry Area,
        EditEntry[] Enemies, EditEntry[] Dp)
    {
        internal int Id => Definition.Id;
        internal IEnumerable<EditEntry> Entries => [Area, .. Enemies, .. Dp];

        internal string Lua()
        {
            var f = Area.Fields;
            string dp = DlcMapDp.Fields(Id, Dp);
            string enemies = Definition.Native ? "{}" : DlcMapEnemies.Fields(Id, Enemies);
            string parameters = string.Join(",", Definition.Parameters.Select((p, i) =>
                FormattableString.Invariant($"[{p.Element}]={f[i + 5].Value}")));
            return string.Create(CultureInfo.InvariantCulture,
                $"{{id={Id},name=\"{Definition.Name}\",x={f[0].Value},y={f[1].Value},layerFix={f[2].Value},base={Definition.BaseId},native={(Definition.Native ? "true" : "false")},interval={f[3].Value},gain={f[4].Value},parameters={{{parameters}}},dp={dp},enemies={enemies}}}");
        }
    }

    internal DlcMapMount(string root, byte[] data)
    {
        this.root = root;
        if (data.Length < BaseLength) throw Invalid();
        source = data[..BaseLength];
        GameTables.Check("迷宫规则", source, BaseHash);
    }

    internal byte[] Recover(byte[] data)
    {
        if (!data.AsSpan(BaseLength).StartsWith(Encoding.ASCII.GetBytes(Marker)))
            throw new InvalidDataException("未找到工坊地图标记，已停止恢复。");
        return source;
    }

    internal Map Create(MapDefinition def, string? mobileRoot)
    {
        if (def.Native) return Open(def, null, null);
        if (mobileRoot == null) throw new InvalidDataException($"请先选择 {def.Name} 所需的 M143679 解包目录。");
        var enemies = DlcMapEnemies.Entries(mobileRoot, def.Id);
        var dp = DlcMapDp.Entries(root, def.Id, mobileRoot, enemies);
        var profile = new Profile(enemies.Select(Row.From).ToArray(), dp.Select(Row.From).ToArray());
        return Open(def, JsonSerializer.SerializeToUtf8Bytes(profile), null);
    }

    internal Map FromPackage(MapDefinition def, byte[] profile) => Open(def, profile, null);

    private Map Open(MapDefinition def, byte[]? bytes, string[]? values)
    {
        int index = 0;
        EditEntry CreateEntry(Row row, MapSection section)
        {
            var fields = new List<EditField>();
            foreach (var f in row.Fields)
            {
                if (values != null && index >= values.Length) throw Invalid();
                fields.Add(f.Open(values == null ? f.Original : values[index++]));
            }
            if (section == MapSection.Dp)
                fields[1].ShowWhen(fields[0], mode => mode is "通关指定层" or "到达指定层", resetWhenHidden: true);
            return new(row.Title, row.Description, fields)
                { Summary = row.Summary, IsBoss = row.Boss, MapIds = [def.Id], Section = section };
        }

        EditField Number(string label, int value, int min, int max, string group = "主地图") =>
            new(label, value.ToString(CultureInfo.InvariantCulture), min: min, max: max) { Group = group };
        var area = CreateEntry(Row.From(new EditEntry($"{def.Name}  ·  DLC {def.Id}", def.Mechanic,
        [
            Number("横坐标", def.X, 0, 620),
            Number("纵坐标", def.Y, -130, 3890),
            Number("楼层修正", def.LayerFix, 1, 100),
            Number(def.IntervalLabel, def.Interval, 1, 100, "特殊机制"),
            Number(def.GainLabel, def.Gain, def.Native ? 0 : 1, 999, "特殊机制"),
            .. def.Parameters.Select(p => p.Monster == 0
                ? Number("伊甸裂缝 · 初始撞击次数", p.Default, 1, 99, "特殊机制")
                : Number($"怪物系列 {p.Monster} · 零件基础掉率 %", p.Default, 0, 100, "特殊机制"))
        ])), MapSection.Area);
        Profile profile;
        if (def.Native)
        {
            if (bytes != null) throw Invalid();
            var dp = DlcMapDp.Entries(root, def.Id, null, []);
            profile = new([], dp.Select(Row.From).ToArray());
        }
        else
        {
            if (bytes == null) throw Invalid();
            GameTables.Check(def.Name, bytes, Profiles[def.Id]);
            profile = JsonSerializer.Deserialize<Profile>(bytes) ?? throw Invalid();
        }
        var map = new Map(def, bytes, area,
            profile.Enemies.Select(e => CreateEntry(e, MapSection.Enemy)).ToArray(),
            profile.Dp.Select(e => CreateEntry(e, MapSection.Dp)).ToArray());
        if (values != null && index != values.Length) throw Invalid();
        return map;
    }

    internal Map[] Read(byte[] data)
    {
        if (!data.AsSpan().StartsWith(source)) throw Invalid();
        if (data.Length == BaseLength) return [];
        if (data.Length > 12_000_000) throw Invalid();
        var tail = data.AsSpan(BaseLength);
        var end = tail.IndexOf("]]"u8);
        if (end <= Marker.Length || !tail.StartsWith(Encoding.ASCII.GetBytes(Marker))) throw Invalid();
        try
        {
            var states = JsonSerializer.Deserialize<State[]>(Convert.FromHexString(tail[Marker.Length..end])) ?? throw Invalid();
            if (states.Length is < 1 or > 9 || states.Any(s => s == null || s.Values == null)
                || states.DistinctBy(s => s.Id).Count() != states.Length) throw Invalid();
            var maps = states.Select(s => Open(DlcMapData.Catalog.SingleOrDefault(m => m.Id == s.Id)
                ?? throw Invalid(), s.Profile, s.Values)).ToArray();
            if (!data.AsSpan().SequenceEqual(Render(maps))) throw Invalid();
            return maps;
        }
        catch (Exception error) when (error is JsonException or FormatException)
        {
            throw Invalid();
        }
    }

    internal byte[] Render(Map[] maps)
    {
        if (maps.Length == 0) return source;
        var states = maps.Select(m => new State(m.Id, m.Profile,
            m.Entries.SelectMany(e => e.Fields).Select(f => f.Value).ToArray())).ToArray();
        var header = Marker + Convert.ToHexString(JsonSerializer.SerializeToUtf8Bytes(states)) + "]]";
        string script = " do local maps = {" + string.Join(",", maps.Select(m => m.Lua())) + "} "
            + DlcMapRuntime.Patch + " " + DlcMapWorld.Source + " " + DlcMapEnemies.Source + " "
            + DlcMapDp.Source + " " + DlcMapRuntime.Mechanics + " end";
        return [.. source, .. Encoding.UTF8.GetBytes(header + StackRuntime.Script(script))];
    }

    private static InvalidDataException Invalid() =>
        new("地图 DLC 的版本、字段或内置逻辑无法验证。请核对游戏版本或恢复已验证的备份。");
}
