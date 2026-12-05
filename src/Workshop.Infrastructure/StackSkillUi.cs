namespace Workshop.Infrastructure;

/// <summary>
/// 固定的迷宫被动状态界面。沿用 DungeonStatusItem 的图标和角标尺寸，
/// 在 DungeonMain 的头像状态栏上方另排一行，不接管主动技能或修改原有状态。
/// </summary>
internal static class StackSkillUi
{
    // 随技能表校验。图标为从左上开始的 64×64 RGBA 十六进制数据，不读取或释放外部文件。
    public const string Source = """
        local stacksById, strip, selected, retry = {}
        local workshopStackUse
        local function stackHud(scene)
            local parents = {scene}
            for depth = 1,12 do
                local children = {}
                for _,node in ipairs(parents) do
                    local hud = node:getChildByName("CT2")
                    if hud and hud:getChildByName("gain") and hud:getChildByName("hp_val") then
                        return hud
                    end
                    for _,child in ipairs(node:getChildren()) do
                        if child:isVisible() then children[#children+1] = child end
                    end
                end
                parents = children
            end
        end
        local function stackTouch(widget,action)
            widget:setTouchEnabled(true)
            widget:addTouchEventListener(function(_,kind)
                if kind == 2 then pcall(action) end
            end)
        end
        local function stackLabel(parent,text,size,x,y)
            local label = cc.Label:createWithTTF(text,"fonts/simhei.ttf",size)
            label:setPosition(x,y)
            parent:addChild(label,2)
            return label
        end
        local function fit(label,width)
            label:setScale(math.min(1,width/math.max(1,label:getContentSize().width)))
        end
        local function stackDetails(rule,reason)
            local n = stacksById[rule.id]
            local old = strip:getChildByName("details")
            if old then old:removeFromParent() end
            if not n or selected ~= rule.id then return end
            local active = rule.active
            local text,desc
            if active then
                text = "能量 "..n.."　消耗 "..active.cost.."　持续 "..active.turns.." 回合"
                desc = rule.desc
                if not string.find(desc,active.effect,1,true) then desc = active.effect..string.char(10)..desc end
            else
                text = n.." 层　攻击 +"..(rule.attack*n)
                if rule.critical then
                    text = text..string.format("　暴击倍率 ×%.2f",(rule.critBase+rule.critGain*n)/100)
                end
                desc = rule.desc
            end
            local scroll = ccui.ScrollView:create()
            scroll:setDirection(1)
            scroll:setClippingType(1)
            local body = stackLabel(scroll,desc,20,0,0)
            body:setDimensions(458,0)
            body:setAnchorPoint(cc.p(0,1))
            local height = math.max(24,body:getContentSize().height)
            local visible = math.min(height,200)
            scroll:setContentSize(cc.size(466,visible))
            scroll:setInnerContainerSize(cc.size(466,height))
            body:setPosition(0,height)
            scroll:jumpToTop()
            local bottom = active and 98 or 22
            scroll:setPosition(22,bottom)
            local h = visible+bottom+102
            local panel = ccui.Layout:create()
            panel:setName("details")
            panel:setContentSize(cc.size(510,h))
            panel:setAnchorPoint(cc.p(0.5,0))
            panel:setPosition(0,30)
            local bg = cc.DrawNode:create()
            bg:drawSolidRect(cc.p(0,0),cc.p(510,h),cc.c4f(0.89,0.70,0.35,1))
            bg:drawSolidRect(cc.p(3,3),cc.p(507,h-3),cc.c4f(0.14,0.12,0.10,1))
            panel:addChild(bg)
            stackTouch(panel,function()
                selected = nil
                panel:removeFromParent()
            end)
            local title = stackLabel(panel,rule.name,26,243,h-32)
            title:setColor(cc.c3b(255,215,124))
            fit(title,412)
            stackLabel(panel,"×",30,479,h-31)
            fit(stackLabel(panel,text,22,255,h-75),476)
            panel:addChild(scroll,2)
            if active then
                local button = ccui.Layout:create()
                button:setName("use")
                button:setContentSize(cc.size(264,44))
                button:setPosition(123,14)
                local fill = cc.DrawNode:create()
                local ready = n >= active.cost
                local color = ready and cc.c4f(0.57,0.31,0.08,1) or cc.c4f(0.34,0.32,0.29,1)
                fill:drawSolidRect(cc.p(0,0),cc.p(264,44),color)
                button:addChild(fill)
                fit(stackLabel(button,"释放 "..active.name,22,132,22),245)
                if not ready then reason = "还需 "..(active.cost-n).." 点能量" end
                if reason then fit(stackLabel(panel,reason,20,255,77),464) end
                stackTouch(button,function()
                    if not ready or selected ~= rule.id then return end
                    local ok,used,why = pcall(workshopStackUse,rule)
                    if ok and used then selected = nil end
                    if strip then stackDetails(rule,why or "暂时无法释放") end
                end)
                panel:addChild(button,3)
            end
            strip:addChild(panel,5)
        end
        local function stackButton(rule)
            local icon = ccui.Layout:create()
            icon:setContentSize(cc.size(46,46))
            icon:setAnchorPoint(cc.p(0.5,0.5))
            local art = cc.DrawNode:create()
            art:drawDot(cc.p(23,23),23,cc.c4f(0.89,0.70,0.35,1))
            art:drawDot(cc.p(23,23),21,cc.c4f(0.14,0.12,0.10,1))
            local hex = rule.icon
            local function channel(i)
                return tonumber(hex:sub(i,i+1),16)/255
            end
            local scale = 42/64
            for p = 0,4095 do
                local i = 8*p+1
                local a = channel(i+6)
                if a > 0 then
                    local x,y = 2+(p%64)*scale,2+(63-math.floor(p/64))*scale
                    art:drawSolidRect(cc.p(x,y),cc.p(x+scale,y+scale),
                        cc.c4f(channel(i),channel(i+2),channel(i+4),a))
                end
            end
            icon:addChild(art)
            local badge = stackLabel(icon,"0",20,45,10)
            badge:setName("layers")
            badge:setAnchorPoint(cc.p(1,0.5))
            badge:enableOutline(cc.c4b(0,0,0,255),2)
            stackTouch(icon,function()
                selected = selected ~= rule.id and rule.id or nil
                stackDetails(rule)
            end)
            return icon
        end
        local function renderStacks()
            if not next(stacksById) then
                if strip then strip:removeFromParent() end
                strip,selected = nil,nil
                return true
            end
            if not strip then
                local hud = stackHud(cc.Director:getInstance():getRunningScene())
                if not hud then return false end
                local node = hud:getChildByName("workshopStacks")
                if node then node:removeFromParent() end
                node = cc.Node:create()
                node:setName("workshopStacks")
                node:setPosition(0,186)
                node:registerScriptHandler(function(evt)
                    if evt == "exit" and node == strip then strip,selected = nil,nil end
                end)
                hud:addChild(node,30)
                strip = node
            end
            local count = 0
            for _ in pairs(stacksById) do count = count+1 end
            local x = (1-count)*25
            for _,rule in ipairs(rules) do
                local key = tostring(rule.id)
                local icon = strip:getChildByName(key)
                local n = stacksById[rule.id]
                if n then
                    if not icon then
                        icon = stackButton(rule)
                        icon:setName(key)
                        strip:addChild(icon)
                    end
                    icon:setPosition(x,0)
                    x = x+50
                    local badge = icon:getChildByName("layers")
                    if badge:getString() ~= tostring(n) then
                        badge:setString(tostring(n))
                        badge:setScale(math.min(1,44/badge:getContentSize().width))
                        if selected == rule.id then stackDetails(rule) end
                    end
                elseif icon then
                    if selected == rule.id then selected = nil stackDetails(rule) end
                    icon:removeFromParent()
                end
            end
            return true
        end
        local function workshopStackChanged(rule,n)
            stacksById[rule.id] = n
            if not cc or not ccui or retry then return end
            local ok,ready = pcall(renderStacks)
            if ok and not ready then
                local attempts = 0
                local scheduler = cc.Director:getInstance():getScheduler()
                retry = scheduler:scheduleScriptFunc(function()
                    attempts = attempts+1
                    local good,done = pcall(renderStacks)
                    if done or not good or attempts >= 20 then
                        scheduler:unscheduleScriptEntry(retry)
                        retry = nil
                    end
                end,0.5,false)
            end
        end
        local function hitPosition(target)
            if not target then return end
            local grid
            if target.getOwner then
                local pos = target:getOwner()
                local node = strip:getParent()
                while node and not grid do
                    if node.getGridByPos then grid = node:getGridByPos(pos) end
                    node = node:getParent()
                end
            elseif target.convertToWorldSpaceAR then
                grid = target
            end
            if grid and grid:getParent() then
                return strip:convertToNodeSpace(grid:convertToWorldSpaceAR(cc.p(0,0)))
            end
        end
        local function stackFx(rule,phase,target)
            local fx = rule[phase]
            if not strip or not fx then return end
            local key = phase..rule.id
            local old = strip:getChildByName(key)
            if old then old:removeFromParent() end
            local art = cc.DrawNode:create()
            art:setName(key)
            art:setPosition(0,phase == "cast" and -106 or 285)
            if phase == "hit" then
                local ok,pos = pcall(hitPosition,target)
                if ok and pos then art:setPosition(pos) end
            end
            local frame,frames = 0,math.max(6,math.ceil(fx.duration/33))
            local function draw()
                art:clear()
                local t = frame/frames
                local color = cc.c4f(fx.r/255,fx.g/255,fx.b/255,1-t)
                for i = 1,fx.count do
                    if fx.pattern == "ring" then
                        local radius = 18+72*t+5*(i-1)
                        art:drawCircle(cc.p(0,0),radius,0,48,false,1,1,color)
                    elseif fx.pattern == "slash" then
                        local shift = (2*i-fx.count-1)*5
                        local x = t*93-100
                        art:drawSegment(cc.p(x+shift,x),cc.p(x+shift+100,x+100),3-2*t,color)
                    elseif fx.pattern == "burst" then
                        local a = (i-1)*2*math.pi/fx.count
                        local x,y = math.cos(a),math.sin(a)
                        local r = 12+t*86
                        art:drawSegment(cc.p(x*r,y*r),cc.p(x*(r+28),y*(r+28)),3-2*t,color)
                    end
                end
                frame = frame+1
            end
            draw()
            local step = cc.Sequence:create(cc.DelayTime:create(fx.duration/1000/frames),cc.CallFunc:create(draw))
            local action = cc.Sequence:create(cc.Repeat:create(step,frames),cc.RemoveSelf:create())
            strip:addChild(art,3)
            art:runAction(action)
        end
        local function workshopFx(rule,phase,target)
            pcall(stackFx,rule,phase,target)
        end
        """;

