#Requires -Version 7.6
# 只读游戏配置，挂载、升级和卸载都在内存中完成。可选 Lua 5.1 运行加载顺序回归。
param([string]$GameDirectory, [string]$Lua)
$ErrorActionPreference = 'Stop'
$lib = Join-Path $PSScriptRoot '../src/Workshop.Infrastructure/bin/Release/net10.0'
Add-Type -Path "$lib/Workshop.Core.dll"
Add-Type -Path "$lib/Workshop.Infrastructure.dll"
$assembly = [Workshop.Infrastructure.GameTables].Assembly
$ctor = $assembly.GetType('Workshop.Infrastructure.CreationTable', $true).GetConstructors()[0]

function Check($valid, $message) {
    if (!$valid) { throw $message }
}
function Reject([scriptblock]$action, $message) {
    try { $null = & $action }
    catch {
        for ($ex = $_.Exception; $ex; $ex = $ex.InnerException) {
            if ($ex -is [IO.InvalidDataException]) { return }
        }
        throw
    }
    throw $message
}
function OpenSkill([byte[]]$bytes) {
    $ctor.Invoke([object[]]@($GameDirectory, 'skill', $bytes))
}
function ReadWork($draft) {
    [Workshop.Core.Creation]::FromJson(($draft | ConvertTo-Json -Depth 6))
}

$sword = [Workshop.Core.Creation]::NewStackSkill()
$passive = [Workshop.Core.Creation]::NewPassive()
$active = [Workshop.Core.Creation]::NewActive()
foreach ($work in $sword, $passive, $active) {
    $json = $work.ToJson()
    Check ($work.Version -eq 2 -and [Workshop.Core.Creation]::FromJson($json).ToJson() -ceq $json) '草稿往返失败'
}
$s = $sword.Stack
Check ($s.Stacks(0,0,0) -eq 0 -and $s.Stacks(9,1,1) -eq 6 -and $s.Stacks(10,1,1) -eq 9 -and
    $s.AttackAt(9) -eq 90 -and $s.Critical -and $s.CritAt(9) -eq 118) '剑心犹在计层或倍率错误'
Check (!$passive.Stack.Critical -and $active.Stack.Stacks(100,100,100) -eq 30) '暴击开关或能量上限错误'

$rgba = [byte[]]::new(64 * 64 * 4)
$none = $sword.ToJson() | ConvertFrom-Json
$none.stack.attack = $none.stack.critGain = 0
Reject { ReadWork $none } '允许完全无效的被动'
foreach ($mutate in @(
    { $draft.stack = @{} },
    { $draft.version = 1 }, { $draft.stack.initial = -1 }, { $draft.stack.cap = 5 },
    { $draft.stack.critical = $true }, { $draft.stack.active.cost = 31 },
    { $draft.stack.active.stateId = 9 }, { $draft.stack.active.turns = 0 },
    { $draft.stack.icon = [Convert]::ToBase64String($rgba) }, { $draft.stack.icon = 'bad' },
    { $draft.stack.cast = @{ pattern='script'; r=0; g=0; b=0; count=1; duration=300 } }
)) {
    $draft = $active.ToJson() | ConvertFrom-Json
    & $mutate
    Reject { ReadWork $draft } "未拒绝非法配置 $mutate"
}
$rgba[3] = 255
$icon = [Convert]::ToBase64String($rgba)
$draft = $sword.ToJson() | ConvertFrom-Json
$draft.stack.icon = $icon
$draft.stack.hit = @{ pattern='slash'; r=255; g=180; b=0; count=3; duration=450 }
$ready = ReadWork $draft
$draft = $active.ToJson() | ConvertFrom-Json
$draft.stack.icon = $icon
$draft.stack.cast = @{ pattern='ring'; r=50; g=255; b=20; count=2; duration=360 }
$draft.description = '{状态}持续{回合}轮'
$caster = ReadWork $draft
Check ($caster.Display(5).Contains('[blue]剑意[-]持续[blue]5[-]轮')) '状态参数展开错误'

$design = [Workshop.Core.SkillDesign]
$examples = [regex]::Matches($design::Instructions, '(?s)```json\s*(.*?)\s*```')
Check ($examples.Count -gt 0) '缺少设计示例'
foreach ($example in $examples) {
    $reply = $design::Read($example.Groups[1].Value, $ready)
    Check ($reply.Draft.Stack.Icon -ceq $icon) '设计示例不可用或丢失本地图标'
}
Check (!$design::Request('调整攻击', $ready).Contains($icon)) '发送内容包含本地图标'
Reject { $design::Read('{"message":"测试","draft":null,"file":"x"}', $null) } '接受了额外字段'
Reject { $design::Read('{"message":"测试","draft":' + $ready.ToJson() + '}', $null) } '接受了远端图标'

