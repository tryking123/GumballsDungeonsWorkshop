#Requires -Version 7.6
# 构建 Release 后运行 pwsh -NoProfile -STA -File tools/Check-SkillCards.ps1。只在系统临时目录读写合成方案。
param([string]$AssemblyDirectory = (Join-Path $PSScriptRoot '../src/Workshop.Desktop/bin/Release/net10.0-windows'))
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.GetApartmentState() -ne 'STA') { throw '请用 pwsh -STA 运行控件检查。' }
Add-Type -AssemblyName PresentationFramework
foreach ($name in 'Workshop.Core', 'Workshop.Infrastructure', 'GumballsWorkshop') {
    Add-Type -Path (Join-Path $AssemblyDirectory "$name.dll")
}

function Assert-SkillCard($valid, $message) {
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

$catalog = [Workshop.Core.SkillCatalog]
$plan = [Workshop.Core.SkillPlan]
$editor = [Workshop.Desktop.SkillCardEditor]
$session = [Workshop.Infrastructure.CreationSession]
$design = [Workshop.Core.CardDesign]
Assert-SkillCard ($catalog::Modes.Count -eq 49 -and $catalog::Options('触发时点').Length -eq 25) '效果或触发目录不完整。'
$pairs = 0
foreach ($mode in $catalog::Modes) {
    $default = $catalog::Default($mode.Name)
    $ui = $editor::new($default)
    Assert-SkillCard ($ui.Read().Equals($default)) "$($mode.Name) 默认值读回不一致。"
    $fields = 'Field1','Field2','Field3','ReferenceField' | ForEach-Object { $ui.FindName($_) }
    foreach ($first in $catalog::Options($mode.First)) {
        $ui.FindName('FirstBox').SelectedItem = $first
        foreach ($second in $catalog::Options($mode.Second)) {
            $ui.FindName('SecondBox').SelectedItem = $second
            $card = $ui.Read()
            $label = "$($mode.Name) / $first / $second"
            Assert-SkillCard ($card.First -ceq $first -and $card.Second -ceq $second) "$label 单选失效。"
            for ($i = 0; $i -lt 4; $i++) {
                $visible = $catalog::Visible($mode.Name, $first, $second, $i + 1)
                Assert-SkillCard (($fields[$i].Visibility -eq 'Visible') -eq $visible) "$label 第 $($i + 1) 项显示错误。"
            }
            $plan::new('选项联动', '', @($card)).Validate()
            $pairs++
        }
    }
}

$ui = $editor::new($catalog::Default('入场携带'))
$ui.FindName('Category').SelectedItem = '战斗'
$ui.FindName('SearchBox').Text = '直接伤害'
Assert-SkillCard ($ui.Read().Reference -ceq '7258') '筛选时丢失原道具。'
$ui.FindName('EffectBox').SelectedItem = '直接伤害'
Assert-SkillCard ($ui.Read().Equals($catalog::Default('直接伤害'))) '切换效果没有清除旧参数。'
$ui.FindName('TargetBox').SelectedItem = '友方'
$ui.FindName('TriggerBox').SelectedItem = '常驻'
Assert-SkillCard ($ui.Read().Scope -ceq '仅自己' -and $ui.Read().TurnCost -eq 0) '范围或回合消耗未联动。'
foreach ($trigger in $catalog::Options('触发时点')) {
    $ui.FindName('TriggerBox').SelectedItem = $trigger
    Assert-SkillCard ($ui.Read().Trigger -ceq $trigger -and $ui.FindName('TurnCost').IsEnabled -eq ($trigger -eq '主动') -and
        $ui.FindName('TriggerNote').Text.Contains($catalog::TriggerHint($trigger))) "$trigger 的触发说明或消耗未联动。"
}
foreach ($target in $catalog::Options('对象')) {
    $ui.FindName('TargetBox').SelectedItem = $target
    Assert-SkillCard (($ui.FindName('ScopeBox').Items -join '/') -ceq ($catalog::Options($target) -join '/')) "$target 的范围选项不正确。"
}
$ui.FindName('Value1').Text = '1.5'
Assert-CardRejected { $ui.Read() } '数值输入接受了小数。'

$creation = [Workshop.Core.Creation]
# PowerShell 将 ::New() 视为构造器，按名称调用普通技能工厂。
$ordinary = $creation.GetMethod('New').Invoke($null, @([Workshop.Core.CreationKind]::Skill))
foreach ($work in $ordinary, $creation::NewPassive(), $creation::NewStackSkill(),
        $creation::NewActive(), $creation::NewLinkedSkill()) {
    $copy = $plan::FromJson($plan::FromCreation($work).ToJson())
    foreach ($card in $copy.Cards) {
        Assert-SkillCard ($editor::new($card).Read().Equals($card)) "$($work.Name) 效果读回不一致。"
    }
    Assert-SkillCard ($copy.ToCreation().ToJson() -ceq $work.ToJson()) "$($work.Name) 转换后发生变化。"
}

$many = $plan::new('重复效果', '', (@($catalog::Default('属性增减')) * 12))
$folder = [IO.Directory]::CreateTempSubdirectory('workshop-cards-')
$file = Join-Path $folder.FullName 'plan.json'
try {
    $session::SavePlan($file, $many)
    $doc = $session::OpenDocument($file)
    Assert-SkillCard ($null -eq $doc.Item2 -and $doc.Item1.ToJson() -ceq $many.ToJson()) '12 张重复效果未完整保存。'
    $mounted = $doc.Item1.ToCreation()
    Assert-SkillCard ($mounted.Version -eq 5 -and $mounted.Plan.Cards.Length -eq 12 -and
        $plan::FromCreation($creation::FromJson($mounted.ToJson())).ToJson() -ceq $many.ToJson()) '重复效果未完整转换为可挂载作品。'
    Assert-SkillCard ($session::ImportEffects($file).Length -eq 12) '本地方案导入发生截断。'
    [IO.File]::WriteAllText($file, $creation::NewLinkedSkill().ToJson())
    Assert-SkillCard ($session::ImportEffects($file).Length -eq 10) '旧版组合导入发生截断。'
    Assert-CardRejected { $session::SavePlan($file, $many) } '方案覆盖了旧版技能。'
    [IO.File]::WriteAllText($file, '{"message":"本地设计","plan":' + $many.ToJson() + '}')
    Assert-SkillCard ($session::ImportEffects($file).Length -eq 12) '离线设计响应导入失败。'
    Assert-CardRejected { $session::SavePlan($file, $many) } '方案覆盖了设计响应。'
}
finally {
    [IO.File]::Delete($file)
    $folder.Delete()
}

$data = $many.ToJson() | ConvertFrom-Json
$data.cards[0].first = '攻击、魔力'
Assert-CardRejected { $plan::FromJson(($data | ConvertTo-Json -Depth 8)) } '允许拼接多个单选值。'
$data.cards[0].first = '攻击'
$data.cards[0].scope = '当前目标'
Assert-CardRejected { $plan::FromJson(($data | ConvertTo-Json -Depth 8)) } '允许友方引用敌方范围。'

# 两个图标使用不同的合成像素，避免本地资源进入模型请求。
$rgba = [byte[]]::new(64 * 64 * 4)
$rgba[3] = 255
$data = $plan::FromCreation($creation::NewLinkedSkill()).ToJson() | ConvertFrom-Json
$data.icon = [Convert]::ToBase64String($rgba)
$rgba[0] = 255
$data.slashIcon = [Convert]::ToBase64String($rgba)
$local = $plan::FromJson(($data | ConvertTo-Json -Depth 8))
$request = $design::Request('调整技能', $local)
Assert-SkillCard (!$request.Contains($local.Icon) -and !$request.Contains($local.SlashIcon)) '请求携带了本地图标。'
$examples = [regex]::Matches($design::Instructions, '(?m)^\{"message":.+\}(?=\r?$)')
Assert-SkillCard ($examples.Count -ge 4) '缺少内置设计示例。'
foreach ($example in $examples) {
    $reply = $design::Read($example.Value, $local).Plan
    Assert-SkillCard ($reply.Cards.Length -gt 0 -and $reply.Icon -ceq $local.Icon -and
        $reply.SlashIcon -ceq $local.SlashIcon -and $reply.Hit.Equals($local.Hit)) '设计示例不可用或丢失本地素材。'
}
Assert-CardRejected { $design::Read('{"message":"测试","plan":' + $local.ToJson() + '}', $null) } '接受了模型附带的图标。'

# 离线创建编辑窗口，不显示对话框或读取游戏目录。检查跨页的实际输入、顺序和保存权限。
$window = [Workshop.Desktop.CreationWindow]::new('', $null)
$flags = [Reflection.BindingFlags]'NonPublic,Instance'
function Invoke-CardWindow($method, [object[]]$values = @($null, $null)) {
    $window.GetType().GetMethod($method, $flags).Invoke($window, $values)
}
Invoke-CardWindow ShowDraft @($ordinary, $null, $false, $many, $false)
Invoke-CardWindow AppendCard
$hostPanel = $window.FindName('CardHost')
Assert-SkillCard ($hostPanel.Children.Count -eq 1 -and $hostPanel.Children[0].Number -eq 13) '第 13 张卡未分页。'
$view = $hostPanel.Children[0]
$view.FindName('EffectBox').SelectedItem = '直接伤害'
$view.FindName('Value1').Text = 'abc'
Assert-SkillCard (!$window.FindName('Save').IsEnabled) '错误输入仍能保存。'
$view.FindName('Value1').Text = '132'
$window.FindName('Body').Text = '当前{效果13}'
Invoke-CardWindow EditCardList @($view, 'up')
Assert-SkillCard ($window.FindName('Body').Text -ceq '当前{效果12}' -and $hostPanel.Children[11].Read().Value1 -eq 132) '跨页移动效果或更新说明失败。'
Assert-SkillCard ($window.FindName('Save').IsEnabled -and $window.FindName('AddToLibrary').IsEnabled) '跨页多卡技能不能加入技能库。'
$hostPanel.Children[11].FindName('TriggerBox').SelectedItem = '交易'
Assert-SkillCard ($window.FindName('Save').IsEnabled -and !$window.FindName('AddToLibrary').IsEnabled) '未接入的事件应仅能保存为方案。'
Invoke-CardWindow ShowDraft @($ordinary, $null, $false, $local, $false)
Assert-SkillCard ($hostPanel.Children.Count -eq 10 -and $window.FindName('AddToLibrary').IsEnabled) '完整连斩组合无法选用。'
Write-Output "技能效果卡检查通过。49 种效果，25 种触发，$pairs 组选项，5 个技能往返，12 张重复效果，$($examples.Count) 个设计示例。"
