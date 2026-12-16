using System.Collections.Frozen;
using System.Text;
using Workshop.Core;

namespace Workshop.Infrastructure;

/// <summary>已绑定本次读取快照和待写内容的 DLC 预览。</summary>
public sealed class DlcPreview
{
    private readonly string operation;
    private readonly Func<string> write;
    internal byte[] Updated { get; }
    public string Summary { get; }

    internal DlcPreview(string operation, string summary, byte[] updated, Func<string> apply) =>
        (this.operation, Summary, Updated, write) = (operation, summary, updated, apply);

    public string Apply() => DlcLog.Run($"{operation} · 写入并复核", write);
}

/// <summary>以当前世界树位置表为准管理队伍挂载、编辑及恢复。工坊不直接编辑玩家档。</summary>
public sealed class DlcSession
{
    private readonly string root;
    private readonly LocalFiles files;
    private readonly DlcMount mount;
    private readonly byte[] original;
    private readonly byte[] skills;
    private readonly byte[] pets;
    private readonly int[] order;
    private readonly DlcRole[] roles;
    public bool NeedsUpgrade => DlcMount.Version(original) is 1 or 2;
    public string EffectScope(DlcHero hero) => (roles.FirstOrDefault(r => r.Id == hero.Id) ?? DlcRole.Default(hero)).Scope(hero);
    public string PackagePath { get; }
    public IReadOnlyList<DlcHero> Heroes { get; }
    public IReadOnlySet<int> Imported { get; }
    public IReadOnlyList<LocalBackup> Backups => DlcLog.Run("读取备份列表", files.Backups);
    public int MissingImages { get; }

    public static DlcSession Open(string root, string? packagePath = null) => new(root, packagePath);

    public static bool HasRoster(string root) =>
        new LocalFiles(root, "talent_pos").Read().AsSpan().IndexOf("--[[WSDLC"u8) >= 0;

    /// <summary>数据包不可用或图片冲突时，从当前文件中提取摘要匹配的端游原表。</summary>
    public static DlcPreview PreviewReset(string root) => DlcLog.Run("预览恢复端游原表", () =>
    {
        var files = new LocalFiles(root, "talent_pos");
        var original = files.Read();
        var clean = DlcMount.RecoverBase(original);
        string summary = $"""
            目标文件  {files.Target}
            已核对端游原表摘要及工坊 DLC 标记。无需加载数据包或图片。
            将先备份当前文件，再移除工坊标记及其后的全部内容，包括后续手动修改。
            此安装下的所有账号将移除 DLC 队员及挂树效果。请先完成探索、换回原版队伍并备份进度。
            仅恢复配置，保留图片，不回退游戏内已结算的进度。
            如需保留部分角色，请返回并载入匹配的数据包，使用备份记录恢复。
            """;
        return new DlcPreview("恢复端游原表", summary, clean, () => files.Apply(original, clean, DlcMount.CheckBase));
    });

