#Requires -Version 7.6
# 在未修改的受支持版本上执行，只读原件，所有更改和再次解析都在内存中进行。
param([string]$GameDirectory)
$ErrorActionPreference = 'Stop'
$lib = Join-Path $PSScriptRoot '../src/Workshop.Infrastructure/bin/Release/net10.0'
Add-Type -Path "$lib/Workshop.Core.dll"
Add-Type -Path "$lib/Workshop.Infrastructure.dll"
if (!$GameDirectory) { $GameDirectory = [Workshop.Infrastructure.GameLocation]::Discover() }

function Check($valid, $message) {
    if (!$valid) { throw $message }
}
function OpenTable($name, $count) {
    $session = [Workshop.Infrastructure.EditSession]::new($GameDirectory, $name)
    Check (!$session.ParseError) $session.ParseError
    Check ($session.Table.Entries.Count -eq $count) "$name 条目数不匹配"
    return $session
}

$s = OpenTable pet 160
$fields = $s.Table.Entries[0].Fields
$fields[0].Value = $s.Table.Entries[1].Fields[0].Value
$fields[2].Value = '100'
$fields[-1].Value = '1'
Check ($s.Preview($null).Summary.Contains('3 项字段变化')) '天赋、生命值或升阶消耗变化缺失'

$s = OpenTable camp 160
$field = $s.Table.Entries[0].Fields | Select-Object -First 1
$field.Value = ($field.Options | Where-Object { $_ -ne $field.Original })[0]
Check ($s.Preview($null).Summary.Contains('1 项字段变化')) '重分阵营失败'

$s = OpenTable item 7497
foreach ($label in '单件金币', '单件钻石') {
    $price = $s.Table.Entries | ForEach-Object Fields | Where-Object Label -eq $label | Select-Object -First 1
    $price.Value = '123'
}
Check ($s.Preview($null).Summary.Contains('2 项字段变化')) '物品售价改动缺失'

$s = OpenTable property 3664
$hive = $s.Table.Entries | Where-Object Title -like '蜂巢*7288'
($hive.Fields | Where-Object Label -eq '直接伤害').Value = '3'
Check ($s.Preview($null).Summary.Contains('10  →  3')) '使用道具的伤害预览失败'

$s = OpenTable equip 2964
$badge = $s.Table.Entries | Where-Object Title -like '冒险者之证Ⅰ*2101'
($badge.Fields | Where-Object Label -eq '魔法上限加值').Value = '32'
Check ($s.Preview($null).Summary.Contains('10  →  32')) '装备加成预览失败'

$s = OpenTable pet_certificate 25
$cert = $s.Table.Entries | Where-Object { $_.Matches('2101') }
($cert.Fields | Where-Object Label -eq '魔法上限').Value = '42'
Check ($s.Preview($null).Summary.Contains('10  →  42')) '证书加成预览失败'

$s = OpenTable pet_food 39
$food = $s.Table.Entries | Where-Object Title -like '洞穴人姜饼*1202'
$food.Fields[0].Value = '攻击'
$food.Fields[1].Value = '3'
Check ($s.Preview($null).Summary.Contains('2 项字段变化')) '喂食效果编辑失败'

