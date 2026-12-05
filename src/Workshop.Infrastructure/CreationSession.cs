using System.Security.Cryptography;
using System.Text;
using Workshop.Core;

namespace Workshop.Infrastructure;

public sealed record CreationTarget(int Id, string Label, Creation? Mounted);

/// <summary>作品默认离线保存。只有明确选择目标并确认预览后才使用原有文件事务。</summary>
public sealed class CreationSession
{
    private sealed record Source(string Key, LocalFiles File, byte[] Bytes, CreationTable Table);
    internal sealed record Change(string Key, LocalFiles File, byte[] Before, byte[] Bytes);
    private readonly string root;
    private readonly CreationKind kind;
    private readonly Source[] sources;
    private readonly Dictionary<string, byte[]> dependencies = [];
    private readonly Dictionary<int, string> roleNames = [];
    public string TargetPath => string.Join("\n", sources.Select(s => s.File.Target));
    public IReadOnlyList<CreationTarget> Targets { get; }
    public bool NeedsRuntimeUpgrade => sources[0].Table.NeedsRuntimeUpgrade;

    public CreationSession(string root, CreationKind kind)
    {
        this.root = root;
        this.kind = kind;
        sources = kind switch
        {
            CreationKind.Skill => [Open("skill")],
            CreationKind.Item => [Open("item"), Open("property")],
            _ => throw new InvalidDataException("不支持的作品类型。")
        };
        Dictionary<int, string> owners = [];
        if (kind == CreationKind.Skill)
        {
            var pets = new LocalFiles(root, "pet").Read();
            dependencies.Add("pet", pets);
            owners = GameTables.SkillOwners(root, pets, sources[0].Table.Bindings, out roleNames);
        }
        Targets = sources[0].Table.Carriers.Values.Select(c =>
        {
            var content = sources.Select(s => s.Table.Mounted.GetValueOrDefault(c.Id)).FirstOrDefault(d => d != null);
            string prefix = Consistent(c.Id) ? "" : "⚠ 两表不一致 · ";
            if (content != null) prefix += "已挂载 " + PetSkillPicker.Name(content) + " · ";
            if (kind == CreationKind.Skill) prefix += owners.GetValueOrDefault(c.Id, "未分配") + " · ";
            return new CreationTarget(c.Id, prefix + c.Label, content == null ? null : Creation.FromJson(content.ToJson()));
        }).ToArray();
    }

    private Source Open(string key)
    {
        var file = new LocalFiles(root, key);
        byte[] bytes = file.Read();
        return new(key, file, bytes, new CreationTable(root, key, bytes));
    }

    private bool Consistent(int id) => sources.Select(s => s.Table.Mounted.GetValueOrDefault(id)?.ToJson())
        .Distinct().Count() == 1;

    /// <summary>按已验证的挂载记录修复共享逻辑。忽略尚未保存的表单，复用普通挂载的备份及并发检查。</summary>
    public PendingEdit PreviewRuntimeUpgrade()
    {
        var s = sources[0];
        byte[] bytes = s.Table.UpgradeRuntime();
        var next = new CreationTable(root, s.Key, bytes);
        if (next.NeedsRuntimeUpgrade || !next.Source.AsSpan().SequenceEqual(s.Table.Source)
            || !Same(s.Table.Mounted, next.Mounted) || !Same(s.Table.Bindings, next.Bindings))
            throw new InvalidDataException("无法确认修复后的配置与原作品一致，已停止。");
        var shared = Targets.Where(t => t.Mounted?.Stack != null).Select(t => "全局  " + t.Label);
        var personal = s.Table.Bindings.OrderBy(p => p.Key)
            .Select(p => $"角色  {roleNames[p.Key]}  →  {PetSkillPicker.Name(p.Value)}");
        string list = string.Join("\n", shared.Concat(personal));
        string summary = $"更新迷宫技能加载和连斩结算\n{list}\n\n连斩在施放当回合显示击杀结果，无需再操作地板或物品。"
            + "右上角和魔法书特殊页共用本层次数。单独的被动仍保持原样。"
            + "保留角色绑定、编号、全部技能参数和图标，不写入草稿或存档。重启游戏后生效。"
            + $"\n\n{s.File.Target}\nSHA-256\n{Hash(s.Bytes)}\n→ {Hash(bytes)}";
        return new(summary, () => Apply(root, [new(s.Key, s.File, s.Bytes, bytes)], dependencies));

        static bool Same(Dictionary<int, Creation> a, Dictionary<int, Creation> b)
            => a.Count == b.Count && a.All(m => b.GetValueOrDefault(m.Key)?.ToJson() == m.Value.ToJson());
    }

