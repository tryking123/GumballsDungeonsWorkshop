namespace Workshop.Infrastructure;

/// <summary>让端游自己的世界树、出战、链接和迷宫读取同一批独立角色。</summary>
internal static class DlcRuntime
{
    // 位置表加载早于读档。只填补缺号，不移动原表坐标，也不重复绘制旧图鉴。
    internal const string Source = """
        local byRole = {}
        for _,h in ipairs(heroes) do byRole[h.role] = h end
        local function extendTree(rows)
            local positions = {}
            for _,row in ipairs(rows) do positions[row.id] = row.position end
            for i=1,160+#heroes do
                if not positions[i] then
                    local x,y = string.match(positions[i-6],"(%d+)%s*,%s*(%d+)")
                    positions[i] = x..", "..(tonumber(y)+544)
                    rows[#rows+1] = {id=i,position=positions[i]}
                end
            end
        end
        """ + " " + DlcAppearance.Source + " " + DlcSkills.Source +
        " " + DlcEarlySpecials.Source + " " + DlcLateSpecials.Source + " " + """
        local function makePet(h)
            local pet = Pet.new(h.role,{rank=5,level=1,special=h.specialMax,
                equipments={},feed_record={},upgrade_prop={},career={}})
            function pet:getTalentSkillId(rank)
                if rank and rank < 5 then return TalentM.getTalentByRank(h.talentId,rank) end
                return h.talentMax
            end
            return pet
        end
        """ + " " + DlcParty.Source + " " + """
        local function prepareRoles()
            if PetM.workshopDlcRoles then return end
            local query, camp, illustrate = PetM.query, CampM.getPetCamp, PetM.getIllustratePets
            local orders = {[1]={1,4,2},[4]={4,1,2},[16]={2,4,1}}
            for _,h in ipairs(heroes) do
                h.row = {class_id=h.role,default_model=h.role,name=h.name,type=h.job,
                    hp=h.hp,mp=h.mp,attack=h.attack,magic=h.magic,accuracy=h.accuracy,dodge=h.dodge,
                    init_rank=5,max_rank=5,init_level=1,max_level=1,sex=1,get_type=1,
                    department_order={unpack(orders[h.job])},activate_cost={},upgrade_rank_cost={},
                    upgrade_rank_need={},original_skills={},dbase={},show_priority=h.role,balance=1000,
                    desc=h.specialText,talk="",books="",talent=h.talentId,special=h.specialId}
                local members = CampM.query(h.camp,"pets")
                members[#members+1] = h.role
            end
            function PetM.query(id,key)
                local h = byRole[id]
                if not h then return query(id,key) end
                if key == "name" then return PetM.genPetName(h.name) end
                if key == "short_name" then return h.name end
                if key == nil or key == "" then return h.row end
                return h.row[key]
            end
            function CampM.getPetCamp(id)
                if byRole[id] then return byRole[id].camp end
                return camp(id)
            end
            local activated = PetM.isActivated
            function PetM.isActivated(id)
                if byRole[id] then return PetM.getMyPet(id) ~= nil end
                return activated(id)
            end
            function PetM.getIllustratePets(id)
                local list = illustrate(id)
                for _,h in ipairs(heroes) do
                    if type(id) ~= "number" or id == h.camp then list[#list+1] = h.role end
                end
                return list
            end
            local function block(fn)
                return function(id,...)
                    if byRole[id] then return false end
                    return fn(id,...)
                end
            end
            PetM.canFeed = block(PetM.canFeed)
            PetM.canOperate = block(PetM.canOperate)
            PetM.isMaterialEnough = block(PetM.isMaterialEnough)
            PetM.canLevelUp = block(PetM.canLevelUp)
            PetM.canUpgradeRank = block(PetM.canUpgradeRank)
            local equip = EquipM.getHeroEquip
            function EquipM.getHeroEquip(pet,kind,slot)
                if pet and byRole[pet.classId] and slot == 1 then
                    if kind == EQUIP_TYPE_WEAPON then return 3401 end
                    if kind == EQUIP_TYPE_MEDAL then return 2501 end
                end
                return equip(pet,kind,slot)
            end
            local check = TalentM.checkTalent
            function TalentM.checkTalent(...)
                local user = ME.user
                local all, original = user.pets, {}
                for id,pet in pairs(all) do if not byRole[id] then original[id] = pet end end
                user.pets = original
                local ok, result = pcall(check,...)
                user.pets = all
                if not ok then error(result,0) end
                return result
            end
            PetM.workshopDlcRoles = true
        end
        local ready
        local function join()
            local user = ME and ME.user
            if not user or user == ready then return end
            if not prepareSkills() then return end
            prepareEarly(registerLate)
            prepareLate()
            prepareAppearance()
            prepareRoles()
            if prepareParty() then
                ready = user
                if ME.isInGame then PropM.refreshEffect(user,"skill") end
            end
        end
        local positions = get_talent_pos_CSV
        function get_talent_pos_CSV(...)
            local rows = positions(...)
            extendTree(rows)
            installParty()
            EventMgr.removeAll("WorkshopDlcRoster")
            EventMgr.register("WorkshopDlcRoster",event.USER_INFO_UPDATED,join)
            EventMgr.register("WorkshopDlcRoster",event.LOGIN_OK,join)
            return rows
        end
        """;
}
