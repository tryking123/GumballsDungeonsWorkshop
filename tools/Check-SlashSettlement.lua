-- Lua 5.1。区分原生战斗结算和画面动作，释放后不模拟第二次输入。
local install = dofile(assert(arg[1]))
local rule = {id=511, slash={name="无敌斩", hits=12, cost=0, basePercent=100, perStack=2, lifeSteal=40}}
local state = {count=0}
local grids, statuses = {}, {}
local floor, round, hits, queued, shown, groups = 1,0,0,0,0,0
local hp, heals = 100, 0
local function yes() return true end
local function noop() end

ME = { user = {
    getHp = function() return hp+50 end, -- 含护盾
    getMaxHp = function() return 100 end,
    queryAttrib = function(_,key) assert(key=="hp") return hp end,
    setHp = function(_,value)
        assert(statuses[416] and round==groups, "heal outside cast")
        hp, heals = value, heals+1
    end,
    getMagic = function() return 5 end,
    getAttack = function() return 15+state.count*10 end,
    dbase = {query = function() return statuses end}
}}
DUNGEON_GAMING = 1
DungeonM = {
    getState=function() return 1 end, currentLayer=function() return floor end,
    getCurrentDungeon=function() return grids end
}
FormulaM = {invoke=yes}
CombatStatusM = {
    getRound=function() return round end,
    checkStatus=function(_,id) return statuses[id] end,
    applyStatus=function(_,id,params) statuses[id]=params return true end,
    clearStatus=function(_,id) statuses[id]=nil end
}
SkillM = {getSequence=function() return {hit=noop} end}
CombatM = {receiveDamage=function(_,mob,value)
    assert(statuses[416] and mob.hp>0)
    hits = hits+1
    if mob.immune then return 0 end
    mob.hp = mob.hp-value
    if mob.hp<=0 then
        state.count = state.count+1
        queued = queued+1
    end
end}
local function play()
    groups = groups+1
    shown,queued = shown+queued,0
end
local view = {isActionAllDown=yes}
UIDungeonMgr = {getCurLevel=function() return view end}
event = {COMBAT_ROUND=1, PLAYER_MOVE=2}
EventMgr = {fire=function(id,data)
    if id==event.COMBAT_ROUND then
        assert(statuses[416] and groups==round)
        round = round+1
    else
        assert(id==event.PLAYER_MOVE and data.combatRound and data.pos==1)
        assert(not statuses[416] and round==groups+1)
        play()
    end
end}
workshopFx, workshopSlashFx = noop, noop
install(noop,function() return state end)
local function monster(hp)
    return {isOpened=yes, isMonster=yes, monster={hp=hp,
        isDead=function(m) return m.hp<=0 end, getHp=function(m) return m.hp end}}
end
assert(not workshopSlashUse(rule) and round==0 and groups==0)
grids[1], grids[2] = monster(1), monster(10000)
assert(workshopSlashUse(rule))
assert(hits==12 and round==1 and not statuses[416])
assert(shown==1 and queued==0 and groups==1, "death still waiting for another input")
assert(hp==232 and heals==1, "expected floor((1+11*30)*0.4) without shield, overkill or HP cap")
assert(not workshopSlashUse(rule) and round==1 and groups==1)
floor = 2
grids[1], grids[2] = monster(2), monster(2)
assert(workshopSlashUse(rule))
assert(hits==14 and round==2 and not statuses[416])
assert(shown==3 and queued==0 and groups==2 and state.count==3)
assert(hp==233 and heals==2, "round only after combining all hits")
floor, grids = 3, {monster(20)}
grids[1].monster.immune = true
assert(workshopSlashUse(rule) and hp==233 and heals==2)
floor, grids = 4, {monster(20)}
rule.slash.lifeSteal = nil
assert(workshopSlashUse(rule) and hp==233 and heals==2)
print("Slash settlement OK")