    internal DlcSession(string root, string? path, byte[]? current = null)
    {
        this.root = root;
        string stage = "定位数据包";
        try
        {
            PackagePath = Path.GetFullPath(string.IsNullOrWhiteSpace(path) ? DlcPackage.Locate() : path);
            stage = "校验 Steam 安装和构建";
            files = new(root, "talent_pos");
            stage = "读取世界树位置表";
            original = current ?? files.Read();
            stage = "校验角色、技能及依赖文件";
            skills = GameTables.Dependency(root, "skill");
            pets = GameTables.Dependency(root, "pet");
            CheckDependencies();
            stage = "校验世界树数据包";
            var heroes = DlcPackage.Read(PackagePath);
            stage = "计算满培养属性";
            var trained = heroes.Select(DlcTraining.Train).ToArray();
            Heroes = Array.AsReadOnly(trained);
            stage = "核对世界树名单及脚本";
            mount = new(root, original, heroes, trained);
            roles = mount.Read(original);
            order = roles.Select(r => r.Id).ToArray();
            Imported = order.ToFrozenSet();
            stage = "核对 DLC 图片";
            MissingImages = Missing(order).Length;
        }
        catch (Exception ex)
        {
            DlcLog.Failed(stage, ex);
            throw;
        }
        string format = order.Length == 0 ? "原表" : $"世界树 WSDLC{DlcMount.Version(original)}";
        string directory = Path.GetDirectoryName(PackagePath)!;
        string source = directory.Equals(OnlineUpdates.DlcDirectory, StringComparison.OrdinalIgnoreCase) ? "下载目录" :
            directory.Equals(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory), StringComparison.OrdinalIgnoreCase)
                ? "程序目录" : "其他目录";
        DlcLog.Record($"读取成功 · Steam 构建 {LocalFiles.Build} · 数据包 {source} {Heroes.Count} 名 · {format} · " +
            $"已导入 {order.Length} 名 · 缺图 {MissingImages} 张" + (order.Length == 0 ? "" : $" · 编号 {string.Join(",", order)}"));
    }

    private void CheckDependencies()
    {
        foreach (var (name, hash) in Dependencies)
            GameTables.Check(name, LocalFiles.ReadFile(Path.Combine(root, name)), hash);
    }

    private static readonly (string Name, string Hash)[] Dependencies =
    [
        ("src/game/formula/CALC_CERTIFICATE_EXTRA_PROPS.luac", "19ccc3ef5a5e604b4e1beb33c1b0391fbe8659910f70731f05f1659bfa463271"),
        ("src/game/formula/CALC_USER_ATTACK.luac", "5a24be3d472fe7eba0a8e20e93059bf694b254816ce34a56b67b50867a46457d"),
        ("src/game/formula/CALC_USER_MAGIC.luac", "9cbf46e0ff30463351a160f4ef33df00d87c41e74aa37ed718c0307a0994c456"),
        ("src/game/csv/bonus.luac", "501574817030551bfdd9c6d143fa9420a83973e8794577e93a8c9efa6a3b3396"),
        ("src/game/csv/combat_status.luac", "d5fb1e1246e5aff1f4581fa7f1c6f5a958e87e66f49e4634ca2f7d80f53063b4"),
        ("src/game/csv/dungeon_attrib.luac", "de900f36e83217d194c505b443e16bb582e3b71a8a6271a1f18ae11d86ba308a"),
        ("src/game/csv/monster_assist.luac", "94007ed8e149ec7c666ba09d520e1774bc4eaa1d579e5927360deb7f069722d5"),
        ("src/game/csv/shape_change.luac", "a1997ec9b07412156ca7ac31889db32718105bbe250237152ae42b1a90b9a8f7"),
        ("src/game/csv/spell.luac", "0a747939d0ee7913164dae6dde5679237780d93608366065c1700966e09b5172"),
        ("src/game/csv/summon.luac", "3633dceaadc32f133d0b7755bb828c7f9de3718b10e62501af93b52c9c58f2b7"),
        ("src/game/formula/CALC_ASSIST_PROP_434.luac", "d24152a78dd60775322e5931f4b78cff0bb0854c73e6718d5d2384678aa5523b"),
        ("src/game/formula/CALC_ASSIST_PROP_435.luac", "45a6d13109e10438c5cc581bb1330c6d66beddf8698d0cd3cf0a623c8e169cf0"),
        ("src/game/formula/CALC_ASSIST_PROP_436.luac", "6a870abe8a4b4324d267d55214f05b3a315388f34ad8b70c757a776c6d2a29a6"),
        ("src/game/formula/CALC_BIG_DIVISION.luac", "4c161a122f6cae3d3a57c4fd5890a9b42d4bd3ae03a8b30caf907cb85a58ea72"),
        ("src/game/formula/CALC_EDEN_ENERGY_MAX_AMOUNT.luac", "adeb1dc8f648f326a3021315c9d34008d5f99a675291000d200e336b775f3979"),
        ("src/game/formula/CALC_ENTER_ITEM_ID.luac", "d6833f0c8355134dfe7d0d727f295fc285b604c989c16d2d6db95ff2f2fb0332"),
        ("src/game/formula/CALC_SATELLITE_MAX_LEVEL.luac", "9ccc295cf4d717b1fb18c970252c8f5c93628c2d11f6baddcc5e199325c37041"),
        ("src/game/formula/CALC_SINGLE_PET_ABILITY.luac", "e994ed46337fc163b831971971371846152d15314d150d25e3db25e1c5d96502"),
        ("src/game/formula/CAN_APPLY_SKILL.luac", "1758cbee31000f5e98bb427ea291e3269783a4aca9b42b38d7de8c2b7c33387d"),
        ("src/game/logic/module/CareerM.luac", "e3e29573996519743e09e461ce5c7eb1a7158333345acae9edf4b05c9465a0f4"),
        ("src/game/logic/module/DungeonM.luac", "1ae2b7799d6ed12987efc04e269043624d9ae1f0116de79968793889a7336241"),
        ("src/game/logic/module/DungeonAreaM.luac", "3533596083ca69a6cef8137a380f39ab564a97532dc1e18faf57ecc289d7db88"),
        ("src/game/csv/dungeon_area.luac", "f8db74d7fdb164a47a48f4c8fd1bc40ebb808480e1c9c110eadf6723f4f2b36c"),
        ("src/game/logic/module/DungeonServiceM.luac", "4a846d680a7a9dcb42ac9b297be69efcb5c3a8d1c8f463dc0d2d3850f88e6934"),
        ("src/game/logic/module/FleetM.luac", "507bc2212555a109d8e467236040629bb77aa098968d5a8a4c2bf056edb797cc"),
        ("src/game/logic/module/SkyCloneM.luac", "7dfd60309c421b1e302522cd398d1a0da4d9cabc15017ffac75f4371e21913b8"),
        ("src/game/logic/module/skill/acc_prop.luac", "fb1099e748467228f81c018aa6d60e2eaa920eb20cd13cab96b7563be72459e8"),
        ("src/game/logic/module/skill/blade_storm.luac", "58c95337db5b7cb66345b19d4c517b9ec01f527f11519da143a788514c1f43b3"),
        ("src/game/logic/module/skill/bonus.luac", "6d5c458dcf60cbdca52f6ee918138ea66aa385fcb9a989b7a8aae0ee0abbc3be"),
        ("src/game/logic/module/skill/call_summon.luac", "0a97f8b365a21d0e4b7747382f1e979a05683b15c63da97582387ee5db5a7ec0"),
        ("src/game/logic/module/skill/common_status.luac", "e2e1ac78c52f79359d281847008aa358a37de424c2f78ebc01a015a37afbb1ea"),
        ("src/game/logic/module/skill/cure.luac", "c3f6ac4ae26e5a937f8b5270b189251e33fe003b9520f302dbb4df090fd991a9"),
        ("src/game/logic/module/skill/damage_by_attrib.luac", "a0cb691ba6de1aad0e13eb7acd80a1d32c150baced693c1cb9e8b521716ff741"),
        ("src/game/logic/module/skill/global_damage.luac", "32f9f3097ae66238f6754ef0e7e54b65132fd5cbaa319e85765f207168a7375a"),
        ("src/game/logic/module/skill/global_weaken.luac", "14001968e315ac11bfc48076309de6693c7de998ec8ab279ffadaadad4a7046a"),
        ("src/game/logic/module/skill/hull_state.luac", "879fcd493c0a3aa9bbffd29cb3a34c58279597cec2f6628a329d076be0159bb5"),
        ("src/game/logic/module/skill/shape_change.luac", "a508b436124528f665ed9336dceac258668a10f46f3637674c01ae65013401d1"),
        ("src/game/logic/module/skill/skill_level_status4.luac", "cb1dc946c880b42fa4766cb4a233f7d2fff6353edd1651525610ae9a995ddd70"),
        ("src/game/logic/module/skill/slime_status.luac", "3f1a7ceeaf3575a556d7f44411384eb54682995ce211736088f96728621f41bc"),
        ("src/game/logic/module/skill/stone_skin.luac", "5e75c8fe3e912dede6353c5a67ad609698c846345c6cfa247a11504f4fe589a9"),
        ("src/game/logic/module/FormulaM.luac", "9c17b49c3e5046f82e3d81e5e19e77522d50bd2afd7f585e7772e739d376a09a"),
        ("src/game/logic/module/HeadIconM.luac", "b6194e892ece924ae00180a623a0fe8b41c70a68588e670ac23081fa9d3266c3"),
        ("src/game/logic/clone/Pet.luac", "d069319571c3c8a4f994404ef51b4230cb9eec79ed8f5f41de545816cd7267c7"),
        ("src/game/logic/clone/User.luac", "d0bc6e7dc271dd74f26c78eccf60ffb376b72c9733f469bb59f8d5affe380d86"),
        ("src/game/logic/module/CampM.luac", "fa7b0b0cadf7f855319dec29947fa737952c07270817efc55f267b13c0c1517e"),
        ("src/game/logic/module/DataManageM.luac", "636c9c2c1030f0375f26a717a98e65520e7a9ec77892576dfc7a7631e6f6cbac"),
        ("src/game/logic/module/EquipM.luac", "2bfc0da6347e7d8aada5c610f4dd7d3ce036d87ab2574b687fec7dc6e64bb5da"),
        ("src/game/logic/module/LictorM.luac", "130818b650c4ad66079cfeb0fbfb32e3045d9d1fabaf12c9d6c7d61ed17a1374"),
        ("src/game/logic/module/ME.luac", "f833735173a99e3cd7591e7fb361994556e883ec82bf3b6c16aef3948ca8f1a3"),
        ("src/game/logic/module/PetM.luac", "f453108ea570bb40aaea480228e236c003d8ace8bacf16f7e01f1642848d0510"),
        ("src/game/logic/module/PropM.luac", "f0609f37461aa65c77128140499250f631ae01621a8a9311b505076c8a13682e"),
        ("src/game/logic/module/SkillM.luac", "e0cebe1c5bfc5ba8e8b6f0c48565a2ef724324f9bf6340f5c797dabe8461454f"),
        ("src/game/logic/module/SlimeSkillM.luac", "61cb763e132277dd878cd3c6c7384c72aaed821b59d06a351caf2611e2a7286a"),
        ("src/game/formula/CALC_FINAL_SKILL.luac", "79756b2870689dffacac6e522672b0d54b1d133db8683b9529b9d158244de8c1"),
        ("src/game/operation/cmd_activate_pet.luac", "512b4ad3cee46fd7b9e217f2cfa6d7d398d7d3df7b02872bb93cd2fc6b449b3b"),
        ("src/game/operation/cmd_start_dungeon.luac", "580fe4d3da97892fad7cd1a44d27985ab727ffa3ffc446675e8e7ba1a0be7779"),
        ("src/game/ui/form/hero/UIHeroMain.luac", "89028643be69d747f135adc314cfee353fe7f438bb0686d65639de714c39e0f9"),
        ("src/game/ui/module/hero/HeroDisplay.luac", "bc71d3b059d89061599334369c9bf1734f5cc762e2c57507f5e882e84dbb81f3"),
        ("src/game/ui/base/util/IconPath.luac", "4d7c45a72888115da930c9e1fda001c23789c6782db8603caec15c4af8f90c24"),
        ("src/game/csv/pet_model.luac", "fdbcb5e670b7eb0eeb2a0ea4369a5fc8eb32f0a925e6016016f4dc89d0b13bea"),
        ("src/game/csv/prop.luac", "f2f56340161ac128d8eadf03710407422d84d137ab2ca9571cbcf0f8a6d1a618"),
        ("src/game/csv/slime_skill.luac", "e3c069d5d7fbf1c04c4ecc6844452c23e1d32a51b56752b25af77b67aba291cf"),
        ("src/game/ui/form/talent/UITalentMain.luac", "f519f73e3c9a826c3a44e58118100491c6800c5fa1905cf636ce767f8343524f"),
        ("src/game/logic/module/TalentM.luac", "1ca46e19404ef87a869859c4d9c6ba0ae6fbba3225d4a42f95093523e0d022c3"),
        ("layout/talent/TalentItem.csb", "613b19ddf345b71c58f6818fc0cce921aa3ebdb671083e3bf0779c252f4a6b67"),
        ("layout/talent/TalentMain.csb", "64b04277a2d7f786c2aafb27f2cf447f13989adffa358a5b215ce4d49dd39997"),
        ("fonts/simhei.ttf", "1262b1c7e537ed088e3219684fefc915f59b835cadac84869aa0551a1ab5ab9a")
    ];

    public DlcPreview Preview(IEnumerable<int> ids)
    {
        string operation = NeedsUpgrade ? "升级世界树名单" : "导入";
        return DlcLog.Run("预览" + operation, () =>
        {
            var current = NeedsUpgrade ? roles.Select(mount.Upgrade) : roles;
            var next = current.Concat(ids.Except(order).Select(mount.Default)).ToArray();
            if (next.Length == order.Length && !NeedsUpgrade) throw new InvalidOperationException("请选择尚未导入的角色。");
            return Prepare(operation, mount.Render(next), null);
        });
    }

    internal EditTable Editor()
    {
        if (roles.Length == 0) throw new InvalidDataException("请先在“DLC 导入”中添加冈布奥。");
        if (NeedsUpgrade) throw new InvalidDataException("请先在“DLC 导入”中点“预览升级”，补齐旧名单的培养属性。");
        return mount.Editor(roles);
    }

    internal DlcPreview PreviewEdit(byte[] updated) =>
        DlcLog.Run("预览编辑", () => Prepare("编辑", updated, null));

    public DlcPreview PreviewRestore(LocalBackup backup) =>
        DlcLog.Run("预览恢复备份", () => Prepare("恢复备份", files.ReadBackup(backup), backup));

    public DlcPreview PreviewRepair() =>
        DlcLog.Run("预览修复图片", () => Prepare("修复图片", original, null, repair: true));

    private DlcImage[] Missing(int[] ids) => mount.Pictures(ids)
        .Where(image => !File.Exists(files.CheckDlcImage(image))).ToArray();

    private DlcPreview Prepare(string operation, byte[] updated, LocalBackup? backup, bool repair = false)
    {
        RequireCurrent();
        var incoming = mount.Read(updated);
        var next = incoming.Select(r => r.Id).ToArray();
        int version = DlcMount.Version(updated);
        bool upgrade = NeedsUpgrade && version == 3 && backup == null;
        var missing = Missing(next);
        if (repair ? missing.Length == 0 : original.AsSpan().SequenceEqual(updated))
            throw new InvalidOperationException("当前没有需要应用的变更。");
        var names = Heroes.ToDictionary(h => h.Id, h => h.Camp + " · " + h.Name);
        var s = new StringBuilder();
        s.AppendLine($"目标文件  {files.Target}");
        if (backup != null) s.AppendLine($"恢复备份  {backup.Display}");
        s.AppendLine($"世界树 DLC  {order.Length} → {next.Length} 名，影响此安装下的所有账号。");
        if (version == 1) s.AppendLine("旧版图鉴仅供查看，无法出战、编辑或挂树。");
        else if (version == 2) s.AppendLine("旧版队员未补齐培养属性。请在“DLC 导入”中预览升级。");
        else if (next.Length > 0)
        {
            if (upgrade) s.AppendLine($"升级原有 {order.Length} 名队员。四项属性中仍等于旧默认值的将补齐培养，其余数值及技能、阵营、主系、挂树设置保留。");
            s.AppendLine("默认五星，直接计入满喂食、五阶装备和五阶证书的加成，无需喂食。下列属性不含出战天赋，游戏详情另列固定加成。");
            s.AppendLine("挂树天赋默认开启，无需出战，仍受阵营、地图或模式限制。与手游不同的效果请看下方逐项说明。");
            s.AppendLine("仅有签到、扫荡、开罐等奖励或解锁用途的默认天赋不生效，不影响角色专属技能。");
            s.AppendLine("游戏保存时会记录 DLC 队伍和主战职业。实际战斗、续局和结算请在独立档核对。");
        }
        if (!repair) s.AppendLine("请先备份进度，结束探索后再变更。移除队员前请换回原版队伍。恢复配置不会回退进度。");
        s.AppendLine($"新增图片 {missing.Length} 张，使用工坊专用文件名。恢复备份时保留图片。");
        if (repair) s.AppendLine("仅补齐缺失图片，世界树表保持不变。");
        var catalog = Heroes.ToDictionary(h => h.Id);
        foreach (var r in incoming)
        {
            var before = roles.FirstOrDefault(p => p.Id == r.Id);
            if (before == null) s.AppendLine($"＋ {names[r.Id]}  (手游 {r.Id})  {r.Stats}");
            else if (upgrade) s.AppendLine($"{names[r.Id]}  {before.Stats} → {r.Stats}");
            else if (before != r)
            {
                var a = mount.Editor([before]).Entries[0];
                var b = mount.Editor([r]).Entries[0];
                foreach (var (from, to) in a.Fields.Zip(b.Fields))
                    if (from.Original != to.Original)
                        s.AppendLine($"{a.Title} · {from.Label}  {from.Original} → {to.Original}");
            }
            if (version >= 2 && (upgrade || before != r))
                s.AppendLine($"  {catalog[r.Id].Name}  {r.Scope(catalog[r.Id])}");
        }
        foreach (int id in order.Except(next)) s.AppendLine($"－ {names[id]}  (手游 {id})");
        if (backup != null && next.Length > 0)
            s.AppendLine("恢复后的排列  " + string.Join("、", next.Select(id => names[id].Split(" · ")[1])));
        foreach (var image in missing) s.AppendLine(image.Path);
        return new DlcPreview($"{operation}（{order.Length} → {next.Length} 名，补图 {missing.Length} 张）", s.ToString(), updated, () =>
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
        if (!GameTables.Dependency(root, "skill").AsSpan().SequenceEqual(skills) ||
            !GameTables.Dependency(root, "pet").AsSpan().SequenceEqual(pets))
            throw new IOException("角色或技能表已变化，请刷新后重新预览。");
        CheckDependencies();
        if (!ReleaseDlc.Matches(PackagePath, ReleaseDlc.Files["世界树.dlc"]))
            throw new IOException("DLC 数据包已变化，请重新读取。");
    }
}