    /// <summary>将同名连斩的角色绑定与指定全局技能一起更新，在一次技能表事务中提交。</summary>
    public PendingEdit PreviewSkillMerge(int id, Creation content)
    {
        if (kind != CreationKind.Skill) throw new InvalidOperationException("当前不是技能表。");
        var s = sources[0];
        byte[] bytes = s.Table.Merge(id, content);
        var next = new CreationTable(root, s.Key, bytes);
        if (s.Bytes.AsSpan().SequenceEqual(bytes)) throw new InvalidOperationException("已经是该版本，无需写入。");
        var summary = new StringBuilder();
        summary.AppendLine($"全局编号 {id} · {SkillLibrary.Label(s.Table.Mounted[id])} → {SkillLibrary.Label(content)}");
        summary.AppendLine("引用该编号的角色和物品都会使用新版。已绑定同名连斩的角色如下。");
        foreach (var (role, work) in next.Bindings.OrderBy(p => p.Key))
            if (work.ToJson() == content.ToJson())
                summary.AppendLine($"{roleNames[role]}  {SkillLibrary.Label(s.Table.Bindings[role])} → {id}");
        summary.AppendLine("同队只生效一次。续局时合并旧个人编号，叠层、剑气和最深楼层取最高值，保留所有已用楼层。其他本地草稿不变。");
        summary.AppendLine($"\n{PetSkillPicker.Hint(content)}\n\n{s.File.Target}\nSHA-256\n{Hash(s.Bytes)}\n→ {Hash(bytes)}");
        return new(summary.ToString(), () => Apply(root, [new(s.Key, s.File, s.Bytes, bytes)], dependencies));
    }

    public PendingEdit Preview(int id, Creation? content)
    {
        var target = Targets.FirstOrDefault(t => t.Id == id)
            ?? throw new InvalidDataException("请选择列表中的挂载目标。");
        if (content != null && content.Kind != kind) throw new InvalidDataException("目标与作品类型不一致。");
        var summary = new StringBuilder();
        if (NeedsRuntimeUpgrade)
            summary.AppendLine("将同时修复保留的旧版迷宫技能的加载逻辑，不改动其他作品的参数和图标。");
        summary.AppendLine($"{(content == null ? "卸载" : "挂载")}  {target.Label}");
        summary.AppendLine("全局配置。所有引用该编号的角色和物品都会受影响。卸载恢复挂载前的行，无法撤销已结算的效果。");
        summary.AppendLine(kind == CreationKind.Skill
            ? "覆盖 1–5 级名称、描述和全部效果槽。图标与角色分配不变。其他编号或角色脚本保持原样。"
            : "覆盖道具名称、故事、使用说明、成功提示和奖励。图标、价格和获取方式不变。两张表分别写入和备份。");
        if (!Consistent(id))
            summary.AppendLine("两表挂载不一致。请核对下方各表现状。本次操作将统一此编号的文案和效果。");
        if (target.Mounted?.Stack != null || content?.Stack != null)
            summary.AppendLine("此项涉及工坊内置迷宫逻辑和状态栏按钮。技能表会包含界面、图标与规则。本局计数随游戏进度保存。卸载最后一项时移除内置逻辑，建议另开一局。");

        var checks = new Dictionary<string, byte[]>(dependencies);
        content?.Validate();
        if (content?.Effects.FirstOrDefault(e => e.Code == "carry") is { } carry)
            CheckCarry(root, carry.ItemId, summary, checks);

        var changes = new List<Change>();
        foreach (var s in sources)
        {
            byte[] bytes = s.Table.Change(id, content);
            if (s.Bytes.AsSpan().SequenceEqual(bytes))
            {
                checks.Add(s.Key, s.Bytes);
                summary.AppendLine($"\n{s.Key}.luac 保持不变。");
                continue;
            }
            var next = new CreationTable(root, s.Key, bytes);
            changes.Add(new(s.Key, s.File, s.Bytes, bytes));
            summary.AppendLine($"\n{s.File.Target}\nSHA-256\n{Hash(s.Bytes)}\n→ {Hash(bytes)}");
            summary.AppendLine($"\n当前\n{s.Table.Describe(id)}\n\n写入后\n{next.Describe(id)}");
        }
        if (changes.Count == 0) throw new InvalidOperationException("与当前配置相同，无需写入。");
        return new(summary.ToString(), () => Apply(root, changes, checks));
    }

    internal static void CheckCarry(string root, int id, StringBuilder summary, Dictionary<string, byte[]> checks)
    {
        var items = new CreationSession(root, CreationKind.Item);
        if (!items.Consistent(id)) throw new InvalidDataException("请先修复携带道具的挂载。");
        var item = items.Targets.FirstOrDefault(t => t.Id == id)
            ?? throw new InvalidDataException("携带道具编号不受支持。");
        summary.AppendLine("入场携带  " + item.Label + "。更改或卸载该道具后，仍携带同一编号。");
        foreach (var s in items.sources) checks[s.Key] = s.Bytes;
    }

