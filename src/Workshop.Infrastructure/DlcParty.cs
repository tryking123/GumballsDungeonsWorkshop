namespace Workshop.Infrastructure;

/// <summary>在游戏创建玩家后挂入 DLC 队员；原生存档保留可独立载入的队伍。</summary>
internal static class DlcParty
{
    // 25202915 的 collectUserData 返回独立副本，produceUser 在返回前发出 USER_INFO_UPDATED。
    // 只在副本顶层保存本局额外队伍信息。没有工坊时游戏忽略此字段，照常载入原生角色。
    internal const string Source = """
        local partyKey = "workshop_dlc_party_v1"
        local owner, pendingParty, nativeLead, nativeLinks, partyPets
        local function originalLinks(links)
            if not links then return nil, false end
            local copy, changed = {}, false
            for i,id in ipairs(links) do
                if byRole[id] then copy[i], changed = 0, true else copy[i] = id end
            end
            return copy, changed
        end
        local function saveParty(data)
            local db, pets = data.dbase, data.pets
            local lead, links = db.active_pet, db.lictor_pets
            local keep, changed = originalLinks(links)
            if byRole[lead] or changed then
                local party = {lead=lead,links=links}
                if byRole[lead] then
                    local saved = pets[lead] or partyPets[lead]:getSaveData()
                    party.career = saved.career
                    db.active_pet, db.lictor_pets = nativeLead, nativeLinks
                else
                    db.lictor_pets = keep
                end
                data[partyKey] = party
            end
            if not byRole[lead] and pets[lead] then nativeLead, nativeLinks = lead, keep end
            for id in pairs(byRole) do pets[id] = nil end
            local history = db.all_active_pet
            if history then
                for i=#history,1,-1 do
                    if byRole[history[i]] then table.remove(history,i) end
                end
            end
        end
        local installed
        local function installParty()
            if installed then return true end
            if not (ME and ME.produceUser and DataManageM and DataManageM.collectUserData) then
                if EventMgr and event and event.START_GAME then
                    EventMgr.removeAll("WorkshopDlcPartyInit")
                    EventMgr.register("WorkshopDlcPartyInit",event.START_GAME,installParty)
                end
                return false
            end
            local produce, collect = ME.produceUser, DataManageM.collectUserData
            function ME.produceUser(data,fresh)
                pendingParty = not fresh and data[partyKey] or nil
                produce(data,fresh)
                pendingParty = nil
            end
            function DataManageM.collectUserData(...)
                local data = collect(...)
                if owner and ME.user == owner then saveParty(data) end
                return data
            end
            installed = true
            return true
        end
        local function prepareParty()
            if not installParty() then return false end
            local user = ME.user
            if not user or not user.pets or not user.dbase then return false end
            if owner == user then return true end
            local db = user.dbase
            local lead = db:query("active_pet")
            if not user.pets[lead] or byRole[lead] then return false end
            local extra = {}
            for _,h in ipairs(heroes) do
                if user.pets[h.role] then return false end
                extra[h.role] = makePet(h)
                if not extra[h.role] then return false end
            end
            owner, nativeLead, nativeLinks = user, lead, originalLinks(db:query("lictor_pets"))
            partyPets = extra
            for id,pet in pairs(extra) do user.pets[id] = pet end
            db:deleteTemp("petsTotalRank")
            local party = pendingParty
            if type(party) == "table" and (extra[party.lead] or party.lead == lead) then
                local active = extra[party.lead]
                if active then
                    if type(party.career) == "table" then active:updateCareerData(party.career,false) end
                    db:set("active_pet",party.lead)
                end
                if type(party.links) == "table" then
                    local links = {}
                    for i,id in ipairs(party.links) do
                        links[i] = user.pets[id] and id ~= party.lead and id or 0
                    end
                    db:set("lictor_pets",links)
                elseif active then db:set("lictor_pets",{}) end
            end
            return true
        end
        """;
}
