namespace Workshop.Infrastructure;

/// <summary>只包装游戏已经登记的配置入口。适配图的状态跟随本次迷宫保存，不在玩家永久属性中存放计数。</summary>
internal static class DlcMapRuntime
{
    // 25202915 按需读取 CSV。DungeonM 重建时会清除自己的函数，但未必会重建区域、首领或成就。
    internal const string Patch = """
        local wrapped = rawget(_G,"WorkshopMapTables") or {}
        _G.WorkshopMapTables = wrapped
        local function patch(name,append)
            local key = "get_"..name.."_CSV"
            local original = _G[key]
            if original == wrapped[key] then return end
            local function read(...)
                local rows = original(...)
                append(rows)
                return rows
            end
            wrapped[key], _G[key] = read, read
        end
        """;

    internal const string Mechanics = """
        do
            local group = "WorkshopMapEffects"
            local byId, counted = {}, setmetatable({}, {__mode="k"})
            for _,m in ipairs(maps) do byId[m.id] = m end
            local function apply(monster)
                if not ME.user or ME.dummy or not DungeonM.isInDungeon() then return end
                local id = DungeonM.getDungeonId()
                local m = byId[id]
                if not m or m.gain == 0 then return end
                local layer = DungeonM.currentLayer()
                if not layer or layer < 1 then return end
                local key = "workshopMap_"..id
                local state = DungeonM.getDungeonMixedField(key) or {floor=0,kills=0,stage=0}
                local step, gain = m.interval,m.gain
                local reward, amount, both
                if monster then
                    if counted[monster] then return end
                    counted[monster] = true
                    local boss = monster:isBoss()
                    state.kills = state.kills+1
                    if id == 1003 or id == 1004 then
                        if state.kills%step == 0 then reward = id == 1003 and "search_point" or "mp" end
                    elseif id == 1014 and (boss or state.kills >= step) then
                        state.kills = 0
                        state.stage = state.stage%3+1
                        reward = ({"hp","mp","search_point"})[state.stage]
                    elseif id == 1024 then
                        reward = math.floor((layer-1)/step)%2 == 0 and "hp" or "mp"
                    elseif id == 1026 then
                        if state.kills >= step then
                            state.stage,state.kills = state.stage+1,0
                        end
                        if boss and state.stage > 0 then
                            reward,amount = "search_point",gain*state.stage
                            state.stage = 0
                        end
                    end
                else
                    if layer <= state.floor or layer%step ~= 0 then return end
                    state.floor = layer
                    if id == 1008 then reward = "search_point"
                    elseif id == 1011 then reward = "hp"
                    elseif id == 1025 then
                        state.stage = state.stage%12+1
                        reward,amount = "mp",gain*state.stage
                        if state.stage == 12 then both = "search_point" end
                    elseif id == 1027 and state.kills > 0 then
                        reward,amount,both = "hp",gain*state.kills,"mp"
                        state.kills = 0
                    end
                end
                DungeonM.setDungeonMixedField(key,state)
                if reward then
                    ME.user:addAttrib(reward,amount or gain,m.name)
                    if both then ME.user:addAttrib(both,amount,m.name) end
                    countMechanic(m)
                end
            end
            EventMgr.removeAll(group)
            EventMgr.register(group,event.MONSTER_DIE_LOGIC,function(info)
                if info and info.monster and info.monster.isBoss then apply(info.monster) end
            end)
            EventMgr.register(group,event.NEXT_FLOOR,function() apply() end)
        end
        """;
}
