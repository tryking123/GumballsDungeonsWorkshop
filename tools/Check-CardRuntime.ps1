#Requires -Version 7.6
# 读取实际游戏技能表，只在内存预览和还原。传 -Lua lua5.1 或 -Python py（需 lupa.lua51）检查脚本语法。
param([string]$GameDirectory, [string]$AssemblyDirectory, [string]$Lua, [string]$Python)
$ErrorActionPreference = 'Stop'
if (!$AssemblyDirectory) { $AssemblyDirectory = Join-Path $PSScriptRoot '../src/Workshop.Infrastructure/bin/Release/net10.0' }
Add-Type -Path "$AssemblyDirectory/Workshop.Core.dll"
Add-Type -Path "$AssemblyDirectory/Workshop.Infrastructure.dll"
$assembly = [Workshop.Infrastructure.GameTables].Assembly
$ctor = $assembly.GetType('Workshop.Infrastructure.CreationTable', $true).GetConstructors()[0]
$catalog = [Workshop.Core.SkillCatalog]
$plan = [Workshop.Core.SkillPlan]
$creation = [Workshop.Core.Creation]

function Open-SkillTable([byte[]]$bytes) {
    $ctor.Invoke([object[]]@($GameDirectory, 'skill', $bytes))
}
function Assert-CardRuntime($valid, $message) {
    if (!$valid) { throw $message }
}
function Assert-CardRejected([scriptblock]$action, $message) {
    try { $null = & $action }
    catch {
        for ($ex = $_.Exception; $ex; $ex = $ex.InnerException) {
            if ($ex -is [IO.InvalidDataException]) { return }
        }
        throw
    }
    throw $message
}

# 单独校验每类示例，避免组合测试掩盖依赖。每张分支卡后紧跟一张同触发的事件卡。
Assert-CardRuntime ($catalog::Modes.Count -eq 49) '效果目录数量异常。'
$branch = $catalog::Default('分支结算')
$choices = @($branch, $catalog::Default('资源恢复'), $branch, $catalog::Default('探索点变动'))
$mismatched = [Collections.Generic.List[string]]::new()
$all = foreach ($mode in $catalog::Modes) {
    $card = $catalog::Default($mode.Name)
    $sample = switch ($mode.Name) {
        '层数加成' { $catalog::Default('层数变化'); $card }
        '授予招式' { $card; $catalog::Default('多段攻击') }
        '分支结算' { $choices }
        default { $card }
    }
    $example = $plan::new($mode.Name, '', @($sample))
    $work = $example.ToCreation()
    if ($plan::FromCreation($work).ToJson() -cne $example.ToJson() -or
        ![Workshop.Infrastructure.SkillLibrary]::CanEquip($work)) { $mismatched.Add($mode.Name) }
    if ($mode.Name -eq '分支结算') { $choices } else { $card }
}
Assert-CardRejected { $plan::new('孤立招式', '', @($catalog::Default('授予招式'))).ToCreation() } '未拒绝缺少主动效果的招式。'
Assert-CardRejected { $plan::new('孤立加成', '', @($catalog::Default('层数加成'))).ToCreation() } '未拒绝缺少同名层数变化的加成。'
$oversize = $plan::new('大型方案', '仅保留方案', (@($catalog::Default('属性增减')) * 1500))
$oversize.ShowEffects = $false
Assert-CardRuntime ($plan::FromJson($oversize.ToJson()).Cards.Length -eq 1500) '大方案的重复卡片未全部保留。'
Assert-CardRejected { $oversize.ToCreation() } '误将超出作品字节上限的方案作为可装备技能。'
Assert-CardRejected { $plan::new('孤立分支', '', @($branch)).ToCreation() } '未拒绝孤立分支。'
Assert-CardRejected { $plan::new('触发不符', '', @($branch, $catalog::Default('直接伤害'))).ToCreation() } '未拒绝触发不符的分支。'
Assert-CardRejected { $plan::new('错误分支', '', @($branch, $catalog::Default('地格生成'))).ToCreation() } '未拒绝原生规则分支。'
foreach ($name in '道具补给', '地格生成', '专属交互') {
    $copy = $plan::FromJson($plan::new('错误引用', '', @($catalog::Default($name))).ToJson())
    $copy.Cards[0].Reference = '未注册的对象'
    Assert-CardRejected { $copy.ToCreation() } "$name 接受了不能执行的引用。"
}

