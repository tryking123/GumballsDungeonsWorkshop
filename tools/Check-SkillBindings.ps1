#Requires -Version 7.6
# 只读当前游戏配置。用临时目录模拟个人技能库，不调用默认技能库、写回或存档接口。
param([string]$GameDirectory, [string]$AssemblyDirectory)
$ErrorActionPreference = 'Stop'
if (!$AssemblyDirectory) { $AssemblyDirectory = Join-Path $PSScriptRoot '../src/Workshop.Infrastructure/bin/Release/net10.0' }
Add-Type -Path "$AssemblyDirectory/Workshop.Core.dll"
Add-Type -Path "$AssemblyDirectory/Workshop.Infrastructure.dll"
$lib = [Workshop.Infrastructure.SkillLibrary]
$assembly = $lib.Assembly
$ctor = $assembly.GetType('Workshop.Infrastructure.CreationTable', $true).GetConstructors()[0]
function OpenSkill([byte[]]$bytes) {
    $ctor.Invoke([object[]]@($GameDirectory, 'skill', $bytes))
}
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
function AddedRows([byte[]]$bytes) {
    $text = [Text.Encoding]::UTF8.GetString($bytes)
    $marker = $text.IndexOf('--[[WSB1:', [StringComparison]::Ordinal)
    Check ($marker -gt 0) '未生成绑定记录'
    return [regex]::Matches($text.Substring($marker), '\(\["jesii,sv"\]=').Count
}

$unfinished = [Workshop.Core.Creation]::NewLinkedSkill()
$unfinished.Stack.CritChance = $null
$unfinished.Stack.Slash.LifeSteal = 0
$draft = $unfinished.ToJson() | ConvertFrom-Json
$rgba = [byte[]]::new(16384)
$rgba[8323] = 255
$draft.stack.icon = $draft.stack.slash.icon = [Convert]::ToBase64String($rgba)
$work = [Workshop.Core.Creation]::FromJson(($draft | ConvertTo-Json -Depth 8))
$draft.stack.attack++
$other = [Workshop.Core.Creation]::FromJson(($draft | ConvertTo-Json -Depth 8))
Check (!$lib::CanEquip($unfinished) -and $lib::CanEquip($work) -and $lib::Label($work) -cne $lib::Label($other)) '缺图或同名版本判断错误'

# 只把当前测试创建的目录传给私有接口。添加假的项目标记，禁止向上查找模板。
$test = [IO.Directory]::CreateTempSubdirectory('WorkshopBindings-')
try {
    $folder = "$($test.FullName)/Skills"
    $app = [IO.Directory]::CreateDirectory("$($test.FullName)/bin").FullName
    $templates = [IO.Directory]::CreateDirectory("$($test.FullName)/templates/gumballs").FullName
    [IO.File]::WriteAllText("$($test.FullName)/Workshop.slnx", '')
    $save = $lib.GetMethod('SaveTo', [Reflection.BindingFlags]'NonPublic, Static')
    $load = $lib.GetMethod('LoadFrom', [Reflection.BindingFlags]'NonPublic, Static')
    foreach ($item in $work, $work, $other, $unfinished) {
        Check ($save.Invoke($null, @($folder, $item)) -ceq $lib::Label($item)) '收录标签不一致'
    }
    Check ((Get-ChildItem -LiteralPath $folder -File).Count -eq 3) '保存时未去重或覆盖了同名作品'
    [IO.File]::WriteAllText("$templates/duplicate.json", $work.ToJson())
    [IO.File]::WriteAllText("$templates/broken.json", '!')
    [IO.File]::WriteAllBytes("$templates/large.json", [byte[]]::new([Workshop.Core.Creation]::MaxDraftBytes + 1))
    $parameters = [object[]]@($folder, $app, '')
    $all = $load.Invoke($null, $parameters)
    Check ($all.Count -eq 2 -and $parameters[2].Contains('2 个损坏') -and $parameters[2].Contains('1 个不可装备')) '过滤或提示不符'
    Reject { $save.Invoke($null, @("$folder/../bin", $work)) } '允许越界路径'
}
finally {
    if ($test.Parent.FullName -eq [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetTempPath()) -and
        $test.Name.StartsWith('WorkshopBindings-') -and !(Get-Item -LiteralPath $test.FullName).LinkType -and
        !(Get-ChildItem -LiteralPath $test.FullName -Recurse -Attributes ReparsePoint)) {
        Remove-Item -LiteralPath $test.FullName -Recurse
    }
}

if (!$GameDirectory) { $GameDirectory = [Workshop.Infrastructure.GameLocation]::Discover() }
$original = [IO.File]::ReadAllBytes((Join-Path $GameDirectory 'src/game/csv/skill.luac'))
$source = (OpenSkill $original).Source
$table = OpenSkill $source
$bindings = [Collections.Generic.Dictionary[int,Workshop.Core.Creation]]::new()
$bindings.Add(1, $work)
$bindings.Add(2, $work)
$bindings.Add(3, $other)
$bytes = $table.Bind($bindings)
Check ((AddedRows $bytes) -eq 10) '同一作品应共用五级链'
$bound = OpenSkill $bytes
$changedRates = [Workshop.Core.Creation]::FromJson($work.ToJson())
$changedRates.Stack.CritChance = 35
$changedRates.Stack.Slash.LifeSteal = 40
$rates = [Collections.Generic.Dictionary[int,Workshop.Core.Creation]]::new($bindings)
$rates[1] = $rates[2] = $changedRates
$withRates = $bound.Bind($rates)
function AddedIds([byte[]]$b) {
    $tail = [Text.Encoding]::UTF8.GetString($b).Split('--[[WSB1:')[-1]
    return ([regex]::Matches($tail, '\(\["jesii,sv"\]=(\d+)') | ForEach-Object { $_.Groups[1].Value }) -join ','
}
Check ((AddedIds $bytes) -and (AddedIds $bytes) -ceq (AddedIds $withRates) -and
    (OpenSkill $withRates).Bindings[2].ToJson() -ceq $changedRates.ToJson()) '调概率和吸血率后编号或规则不一致'
