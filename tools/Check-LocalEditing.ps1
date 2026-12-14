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

$s = OpenTable suit 74
Check (@($s.Table.Entries | Where-Object { $_.Fields[0].Label -eq '触发套装件数' }).Count -eq 74) '套装触发条件缺失'
Check (@($s.Table.Entries | ForEach-Object Fields | Where-Object Original -eq '原套装公式').Count -eq 16) '套装公式缺失'
$dragon = $s.Table.Entries | Where-Object Title -like '龙鳞套装*'
Check ($dragon.Matches('龙鳞甲')) '套装部件搜索失败'
($dragon.Fields | Where-Object Label -eq '攻击加值').Value = '36'
($dragon.Fields | Where-Object Label -eq '魔力加值').Value = '50'
$blood = $s.Table.Entries | Where-Object Title -like '*  ·  101'
$bonus = $blood.Fields | Where-Object DisplayLabel -eq '攻击提升（%）'
$bonus.Value = '55.55'
Check (!$bonus.IsValid) '套装百分比超出精度'
$bonus.Value = '55.5'
$summary = $s.Preview($null).Summary
Check ($summary.Contains('6  →  36') -and $summary.Contains('0  →  50') -and $summary.Contains('100  →  55.5')) '套装原属性、新增值或百分比复读错误'

