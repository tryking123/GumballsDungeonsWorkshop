namespace Workshop.Infrastructure;

/// <summary>
/// 配置加载时接入迷宫装备计算。只给套装加成函数传递补齐的 ID 副本，
/// 不改玩家物品、套装组成、单件加成或融合配方。首次激活仍走原游戏记录流程。
/// </summary>
internal static class SuitTriggerLogic
{
    // 此内容参与配置版本校验。修改时需保留旧版本的识别和迁移逻辑。
    public const string Source = """
        local originalCSV = get_suit_CSV
        function get_suit_CSV()
            local rows = originalCSV()
            local s, e = SuitM, EquipM
            if not s or not e or s.workshopSuitV1 then return rows end
            local byItem = {}
            for _, row in ipairs(rows) do
                local rule = workshopSuitRules[row.id]
                if rule then
                    rule.members = row.active
                    for _, id in ipairs(row.active) do byItem[id] = row.id end
                end
            end
            local fetch, props = e.fetchAllProps, s.getSuitProp
            local equipped, required = s.isEquipedSuit, s.correctActiveSuitCount
            local record = e.tryRecordSuitActive
            local player, recording
            local function qualifies(rule, worn)
                local n = 0
                for _, id in ipairs(rule.members) do
                    if (worn and worn[id]) or (not worn and e.isEquiped(id))
                        or (rule[2] == 1 and ME.user.items and ItemM.getAmount(ME.user,id) > 0) then
                        n = n + 1
                    end
                end
                return n > 0 and n >= required(rule[1])
            end
            function e.fetchAllProps(who)
                local previous = player
                player = who == ME.user
                local ok, value = pcall(fetch,who)
                player = previous
                if not ok then error(value,0) end
                return value
            end
            function s.getSuitProp(items)
                if not player then return props(items) end
                local effective, worn = {}, {}
                for _, id in ipairs(items) do
                    if not byItem[id] or not worn[id] then effective[#effective+1] = id end
                    worn[id] = true
                end
                for _, rule in pairs(workshopSuitRules) do
                    if qualifies(rule,worn) then
                        for _, id in ipairs(rule.members) do
                            if not worn[id] then effective[#effective+1] = id end
                        end
                    end
                end
                return props(effective)
            end
            function s.isEquipedSuit(id)
                local rule = workshopSuitRules[id]
                if not rule then return equipped(id) end
                return qualifies(rule)
            end
            function s.correctActiveSuitCount(n)
                if recording then
                    recording = nil
                    return 0
                end
                return required(n)
            end
            function e.tryRecordSuitActive(id)
                local rule = workshopSuitRules[byItem[id]]
                if not rule then return record(id) end
                if not qualifies(rule) then return false end
                local previous, owner = recording, player
                recording, player = true, false
                local ok, value = pcall(record,id)
                recording, player = previous, owner
                if not ok then error(value,0) end
                return value
            end
            local function changed(id)
                local suit = byItem[id]
                if not suit or workshopSuitRules[suit][2] ~= 1 then return end
                local user = ME.user
                if not user or not user.equipments or not user.items or not DungeonM.isInDungeon() then return end
                PropM.refreshEffect(user,"equip")
                local active = user.dbase:query("active_suits") or {}
                if table.indexOf(active,suit) == -1 and ItemM.getAmount(user,id) > 0 then
                    e.tryRecordSuitActive(id)
                end
            end
            EventMgr.removeAll("WorkshopSuit")
            EventMgr.register("WorkshopSuit",event.ITEM_COUNT_UPDATED,changed)
            s.workshopSuitV1 = true
            return rows
        end
        """;
}
