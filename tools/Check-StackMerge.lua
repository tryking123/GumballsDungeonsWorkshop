-- Lua 5.1，参数为 StackSkillLogic.SourceMerged(false) 明文，只检查工坊的本局进度函数。
local f = assert(io.open(assert(arg[1]), "rb"))
local source = f:read("*a")
f:close()
local env = setmetatable({rules = {
    {id = 511, ids = {[511] = true}, slash = {}, initial = 0, cap = 0, attack = 10,
     previous = {900001, 900011, 900021, 900031}, interval = 10, floorGain = 3, monsterGain = 1},
    {id = 900021, ids = {[900021] = true}}
}}, {__index = _G})
local update = setfenv(assert(loadstring(source .. "\nreturn stackUpdate")),env)()
local state = {count = 5, floor = 3, energy = 12, slashFloors = {["3"] = true}}
local a = {count = 9, floor = 8, energy = 6, slashFloors = {["8"] = true}}
local b = {count = 7, floor = 11, energy = 18, slashFloors = {["11"] = true}}
local progress = {["511"] = state, ["900001"] = a, ["900011"] = b,
                  ["900021"] = {count = 99, floor = 99, energy = 99, slashFloors = {["9"] = true}}}
local active = {[511] = true}
assert(update(progress, {}, 11) == 0 and not state.merged)
assert(update(progress, active, 11) == 90)
assert(state.count == 9 and state.floor == 11 and state.energy == 18)
assert(state.slashFloors["3"] and state.slashFloors["8"] and state.slashFloors["11"])
assert(not state.slashFloors["9"] and not state.merged["900021"])
assert(a.count == 9 and a.floor == 8 and a.energy == 6 and not a.slashFloors["3"])
assert(b.count == 7 and b.floor == 11 and b.energy == 18 and not b.slashFloors["8"])
state.energy = 2 -- 续局后不能再次取回已经花掉的旧剑气。
assert(update(progress, active, 8) == 90 and state.energy == 2)
assert(update(progress, active, 21, {}) == 130 and state.energy == 6)
local fresh = {["900011"] = b}
assert(update(fresh, active, 11) == 70 and fresh["511"].slashFloors["11"])
assert(fresh["511"].slashFloors ~= b.slashFloors)
print("Stack merge OK")