$s = OpenTable suit 74
$source = $s.Table.Render()
$parseSuit = $s.GetType().GetMethod('Parse', [Reflection.BindingFlags]'NonPublic, Instance')
$originals = @{}
$slots = 0
foreach ($entry in $s.Table.Entries) {
    $threshold = $entry.Fields[0]
    $originals[$entry.Title] = $threshold.Original
    $threshold.Value = '0'
    Check (!$threshold.IsValid) '套装触发件数允许为零'
    $threshold.Value = [string](1 + [int]$threshold.Original)
    Check (!$threshold.IsValid) '套装触发件数超过部件数'
    $threshold.Value = '1'
    $entry.Fields[1].Value = '穿戴 + 背包'
    foreach ($choice in ($entry.Fields | Where-Object Label -match '^特殊效果 \d+$')) {
        $slots++
        $choice.Value = $choice.Options | Where-Object { $_ -like '击杀施放 毁灭之刃*' }
        $number = $entry.Fields[$entry.Fields.IndexOf($choice) + 2]
        Check ($number.Visible -and $number.DisplayLabel.Contains('概率')) '效果参数未随选项切换'
        $number.Value = '55.5'
    }
}
Check ($slots -eq 113) '原有特殊效果或公式未全部开放'
Check ($s.Preview($null).Summary.Contains('工坊内置的计数逻辑')) '预览缺少套装规则说明'
$changed = $s.Table.Render()
$suits = $parseSuit.Invoke($s, [object[]]@($changed, $null))
foreach ($entry in $suits.Entries) {
    Check ($entry.Fields[0].Value -eq '1' -and $entry.Fields[1].Value -eq '穿戴 + 背包') '套装规则复读失败'
    $entry.Fields[0].Value = $originals[$entry.Title]
    $entry.Fields[1].Value = '仅穿戴'
    foreach ($choice in ($entry.Fields | Where-Object Label -match '^特殊效果 \d+$')) {
        Check ($entry.Fields[$entry.Fields.IndexOf($choice) + 2].Value -eq '55.5') '替换后的参数复读失败'
        $choice.Value = $choice.Options[0]
    }
}
Check ([Linq.Enumerable]::SequenceEqual[byte]($source, $suits.Render())) '还原全部效果和触发条件后套装文件不一致'
$changed[-1] = $changed[-1] -bxor 1
$rejected = $false
try { $null = $parseSuit.Invoke($s, [object[]]@($changed, $null)) }
catch { $rejected = $true }
Check $rejected '未拒绝未知套装逻辑'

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
$armor1 = $first.OptionHints['机械装甲 · 2281']
$armor2 = $first.OptionHints['机械装甲 · 2282']
Check ($armor1 -like '*50%*' -and $armor2 -like '*80%*' -and $armor1 -ne $armor2) '同名怪物技能的说明错配'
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
foreach ($entry in $s.Table.Entries) {
    if (!$entry.SkillText -and !$entry.Fields.Count) { continue }
    $previewText = $entry.PreviewText.Preview
    if (!$entry.SkillText) { Check (![string]::IsNullOrWhiteSpace($previewText)) "$($entry.Title) 缺少效果预览" }
    Check (!$previewText.Contains('⟦') -and !$previewText.Contains('〔待填写〕') -and !$previewText.Contains('〔效果已变更〕')) "$($entry.Title) 原版预览不完整"
}
$shield = $s.Table.Entries | Where-Object Title -like '*  ·  6731  ·  *'
Check ($shield.SkillText.Template.Contains('⟦prop6-v⟧') -and $shield.SkillText.Preview.Contains('6%概率')) '跨槽触发概率错配'
$king = $s.Table.Entries | Where-Object Title -like '国王天赋*' | Select-Object -First 1
$king.Fields[0].Value = $king.Fields[0].Options | Where-Object { $_ -like '*6 阶*' }
$king.Fields[1].Value = '10'
Check ($s.Table.CopyToOtherLevels($king) -eq 5) '天赋等级链不完整'
$traveler = $s.Table.Entries | Where-Object Title -like '冒险者天赋*' | Select-Object -First 1
$steps = $s.Table.Entries | Where-Object Title -like '*  ·  501  ·  *'
Check ($steps.Fields[0].Value -like '*原码 499' -and $steps.Fields[1].Value -eq '80') '原有效果或概率参数读取失败'
$steps.Fields[1].Value = '1001'
Check (!$steps.Fields[1].IsValid) '英雄的足迹概率参数越界'
$steps.Fields[1].Value = '400'
$traveler.Fields[0].Value = $traveler.Fields[0].Options | Where-Object { $_ -like '*原码 456' }
$traveler.Fields[1].Value = '7'
Check ($s.Preview($null).Summary.Contains('15 项字段变化')) '数量、阶位或替换效果预览不完整'
$anatomy = $s.Table.Entries | Where-Object Title -like '*  ·  525  ·  *'
Check ($anatomy.SkillText.Preview.Contains('75%')) '恢复类魔法加成未展开'
$anatomy.Fields[1].Value = '900'
$anatomy.Fields[3].Value = '2700'
$anatomy.Fields[5].Value = '3'
Check ($anatomy.SkillText.Preview.Contains('90%') -and !$anatomy.SkillText.Changed) '修改原效果时误改描述'
$panda = $s.Table.Entries | Where-Object Title -like '*  ·  851  ·  *'
Check ($panda.SkillText.Preview.Contains('3%') -and $panda.SkillText.Preview.Contains('8%')) '相同原生标记的两个槽混用了单位'
$armor = $s.Table.Entries | Where-Object Title -like '*  ·  2281  ·  *'
($armor.Fields | Where-Object NumericSlot -eq 1).Value = '350'
Check ($armor.PreviewText.Preview -eq '物理抗性 +35%，魔法抗性 +10%') '多槽效果预览不同步'
$mutant = $s.Table.Entries | Where-Object Title -like '*  ·  2300  ·  *'
Check ($mutant.PreviewText.Preview -eq '魔法抗性 +30%') '无描述技能的抗性预览错误'
$mutant.Fields[0].Value = '455'
Check ($mutant.PreviewText.Preview -eq '魔法抗性 +45.5%') '千分比预览未随输入更新'
$fifth = $s.Table.Entries | Where-Object Title -like '*  ·  505  ·  *'
$native = $fifth.SkillText
Check ($native.Template.Contains('⟦prop-v⟧') -and $native.Preview.Contains('≈24%')) '原生占位符未绑定对应等级'
$fifth.Fields[1].Value = '500'
Check ($native.Preview.Contains('≈50%') -and !$native.Changed) '预估值未刷新或意外改写原描述'
$native.Template += ' {prop-k} {prop-v}，{item2-k} {item2-v} × {prop2-v}，{次数-k} {次数-v}'
$rejected = $false
try { $native.Validate() } catch [IO.InvalidDataException] { $rejected = $true }
Check $rejected '未设置物品效果时不应允许写入引用'
$fifth.Fields[2].Value = $fifth.Fields[2].Options | Where-Object { $_ -like '*火把*原码 547' } | Select-Object -First 1
$fifth.Fields[3].Value = '3'
$native.Parameters[0].Key = '轮数'
$native.Parameters[0].Value = '2'
Check ($native.GameText.Contains('⟦prop⟧') -and $native.GameText.EndsWith('效果 500，物品 火把 × 3，轮数 2')) '原生标记、键值和跨槽目标展开不一致'
$draft = $steps.SkillText
$draft.Template = '每 {1} 层获取 {1} 件 {4} 阶 {装备}'
Check ($draft.Parameters.Count -eq 3 -and $draft.Preview -eq '每 1 层获取 1 件 4 阶 装备') '重复占位符展开失败'
$draft.Parameters[0].Key = '数量'
$draft.Parameters[0].Value = '=效果1'
$word = $draft.Parameters[2]
$word.Value = '法杖'
$word.Note = '施法装备'
$word.DisplayIndex = 1
Check ($draft.Preview -eq '每 400 层获取 400 件 4 阶 [blue]装备[-]') '动态值或键显示失败'
$word.DisplayIndex = 0
Check ($s.Preview($null).Summary.Contains('[blue]法杖[-]')) '文案写入预览失败'
$bytes = $s.Table.Render()
$text = [Text.Encoding]::UTF8.GetString($bytes)
Check ($text.Contains('每_433_层获取_433_件_4_阶_[xikf]法杖[-]')) '展开文案未按游戏字符规则写入'
$wrongText = [Text.Encoding]::UTF8.GetBytes($text.Replace('[xikf]法杖[-]"--[[WST1:', '[xikf]护盾[-]"--[[WST1:'))
$rejected = $false
try { $null = [Workshop.Infrastructure.GameTables]::Open($GameDirectory, 'skill', $wrongText) }
catch [IO.InvalidDataException] { $rejected = $true }
Check $rejected '正文与键值不符时未拒绝'
Check ($text.Contains("cbdc:51`n7`n93`n-9{")) '数字映射方向错误'
Check ($text.Contains("cbdc:456`n9`n1`n-9{")) '替换原有效果错误'
$tampered = [Text.Encoding]::UTF8.GetBytes($text.Replace('--[[WSE1:', '--[[WSE1:41'))
$rejected = $false
try { $null = [Workshop.Infrastructure.GameTables]::Open($GameDirectory, 'skill', $tampered) }
catch [IO.InvalidDataException] { $rejected = $true }
Check $rejected '被篡改的原槽记录未拒绝'
$again = [Workshop.Infrastructure.GameTables]::Open($GameDirectory, 'skill', $bytes)
$reloaded = $again.Entries | Where-Object Title -like '*  ·  525  ·  *'
Check ($reloaded.SkillText.Preview.Contains('90%') -and $reloaded.Fields[3].Value -eq '2700' -and $reloaded.Fields[5].Value -eq '3') '治疗术卷轴数值复读失败'
$reloadedArmor = $again.Entries | Where-Object Title -like '*  ·  2281  ·  *'
Check (($reloadedArmor.Fields | Where-Object NumericSlot -eq 1).Value -eq '350') '怪物技能参数复读失败'
$savedMutant = $again.Entries | Where-Object Title -like '*  ·  2300  ·  *'
Check (!$savedMutant.SkillText -and $savedMutant.PreviewText.Preview -eq '魔法抗性 +45.5%') '自动预览误写为游戏描述或数值复读错误'
$savedFifth = $again.Entries | Where-Object Title -like '*  ·  505  ·  *'
Check ($savedFifth.SkillText.Preview -eq $native.Preview) '原生和自定义占位复读不一致'
$edited = $again.Entries | Where-Object Title -like '*  ·  501  ·  *'
$neighbor = $again.Entries | Where-Object Title -like '*  ·  502  ·  *'
Check ($neighbor.SkillText.Template -eq $draft.Original) '共享词条的另一个编号被改动'
Check ($edited.SkillText.Parameters[2].Note -eq '施法装备') '词条说明复读失败'
Check ([Linq.Enumerable]::SequenceEqual[byte]($bytes, $again.Render())) '已编辑的技能无法无损复读'
$savedFifth.Fields[1].Value = '600'
$savedFifth.Fields[3].Value = '4'
Check (($again.Entries | Where-Object Title -like '*  ·  501  ·  *').Fields[1].Value -eq '400') '原效果直接编辑复读失败'
$edited.Fields[1].Value = '500'
$vine = $again.Entries | Where-Object Title -like '*  ·  11248  ·  *'
$vine.Fields[0].Value = '29'
$next = $again.Entries | Where-Object Title -like '冒险者天赋*' | Select-Object -First 1
$next.Fields[0].Value = $traveler.Fields[0].Original
$next.Fields[1].Value = '222'
$next.Fields[-2].Value = $next.Fields[-2].Options | Where-Object { $_ -like '*原码 9067' }
$next.Fields[-1].Value = '5'
$second = $again.Render()
Check ([Text.Encoding]::UTF8.GetString($second).Contains("cbdc:9067`n9`n0`n-9{")) '套装减件参考写法不一致'
$reopened = [Workshop.Infrastructure.GameTables]::Open($GameDirectory, 'skill', $second)
$finalFifth = $reopened.Entries | Where-Object Title -like '*  ·  505  ·  *'
Check ($finalFifth.SkillText.Preview.Contains('≈60%') -and $finalFifth.SkillText.GameText.Contains('效果 600，物品 火把 × 4')) '效果数值二次写入不同步'
Check (($reopened.Entries | Where-Object Title -like '*  ·  501  ·  *').SkillText.Preview.Contains('500 件')) '绑定数值二次写入未刷新'
$restored = $reopened.Entries | Where-Object Title -like '冒险者天赋*' | Select-Object -First 1
Check ($restored.Fields[0].Value -eq $traveler.Fields[0].Original -and $restored.Fields[1].Value -eq '222') '切回原有天赋并调整比例参数失败'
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
