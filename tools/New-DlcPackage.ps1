#Requires -Version 7.6
# 仅从本机核对过的差异表和离线图鉴装配数据。不要将输出加入安装包或提交到仓库。
param([string]$Directory = (Join-Path $PSScriptRoot '../手游/file'))
$ErrorActionPreference = 'Stop'
$rows = @(Import-Csv -LiteralPath (Join-Path $Directory '世界树_追加角色与满档效果.csv'))
$html = [IO.File]::ReadAllText((Join-Path $Directory '世界树_点击预览.html'))
$tiles = [regex]::Matches($html, '<a class="tile" id="r(\d+)"[^>]*>.*?src="data:image/png;base64,([A-Za-z0-9+/=]+)"')
$details = [regex]::Matches($html, '(?s)<article id="d(\d+)">.*?src="data:image/png;base64,([A-Za-z0-9+/=]+)".*?src="data:image/png;base64,([A-Za-z0-9+/=]+)"')
if ($rows.Count -ne 264 -or $tiles.Count -ne $rows.Count -or $details.Count -ne $rows.Count) {
    throw '本机差异表或图鉴不完整。'
}
$heroes = for ($i = 0; $i -lt $rows.Count; $i++) {
    $r = $rows[$i]
    $tile = $tiles[$i].Groups
    $detail = $details[$i].Groups
    if ($r.建议顺位 -ne $tile[1].Value -or $r.建议顺位 -ne $detail[1].Value) {
        throw "图鉴顺位不一致 $($r.建议顺位)"
    }
    [ordered]@{
        Id = [int]$r.手游ID
        Name = $r.角色
        Camp = $r.阵营
        Talent = $r.天赋名
        Special = $r.专属名
        TalentText = $r.满档天赋效果
        SpecialText = $r.满档专属效果
        Certificate = $r.对应手游证书
        Hp = [int]$r.基础加证书生命小计
        Mp = [int]$r.基础加证书魔法小计
        Attack = [int]$r.基础攻击
        Magic = [int]$r.基础魔力
        Icon = $tile[2].Value
        Portrait = $detail[2].Value
        SkillIcon = $detail[3].Value
    }
}
$json = ConvertTo-Json -InputObject ([ordered]@{ Version = 1; Heroes = $heroes }) -Depth 4 -Compress
$bytes = [Text.Encoding]::UTF8.GetBytes($json)
$path = Join-Path $Directory '世界树.dlc'
$stream = [IO.File]::Open($path, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write)
try { $stream.Write($bytes) } finally { $stream.Dispose() }
Get-FileHash -LiteralPath $path -Algorithm SHA256 | Format-List
