#Requires -Version 7.6
# 用当前 Release 构建的在线更新器离线检查两种 ZIP 和 DLC 获取流程，不运行程序或写入游戏。
param([string]$PackagePath, [string]$DlcPackagePath)
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$version = ([xml](Get-Content -LiteralPath "$repo/src/Directory.Build.props" -Raw)).Project.PropertyGroup.Version
$prefix = "$repo/packaging/output/GumballsWorkshop-$version"
if (!$PackagePath) { $PackagePath = "$prefix-win-x64.zip" }
if (!$DlcPackagePath) { $DlcPackagePath = "$prefix-dlc.zip" }
$dlc = Get-Content -LiteralPath "$repo/packaging/ReleaseDlc.json" -Raw | ConvertFrom-Json -AsHashtable
$lib = "$repo/src/Workshop.Infrastructure/bin/Release/net10.0"
Add-Type -Path "$lib/Workshop.Core.dll"
Add-Type -Path "$lib/Workshop.Infrastructure.dll"
$updates = [Workshop.Infrastructure.OnlineUpdates]
if ($updates::CurrentVersion -cne $version) { throw '请先构建当前版本的 Release。' }
$flags = [Reflection.BindingFlags]'NonPublic,Static'
$check = $updates.GetMethod('CheckArchive', $flags)

function Assert-DlcHashes([IO.Compression.ZipArchive]$Archive) {
    foreach ($name in $dlc.Keys) {
        $stream = $Archive.GetEntry($name).Open()
        try { $hash = [Convert]::ToHexStringLower([Security.Cryptography.SHA256]::HashData($stream)) }
        finally { $stream.Dispose() }
        if ($hash -cne $dlc[$name]) { throw "压缩包内的 $name 与发布清单摘要不符。" }
    }
}

$zip = [IO.Compression.ZipFile]::OpenRead((Resolve-Path -LiteralPath $DlcPackagePath).Path)
try {
    $updates.GetMethod('CheckDlcArchive', $flags).Invoke($null, @($zip))
    if ($zip.Entries.Count -ne $dlc.Count) { throw '独立 DLC 包的文件数与发布清单不符。' }
    Assert-DlcHashes $zip
} finally { $zip.Dispose() }

$zip = [IO.Compression.ZipFile]::OpenRead((Resolve-Path -LiteralPath $PackagePath).Path)
try {
    $check.Invoke($null, @($zip))
    $names = $zip.Entries.FullName
    Assert-DlcHashes $zip
    $documents = @{ '使用说明.txt' = "$repo/packaging/使用说明.txt"; 'LICENSE.txt' = "$repo/LICENSE" }
    foreach ($name in $documents.Keys) {
        $stream = $zip.GetEntry($name).Open()
        try { $hash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($stream)) }
        finally { $stream.Dispose() }
        if ($hash -ne (Get-FileHash -LiteralPath $documents[$name]).Hash) { throw "包内 $name 与当前源码不一致，请重新打包。" }
    }
    $temp = [IO.Directory]::CreateTempSubdirectory('GumballsWorkshop-')
    $exe = Join-Path $temp.FullName 'GumballsWorkshop.exe'
    try {
        [IO.Compression.ZipFileExtensions]::ExtractToFile($zip.GetEntry('GumballsWorkshop.exe'), $exe)
        $pe = [System.Reflection.PortableExecutable.PEReader]::new([IO.File]::OpenRead($exe))
        try {
            if ($pe.PEHeaders.CoffHeader.Machine -ne [System.Reflection.PortableExecutable.Machine]::Amd64) {
                throw '便携包 EXE 不是 Windows x64 程序。'
            }
        } finally { $pe.Dispose() }
        $info = [Diagnostics.FileVersionInfo]::GetVersionInfo($exe)
        if ($info.ProductName -cne 'GumballsWorkshop' -or $info.ProductVersion.Split('+')[0] -cne $version) {
            throw "压缩包内的程序名称或版本不符，应为 GumballsWorkshop $version。"
        }
    } finally {
        [IO.File]::Delete($exe)
        $temp.Delete()
    }
} finally { $zip.Dispose() }

# 用实际 ZIP 模拟正式版下载完成后的步骤。同版本也应允许独立获取和从便携包中提取。
$releases = 'https://github.com/tryking123/GumballsDungeonsWorkshop/releases'
function New-LocalAsset([string]$Path, [string]$Suffix) {
    $name = "GumballsWorkshop-$version-$Suffix.zip"
    @{
        name = $name
        state = 'uploaded'
        size = (Get-Item -LiteralPath $Path).Length
        digest = 'sha256:' + (Get-FileHash -LiteralPath $Path).Hash
        browser_download_url = "$releases/download/v$version/$name"
    }
}

