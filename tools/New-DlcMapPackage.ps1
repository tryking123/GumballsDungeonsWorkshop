#Requires -Version 7.6
# 本机自用。输出只含核实过的五图默认配置，不读取存档，不打包 Lua 或美术文件。
param([string]$GameDirectory, [string]$MobileDirectory, [string]$Destination)
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$lib = Join-Path $repo 'src/Workshop.Infrastructure/bin/Release/net10.0'
Add-Type -Path "$lib/Workshop.Core.dll"
Add-Type -Path "$lib/Workshop.Infrastructure.dll"
if (!$GameDirectory) {
    $GameDirectory = (Get-Content -Raw -LiteralPath "$repo/config/config.local.json" | ConvertFrom-Json).gameDirectory
}
if (!$MobileDirectory) { $MobileDirectory = "$repo/手游/project/lua/src/game" }
if (!$Destination) { $Destination = [IO.Path]::Combine([IO.Directory]::CreateDirectory("$repo/out").FullName, '地图.dlc') }
if ([IO.Path]::GetExtension($Destination) -ne '.dlc') { throw '请使用 .dlc 扩展名。' }
$data = [Workshop.Infrastructure.DlcMapSession]::CreatePackage($GameDirectory,(Resolve-Path -LiteralPath $MobileDirectory).Path)
$file = [IO.File]::Open($Destination, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None)
try { $file.Write($data,0,$data.Length); $file.Flush($true) }
finally { $file.Dispose() }
if (![Linq.Enumerable]::SequenceEqual[byte]($data,[IO.File]::ReadAllBytes($Destination))) { throw '写入后复读失败。' }
"已生成自用地图包 $Destination，$($data.Length) 字节。"
