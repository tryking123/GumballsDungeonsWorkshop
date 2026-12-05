namespace Workshop.Infrastructure;

/// <summary>叠层专属技能固定规则。作品只提供数值，运行时从本局进度重新计算加值。</summary>
internal static class StackSkillLogic
{
    // 内容参与 skill 表校验。规则和界面函数由工坊生成，作品不能提供 Lua 代码。
    public static string Source(bool linked, bool legacy = false, bool bound = false, bool chance = false)
        => Render(linked, legacy, bound, chance, false);

    public static string SourceMerged(bool bound) => Render(true, false, bound, true, true);

    // 旧版技能的本局进度只读。角色共用同一技能后，只在它首次生效时合并各项最高值。
    private const string Merge = """
        local liveIds = {}
        for _,rule in ipairs(rules) do
            for id in pairs(rule.ids) do liveIds[id] = true end
        end
        local function mergeProgress(rule, progress, state)
            if not rule.previous then return end
            for _,id in ipairs(rule.previous) do
                local key = tostring(id)
                local old = progress[key]
                if old and not liveIds[id] and not (state.merged and state.merged[key]) then
                    state.floor = math.max(state.floor,old.floor or 1)
                    state.count = math.max(state.count,old.count or 0)
                    state.energy = math.max(state.energy or 0,old.energy or 0)
                    for floor,used in pairs(old.slashFloors or {}) do
                        if used then
                            state.slashFloors = state.slashFloors or {}
                            state.slashFloors[tostring(floor)] = true
                        end
                    end
                    state.merged = state.merged or {}
                    state.merged[key] = true
                end
            end
        end
        """;

