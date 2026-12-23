-- 只执行工坊注册的效果函数。玩家填写的文本仅作表键、名称和说明。
local active,owner,progress = {},nil,nil
local mixed = "workshop_cards_v1"
local lookup, buttons = {},{}
local counted = setmetatable({}, {__mode="k"})
local busy, dealing = false,0
local function addButton(rule,grant,caption)
    local button = {id=tostring(rule.id).."/"..tostring(#rules+1),name=rule.name,desc=rule.desc,
        icon=rule.icon,rule=rule,caption=caption or "效果数"}
    if grant then
        button.grant=grant
        button.icon=rule.slashIcon ~= "" and rule.slashIcon or rule.icon
        local note=grant.value2>0 and "每层 "..grant.value2.." 次" or "不限次数"
        if grant.value3>0 then note=note.." 冷却 "..grant.value3.." 轮" end
        button.active={name=grant.reference,cost=grant.value1,effect="",note=note,resource=grant.second}
    end
    rules[#rules+1]=button
    buttons[rule]=buttons[rule] or {}
    table.insert(buttons[rule],button)
end
for _,rule in ipairs(W.rules) do
    for id in pairs(rule.ids) do lookup[id]=rule end
    local grants,hasAction,caption={},false,nil
    rule.events={}
    for _,c in ipairs(rule.cards) do
        if c.effect=="授予招式" then grants[#grants+1]=c end
        if c.effect=="层数变化" or c.effect=="能量收支" then caption=caption or (c.reference~="" and c.reference or c.second) end
        if c.trigger=="主动" then hasAction=true end
        if not c.native and c.trigger~="常驻" and c.effect~="分支结算" then
            local trigger=c.trigger
            if trigger=="普攻" and (c.effect=="伤害吸血" or c.effect=="溅射伤害") then trigger="命中后" end
            rule.events[trigger]=rule.events[trigger] or {}
            table.insert(rule.events[trigger],c)
            local prev=rule.cards[c.index-1]
            if prev and prev.effect=="分支结算" then c.branch=prev end
        end
    end
    if hasAction and #grants==0 then
        grants[1]={index=0,reference=rule.name,second="无消耗",value1=0,value2=0,value3=0}
    end
    if rule.icon~="" or rule.hit or caption and #grants==0 then addButton(rule,nil,caption) end
    for _,grant in ipairs(grants) do addButton(rule,grant) end
end

function W.each(fn)
    if ME and ME.user==owner and owner and DungeonM.isInDungeon() then
        for _,ctx in ipairs(active) do fn(ctx) end
    end
end
function W.attrib(actor,name)
    return tonumber(AttribM.queryAttrib(actor,name)) or 0
end
function W.heal(actor,n)
    if n<=0 then return false end
    actor:addAttrib("hp",math.floor(n),"workshop_cards")
    return true
end
function W.enemies()
    local found, seen, targets={},{},{}
    for pos,grid in pairs(DungeonM.getCurrentDungeon() or {}) do
        local m=grid.monster
        if m and not seen[m] and grid:isOpened() and grid:isMonster() and not m:isDead() and m:getHp()>0 then
            found[#found+1]={pos=pos,m=m}
            seen[m]=true
        end
    end
    table.sort(found,function(a,b) return a.pos<b.pos end)
    for _,entry in ipairs(found) do targets[#targets+1]=entry.m end
    return targets
end
local function allowed(m,id)
    return m and not m:isDead() and m:getHp()>0 and FormulaM.invoke("CAN_TARGET_INJURED",m,id)
        and FormulaM.invoke("CAN_AUDIENCE_INJURED",m,id)
end
function W.damage(ctx,to,n,physical,special)
    if n<=0 then return 0,0 end
    if not allowed(to,ctx.id) then return nil end
    local actor, before=ctx.user,to:getHp()
    local rate=W.statDamage(ctx)
    n=math.floor(n*math.max(0,100+rate)/100)
    if n<=0 then return 0,0 end
    if not SkillM.getSequence(to) then SkillM.initSequence(actor,to,ctx.id) end
    SkillM.getSequence(to):hit(actor,to,ctx.id)
    if ctx.info and to.getOwner then ctx.info.pos=ctx.info.pos or to:getOwner() end
    local payload={level=ctx.level,assailantInfo={skill_id=ctx.id}}
    dealing=dealing+1
    local ok,err
    if special=="seckill" then
        ok,err=pcall(CombatM.doDamage,actor,to,before,0,false,{seckill=true})
    elseif special=="pure" then
        ok,err=pcall(CombatM.doDamage,actor,to,n,ctx.id,false,payload)
    else
        ok,err=pcall(CombatM.receiveDamage,actor,to,n,physical and PHYSIC_ATTACK or ctx.id,payload)
    end
    dealing=dealing-1
    if not ok then error(err,0) end
    local loss=math.max(0,before-math.max(0,to:getHp()))
    return loss,type(err)=="number" and math.max(0,err) or loss
end
local function available(ctx,grant)
    if grant.second=="技能能量" then return ctx.state.counters["技能能量"] or 0 end
    if grant.second=="无消耗" then return 0 end
    local name=grant.second=="魔法" and "mp" or grant.second=="生命" and "hp" or "search_point"
    return math.max(0,W.attrib(ctx.user,name)-(name=="hp" and 1 or 0)),name
end
local function redraw()
    for _,rule in ipairs(W.rules) do
        local state
        for _,ctx in ipairs(active) do if ctx.rule==rule then state=ctx break end end
        for _,btn in ipairs(buttons[rule] or {}) do
            local n
            if state then
                if btn.grant then n=available(state,btn.grant)
                else n=state.state.counters[btn.caption] or (btn.caption=="效果数" and #rule.cards or 0) end
            end
            pcall(workshopStackChanged,btn,n)
        end
    end
end
local function commit()
    if progress and owner and DungeonM.isInDungeon() then
        DungeonM.setDungeonMixedField(mixed,progress)
        redraw()
    end
end
local function matches(ctx,c)
    local cond=c.condition
    if cond=="" then return true end
    if cond=="普通怪" or cond=="首领" then
        return ctx.target and (not not ctx.target:isBoss())==(cond=="首领")
    end
    if string.sub(cond,1,#"招式=")=="招式=" then return cond=="招式="..(ctx.info.action or "") end
    return W.condition(ctx,c)
end
local function eligible(ctx,c)
    if not matches(ctx,c) then return false end
    if c.trigger=="入层" and (c.effect=="层数变化" or c.effect=="能量收支") then
        if c.interval==0 or ctx.floor==1 or (ctx.floor-1)%c.interval~=0 then return false end
    elseif c.interval>1 then
        local data=ctx.state.data[c.index]
        data.events=(data.events or 0)+1
        if data.events%c.interval~=0 then return false end
    elseif c.interval==0 then return false end
    return c.chance==100 or (c.chance>0 and math.random(100)<=c.chance)
end
local function dispatch(base,trigger,target,info)
    local ctx={user=base.user,rule=base.rule,id=base.id,level=base.level,state=base.state,
        floor=base.floor,info=info,target=target,trigger=trigger}
    if trigger=="回合" then ctx.state.round=ctx.state.round+1 end
    if trigger=="入层" or trigger=="回合" or trigger=="普攻" then W.statReset(ctx,trigger,target) end
    local cards=base.rule.events[trigger] or {}
    local choices,totals={},{}
    for _,c in ipairs(cards) do
        if c.branch then
            local key=c.branch.reference
            totals[key]=(totals[key] or 0)+c.branch.value1
            if math.random(totals[key])<=c.branch.value1 then choices[key]=c.index end
        end
    end
    local any=false
    for _,c in ipairs(cards) do
        if not c.branch or choices[c.branch.reference]==c.index then
            if c.target=="敌方" then
                ctx.targets=W.enemies()
                ctx.target=target or ctx.targets[1]
            else
                ctx.targets=ctx.targets or {}
                ctx.target=target
            end
            if eligible(ctx,c) then
                for round=1,c.rounds do
                    if W.effects[c.effect](ctx,c)~=false then
                        any=true
                        info.cost=math.max(info.cost or 0,c.turnCost)
                    end
                end
            end
        end
    end
    if trigger=="主动" and any or trigger=="击杀" or trigger=="受伤" then W.statReset(ctx,trigger,target) end
    return any
end
local depth=0
function W.fire(trigger,target,info,only)
    if depth>=12 or not owner or not ME or owner~=ME.user or not DungeonM.isInDungeon() then return false end
    depth=depth+1
    local any=false
    info=info or {}
    for _,ctx in ipairs(active) do
        if not only or ctx==only then
            local ok,result=pcall(dispatch,ctx,trigger,target,info)
            if not ok then
                info.failed=true
                if print then print("WorkshopCards",ctx.id,trigger,result) end
            elseif result then any=true end
        end
    end
    depth=depth-1
    if depth==0 then commit() end
    return any
end
local function clear()
    active,progress,owner={},{},nil
    counted=setmetatable({}, {__mode="k"})
    redraw()
end
local function refresh()
    local user=ME and ME.user
    local floor=user and user.dbase and user.pets and DungeonM.isInDungeon() and DungeonM.currentLayer()
    if type(floor)~="number" or floor<1 then return end
    owner=user
    progress=DungeonM.getDungeonMixedField(mixed) or {}
    local team={}
    local function add(key)
        local pet=user.pets[key]
        local skill=pet and pet:getSpecial()
        if not skill then return end
        local id=FormulaM.invoke("CALC_FINAL_SKILL",pet,skill)
        if SkillM.workshopMapped then id=SkillM.workshopMapped(pet,skill,id) end
        if lookup[id] then team[lookup[id]]=team[lookup[id]] or id end
    end
    add(user.dbase:query("active_pet"))
    for _,k in ipairs(user.dbase:query("lictor_pets") or {}) do add(k) end
    active={}
    for _,rule in ipairs(W.rules) do
        local id=team[rule]
        if id then
            local key=tostring(rule.id)
            local state=progress[key] or {data={},counters={},round=0,seen={},casts={}}
            progress[key]=state
            for i=1,#rule.cards do state.data[i]=state.data[i] or {} end
            active[#active+1]={user=user,id=id,level=rule.ids[id],rule=rule,state=state,floor=floor}
        end
    end
    for _,ctx in ipairs(active) do
        local state=ctx.state
        W.statSetup(ctx)
        W.combatRefresh(ctx)
        if not state.entered then
            state.entered=true
            W.fire("入场",nil,{},ctx)
        end
        if state.lastFloor~=floor and state.seen[tostring(floor)] then W.statReset(ctx,"入层",nil) end
        state.lastFloor=floor
        if not state.seen[tostring(floor)] then
            state.seen[tostring(floor)]=true
            W.fire("入层",nil,{},ctx)
        end
    end
    if #active>0 then commit() else redraw() end
end
local function cast(button)
    refresh()
    local ctx
    W.each(function(t) if button.rule==t.rule then ctx=t end end)
    if not ctx or not button.grant or DungeonM.getState()~=DUNGEON_GAMING or ctx.user:getHp()<=0 then
        return false,"当前不能释放"
    end
    local view=UIDungeonMgr and UIDungeonMgr.getCurLevel()
    if view and view.isActionAllDown and not view:isActionAllDown() then return false,"请等待动作结束" end
    local grant,state=button.grant,ctx.state
    local amount,resource=available(ctx,grant)
    if amount<grant.value1 then return false,"资源不足" end
    local key=tostring(grant.index)
    local slot=state.casts[key] or {floors={}}
    local floor=tostring(ctx.floor)
    if grant.value2>0 and (slot.floors[floor] or 0)>=grant.value2 then return false,"本层次数已用完" end
    if slot.ready and slot.ready>state.round then return false,"招式冷却中" end
    local info={action=grant.reference}
    if not W.fire("主动",nil,info,ctx) then
        return false,info.failed and "结算异常，请检查本局进度" or "没有可生效的目标或条件"
    end
    state.casts[key]=slot
    slot.floors[floor]=(slot.floors[floor] or 0)+1
    slot.ready=state.round+grant.value3
    if resource then ctx.user:costAttrib(resource,grant.value1)
    elseif grant.value1>0 then state.counters["技能能量"]=math.max(0,(state.counters["技能能量"] or 0)-grant.value1) end
    pcall(workshopFx,ctx.rule,"cast",ctx.user)
    commit()
    if info.cost==1 then EventMgr.fire(event.COMBAT_ROUND,{pos=info.pos,isDelay=true}) end
    if info.pos or info.cost==1 then EventMgr.fire(event.PLAYER_MOVE,{pos=info.pos,combatRound=info.cost==1}) end
    return true
end
workshopStackUse=function(btn)
    if busy then return false,"正在释放" end
    busy=true
    local ok,used,why=pcall(cast,btn)
    busy=false
    if not ok then return false,"结算中断，请检查本局进度" end
    return used,why
end

local function hookDamage()
    local receive=CombatM.receiveDamage
    local function after(info,hp,...)
        info.loss=math.max(0,hp-math.max(0,info.victim:getHp()))
        local resolved=select(1,...)
        info.resolved=type(resolved)=="number" and math.max(0,resolved) or info.loss
        W.fire("命中后",info.victim,info)
        return ...
    end
    function CombatM.receiveDamage(from,to,value,kind,...)
        if owner and ME and owner==ME.user and #active>0 and DungeonM.isInDungeon() and type(value)=="number" and value>0 then
            local info={source=from,victim=to,kind=kind,damage=value}
            if to==owner and from~=owner then
                W.beforeIncoming(info)
                W.fire("受伤",from,info)
                if info.damage>=owner:getHp() then W.fire("致命",from,info) end
                value=math.max(0,math.floor(info.damage))
            elseif from==owner and dealing==0 and kind==PHYSIC_ATTACK and to and to.isBoss then
                W.each(function(ctx)
                    info.damage=math.floor(info.damage*math.max(0,100+W.statDamage(ctx))/100)
                    if ctx.rule.hit then pcall(workshopFx,ctx.rule,"hit",to) end
                end)
                W.fire("普攻",to,info)
                local hp=to:getHp()
                return after(info,hp,receive(from,to,math.max(0,math.floor(info.damage)),kind,...))
            end
        end
        return receive(from,to,value,kind,...)
    end
end
local function install(deferred)
    W.installWorld()
    if not (SkillM and SkillM.hit and AttribM and AttribM.queryAttrib and CombatM and CombatM.receiveDamage
        and CombatStatusM and DungeonM and DungeonM.currentLayer and FormulaM and FormulaM.invoke) then return false end
    if SkillM.workshopCardsV1 then return true end
    for _,init in ipairs(W.installers) do init() end
    hookDamage()
    local function listen(name,fn)
        if event[name] then EventMgr.register("WorkshopCards",event[name],fn) end
    end
    EventMgr.removeAll("WorkshopCards")
    for _,name in ipairs({"START_DUNGEON","CONTINUE_DUNGEON","DUNGEON_AREADY","NEXT_FLOOR",
        "BACK_FLOOR","UI_DUNGEON_MAIN_FINISH"}) do listen(name,refresh) end
    listen("LEAVE_DUNGEON",clear)
    listen("COMBAT_ROUND",function(info) W.fire("回合",nil,info or {}) end)
    listen("MONSTER_DIE_LOGIC",function(info)
        local m=info and info.monster
        if m and not counted[m] then counted[m]=true W.fire("击杀",m,{monster=m}) end
    end)
    listen("MONSTER_REVIVE",function(info)
        if info and info.pos then
            for m in pairs(counted) do if m:getOwner()==info.pos then counted[m]=nil end end
        end
    end)
    SkillM.workshopCardsV1=true
    EventMgr.removeAll("WorkshopCardInit")
    if deferred then refresh() end
    return true
end
local source=get_skill_CSV
function get_skill_CSV()
    local rows=source()
    if EventMgr and event and not install(false) then
        EventMgr.removeAll("WorkshopCardInit")
        for _,name in ipairs({"LOGIN_OK","DUNGEON_PREPARE_OVER","START_DUNGEON","CONTINUE_DUNGEON",
            "DUNGEON_AREADY","UI_DUNGEON_MAIN_FINISH","NEXT_FLOOR"}) do
            if event[name] then EventMgr.register("WorkshopCardInit",event[name],function() install(true) end) end
        end
    end
    return rows
end
