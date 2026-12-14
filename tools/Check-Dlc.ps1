#Requires -Version 7.6
# 仅在 out 下的隔离副本复读预览字节。不调用 Apply，不访问存档或备份。
param([string]$GameDirectory, [string]$AssemblyDirectory, [string]$PackagePath)
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
if (!$AssemblyDirectory) { $AssemblyDirectory = Join-Path $repo 'src/Workshop.Infrastructure/bin/Release/net10.0' }
Add-Type -Path "$AssemblyDirectory/Workshop.Core.dll"
Add-Type -Path "$AssemblyDirectory/Workshop.Infrastructure.dll"
if (!$GameDirectory) {
    $config = Join-Path $repo 'config/config.local.json'
    if (Test-Path -LiteralPath $config) {
        $GameDirectory = (Get-Content -Raw -Encoding utf8 -LiteralPath $config | ConvertFrom-Json).gameDirectory
    } else {
        $GameDirectory = [Workshop.Infrastructure.GameLocation]::Discover()
    }
}
if (!$GameDirectory) { throw '请指定 -GameDirectory 或配置本地安装目录。' }
if (!$PackagePath) { $PackagePath = Join-Path $repo '手游/file/世界树.dlc' }
$PackagePath = (Resolve-Path -LiteralPath $PackagePath).Path

function Assert-DlcCheck($valid, $message) {
    if (!$valid) { throw $message }
}
function Assert-DlcRejection([scriptblock]$action, $message, [type]$expected = [IO.InvalidDataException]) {
    try { $null = & $action }
    catch {
        for ($ex = $_.Exception; $ex; $ex = $ex.InnerException) {
            if ($expected.IsInstanceOfType($ex)) { return }
        }
        throw
    }
    throw $message
}
function Read-DlcPreviewBytes($preview) {
    $updated = $preview.GetType().GetProperty('Updated', [Reflection.BindingFlags]'NonPublic,Instance')
    return ,$updated.GetValue($preview)
}

