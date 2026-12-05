using System.Globalization;

namespace Workshop.Infrastructure;

/// <summary>在已核对的迷宫事件上累加装备生命加值，重走原生穿戴属性计算。</summary>
internal static class EquipmentGrowthRuntime
{
    public const string Marker = "--[[WSER1]]";
    public const string RankedMarker = "--[[WSER2]]";

    public static string Render(string root, IEnumerable<(int Id, int KillHealth, int BossHealth, bool RankEvolution)> equipment)
    {
        var entries = equipment.Where(e => e.KillHealth > 0 || e.BossHealth > 0 || e.RankEvolution)
            .OrderBy(e => e.Id).ToArray();
        if (entries.Length == 0) return "";
        bool ranked = entries.Any(e => e.RankEvolution);
        var rules = entries.Select(e => string.Create(CultureInfo.InvariantCulture,
            $"[{e.Id}]={{normal={e.KillHealth},boss={e.BossHealth}{(e.RankEvolution ? ",rank=true" : "")}}}"));
        foreach (var (file, hash) in ranked ? Modules.Append(ItemModule) : Modules)
        {
            string path = Path.Combine(root, "src", file);
            if (!File.Exists(path) || new FileInfo(path).Length > 500_000)
                throw new InvalidDataException($"缺少或无法识别装备成长依赖 {file}。");
            GameTables.Check(file, File.ReadAllBytes(path), hash);
        }
        return (ranked ? RankedMarker : Marker) + StackRuntime.Script(" do local rules = {" +
            string.Join(",", rules) + "} " + (ranked ? RankedSource : Source) + " end");
    }

    private static readonly (string File, string Hash) ItemModule =
        ("game/logic/module/ItemM.luac", "e0baac656d2514867943047614dac95e5b4ab95c8648c632224ca1ae429bd14a");

    private static readonly (string File, string Hash)[] Modules =
    [
        ("core/module/EventMgr.luac", "5e7345c372834a61e4d2b5675a72bb921c99c4fde8056d8a6db245e5e7e114ed"),
        ("game/logic/base/EventConst.luac", "1278df1454ceba0efae6a4b9443f43007550b3235ae2deb7ec626d501d41cceb"),
        ("game/logic/clone/Monster.luac", "f2273546362895273597caee88707bd9bb6bb713e1be9fc237240ec72deca502"),
        ("game/logic/module/MonsterM.luac", "1dc8183f20eaa912b64664f2cbeae5304bcdbf86c156169182badd1495f198a9"),
        ("game/logic/module/DungeonM.luac", "1ae2b7799d6ed12987efc04e269043624d9ae1f0116de79968793889a7336241"),
        ("game/logic/module/EquipM.luac", "2bfc0da6347e7d8aada5c610f4dd7d3ce036d87ab2574b687fec7dc6e64bb5da"),
        ("game/logic/module/PropM.luac", "f0609f37461aa65c77128140499250f631ae01621a8a9311b505076c8a13682e"),
        ("game/logic/module/AttribM.luac", "ab8cd897b48055c6f099e19d70532bb24bbb2d37c44538e1297002e8f3ca9e3f")
    ];

    private const string RankLogic = """
        local function growthRank(growth)
            return math.max(1,math.min(6,math.floor(growth/1000)))
        end
        local function setRank(id, rule, growth)
            local rank = growthRank(growth)
            if rule.row then rule.row.rank = rank end
            local item = ItemM and ItemM.query and ItemM.query(id)
            local equip = EquipM and EquipM.query and EquipM.query(id)
            if type(item) == "table" then item.rank = rank end
            if type(equip) == "table" then equip.rank = rank end
        end
        """;

    // 保留 WSER1 的逐字节渲染。新版同时更新物品和装备的原生行，背包和详情重新绘制时读取新阶位。
    private static readonly string RankedSource = Source
        .Replace("local function setGrowth(saved)", RankLogic + "\nlocal function setGrowth(saved)", StringComparison.Ordinal)
        .Replace("local growth = growthAt(saved,id)",
            "local growth = growthAt(saved,id)\n        if rule.rank then setRank(id,rule,growth) end", StringComparison.Ordinal)
        .Replace("index, base = i, effect[3]",
            "index, base = i, effect == rule.effect and rule.base or effect[3]", StringComparison.Ordinal)
        .Replace("row.prop[index] = rule.effect",
            "row.prop[index] = rule.effect\n            if rule.rank then rule.row = row row.rank = growthRank(rule.growth) end",
            StringComparison.Ordinal);

