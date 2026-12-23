-- 仓库根目录运行。只读取工坊自己的 Lua，在内存里模拟角色、计数器与技能动作。
local input = assert(io.open(arg and arg[1] or "src/Workshop.Infrastructure/StatCards.lua","rb"))
local source = input:read("*a")
input:close()
local W = {installers={},effects={},rules={}}
assert(loadstring("local W = ... "..source)) (W)
local user = {attack=20,magic=12,hp=40,max_hp=100,mp=0,max_mp=50,search_point=10,equipments={{1},{2}}}
function user:addAttrib(key,n) self[key] = self[key]+n end
function user:costAttrib(key,n) self[key] = self[key]-n end
ME = {user=user}
AttribM = {queryAttrib=function(who,name) return who[name] end}
local base = {200,"defense",3,-1}
PropM = {combine=function() return base end}
local ctx = {user=user,level=3,rule={cards={}},state={counters={},data={}}}
W.each = function(f) f(ctx) end
W.attrib = function(who,key) return AttribM.queryAttrib(who,key) end
W.heal = function(who,n) who:addAttrib("hp",n) end
for _,install in ipairs(W.installers) do install() end
local function card(effect,first,second,x,y,z,ref,trigger)
    local i = #ctx.rule.cards+1
    local c = {effect=effect,first=first,second=second,value1=x or 0,value2=y or 0,value3=z or 0,
        reference=ref or "",trigger=trigger or "常驻",index=i,condition=""}
    ctx.rule.cards[i],ctx.state.data[i] = c,{}
    return c
end
local function run(c) return W.effects[c.effect](ctx,c) end
local function tick() W.statReset(ctx,"回合") end
local function atk() return W.attrib(user,"attack") end
local pool = card("能量收支","获得","技能能量",2,3,6)
local spend = card("能量收支","扣除","技能能量",5)
local gain = card("层数变化","增加","换层",2,3,0,"剑心")
card("层数加成","攻击","每层",4,1,0,"剑心")
card("层数加成","伤害","每若干层",20,2,0,"剑心")
for i=1,12 do card("属性增减","攻击","增加点数",1,1) end
card("属性增减","攻击","增加点数",99).native = true
card("属性增减","防御","增加点数",2)
card("属性增减","攻击","增加百分比",50)
card("属性换算","生命上限","攻击",20,1)
card("属性换算","已穿装备数","攻击",1,2)
W.statSetup(ctx)
assert(ctx.state.counters["技能能量"]==3 and W.condition(ctx,{condition="层数=技能能量"}))
W.statReset(ctx,"入层")
assert(atk()==75 and W.attrib({attack=7},"attack")==7)
assert(PropM.combine(user,"attrib2","defense")[3]==5 and base[3]==3)
assert(run(pool) and run(pool) and ctx.state.counters["技能能量"]==6)
assert(run(spend) and not run(spend) and ctx.state.counters["技能能量"]==1)
W.statSetup(ctx)
assert(ctx.state.counters["技能能量"]==1)
assert(run(gain) and run(gain) and atk()==87 and W.statDamage(ctx)==20)
assert(W.condition(ctx,{condition="层数=剑心"}))
W.statReset(ctx,"入层")
assert(atk()==75 and W.statDamage(ctx)==0)
local buff=card("属性增减","攻击","增加点数",2,0,2,"","普攻")
assert(run(buff) and atk()==77)
tick()
assert(run(buff) and atk()==79)
tick()
assert(atk()==77)
tick()
assert(atk()==75)
assert(run(card("资源恢复","生命","已损百分比",50,0,2)) and user.hp==70)
tick()
assert(user.hp==85)
tick()
assert(user.hp==85 and run(card("资源恢复","魔法","魔力百分比",100,0,1)) and user.mp==12)
assert(run(card("探索点变动","获得","当前值百分比",20,5)) and user.search_point==13)
assert(not run(card("探索点变动","扣除","固定点数",14)) and user.search_point==13)
assert(run(card("探索点变动","扣除","固定点数",13)) and user.search_point==0)
local form=card("形态与光环","限时变形","轮数到期",2,0,0,"岩")
card("属性增减","攻击","增加点数",8).condition="形态=岩"
assert(run(form) and atk()==83)
tick()
assert(W.form(ctx,"岩"))
tick()
assert(not W.form(ctx,"岩") and atk()==75)
local drain=card("形态与光环","切换","能量耗尽",0,2,0,"燃烧")
assert(not run(drain) and run(pool) and run(drain))
tick()
assert(W.form(ctx,"燃烧") and ctx.state.counters["技能能量"]==1)
tick()
assert(not W.form(ctx,"燃烧") and ctx.state.counters["技能能量"]==1)
assert(not run(card("能量收支","扣除","生命",user.hp)) and user.hp==85)
local function monster(pos)
    return {getPos=function() return pos end,isDead=function() return false end}
end
local a,b=monster(2),monster(5)
local mark=card("添加印记","叠加","自然到期",1,2,2,"目标")
ctx.target,ctx.targets=a,{a,b}
assert(run(mark) and W.condition(ctx,{condition="印记=目标"}) and W.mark(ctx,b,"目标")==0)
mark.scope="全体可见敌人"
assert(run(mark) and W.mark(ctx,a,"目标")==2 and W.mark(ctx,b,"目标")==1)
W.statReset(ctx,"击杀",a)
assert(W.mark(ctx,a,"目标")==0 and W.mark(ctx,b,"目标")==1)
tick()
tick()
assert(W.mark(ctx,b,"目标")==0)
local nextHit=card("添加印记","拒绝重复","再次命中",1,0,0,"破绽")
assert(run(nextHit) and not run(nextHit))
W.statReset(ctx,"普攻",b)
assert(W.mark(ctx,a,"破绽")==1)
W.statReset(ctx,"普攻",a)
assert(W.mark(ctx,a,"破绽")==0)
assert(run(mark))
W.statReset(ctx,"入层")
assert(W.mark(ctx,a,"目标")==0 and W.mark(ctx,b,"目标")==0)
local applied
CombatM={getRound=function() return 12 end}
SkillM={queryRule=function(rule)
    return {apply=function(from,to,id,round,args)
        assert(from==user and to==user and round==12)
        applied={rule,id,args[1],args[2]}
    end}
end}
local delay=card("时间调整","两种沙漏","延长",5)
ctx.targets={}
assert(not run(delay) and not applied)
ctx.targets={a,b}
assert(run(delay) and table.concat(applied,",")=="global_add_cd,11412,0,5")
assert(run(card("时间调整","全场","暂停",3)) and table.concat(applied,",")=="stop_action,201,3,1")
card("属性换算","魔力","攻击",2,1)
card("属性换算","攻击","魔力",2,1)
assert(atk()==81 and W.attrib(user,"magic")==45)
print("StatCards OK")