$s = OpenTable monster 3789
Check (@($s.Table.Entries | Where-Object IsBoss).Count -eq 275) '首领分类错误'
$boss = $s.Table.Entries | Where-Object { $_.Matches('冒险者之森') -and $_.Title -like '* 8001 *' }
$boss.Fields[0].Value = '76'
Check ($s.Preview($null).Summary.Contains('150  →  76')) '地图首领编辑失败'
$boss.Fields[0].Value = '0'
Check (!$boss.Fields[0].IsValid) '允许了生命值为零的首领'
$boss.Fields[0].Value = $boss.Fields[0].Original
$boar = $s.Table.Entries | Where-Object Title -like '野猪  ·  1  ·*'
Check (!$boar.IsBoss -and $boar.Matches('冒险者之森')) '地图怪物关联错误'
($boar.Fields | Where-Object Label -eq '基础攻击').Value = '1.35'
($boar.Fields | Where-Object Label -eq '成长规则').Value = '特殊成长'
($boar.Fields | Where-Object Label -eq '技能 1').Value = '无'
($boar.Fields | Where-Object Label -eq '道具掉落 · 道具').Value = '蜂巢 · 7288'
($boar.Fields | Where-Object Label -eq '道具掉落 · 数量').Value = '2'
Check ($s.Preview($null).Summary.Contains('5 项字段变化')) '怪物跨分组编辑失败'
$count = $boar.Fields | Where-Object Label -eq '道具掉落 · 数量'
$count.Value = '6'
Check (!$count.IsValid) '怪物道具掉落数量越界'
$count.Value = '2'
$first = $boar.Fields | Where-Object Label -eq '技能 1'
$extra = $boar.Fields | Where-Object Label -eq '新增技能'
$first.Value = $first.Original
$extra.Value = $first.Value
$rejected = $false
try { $null = $s.Table.Render() }
catch [IO.InvalidDataException] { $rejected = $true }
Check $rejected '同一怪物重复技能被接受'
$extra.Value = '满血复活一次【怪】 · 15408'
Check ($s.Preview($null).Summary.Contains($extra.Value)) '怪物新增技能预览失败'

$s = OpenTable skill 7080
$king = $s.Table.Entries | Where-Object Title -like '国王天赋*' | Select-Object -First 1
$king.Fields[0].Value = $king.Fields[0].Options | Where-Object { $_ -like '*6 阶*' }
$king.Fields[1].Value = '10'
Check ($s.Table.CopyToOtherLevels($king) -eq 5) '天赋等级链不完整'
$traveler = $s.Table.Entries | Where-Object Title -like '冒险者天赋*' | Select-Object -First 1
$traveler.Fields[0].Value = $traveler.Fields[0].Options | Where-Object { $_ -like '*原码 456' }
$traveler.Fields[1].Value = '7'
Check ($s.Preview($null).Summary.Contains('14 项字段变化')) '数量、阶位或新增效果预览不完整'
$bytes = $s.Table.Render()
$text = [Text.Encoding]::UTF8.GetString($bytes)
Check ($text.Contains("cbdc:51`n7`n93`n-9{")) '数字映射方向错误'
Check ($text.Contains("cbdc:456`n9`n1`n-9{")) '新增效果错误'
$again = [Workshop.Infrastructure.GameTables]::Open($GameDirectory, 'skill', $bytes)
$vine = $again.Entries | Where-Object Title -like '*  ·  11248  ·  *'
$vine.Fields[0].Value = '29'
$next = $again.Entries | Where-Object Title -like '冒险者天赋*' | Select-Object -First 1
$next.Fields[-2].Value = $next.Fields[-2].Options | Where-Object { $_ -like '*原码 9067' }
$next.Fields[-1].Value = '5'
$second = $again.Render()
Check ([Text.Encoding]::UTF8.GetString($second).Contains("cbdc:9067`n9`n0`n-9{")) '套装减件参考写法不一致'
$reopened = [Workshop.Infrastructure.GameTables]::Open($GameDirectory, 'skill', $second)
Check (($reopened.Entries | Where-Object Title -like '*  ·  11248  ·  *').Fields[0].Value -eq '29') '道具层数复读失败'
$hero = $again.Entries | Where-Object Title -like '英雄王天赋*' | Select-Object -First 1
$hero.Fields[1].Value = '10'
Check (!$hero.Fields[1].IsValid) '套装天赋等级越界'
$bytes[0] = 0
$rejected = $false
try { $null = [Workshop.Infrastructure.GameTables]::Open($GameDirectory, 'skill', $bytes) }
catch [IO.InvalidDataException] { $rejected = $true }
Check $rejected '损坏的配置被接受'
'配置往返、预览、等级链、原码和越界检查通过。未写入游戏文件。'
