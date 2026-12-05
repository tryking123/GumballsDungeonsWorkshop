namespace Workshop.Infrastructure;

/// <summary>联动主动斩击。沿用原生技能伤害、死亡通知、圣光守护与单轮结算。</summary>
internal static class LinkedSlashLogic
{
    // 只向施放时可见的怪物实例分配斩击，不翻开石板或另发死亡事件。
    // 416 的 common_status 挂载 459 invincible。endRound 先清理再调用轮末回调，
    // 因此把自动到期设在下一轮，由本轮同步结算显式移除。
    public static string Render(int version)
    {
        // 旧表按原字节校验。COMBAT_ROUND 的 isDelay 推迟了属性面板刷新。
        // PLAYER_MOVE 提交各个格子的动作，combatRound 使界面补刷属性，不再推进回合。
        string flush = version < 6 ? "" : """
            if #hits > 0 then
                local played = pcall(EventMgr.fire,event.PLAYER_MOVE,{pos=hits[1],combatRound=true})
                settled = settled and played
            end
            """ + " ";
        // 按各目标实际减少的生命合计，排除免伤和过量伤害，只在结尾取整一次。
        // 原生 setHp 支持溢出。读取 hp 属性以免把护盾计入生命。
        string track = version < 7 ? "" : "local rate, lost = slash.lifeSteal or 0, 0 ";
        string before = version < 7 ? "" : "local hp = rate > 0 and m:getHp() ";
        string after = version < 7 ? "" : "if hp then lost = lost + math.max(0,hp-math.max(0,m:getHp())) end ";
        string heal = version < 7 ? "" : """
            local amount = math.floor(lost * rate / 100)
            if amount > 0 then actor:setHp(actor:queryAttrib("hp") + amount) end
            """ + " ";
        return $$$"""
        local function installSlash(refresh, current)
            local busy
            local function damage(actor, slash, state)
                local base = actor:getAttack() + actor:getMagic()
                return math.max(0, math.floor(base * (slash.basePercent + state.count * slash.perStack) / 100))
            end
            workshopSlashInfo = function(rule)
                local state = current(rule.id)
                if not state or not rule.slash then return 0, 0, false end
                local used = state.slashFloors and state.slashFloors[tostring(DungeonM.currentLayer())]
                return state.energy or 0, damage(ME.user, rule.slash, state), used == true
            end
            local function valid(grid, monster, id)
                return grid and monster and grid.monster == monster and grid:isOpened() and grid:isMonster()
                    and not monster:isDead() and monster:getHp() > 0
                    and FormulaM.invoke("CAN_TARGET_INJURED", monster, id)
                    and FormulaM.invoke("CAN_AUDIENCE_INJURED", monster, id)
            end
            local function cast(rule)
                refresh()
                local actor, slash, state = ME.user, rule.slash, current(rule.id)
                if not state or not slash then return false, "绑定的被动技能未生效" end
                if DungeonM.getState() ~= DUNGEON_GAMING or actor:getHp() <= 0 then return false, "当前不能释放" end
                local view = UIDungeonMgr and UIDungeonMgr.getCurLevel()
                if view and view.isActionAllDown and not view:isActionAllDown() then return false, "请等待动作结束" end
                local floor = tostring(DungeonM.currentLayer())
                if state.slashFloors and state.slashFloors[floor] then return false, "本层已释放" end
                if (state.energy or 0) < slash.cost then return false, "剑气不足" end
                local grids = DungeonM.getCurrentDungeon()
                local targets, seen, hits = {}, {}, {}
                for pos,grid in pairs(grids or {}) do
                    local m = grid.monster
                    if valid(grid,m,rule.id) and not seen[m] then
                        seen[m] = true
                        targets[#targets+1] = {pos=pos, monster=m}
                    end
                end
                if #targets == 0 then return false, "没有可见且可攻击的敌人" end
                table.sort(targets, function(a,b) return a.pos < b.pos end)
                local status = CombatStatusM
                if status.checkStatus(actor,416) then return false, "圣光守护仍在生效" end
                local token = rule.id .. "/" .. floor .. "/" .. status.getRound(actor)
                local params = {id=459, key=1, value=1, end_round=status.getRound(actor)+2,
                    workshopSlashToken=token, workshopStateName=slash.name}
                if not status.applyStatus(actor,416,params) then return false, "无法获得本轮无敌" end
                local function shield() return actor.dbase:query("combat_status",{})[416] end
                local own = shield()
                local finished = pcall(function()
                    {{{track}}}local i = 1
                    while #hits < slash.hits and #targets > 0 do
                        if i > #targets then i = 1 end
                        local target = targets[i]
                        local m = target.monster
                        if not valid(grids[target.pos],m,rule.id) then
                            table.remove(targets,i)
                        else
                            local value = damage(actor,slash,current(rule.id) or state)
                            if not SkillM.getSequence(m) then SkillM.initSequence(actor,m,rule.id) end
                            SkillM.getSequence(m):hit(actor,m,rule.id)
                            if #hits == 0 then
                                state.slashFloors = state.slashFloors or {}
                                state.slashFloors[floor] = true
                                state.energy = (state.energy or 0) - slash.cost
                                pcall(workshopFx,rule,"cast",actor)
                            end
                            hits[#hits+1] = target.pos
                            {{{before}}}CombatM.receiveDamage(actor,m,value,rule.id,{level=1,assailantInfo={skill_id=rule.id}})
                            {{{after}}}i = i+1
                        end
                    end
                {{{heal}}}end)
                local settled = true
                if #hits > 0 then
                    pcall(workshopSlashFx,rule,hits)
                    settled = pcall(EventMgr.fire,event.COMBAT_ROUND,{pos=hits[1],isDelay=true})
                end
                local left = shield()
                if left and (left == own or left.workshopSlashToken == token) then status.clearStatus(actor,416) end
                {{{flush}}}refresh()
                if not finished or not settled then return false, "斩击结算中断，请检查本层进度" end
                if #hits == 0 then return false, "目标已消失" end
                return true
            end
            workshopSlashUse = function(rule)
                if busy then return false, "正在释放" end
                busy = true
                local ok, success, reason = pcall(cast,rule)
                busy = false
                if not ok then return false, "无法释放，请检查迷宫状态" end
                return success, reason
            end
        end
        """;
    }
}