if (!$GameDirectory) { $GameDirectory = [Workshop.Infrastructure.GameLocation]::Discover() }
$source = [IO.File]::ReadAllBytes((Join-Path $GameDirectory 'src/game/csv/skill.luac'))
$table = OpenSkill $source
Check ([Linq.Enumerable]::SequenceEqual[byte]($source, $table.Editable().Render())) '已安装配置复读失败'
$source = $table.Source
$table = OpenSkill $source
Reject { $table.Change(501, $sword) } '允许挂载缺少图标的技能'
$ordinary = [Workshop.Core.Creation].GetMethod('New').Invoke($null, @([Workshop.Core.CreationKind]::Skill))
$table = OpenSkill ($table.Change(521, $ordinary))
$table = OpenSkill ($table.Change(501, $ready))
$table = OpenSkill ($table.Change(511, $caster))
$draft = $ready.ToJson() | ConvertFrom-Json
$draft.stack.attack = 31
$updated = ReadWork $draft
$bytes = $table.Change(501, $updated)
$table = OpenSkill $bytes
Check ($table.Mounted.Count -eq 3 -and $table.Mounted[501].ToJson() -ceq $updated.ToJson() -and
    $table.Mounted[511].ToJson() -ceq $caster.ToJson() -and
    $table.Mounted[521].ToJson() -ceq $ordinary.ToJson()) '混合挂载或二次编辑丢失内容'
Check ([Linq.Enumerable]::SequenceEqual[byte]($bytes, $table.Editable().Render())) '普通编辑器未保留挂载逻辑'
$text = [Text.Encoding]::UTF8.GetString($bytes)
$marker = '--[[WSR7]]'
$offset = $text.IndexOf($marker)
Check ($offset -gt 0 -and $offset -eq $text.LastIndexOf($marker)) '未挂载内置逻辑或挂载多次'
$encode = $assembly.GetType('Workshop.Infrastructure.SkillTextCodec').GetMethod('Encode')
$encoded = $encode.Invoke($null, @([Convert]::ToHexString($rgba)))
Check ($text.Substring($offset).Contains($encoded)) '游戏规则未嵌入图标'
$tampered = [Text.Encoding]::UTF8.GetBytes($text.Insert($offset + $marker.Length, 'x'))
Reject { OpenSkill $tampered } '未拒绝篡改内置逻辑'
$table = OpenSkill ($table.Change(511, $null))
$bytes = $table.Change(501, $null)
Check (![Text.Encoding]::UTF8.GetString($bytes).Contains($marker)) '卸载后仍保留规则'
$table = OpenSkill $bytes
Check ([Linq.Enumerable]::SequenceEqual[byte]($source, $table.Change(521, $null))) '完全卸载后字节不一致'

