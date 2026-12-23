using System.Text;
using Workshop.Core;

namespace Workshop.Infrastructure;

/// <summary>构建 25202915 的内置技能规则。UI、图标和结算一起挂载到技能表。</summary>
internal static class StackRuntime
{
    public const int SettledSlashVersion = 6;
    public const int RatesVersion = 7;
    public static string Marker(int version) => $"--[[WSR{version}]]";

    // 使用既有状态的免疫、互斥、回合和属性计算。显示名仅关联本次施加的实例。
    private const string States = """
        local function workshopApplyState(rule)
            local s, actor, a = CombatStatusM, ME.user, rule.active
            if not s or not actor or not actor.dbase then return false,"当前不能使用状态" end
            local id = a.stateId
            if s.checkStatus(actor,id) then return false,"同类状态仍在生效" end
            local params = {end_round=s.getRound(actor)+a.turns, workshopStateName=a.name}
            if id == 3 then
                params.floor, params.reduce_damage = 1, a.power*10
            else
                params.attack = a.power
            end
            if not s.applyStatus(actor,id,params) then return false,"当前无法获得该状态" end
            return true
        end
        local function installStatusNames()
            local s = CombatStatusM
            if not s or s.workshopNamesV2 or not s.getStatusName then return end
            local native = s.getStatusName
            function s.getStatusName(actor,id,...)
                if ME and actor == ME.user and actor and actor.dbase then
                    local number = type(id) == "number" and id or s.getStatusId(id)
                    local status = actor.dbase:query("combat_status",{})[number]
                    if status and status.workshopStateName then return status.workshopStateName end
                end
                return native(actor,id,...)
            end
            s.workshopNamesV2 = true
        end
        """;

    public static string Render(string root, IEnumerable<(Creation Work, int[] Ids)> works, int version, bool bound)
        => RenderMerged(root, works, version, bound, new Dictionary<int, int[]>());

    public static string RenderMerged(string root, IEnumerable<(Creation Work, int[] Ids)> works, int version, bool bound,
        IReadOnlyDictionary<int, int[]> previous)
    {
        var entries = works.ToArray();
        if (entries.Length == 0 && !bound && previous.Count == 0) return "";
        bool linked = entries.Any(pair => pair.Work.Stack!.Slash != null);
        bool rates = entries.Any(pair => pair.Work.Stack!.CritChance.HasValue || pair.Work.Stack.Slash?.LifeSteal > 0);
        // 0 表示新挂载。未使用新参数时，维持已修复加载和连斩结算的版本。
        if (version == 0) version = rates ? RatesVersion : linked ? SettledSlashVersion : 4;
        bool legacy = version is 2 or 3;
        if (version is < 2 or > RatesVersion || rates != (version == RatesVersion) ||
            (legacy && bound) || (version == 2 && linked) || (version is 3 or 5 or 6 && !linked))
            throw new InvalidDataException("技能加载版本与作品类型不一致。");
        if (previous.Count > 0 && (version != RatesVersion || previous.Any(p =>
            p.Value == null || p.Value.Length == 0 || p.Value.Any(id => id < 1) ||
            !entries.Any(e => e.Ids[0] == p.Key && e.Work.Stack!.Slash != null))))
            throw new InvalidDataException("旧进度只能合并到已挂载的新版连斩技能。");
        var rules = entries.Select(pair => Rule(pair.Work, pair.Ids, previous.GetValueOrDefault(pair.Ids[0]))).ToArray();
        var dependencies = linked ? Modules.Concat(SlashModules) : Modules;
        if (linked && version >= 5) dependencies = dependencies.Concat(BookModules);
        if (linked && version >= 6) dependencies = dependencies.Concat(ActionModules);
        if (bound) dependencies = dependencies.Append(("src/game/ui/form/hero/UIHeroAttrib.luac",
            "9030f991f1da1213d3516b7377433226fedc720973080f18455aec03c176b452"));
        foreach (var (file, digest) in dependencies)
        {
            string path = Path.Combine(root, file);
            if (!File.Exists(path) || new FileInfo(path).Length > 8_000_000)
                throw new InvalidDataException($"无法识别技能依赖 {file}。");
            GameTables.Check(file, File.ReadAllBytes(path), digest);
        }
        if (entries.Length == 0) return "";
        var ui = linked ? (version >= 5 ? StackSkillUi.ModernSource : StackSkillUi.LinkedSource) : StackSkillUi.Source;
        if (rates) ui = StackSkillUi.WithRates(ui);
        if (linked) ui += " " + LinkedSlashLogic.Render(version);
        var logic = previous.Count == 0 ? StackSkillLogic.Source(linked, legacy, bound, rates)
            : StackSkillLogic.SourceMerged(bound);
        return Marker(version) + Script(" do local rules = {") + string.Join("\n", rules) +
            Script("} " + States + " " + ui + " " + logic + " end");
    }

