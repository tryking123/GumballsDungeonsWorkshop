-- Lua 5.1。参数为 CombatCards.lua。只在隔离环境模拟战斗接口，不读写游戏文件。
local W = {effects={},installers={},rules={}}
local env = setmetatable({W=W,DUNGEON_WIDTH=6,PHYSIC_ATTACK=-100},{__index=_G})
setfenv(assert(loadfile(assert(arg[1]))),env)()
local userClass = {}
local function actor(pos,hp)
    local a = {pos=pos,hp=hp,maxHp=hp,mp=20,status={},style=1}
    function a:getHp() return self.hp end
    function a:getMaxHp() return self.maxHp end
    function a:getMp() return self.mp end
    function a:getMaxMp() return 100 end
    function a:setHp(n) self.hp=n end
    function a:setMp(n) self.mp=n end
    function a:isDead() return self.hp<=0 end
    function a:isBoss() return self.boss or false end
    function a:isRemoteMonster() return false end
    function a:getAttack() return 20 end
    function a:getMagic() return 10 end
    function a:getOwner() return self.pos end
    a.dbase = {query=function(_,k) assert(k=="combat_status") return a.status end}
    return a
end
local u = setmetatable(actor(0,100),{__index=userClass})
local m,b,d = actor(1,100),actor(2,2000),actor(8,100)
local ctx = {id=501,user=u,state={data={},round=1,counters={power=3}},floor=1,
    rule={id=501,name="测试技能",cards={}},target=m,targets={m,b,d},info={}}
local blocked = false
local function card(effect,a1,a2,x,y,z)
    local index = #ctx.rule.cards+1
    local c = {index=index,effect=effect,first=a1,second=a2,value1=x or 0,value2=y or 0,value3=z or 0,
        scope="当前目标",trigger="主动",reference="",condition=""}
    ctx.rule.cards[index]=c
    ctx.state.data[index]={}
    return c
end
local checked = {}
local function apply(c)
    checked[c.effect]=true
    return W.effects[c.effect](ctx,c)
end
function W.each(f) f(ctx) end
function W.enemies() return ctx.targets end
function W.attrib(a,k) return a[k] end
function W.heal(a,n) a.hp=math.min(a.maxHp,a.hp+n) end
local kind
function W.damage(t,a,n,physical,special)
    assert(t==ctx and n>=0)
    if blocked or a.untargetable or a:isDead() then return nil end
    kind=special or (physical and "physical" or "skill")
    local lost=math.min(n,a.hp)
    a.hp=a.hp-lost
    return lost,n
end
env.User,env.ME,env.DungeonM = userClass,{user=u},{isInDungeon=function() return true end}
function userClass:die() return true end
function userClass:revive(hp) self.hp=hp self.mp=self:getMaxMp() end
env.SkillM = {calcMagicResistEffect=function(_,_,id,n) assert(id==501) return math.floor(n/2) end}
env.PropM = {combine=function() return {1,1,0} end}
env.CombatStatusM = {
    getRound=function() return ctx.state.round end,
    checkStatus=function(a,id) return a.status[id]~=nil end,
    applyStatus=function(a,id,p) a.status[id]=p return true end,
    clearStatus=function(a,id) a.status[id]=nil end,
    getStatusInfo=function(id) return {effect_style=id<=3 and 1 or 2} end
}

