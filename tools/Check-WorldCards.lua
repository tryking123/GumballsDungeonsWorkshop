-- 从仓库根目录用 Lua 5.1 运行。仅模拟模块接口，不加载游戏或存档。
local path = arg and arg[1] or "src/Workshop.Infrastructure/WorldCards.lua"
local cards = {}
for i = 1,12 do cards[i] = {native={200,"attack",3,1,0}} end
cards[13] = {native={245,"7258",1,0,1}}
cards[14] = {native={246,"7258",2,0,2}}
cards[15] = {effect="道具补给"}
cards[16] = {native={999,"1",1,0,0}}
local W = {effects={},rules={{ids={[510]=1,[514]=5},cards=cards}}}
local pet = {classId=7,getSpecial=function() return 101 end}
local user = {pets={[7]=pet},getActivePet=function() return pet end}
local callbacks,records,bonuses = {},{},{}
local env = setmetatable({
    W=W,ME={user=user},event={LOGIN_OK=1},
    EventMgr={
        register=function(name,event,fn) assert(event==1) callbacks[#callbacks+1]=fn end,
        removeAll=function(name) assert(name=="WorkshopWorldLinks") end
    },
    FormulaM={invoke=function(key,actor,skill)
        assert(key=="CALC_FINAL_SKILL" and (actor==user or actor==pet) and skill==101)
        return 105
    end},
    PropM={
        query=function(id,key) assert(key=="lictor") return id==999 and 0 or 1 end,
        record=function(actor,list,key)
            assert(actor==user and key=="skill")
            records[#records+1]=list
        end
    }
}, {__index=_G})
setfenv(assert(loadfile(path)),env)()
assert(not W.installWorld() and not W.installWorld() and #callbacks==1)

local mapped = 514
env.SkillM = {
    apply_passive_skills=function(actor,ids,n) return n end,
    workshopMapped=function(p,skill,final)
        assert(p==pet and skill==101 and final==105)
        return mapped
    end
}
assert(W.installWorld() and W.installWorld())
local apply = env.SkillM.apply_passive_skills
assert(apply(user,{101,101},8)==8)
assert(#records==1 and #records[1]==14 and records[1][13][1]==245 and records[1][14][1]==999)
for i = 1,12 do
    local row = records[1][i]
    assert(row[1]==200 and row[2]=="attack" and row[3]==7 and row[4]==-1)
end
mapped = 510
apply(user,{101})
assert(#records==2 and records[2][12][3]==3)
apply(user,{999})
apply({}, {101})
mapped = 105
apply(user,{101})
assert(#records==2)

-- 链接模块后加载。保留原有列表，过滤仅主战属性，不影响队外角色。
mapped = 514
env.LictorM = {fetchProp=function() return {{900}} end}
callbacks[1]()
assert(W.installWorld())
local list = env.LictorM.fetchProp(pet)
assert(#list==14 and list[1][1]==900 and list[13][3]==7 and list[14][1]==246)
assert(#env.LictorM.fetchProp({classId=7})==1)

-- 同一技能下两张补给卡各计各的间隔。
env.ItemM = {query=function(id) return id==4021 end}
env.BonusM = {doBonus=function(b,source)
    assert(source=="item_per2floor" and b[1]==1 and b[2]==4021)
    bonuses[#bonuses+1]=b[3]
end}
local supply = W.effects["道具补给"]
local ctx = {state={data={{},{}}}}
local a = {index=1,reference="4021",value1=2,value2=2}
local b = {index=2,reference="4021",value1=3,value2=2}
assert(not supply(ctx,a) and not supply(ctx,b) and #bonuses==0)
assert(supply(ctx,b) and supply(ctx,a) and bonuses[1]==3 and bonuses[2]==2)
assert(not supply(ctx,a) and supply(ctx,a))
a.reference = "999"
assert(not supply(ctx,a) and #bonuses==3 and ctx.state.data[1].ticks==0)
print("WorldCards: OK")