    private static string Rule(Creation work, int[] ids, int[]? previous)
    {
        var s = work.Stack!;
        if (s.Icon.Length == 0) throw new InvalidDataException("请先为状态按钮选择或制作图标。");
        string icon = Convert.ToHexString(Convert.FromBase64String(s.Icon));
        var levels = string.Join(",", ids.Select(i => $"[{i}]=true"));
        var rule = new StringBuilder(Script($"{{id={ids[0]},ids={{{levels}}},name=")).Append(Quote(work.Name))
            .Append(Script(",desc=")).Append(Quote(work.Display(1).Replace("[blue]", "").Replace("[-]", "")))
            .Append(Script($",initial={s.Initial},cap={s.Cap},interval={s.Interval},floorGain={s.FloorGain}," +
                $"monsterGain={s.MonsterGain},bossGain={s.BossGain},attack={s.Attack}," +
                $"critical={(s.Critical ? "true" : "false")},critBase={s.CritBase},critGain={s.CritGain},icon="))
            .Append(Quote(icon));
        if (s.CritChance.HasValue) rule.Append(Script($",critChance={s.CritChance}"));
        if (previous != null)
            rule.Append(Script(",previous={" + string.Join(",", previous.Distinct().Order()) + "}"));
        if (s.Active is { } a)
            rule.Append(Script($",active={{cost={a.Cost},turns={a.Turns},power={a.Power},stateId={a.StateId},name="))
                .Append(Quote(a.Name)).Append(Script(",effect=")).Append(Quote(a.Effect)).Append(Script("}"));
        if (s.Slash is { } slash)
        {
            if (slash.Icon.Length == 0) throw new InvalidDataException("请为连斩主动按钮选择图标。");
            rule.Append(Script($",slash={{cost={slash.Cost},hits={slash.Hits},basePercent={slash.BasePercent},perStack={slash.PerStack},name="))
                .Append(Quote(slash.Name)).Append(Script(",icon="))
                .Append(Quote(Convert.ToHexString(Convert.FromBase64String(slash.Icon))));
            if (slash.LifeSteal > 0) rule.Append(Script($",lifeSteal={slash.LifeSteal}"));
            rule.Append(Script("}"));
        }
        foreach (var (key, fx) in new[] { ("cast", s.Cast), ("hit", s.Hit) })
            if (fx != null)
                rule.Append(Script($",{key}={{pattern='{fx.Pattern}',r={fx.R},g={fx.G},b={fx.B},duration={fx.Duration},count={fx.Count}}}"));
        return rule.Append(Script("}")).ToString();
    }

    private static string Quote(string text) => "\"" + SkillTextCodec.Encode(text) + "\"";

    // 仅编码固定源码和已校验的枚举、整数。用户文字走独立的字符串编码器。
    internal static string Script(string source)
    {
        const string plain = "vrpokeajlsuwxzytqnigfdcbmhQNIFCTSYRMHJBDAEGOKPLXWVZU5730428691,_ :().{}";
        const string raw = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789\n,_ :{}()";
        return new string(source.ReplaceLineEndings(" ").Select(c =>
        {
            int i = plain.IndexOf(c);
            return i < 0 ? c : raw[i];
        }).ToArray());
    }

    internal static IEnumerable<(string File, string Digest)> CardDependencies =>
        Modules.Concat(SlashModules).Concat(ActionModules);

    private static readonly (string, string)[] ActionModules =
    [
        ("src/game/ui/module/CommonActionManager.luac", "01ac335ca5c98336aa7679b3811522cf7aae289e4016ea271592b445a9ba4643"),
        ("src/game/ui/sequence/action/DieAction.luac", "2fc17e4f48de1fc8206191c61f85d2b8e442be1cdcddd3303e0296e40f683631"),
    ];

    private static readonly (string, string)[] BookModules =
    [
        ("src/game/logic/module/SlimeSkillM.luac", "61cb763e132277dd878cd3c6c7384c72aaed821b59d06a351caf2611e2a7286a"),
        ("src/game/ui/form/spell/UIMagicScrolls.luac", "800e4b57fd03aedf94f3490a0ebea8f459ef916b6fbaa594add6298ddc17429b"),
        ("layout/spell/magic_scrolls.csb", "d6c1a7226597690a62409791cf5889c91320c5b68972f45ff0fd3bfd94757a09"),
        ("layout/spell/MagicScrollsItem.csb", "f36b4476b36fb199d7e7f71d606f9eee55f96767de4f243a19bccc0349a3841d"),
    ];

    private static readonly (string, string)[] SlashModules =
    [
        ("src/game/logic/module/combat_status/common_status.luac", "6a62f36834c47e57a9b7ad3a402c99a25c2c4cd56ad72c4b4e25d837c06fa890"),
        ("src/game/logic/module/prop/invincible.luac", "d41c08899940e904727961b8128621396ce7ee224e216d0d629dc898945eb278"),
        ("src/game/formula/CAN_TARGET_INJURED.luac", "491b042b75892b6ad8adb55d75191a6f32e916fe7b2eea7f6d9923f996ba9c5d"),
        ("src/game/formula/CAN_AUDIENCE_INJURED.luac", "9b4b5e5c80a7c0f502c0477546201bade0fff6327c56127f7872f41cdc11f213"),
        ("src/game/base/Sequence.luac", "4ff04564f8e9755691ad1c5a74fcde60b5f74304fca7ca17ddb34867ece41ce1"),
        ("src/game/logic/base/Dungeon.luac", "c1318c1dd30258e7fc21d1814266567bdc6a388a08e5c46fb6e5362108c5092f"),
    ];

