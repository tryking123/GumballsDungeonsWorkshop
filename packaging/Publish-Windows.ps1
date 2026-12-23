#Requires -Version 5.1
param([string]$DlcDirectory, [switch]$Preview)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$runtime = '10.0.15'
$version = ([xml](Get-Content "$root/src/Directory.Build.props" -Raw)).Project.PropertyGroup.Version
$name = "GumballsWorkshop-$version-win-x64"
$output = Join-Path $PSScriptRoot 'output'
if ($Preview) {
    $output = Join-Path $output ('preview-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
    $null = New-Item -Path $output -ItemType Directory
}
$dest = Join-Path $output $name
$project = Join-Path $root 'src/Workshop.Desktop/Workshop.Desktop.csproj'

# 只处理明确随版本发布的 DLC，缺少原件或摘要不符时在构建前停止。
if (!$DlcDirectory) { $DlcDirectory = Join-Path $root '手游/file' }
$manifest = Get-Content -LiteralPath "$PSScriptRoot/ReleaseDlc.json" -Encoding UTF8 -Raw | ConvertFrom-Json
$dlc = @($manifest.PSObject.Properties)
if (!$dlc.Count) { throw '请先核对 DLC 发布清单。' }
foreach ($entry in $dlc) {
    if ($entry.Name -cnotmatch '\A[\p{L}0-9_-]+\.dlc\z' -or $entry.Value -cnotmatch '\A[a-f0-9]{64}\z') {
        throw "DLC 清单中的文件名或 SHA-256 无效。$($entry.Name)"
    }
    $source = Join-Path $DlcDirectory $entry.Name
    if (!(Test-Path -LiteralPath $source -PathType Leaf)) { throw "缺少待发布的 DLC。$source" }
    $item = Get-Item -LiteralPath $source
    if (($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -or $item.Length -le 0 -or $item.Length -gt 64MB -or
        (Get-FileHash -LiteralPath $source -Algorithm SHA256).Hash -ne $entry.Value) {
        throw "DLC 文件类型、大小或 SHA-256 与发布要求不符。$source"
    }
}

dotnet publish $project -c Release -r win-x64 --self-contained true -o $dest -p:RuntimeFrameworkVersion=$runtime -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None
if ($LASTEXITCODE) { throw '发布失败，请检查 .NET 10 SDK 和 NuGet 连接。' }

Copy-Item -LiteralPath "$root/LICENSE" -Destination "$dest/LICENSE.txt" -Force
Copy-Item -LiteralPath "$PSScriptRoot/使用说明.txt" -Destination $dest -Force
$packages = (dotnet msbuild $project -getProperty:NuGetPackageRoot).Trim()
$core = Join-Path $packages "microsoft.netcore.app.runtime.win-x64/$runtime"
$desktop = Join-Path $packages "microsoft.windowsdesktop.app.runtime.win-x64/$runtime"
Copy-Item "$core/LICENSE.TXT" "$dest/DotNet-LICENSE.txt" -Force
Copy-Item "$core/THIRD-PARTY-NOTICES.TXT" "$dest/THIRD-PARTY-NOTICES.txt" -Force
Copy-Item "$desktop/LICENSE" "$dest/WindowsDesktop-LICENSE.txt" -Force

# 不扫描输入或发布目录，避免将本机配置、其他游戏素材或旧构建残留打入压缩包。
$files = @('GumballsWorkshop.exe','使用说明.txt','LICENSE.txt','DotNet-LICENSE.txt',
    'THIRD-PARTY-NOTICES.txt','WindowsDesktop-LICENSE.txt') | ForEach-Object { Join-Path $dest $_ }
$dlcFiles = @(foreach ($entry in $dlc) {
    $path = Join-Path $dest $entry.Name
    Copy-Item -LiteralPath (Join-Path $DlcDirectory $entry.Name) -Destination $path -Force
    if ((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ne $entry.Value) {
        throw "复制后 DLC 摘要不符。$path"
    }
    $path
})
$zip = Join-Path $output "$name.zip"
$dlcZip = Join-Path $output "GumballsWorkshop-$version-dlc.zip"
Compress-Archive -LiteralPath ($files + $dlcFiles) -DestinationPath $zip -Force
Compress-Archive -LiteralPath $dlcFiles -DestinationPath $dlcZip -Force
$sums = Get-FileHash -LiteralPath (@($files[0], $zip, $dlcZip) + $dlcFiles) -Algorithm SHA256 | ForEach-Object {
    "$($_.Hash)  $(Split-Path $_.Path -Leaf)"
}
[IO.File]::WriteAllLines("$output/$name.sha256.txt", [string[]]$sums, [Text.UTF8Encoding]::new($false))
"打包完成 $zip`n$dlcZip"