# 同一份被动附带连斩，不另占技能编号。两个图标都不得发送给 AI。
$linked = [Workshop.Core.Creation]::NewLinkedSkill()
$slash = $linked.Stack.Slash
Check ($s.CritChance -eq 35 -and $linked.Stack.CritChance -eq 35 -and $slash.LifeSteal -eq 40) '剑心暴击率或吸血率错误'
Check ($slash.Hits -eq 12 -and $slash.Cost -eq 0 -and $slash.DamageAt(110,30,9) -eq 165) '连斩默认规则错误'
foreach ($mutate in @(
    { $draft.version = 2 }, { $draft.stack.slash.hits = 0 }, { $draft.stack.slash.cost = 101 },
    { $draft.stack.slash.basePercent = 0 }, { $draft.stack.slash.perStack = -1 },
    { $draft.stack.critChance = -1 }, { $draft.stack.critChance = 101 },
    { $draft.stack.slash.lifeSteal = -1 }, { $draft.stack.slash.lifeSteal = 101 },
    { $draft.stack.slash.name = 'bad"name' }, { $draft.stack.slash.icon = 'bad' },
    { $draft.stack.active = ($active.ToJson() | ConvertFrom-Json).stack.active }
)) {
    $draft = $linked.ToJson() | ConvertFrom-Json
    & $mutate
    Reject { ReadWork $draft } "未拒绝非法连斩规则 $mutate"
}
$linked.Stack.Icon = $icon
Reject { $table.Change(501, $linked) } '缺连斩图标仍能挂载'
$rgba[1] = 255
$slash.Icon = [Convert]::ToBase64String($rgba)
$request = [Workshop.Core.SkillDesign]::Request('修改连斩次数', $linked)
Check ($request.Length -lt 4096 -and !$request.Contains($icon) -and !$request.Contains($slash.Icon)) 'AI 对话包含图标'
$reply = '{"message":"完成","draft":' + $linked.WithoutIcon().ToJson() + '}'
$merged = [Workshop.Core.SkillDesign]::Read($reply, $linked).Draft
Check ($merged.ToJson() -ceq $linked.ToJson()) 'AI 草稿未保留两个本地图标'
$v2 = $table.Change(511, $caster)
$v3 = (OpenSkill $v2).Change(501, $linked)
$table = OpenSkill $v3
Check ($table.Mounted[501].ToJson() -ceq $linked.ToJson() -and $table.Mounted[511].ToJson() -ceq $caster.ToJson()) '联动挂载读取错误'
Check ([Linq.Enumerable]::SequenceEqual[byte]($v3, $table.Editable().Render())) '普通编辑器破坏联动'
Check ([Linq.Enumerable]::SequenceEqual[byte]($v2, $table.Change(501, $null))) '卸载连斩影响其他技能'
$text = [Text.Encoding]::UTF8.GetString($v3)
$offset = $text.IndexOf($marker)
Check ($offset -gt 0) '缺少连斩运行逻辑'
Reject { OpenSkill ([Text.Encoding]::UTF8.GetBytes($text.Insert($offset + 10, 'x'))) } '未拒绝修改连斩逻辑'
$linked.Stack.CritChance = $null
$slash.LifeSteal = 0
$withoutRates = $table.Change(501, $linked)
foreach ($version in 2, 3, 4, 5) {
    $current = $version -eq 2 ? $v2 : $withoutRates
    $table = OpenSkill $current
    $type = $table.GetType()
    $rows = $type.GetField('rows', 'NonPublic,Instance').GetValue($table)
    $legacy = $type.GetMethod('Render', [Reflection.BindingFlags]'NonPublic,Instance').Invoke($table, @($rows, $table.Mounted, $version, $null, $null))
    $old = OpenSkill $legacy
    Check ($old.NeedsRuntimeUpgrade -and !$table.NeedsRuntimeUpgrade) '未识别旧版逻辑'
    Check ([Linq.Enumerable]::SequenceEqual[byte]($legacy, $old.Editable().Render())) '普通编辑器改写旧版逻辑'
    Check ([Linq.Enumerable]::SequenceEqual[byte]($current, $old.UpgradeRuntime())) '升级改变了作品或底表'
    $legacy[[Text.Encoding]::UTF8.GetString($legacy).IndexOf('--[[WSR') + 12] = 0
    Reject { OpenSkill $legacy } '未拒绝篡改旧配置'
}
if ($Lua) {
    $file = [IO.Path]::GetTempFileName()
    try {
        $logic = $assembly.GetType('Workshop.Infrastructure.StackSkillLogic').GetMethod('Source')
        [IO.File]::WriteAllText($file, $logic.Invoke($null, @($false, $false, $false, $false)))
        & $Lua "$PSScriptRoot/Check-StackStartup.lua" $file
        Check ($LASTEXITCODE -eq 0) '延迟安装检查失败'
        [IO.File]::WriteAllText($file, $logic.Invoke($null, @($false, $false, $false, $true)))
        & $Lua "$PSScriptRoot/Check-CritChance.lua" $file
        Check ($LASTEXITCODE -eq 0) '普攻暴击率检查失败'
        $merge = $assembly.GetType('Workshop.Infrastructure.StackSkillLogic').GetMethod('SourceMerged')
        [IO.File]::WriteAllText($file, $merge.Invoke($null, @($false)))
        & $Lua "$PSScriptRoot/Check-StackMerge.lua" $file
        Check ($LASTEXITCODE -eq 0) '合并连斩进度检查失败'
        $book = $assembly.GetType('Workshop.Infrastructure.SlashBookUi').GetField('Source')
        [IO.File]::WriteAllText($file, $book.GetRawConstantValue())
        & $Lua "$PSScriptRoot/Check-SlashBook.lua" $file
        Check ($LASTEXITCODE -eq 0) '特殊页检查失败'
        $cast = $assembly.GetType('Workshop.Infrastructure.LinkedSlashLogic').GetMethod('Render')
        [IO.File]::WriteAllText($file, $cast.Invoke($null, @(7)) + "`nreturn installSlash")
        & $Lua "$PSScriptRoot/Check-SlashSettlement.lua" $file
        Check ($LASTEXITCODE -eq 0) '连斩回合收尾检查失败'
    } finally { [IO.File]::Delete($file) }
}
Write-Host '叠层、主动技能、设计响应及混合挂载检查通过。游戏内显示与结算需另行验收。'