    // 无联动规则时继续使用 v2 原字节。v3 的第二个按钮复用窗口、触控和像素绘制。
    public static readonly string LinkedSource = Source
        .Replace("local workshopStackUse", "local workshopStackUse, workshopSlashInfo, workshopSlashUse")
        .Replace("local n = stacksById[rule.id]", "local n = rule.energy or stacksById[rule.id]")
        .Replace("text = \"能量 \"", "text = rule.header or \"能量 \"")
        .Replace("panel:setPosition(0,30)", "panel:setPosition(0,rule.top and rule.top-h-36 or 30)")
        .Replace("local ready = n >= active.cost", "local ready = not rule.spent and n >= active.cost")
        .Replace("if not ready then reason", "if rule.spent then reason = \"本层已施放\" elseif not ready then reason")
        .Replace("pcall(workshopStackUse,rule)", "pcall(rule.use or workshopStackUse,rule)")
        + " " + LinkedButtons;

    // v5 与 UIDungeonMain 的原生快捷键同排。保留旧版完整文本供读回校验。
    public static string ModernSource { get; } = LinkedSource
        .Replace("local x = 0", "local x,y = -40,15")
        .Replace("x = math.min(x,other:getPositionX()-62)", "x,y = math.min(x,other:getPositionX()-65),other:getPositionY()")
        .Replace("bar:convertToWorldSpace(cc.p(x,0))", "bar:convertToWorldSpace(cc.p(x,y))")
        .Replace("56/46", "50/46")
        .Replace("local scale = 42/64", """
            local scale = 42/64
            if rule.owner then
                art:drawDot(cc.p(23,23),23,cc.c4f(0.09,0.09,0.12,1))
                art:drawDot(cc.p(23,23),20,cc.c4f(0.32,0.35,0.42,1))
                art:drawDot(cc.p(23,23),16,cc.c4f(0.09,0.10,0.13,1))
                scale = 30/64
            end
            local inset = 23-32*scale
            """)
        .Replace("2+(p%64)*scale,2+", "inset+(p%64)*scale,inset+")
        .Replace("local rim = cc.c4f", "local rim = cost and cc.c4f(0.80,0.84,0.92,1) or cc.c4f")
        .Replace("\"释放 \"..active.name", "rule.owner and \"使用\" or \"释放 \"..active.name")
        + " " + SlashActions + " " + SlashBookUi.Source;

