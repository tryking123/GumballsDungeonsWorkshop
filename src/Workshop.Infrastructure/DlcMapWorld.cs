namespace Workshop.Infrastructure;

/// <summary>按已导入的区域注册主地图旗标，沿用端游的区域选择、出战和无尽入口。</summary>
internal static class DlcMapWorld
{
    // 手游无尽前置的剧情子关在端游缺失。只对选中的主图放行，避免伪造通关或写入解锁记录。
    // 端游的地图旗标使用角色头像，而 Boss 奖励直接读区域的 slime。替代头像只参与展示。
    internal const string Source = """
        do
            local selected = {}
            for _,m in ipairs(maps) do selected[m.id] = m end
            local portraits = {
                [1003]={15,37}, [1004]={9,44}, [1008]={172,59}, [1011]={195,57},
                [1014]={260,347}, [1024]={396,350}, [1025]={402,96},
                [1026]={409,150}, [1027]={419,332}
            }
            local scenery = {[1024]=9,[1025]=1003,[1026]=1022,[1027]=10}
            local function copy(value)
                if type(value) ~= "table" then return value end
                local result = {}
                for k,v in pairs(value) do result[k] = copy(v) end
                return result
            end
            local function register(areas,put)
                for _,m in ipairs(maps) do
                    local row = copy(areas[m.base])
                    row.id, row.name, row.type = m.id, m.name, "dlc"
                    row.parent_id, row.pre_area_id, row.max_floor = 0, 0, 0
                    row.layer_fix, row.slime = m.layerFix, {}
                    row.flag_coords, row.flag_area = m.x..","..m.y, "150,150"
                    local offset = m.id == 1026 and -75 or 50
                    local cx = math.max(56,math.min(584,m.x+offset))
                    row.rescue_pos = (cx-m.x)..",50"
                    if not m.native then
                        local style = scenery[m.id] or 1
                        local visual = areas[style]
                        row.style, row.area_bg, row.icon = visual.style, visual.area_bg, visual.icon
                        row.top_bottom_icon = tostring(m.id == 1014 and 1014 or style)
                        row.bg_music = (m.id == 1024 or m.id == 1025) and ("bgm_dungeon_"..m.id) or visual.bg_music
                        row.desc, row.dbase, row.open_raw_food = m.name, {}, {}
                    end
                    put(row)
                end
            end
            local function install(area)
                if not area or area.workshopMapWorld then return end
                local list, opened = area.getSubAreaList, area.isOpenedArea
                local unlocked, parent = area.isAreaUnlocked, area.isParentAreaUnlocked
                local slime = area.getAreaSlime
                function area.getSubAreaList(id)
                    if selected[id] then return {id} end
                    return list(id)
                end
                function area.isOpenedArea(id)
                    if selected[id] then return true end
                    return opened(id)
                end
                function area.isAreaUnlocked(user,id)
                    if selected[id] then return true end
                    return unlocked(user,id)
                end
                function area.isParentAreaUnlocked(user,id)
                    if selected[id] then return true end
                    return parent(user,id)
                end
                function area.getAreaSlime(id)
                    if not selected[id] then return slime(id) end
                    local pair = portraits[id]
                    local role = 60000+pair[1]
                    return {[1000000]=PetM.workshopDlcRoles and PetM.query(role) and role or pair[2]}
                end
                area.workshopMapWorld = true
            end
            patch("dungeon_area",function(rows)
                local areas, index = {}, {}
                for i,row in ipairs(rows) do areas[row.id], index[row.id] = row, i end
                register(areas,function(row) rows[index[row.id] or #rows+1] = row end)
                install(rawget(_G,"DungeonAreaM"))
            end)
            local area = rawget(_G,"DungeonAreaM")
            if area and area.getAreas and area.getAreas()[1] then
                local areas, main = area.getAreas(), area.getMainAreas()
                register(areas,function(row) areas[row.id], main[row.id] = row, row end)
                install(area)
            end
            if EventMgr and event and event.BEFORE_ADD_FORM then
                EventMgr.removeAll("WorkshopMapNames")
                EventMgr.register("WorkshopMapNames",event.BEFORE_ADD_FORM,function(info)
                    if info.name ~= "UIMainMap" or not info.form then return end
                    for _,node in ipairs(info.form.areaFlags or {}) do
                        local flag = findChildByName(node,"flag")
                        local m = flag and selected[flag:getTag()]
                        if m then
                            local name = findChildByName(flag,"name")
                            local badge = findChildByName(flag,"rescue")
                            if name and badge then
                                name:setString(m.name)
                                name:setFontSize(17)
                                name:enableOutline(cc.c4b(36,24,12,255),2)
                                name:setPosition(badge:getPositionX(),badge:getPositionY()-54)
                                name:setVisible(true)
                            end
                        end
                    end
                end)
            end
        end
        """;
}
