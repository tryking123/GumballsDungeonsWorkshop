namespace Workshop.Infrastructure;

/// <summary>为 DLC 独立模型提供头像和静态立绘，保留端游战斗需要的动作节点和帧事件。</summary>
internal static class DlcAppearance
{
    // UI 模块可能在登录后才载入。查询 DLC 模型时再检查一次，避免重复登录时多层包装。
    // 只隐藏当前 HeroDisplay 的动画容器，内部复用的动作、缓存节点和原角色模型保持原样。
    internal const string Source = """
        local function prepareAppearance()
            if not (PetM and PetM.queryModel) then return end
            if PetM.workshopDlcAppearance then return PetM.workshopDlcAppearance() end
            local models, icons, skills = {}, {}, {}
            local function stem(path)
                return string.match(path,"([^/]+)%.png$")
            end
            for _,h in ipairs(heroes) do
                icons[stem(h.icon)] = true
                skills[stem(h.skillIcon)] = true
            end
            local function smallPath(small,full,known)
                return function(id,...)
                    if known[id] then return full(id) end
                    return small(id,...)
                end
            end
            local smallHeroes, smallSkills
            local function installUi()
                local heads = HeadIconM
                if heads and heads.getMyModelList and not heads.workshopDlc then
                    local list = heads.getMyModelList
                    function heads.getMyModelList()
                        local original = {}
                        for _,row in ipairs(list()) do
                            if not byRole[row.modelId] then original[#original+1] = row end
                        end
                        return original
                    end
                    heads.workshopDlc = true
                end
                if not smallHeroes and getSmallHeroIconPath and getHeroIconPath then
                    getSmallHeroIconPath = smallPath(getSmallHeroIconPath,getHeroIconPath,icons)
                    smallHeroes = true
                end
                if not smallSkills and getSmallSkillIconPath and getSkillIconPath then
                    getSmallSkillIconPath = smallPath(getSmallSkillIconPath,getSkillIconPath,skills)
                    smallSkills = true
                end
                local display = rawget(_G,"HeroDisplay")
                if not display or not display.create or display.workshopDlcPortrait then return end
                local create = display.create
                function display.create(id,extra,...)
                    local node = create(id,extra,...)
                    local h = byRole[id]
                    if h and node and node.animation and not (extra and (extra.anim_name or extra.is_monster_model)) then
                        local picture = ccui.ImageView:create()
                        picture:loadTexture(getHeroLargeIconPath(stem(h.portrait)))
                        picture:setTouchEnabled(false)
                        node:addChild(picture)
                        node.animation:setVisible(false)
                    end
                    return node
                end
                display.workshopDlcPortrait = true
            end
            local query = PetM.queryModel
            function PetM.queryModel(id,key)
                local h = byRole[id]
                if not h then return query(id,key) end
                installUi()
                local model = models[id]
                if not model then
                    model = {}
                    for field,value in pairs(query(1)) do model[field] = value end
                    model.model_id, model.icon, model.large_icon = id, stem(h.icon), stem(h.portrait)
                    model.appear_audio = ""
                    models[id] = model
                end
                if key == nil or key == "" then return model end
                return model[key]
            end
            PetM.workshopDlcAppearance = installUi
            installUi()
        end
        """;
}