local hit = card("直接伤害","物理","自身攻击",150,5,32)
assert(apply(hit) and m.hp==68 and kind=="physical")
hit.first="魔法"
assert(apply(hit) and m.hp==51 and kind=="skill")
hit.first="真实"
assert(apply(hit) and m.hp==19 and kind=="pure")
blocked=true
assert(not apply(hit))
blocked=false
local bleed=card("生命流失","当前生命","至少保留1点",100)
assert(apply(bleed) and u.hp==1 and not apply(bleed))
u.hp=100
card("层数变化").reference="power"
local combo = card("多段攻击","可见敌人轮转","攻击与魔力之和",4,100,10)
combo.scope="全体可见敌人"
assert(apply(combo) and m.hp==0 and b.hp==1922 and d.hp==61)
assert(apply(combo) and b.hp==1844 and d.hp==0)
local suck=card("伤害吸血","连斩","实际生命损失",40)
assert(apply(suck) and u.hp==210)
assert(apply(suck) and u.hp==320)
ctx.info={}
assert(not apply(suck))
m.hp=10
local constant=card("多段攻击","集中同一目标","固定值",4,30,0)
assert(apply(constant) and m.hp==0)
suck.second="结算伤害"
assert(apply(suck) and u.hp==332)
suck.second="实际生命损失"
assert(apply(suck) and u.hp==336)
m.hp,m.untargetable=10,true
constant.scope,constant.first="全体可见敌人","可见敌人轮转"
local prior=b.hp
assert(apply(constant) and m.hp==10 and b.hp==prior-120)
b.untargetable=true
assert(not apply(constant))
b.untargetable,m.untargetable,b.hp=false,false,prior
m.hp,d.hp,u.hp=100,100,80
ctx.info={source=u,victim=m,damage=100,kind=env.PHYSIC_ATTACK}
local boost=card("伤害修正","普攻","提高伤害",50)
boost.trigger,boost.reference="普攻","亡灵"
assert(apply(boost) and ctx.info.damage==150)
local crit=card("暴击判定","普攻","原伤害",100,100,10)
crit.reference="power"
assert(apply(crit) and ctx.info.damage==195)
ctx.info.loss=12
suck.first,suck.trigger="普攻","普攻"
assert(apply(suck) and u.hp==84)
suck.second,ctx.info.resolved="结算伤害",30
assert(apply(suck) and u.hp==96)
u.hp=84
local splash=card("溅射伤害","同行","排除原目标",50)
splash.scope="全体可见敌人"
assert(apply(splash) and m.hp==100 and b.hp==1747 and d.hp==100)
local execute=card("斩杀或放逐","斩杀","排除",25,100)
assert(not apply(execute))
m.hp=20
m.boss=true
assert(not apply(execute))
m.boss=false
assert(apply(execute) and m.hp==0 and kind=="seckill")

m.hp=100
ctx.info={source=m,victim=u,damage=100,kind=env.PHYSIC_ATTACK}
local block=card("减伤与格挡","所有伤害","消耗魔法抵挡",20,5)
assert(apply(block) and ctx.info.damage==80 and u.mp==15)
local reflect=card("反击与反射","反射","来袭伤害",25,1)
reflect.scope="攻击来源"
assert(apply(reflect) and m.hp==80 and not apply(reflect))
local transfer=card("伤害转移","即时代受","自身承伤",50)
transfer.scope="攻击来源"
blocked=true
assert(not apply(transfer) and ctx.info.damage==80)
blocked=false
assert(apply(transfer) and ctx.info.damage==40 and m.hp==40)
local shield=card("护盾","固定值","群体反射",100,2,50)
assert(apply(shield))
W.beforeIncoming(ctx.info)
assert(ctx.info.damage==0)
ctx.floor=2
W.combatRefresh(ctx)
W.combatRefresh(ctx)
ctx.info.damage=50
W.beforeIncoming(ctx.info)
assert(ctx.info.damage==20 and m.hp==0 and d.hp==30)
assert(apply(shield))
ctx.state.round=3
W.beforeIncoming(ctx.info)
assert(ctx.info.damage==20)
local protect=card("免疫与必中","死亡","一次")
ctx.info.damage=100
assert(apply(protect) and ctx.info.damage==83)
ctx.info.damage=100
assert(not apply(protect))
local revive=card("复活","生命上限","每层",50,5,1)
function W.fire(trigger,_,info)
    assert(trigger=="死亡")
    ctx.info=info
    return apply(revive)
end
u.hp=0
W.combatRefresh(ctx)
assert(u:die({no_revive=1}) and u.hp==0)
assert(not u:die() and u.hp==50 and u.mp==20)
u.hp=0
assert(u:die())
ctx.floor=3
assert(not u:die() and u.hp==50)
ctx.floor=2
u.hp=0
assert(u:die())
u.hp=50
local status=card("施加状态","原生状态","拒绝重复",20,5)
status.reference="石肤术"
assert(apply(status) and u.status[3].reduce_damage==200 and not apply(status))
local clear=card("清除效果","指定状态","全部")
clear.scope,clear.reference="仅自己","石肤术"
assert(apply(clear) and not u.status[3])
local control=card("行动控制","冰冻","效果减半",4)
m.hp,m.boss=100,true
assert(apply(control) and m.status[105].id==407 and m.status[105].end_round==6)
clear.scope,clear.first="当前目标","负面状态"
assert(apply(clear) and not m.status[105])
local total=0
for name in pairs(checked) do total=total+1 end
assert(total==17)
print("CombatCards OK",total)