$portable = New-LocalAsset $PackagePath 'win-x64'
$standalone = New-LocalAsset $DlcPackagePath 'dlc'
function Assert-DlcAcquisition([bool]$Fallback) {
    $metadata = @{
        draft = $false
        prerelease = $false
        tag_name = "v$version"
        html_url = "$releases/tag/v$version"
        assets = @($portable)
    }
    if (!$Fallback) { $metadata.assets += $standalone }
    $json = [Text.Json.JsonDocument]::Parse((ConvertTo-Json $metadata -Depth 5))
    try { $release = $updates.GetMethod('Parse', $flags).Invoke($null, @($json.RootElement)) }
    finally { $json.Dispose() }
    if ($release.IsNewer -or !$release.DlcSize -or $release.DlcFromPortable -ne $Fallback) {
        throw '同版本的 DLC 获取来源不正确。'
    }
    $path = if ($Fallback) { $PackagePath } else { $DlcPackagePath }
    $temp = [IO.Directory]::CreateTempSubdirectory('GumballsWorkshop-')
    $target = [IO.Path]::Combine($temp.FullName, 'Dlc')
    try {
        $stream = [IO.File]::OpenRead((Resolve-Path -LiteralPath $path).Path)
        try {
            $arguments = @($stream, $release, $true, $target, $null, [Threading.CancellationToken]::None)
            $task = $updates.GetMethod('InstallAsync', $flags).Invoke($null, $arguments)
            $result = $task.GetAwaiter().GetResult()
            if ($result -ne $target -or @(Get-ChildItem -LiteralPath $target -Force).Count -ne $dlc.Count) {
                throw '独立获取未正确提取 DLC。'
            }
            foreach ($name in $dlc.Keys) {
                if ((Get-FileHash -LiteralPath (Join-Path $target $name)).Hash -ne $dlc[$name]) {
                    throw "提取后的 $name 摘要与清单不符。"
                }
            }
        } finally { $stream.Dispose() }
    } finally {
        if ([IO.Directory]::Exists($target)) {
            foreach ($file in [IO.Directory]::GetFiles($target)) { [IO.File]::Delete($file) }
            [IO.Directory]::Delete($target)
        }
        $temp.Delete()
    }
}
Assert-DlcAcquisition $false
Assert-DlcAcquisition $true

# 仅在内存中构造测试条目，确保校验器确实拒绝异常文件列表和解压后超限的 DLC。
function Assert-ArchiveRejected([string[]]$Files, [string]$Reason, [string]$Oversized) {
    $bytes = [IO.MemoryStream]::new()
    $writer = [IO.Compression.ZipArchive]::new($bytes, 'Create', $true)
    try {
        foreach ($file in $Files) {
            $stream = $writer.CreateEntry($file, [IO.Compression.CompressionLevel]::Fastest).Open()
            try {
                $stream.WriteByte(0)
                if ($file -ceq $Oversized) {
                    $block = [byte[]]::new(1MB)
                    for ($i = 0; $i -lt 64; $i++) { $stream.Write($block, 0, $block.Length) }
                }
            } finally { $stream.Dispose() }
        }
    } finally { $writer.Dispose() }
    $bytes.Position = 0
    $reader = [IO.Compression.ZipArchive]::new($bytes, 'Read')
    try { $check.Invoke($null, @($reader)) }
    catch {
        for ($ex = $_.Exception; $ex; $ex = $ex.InnerException) {
            if ($ex -is [IO.InvalidDataException]) { return }
        }
        throw
    } finally { $reader.Dispose() }
    throw "在线更新器未拒绝$Reason。"
}

Assert-ArchiveRejected ($names + 'extra.txt') '额外文件'
Assert-ArchiveRejected ($names + '未声明.dlc') '未声明的 DLC'
foreach ($name in $dlc.Keys) {
    Assert-ArchiveRejected ($names -cne $name) "缺少 $name 的便携包"
    Assert-ArchiveRejected ($names + $name) "重复的 $name"
    Assert-ArchiveRejected $names "超过 64 MiB 的 $name" $name
}
"$version 便携包（$($names.Count) 个文件）和独立 DLC 包（$($dlc.Count) 份 DLC）验收通过，已验证同版本获取和便携包回退，异常包已拒绝。"
