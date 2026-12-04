#Requires -Version 5.1
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$runtime = '10.0.15'
$version = ([xml](Get-Content "$root/src/Directory.Build.props" -Raw)).Project.PropertyGroup.Version
$name = "GumballsWorkshop-$version-win-x64"
$output = Join-Path $PSScriptRoot 'output'
$dest = Join-Path $output $name
$project = Join-Path $root 'src/Workshop.Desktop/Workshop.Desktop.csproj'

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

# 明确列出发布文件，避免将本机配置、游戏素材或旧构建残留打入压缩包。
$files = @('GumballsWorkshop.exe','使用说明.txt','LICENSE.txt','DotNet-LICENSE.txt',
    'THIRD-PARTY-NOTICES.txt','WindowsDesktop-LICENSE.txt') | ForEach-Object { Join-Path $dest $_ }
$zip = Join-Path $output "$name.zip"
Compress-Archive -LiteralPath $files -DestinationPath $zip -Force
Get-FileHash -LiteralPath $files[0], $zip -Algorithm SHA256 | ForEach-Object {
    "$($_.Hash)  $(Split-Path $_.Path -Leaf)"
} | Set-Content -LiteralPath "$output/$name.sha256.txt" -Encoding ASCII
"打包完成 $zip"
