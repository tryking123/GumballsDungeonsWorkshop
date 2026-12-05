#Requires -Version 7.6
# 只读已验证的本地配置。所有编辑、篡改和卸载检查均在内存中进行。
param([string]$GameDirectory)
$ErrorActionPreference = 'Stop'
$lib = Join-Path $PSScriptRoot '../src/Workshop.Infrastructure/bin/Release/net10.0'
Add-Type -Path "$lib/Workshop.Core.dll"
Add-Type -Path "$lib/Workshop.Infrastructure.dll"
$type = [Workshop.Infrastructure.GameTables].Assembly.GetType('Workshop.Infrastructure.CreationTable', $true)
$ctor = $type.GetConstructor([type[]]@([string], [string], [byte[]]))

function Check($valid, $message) {
    if (!$valid) { throw $message }
}
function Reject([scriptblock]$action, $message) {
    try { $null = & $action }
    catch {
        # 只接受数据校验错误，避免把反射失败或空引用误判为拦截成功。
        for ($ex = $_.Exception; $ex; $ex = $ex.InnerException) {
            if ($ex -is [IO.InvalidDataException]) { return }
        }
        throw
    }
    throw $message
}
function OpenTable([string]$key, [byte[]]$bytes) {
    $ctor.Invoke([object[]]@($GameDirectory, $key, $bytes))
}
function ReadWork($draft) {
    [Workshop.Core.Creation]::FromJson(($draft | ConvertTo-Json -Depth 6))
}
function OrdinaryField($key, $table) {
    switch ($key) {
        skill {
            $row = $table.Entries | Where-Object Title -like '*  ·  2281  ·  *'
            $row.Fields | Where-Object NumericSlot -eq 1
        }
        item { $table.Entries | ForEach-Object Fields | Where-Object Label -eq '单件金币' | Select-Object -First 1 }
        property {
            $row = $table.Entries | Where-Object Title -like '蜂巢*7288'
            $row.Fields | Where-Object Label -eq '直接伤害'
        }
    }
}

$create = [Workshop.Core.Creation].GetMethod('New')
$skill = $create.Invoke($null, @([Workshop.Core.CreationKind]::Skill)).ToJson() | ConvertFrom-Json
$skill.name = '试作技能'
$skill.effects += @{ code = 'carry'; amount = 2; growth = 1; itemId = 7258 }
$skill.description = '第{等级}级 {1} {效果2}'
$skill.notice = '试作提示 {2}'
$item = $create.Invoke($null, @([Workshop.Core.CreationKind]::Item)).ToJson() | ConvertFrom-Json
$item.name = '试作道具'
$item.effects += @{ code = 'points'; amount = 47; growth = 0 }
$item.description = '恢复{1}点生命'
$item.notice = '试作提示 {2}'
$item.showEffects = $item.highlight = $false
$works = @{ skill = ReadWork $skill; item = ReadWork $item }
$works.property = $works.item
Check ($works.skill.Display(5).Contains('第5级 [blue]5[-]') -and $works.skill.NoticeAt(5) -eq '试作提示 6') '等级、成长、高亮或提示展开错误'
Check ($works.item.Display(1) -eq '恢复20点生命' -and $works.item.NoticeAt(1) -eq '试作提示 47') '道具文案或展示开关错误'
foreach ($work in $works.skill, $works.item) {
    $json = $work.ToJson()
    Check ([Workshop.Core.Creation]::FromJson($json).ToJson() -ceq $json) '作品 JSON 往返不一致'
}
foreach ($mutate in @(
    { $draft.version++ }, { $draft.name = '双"引号' }, { $draft.description = '{3}' },
    { $draft.effects[0].amount = 0 }, { $draft.effects[1].amount = 99 },
    { $draft.effects[1].itemId = 0 }, { $draft.effects += $draft.effects[0] },
    { $draft.effects[0].code = 'unknown' }, { $draft.effects[0] = $null },
    { $draft | Add-Member NoteProperty script 'unsupported' }
)) {
    $draft = $works.skill.ToJson() | ConvertFrom-Json
    & $mutate
    Reject { ReadWork $draft } "未拒绝非法作品 $mutate"
}
$item.effects[0].growth = 1
Reject { ReadWork $item } '允许道具成长'

