-- Lua 5.1，首个参数为装备成长明文。传入新版明文时，第二个参数填 ranked，追加升阶检查。
local path = assert(arg[1], "expected Workshop equipment growth logic source")
local ranked = arg[2] == "ranked"
local listeners, saved, refreshes = {}, nil, 0
local worn, inDungeon = {}, true
local user = {dbase = {}, equipments = {}}
local cached
local env = {
    math = math, ipairs = ipairs, pairs = pairs, setmetatable = setmetatable,
    tostring = tostring, type = type,
    rules = {[950001] = {normal = 10, boss = 100, rank = ranked}, [950002] = {normal = 2, boss = 0}},
    ME = {user = user},
    event = setmetatable({}, {__index = function(_, name) return name end}),
    EventMgr = {
        register = function(group, name, fn)
            listeners[group] = listeners[group] or {}
            assert(not listeners[group][name], "duplicate listener: " .. name)
            listeners[group][name] = fn
        end,
        removeAll = function(group) listeners[group] = nil end
    },
    get_equip_CSV = function()
        return cached or {
            {class_id = 7, prop = {{200, "max_hp", 37, -1}}},
            {class_id = 950001, rank = 1, prop = {{200, "attack", 9, -1}, {200, "max_hp", 100, -1}}},
            {class_id = 950002, rank = 4, prop = {{200, "max_mp", 10, -1}}}
        }
    end
}
setfenv(assert(loadfile(path)), env)()
local rows = env.get_equip_CSV()
local ready = assert(listeners.WorkshopEquipmentGrowthInit).CONTINUE_DUNGEON
local unit = {isBoss = function() return false end, getOwner = function() return 4 end}
local boss = {isBoss = function() return true end, getOwner = function() return 5 end}

local function equippedHealth()
    local health = 0
    for _, row in ipairs(rows) do
        if worn[row.class_id] then
            for _, prop in ipairs(row.prop) do
                if prop[2] == "max_hp" then health = health + prop[3] end
            end
        end
    end
    return health
end

local equipment = {[950001] = rows[2], [950002] = rows[3]}
env.EquipM = {
    isEquiped = function(id) return worn[id] end,
    query = function(id) return equipment[id] end
}
env.PropM = {refreshEffect = function(actor, kind)
    assert(actor == user and kind == "equip")
    refreshes = refreshes + 1
    user.refreshedHealth = equippedHealth()
end}
env.DungeonM = {
    isInDungeon = function() return inDungeon end,
    getDungeonMixedField = function() return saved end,
    setDungeonMixedField = function(_, value) saved = value end
}
ready()
ready()
local live = assert(listeners.WorkshopEquipmentGrowth)
assert(not listeners.WorkshopEquipmentGrowthInit and refreshes == 0, "invalid deferred installation")

live.MONSTER_DIE_LOGIC({monster = unit})
worn[950001] = true
live.MONSTER_DIE_LOGIC({monster = unit})
assert(refreshes == 0 and equippedHealth() == 100, "unequipped death must not grant growth")
live.MONSTER_REVIVE({pos = 4})
live.MONSTER_DIE_LOGIC({monster = unit})
live.MONSTER_DIE_LOGIC({monster = unit})
assert(refreshes == 1 and user.refreshedHealth == 110, "ordinary kill must count once")
worn[950002] = true
live.MONSTER_DIE_LOGIC({monster = boss})
live.MONSTER_DIE_LOGIC({monster = boss})
assert(refreshes == 2 and user.refreshedHealth == 210, "boss gains must not include ordinary gains")
local reread = env.get_equip_CSV()
assert(reread[1].prop[1][3] == 37 and reread[2].prop[1][3] == 9 and reread[2].prop[2][3] == 210)
if ranked then cached = reread else env.get_equip_CSV = nil end

worn[950001] = nil
live.MONSTER_REVIVE({pos = 4})
live.MONSTER_DIE_LOGIC({monster = unit})
assert(refreshes == 3 and equippedHealth() == 2 and reread[3].prop[2][3] == 2)
worn[950001] = true
assert(equippedHealth() == 212, "growth must return when equipped again")
inDungeon = false
live.LEAVE_DUNGEON()
assert(equippedHealth() == 100, "leave must clear runtime growth")
inDungeon = true
live.CONTINUE_DUNGEON()
assert(refreshes == 4 and user.refreshedHealth == 212, "continued dungeon must restore growth")

saved = nil
live.START_DUNGEON()
assert(equippedHealth() == 100, "new dungeon must start at base health")
live.MONSTER_DIE_LOGIC({monster = unit})
assert(user.refreshedHealth == 112, "new dungeon must start with a new kill count")

for _, invalid in ipairs({false, "bad", 18, {['950001'] = "100"}, {['950001'] = -1},
                         {['950001'] = 1.5}, {['950001'] = math.huge}, {['950001'] = 0/0}}) do
    saved = invalid
    live.START_DUNGEON()
    assert(equippedHealth() == 100, "invalid progress must load as zero")
    live.MONSTER_DIE_LOGIC({monster = unit})
    live.MONSTER_DIE_LOGIC({monster = unit})
    assert(saved['950001'] == 10 and saved['950002'] == 2 and user.refreshedHealth == 112)
end

if ranked then
    local item = {[950001] = {rank = 1}, [950002] = {rank = 4}}
    local function checkRank(rank)
        assert(rows[2].rank == rank and cached[2].rank == rank and item[950001].rank == rank)
        assert(rows[3].rank == 4 and cached[3].rank == 4 and item[950002].rank == 4)
    end
    saved = {['950001'] = 1990}
    live.CONTINUE_DUNGEON()
    assert(equippedHealth() == 2090 and rows[2].rank == 1, "rank uses accumulated health without base health")
    live.MONSTER_REVIVE({pos = 4})
    live.MONSTER_DIE_LOGIC({monster = unit})
    assert(rows[2].rank == 2, "ordinary kill must update the rank during the dungeon")
    env.ItemM = {query = function(id) return item[id] end}
    live.DUNGEON_AREADY()
    checkRank(2)
    for rank = 2, 6 do
        saved['950001'] = rank * 1000 - 1
        live.CONTINUE_DUNGEON()
        checkRank(rank - 1)
        saved['950001'] = rank * 1000
        live.CONTINUE_DUNGEON()
        checkRank(rank)
    end
    live.MONSTER_DIE_LOGIC({monster = boss})
    checkRank(6)
    assert(rows[2].prop[2][3] == 6200, "max rank must not cap health growth")
    assert(env.get_equip_CSV()[2].prop[2][3] == 6200, "cached row reread must not double growth")
    inDungeon = false
    live.LEAVE_DUNGEON()
    checkRank(1)
    inDungeon = true
    live.CONTINUE_DUNGEON()
    checkRank(6)
    saved = nil
    live.START_DUNGEON()
    checkRank(1)
end
print("Equipment growth OK")