$outDir = [IO.Directory]::CreateDirectory((Join-Path $repo 'out')).FullName
Assert-DlcCheck (!(Get-Item -LiteralPath $outDir).LinkType) '临时目录不得使用链接。'
$scratch = [IO.Directory]::CreateDirectory((Join-Path $outDir "check-dlc-$([guid]::NewGuid().ToString('N'))"))
try {
    $apps = Join-Path $scratch.FullName 'steamapps'
    $game = Join-Path $apps 'common/slime'
    foreach ($folder in 'hero', 'hero_anima', 'skill') {
        $null = [IO.Directory]::CreateDirectory("$game/images/$folder")
    }
    $manifest = "$apps/appmanifest_3112010.acf"
    $validManifest = @'
"AppState"
{
    "appid" "3112010"
    "buildid" "25202915"
    "installdir" "slime"
    "StateFlags" "4"
}
'@
    [IO.File]::WriteAllText($manifest, $validManifest)
    [IO.File]::WriteAllText("$game/slime.exe", '')
    $target = 'src/game/csv/talent_pos.luac'
    foreach ($file in $target, 'src/game/ui/form/talent/UITalentMain.luac', 'src/game/logic/module/TalentM.luac',
            'layout/talent/TalentItem.csb', 'layout/talent/TalentMain.csb', 'fonts/simhei.ttf') {
        $null = [IO.Directory]::CreateDirectory((Split-Path -Parent "$game/$file"))
        [IO.File]::WriteAllBytes("$game/$file", [IO.File]::ReadAllBytes((Join-Path $GameDirectory $file)))
    }

    $type = [Workshop.Infrastructure.DlcSession]
    $table = "$game/$target"
    $original = [IO.File]::ReadAllBytes($table)
    $session = $type::Open($game, $PackagePath)
    if ($session.Imported.Count) {
        # 已挂载版先由正式入口核验，再在副本中只保留构建 25202915 的底表。
        [Array]::Resize[byte]([ref]$original, 15466)
        [IO.File]::WriteAllBytes($table, $original)
        $session = $type::Open($game, $PackagePath)
    }
    $heroes = $session.Heroes
    Assert-DlcRejection { $type::PreviewReset($game) } '不应允许从未导入的原表中删除内容。'
    Assert-DlcCheck ($heroes.Count -eq 264 -and ($heroes.Id | Sort-Object -Unique).Count -eq 264 -and
        $session.Imported.Count -eq 0) '候选角色数、编号或初始状态不正确。'
    $camps = @{ '奥鲁维之刃' = 65; '卡纳斯的启示' = 65; '游荡者之歌' = 69; '深渊的咆哮' = 65 }
    foreach ($camp in $camps.Keys) {
        Assert-DlcCheck (@($heroes | Where-Object Camp -eq $camp).Count -eq $camps[$camp]) "$camp 的人数不符。"
    }
    foreach ($hero in $heroes) {
        Assert-DlcCheck ($hero.TalentText -and $hero.SpecialText -and $hero.Matches($hero.Name) -and
            $hero.Matches($hero.Talent) -and $hero.Matches($hero.Special)) "角色 $($hero.Id) 的技能或查询异常。"
        foreach ($picture in $hero.Icon, $hero.Portrait, $hero.SkillIcon) {
            Assert-DlcCheck ([Convert]::ToHexString($picture, 0, 8) -ceq '89504E470D0A1A0A') "角色 $($hero.Id) 的图片签名不符。"
        }
    }
    $sample = $heroes | Where-Object Id -eq 334
    Assert-DlcCheck ($sample.Matches('乱之') -and $sample.Matches('灵天赋') -and $sample.Matches('神扭') -and
        $sample.Matches(' 乱之  神扭 ') -and !$sample.Matches('乱之 不存在的技能')) '角色、天赋、专属技能的模糊匹配不正确。'
    Assert-DlcCheck ($sample.Hp -eq 195 -and $sample.Mp -eq 185 -and $sample.TalentText.Contains('5%')) '满档天赋或证书加成不符。'

    Assert-DlcRejection { $session.Preview([int[]]@(334,999999)) } '允许通过混合选择导入未知角色。'
    $ids = [int[]]@(334,333,335,9)
    $preview = $session.Preview($ids)
    $first = Read-DlcPreviewBytes $preview
    Assert-DlcCheck ($preview.Summary.Contains('混乱之灵') -and $session.Imported.Count -eq 0 -and
        [Linq.Enumerable]::SequenceEqual[byte]($original, [IO.File]::ReadAllBytes($table))) '预览遗漏条目或提前修改了导入状态。'
    Assert-DlcCheck ([Linq.Enumerable]::SequenceEqual[byte]($first, (Read-DlcPreviewBytes $session.Preview($ids)))) '重复预览字节不一致。'
    [IO.File]::WriteAllBytes($table, $first)
    Assert-DlcRejection { $session.Preview([int[]]@(422)) } '原件变化后仍允许旧会话预览。' ([IO.IOException])
    $again = $type::Open($game, $PackagePath)
    Assert-DlcCheck ($again.Imported.SetEquals($ids) -and $again.Heroes.Count -eq 264 -and
        ($again.Heroes | Where-Object Id -eq 334).Matches('精神扭')) '已导入条目消失或四阵营状态复读失败。'
    Assert-DlcRejection { $again.Preview($ids) } '允许重复添加已导入的条目。' ([InvalidOperationException])
    Assert-DlcCheck ($again.MissingImages -eq 12 -and
        [Linq.Enumerable]::SequenceEqual[byte]($first, (Read-DlcPreviewBytes $again.PreviewRepair()))) '缺图检测或仅补图预览不正确。'
    $more = Read-DlcPreviewBytes $again.Preview([int[]]@(334,105,106,422,105))
    Assert-DlcCheck ([Text.Encoding]::UTF8.GetString($more).Contains('--[[WSDLC1:334,333,335,9,105,106,422]]')) '未按导入顺序追加并去重。'
    [IO.File]::WriteAllBytes($table, $more)
    $next = $type::Open($game, $PackagePath)
    Assert-DlcCheck ($next.Imported.SetEquals([int[]]@($ids + 105,106,422)) -and
        $next.Heroes.Count -eq 264) '混合追加、重号角色或已导入状态错误。'
    $all = Read-DlcPreviewBytes $next.Preview([int[]]$heroes.Id)
    [IO.File]::WriteAllBytes($table, $all)
    Assert-DlcCheck ($type::Open($game, $PackagePath).Imported.SetEquals([int[]]$heroes.Id)) '全量追加复读失败。'
    Assert-DlcCheck (!(Get-ChildItem -LiteralPath "$game/images" -Recurse -File)) '预览提前安装了图片。'

    foreach ($index in 0, -1) {
        $bad = $all.Clone()
        $bad[$index] = $bad[$index] -bxor 1
        [IO.File]::WriteAllBytes($table, $bad)
        Assert-DlcRejection { $type::Open($game, $PackagePath) } '接受了损坏的底表或挂载脚本。'
    }
    # 只模拟一张工坊专用图片，检查同内容复用及同名冲突保护。
    [IO.File]::WriteAllBytes($table, $first)
    $digest = [Convert]::ToHexStringLower([Security.Cryptography.SHA256]::HashData($sample.Icon))
    $image = "$game/images/hero/workshop_dlc_$digest.png"
    [IO.File]::WriteAllBytes($image, $sample.Icon)
    Assert-DlcCheck ($type::Open($game, $PackagePath).MissingImages -eq 11) '未复用已有图片。'
    [IO.File]::WriteAllText($image, 'conflict')
    Assert-DlcRejection { $type::Open($game, $PackagePath) } '接受了同名异内容的图片。' ([IO.IOException])
    Assert-DlcCheck ([Linq.Enumerable]::SequenceEqual[byte]($original, (Read-DlcPreviewBytes $type::PreviewReset($game)))) '图片冲突时无法独立提取原表。'
    foreach ($index in 0, $original.Length) {
        $bad = $first.Clone()
        $bad[$index] = $bad[$index] -bxor 1
        [IO.File]::WriteAllBytes($table, $bad)
        Assert-DlcRejection { $type::PreviewReset($game) } '底表或标记异常时允许移除追加内容。'
    }
    [IO.File]::WriteAllBytes($table, $original)
    $badPackage = Join-Path $scratch.FullName 'broken.dlc'
    $bad = [IO.File]::ReadAllBytes($PackagePath)
    $bad[100] = $bad[100] -bxor 1
    [IO.File]::WriteAllBytes($badPackage, $bad)
    Assert-DlcRejection { $type::Open($game, $badPackage) } '接受了被修改的数据包。'
    [IO.File]::WriteAllText($manifest, $validManifest.Replace('25202915','1'))
    Assert-DlcRejection { $type::Open($game, $PackagePath) } '接受了错误的 Steam 构建。'
    [IO.File]::WriteAllText($manifest, $validManifest)
    [IO.File]::WriteAllText("$game/src/game/logic/module/TalentM.luac", 'broken')
    Assert-DlcRejection { $type::Open($game, $PackagePath).Preview($ids) } '接受了错误的世界树依赖。'
    'DLC 四阵营、模糊搜索、追加预览、全量复读、图片修复预览与异常校验通过。未调用写入接口或运行游戏。'
}
finally {
    $folder = Get-Item -LiteralPath $scratch.FullName -Force
    if ($folder.Parent.FullName -eq $outDir -and $folder.Name -match '^check-dlc-[0-9a-f]{32}$' -and
        !$folder.LinkType -and !(Get-ChildItem -LiteralPath $folder.FullName -Recurse -Force -Attributes ReparsePoint)) {
        Remove-Item -LiteralPath $folder.FullName -Recurse -Force
    }
}
