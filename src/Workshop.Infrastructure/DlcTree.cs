namespace Workshop.Infrastructure;

/// <summary>在世界树现有节点上方追加只读图鉴。展示数据不加入玩家角色、技能和存档。</summary>
internal static class DlcTree
{
    // 由工坊固定生成。外层提供 heroes 数组，手游编号不作为端游角色编号使用。
    public const string Source = """
        local group, positions = "WorkshopDlcTree", {}
        local gold = function() return cc.c3b(255,214,134) end
        local function label(parent,text,x,y,size,width)
            local node = cc.Label:createWithTTF(text,"fonts/simhei.ttf",size)
            node:setPosition(x,y)
            if width then node:setScale(math.min(1,width/math.max(1,node:getContentSize().width))) end
            parent:addChild(node,2)
            return node
        end
        local function picture(parent,path,x,y,limit)
            local node = ccui.ImageView:create()
            node:loadTexture(path)
            local s = node:getContentSize()
            node:setScale(limit/math.max(1,s.width,s.height))
            node:setPosition(x,y)
            parent:addChild(node,1)
        end
        local function touch(node,callback)
            node:setTouchEnabled(true)
            node:addTouchEventListener(function(_,kind)
                if kind == 2 then pcall(callback) end
            end)
        end
        local function details(tree,h)
            local key = group.."Details"
            if tree:getChildByName(key) then return end
            local size = AlignM and AlignM.frameSize or cc.Director:getInstance():getWinSize()
            local overlay = ccui.Layout:create()
            overlay:setName(key)
            overlay:setContentSize(cc.size(size.width,size.height))
            overlay:setSwallowTouches(true)
            touch(overlay,function() overlay:removeFromParent() end)
            local shade = cc.DrawNode:create()
            shade:drawSolidRect(cc.p(0,0),cc.p(size.width,size.height),cc.c4f(0,0,0,0.65))
            overlay:addChild(shade)
            local card = ccui.Layout:create()
            card:setContentSize(cc.size(560,740))
            card:setAnchorPoint(cc.p(0.5,0.5))
            card:setPosition(size.width/2,size.height*0.47)
            card:setScale(math.min(size.width/640,size.height/960))
            overlay:addChild(card,1)
            local bg = cc.DrawNode:create()
            local trim = cc.c4f(0.84,0.65,0.32,1)
            bg:drawSolidRect(cc.p(0,0),cc.p(560,740),trim)
            bg:drawSolidRect(cc.p(4,4),cc.p(556,736),cc.c4f(0.13,0.11,0.09,1))
            bg:drawSolidRect(cc.p(32,436),cc.p(528,438),trim)
            card:addChild(bg)
            label(card,h.name,280,696,34,500):setColor(gold())
            label(card,h.camp.."   ★★★★★",280,658,22,500)
            picture(card,h.portrait,132,540,210)
            label(card,h.certificate,382,610,24,278):setColor(gold())
            label(card,"生命 "..h.hp.."    魔法 "..h.mp,382,561,23,280)
            label(card,"攻击 "..h.attack.."    魔力 "..h.magic,382,521,23,280)
            label(card,"生命和魔法含五阶证书加成",382,476,19,290)
            local function skill(title,text,y,height)
                label(card,title,280,y,24,410):setColor(gold())
                local body = label(card,text,280,y-27,21)
                body:setAnchorPoint(cc.p(0.5,1))
                body:setDimensions(490,0)
                body:setScale(math.min(1,height/math.max(1,body:getContentSize().height)))
            end
            skill("天赋 Lv.6    "..h.talent,h.talentText,402,92)
            picture(card,h.skillIcon,52,254,44)
            skill("专属 Lv.5    "..h.special,h.specialText,254,147)
            label(card,"DLC 图鉴    ·    点击返回世界树",280,42,21,500):setColor(gold())
            tree:addChild(overlay,1000)
        end
        local function tile(parent,tree,h,x,y)
            local node = ccui.Layout:create()
            node:setAnchorPoint(cc.p(0.5,0.5))
            node:setContentSize(cc.size(136,136))
            node:setPosition(x,y)
            node:setPropagateTouchEvents(true)
            touch(node,function() details(tree,h) end)
            picture(node,h.icon,68,68,154)
            local badge = label(node,"DLC  ★★★★★",68,17,16,134)
            badge:setColor(gold())
            badge:enableOutline(cc.c4b(39,23,8,255),2)
            parent:addChild(node)
        end
        local function extend(root,inner,trunk,height,step,total)
            for row=1,math.ceil(total/6) do
                local name = group.."Branch"..row
                if not inner:getChildByName("tree_trunk"..row) and not inner:getChildByName(name) then
                    local part = ccui.ImageView:create()
                    part:setName(name)
                    part:loadTexture("images/ui/talent/bg3.png")
                    part:setAnchorPoint(cc.p(0.5,0))
                    part:setPosition(trunk:getPositionX(),trunk:getPositionY()+row*step)
                    inner:addChild(part)
                end
            end
            local sky = root:getChildByName("SKY")
            if not sky then return end
            local top = 0
            for _,part in ipairs(sky:getChildren()) do top = math.max(top,part:getPositionY()) end
            for i=1,math.ceil((height-top)/534) do
                local part = ccui.ImageView:create()
                part:loadTexture("images/ui/talent/bg2.jpg")
                part:setAnchorPoint(cc.p(0.5,1))
                part:setScale(2)
                part:setPosition(320,top+i*534)
                sky:addChild(part,-100-i)
            end
        end
        local function draw(tree)
            local root = tree.node
            if not root then
                for _,node in ipairs(tree:getChildren()) do
                    if node:getChildByName("container") then root = node break end
                end
            end
            local scroll = root and root:getChildByName("container")
            local inner = scroll and scroll:getInnerContainer()
            local icons = inner and inner:getChildByName("icon_node")
            local trunk = inner and inner:getChildByName("tree_trunk")
            if not (icons and trunk and positions[7]) then return end
            local count = #icons:getChildren()
            local old = inner:getChildByName(group)
            if old and old:getTag() == count then return end
            local step = positions[7][2]-positions[1][2]
            local layer = ccui.Layout:create()
            layer:setName(group)
            layer:setTag(count)
            layer:setPropagateTouchEvents(true)
            local size = scroll:getInnerContainerSize()
            local height = size.height
            for i,h in ipairs(heroes) do
                local n = count+i
                local pos = positions[n]
                if not pos then
                    local first = positions[(n-1)%6+1]
                    pos = {first[1],first[2]+step*math.floor((n-1)/6)}
                end
                tile(layer,tree,h,pos[1],pos[2])
                height = math.max(height,pos[2]+450)
            end
            layer:setContentSize(cc.size(size.width,height))
            if height > size.height then
                local y = inner:getPositionY()
                scroll:setInnerContainerSize(cc.size(size.width,height))
                inner:setPositionY(y)
            end
            if old then old:removeFromParent() end
            inner:addChild(layer,icons:getLocalZOrder()+1)
            extend(root,inner,trunk,height,step,count+#heroes)
        end
        local function refresh()
            local scene = UIMgr and UIMgr.getCurrentScene()
            local tree = scene and scene:getFormByName("UITalentMain")
            if not tree then return end
            if performWithDelay then
                performWithDelay(tree,function() pcall(draw,tree) end,0.03)
            else draw(tree) end
        end
        local function opened(e)
            if e and (e.name == "UITalentMain" or e.get == "UITalentMain") then pcall(refresh) end
        end
        local function install(rows)
            for _,row in ipairs(rows) do
                local x,y = string.match(row.position,"(%d+)%s*,%s*(%d+)")
                positions[row.id] = {tonumber(x),tonumber(y)}
            end
            EventMgr.removeAll(group)
            if event.ADD_FORM then EventMgr.register(group,event.ADD_FORM,opened) end
            if event.FOCUS_CHANGED then EventMgr.register(group,event.FOCUS_CHANGED,opened) end
            if event.GAIN_PET then EventMgr.register(group,event.GAIN_PET,function() pcall(refresh) end) end
        end
        local original = get_talent_pos_CSV
        function get_talent_pos_CSV(...)
            local rows = original(...)
            pcall(install,rows)
            return rows
        end
        """;
}
