namespace Workshop.Infrastructure;

/// <summary>在被动结算和迷宫角色面板绘制期间重定向专属技能。养成和存档继续使用原编号。</summary>
internal static class SkillBindingLogic
{
    // 在 get_skill_CSV 中追加独立技能行后执行。作用域不捕获 rows，也不改写角色或全局技能行。
    public const string Source = """
        local s = SkillM
        if s and not s.workshopMapped then
            function s.workshopMapped(pet, skill, final)
                local base = pet and bindings[pet.classId]
                if not base or not skill or not final or pet:getSpecial() ~= skill then return final end
                local row = s.getRow(final)
                if not row or row.type ~= 5 then return final end
                return base + math.max(1, math.min(5, row.level)) - 1
            end
            local function restore(invoke, ok, ...)
                FormulaM.invoke = invoke
                if not ok then error((...),0) end
                return ...
            end
            local function resolve(fn, actor, ...)
                local invoke = FormulaM.invoke
                FormulaM.invoke = function(name, ...)
                    local who, id = ...
                    if name == "CALC_FINAL_SKILL" and who and ME and ME.user then
                        local user = ME.user
                        local pet = who
                        if who == user then pet = user:getActivePet() end
                        if pet and user.pets and user.pets[pet.classId] == pet and bindings[pet.classId] then
                            return s.workshopMapped(pet,id,invoke(name,...))
                        end
                    end
                    return invoke(name,...)
                end
                return restore(invoke,pcall(fn,actor,...))
            end
            local installed
            local function installLictor()
                if installed or not LictorM or not LictorM.fetchProp then return end
                local fetch = LictorM.fetchProp
                function LictorM.fetchProp(pet,...)
                    local user = ME and ME.user
                    if user and user.pets and pet and user.pets[pet.classId] == pet and bindings[pet.classId] then
                        return resolve(fetch,pet,...)
                    end
                    return fetch(pet,...)
                end
                installed = true
                EventMgr.removeAll("WorkshopBindInit")
            end
            local apply = s.apply_passive_skills
            function s.apply_passive_skills(actor,...)
                if ME and actor == ME.user and actor and actor.getActivePet then
                    installLictor()
                    local pet = actor:getActivePet()
                    if pet and bindings[pet.classId] then return resolve(apply,actor,...) end
                end
                return apply(actor,...)
            end
            EventMgr.register("WorkshopBindUI",event.UI_DUNGEON_MAIN_FINISH,function()
                local ui = rawget(_G,"UIHeroAttrib")
                if not ui or ui.workshopSpecial then return end
                for _,key in ipairs({"redrawSpecialSkill","redrawLictors"}) do
                    local draw = ui[key]
                    if draw then ui[key] = function(...) return resolve(draw,...) end end
                end
                ui.workshopSpecial = true
            end)
            installLictor()
            if not installed then
                for _,name in ipairs({"LOGIN_OK","START_DUNGEON","CONTINUE_DUNGEON","DUNGEON_AREADY"}) do
                    EventMgr.register("WorkshopBindInit",event[name],installLictor)
                end
            end
        end
        """;
}
