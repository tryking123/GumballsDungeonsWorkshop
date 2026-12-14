using System.Collections.Frozen;
using System.Text;
using Workshop.Core;

namespace Workshop.Infrastructure;

/// <summary>已绑定本次读取快照和待写内容的世界树预览。</summary>
public sealed class DlcPreview
{
    private readonly Func<string> write;
    internal byte[] Updated { get; }
    public string Summary { get; }

    internal DlcPreview(string summary, byte[] updated, Func<string> apply) =>
        (Summary, Updated, write) = (summary, updated, apply);

    public string Apply() => write();
}

/// <summary>以当前世界树位置表为准管理追加顺序、备份和只读详情，不访问玩家存档。</summary>
public sealed class DlcSession
{
    private readonly string root;
    private readonly LocalFiles files;
    private readonly DlcMount mount;
    private readonly byte[] original;
    private readonly int[] order;
    public string PackagePath { get; }
    public IReadOnlyList<DlcHero> Heroes { get; }
    public IReadOnlySet<int> Imported { get; }
    public IReadOnlyList<LocalBackup> Backups => files.Backups();
    public int MissingImages { get; }

    public static DlcSession Open(string root, string? packagePath = null) =>
        new(root, Path.GetFullPath(string.IsNullOrWhiteSpace(packagePath) ? DlcPackage.Locate() : packagePath));

    /// <summary>数据包不可用或图片冲突时，从当前文件中提取摘要匹配的端游原表。</summary>
    public static DlcPreview PreviewReset(string root)
    {
        var files = new LocalFiles(root, "talent_pos");
        var original = files.Read();
        var clean = DlcMount.RecoverBase(original);
        string summary = $"""
            目标文件  {files.Target}
            已核对端游原表摘要及工坊 DLC 标记。无需加载数据包或图片。
            将先备份当前文件，再移除工坊标记及其后的全部内容，包括后续手动修改。
            本机该安装目录的所有账号将不再显示 DLC 角色。保留图片和玩家存档。
            如需保留部分角色，请返回并载入匹配的数据包，使用备份记录恢复。
            """;
        return new DlcPreview(summary, clean, () => files.Apply(original, clean, DlcMount.CheckBase));
    }

    private DlcSession(string root, string path)
    {
        this.root = root;
        PackagePath = path;
        files = new(root, "talent_pos");
        original = files.Read();
        CheckDependencies();
        var heroes = DlcPackage.Read(path);
        Heroes = Array.AsReadOnly(heroes);
        mount = new(original, heroes);
        order = mount.Read(original);
        Imported = order.ToFrozenSet();
        MissingImages = Missing(order).Length;
    }

    private void CheckDependencies()
    {
        foreach (var (name, hash) in Dependencies)
            GameTables.Check(name, LocalFiles.ReadFile(Path.Combine(root, name)), hash);
    }

    private static readonly (string Name, string Hash)[] Dependencies =
    [
        ("src/game/ui/form/talent/UITalentMain.luac", "f519f73e3c9a826c3a44e58118100491c6800c5fa1905cf636ce767f8343524f"),
        ("src/game/logic/module/TalentM.luac", "1ca46e19404ef87a869859c4d9c6ba0ae6fbba3225d4a42f95093523e0d022c3"),
        ("layout/talent/TalentItem.csb", "613b19ddf345b71c58f6818fc0cce921aa3ebdb671083e3bf0779c252f4a6b67"),
        ("layout/talent/TalentMain.csb", "64b04277a2d7f786c2aafb27f2cf447f13989adffa358a5b215ce4d49dd39997"),
        ("fonts/simhei.ttf", "1262b1c7e537ed088e3219684fefc915f59b835cadac84869aa0551a1ab5ab9a")
    ];

    public DlcPreview Preview(IEnumerable<int> ids)
    {
        var next = order.Concat(ids).Distinct().ToArray();
        if (next.Length == order.Length) throw new InvalidOperationException("请选择尚未导入的角色。");
        return Prepare(mount.Render(next), null);
    }

    public DlcPreview PreviewRestore(LocalBackup backup) => Prepare(files.ReadBackup(backup), backup);

    public DlcPreview PreviewRepair() => Prepare(original, null, repair: true);

    private DlcImage[] Missing(int[] ids) => mount.Pictures(ids)
        .Where(image => !File.Exists(files.CheckDlcImage(image))).ToArray();

    private DlcPreview Prepare(byte[] updated, LocalBackup? backup, bool repair = false)
    {
        RequireCurrent();
        int[] next = mount.Read(updated);
        var missing = Missing(next);
        if (repair ? missing.Length == 0 : original.AsSpan().SequenceEqual(updated))
            throw new InvalidOperationException("当前没有需要应用的变更。");
        var names = Heroes.ToDictionary(h => h.Id, h => h.Camp + " · " + h.Name);
        var s = new StringBuilder();
        s.AppendLine($"目标文件  {files.Target}");
        if (backup != null) s.AppendLine($"恢复备份  {backup.Display}");
        s.AppendLine($"世界树 DLC 展示  {order.Length} → {next.Length} 名");
        s.AppendLine("本机该安装目录的所有角色共用。原有冈布奥和玩家存档保持不变。");
        s.AppendLine("展示五星、五阶证书、天赋六级和专属五级。只供查看，不能出战。");
        s.AppendLine($"新增图片 {missing.Length} 张，使用工坊专用文件名。恢复备份时保留图片。");
        if (repair) s.AppendLine("仅补齐缺失图片，世界树表保持不变。");
        foreach (int id in next.Except(order)) s.AppendLine($"＋ {names[id]}  (手游 {id})");
        foreach (int id in order.Except(next)) s.AppendLine($"－ {names[id]}  (手游 {id})");
        if (backup != null && next.Length > 0)
            s.AppendLine("恢复后的排列  " + string.Join("、", next.Select(id => names[id].Split(" · ")[1])));
        foreach (var image in missing) s.AppendLine(image.Path);
        return new DlcPreview(s.ToString(), updated, () =>
        {
            RequireCurrent();
            if (!missing.SequenceEqual(Missing(next))) throw new IOException("图片状态已变化，请刷新后重新预览。");
            if (repair)
            {
                var snapshot = files.Snapshot(original, "修复图片前");
                InstallImages();
                return snapshot;
            }
            return files.Apply(original, updated, bytes => mount.Read(bytes), backup, InstallImages);
        });

        void InstallImages()
        {
            foreach (var image in missing) files.InstallDlcImage(image);
            if (Missing(next).Length != 0) throw new IOException("图片未写入完整，请重新预览。");
            RequireCurrent();
        }
    }

    private void RequireCurrent()
    {
        if (!files.Read().AsSpan().SequenceEqual(original))
            throw new IOException("世界树配置已变化，请刷新后重新预览。");
        CheckDependencies();
    }
}