    private static readonly (string, string)[] Modules =
    [
        ("src/game/ui/form/dungeon/UIDungeonMain.luac", "eb142767df15af15d196f5e10aab41fe17856198423fca3b8eb285c918b28a77"),
        ("src/game/ui/form/dungeon/UIDungeonStatusBar.luac", "cd78f8e88ab87040d7af938fa66c7ccace4eb152b0dd21c5cc4949f629d897bd"),
        ("src/core/module/EventMgr.luac", "5e7345c372834a61e4d2b5675a72bb921c99c4fde8056d8a6db245e5e7e114ed"),
        ("layout/dungeon/DungeonMain.csb", "5f9ec2074af9ec20292bbe852ba0d83ea686f06dcfa94b72c745246636f71b19"),
        ("src/game/logic/module/DungeonM.luac", "1ae2b7799d6ed12987efc04e269043624d9ae1f0116de79968793889a7336241"),
        ("src/game/logic/module/SkillM.luac", "e0cebe1c5bfc5ba8e8b6f0c48565a2ef724324f9bf6340f5c797dabe8461454f"),
        ("src/game/logic/module/CombatM.luac", "14d597d542f975194ca198c07566a0af293f32964104a3fb9efa4e83a5b862ac"),
        ("src/game/logic/module/AttribM.luac", "ab8cd897b48055c6f099e19d70532bb24bbb2d37c44538e1297002e8f3ca9e3f"),
        ("src/game/logic/module/MonsterM.luac", "1dc8183f20eaa912b64664f2cbeae5304bcdbf86c156169182badd1495f198a9"),
        ("src/game/logic/module/PetM.luac", "f453108ea570bb40aaea480228e236c003d8ace8bacf16f7e01f1642848d0510"),
        ("src/game/logic/module/LictorM.luac", "130818b650c4ad66079cfeb0fbfb32e3045d9d1fabaf12c9d6c7d61ed17a1374"),
        ("src/game/logic/module/FormulaM.luac", "9c17b49c3e5046f82e3d81e5e19e77522d50bd2afd7f585e7772e739d376a09a"),
        ("src/game/logic/module/PropM.luac", "f0609f37461aa65c77128140499250f631ae01621a8a9311b505076c8a13682e"),
        ("src/game/logic/module/CombatStatusM.luac", "7706b7730719ad565c77a103c6b1d68cf271d79c4098f92737b20d2abe37143e"),
        ("src/game/logic/module/combat_status/blessing.luac", "0956dc7284ae47fb81cfffd8f5d261ca37b3f5cb7d94cdc784b1cbdc216f5714"),
        ("src/game/logic/module/combat_status/destroy.luac", "7e7c1d6eae45d7b8d4ca184cfadcfd031d2e22febec1c417ae1bc768d81c81f8"),
        ("src/game/logic/module/combat_status/stone_skin.luac", "bcaba69efebf4b6b1f1f564a346920d70d68fcd39807cba878f457830ad7781f"),
        ("src/game/logic/module/prop/damage_by_floor.luac", "2e9d69a717fcb6df1ce6ceea99ed7fcb6f803091c0a8901d8633ec84fc673e50"),
        ("src/game/logic/clone/User.luac", "d0bc6e7dc271dd74f26c78eccf60ffb376b72c9733f469bb59f8d5affe380d86"),
        ("src/game/logic/clone/Monster.luac", "f2273546362895273597caee88707bd9bb6bb713e1be9fc237240ec72deca502"),
        ("src/game/logic/clone/Pet.luac", "d069319571c3c8a4f994404ef51b4230cb9eec79ed8f5f41de545816cd7267c7"),
        ("src/game/logic/base/EventConst.luac", "1278df1454ceba0efae6a4b9443f43007550b3235ae2deb7ec626d501d41cceb"),
        ("src/game/logic/base/Combat.luac", "6ff06f44c409573c0acd5684c65e7fdeac1633e5e1df6087d4a9008e4b36c09e"),
        ("src/game/logic/base/Skill.luac", "08a0c612b0db76bc966f159fede983ac8b28854a7eee80d85c38d4ef21b06b0a"),
        ("src/game/formula/CALC_FINAL_SKILL.luac", "79756b2870689dffacac6e522672b0d54b1d133db8683b9529b9d158244de8c1"),
        ("src/game/csv/combat_status.luac", "d5fb1e1246e5aff1f4581fa7f1c6f5a958e87e66f49e4634ca2f7d80f53063b4"),
    ];
}
