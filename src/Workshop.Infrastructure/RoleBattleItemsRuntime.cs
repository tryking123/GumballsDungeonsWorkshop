using System.Globalization;

namespace Workshop.Infrastructure;

/// <summary>给主出战冈布奥挂载共用的入场携带规则，沿用原生入场奖励结算。</summary>
internal static class RoleBattleItemsRuntime
{
    public static string Render(string root, IReadOnlyDictionary<int, RoleBattleItem[]> bindings)
    {
        if (bindings.Count == 0) return "";
        foreach (var (file, hash) in Modules)
        {
            string path = Path.Combine(root, "src", file);
            if (!File.Exists(path) || new FileInfo(path).Length > 500_000)
                throw new InvalidDataException($"缺少或无法识别出战携带依赖 {file}。");
            GameTables.Check(file, File.ReadAllBytes(path), hash);
        }

        var rules = bindings.OrderBy(pair => pair.Key).Select(pair =>
        {
            var rewards = pair.Value.Select(item => string.Create(CultureInfo.InvariantCulture,
                $"{{1,{item.ItemId},{item.Amount}}}"));
            return string.Create(CultureInfo.InvariantCulture, $"[{pair.Key}]={{") + string.Join(",", rewards) + "}";
        });
        return StackRuntime.Script(" do local rules = {" + string.Join(",", rules) + "} " + Source + " end");
    }

    private static readonly (string File, string Hash)[] Modules =
    [
        ("core/module/EventMgr.luac", "5e7345c372834a61e4d2b5675a72bb921c99c4fde8056d8a6db245e5e7e114ed"),
        ("game/logic/base/EventConst.luac", "1278df1454ceba0efae6a4b9443f43007550b3235ae2deb7ec626d501d41cceb"),
        ("game/logic/module/DungeonM.luac", "1ae2b7799d6ed12987efc04e269043624d9ae1f0116de79968793889a7336241"),
        ("game/logic/module/FormulaM.luac", "9c17b49c3e5046f82e3d81e5e19e77522d50bd2afd7f585e7772e739d376a09a"),
        ("game/logic/module/BonusM.luac", "dc5ad2cb2d8a330ac0f52b0306c2f0c200fbc5ae6ccb9c7ff0292cef117c5d28"),
        ("game/formula/CALC_ENTER_DUNGEON_BONUS.luac", "8bbd06205abdebc8d6ef14bb35623773125dabc3bbd7b75a9d678538ec6ec39a"),
        ("game/csv/bonus.luac", "501574817030551bfdd9c6d143fa9420a83973e8794577e93a8c9efa6a3b3396")
    ];

    // 游戏先触发新局事件，再调用 doEnterDungeonBonus。只在该调用期间扩展入场奖励公式，
    // 票券、迷宫奖励和天赋仍走原结算。续局不会建立待发放记录。
    private const string Source = """
        local group, stateKey = "WorkshopRoleBattleItems", "workshop_role_battle_items_v1"
        local installed
        local function install()
            if installed then return true end
            local d, formula = DungeonM, FormulaM
            if not (d and d.doEnterDungeonBonus and d.getDungeonMixedField and d.setDungeonMixedField
                and formula and formula.invoke and EventMgr and event and event.START_DUNGEON
                and event.CONTINUE_DUNGEON and event.LEAVE_DUNGEON) then return false end
            local pendingUser, pendingRole
            local function clear()
                pendingUser, pendingRole = nil, nil
            end
            local function prepare()
                clear()
                local user = ME and ME.user
                local role = user and user.dbase and user.dbase:query("active_pet")
                if role and rules[role] and not d.getDungeonMixedField(stateKey) then
                    pendingUser, pendingRole = user, role
                end
            end
            local native = d.doEnterDungeonBonus
            function d.doEnterDungeonBonus()
                local user, role = pendingUser, pendingRole
                clear()
                if not user or not ME or user ~= ME.user or d.getDungeonMixedField(stateKey) then return native() end
                local invoke = formula.invoke
                local appended = false
                function formula.invoke(name,...)
                    local _, active = ...
                    if appended or name ~= "CALC_ENTER_DUNGEON_BONUS" or role ~= active then
                        return invoke(name,...)
                    end
                    local original = invoke(name,...)
                    if original ~= nil and type(original) ~= "table" then return original end
                    local combined = {}
                    for _, reward in ipairs(original or {}) do combined[#combined+1] = reward end
                    for _, reward in ipairs(rules[role]) do
                        combined[#combined+1] = {reward[1],reward[2],reward[3]}
                    end
                    appended = true
                    return combined
                end
                local ok, result = pcall(native)
                formula.invoke = invoke
                if not ok then error(result,0) end
                if appended then d.setDungeonMixedField(stateKey,true) end
                return result
            end
            EventMgr.removeAll(group .. "Init")
            EventMgr.removeAll(group)
            EventMgr.register(group,event.START_DUNGEON,prepare)
            EventMgr.register(group,event.CONTINUE_DUNGEON,clear)
            EventMgr.register(group,event.LEAVE_DUNGEON,clear)
            installed = true
            return true
        end
        local getPets = get_pet_CSV
        function get_pet_CSV()
            local rows = getPets()
            if not install() and EventMgr and event then
                EventMgr.removeAll(group .. "Init")
                for _, name in ipairs({"LOGIN_OK","DUNGEON_PREPARE_OVER"}) do
                    if event[name] then EventMgr.register(group .. "Init",event[name],install) end
                end
            end
            return rows
        end
        """;
}
