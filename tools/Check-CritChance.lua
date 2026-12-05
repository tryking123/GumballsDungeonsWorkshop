-- Lua 5.1，参数为 StackSkillLogic.Source(false,false,false,true) 的明文。
-- 用确定的点数检验概率边界，不读取游戏文件或修改原生随机种子。
local rolls, fx, listeners, progress = {}, 0, {}, nil
local function noop() end
local team = {active_pet = 1, lictor_pets = {}}
local user = {pets = {}, dbase = {query = function(_,key) return team[key] end}}
local target = {isBoss = function() return false end}
local function rule(id, rate, chance)
    user.pets[id] = {getSpecial = function() return id end}
    return {id = id, ids = {[id] = true}, initial = 3, cap = 0, interval = 0, attack = 10,
            critical = true, critBase = rate, critGain = 2, critChance = chance, hit = true}
end
local combat = {receiveDamage = function(_,_,value) return value end}
local env = setmetatable({
    rules = {rule(1, 100, 35), rule(2, 200, 50), rule(3, 300)}, PHYSIC_ATTACK = 0,
    ME = {user = user}, CombatM = combat, SkillM = {},
    math = setmetatable({random = function(a,b)
        assert(a == 1 and b == 100)
        return assert(table.remove(rolls,1), "unexpected critical roll")
    end, randomseed = function() error("unexpected seed change") end}, {__index = math}),
    get_skill_CSV = function() return {} end, installStatusNames = noop, workshopStackChanged = noop,
    workshopFx = function() fx = fx + 1 end,
    AttribM = {queryAttrib = function() return 10 end},
    CombatStatusM = {getStatusName = noop}, FormulaM = {invoke = function(_,_,id) return id end},
    DungeonM = {isInDungeon = function() return true end, currentLayer = function() return 1 end,
                getDungeonMixedField = function() return progress end,
                setDungeonMixedField = function(_,p) progress = p end},
    event = setmetatable({}, {__index = function(_,k) return k end}),
    EventMgr = {removeAll = noop, register = function(_,k,f) listeners[k] = f end}
}, {__index = _G})
function env.SkillM.hit(from,to,kind)
    assert(combat.receiveDamage(from,to,0,kind) == 0)
    assert(combat.receiveDamage(from,to,107,511) == 107) -- 同次攻击附带的技能伤害
    local first = combat.receiveDamage(from,to,101,kind)
    assert(combat.receiveDamage(from,to,101,kind) == 101)
    return first
end
setfenv(assert(loadfile(assert(arg[1]))), env)()
env.get_skill_CSV()
listeners.START_DUNGEON()
local function check(damage, effects, ...)
    fx, rolls = 0, {...}
    assert(env.SkillM.hit(user,target,0) == damage)
    assert(fx == effects and #rolls == 0)
end
assert(env.AttribM.queryAttrib(user,"attack") == 40)
check(107, 1, 35)
check(101, 1, 36) -- 普攻未暴击，仍显示击中特效
assert(env.SkillM.hit(user,target,511) == 101 and fx == 1)
assert(combat.receiveDamage(user,target,101,511) == 101) -- 无敌斩直接结算
team.lictor_pets = {2}
listeners.CONTINUE_DUNGEON()
check(208, 2, 35, 50) -- 两项同时触发，取较高倍率
check(107, 2, 35, 51)
check(208, 2, 36, 50)
check(101, 2, 36, 51)
team.lictor_pets = {3}
listeners.CONTINUE_DUNGEON()
check(309, 2, 36) -- 未提供概率的旧作品必定触发
print("Critical chance OK")