Check ([Text.Encoding]::UTF8.GetString($bytes).Contains('--[[WSR6]]')) '角色绑定连斩缺少新版结算'
$flags = [Reflection.BindingFlags]'NonPublic,Instance'
$rows = $bound.GetType().GetField('rows', $flags).GetValue($bound)
foreach ($version in 4, 5) {
    $legacy = $bound.GetType().GetMethod('Render', $flags).Invoke($bound, @($rows, $bound.Mounted, $version, $null, $null))
    $old = OpenSkill $legacy
    Check ($old.NeedsRuntimeUpgrade -and !$bound.NeedsRuntimeUpgrade -and
        [Linq.Enumerable]::SequenceEqual[byte]($legacy, $old.Editable().Render()) -and
        [Linq.Enumerable]::SequenceEqual[byte]($bytes, $old.UpgradeRuntime())) '旧版角色绑定升级损坏'
}
Check ($bound.Bindings.Count -eq 3 -and $bound.Bindings[2].ToJson() -ceq $work.ToJson() -and
    $bound.Bindings[3].ToJson() -ceq $other.ToJson()) '角色绑定往返错误'
$reuse = $bound.Change(511, $work)
Check ((AddedRows $reuse) -eq 5) '未复用已挂载的五级技能'
Check ([Linq.Enumerable]::SequenceEqual[byte]($bytes, (OpenSkill $reuse).Change(511, $null))) '卸载全局技能影响角色绑定'
$passive = [Workshop.Core.Creation]::NewStackSkill()
$passive.Stack.Icon = $work.Stack.Icon
$merged = (OpenSkill $bound.Change(511,$passive)).Merge(511,$changedRates)
$mergedTable = OpenSkill $merged
Check ((AddedRows $merged) -eq 0 -and $mergedTable.Bindings.Count -eq 3 -and
    $mergedTable.Bindings[3].ToJson() -ceq $changedRates.ToJson() -and
    $mergedTable.GetType().GetField('previous',$flags).GetValue($mergedTable)[511].Length -eq 2 -and
    [Linq.Enumerable]::SequenceEqual[byte]($merged, $mergedTable.Editable().Render()) -and
    [Linq.Enumerable]::SequenceEqual[byte]($merged, $mergedTable.Merge(511,$changedRates))) '合并旧挂载、进度编号或二次编辑失败'
$text = [Text.Encoding]::UTF8.GetString($bytes)
$bad = [Text.Encoding]::UTF8.GetBytes($text.Replace('--[[WSB1:', '--[[WSB1:X'))
Reject { OpenSkill $bad } '接受损坏的绑定记录'
$bindings[1] = $unfinished
Reject { $table.Bind($bindings) } '允许装备缺图技能'
$bindings.Clear()
$bindings.Add(391, $work)
Reject { $table.Bind($bindings) } '允许不存在的角色'
$bindings.Clear()
Check ([Linq.Enumerable]::SequenceEqual[byte]($source, $bound.Bind($bindings))) '解绑后未还原底表'

# 从角色选择器生成草稿，再以预览字节重开并改回原技能。其他角色和原始引用不应改变。
$petBytes = [IO.File]::ReadAllBytes((Join-Path $GameDirectory 'src/game/csv/pet.luac'))
$pickerCtor = $assembly.GetType('Workshop.Infrastructure.PetSkillPicker', $true).GetConstructors()[0]
$open = [Workshop.Infrastructure.GameTables].GetMethod('Open', [Reflection.BindingFlags]'NonPublic,Static')
$picker = $pickerCtor.Invoke(@($GameDirectory, $source))
$pet = $open.Invoke($null, @($GameDirectory, 'pet', $petBytes, $picker, $null))
$field = $pet.Entries[1].Fields | Where-Object Label -eq '专属技能'
$originalChoice = $field.Original
$picker.GetType().GetMethod('Add', [Reflection.BindingFlags]'NonPublic,Instance').Invoke($picker, @($work))
$field.Value = $picker.Option($work)
Check ($pet.Changed -and $picker.Custom.Contains($field.Value) -and $field.IsValid) '无法选用自定义技能'
Check ([Linq.Enumerable]::SequenceEqual[byte]($petBytes, $pet.Render())) '绑定覆盖了原有角色引用'
$picker = $pickerCtor.Invoke(@($GameDirectory, $picker.Render()))
$pet = $open.Invoke($null, @($GameDirectory, 'pet', $petBytes, $picker, $null))
$current = $pet.Entries[1].Fields | Where-Object Label -eq '专属技能'
Check ($current.Original -ceq $field.Value -and !$pet.Changed -and $picker.Table.Bindings.Count -eq 1 -and
    $picker.Table.Bindings.ContainsKey(2)) '重开选择器后绑定错误'
$current.Value = $originalChoice
Check ([Linq.Enumerable]::SequenceEqual[byte]($source, $picker.Render())) '选回原技能未完全解绑'
Write-Host '个人技能库、五级链去重、全局挂载复用、非法绑定与还原检查通过。未写入游戏或真实技能库。'