# 将所有类别编入同一条五级链。用简短的手写说明避免长列表超过游戏展示上限。
$combined = $plan::new('全目录', '第 {等级} 级 · {效果1}', $all)
$combined.ShowEffects = $false
$work = $combined.ToCreation()
Assert-CardRuntime ($work.Version -eq 5 -and $work.Plan.Cards.Length -eq $all.Count -and
    $creation::FromJson($work.ToJson()).Plan.ToJson() -ceq $combined.ToJson()) '组合卡草稿读回不一致。'
$flags = [Reflection.BindingFlags]'NonPublic,Static'
$plain = $assembly.GetType('Workshop.Infrastructure.CardRuntime', $true).GetMethod('Plain', $flags)
$encode = $assembly.GetType('Workshop.Infrastructure.StackRuntime', $true).GetMethod('Script', $flags)
$entry = [ValueTuple[Workshop.Core.Creation,int[]]]::new($work, [int[]](501..505))
$rules = [Array]::CreateInstance($entry.GetType(), 1)
$rules[0] = $entry
$script = $plain.Invoke($null, (, $rules))
$rows = [regex]::Matches($script, '\{index=(\d+),effect="([^"]+)",.*?native=(nil|\{[^}]+\})\}')
Assert-CardRuntime ($rows.Count -eq $all.Count) '生成脚本遗漏或重复了卡片。'
for ($i = 0; $i -lt $all.Count; $i++) {
    $card = $all[$i]
    $row = $rows[$i].Groups
    $name = $card.Effect
    $native = [Workshop.Core.WorldCards]::Native($card)
    Assert-CardRuntime ([int]$row[1].Value -eq ($i+1) -and $row[2].Value -ceq $name -and
        $row[3].Value -ceq $native) "$name 顺序、名称或原生规则错误。"
    foreach ($field in 'trigger','target','scope','first','second','reference','condition',
            'value1','value2','value3','count','chance','interval','turnCost','rounds') {
        $value = $card.$field ?? 0
        if ($value -is [string]) { $value = '"' + $value + '"' }
        Assert-CardRuntime ($row[0].Value.Contains(",$field=$value,")) "$name 的 $field 未正确编入脚本。"
    }
    if ($native -ne 'nil') { continue }
    $handler = if ($card.Trigger -eq '常驻' -or $name -eq '分支结算') { '\.effect\s*==\s*"' + $name + '"' }
        else { 'effects\["' + $name + '"\]\s*=\s*function' }
    Assert-CardRuntime ($script -cmatch $handler) "$name 缺少处理逻辑。"
}
if ($Lua -or $Python) {
    if ($Lua) { $script | & $Lua -e 'assert(_VERSION=="Lua 5.1") assert(loadstring(io.read("*a")))' }
    else { $script | & $Python -B -X utf8 -c 'import sys,lupa.lua51 as l; l.LuaRuntime().compile(sys.stdin.read())' }
    Assert-CardRuntime ($LASTEXITCODE -eq 0) 'Lua 5.1 编译失败。'
    Write-Host 'Lua 5.1 语法检查通过。'
} else { Write-Warning '未指定 Lua 5.1 解释器，跳过语法检查。' }

if (!$GameDirectory) { $GameDirectory = [Workshop.Infrastructure.GameLocation]::Discover() }
$installed = [IO.File]::ReadAllBytes((Join-Path $GameDirectory 'src/game/csv/skill.luac'))
$current = Open-SkillTable $installed
Assert-CardRuntime ([Linq.Enumerable]::SequenceEqual[byte]($installed, $current.Editable().Render())) '当前游戏技能表读回失败。'
$source = $current.Source
$base = Open-SkillTable $source
$bytes = $base.Change(501, $work)
$table = Open-SkillTable $bytes
$marker = '--[[WSK1]]'
$text = [Text.Encoding]::UTF8.GetString($bytes)
Assert-CardRuntime ($text.Contains($marker + $encode.Invoke($null, @($script))) -and
    $table.Mounted[501].ToJson() -ceq $work.ToJson()) '全局五级链或实际嵌入的脚本与预期不符。'
Assert-CardRuntime ([Linq.Enumerable]::SequenceEqual[byte]($source, $table.Change(501, $null))) '单独卸载卡片未还原原表。'

