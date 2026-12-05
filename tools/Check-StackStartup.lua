-- Lua 5.1，首个参数为工坊导出的 StackSkillLogic.Source(false) 明文，不读取游戏文件。
local path = assert(arg[1], "expected Workshop stack logic source")

local function check(readyEvent)
    local listeners, rows, badge, progress = {}, {}, nil, nil
    local team = {active_pet = 2, lictor_pets = {}}
    local user = {pets = {[2] = {getSpecial = function() return 511 end}},
                  dbase = {query = function(_, key) return team[key] end}}
    local function noop() end
    local env = {
        math = math, ipairs = ipairs, pairs = pairs, next = next, pcall = pcall,
        setmetatable = setmetatable, tostring = tostring, type = type,
        get_skill_CSV = function() return rows end,
        rules = {{id = 511, ids = {[511] = true, [515] = true}, initial = 0, interval = 10,
                  floorGain = 3, monsterGain = 1, bossGain = 5, cap = 0, attack = 10}},
        installStatusNames = noop,
        workshopStackChanged = function(_, count) badge = count end,
        event = setmetatable({}, {__index = function(_, name) return name end}),
        EventMgr = {
            register = function(group, name, fn)
                listeners[group] = listeners[group] or {}
                assert(not listeners[group][name], "duplicate listener: " .. name)
                listeners[group][name] = fn
            end,
            removeAll = function(group) listeners[group] = nil end
        },
        SkillM = {hit = noop}, CombatM = {receiveDamage = noop}
    }
    setfenv(assert(loadfile(path)), env)()
    assert(env.get_skill_CSV() == rows)
    env.get_skill_CSV = nil -- 原生只读取一次，随后释放入口。
    local ready = assert(listeners.WorkshopStackInit, "no deferred install")[readyEvent]
    ready()
    assert(not listeners.WorkshopStack, "installed before modules ready")
    env.AttribM = {queryAttrib = function() return 7 end}
    env.CombatStatusM = {getStatusName = noop}
    env.FormulaM = {invoke = function() return 515 end}
    env.DungeonM = {
        isInDungeon = function() return true end, currentLayer = function() return 1 end,
        getDungeonMixedField = function() return progress end,
        setDungeonMixedField = function(_, value) progress = value end
    }
    if readyEvent == "CONTINUE_DUNGEON" then env.ME = {user = user} end
    ready()
    local live, query = assert(listeners.WorkshopStack), env.AttribM.queryAttrib
    ready() -- 已排队的重复通知不能重复安装。
    assert(not listeners.WorkshopStackInit and live == listeners.WorkshopStack and query == env.AttribM.queryAttrib)
    if readyEvent == "LOGIN_OK" then
        env.ME = {user = user}
        live.START_DUNGEON()
    end
    assert(badge == 0, "missing initial icon: " .. readyEvent)
    local death = {monster = {isBoss = function() return false end}}
    live.MONSTER_DIE_LOGIC(death)
    live.MONSTER_DIE_LOGIC(death)
    assert(badge == 1 and query(user, "attack") == 17, "kill must apply once")
    team.active_pet = 1
    live.CONTINUE_DUNGEON()
    assert(badge == nil and query(user, "attack") == 7, "inactive knight")
    team.lictor_pets = {2}
    live.CONTINUE_DUNGEON()
    assert(badge == 1 and query(user, "attack") == 17, "linked knight")
end

check("LOGIN_OK")
check("CONTINUE_DUNGEON")
print("Stack startup OK")
