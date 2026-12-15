#Requires -Version 7.6
# 只将预览字节写到隔离目录，不调用 Apply，不读取玩家存档。
param([string]$GameDirectory, [string]$MobileDirectory)
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$dir = Join-Path $repo 'src/Workshop.Infrastructure/bin/Release/net10.0'
Add-Type -Path "$dir/Workshop.Core.dll"
Add-Type -Path "$dir/Workshop.Infrastructure.dll"
if (!$GameDirectory) {
    $GameDirectory = (Get-Content -Raw -LiteralPath "$repo/config/config.local.json" | ConvertFrom-Json).gameDirectory
}
if (!$MobileDirectory) { $MobileDirectory = "$repo/手游/project/lua/src/game" }
$type = [Workshop.Infrastructure.DlcMapSession]
$assembly = $type.Assembly
$static = [Reflection.BindingFlags]'NonPublic,Static'
function Assert-Map($ok, $message) { if (!$ok) { throw $message } }
function Assert-InvalidMap([scriptblock]$test) {
    try { $null = & $test }
    catch {
        if ($_.Exception.GetBaseException() -is [IO.InvalidDataException]) { return }
        throw
    }
    throw '未能拒绝无效的地图或字段'
}
function Get-MapBytes($preview) {
    return ,$preview.GetType().GetProperty('Updated', [Reflection.BindingFlags]'NonPublic,Instance').GetValue($preview)
}
$outDir = [IO.Directory]::CreateDirectory("$repo/out").FullName
Assert-Map (!(Get-Item -LiteralPath $outDir).LinkType) '临时目录不得使用链接。'
$scratch = [IO.Directory]::CreateDirectory("$outDir/check-maps-$([guid]::NewGuid().ToString('N'))")
try {
    $apps = "$($scratch.FullName)/steamapps"
    $game = "$apps/common/slime"
    $null = [IO.Directory]::CreateDirectory($game)
    [IO.File]::WriteAllText("$game/slime.exe", '')
    [IO.File]::WriteAllText("$apps/appmanifest_3112010.acf", @'
"AppState"
{
    "appid" "3112010"
    "buildid" "25202915"
    "installdir" "slime"
    "StateFlags" "4"
}
'@)
    $files = $type.GetField('Dependencies', $static).GetValue($null).Item1 | ForEach-Object { "game/$_.luac" }
    foreach ($name in 'skill','item','property','equip','monster','monster_init','dungeon','pet','prop') {
        $files += "game/csv/$name.luac"
    }
    $files += 'game/loc/csv_loc_zh.luac','game/loc/monster_loc_zh.luac','game/loc/skill_loc_zh.luac','game/loc/localization.luac','game/ui/form/hero/UIHeroAttrib.luac'
    $stack = $assembly.GetType('Workshop.Infrastructure.StackRuntime')
    foreach ($group in 'Modules','BookModules','SlashModules','ActionModules') {
        $files += $stack.GetField($group, $static).GetValue($null).Item1 | ForEach-Object { "../$_" }
    }
    foreach ($name in 'EquipmentGrowthRuntime','RoleBattleItemsRuntime') {
        $files += $assembly.GetType("Workshop.Infrastructure.$name").GetField('Modules', $static).GetValue($null).Item1
    }
    $files += $assembly.GetType('Workshop.Infrastructure.EquipmentGrowthRuntime').GetField('ItemModule', $static).GetValue($null).Item1
    foreach ($file in ($files | Sort-Object -Unique)) {
        $null = [IO.Directory]::CreateDirectory((Split-Path -Parent "$game/src/$file"))
        [IO.File]::WriteAllBytes("$game/src/$file", [IO.File]::ReadAllBytes("$GameDirectory/src/$file"))
    }
    $path = "$game/src/game/csv/dungeon.luac"
    $raw = [IO.File]::ReadAllBytes($path)
    $null = $type::Open($game,$MobileDirectory)
    [Array]::Resize[byte]([ref]$raw,386955)
    [IO.File]::WriteAllBytes($path,$raw)
    $s = $type::Open($game,$MobileDirectory)
    Assert-Map ($s.Maps.Count -eq 9 -and !($s.Maps | Where-Object { !$_.Selectable })) '九图数据缺失或版本错误'
    Assert-InvalidMap { $type::PreviewReset($game) }
    $package = "$($scratch.FullName)/地图.dlc"
    [IO.File]::WriteAllBytes($package, $type::CreatePackage($game,$MobileDirectory))
    $s = $type::Open($game,$package)
    Assert-Map (@($s.Maps | Where-Object Selectable).Count -eq 9) '自用地图包无法复读'
    Assert-InvalidMap { $s.Preview([int[]]@(1003,1003)) }
    Assert-InvalidMap { $s.Preview([int[]]@(1003,1005)) }
    $first = $s.Preview([int[]]@(1003,1025))
    Assert-Map ($first.Summary.Contains('通关第 100 层') -and $first.Summary.Contains('Boss')) '预览未标明适配'
    [IO.File]::WriteAllBytes($path,(Get-MapBytes $first))
    $edit = [Workshop.Infrastructure.EditSession]::new($game,'dungeon')
    Assert-Map (!$edit.ParseError) $edit.ParseError
    $e = $edit.Table.Entries
    $e[0].Fields[0].Value = '621'
    Assert-InvalidMap { $edit.Preview($null) }
    $e[0].Fields[0].Value = '450'
    $e[0].Fields[4].Value = '35'
    $e[0].Fields[5].Value = '77'
    $goal = $e | Where-Object { $_.Section -eq 'Dp' -and $_.Fields[0].Value -eq '通关指定层' } | Select-Object -First 1
    $goal.Fields[2].Value = '8'
    $boss = $e | Where-Object IsBoss | Select-Object -First 1
    $boss.Fields[0].Value = '8888'
    $unit = $e | Where-Object { $_.Section -eq 'Enemy' -and !$_.IsBoss } | Select-Object -First 1
    $unit.Fields[1].Value = '15.25'
    $preview = $edit.Preview($null)
    foreach ($value in '450','35','8888','15.25','累计次数') {
        Assert-Map ($preview.Summary.Contains($value)) "预览缺少 $value"
    }
    [IO.File]::WriteAllBytes($path,$edit.Table.Render())
    [IO.File]::WriteAllText($package,'bad')
    $partial = $type::Open($game,$package)
    Assert-Map ($partial.Imported.Count -eq 2 -and @($partial.Maps | Where-Object Selectable).Count -eq 3) '损坏数据包干扰已导入图或端游四图'
    $s = $type::Open($game,$MobileDirectory)
    Assert-InvalidMap { $s.Preview([int[]]@(1003)) }
    $all = Get-MapBytes ($s.Preview([int[]]@($s.Maps | Where-Object Selectable | ForEach-Object Id)))
    [IO.File]::WriteAllBytes($path,$all)
    $edit = [Workshop.Infrastructure.EditSession]::new($game,'dungeon')
    Assert-Map (!$edit.ParseError) $edit.ParseError
    $entries = $edit.Table.Entries
    Assert-Map ($entries[0].Fields[0].Original -eq '450' -and $entries[0].Fields[4].Original -eq '35' -and
        $entries[0].Fields[5].Original -eq '77') '追加后丢失主图配置'
    foreach ($row in $boss,$unit,$goal) {
        $after = $entries | Where-Object Title -eq $row.Title
        Assert-Map (($after.Fields.Original -join '|') -ceq ($row.Fields.Value -join '|')) '追加后丢失已编辑数据'
    }
    Assert-Map (@($entries | Where-Object Section -eq Dp).Count -eq 347) 'DP 条数错误'
    Assert-Map (@($entries | Where-Object Section -eq Enemy).Count -eq 138) '新增怪物与首领条数错误'
    $native = [Workshop.Infrastructure.EditSession]::new($game,'monster')
    Assert-Map (!$native.ParseError) $native.ParseError
    foreach ($pair in @(@(1003,27),@(1004,21),@(1008,21),@(1011,185))) {
        $linked = @($native.Table.Entries | Where-Object { $_.MapIds -contains $pair[0] })
        Assert-Map ($linked.Count -eq $pair[1]) "怪物引用数错误 $($pair[0])"
    }
    $eden = $linked | Where-Object IsBoss | Select-Object -First 1
    $eden.Fields[0].Value = '5678'
    Assert-Map ($native.Preview($null).Summary.Contains('5678')) '伊甸主题首领无法编辑'
    $all[-3] = $all[-3] -bxor 1
    [IO.File]::WriteAllBytes($path,$all)
    Assert-InvalidMap { $type::Open($game,$MobileDirectory) }
    $reset = Get-MapBytes ($type::PreviewReset($game))
    Assert-Map ([Linq.Enumerable]::SequenceEqual[byte]($reset,$raw)) '损坏挂载无法恢复原表'
    [IO.File]::WriteAllBytes($path,$raw)
    [IO.File]::WriteAllText("$game/src/game/csv/dungeon_boss.luac",'bad')
    Assert-InvalidMap { $type::Open($game,$MobileDirectory) }
    '地图 DLC 隔离检查通过，9 张主图、347 项 DP、138 个新增敌人、254 个原生引用，含重复编辑、追加、非法字段和篡改拒绝。'
}
finally {
    $folder = Get-Item -LiteralPath $scratch.FullName -Force
    if ($folder.Parent.FullName -eq $outDir -and $folder.Name -match '^check-maps-[0-9a-f]{32}$' -and
        !$folder.LinkType -and !(Get-ChildItem -LiteralPath $folder.FullName -Recurse -Force -Attributes ReparsePoint)) {
        Remove-Item -LiteralPath $folder.FullName -Recurse -Force
    }
}
