do
    -- 原生被动结算后仍在同一轮 refreshEffect 内，沿用 skill 和 lictor 两类临时属性的清理周期。
    local byId = {}
    for _,rule in ipairs(W.rules) do
        for id in pairs(rule.ids) do byId[id] = rule end
    end

    local function append(list,pet,actor,skill,link)
        if not skill or not FormulaM or not FormulaM.invoke then return end
        local id = FormulaM.invoke("CALC_FINAL_SKILL",actor,skill)
        if SkillM.workshopMapped then id = SkillM.workshopMapped(pet,skill,id) end
        local rule = byId[id]
        if not rule then return end
        local level = rule.ids[id]
        for _,card in ipairs(rule.cards) do
            local p = card.native
            if p and ((link and p[5] ~= 1 and PropM.query(p[1],"lictor") == 1)
                or (not link and p[5] ~= 2)) then
                list[#list+1] = {p[1],p[2],p[3]+(level-1)*p[4],-1}
            end
        end
    end

    local linked, installed, waiting
    local function installLink()
        if linked or not LictorM or not LictorM.fetchProp then return end
        local fetch = LictorM.fetchProp
        function LictorM.fetchProp(pet,...)
            local list = fetch(pet,...)
            local user = ME and ME.user
            if list and user and user.pets and pet and user.pets[pet.classId] == pet then
                append(list,pet,pet,pet:getSpecial(),true)
            end
            return list
        end
        linked = true
        if waiting then EventMgr.removeAll("WorkshopWorldLinks") end
    end

    function W.installWorld()
        installLink()
        if not linked and not waiting and EventMgr and event then
            waiting = true
            for _,name in ipairs({"LOGIN_OK","DUNGEON_PREPARE_OVER","START_DUNGEON","CONTINUE_DUNGEON"}) do
                if event[name] then EventMgr.register("WorkshopWorldLinks",event[name],installLink) end
            end
        end
        if installed then return true end
        if not SkillM or not SkillM.apply_passive_skills then return false end
        local apply = SkillM.apply_passive_skills
        function SkillM.apply_passive_skills(actor,ids,...)
            local result = apply(actor,ids,...)
            if not actor or not ME or actor ~= ME.user or not actor.getActivePet then return result end
            installLink()
            local pet = actor:getActivePet()
            local skill = pet and pet:getSpecial()
            if skill then
                for _,id in ipairs(ids) do
                    if id == skill then
                        local list = {}
                        append(list,pet,actor,skill,false)
                        if #list > 0 then PropM.record(actor,list,"skill") end
                        break
                    end
                end
            end
            return result
        end
        installed = true
        return true
    end

    W.effects["道具补给"] = function(ctx,c)
        local id = tonumber(c.reference)
        if not id or not ItemM or not ItemM.query(id) or not BonusM or not BonusM.doBonus then return false end
        if c.value2 > 1 then
            local state = ctx.state.data[c.index]
            state.ticks = (state.ticks or 0) + 1
            if state.ticks < c.value2 then return false end
            state.ticks = 0
        end
        return BonusM.doBonus({1,id,c.value1},"item_per2floor") ~= false
    end
end