# 普通、旧叠层和新卡片同时存在。1 号角色复用全局链，另两人共用一份个人技能。
$ordinary = $creation.GetMethod('New').Invoke($null, @([Workshop.Core.CreationKind]::Skill))
$legacy = $creation::NewStackSkill()
$rgba = [byte[]]::new(64 * 64 * 4)
$rgba[3] = 255
$legacy.Stack.Icon = [Convert]::ToBase64String($rgba)
$existing = (Open-SkillTable $base.Change(511, $ordinary)).Change(521, $legacy)
$globalBytes = (Open-SkillTable $existing).Change(501, $work)
$attrs = foreach ($n in 1..12) {
    [Workshop.Core.SkillCard]::new('属性增减', '常驻', '友方', '仅自己', '攻击', '增加点数', $n, 1, 0)
}
$repeat = $plan::new('重复属性', '', $attrs).ToCreation()
$bindings = [Collections.Generic.Dictionary[int,Workshop.Core.Creation]]::new()
$bindings[1] = $work
$bindings[2] = $bindings[3] = $repeat
$mixed = (Open-SkillTable $globalBytes).Bind($bindings)
$table = Open-SkillTable $mixed
Assert-CardRuntime ($table.Mounted.Count -eq 3 -and $table.Mounted[511].ToJson() -ceq $ordinary.ToJson() -and
    $table.Mounted[521].ToJson() -ceq $legacy.ToJson() -and $table.Bindings.Count -eq 3 -and
    $table.Bindings[1].ToJson() -ceq $work.ToJson() -and $table.Bindings[2].ToJson() -ceq $repeat.ToJson() -and
    $table.Bindings[3].Plan.Cards.Length -eq 12) '旧技能、绑定或重复效果读回不一致。'
Assert-CardRuntime ([Linq.Enumerable]::SequenceEqual[byte]($mixed, $table.Editable().Render())) '普通编辑器改变了混合挂载。'
$text = [Text.Encoding]::UTF8.GetString($mixed)
$tail = $text.Split('--[[WSB1:')[-1]
$code = $tail.Split($marker)[-1].Split('--[[WSC1:')[0]
foreach ($attr in $attrs) {
    $prop = [Workshop.Core.WorldCards]::Native($attr)
    Assert-CardRuntime ($prop -ne 'nil' -and $code.Contains($encode.Invoke($null, @("native=$prop")))) "缺失重复属性 $prop"
}
Assert-CardRuntime ($text.Contains('--[[WSR7]]') -and $text.Contains($marker) -and
    $text.IndexOf($marker) -eq $text.LastIndexOf($marker) -and
    [regex]::Matches($tail, '\(\["jesii,sv"\]=').Count -eq 5) '旧逻辑丢失、新逻辑重复或未复用五级链。'
foreach ($token in $marker, '--[[WSB1:', '--[[WSC1:') {
    $offset = $text.LastIndexOf($token, [StringComparison]::Ordinal)
    Assert-CardRuntime ($offset -gt 0) "缺少标记 $token"
    $bad = [Text.Encoding]::UTF8.GetBytes($text.Insert($offset + $token.Length, 'X'))
    Assert-CardRejected { Open-SkillTable $bad } "未拒绝篡改的 $token"
}
$bound = Open-SkillTable $table.Change(501, $null)
Assert-CardRuntime ($bound.Bindings[1].ToJson() -ceq $work.ToJson() -and
    [Linq.Enumerable]::SequenceEqual[byte]($mixed, $bound.Change(501, $work))) '全局技能卸载、重新挂载影响角色绑定。'
$bindings.Clear()
Assert-CardRuntime ([Linq.Enumerable]::SequenceEqual[byte]($globalBytes, $table.Bind($bindings)) -and
    [Linq.Enumerable]::SequenceEqual[byte]($existing, $bound.Bind($bindings))) '解绑影响全局挂载或旧技能。'
Write-Host "$($rows.Count) 张组合卡、五级链、新旧技能共存、绑定与篡改检查通过。未写入游戏，未验证实机结算。"
Assert-CardRuntime ($mismatched.Count -eq 0) "独立示例 $($mismatched -join '、') 无法装备或读回不一致。"
Write-Host '49 类独立示例均可装备，卡片读回一致。'
