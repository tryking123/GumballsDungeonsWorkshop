using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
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
            CreationKind.Equipment => [Open("item"), Open("equip")],
            _ => throw new InvalidDataException("不支持的作品类型。")
        };
        Dictionary<int, string> owners = [];
        if (kind == CreationKind.Skill)
        {
            var pets = new LocalFiles(root, "pet").Read();
            dependencies.Add("pet", pets);
            owners = GameTables.SkillOwners(root, pets, sources[0].Table.Bindings, out roleNames);
        }
        var native = kind == CreationKind.Equipment ? [] : sources[0].Table.Carriers.Values.ToArray();
        var replacements = native.Select(c =>
        {
            var content = sources.Select(s => s.Table.Mounted.GetValueOrDefault(c.Id)).FirstOrDefault(d => d != null);
            string prefix = Consistent(c.Id) ? "" : "⚠ 两表不一致 · ";
            if (content != null) prefix += "已挂载 " + PetSkillPicker.Name(content) + " · ";
            if (kind == CreationKind.Skill) prefix += owners.GetValueOrDefault(c.Id, "未分配") + " · ";
            return new CreationTarget(c.Id, prefix + c.Label, content == null ? null : Creation.FromJson(content.ToJson()));
        });
        var installed = kind == CreationKind.Skill ? [] : sources.SelectMany(s => s.Table.Mounted)
            .Where(pair => Creation.IsCustomItemId(pair.Key) && pair.Value.Kind == kind)
            .DistinctBy(pair => pair.Key).OrderBy(pair => pair.Key)
            .Select(pair => new CreationTarget(pair.Key, (Consistent(pair.Key) ? "" : "⚠ 两表不一致 · ") +
                ItemLabel(pair.Key, pair.Value), pair.Value)).ToArray();
        Targets = installed.Concat(replacements).ToArray();
    }

    private static string ItemLabel(int id, Creation item) => item.Equipment is { } gear
        ? $"{item.Name} · {EquipmentDesign.SlotName(gear.Slot)} · {id}"
        : $"{item.Name} · 消耗品 · {id}";

    private int GetNextItemId(string json, out Source other)
    {
        if (kind == CreationKind.Skill) throw new InvalidOperationException("请先打开道具或装备作品。");
        other = Open(kind == CreationKind.Item ? "equip" : "property");
        var occupied = sources.Append(other).SelectMany(s => s.Table.Mounted.Keys).ToHashSet();
        int count = Creation.LastCustomItemId - Creation.FirstCustomItemId + 1;
        uint digest = BinaryPrimitives.ReadUInt32BigEndian(SHA256.HashData(Encoding.UTF8.GetBytes(json)));
        int start = (int)(digest % (uint)count);
        for (int offset = 0; offset < count; offset++)
        {
            int id = Creation.FirstCustomItemId + (start + offset) % count;
            if (!occupied.Contains(id)) return id;
        }
        throw new InvalidDataException("自定义物品编号已用完。");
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
        return Preview(id, content, target, null);
    }

    public PendingEdit PreviewInstall(Creation content) => PreviewInstall(content, out _);

    public PendingEdit PreviewInstall(Creation content, out int id)
    {
        string json = content.ToJson();
        bool heartsteel = kind == CreationKind.Equipment && ItemLibrary.IsHeartsteelPreset(content);
        var existing = Targets.FirstOrDefault(t => Creation.IsCustomItemId(t.Id) && t.Mounted is { } work
            && (work.ToJson() == json || heartsteel && ItemLibrary.IsHeartsteelPreset(work)));
        if (existing != null) throw new InvalidOperationException($"此作品已登记为 {existing.Label}，可直接选用该编号。");
        if (heartsteel)
        {
            var legacy = Targets.Where(t => t.Mounted is { } work && ItemLibrary.IsHeartsteelPreset(work, legacy: true)).ToArray();
            if (legacy.Length > 1)
                throw new InvalidOperationException("已挂载多件旧版心之钢。请先选择要升级的编号，再预览更新。");
            if (legacy is [var target] && target.Mounted?.Equipment is { } previous)
            {
                id = target.Id;
                if (previous.Icon.Length > 0) content = content with { Equipment = content.Equipment! with { Icon = previous.Icon } };
                return Preview(id, content, target, null);
            }
        }
        id = GetNextItemId(json, out var other);
        return Preview(id, content, new(id, ItemLabel(id, content), null), other);
    }

    private PendingEdit Preview(int id, Creation? content, CreationTarget target, Source? other)
    {
        if (content != null && content.Kind != kind) throw new InvalidDataException("目标与作品类型不一致。");
        bool custom = kind != CreationKind.Skill && Creation.IsCustomItemId(id);
        if (custom && sources.Any(s => s.Table.Mounted.TryGetValue(id, out var work) && work.Kind != kind))
            throw new InvalidDataException("两表记录的物品类型不一致。请先恢复一致的配置再编辑此编号。");
        var summary = new StringBuilder();
        if (NeedsRuntimeUpgrade)
            summary.AppendLine("将同时修复保留的旧版迷宫技能的加载逻辑，不改动其他作品的参数和图标。");
        summary.AppendLine($"{(content == null ? "卸载" : other != null ? "新增" : "更新")}  {target.Label}");
        if (custom)
        {
            summary.AppendLine(content == null ? "移除该编号在两张配置表中的自定义行。已经结算的进度需在游戏中处理。" :
                "两张表使用同一个物品编号。写入后可在支持的携带和掉落页面按名称选择。");
            if (content?.Equipment is { GrowthRank: true } && target.Mounted?.Equipment is { GrowthRank: false })
                summary.AppendLine("为现有装备编号启用成长升星。本局已累计的生命上限将用于计算星级。");
        }
        else
        {
            summary.AppendLine("全局配置。所有引用该编号的角色和物品都会受影响。卸载恢复挂载前的行，无法撤销已结算的效果。");
            summary.AppendLine(kind == CreationKind.Skill
                ? "覆盖 1–5 级名称、描述和全部效果槽。图标与角色分配不变。其他编号或角色脚本保持原样。"
                : "覆盖道具名称、故事、使用说明、成功提示和奖励。图标、价格和获取方式不变。两张表分别写入和备份。");
        }
        if (!Consistent(id))
            summary.AppendLine("两表挂载不一致。请核对下方各表现状。本次操作将统一此编号的文案和效果。");
        if (target.Mounted?.Stack != null || content?.Stack != null)
            summary.AppendLine("此项涉及工坊内置迷宫逻辑和状态栏按钮。技能表会包含界面、图标与规则。本局计数随游戏进度保存。卸载最后一项时移除内置逻辑，建议另开一局。");

        var checks = new Dictionary<string, byte[]>(dependencies);
        if (other != null) checks.Add(other.Key, other.Bytes);
        if (custom && content == null) CustomItemReferences.RequireUnused(root, id, checks);
        content?.Validate();
        if (content != null)
            foreach (int item in CustomItemReferences.InWork(content).Distinct())
                CheckCarry(root, item, summary, checks);
        if (content?.Plan is { } plan)
            summary.AppendLine($"工坊事件规则 · {plan.Cards.Length} 张效果卡。重复项独立结算，本局的计数随迷宫进度保存。请重启游戏并新开探索。");
        var installIcon = EquipmentIconFiles.Preview(root, content?.Equipment?.Icon, summary, out bool missingIcon);

        var changes = new List<Change>();
        foreach (var s in sources)
        {
            byte[] bytes = custom && content == null && !s.Table.Mounted.ContainsKey(id) ? s.Bytes : s.Table.Change(id, content);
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
        if (changes.Count == 0 && !missingIcon) throw new InvalidOperationException("与当前配置相同，无需写入。");
        return new(summary.ToString(), () => Apply(root, changes, checks, installIcon));
    }

    internal static void CheckCarry(string root, int id, StringBuilder summary, Dictionary<string, byte[]> checks,
        string usage = "入场携带")
    {
        var items = new CreationSession(root, CreationKind.Item);
        if (Creation.IsCustomItemId(id) && items.sources[0].Table.Mounted.GetValueOrDefault(id)?.Kind == CreationKind.Equipment)
            items = new CreationSession(root, CreationKind.Equipment);
        if (!items.Consistent(id)) throw new InvalidDataException("请先修复携带道具的挂载。");
        var item = items.Targets.FirstOrDefault(t => t.Id == id)
            ?? throw new InvalidDataException("携带道具编号不受支持。");
        summary.AppendLine(usage + "  " + item.Label);
        foreach (var s in items.sources) checks[s.Key] = s.Bytes;
    }

    public static IReadOnlyList<CreationTarget> ItemChoices(string root)
    {
        if (root.Length == 0) return [];
        var item = new LocalFiles(root, "item").Read();
        var table = new CreationTable(root, "item", item);
        var mounted = ConsistentItems(root, table);
        var installed = mounted.Where(m => Creation.IsCustomItemId(m.Key)).OrderBy(m => m.Key)
            .Select(m => new CreationTarget(m.Key, ItemLabel(m.Key, m.Value), m.Value));
        var original = table.Carriers.Values.Select(c => mounted.TryGetValue(c.Id, out var work)
            ? new CreationTarget(c.Id, ItemLabel(c.Id, work), work)
            : new CreationTarget(c.Id, c.Label, null));
        return installed.Concat(original).ToArray();
    }

    internal static (byte[] Source, IReadOnlyDictionary<int, Creation> Mounted) ReadItemChoices(string root, byte[] data)
    {
        var table = new CreationTable(root, "item", data);
        return (table.Source, ConsistentItems(root, table));
    }

    private static Dictionary<int, Creation> ConsistentItems(string root, CreationTable table)
    {
        Dictionary<int, Creation> result = [];
        foreach (var group in table.Mounted.GroupBy(pair => pair.Value.Kind))
        {
            string key = group.Key == CreationKind.Equipment ? "equip" : "property";
            var counterpart = new CreationTable(root, key, new LocalFiles(root, key).Read());
            foreach (var (id, work) in group)
                if (counterpart.Mounted.GetValueOrDefault(id)?.ToJson() == work.ToJson()) result.Add(id, work);
        }
        return result;
    }

    private static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
    private static void Require(LocalFiles file, byte[] expected)
    {
        if (!file.Read().AsSpan().SequenceEqual(expected))
            throw new IOException($"{Path.GetFileName(file.Target)} 已变化，请重新读取并预览。");
    }

    internal static string Apply(string root, List<Change> changes, Dictionary<string, byte[]> checks, Action? beforeWrite = null)
        => WriteContent(root, () => ApplyLocked(root, changes, checks, beforeWrite));

    internal static string WriteContent(string root, Func<string> write)
    {
        string identity = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)).ToUpperInvariant();
        using var guard = new Mutex(false, @"Local\GumballsWorkshopContent_" + Hash(Encoding.UTF8.GetBytes(identity)));
        try
        {
            if (!guard.WaitOne(0)) throw new IOException("另一编辑窗口正在写入游戏配置，请稍后重新读取并预览。");
        }
        catch (AbandonedMutexException) { } // 拿到锁后仍须核对预览快照。
        try { return write(); }
        finally { guard.ReleaseMutex(); }
    }

    internal static void RequireDependencies(string root, Dictionary<string, byte[]> checks)
    {
        foreach (var (key, bytes) in checks) Require(new LocalFiles(root, key), bytes);
    }

    private static string ApplyLocked(string root, List<Change> changes, Dictionary<string, byte[]> checks, Action? beforeWrite)
    {
        RequireDependencies(root, checks);
        foreach (var c in changes) Require(c.File, c.Before);
        beforeWrite?.Invoke();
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
        return changes.Count == 0 ? "仅补齐装备图标，配置表未写入。" : paths;
    }

    private static void CheckDraftPath(string path)
    {
        if (!Path.GetExtension(path).Equals(".json", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("请选择 .json 作品文件。");
    }

    /// <summary>打开示例草稿。相邻模板的图标优先，便携版可使用内置图标。</summary>
    public static Creation Example(bool linked)
    {
        var bundled = BuiltInTemplates.LinkedSkill();
        var passive = Creation.NewStackSkill();
        var example = linked ? bundled : passive with { Stack = passive.Stack! with { Icon = bundled.Stack!.Icon } };
        string file = linked ? BuiltInTemplates.LinkedSkillFile : "剑心犹在.json";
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
                if (slash != null && saved.Slash is { Icon.Length: > 0 } active) slash = slash with { Icon = active.Icon };
                return example with { Stack = stack with { Icon = saved.Icon.Length > 0 ? saved.Icon : stack.Icon, Slash = slash } };
            }
            if (repository) break;
        }
        return example;
    }

    public static Creation LoadDraft(string path)
    {
        CheckDraftPath(path);
        using var stream = File.OpenRead(path);
        return ReadDraft(stream);
    }

    /// <summary>技能方案只允许在编辑器中打开。旧版技能、道具与装备仍走各自的校验。</summary>
    public static (SkillPlan? Plan, Creation? Draft) OpenDocument(string path) => ReadDocument(path, false);

    public static SkillCard[] ImportEffects(string path)
    {
        var (plan, draft) = ReadDocument(path, true);
        var source = plan ?? SkillPlan.FromCreation(draft!);
        source.Validate();
        if (source.Cards.Length == 0) throw new InvalidDataException("所选方案没有效果。");
        return source.Cards;
    }

    private static (SkillPlan? Plan, Creation? Draft) ReadDocument(string path, bool allowDesignReply)
    {
        CheckDraftPath(path);
        using var stream = File.OpenRead(path);
        if (stream.Length > SkillPlan.MaxBytes) throw new InvalidDataException("方案文件不能超过 2 MiB。");
        using var reader = new StreamReader(stream, new UTF8Encoding(false, true));
        string json = reader.ReadToEnd();
        try
        {
            using var document = JsonDocument.Parse(json, new() { MaxDepth = 6 });
            var root = document.RootElement;
            if (allowDesignReply && root.ValueKind == JsonValueKind.Object && root.TryGetProperty("message", out _))
                return (CardDesign.Read(json, null).Plan ?? throw new InvalidDataException("该响应没有技能方案。"), null);
            if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("cards", out _))
                return (SkillPlan.FromJson(json), null);
            return (null, Creation.FromJson(json));
        }
        catch (JsonException ex) { throw new InvalidDataException("请选择有效的工坊 JSON 文件。", ex); }
    }

    public static void SavePlan(string path, SkillPlan plan)
    {
        CheckDraftPath(path);
        var data = Encoding.UTF8.GetBytes(plan.ToJson());
        if (data.Length > SkillPlan.MaxBytes) throw new InvalidDataException("完整方案超过 2 MiB，请拆分后保存。");
        bool replace = File.Exists(path);
        if (replace && OpenDocument(path).Plan == null)
            throw new InvalidDataException("只能覆盖已有的技能方案，请换一个文件名。");
        WriteDraft(path, data, replace);
    }

    internal static Creation ReadDraft(Stream stream)
    {
        if (stream.Length > Creation.MaxDraftBytes) throw new InvalidDataException("作品文件不能超过 384 KiB。");
        using var reader = new StreamReader(stream, new UTF8Encoding(false, true), leaveOpen: true);
        return Creation.FromJson(reader.ReadToEnd());
    }

    public static void SaveDraft(string path, Creation content)
    {
        CheckDraftPath(path);
        byte[] data = Encoding.UTF8.GetBytes(content.ToJson());
        bool replace = File.Exists(path);
        if (replace) _ = LoadDraft(path); // 禁止覆盖游戏或其他应用的 JSON。
        WriteDraft(path, data, replace);
    }

    private static void WriteDraft(string path, byte[] data, bool replace)
    {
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