    private static string Render(bool linked, bool legacy, bool bound, bool chance, bool merge)
    {
        // v2 的空插入点保证没有连斩的旧配置逐字节不变。
        string energy = linked ? "if rule.slash then state.energy = math.min(100,(state.energy or 0)+gain) end " : "";
        string install = linked ? "installSlash(refresh,function(id) return owner and active[id] and progress[tostring(id)] or nil end) " : "";
        // 记录本次普攻各技能的倍率。第一段正伤害到来时才判定，命中前的空伤害不消耗判定。
        string critUpdate = chance
            ? "crit = crit or {} crit[#crit+1] = {chance = rule.critChance or 100, rate = value}"
            : "crit = crit and math.max(crit, value) or value";
        string critRoll = chance ? """
            if type(value) ~= "number" or value <= 0 then return receive(from, to, value, kind, ...) end
            local rate
            for _,bonus in ipairs(pending.crit or {}) do
                if bonus.chance == 100 or (bonus.chance > 0 and math.random(1,100) <= bonus.chance) then
                    rate = rate and math.max(rate, bonus.rate) or bonus.rate
                end
            end
            """ : "local rate = pending.crit";
        // startLogic 在 AttribM 等模块加载前就读取并释放 get_skill_CSV。就绪事件只保留安装函数，
        // 不持有整张技能表。首次就绪若恰逢入场或续局，需要补做本次刷新。
        string begin = legacy ? "" : "local function installStacks(deferred) ";
        string guard = legacy
            ? "if not (s and a and c and d and EventMgr and event) or s.workshopStackV1 then return rows end"
            : """
              if not (s and s.hit and a and a.queryAttrib and c and c.receiveDamage and d and d.currentLayer
                  and CombatStatusM and CombatStatusM.getStatusName and FormulaM and FormulaM.invoke) then return false end
              if s.workshopStackV1 then return true end
              """;
        string finish = legacy ? "" : """
                EventMgr.removeAll("WorkshopStackInit")
                if deferred then refresh() end
                return true
            end
            if EventMgr and event and not installStacks(false) then
                EventMgr.removeAll("WorkshopStackInit")
                local function ready() installStacks(true) end
                for _,name in ipairs({"LOGIN_OK","START_DUNGEON","CONTINUE_DUNGEON",
                    "DUNGEON_AREADY","UI_DUNGEON_MAIN_FINISH","NEXT_FLOOR"}) do
                    EventMgr.register("WorkshopStackInit",event[name],ready)
                end
            end
            """ + " ";
        return $$"""
        {{(merge ? Merge + " " : "")}}local function stackProgress(rule, state, floor, killGain)
            local reached = math.max(state.floor, floor)
            local gain = killGain
            if rule.interval > 0 then
                local before = math.floor((state.floor - 1) / rule.interval)
                local after = math.floor((reached - 1) / rule.interval)
                gain = gain + (after - before) * rule.floorGain
            end
            {{energy}}state.floor = reached
            local count = state.count + gain
            if rule.cap > 0 then count = math.min(count, rule.cap) end
            state.count = count
            return count
        end
        local counted = setmetatable({}, { __mode = "k" })
        local function stackUpdate(progress, active, floor, death, boss)
            local attack, crit = 0, nil
            local kill = death and not counted[death]
            if kill then counted[death] = true end
            for _, rule in ipairs(rules) do
                local count
                if active[rule.id] then
                    local key = tostring(rule.id)
                    local state = progress[key]
                    if not state then
                        state = {floor = 1, count = rule.initial}
                        progress[key] = state
                    end
                    {{(merge ? "mergeProgress(rule,progress,state) " : "")}}local gain = kill and (boss and rule.bossGain or rule.monsterGain) or 0
                    count = stackProgress(rule, state, floor, gain)
                    attack = attack + count * rule.attack
                    if rule.critical then
                        local value = rule.critBase + count * rule.critGain
                        {{critUpdate}}
                    end
                end
            end
            return attack, crit
        end
        local stackCSV = get_skill_CSV
        function get_skill_CSV()
            local rows = stackCSV()
            {{begin}}local s, a, c, d = SkillM, AttribM, CombatM, DungeonM
            {{guard}}
            installStatusNames()
            local owner, progress, layer, attack, crit
            local active, lookup = {}, {}
            local key = "workshop_stack_v1"
            for _, rule in ipairs(rules) do
                for id in pairs(rule.ids) do lookup[id] = rule.id end
            end
            local function team(user)
                local enabled = {}
                local function add(id)
                    local pet = user.pets[id]
                    local skill = pet and pet:getSpecial()
                    if skill{{(bound ? "" : " and lookup[skill]")}} then
                        local final = FormulaM.invoke("CALC_FINAL_SKILL", pet, skill)
                        {{(bound ? "final = s.workshopMapped(pet,skill,final) " : "")}}local base = lookup[final]
                        if base then enabled[base] = true end
                    end
                end
                add(user.dbase:query("active_pet"))
                for _,id in ipairs(user.dbase:query("lictor_pets") or {}) do add(id) end
                return enabled
            end
            local function clear()
                owner, progress, layer, attack, crit = nil, nil, nil, 0, nil
                active = {}
                for _, rule in ipairs(rules) do pcall(workshopStackChanged, rule, nil) end
            end
            local function sync(force, monster)
                local user = ME and ME.user
                local floor = user and user.dbase and user.pets and d.isInDungeon() and d.currentLayer()
                if type(floor) ~= "number" or floor < 1 then
                    if owner then clear() end
                    return
                end
                local saved = d.getDungeonMixedField(key)
                if not force and owner == user and progress == saved and layer == floor then return end
                owner, progress, layer = user, saved, floor
                active = team(user)
                if not next(active) then
                    attack, crit = 0, nil
                    for _, rule in ipairs(rules) do pcall(workshopStackChanged, rule, nil) end
                    return
                end
                progress = progress or {}
                attack, crit = stackUpdate(progress, active, floor, monster, monster and monster:isBoss())
                d.setDungeonMixedField(key, progress)
                for _,rule in ipairs(rules) do
                    local count = active[rule.id] and progress[tostring(rule.id)].count or nil
                    pcall(workshopStackChanged, rule, count)
                end
            end
            local function refresh() sync(true) end
            local using
            workshopStackUse = function(rule)
                if using then return false, "正在释放" end
                refresh()
                if not owner or not rule.active or not active[rule.id] then return false, "技能未生效" end
                local state = progress[tostring(rule.id)]
                local cost = rule.active.cost
                if state.count < cost then return false, "能量不足" end
                using = true
                local ok, applied, reason = pcall(workshopApplyState, rule)
                using = false
                if not ok or not applied then return false, reason or "此时无法释放" end
                state.count = state.count - cost
                refresh()
                pcall(workshopFx, rule, "cast", ME.user)
                return true
            end
            local query = a.queryAttrib
            function a.queryAttrib(who, name, ...)
                if name == "attack" and ME and who == ME.user and who == owner
                    and attack and attack > 0 and d.isInDungeon() then
                    return query(who,name,...) + attack
                end
                return query(who,name,...)
            end
            local hit, receive = s.hit, c.receiveDamage
            local pending
            local function restore(previous, ok, ...)
                pending = previous
                if not ok then error((...),0) end
                return ...
            end
            function s.hit(from, to, kind, ...)
                if not ME or from ~= ME.user or kind ~= PHYSIC_ATTACK or not to or not to.isBoss then
                    return hit(from, to, kind, ...)
                end
                sync(false)
                if not next(active) then return hit(from, to, kind, ...) end
                local previous = pending
                pending = { target = to, crit = crit }
                return restore(previous, pcall(hit, from, to, kind, ...))
            end
            function c.receiveDamage(from, to, value, kind, ...)
                if pending and from == owner and to == pending.target and kind == PHYSIC_ATTACK then
                    {{critRoll}}
                    pending = nil
                    if type(value) == "number" and value > 0 then
                        if rate then value = math.floor(value * rate / 100) end
                        for _, rule in ipairs(rules) do
                            if active[rule.id] and rule.hit then pcall(workshopFx, rule, "hit", to) end
                        end
                    end
                end
                return receive(from, to, value, kind, ...)
            end
            local function listen(name, fn)
                EventMgr.register("WorkshopStack", event[name], fn)
            end
            EventMgr.removeAll("WorkshopStack")
            for _,name in ipairs({"START_DUNGEON","CONTINUE_DUNGEON","DUNGEON_AREADY",
                "NEXT_FLOOR","BACK_FLOOR","UI_DUNGEON_MAIN_FINISH"}) do listen(name, refresh) end
            listen("LEAVE_DUNGEON", clear)
            listen("MONSTER_DIE_LOGIC", function(info)
                if info and info.monster then sync(true, info.monster) end
            end)
            listen("MONSTER_REVIVE", function(info)
                if not info or not info.pos then return end
                for monster in pairs(counted) do
                    if monster:getOwner() == info.pos then counted[monster] = nil end
                end
            end)
            {{install}}s.workshopStackV1 = true
            {{finish}}return rows
        end
        """;
    }
}
