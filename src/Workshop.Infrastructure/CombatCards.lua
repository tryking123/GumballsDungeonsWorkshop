do
    local effects = W.effects
    local floor, min, max = math.floor, math.min, math.max
    local function rate(n,percent)
        return floor(n*percent/100)
    end
    local function limited(n,limit)
        if limit > 0 then return min(n,limit) end
        return n
    end
    local function alive(m)
        return m and m.getHp and m.isDead and not m:isDead() and m:getHp() > 0
    end
    local function targets(ctx,c)
        if c.scope == "仅自己" then return {ctx.user} end
        local list = {}
        for _,m in ipairs(ctx.targets or W.enemies()) do
            if alive(m) then list[#list+1] = m end
        end
        if #list == 0 or c.scope == "全体可见敌人" then return list end
        if c.scope == "随机可见敌人" then return {list[math.random(1,#list)]} end
        if c.scope == "最低生命者" then
            local low = list[1]
            for _,m in ipairs(list) do
                if m:getHp() < low:getHp() then low = m end
            end
            return {low}
        end
        local target = ctx.target
        if c.scope == "攻击来源" then target = ctx.info.source end
        for _,m in ipairs(list) do
            if m == target then return {m} end
        end
        return {}
    end
    local species = {["亡灵"]=1,["野兽"]=2,["元素"]=4,["植物"]=8,["人类"]=16,["恶魔"]=32,["机械"]=64}
    local function matches(m,filter)
        if filter == "" then return true end
        if not m or not m.isBoss then return false end
        if filter == "首领" then return m:isBoss() end
        if filter == "普通怪" then return not m:isBoss() end
        return species[filter] and tonumber(m.style) == species[filter]
    end
    local function source(c,info)
        if c.first == "所有伤害" then return true end
        if c.first == "普攻" then return info.kind == PHYSIC_ATTACK end
        return c.first == "法术" and type(info.kind) == "number" and info.kind > 0 and SkillM.query(info.kind) ~= nil
    end
    local function counter(ctx,effect)
        for _,card in ipairs(ctx.rule.cards) do
            if card.effect == effect and (effect == "层数变化" or card.second == "技能能量"
                or card.second == "独立计数" or card.second == "连斩剑气") then
                local key = card.reference ~= "" and card.reference or card.second
                return ctx.state.counters[key] or 0
            end
        end
        return 0
    end
    local function base(ctx,m,name)
        if name == "自身攻击" then return ctx.user:getAttack() end
        if name == "自身魔力" then return ctx.user:getMagic() end
        if name == "攻击与魔力之和" then return ctx.user:getAttack()+ctx.user:getMagic() end
        if name == "目标攻击" then return m:getAttack() end
        if name == "目标当前生命" then return m:getHp() end
        if name == "目标生命上限" then return m:getMaxHp() end
        if name == "能量" then return counter(ctx,"能量收支") end
        if name == "层数" then return counter(ctx,"层数变化") end
        return 100
    end
    -- 本次施放的累计值只在同一事件内有效，不把敌人对象写入存档。
    local function strike(ctx,c,m,n,physical,kind)
        if n <= 0 then return false end
        local loss,resolved = W.damage(ctx,m,n,physical,kind)
        if type(loss) ~= "number" then return false end
        local info = ctx.info
        info.strikes = info.strikes or {}
        local rule = info.strikes[ctx.rule.id] or {}
        info.strikes[ctx.rule.id] = rule
        local total = rule[c.effect] or {resolved=0,loss=0}
        rule[c.effect] = total
        total.resolved = total.resolved+(resolved or loss)
        total.loss = total.loss+max(0,loss)
        return true
    end
    effects["直接伤害"] = function(ctx,c)
        local used = false
        for _,m in ipairs(targets(ctx,c)) do
            local n = rate(base(ctx,m,c.second),c.value1)+c.value2
            if c.first == "魔法" then n = SkillM.calcMagicResistEffect(ctx.user,m,ctx.id,n) end
            used = strike(ctx,c,m,limited(n,c.value3),c.first == "物理",c.first == "真实" and "pure" or nil) or used
        end
        return used
    end
    effects["多段攻击"] = function(ctx,c)
        local list = targets(ctx,c)
        local hits, i = 0, 1
        while hits < c.value1 and #list > 0 do
            for j=#list,1,-1 do
                if not alive(list[j]) then
                    if j < i then i = i-1 end
                    table.remove(list,j)
                end
            end
            if #list == 0 then break end
            if i > #list then i = 1 end
            if c.first == "随机分配" then i = math.random(1,#list) end
            local m = list[i]
            local bonus = c.value3 > 0 and counter(ctx,"层数变化")*c.value3 or 0
            if strike(ctx,c,m,rate(base(ctx,m,c.second),c.value2+bonus)) then
                hits,i = hits+1,i+1
            else
                -- 原生目标检查未通过时，本段交给下一名可用目标。
                table.remove(list,i)
            end
        end
        return hits > 0
    end
    effects["生命流失"] = function(ctx,c)
        local hp = W.attrib(ctx.user,"hp")
        local n = c.value1
        if c.first ~= "固定值" then n = rate(c.first == "当前生命" and hp or ctx.user:getMaxHp(),n) end
        if hp <= 1 or n <= 0 then return false end
        ctx.user:setHp(max(1,hp-n))
        return true
    end
    effects["伤害修正"] = function(ctx,c)
        local info = ctx.info
        local m = c.trigger == "普攻" and info.victim or info.source
        if info.damage <= 0 or not source(c,info) or not matches(m,c.reference) then return false end
        local delta = c.second == "提高伤害" and c.value1 or -c.value1
        info.damage = rate(info.damage,100+delta)
        return true
    end
    effects["暴击判定"] = function(ctx,c)
        local info = ctx.info
        if info.damage <= 0 or c.value1 == 0 or (c.value1 < 100 and math.random(1,100) > c.value1) then return false end
        local n = c.second == "基础攻击" and ctx.user:getAttack() or info.damage
        local count = ctx.state.counters[c.reference] or 0
        info.damage = rate(n,c.value2+c.value3*count)
        return true
    end
    local function near(origin,m,c)
        if c.first == "全体" then return true end
        local a,b = origin:getOwner(),m:getOwner()
        if type(a) ~= "number" or type(b) ~= "number" then return false end
        local dx = math.abs((a-1)%DUNGEON_WIDTH-(b-1)%DUNGEON_WIDTH)
        local dy = math.abs(floor((a-1)/DUNGEON_WIDTH)-floor((b-1)/DUNGEON_WIDTH))
        if c.first == "同行" then return dy == 0 end
        if c.first == "同列" then return dx == 0 end
        if c.first == "十字" and dx ~= 0 and dy ~= 0 then return false end
        return max(dx,dy) <= c.value2
    end
    effects["溅射伤害"] = function(ctx,c)
        local origin = ctx.info.victim
        local n = rate(ctx.info.damage,c.value1)
        if not origin or n <= 0 then return false end
        local used = false
        for _,m in ipairs(targets(ctx,c)) do
            if (m ~= origin or c.second == "包含原目标") and near(origin,m,c) then
                if W.damage(ctx,m,n) ~= nil then used = true end
            end
        end
        return used
    end
    effects["斩杀或放逐"] = function(ctx,c)
        local used = false
        for _,m in ipairs(targets(ctx,c)) do
            if (not m:isBoss() or c.second ~= "排除") and (m:isBoss() or c.second ~= "仅首领")
                and m:getHp()*100 <= m:getMaxHp()*c.value1 and (c.value2 == 100 or math.random(1,100) <= c.value2)
                and PropM.combine(m,"immunity","seckill")[3] <= 0 and PropM.combine(m,"immunity_seckill",1)[3] <= 0 then
                if W.damage(ctx,m,m:getHp(),false,"seckill") ~= nil then used = true end
            end
        end
        return used
    end
    effects["伤害吸血"] = function(ctx,c)
        local info = ctx.info
        if c.trigger == "主动" then
            local rule = info.strikes and info.strikes[ctx.rule.id]
            info = rule and rule[c.first == "连斩" and "多段攻击" or "直接伤害"]
        end
        if not info or not matches(info.victim,c.reference) then return false end
        local n = limited(rate(c.second == "实际生命损失" and info.loss or info.resolved or info.loss,c.value1),c.value2)
        if n <= 0 then return false end
        if c.first == "连斩" then
            ctx.user:setHp(W.attrib(ctx.user,"hp")+n)
        else
            W.heal(ctx.user,n)
        end
        return true
    end
    effects["减伤与格挡"] = function(ctx,c)
        local info = ctx.info
        if info.damage <= 0 or not source(c,info) then return false end
        if c.second == "消耗魔法抵挡" then
            local mp = W.attrib(ctx.user,"mp")
            if mp < c.value2 then return false end
            ctx.user:setMp(mp-c.value2)
        end
        if c.second == "完全格挡" then info.damage = 0
        elseif c.second == "比例减免" then info.damage = rate(info.damage,100-c.value1)
        else info.damage = max(0,info.damage-c.value1) end
        return true
    end
    -- 由反射、转移造成的反向伤害不可再次产生同类反应。
    local reacting = false
    local function react(ctx,m,n,physical)
        if reacting then return nil end
        reacting = true
        local ok,loss = pcall(W.damage,ctx,m,n,physical)
        reacting = false
        if not ok then error(loss,0) end
        return loss
    end
    local function shieldAt(ctx,c)
        local state = ctx.state.data[c.index]
        local shield = state and state.shield
        if not shield then return end
        if shield.expires and ctx.state.round >= shield.expires then
            state.shield = nil
            return
        end
        if shield.floor ~= ctx.floor then
            shield.hp = rate(shield.hp,c.value3)
            shield.floor = ctx.floor
            if shield.hp <= 0 then state.shield = nil return end
        end
        return shield
    end
    local function absorb(ctx,c,info)
        local shield = shieldAt(ctx,c)
        if not shield then return end
        local n = min(info.damage,shield.hp)
        shield.hp = shield.hp-n
        shield.lost = shield.lost+n
        info.damage = info.damage-n
        if shield.hp == 0 then
            ctx.state.data[c.index].shield = nil
            if c.second == "群体反射" then
                for _,m in ipairs(W.enemies()) do react(ctx,m,shield.lost) end
            end
        end
    end
    function W.beforeIncoming(info)
        W.each(function(ctx)
            for _,c in ipairs(ctx.rule.cards) do
                if info.damage > 0 and c.effect == "护盾" then absorb(ctx,c,info) end
            end
        end)
    end
    effects["护盾"] = function(ctx,c)
        local n = c.value1
        if c.first == "生命上限" then n = rate(ctx.user:getMaxHp(),n)
        elseif c.first == "魔力" then n = rate(ctx.user:getMagic(),n) end
        if n <= 0 then return false end
        local shield = {hp=n,lost=0,floor=ctx.floor}
        if c.value2 > 0 then shield.expires = ctx.state.round+c.value2 end
        ctx.state.data[c.index].shield = shield
        if c.trigger == "受伤" and ctx.info.damage > 0 then absorb(ctx,c,ctx.info) end
        return true
    end
    effects["反击与反射"] = function(ctx,c)
        local m = targets(ctx,c)[1]
        if reacting or not m or ctx.info.damage <= 0 or (c.first == "反弹远程" and not m:isRemoteMonster()) then return false end
        local state,round = ctx.state.data[c.index],ctx.state.round
        if state.reactRound ~= round then state.reactRound,state.reacts = round,0 end
        if c.value2 > 0 and state.reacts >= c.value2 then return false end
        local n = rate(c.second == "来袭伤害" and ctx.info.damage or ctx.user:getAttack(),c.value1)
        if n <= 0 then return false end
        if react(ctx,m,n,c.first == "反击") == nil then return false end
        state.reacts = state.reacts+1
        return true
    end
    effects["伤害转移"] = function(ctx,c)
        local m = targets(ctx,c)[1]
        local n = rate(ctx.info.damage,c.value1)
        if not m or n <= 0 then return false end
        local loss = react(ctx,m,n)
        if not loss or loss <= 0 then return false end
        ctx.info.damage = ctx.info.damage-min(n,loss)
        return true
    end
    effects["免疫与必中"] = function(ctx,c)
        local state = ctx.state.data[c.index]
        if state.blocked and (c.second == "一次" and c.value2 == 0 or ctx.floor < state.blocked+c.value2) then return false end
        if c.second == "限时" then
            local s = CombatStatusM
            if s.checkStatus(ctx.user,416) or not s.applyStatus(ctx.user,416,
                {id=459,key=1,value=1,end_round=s.getRound(ctx.user)+c.value1}) then return false end
        else
            if ctx.info.damage <= 0 then return false end
            if c.first == "死亡" then
                local hp = ctx.user:getHp()
                if hp <= 0 or ctx.info.damage < hp then return false end
                ctx.info.damage = hp-1
            else ctx.info.damage = 0 end
        end
        state.blocked = ctx.floor
        return true
    end
    -- 复活仅在原生死亡入口确认生命耗尽后执行，保留禁止复活标记与原生失败处理。
    effects["复活"] = function(ctx,c)
        local u,state = ctx.user,ctx.state.data[c.index]
        if not ctx.info.cardDeath or u:getHp() > 0 then return false end
        state.revived = state.revived or {}
        local key = c.second == "每层" and tostring(ctx.floor) or "run"
        local prior = state.revived[key] or 0
        if prior >= c.value3 then return false end
        local mp = min(u:getMaxMp(),u:getMp()+c.value2)
        local hp = c.first == "生命上限" and rate(u:getMaxHp(),c.value1) or c.value1
        u:revive(min(u:getMaxHp(),max(1,hp)),ctx.rule.name)
        if u:getHp() <= 0 then return false end
        state.revived[key] = prior+1
        u:setMp(mp)
        return true
    end
    local installed = false
    local function installRevive()
        if installed or not User or not User.die or not User.revive then return end
        local original = User.die
        function User:die(info,...)
            if ME and self == ME.user and DungeonM.isInDungeon() and self:getHp() <= 0
                and not (info and tonumber(info.no_revive) == 1) then
                W.fire("死亡",nil,{cardDeath=true,victim=self})
                if self:getHp() > 0 then return false end
            end
            return original(self,info,...)
        end
        installed = true
    end
    function W.combatRefresh(ctx)
        for _,c in ipairs(ctx.rule.cards) do
            if c.effect == "复活" then installRevive()
            elseif c.effect == "护盾" then shieldAt(ctx,c) end
        end
    end
    local statusIds = {["祝福术"]=1,["毁灭之刃"]=2,["石肤术"]=3,["冰冻"]=105,["麻痹"]=175}
    effects["施加状态"] = function(ctx,c)
        local s,u,id = CombatStatusM,ctx.user,statusIds[c.reference]
        if c.second == "拒绝重复" and s.checkStatus(u,id) then return false end
        local args = {end_round=s.getRound(u)+c.value2}
        if id == 3 then args.floor,args.reduce_damage = 1,c.value1*10
        else args.attack = c.value1 end
        return s.applyStatus(u,id,args)
    end
    effects["清除效果"] = function(ctx,c)
        local s,changed = CombatStatusM,false
        for _,m in ipairs(targets(ctx,c)) do
            local ids = {}
            for id in pairs(m.dbase:query("combat_status",{})) do
                local status = s.getStatusInfo(id)
                if c.first == "指定状态" and id == statusIds[c.reference]
                    or status and c.first == "有益状态" and status.effect_style == 1
                    or status and c.first == "负面状态" and status.effect_style == 2 then
                    ids[#ids+1] = id
                end
            end
            table.sort(ids)
            local n = #ids
            if c.second == "指定数量" then n = min(n,c.value1) end
            if c.second == "随机一个" and n > 0 then n,ids[1] = 1,ids[math.random(1,n)] end
            for i=1,n do
                s.clearStatus(m,ids[i])
                if not s.checkStatus(m,ids[i]) then changed = true end
            end
        end
        return changed
    end
    effects["行动控制"] = function(ctx,c)
        local s,changed = CombatStatusM,false
        for _,m in ipairs(targets(ctx,c)) do
            local boss = m:isBoss()
            if (not boss or c.second ~= "排除") and (boss or c.second ~= "仅首领") then
                local turns = boss and c.second == "效果减半" and max(1,floor(c.value1/2)) or c.value1
                local frozen = c.first == "冰冻"
                local args = {id=frozen and 407 or 415,key=1,value=frozen and max(1,ctx.user:getMagic()) or 1,
                    end_round=s.getRound(m)+turns+1}
                if s.applyStatus(m,statusIds[c.first],args) then changed = true end
            end
        end
        return changed
    end
end
