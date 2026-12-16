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
    $type = [Workshop.Infrastructure.DlcSession]
    $static = [Reflection.BindingFlags]'NonPublic,Static'
    $instance = [Reflection.BindingFlags]'NonPublic,Instance'
    # 使用正式代码的摘要清单，兼容已挂载个人技能与出战携带的端游表。
    $dependencies = @($target, 'src/game/csv/skill.luac', 'src/game/csv/pet.luac',
        'src/game/csv/item.luac', 'src/game/csv/property.luac', 'src/game/csv/equip.luac',
        'src/game/loc/csv_loc_zh.luac', 'src/game/loc/skill_loc_zh.luac', 'src/game/loc/localization.luac',
        'src/game/ui/form/hero/UIHeroAttrib.luac')
    $dependencies += $type.GetField('Dependencies', $static).GetValue($null).Item1
    $stack = $type.Assembly.GetType('Workshop.Infrastructure.StackRuntime')
    foreach ($group in 'Modules','BookModules','SlashModules','ActionModules') {
        $dependencies += $stack.GetField($group, $static).GetValue($null).Item1
    }
    $carry = $type.Assembly.GetType('Workshop.Infrastructure.RoleBattleItemsRuntime')
    $dependencies += $carry.GetField('Modules', $static).GetValue($null).Item1 | ForEach-Object { "src/$_" }
    $growth = $type.Assembly.GetType('Workshop.Infrastructure.EquipmentGrowthRuntime')
    $dependencies += $growth.GetField('Modules', $static).GetValue($null).Item1 | ForEach-Object { "src/$_" }
    $dependencies += "src/" + $growth.GetField('ItemModule', $static).GetValue($null).Item1
    foreach ($file in ($dependencies | Sort-Object -Unique)) {
        $null = [IO.Directory]::CreateDirectory((Split-Path -Parent "$game/$file"))
        [IO.File]::WriteAllBytes("$game/$file", [IO.File]::ReadAllBytes((Join-Path $GameDirectory $file)))
    }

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
    # 由 M143679 逐格核对 5280 个喂食槽及端游五阶装备、证书。隔离目录不含喂食表。
    $stats = ($heroes | Sort-Object Id | ForEach-Object { "$($_.Id),$($_.Hp),$($_.Mp),$($_.Attack),$($_.Magic)" }) -join "`n"
    $hash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($stats)))
    Assert-DlcCheck ($hash -eq '7d740af88dcd5a687824af35c47f2a6044be3980a7115af2e018f644c41e2804') '满培养四维总表不符。'
    Assert-DlcCheck ($sample.Hp -eq 320 -and $sample.Mp -eq 260 -and $sample.Attack -eq 27 -and
        $sample.Magic -eq 15 -and $sample.TalentText.Contains('5%')) '混乱之灵的满喂食、装备、证书或天赋不符。'

    Assert-DlcRejection { $session.Preview([int[]]@(334,999999)) } '允许通过混合选择导入未知角色。'
    $ids = [int[]]@(334,333,335,9)
    $preview = $session.Preview($ids)
    $first = Read-DlcPreviewBytes $preview
    Assert-DlcCheck ($preview.Summary.Contains('混乱之灵') -and $session.Imported.Count -eq 0 -and
        [Linq.Enumerable]::SequenceEqual[byte]($original, [IO.File]::ReadAllBytes($table))) '预览遗漏条目或提前修改了导入状态。'
    Assert-DlcCheck ([Linq.Enumerable]::SequenceEqual[byte]($first, (Read-DlcPreviewBytes $session.Preview($ids)))) '重复预览字节不一致。'
    $mount = $type.GetField('mount', $instance).GetValue($session)
    $read = $mount.GetType().GetMethod('Read', $instance)
    $render = $mount.GetType().GetMethod('Render', $instance)
    $roles = $read.Invoke($mount, @(,$first))
    $raw = $mount.GetType().GetField('heroes', $instance).GetValue($mount)
    $roleType = $roles[0].GetType()
    for ($i = 0; $i -lt $ids.Count; $i++) { $roles[$i] = $roleType::Default($raw[$ids[$i]]) }
    $legacy = $render.Invoke($mount, @($roles, 1))
    Assert-DlcCheck ([Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($legacy)) -eq
        '63DB5FBC74925E0CFBC3B238FDCB4AC529B3D9E0A54F1ED4C0A53B97E73980C6') '旧图鉴字节与历史版本不符。'
    [IO.File]::WriteAllBytes($table, $legacy)
    $old = $type::Open($game, $PackagePath)
    Assert-DlcCheck ($old.NeedsUpgrade -and $old.Imported.SetEquals($ids) -and
        [Linq.Enumerable]::SequenceEqual[byte]($first, (Read-DlcPreviewBytes $old.Preview([int[]]@())))) '旧图鉴升级与重新导入不一致。'
    $locked = [Workshop.Infrastructure.EditSession]::new($game,'talent_pos',$PackagePath)
    Assert-DlcCheck (!$locked.Table -and $locked.ParseError.Contains('升级')) '没有阻止编辑旧图鉴。'
    $v2 = $render.Invoke($mount, @($roles, 2))
    Assert-DlcCheck ([Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($v2)) -eq
        '3016685A7B15088730AD9E24A801923B956673711B09E6BE45A5CD5161537577') '旧版出战脚本字节与历史版本不符。'
    [IO.File]::WriteAllBytes($table, $v2)
    $old = $type::Open($game, $PackagePath)
    Assert-DlcCheck ($old.NeedsUpgrade -and
        [Linq.Enumerable]::SequenceEqual[byte]($first, (Read-DlcPreviewBytes $old.Preview([int[]]@())))) '旧版队员升级与重新导入不一致。'
    $makeRole = $roleType.GetConstructors([Reflection.BindingFlags]'Public,NonPublic,Instance') | Where-Object { $_.GetParameters().Length -eq 12 }
    $roles[0] = $makeRole.Invoke(@(334, 2, 16, 987, 185, 77, 1, 96, 4, 1591, 501, $false))
    [IO.File]::WriteAllBytes($table, $render.Invoke($mount, @($roles, 2)))
    $upgrade = $type::Open($game, $PackagePath).Preview([int[]]@(29))
    $upgraded = Read-DlcPreviewBytes $upgrade
    $migrated = $read.Invoke($mount, @(,$upgraded))
    $expected = $makeRole.Invoke(@(334, 2, 16, 987, $sample.Mp, 77, $sample.Magic, 96, 4, 1591, 501, $false))
    Assert-DlcCheck ($migrated[0].Equals($expected) -and ($migrated.Id -join ',') -eq '334,333,335,9,29' -and
        $upgrade.Summary.Contains('攻击 77') -and $upgrade.Summary.Contains("魔力 $($sample.Magic)")) '升级覆盖了旧版手动设置、漏升默认值或遗漏追加角色。'
    [IO.File]::WriteAllBytes($table, $upgraded)
    $checked = $type::Open($game, $PackagePath)
    Assert-DlcCheck (!$checked.NeedsUpgrade) '新版队员重复要求升级。'
    $appended = $read.Invoke($mount, @(,(Read-DlcPreviewBytes $checked.Preview([int[]]@(422)))))
    Assert-DlcCheck ($appended[0].Equals($expected)) '追加角色时二次叠加培养。'
    [IO.File]::WriteAllBytes($table, $first)
    Assert-DlcRejection { $session.Preview([int[]]@(422)) } '原件变化后仍允许旧会话预览。' ([IO.IOException])
    $again = $type::Open($game, $PackagePath)
    Assert-DlcCheck ($again.Imported.SetEquals($ids) -and $again.Heroes.Count -eq 264 -and
        ($again.Heroes | Where-Object Id -eq 334).Matches('精神扭')) '已导入条目消失或四阵营状态复读失败。'
    Assert-DlcRejection { $again.Preview($ids) } '允许重复添加已导入的条目。' ([InvalidOperationException])
    Assert-DlcCheck ($again.MissingImages -eq 12 -and
        [Linq.Enumerable]::SequenceEqual[byte]($first, (Read-DlcPreviewBytes $again.PreviewRepair()))) '缺图检测或仅补图预览不正确。'
    $more = Read-DlcPreviewBytes $again.Preview([int[]]@(334,105,106,422,105))
    Assert-DlcCheck (($read.Invoke($mount, @(,$more)).Id -join ',') -eq '334,333,335,9,105,106,422') '未按导入顺序追加并去重。'
    [IO.File]::WriteAllBytes($table, $more)
    $next = $type::Open($game, $PackagePath)
    Assert-DlcCheck ($next.Imported.SetEquals([int[]]@($ids + 105,106,422)) -and
        $next.Heroes.Count -eq 264) '混合追加、重号角色或已导入状态错误。'
    $all = Read-DlcPreviewBytes $next.Preview([int[]]$heroes.Id)
    $complete = $read.Invoke($mount, @(,$all))
    foreach ($role in $complete) {
        $default = $heroes | Where-Object Id -EQ $role.Id
        Assert-DlcCheck ($role.Equals($roleType::Default($default))) "角色 $($role.Id) 写入的属性与满培养预览不一致。"
    }
    $runtime = $type.Assembly.GetType('Workshop.Infrastructure.DlcRuntime').GetMethod('Source', $static).Invoke($null, @($true))
    Assert-DlcCheck (!$runtime.Contains('feed_record') -and $runtime.Contains('CALC_CERTIFICATE_EXTRA_PROPS') -and
        $runtime.Contains('280,"search_point",500,-1')) '满培养应直接计入探索点和证书效果，不写喂食记录。'
    [IO.File]::WriteAllBytes($table, $all)
    Assert-DlcCheck ($type::Open($game, $PackagePath).Imported.SetEquals([int[]]$heroes.Id)) '全量追加复读失败。'
    Assert-DlcCheck (!(Get-ChildItem -LiteralPath "$game/images" -Recurse -File)) '预览提前安装了图片。'

    $edit = [Workshop.Infrastructure.EditSession]::new($game,'talent_pos',$PackagePath)
    Assert-DlcCheck ($edit.Table.Entries.Count -eq 264 -and
        [Linq.Enumerable]::SequenceEqual[byte]($all, $edit.Table.Render())) "本地编辑无法无损复读。$($edit.ParseError)"
    Assert-DlcRejection { $edit.Preview($null) } '允许无变更的编辑。' ([InvalidOperationException])
    # 逐个检查生成的效果槽。技能名称和说明无法证明已接入端游结算。
    $rules = $type.Assembly.GetType('Workshop.Infrastructure.DlcSkills').GetMethod('Fields', $static)
    $native = $extra = $outside = $endless = 0
    foreach ($hero in $heroes) {
        $row = $rules.Invoke($null, @($hero))
        Assert-DlcCheck ($row -match 'specialProps=\{"prop\(|nativeSpecial=[1-9]|energyRule=[1-9]') "角色 $($hero.Id) 的专属没有结算规则。"
        if ($row.Contains('endless=true')) { $endless++ }
        if ($row.Contains('talentProps={"prop(')) { $native++ }
        elseif ($row.Contains('talentExtra={{')) { $extra++ }
        elseif ($row.Contains('无挂树属性')) { $outside++ }
        else { throw "角色 $($hero.Id) 的天赋缺少属性或范围说明。" }
        if ($hero.TalentText -match '签到|扫荡|设置头像') {
            Assert-DlcCheck ($row.Contains('talentProps={}') -and $row.Contains('talentExtra={}')) "角色 $($hero.Id) 不应发放奖励。"
        }
        if ($hero.Id -eq 29) {
            Assert-DlcCheck ($row.Contains('prop(200,attack,6,') -and $row.Contains('prop(200,magic,6,') -and
                !$row.Contains('prop(78,1511,')) '塔罗牌应保留攻击魔力，不增加开罐奖励。'
        }
    }
    Assert-DlcCheck ($native -eq 174 -and $extra -eq 42 -and $outside -eq 48 -and $endless -eq 60) '天赋覆盖数量与玩法范围不符。'
    foreach ($entry in $edit.Table.Entries) {
        $values = @($entry.Fields)
        Assert-DlcCheck ($entry.Description -notmatch '未适配|使用满级效果' -and
            $values[3].Options.Count -eq 161 -and $values[4].Options.Count -eq 161 -and
            $values[3].SelectedHint -and $values[4].SelectedHint) "$($entry.Title) 的天赋或专属不完整。"
    }
    $avalon = $edit.Table.Entries | Where-Object Title -Like '*DLC 165'
    Assert-DlcCheck ($avalon.Description.Contains('无挂树属性') -and $avalon.Description.Contains('豹袭') -and
        @($avalon.Fields)[4].Value.Contains('机甲强化')) '阿瓦隆专属或挂树说明缺失。'
    $fields = @{}
    foreach ($field in $avalon.Fields) { $fields[$field.Label] = $field }
    $fields.攻击.Value = '-1'
    Assert-DlcRejection { $edit.Preview($null) } '允许非法属性。'
    $fields.攻击.Value = '77'
    $fields.挂树天赋.Value = '关闭'
    $fields.主系.Value = '魔法系'
    $fields.所属阵营.Value = '深渊的咆哮'
    $fields.专属技能.Value = '非法编号'
    Assert-DlcRejection { $edit.Preview($null) } '允许非法技能。'
    $fields.专属技能.Value = $fields.专属技能.Options[1]
    $fields.天赋.Value = $fields.天赋.Options[1]
    $summary = $edit.Preview($null).Summary
    Assert-DlcCheck ($summary.Contains("攻击  $($fields.攻击.Original) → 77") -and $summary.Contains('开启 → 关闭') -and
        $summary.Contains('战斗系 → 魔法系') -and $summary.Contains($fields.专属技能.Value)) '编辑预览缺少变更明细。'
    $changed = $edit.Table.Render()
    [IO.File]::WriteAllBytes($table, $changed)
    Assert-DlcRejection { $edit.Preview($null) } '文件变化后仍允许老草稿预览。' ([IO.IOException])
    $edited = [Workshop.Infrastructure.EditSession]::new($game,'talent_pos',$PackagePath)
    $verified = $edited.Table.Entries | Where-Object Title -EQ $avalon.Title
    Assert-DlcCheck (($verified.Fields.Original -join '|') -ceq ($avalon.Fields.Value -join '|')) '编辑结果复读不一致。'
    foreach ($field in $verified.Fields) { $field.Value = $fields[$field.Label].Original }
    Assert-DlcCheck ([Linq.Enumerable]::SequenceEqual[byte]($all, $edited.Table.Render())) '改回默认值后未还原原始内容。'

    $skillPath = "$game/src/game/csv/skill.luac"
    $skillData = [IO.File]::ReadAllBytes($skillPath)
    [IO.File]::WriteAllText($skillPath,'changed')
    Assert-DlcRejection { $edited.Preview($null) } '技能表变化后仍允许旧的转配预览。' ([IO.IOException])
    [IO.File]::WriteAllBytes($skillPath,$skillData)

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
    'DLC 四阵营 264 名、满培养、两版名单升级、追加、属性与技能转配、挂树开关、图片修复预览及异常校验通过。未调用写入接口或运行游戏。'
}
finally {
    $folder = Get-Item -LiteralPath $scratch.FullName -Force
    if ($folder.Parent.FullName -eq $outDir -and $folder.Name -match '^check-dlc-[0-9a-f]{32}$' -and
        !$folder.LinkType -and !(Get-ChildItem -LiteralPath $folder.FullName -Recurse -Force -Attributes ReparsePoint)) {
        Remove-Item -LiteralPath $folder.FullName -Recurse -Force
    }
}