    // 每次读取装备表共用同一个属性三元组，装备属性重新计算时直接读取本局的值。
    // Lua 字符串留在固定源码中，草稿只提供已经校验的整数。
    private const string Source = """
        local group, stateKey = "WorkshopEquipmentGrowth", "workshop_equipment_growth_v1"
        local counted = setmetatable({}, {__mode="k"})
        local installed
        local function readProgress()
            local saved = DungeonM.getDungeonMixedField(stateKey)
            return type(saved) == "table" and saved or {}
        end
        local function growthAt(saved, id)
            local growth = saved and saved[tostring(id)]
            if type(growth) == "number" and growth >= 0 and growth < math.huge
                and growth == math.floor(growth) then return growth end
            return 0
        end
        local function setGrowth(saved)
            local changed = false
            for id, rule in pairs(rules) do
                local growth = growthAt(saved,id)
                if rule.growth ~= growth then
                    rule.growth = growth
                    if rule.effect then rule.effect[3] = rule.base + growth end
                    changed = true
                end
            end
            return changed
        end
        local function dungeonUser()
            local user = ME and ME.user
            if user and user.dbase and DungeonM.isInDungeon() then return user end
        end
        local function refresh()
            local user = dungeonUser()
            local saved = user and readProgress()
            if setGrowth(saved) and user and user.equipments then PropM.refreshEffect(user,"equip") end
        end
        local function onDeath(info)
            local monster = info and info.monster
            local user = dungeonUser()
            if not monster or not monster.isBoss or counted[monster] or not user or not user.equipments then return end
            counted[monster] = true
            local boss = monster:isBoss()
            local saved = readProgress()
            local changed = false
            for id, rule in pairs(rules) do
                local gain = boss and rule.boss or rule.normal
                if gain > 0 and EquipM.isEquiped(id) then
                    saved[tostring(id)] = growthAt(saved,id) + gain
                    changed = true
                end
            end
            if changed then
                DungeonM.setDungeonMixedField(stateKey,saved)
                refresh()
            end
        end
        local function install()
            if installed then return true end
            if not (EquipM and EquipM.isEquiped and PropM and PropM.refreshEffect
                and DungeonM and DungeonM.isInDungeon and DungeonM.getDungeonMixedField
                and DungeonM.setDungeonMixedField and EventMgr and event) then return false end
            local function listen(name, fn)
                if event[name] then EventMgr.register(group,event[name],fn) end
            end
            EventMgr.removeAll(group .. "Init")
            EventMgr.removeAll(group)
            installed = true
            local function forgetDeaths()
                counted = setmetatable({}, {__mode="k"})
            end
            for _, name in ipairs({"CONTINUE_DUNGEON","DUNGEON_AREADY",
                "UI_DUNGEON_MAIN_FINISH","NEXT_FLOOR","BACK_FLOOR"}) do listen(name, refresh) end
            listen("START_DUNGEON",function()
                forgetDeaths()
                refresh()
            end)
            listen("LEAVE_DUNGEON",function()
                setGrowth(nil)
                forgetDeaths()
            end)
            listen("MONSTER_DIE_LOGIC",onDeath)
            listen("MONSTER_REVIVE",function(info)
                if not info or not info.pos then return end
                for monster in pairs(counted) do
                    if monster:getOwner() == info.pos then counted[monster] = nil end
                end
            end)
            return true
        end
        local native = get_equip_CSV
        function get_equip_CSV()
            local rows = native()
            for _, row in ipairs(rows) do
                local rule = rules[row.class_id]
                if rule then
                    local index = #row.prop + 1
                    local base = 0
                    for i, effect in ipairs(row.prop) do
                        if effect[1] == 200 and effect[2] == "max_hp" and effect[4] == -1 then
                            index, base = i, effect[3]
                            break
                        end
                    end
                    rule.base = base
                    rule.growth = rule.growth or 0
                    rule.effect = rule.effect or {200,"max_hp",base,-1}
                    rule.effect[3] = base + rule.growth
                    row.prop[index] = rule.effect
                end
            end
            if install() then
                setGrowth(dungeonUser() and readProgress())
            elseif EventMgr and event then
                EventMgr.removeAll(group .. "Init")
                local function ready() if install() then refresh() end end
                for _,name in ipairs({"LOGIN_OK","START_DUNGEON","CONTINUE_DUNGEON",
                    "DUNGEON_AREADY","UI_DUNGEON_MAIN_FINISH","NEXT_FLOOR"}) do
                    if event[name] then EventMgr.register(group .. "Init",event[name],ready) end
                end
            end
            return rows
        end
        """;
}