    private static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
    private static void Require(LocalFiles file, byte[] expected)
    {
        if (!file.Read().AsSpan().SequenceEqual(expected))
            throw new IOException($"{Path.GetFileName(file.Target)} 已变化，请重新读取并预览。");
    }

    internal static string Apply(string root, List<Change> changes, Dictionary<string, byte[]> checks)
    {
        foreach (var (key, bytes) in checks) Require(new LocalFiles(root, key), bytes);
        foreach (var c in changes) Require(c.File, c.Before);
        var completed = new List<(Change Change, string Backup)>();
        void Validate(Change c, byte[] staged)
        {
            if (c.Key != "pet") _ = new CreationTable(root, c.Key, staged);
            else if (!GameTables.Open(root, "pet", staged).Render().AsSpan().SequenceEqual(staged))
                throw new InvalidDataException("冈布奥表复读校验失败。");
        }
        foreach (var c in changes)
        {
            try
            {
                string path = c.File.Apply(c.Before, c.Bytes, data => Validate(c, data));
                completed.Add((c, path));
            }
            catch (Exception error) when (completed.Count > 0)
            {
                // 第二张表未写入、第一张仍是本次结果时才回退。保留并发变更或不明现场。
                var (first, backup) = completed[0];
                string status;
                try
                {
                    Require(c.File, c.Before);
                    first.File.Apply(first.Bytes, first.Before, data => Validate(first, data),
                        new LocalBackup("挂载前", backup));
                    status = "已还原第一张表。";
                }
                catch (Exception rollback) { status = "无法自动还原，请核对两表后再启动游戏。\n" + rollback.Message; }
                throw new IOException($"{status}\n第一张表备份  {backup}\n{error.Message}", error);
            }
        }
        string paths = string.Join("\n", completed.Select(p => p.Backup));
        try
        {
            foreach (var c in changes) Require(c.File, c.Bytes);
            foreach (var (key, bytes) in checks) Require(new LocalFiles(root, key), bytes);
        }
        catch (Exception error) { throw new IOException($"写入后校验失败，请先核对配置。备份\n{paths}\n{error.Message}", error); }
        return paths;
    }

    private static void CheckDraftPath(string path)
    {
        if (!Path.GetExtension(path).Equals(".json", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("请选择 .json 作品文件。");
    }

    /// <summary>示例参数来自工坊，只从相邻个人模板补入图标。发布包无需分发用户素材。</summary>
    public static Creation Example(bool linked)
    {
        var example = linked ? Creation.NewLinkedSkill() : Creation.NewStackSkill();
        string file = linked ? "剑心犹在＋无敌斩.json" : "剑心犹在.json";
        var app = new DirectoryInfo(AppContext.BaseDirectory);
        for (DirectoryInfo? dir = app; dir != null; dir = dir.Parent)
        {
            bool repository = File.Exists(Path.Combine(dir.FullName, "Workshop.slnx"));
            if (dir != app && !repository) continue;
            var path = Path.Combine(dir.FullName, "templates", "gumballs", file);
            if (File.Exists(path))
            {
                var stack = example.Stack!;
                var saved = LoadDraft(path).Stack;
                if (saved == null || saved.Active != null) return example;
                var slash = stack.Slash;
                if (slash != null && saved.Slash != null) slash = slash with { Icon = saved.Slash.Icon };
                return example with { Stack = stack with { Icon = saved.Icon, Slash = slash } };
            }
            if (repository) break;
        }
        return example;
    }

    public static Creation LoadDraft(string path)
    {
        CheckDraftPath(path);
        using var stream = File.OpenRead(path);
        if (stream.Length > Creation.MaxDraftBytes) throw new InvalidDataException("作品文件不能超过 384 KiB。");
        using var reader = new StreamReader(stream, new UTF8Encoding(false, true));
        return Creation.FromJson(reader.ReadToEnd());
    }

    public static void SaveDraft(string path, Creation content)
    {
        CheckDraftPath(path);
        byte[] data = Encoding.UTF8.GetBytes(content.ToJson());
        bool replace = File.Exists(path);
        if (replace) _ = LoadDraft(path); // 禁止覆盖游戏或其他应用的 JSON。
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        var file = new FileStream(temp, FileMode.CreateNew);
        try
        {
            using (file)
            {
                file.Write(data);
                file.Flush(true);
            }
            File.Move(temp, path, replace);
        }
        finally { File.Delete(temp); }
    }
}