    // v7 详情同时显示普攻触发率与倍率。连斩详情独立显示吸血，不参与普攻概率判定。
    public static string WithRates(string ui) => ui
        .Replace("暴击倍率 ×%.2f\",(rule.critBase", "暴击 %d%% ×%.2f\",rule.critChance or 100,(rule.critBase")
        .Replace("view.desc = table.concat", """
            local drain = ""
            if (s.lifeSteal or 0) > 0 then
                drain = "吸血 "..s.lifeSteal.."% · 按实际失血计算，可超过满血。"..string.char(10)
            end
            view.desc = drain..table.concat
            """);

    // 原生刷新会移除 energy_bar 全部子节点，按钮保留在 CT2。
    // 原生重建槽位后顺手重排，不轮询，也不提前加载主界面模块。
    private const string SlashActions = """
        local function aligned(...)
            if strip and next(linkedViews) then pcall(renderStacks) end
            return ...
        end
        local renderLinked = renderStacks
        renderStacks = function()
            local ui = rawget(_G,"UIDungeonMain")
            if ui and ui.initSkillEnergyBar then
                local init = ui.initSkillEnergyBar
                ui.initSkillEnergyBar = function(...) return aligned(init(...)) end
                renderStacks = renderLinked
            end
            return renderLinked()
        end
        local function showWorkshopSlash(rule)
            local view = linkedViews["slash"..rule.id]
            if not strip or not view or not stacksById[rule.id] then return false end
            selected = view.id
            stackDetails(view)
            return true
        end
        """;