if (!$GameDirectory) { $GameDirectory = [Workshop.Infrastructure.GameLocation]::Discover() }
foreach ($key in 'item', 'property', 'skill') {
    $source = [IO.File]::ReadAllBytes((Join-Path $GameDirectory "src/game/csv/$key.luac"))
    $table = OpenTable $key $source
    Check ([Linq.Enumerable]::SequenceEqual[byte]($source, $table.Editable().Render())) "$key 已安装配置复读失败"
    $source = $table.Source
    $table = OpenTable $key $source
    Check ($table.Carriers.Count -ge 2) "$key 缺少可用编号"
    $id, $other = $table.Carriers.Keys | Select-Object -First 2
    $work = $works[$key]
    $draft = $work.ToJson() | ConvertFrom-Json
    $draft.needsSpecialUi = $true
    $pending = ReadWork $draft
    Reject { $table.Change($id, $pending) } "$key 允许挂载缺少特殊界面的作品"
    Reject { $table.Change(-1, $work) } "$key 允许未知目标"

    $table = OpenTable $key ($table.Change($id, $work))
    $table = OpenTable $key ($table.Change($other, $work))
    $draft.needsSpecialUi = $false
    $draft.effects[0].amount++
    $draft.name += '改'
    $edited = ReadWork $draft
    $bytes = $table.Change($id, $edited)
    $table = OpenTable $key $bytes
    Check ($table.Mounted.Count -eq 2 -and $table.Mounted[$id].ToJson() -ceq $edited.ToJson() -and
        $table.Mounted[$other].ToJson() -ceq $work.ToJson()) "$key 二次编辑影响了其他作品"

    # 修改实际供游戏读取的文案，保持末尾作品记录完整。
    $text = [Text.Encoding]::UTF8.GetString($bytes)
    Check ($text.Contains('试作')) "$key 未写入作品文案"
    $tampered = [Text.Encoding]::UTF8.GetBytes($text.Replace('试作', '篡改'))
    Reject { OpenTable $key $tampered } "$key 未拒绝配置与作品不符"
    $bytes[-1] = 32
    Reject { OpenTable $key $bytes } "$key 未拒绝损坏的作品记录"

    $ordinary = $table.Editable()
    foreach ($index in $table.Carriers[$id].Rows) {
        Check ($ordinary.Entries[$index - 1].Fields.Count -eq 0) "$key 允许普通编辑器修改已挂载的行"
    }
    $field = OrdinaryField $key $ordinary
    $field.Value = '123'
    Check ($field.IsValid -and $field.Changed) "$key 普通行改动无效"
    $again = OpenTable $key ($ordinary.Render())
    Check ((OrdinaryField $key ($again.Editable())).Value -eq '123' -and
        $again.Mounted[$id].ToJson() -ceq $edited.ToJson() -and
        $again.Mounted[$other].ToJson() -ceq $work.ToJson()) "$key 普通行编辑或作品保留失败"

    # 从二次编辑后的快照卸载，无须提交普通编辑器的草稿。
    $table = OpenTable $key ($table.Change($other, $null))
    Check ($table.Mounted.Count -eq 1 -and $table.Mounted.ContainsKey($id)) "$key 卸载影响其他作品"
    Check ([Linq.Enumerable]::SequenceEqual[byte]($source, $table.Change($id, $null))) "$key 全部卸载后与原始字节不一致"
    Write-Host "$key 通过挂载、修改、篡改拦截和卸载检查"
}
Write-Host '作品回归检查通过。未写入游戏文件，游戏内显示和结算需另行验收。'
