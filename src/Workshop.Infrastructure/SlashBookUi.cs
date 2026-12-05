namespace Workshop.Infrastructure;

/// <summary>只在魔法书计算页面时补充联动技能。原生技能列表、费用和施放逻辑保持独立。</summary>
internal static class SlashBookUi
{
    public const string Source = """
        do
            local installed
            local function during(t,k,v,fn,...)
                local old = t[k]
                t[k] = v
                local function restore(ok,...)
                    t[k] = old
                    if not ok then error((...),0) end
                    return ...
                end
                return restore(pcall(fn,...))
            end
            local function bookQuery(fn,model,key)
                return function(self,...)
                    local linked = {}
                    for _,rule in ipairs(rules) do
                        if rule.slash and stacksById[rule.id] then linked[rule.id] = rule end
                    end
                    self.workshopSlash = linked
                    if not next(linked) then return fn(self,...) end
                    local m = _G[model]
                    local query = m[key]
                    local function list(...)
                        local ids = {}
                        for _,id in ipairs(query(...) or {}) do
                            if not linked[id] then ids[#ids+1] = id end
                        end
                        for _,rule in ipairs(rules) do
                            if linked[rule.id] then ids[#ids+1] = rule.id end
                        end
                        return ids
                    end
                    return during(m,key,list,fn,self,...)
                end
            end
            local function entry(self,cell)
                local i = tonumber(cell:getName():match("^magic(%d+)$"))
                local data = self.data and self.data[i]
                return data and self.workshopSlash and self.workshopSlash[data.skillId]
            end
            local function draw(cell,rule)
                local energy,damage,used = workshopSlashInfo(rule)
                local s = rule.slash
                local image = cell:getChildByName("workshopSlash")
                if not image then
                    image = stackButton(s)
                    image:setName("workshopSlash")
                    image:setTouchEnabled(false)
                    image:getChildByName("layers"):setVisible(false)
                    image:setPosition(0,17)
                    image:setScale(60/46)
                    cell:addChild(image,1)
                    if getSpellCostIcon then cell:getChildByName("cost"):loadTexture(getSpellCostIcon("slime")) end
                    if getSpellOwnIcon then cell:getChildByName("own"):loadTexture(getSpellOwnIcon("slime")) end
                    for _,key in ipairs({"name","use","count"}) do
                        local label = cell:getChildByName(key)
                        label:setFontName("fonts/simhei.ttf")
                        label:setFontSize(key == "name" and 19 or 20)
                        if key ~= "name" then label:enableOutline(cc.c4b(40,25,12,255),2) end
                    end
                end
                local name = cell:getChildByName("name")
                name:setString(s.name)
                fit(name,190)
                cell:getChildByName("use"):setString(tostring(s.cost))
                cell:getChildByName("count"):setString(used and "0/1" or "1/1")
                cell:getChildByName("magic_pic"):setVisible(false)
                local mask = cell:getChildByName("mask")
                mask:setLocalZOrder(2)
                mask:setVisible(used or energy < s.cost)
            end
            local function installBook()
                if not UIMagicScrolls then require("game/ui/form/spell/UIMagicScrolls") end
                local book = UIMagicScrolls
                if not book or installed == book then return end
                local touch,redraw = book.registerItemTouchEvent,book.redrawSpecialSkills
                if not (touch and redraw and book.collectSpecialTab and book.drawStyleTab and book.switchStype) then return end
                book.collectSpecialTab = bookQuery(book.collectSpecialTab,"SlimeSkillM","getAllSkills")
                book.drawStyleTab = bookQuery(book.drawStyleTab,"SkillM","getDungeonSpecialSkills")
                book.switchStype = bookQuery(book.switchStype,"SkillM","getDungeonSpecialSkills")
                if book.special2normal then
                    book.special2normal = bookQuery(book.special2normal,"SkillM","getDungeonSpecialSkills")
                end
                book.registerItemTouchEvent = function(self,cell,...)
                    local rule = self:getSelectType() == 3 and entry(self,cell)
                    if not rule then return touch(self,cell,...) end
                    stackTouch(cell:getChildByName("bg"),function()
                        if stacksById[rule.id] then
                            self:hideMe()
                            showWorkshopSlash(rule)
                        end
                    end)
                end
                book.redrawSpecialSkills = function(self,...)
                    local linked = self.workshopSlash
                    if not linked or not next(linked) or not self.data then return redraw(self,...) end
                    local native,custom = {},false
                    for i,item in ipairs(self.data) do
                        if linked[item.skillId] then custom = true
                        else native[i] = item end
                    end
                    if not custom then return redraw(self,...) end
                    if next(native) then during(self,"data",native,redraw,self,...) end
                    for _,page in ipairs(self.panel:getChildren()) do
                        for _,cell in ipairs(page:getChildren()) do
                            local rule = entry(self,cell)
                            if rule then draw(cell,rule) end
                        end
                    end
                end
                installed = book
            end
            if UIMagicScrolls then pcall(installBook) end
            local changed = workshopStackChanged
            workshopStackChanged = function(rule,n)
                if rule.slash and n and not installed then pcall(installBook) end
                return changed(rule,n)
            end
        end
        """;
}