    private const string LinkedButtons = """
        local linkedViews = {}
        local function refreshSlash(view)
            local rule = view.owner
            local energy,damage,used = workshopSlashInfo(rule)
            local n = stacksById[rule.id]
            local s = rule.slash
            local rate = s.basePercent + n*s.perStack
            view.spent = used
            local header = "本层可用 "..(used and "0/1" or "1/1").."　"..n.." 层"
            if s.cost > 0 then header = header.."　剑气 "..energy.."/100　消耗 "..s.cost end
            local summary = string.format("最多 %s 斩　每斩预估伤害 %s",s.hits,damage)
            local changed = view.header ~= header or view.active.effect ~= summary
            view.energy,view.header,view.active.effect = energy,header,summary
            view.desc = table.concat({"每斩 =（攻击 + 魔力）× "..rate.."%",
                "基础 "..s.basePercent.."%　每层 +"..s.perStack.."%　保留层数",
                "轮流斩击可见且可攻击的敌人。",
                "只剩一个目标时连斩，全部阵亡时停止。",
                "施放仅占一轮，该回合自身免受伤害。"},string.char(10))
            return changed
        end
        local baseDetails = stackDetails
        stackDetails = function(view,reason)
            if view.owner and selected == view.id then refreshSlash(view) end
            baseDetails(view,reason)
        end
        local function paintBadge(icon,n,cost,spent)
            if icon.workshopValue == n and icon.workshopSpent == spent then return end
            local art = icon:getChildByName("rim")
            if not art then
                art = cc.DrawNode:create()
                art:setName("rim")
                icon:addChild(art,1)
            end
            art:clear()
            local dark = cc.c4f(0.06,0.10,0.16,1)
            local rim = cc.c4f(0.98,0.79,0.43,1)
            local label = tostring(n)
            if cost then
                label = spent and "0/1" or "1/1"
                local progress = cost == 0 and 100 or n
                if n < cost then rim = cc.c4f(0.35,0.80,1,1) end
                if spent then
                    rim = cc.c4f(0.57,0.62,0.68,1)
                    art:drawDot(cc.p(23,23),23,cc.c4f(0.06,0.08,0.12,0.72))
                end
                local function point(i)
                    local a = i*math.pi/40
                    return cc.p(23+21.7*math.sin(a),23+21.7*math.cos(a))
                end
                for i = 1,80 do
                    art:drawSegment(point(i-1),point(i),1.4,i*100<=progress*80 and rim or dark)
                end
                if not spent and cost > 0 then art:drawDot(point(progress*0.8),1.65,cc.c4f(1,1,1,1)) end
            end
            local badge = icon:getChildByName("layers")
            badge:setString(label)
            local w = math.min(45,math.max(19,8+#label*9))
            art:drawSegment(cc.p(46-w+9,7),cc.p(37,7),9,rim)
            art:drawSegment(cc.p(46-w+9,7),cc.p(37,7),8,dark)
            badge:setAnchorPoint(cc.p(0.5,0.5))
            badge:setPosition(46-w/2,7)
            badge:setScale(math.min(0.77,(w-3)/math.max(1,badge:getContentSize().width)))
            icon.workshopValue,icon.workshopSpent = n,spent
        end
        local function slashOrigin()
            local root = strip:getParent():getParent()
            local board = root and root:getChildByName("CT1")
            local bar = board and board:getChildByName("skill_energy_bar")
            if not bar then return cc.p(258,692) end
            local x = 0
            for _,other in ipairs(bar:getChildren()) do
                if other:isVisible() then x = math.min(x,other:getPositionX()-62) end
            end
            return strip:convertToNodeSpace(bar:convertToWorldSpace(cc.p(x,0)))
        end
        local baseRender = renderStacks
        renderStacks = function()
            if not baseRender() then return false end
            if not strip then linkedViews = {} return true end
            local pos = slashOrigin()
            for _,rule in ipairs(rules) do
                if rule.slash then
                    local id = "slash"..rule.id
                    local view = linkedViews[id]
                    local icon = strip:getChildByName(id)
                    local n = stacksById[rule.id]
                    if n then
                        paintBadge(strip:getChildByName(tostring(rule.id)),n)
                        if not icon then
                            local s = rule.slash
                            view = {id=id,name=s.name,icon=s.icon,owner=rule,active={cost=s.cost,name=s.name}}
                            view.use = function(v) return workshopSlashUse(v.owner) end
                            linkedViews[id] = view
                            icon = stackButton(view)
                            icon:setName(id)
                            icon:setScale(56/46)
                            strip:addChild(icon)
                        end
                        icon:setPosition(pos.x,pos.y)
                        view.top = pos.y
                        pos.x = pos.x-62
                        local changed = refreshSlash(view)
                        paintBadge(icon,view.energy,view.active.cost,view.spent)
                        if changed and selected == id then stackDetails(view) end
                    elseif icon then
                        if selected == id then selected = nil baseDetails(view) end
                        icon:removeFromParent()
                        linkedViews[id] = nil
                    end
                end
            end
            return true
        end
        local function workshopSlashFx(rule,targets)
            if not strip or #targets == 0 then return end
            local points = {}
            for i,pos in ipairs(targets) do
                local ok,p = pcall(hitPosition,{getOwner=function() return pos end})
                points[i] = ok and p or cc.p(0,285)
            end
            local name = "strokes"..rule.id
            local old = strip:getChildByName(name)
            if old then old:removeFromParent() end
            local blade = cc.DrawNode:create()
            blade:setName(name)
            local number = stackLabel(blade,"",20,0,42)
            number:enableOutline(cc.c4b(14,23,36,255),2)
            local frame = 0
            local function draw()
                local hit,t = math.floor(frame/5)+1,(frame%5)/4
                frame = frame+1
                blade:clear()
                if not points[hit] then return end
                blade:setPosition(points[hit])
                number:setString(hit.." / "..#points)
                local angle = (hit%2==0 and -1 or 1)*(0.60+(hit%3)*0.14)
                local dx,dy = math.cos(angle),math.sin(angle)
                local x = math.max(-72,t*136-123)
                local y = math.min(72,t*176-20)
                local start,tip = cc.p(x*dx,x*dy),cc.p(y*dx,y*dy)
                local alpha = 1-t*0.78
                local mid = x*0.35+y*0.65
                local function edge(width,color)
                    local l = cc.p(mid*dx-width*dy,mid*dy+width*dx)
                    local r = cc.p(mid*dx+width*dy,mid*dy-width*dx)
                    blade:drawTriangle(start,l,r,color)
                    blade:drawTriangle(tip,r,l,color)
                end
                if hit%2 == 1 then
                    edge(13,cc.c4f(1,0.04,0.09,alpha*0.45))
                    edge(7,cc.c4f(1,0.11,0.12,alpha))
                    edge(3.5,cc.c4f(0.08,0.02,0.05,alpha))
                else
                    edge(13,cc.c4f(1,0.52,0.09,alpha*0.42))
                    edge(7,cc.c4f(1,0.79,0.42,alpha))
                    edge(3.5,cc.c4f(1,0.98,0.92,alpha))
                end
            end
            strip:addChild(blade,4)
            draw()
            local step = cc.Sequence:create(cc.DelayTime:create(0.032),cc.CallFunc:create(draw))
            blade:runAction(cc.Sequence:create(cc.Repeat:create(step,#points*5),cc.RemoveSelf:create()))
        end
        """;
}
