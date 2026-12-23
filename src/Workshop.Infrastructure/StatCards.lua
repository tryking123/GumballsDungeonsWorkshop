do
    local effects = W.effects
    local names = {
        ["攻击"]="attack", ["魔力"]="magic", ["生命上限"]="max_hp", ["魔法上限"]="max_mp",
        ["命中"]="accuracy", ["防御"]="defense", ["闪避"]="dodge", ["闪避上限"]="dodge_limit"
    }
    local resources = {["生命"]="hp", ["魔法"]="mp", ["探索点"]="search_point"}
    local function amount(ctx,c)
        return c.value1 + (ctx.level-1)*c.value2
    end
    local function cap(n,limit)
        return math.max(0,math.min(n,limit and limit > 0 and limit or 2147483647))
    end
    local function pool(c)
        if c.reference ~= "" then return c.reference end
        return c.second
    end

    -- 同一技能内按名字共享存量，初值仅使用一次。上限跟随整个资源池。
    function W.statSetup(ctx)
        local s = ctx.state
        if s.statLimits then return end
        s.statLimits = {}
        for _,c in ipairs(ctx.rule.cards) do
            if c.effect == "能量收支" and not resources[c.second] then
                local key = pool(c)
                if s.counters[key] == nil then s.counters[key] = c.value2 end
                if c.value3 > 0 and not s.statLimits[key] then s.statLimits[key] = c.value3 end
            elseif c.effect == "层数变化" and c.value2 > 0 and not s.statLimits[c.reference] then
                s.statLimits[c.reference] = c.value2
            end
        end
    end

    local function change(ctx,key,delta)
        if delta == 0 then return false end
        local actor = ctx.user
        if delta < 0 then
            local remain = W.attrib(actor,key)+delta
            if remain < 0 or key == "hp" and remain == 0 then return false end
            return actor:costAttrib(key,-delta) ~= false
        end
        if key == "hp" then return W.heal(actor,delta) ~= false end
        actor:addAttrib(key,delta,ctx.rule.name)
        return true
    end
    effects["能量收支"] = function(ctx,c)
        local key = resources[c.second]
        local delta = c.first == "获得" and c.value1 or -c.value1
        if key then return change(ctx,key,delta) end
        W.statSetup(ctx)
        local s = ctx.state
        key = pool(c)
        local total = (s.counters[key] or 0) + delta
        if total < 0 then return false end
        s.counters[key] = cap(total,s.statLimits[key])
        return true
    end
    effects["层数变化"] = function(ctx,c)
        W.statSetup(ctx)
        local key,s = c.reference,ctx.state
        local n = s.counters[key] or 0
        if c.first == "增加" then n = n+c.value1
        elseif c.first == "减少" then n = n-c.value1
        elseif c.first == "清空" then n = 0
        elseif c.first == "设定" then n = c.value1
        else return false end
        s.counters[key] = cap(n,s.statLimits[key])
        return true
    end
    effects["探索点变动"] = function(ctx,c)
        local n = amount(ctx,c)
        if c.second == "当前值百分比" then n = math.floor(W.attrib(ctx.user,"search_point")*n/100) end
        return change(ctx,"search_point",c.first == "获得" and n or -n)
    end

    -- 每张卡单独计时，同轮重复触发合并到同一到期点，不把对象引用写入迷宫进度。
    local function addTimer(ctx,c,turns)
        local d = ctx.state.data[c.index]
        d.count = (d.count or 0)+1
        if turns > 0 then
            local key = tostring((ctx.state.statRound or 0)+turns)
            d.untilRound = d.untilRound or {}
            d.untilRound[key] = (d.untilRound[key] or 0)+1
        end
    end
    local function recover(ctx,c)
        local key,n = resources[c.first],amount(ctx,c)
        if c.second ~= "固定点数" then
            local base = W.attrib(ctx.user,c.second == "魔力百分比" and "magic" or "max_"..key)
            if c.second == "已损百分比" then base = math.max(0,base-W.attrib(ctx.user,key)) end
            n = math.floor(n*base/100)
        end
        return change(ctx,key,n)
    end
    effects["资源恢复"] = function(ctx,c)
        if c.value3 > 1 then addTimer(ctx,c,c.value3) end
        return recover(ctx,c) or c.value3 > 1
    end
    effects["属性增减"] = function(ctx,c)
        if c.native or c.trigger == "常驻" then return false end
        addTimer(ctx,c,c.value3)
        return true
    end

    local function position(m)
        if not m then return end
        local pos = m.getPos and m:getPos() or m.getOwner and m:getOwner()
        if type(pos) == "number" or type(pos) == "string" then return tostring(pos) end
    end
    function W.mark(ctx,m,name)
        local marks = ctx.state.statMarks
        local target = marks and marks[position(m)]
        return target and target[name] and target[name].count or 0
    end
    local function mark(ctx,c,m)
        local key = position(m)
        if not key or m:isDead() then return false end
        local s = ctx.state
        s.statMarks = s.statMarks or {}
        local marks = s.statMarks[key] or {}
        s.statMarks[key] = marks
        local old,n = marks[c.reference],c.value1
        if old then
            if c.first == "拒绝重复" then return false end
            if c.first == "叠加" then n = old.count+n end
            if c.first == "刷新" then n = old.count end
        end
        marks[c.reference] = {count=cap(n,c.value2),turns=c.value3,clear=c.second}
        return true
    end
    effects["添加印记"] = function(ctx,c)
        if c.scope ~= "全体可见敌人" then return mark(ctx,c,ctx.target) end
        local changed = false
        for _,m in ipairs(ctx.targets or W.enemies()) do changed = mark(ctx,c,m) or changed end
        return changed
    end
    function W.form(ctx,name)
        local form = ctx.state.statForm
        return form ~= nil and form.name == name
    end
    effects["形态与光环"] = function(ctx,c)
        local s = ctx.state
        if c.first == "切换" and W.form(ctx,c.reference) then
            s.statForm = nil
            return true
        end
        if c.second == "能量耗尽" and (s.counters["技能能量"] or 0) < c.value2 then return false end
        if c.second == "生命回满" and W.attrib(ctx.user,"hp") >= W.attrib(ctx.user,"max_hp") then return false end
        s.statForm = {name=c.reference,ending=c.second,turns=c.value1,cost=c.value2}
        return true
    end
    function W.condition(ctx,c)
        local text = c.condition
        if text == "" then return true end
        local kind,name = string.match(text,"^([^=]+)=(.+)$")
        if kind == "形态" then return W.form(ctx,name) end
        if kind == "印记" then return W.mark(ctx,ctx.target,name) > 0 end
        if kind == "层数" then return (ctx.state.counters[name] or 0) > 0 end
        return false
    end

    -- 仅调用该构建已经登记的两个固定动作，沿用原生抗性、免疫和沙漏刷新。
    effects["时间调整"] = function(ctx,c)
        local pause = c.first == "全场"
        if not pause and #(ctx.targets or W.enemies()) == 0 then return false end
        if not SkillM or not SkillM.queryRule or not CombatM or not CombatM.getRound then return false end
        local action = SkillM.queryRule(pause and "stop_action" or "global_add_cd")
        if not action or not action.apply then return false end
        local args = pause and {c.value1,1} or {0,c.value1}
        return action.apply(ctx.user,ctx.user,pause and 201 or 11412,CombatM.getRound(),args,{level=1}) ~= false
    end

    local function tickForm(ctx,trigger)
        local s = ctx.state
        local form = s.statForm
        if not form then return end
        if form.ending == "换层" and trigger == "入层" then s.statForm = nil
        elseif form.ending == "生命回满" then
            if W.attrib(ctx.user,"hp") >= W.attrib(ctx.user,"max_hp") then s.statForm = nil end
        elseif trigger == "回合" then
            if form.ending == "轮数到期" then
                form.turns = form.turns-1
                if form.turns <= 0 then s.statForm = nil end
            elseif form.ending == "能量耗尽" then
                local n = s.counters["技能能量"] or 0
                if n >= form.cost then s.counters["技能能量"] = n-form.cost end
                if n <= form.cost then s.statForm = nil end
            end
        end
    end
    local function tickMarks(ctx,trigger,target)
        local s = ctx.state
        local marks = s.statMarks
        if not marks then return end
        if trigger == "入层" then s.statMarks = nil
        elseif trigger == "击杀" or trigger == "普攻" then
            local pos = position(target)
            if pos and marks[pos] then
                if trigger == "击杀" then marks[pos] = nil
                else
                    for key,v in pairs(marks[pos]) do
                        if v.clear == "再次命中" then marks[pos][key] = nil end
                    end
                end
            end
        elseif trigger == "回合" then
            for _,group in pairs(marks) do
                for key,v in pairs(group) do
                    if v.turns > 0 then
                        v.turns = v.turns-1
                        if v.turns == 0 then group[key] = nil end
                    end
                end
            end
        end
    end
    local resetOn = {["换层"]="入层",["受到伤害"]="受伤",["施放后"]="主动"}
    function W.statReset(ctx,trigger,target)
        W.statSetup(ctx)
        local s = ctx.state
        tickMarks(ctx,trigger,target)
        if trigger == "回合" then s.statRound = (s.statRound or 0)+1 end
        for _,c in ipairs(ctx.rule.cards) do
            if c.effect == "层数变化" and resetOn[c.second] == trigger then
                s.counters[c.reference] = 0
            elseif trigger == "回合" and (c.effect == "资源恢复" or c.effect == "属性增减") then
                local d = s.data[c.index]
                if d and d.untilRound then
                    local key = tostring(s.statRound)
                    d.count = d.count-(d.untilRound[key] or 0)
                    d.untilRound[key] = nil
                    if c.effect == "资源恢复" then
                        for i=1,d.count do recover(ctx,c) end
                    end
                    if d.count == 0 then d.untilRound = nil end
                end
            end
        end
        tickForm(ctx,trigger)
    end

    local function stackBonus(ctx,c)
        local count = ctx.state.counters[c.reference] or 0
        return cap(math.floor(count/c.value2)*c.value1,c.value3)
    end
    function W.statDamage(ctx)
        local n = 0
        for _,c in ipairs(ctx.rule.cards) do
            if c.effect == "层数加成" and c.first == "伤害" and W.condition(ctx,c) then
                n = n + stackBonus(ctx,c)
            end
        end
        return n
    end

    local function converted(ctx,c)
        local source,name = 0,c.first
        if name == "专用计数" then source = ctx.state.counters[c.reference] or 0
        elseif name == "当前探索点" then source = W.attrib(ctx.user,"search_point")
        elseif name == "已穿装备数" then
            for _,v in pairs(ctx.user.equipments or {}) do
                if v[1] and v[1] > 0 then source = source+1 end
            end
        elseif name == "已损生命比例" then
            local max = W.attrib(ctx.user,"max_hp")
            if max > 0 then source = math.max(0,math.floor((max-W.attrib(ctx.user,"hp"))*100/max)) end
        else source = W.attrib(ctx.user,names[name]) end
        return cap(math.floor(source/c.value1)*c.value2,c.value3)
    end

    -- 换算来源计入常规加值和层数加成，不再递归套用换算卡，避免攻魔互转形成循环。
    local depth = 0
    local function aggregate(name,base)
        local fixed,percent = 0,0
        W.each(function(ctx)
            for _,c in ipairs(ctx.rule.cards) do
                if not c.native then
                    if c.effect == "属性增减" and names[c.first] == name then
                        local times = 0
                        if c.trigger == "常驻" then
                            if W.condition(ctx,c) then times = 1 end
                        else
                            local d = ctx.state.data[c.index]
                            times = d and d.count or 0
                        end
                        local n = amount(ctx,c)*times
                        if c.second == "增加点数" then fixed = fixed+n
                        elseif c.second == "减少点数" then fixed = fixed-n
                        elseif c.second == "增加百分比" then percent = percent+n
                        else percent = percent-n end
                    elseif c.effect == "层数加成" and names[c.first] == name and W.condition(ctx,c) then
                        fixed = fixed+stackBonus(ctx,c)
                    elseif depth == 1 and c.effect == "属性换算" and names[c.second] == name and W.condition(ctx,c) then
                        fixed = fixed+converted(ctx,c)
                    end
                end
            end
        end)
        return fixed+math.floor(base*percent/100)
    end
    local function bonus(name,base)
        if depth >= 2 then return 0 end
        depth = depth+1
        local ok,value = pcall(aggregate,name,base)
        depth = depth-1
        if not ok then error(value,0) end
        return value
    end
    local direct = {attack=true,magic=true,max_hp=true,max_mp=true,accuracy=true}
    W.installers[#W.installers+1] = function()
        local query = AttribM.queryAttrib
        function AttribM.queryAttrib(actor,name,...)
            local value = query(actor,name,...)
            if not direct[name] or not ME or actor ~= ME.user or type(value) ~= "number" then return value end
            local n = bonus(name,value)
            if n == 0 then return value end
            return math.max(name == "max_hp" and 1 or 0,math.min(value+n,2147483647))
        end
        -- 防御与闪避上限参与原生公式，返回修正过的副本，保留敌方无视防御及闪避封顶逻辑。
        local combine = PropM and PropM.combine
        if not combine then return end
        function PropM.combine(actor,rule,key,...)
            local result = combine(actor,rule,key,...)
            if not ME or actor ~= ME.user or not result then return result end
            local name
            if (rule == "attrib2" or rule == 200) and (key == "defense" or key == "dodge") then name = key
            elseif (rule == "dodge_limit" or rule == 223) and key == 1 then name = "dodge_limit" end
            if not name then return result end
            local delta = bonus(name,result[3])
            if delta == 0 then return result end
            local copy = {}
            for k,v in pairs(result) do copy[k] = v end
            copy[3] = copy[3]+delta
            return copy
        end
    end
end
