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

$s = OpenTable item 2180
foreach ($label in '单件金币', '单件钻石') {
    $price = $s.Table.Entries | ForEach-Object Fields | Where-Object Label -eq $label | Select-Object -First 1
    $price.Value = '123'
}
Check ($s.Preview($null).Summary.Contains('2 项字段变化')) '物品售价改动缺失'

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
$next = $again.Entries | Where-Object Title -like '冒险者天赋*' | Select-Object -First 1
$next.Fields[-2].Value = $next.Fields[-2].Options | Where-Object { $_ -like '*原码 9067' }
$next.Fields[-1].Value = '5'
$second = $again.Render()
Check ([Text.Encoding]::UTF8.GetString($second).Contains("cbdc:9067`n9`n0`n-9{")) '套装减件参考写法不一致'
$null = [Workshop.Infrastructure.GameTables]::Open($GameDirectory, 'skill', $second)
$hero = $again.Entries | Where-Object Title -like '英雄王天赋*' | Select-Object -First 1
$hero.Fields[1].Value = '10'
Check (!$hero.Fields[1].IsValid) '套装天赋等级越界'
$bytes[0] = 0
$rejected = $false
try { $null = [Workshop.Infrastructure.GameTables]::Open($GameDirectory, 'skill', $bytes) }
catch [IO.InvalidDataException] { $rejected = $true }
Check $rejected '损坏的配置被接受'
'配置往返、预览、等级链、原码和越界检查通过。未写入游戏文件。'
