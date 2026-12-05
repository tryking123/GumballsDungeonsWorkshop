-- Lua 5.1，只加载工坊自身的特殊页逻辑，模拟原生查询以检查作用域及失败回退。
local slash = {id = 900001, slash = {name = "无敌斩", cost = 0}}
rules = {{id = 511}, slash}
stacksById = {[511] = 3}
local native = {22101, 9781}
local function query() return native end
SkillM = {getDungeonSpecialSkills = query}
SlimeSkillM = {getAllSkills = query}
function workshopStackChanged(rule, n) stacksById[rule.id] = n end
local function checkTab() return #SkillM.getDungeonSpecialSkills() > 0 end
local book = {
    drawStyleTab = checkTab, switchStype = checkTab,
    redrawSpecialSkills = function() end, registerItemTouchEvent = function() end,
    collectSpecialTab = function(self, fail)
        if fail then error("simulated book error") end
        return SlimeSkillM.getAllSkills()
    end
}
function require(module)
    assert(module == "game/ui/form/spell/UIMagicScrolls")
    UIMagicScrolls = book
end
dofile(assert(arg[1]))
assert(#book:collectSpecialTab() == 2)
workshopStackChanged(slash, 0)
local ids = book:collectSpecialTab()
assert(#ids == 3 and ids[1] == 22101 and ids[2] == 9781 and ids[3] == slash.id)
assert(#native == 2 and #book:collectSpecialTab() == 3, "duplicate special")
assert(not pcall(book.collectSpecialTab, book, true))
assert(SlimeSkillM.getAllSkills == query, "failed to restore native query")
native = {}
assert(book:drawStyleTab() and book:switchStype(3) and #book:collectSpecialTab() == 1)
assert(SkillM.getDungeonSpecialSkills == query)
workshopStackChanged(slash, nil)
assert(not book:drawStyleTab() and #book:collectSpecialTab() == 0)
print("Slash book OK")
