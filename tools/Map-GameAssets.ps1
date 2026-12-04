#Requires -Version 5.1
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot
$config = Get-Content -LiteralPath (Join-Path $repo 'config/config.local.json') -Raw -Encoding UTF8 | ConvertFrom-Json
if ($config.gameDirectory -notmatch '^[A-Za-z]:[\\/]') {
    throw '请在 config/config.local.json 中指定本机游戏目录的绝对路径。'
}
$game = (Get-Item -LiteralPath $config.gameDirectory).FullName.TrimEnd('\') + '\'
if (!(Test-Path -LiteralPath ($game + 'images') -PathType Container) -or
    !(Test-Path -LiteralPath ($game + 'audio') -PathType Container)) {
    throw '游戏目录中未找到 images 或 audio，请检查本地配置。'
}

$parent = Join-Path $repo 'game-data'
$out = Join-Path $parent 'assets'
if ($parent.StartsWith($game, [StringComparison]::OrdinalIgnoreCase) -or
    $game.StartsWith($parent + '\', [StringComparison]::OrdinalIgnoreCase)) {
    throw '游戏目录和输出目录不能重叠。'
}
if (Test-Path -LiteralPath $out) {
    throw '映射已存在。请先将 game-data/assets 重命名为备份目录，再运行此脚本。'
}
if ((Test-Path -LiteralPath $parent) -and
    ((Get-Item -LiteralPath $parent -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
    throw 'game-data 不能是目录链接。'
}

$groups = [ordered]@{
    images = 'images', 'Default'
    audio = @('audio')
    animations = 'anim', 'animation', 'slime_animation'
    effects = 'effects', 'effect_anim', 'sky_city_effects', 'slg_effects'
    fonts = @('fonts')
    layouts = 'layout', 'layout_editor'
}
$signatures = @{
    '.png' = '^89-50-4E-47-0D-0A-1A-0A'
    '.jpg' = '^FF-D8-FF'
    '.gif' = '^47-49-46-38-3[79]-61'
}

# 只检查文件头，不对原图解码或写回。
function Get-ImageHeader($file) {
    $pattern = $signatures[$file.Extension]
    if (!$pattern) { return '' }
    $stream = [IO.File]::OpenRead($file.FullName)
    try {
        $bytes = New-Object byte[] 8
        $len = $stream.Read($bytes, 0, 8)
        if ([BitConverter]::ToString($bytes, 0, $len) -match $pattern) { return '匹配' }
        return '不匹配'
    } finally {
        $stream.Dispose()
    }
}

$links = [ordered]@{}
$rows = foreach ($group in $groups.Keys) {
    foreach ($folder in $groups[$group]) {
        $dir = $game + $folder
        if (!(Test-Path -LiteralPath $dir -PathType Container)) { continue }
        $links["$group/$folder"] = $dir
        foreach ($file in (Get-ChildItem -LiteralPath $dir -Recurse -File)) {
            $path = $file.FullName.Substring($game.Length).Replace('\', '/')
            if ($file.Extension -notin '.png', '.jpg', '.gif', '.mp3', '.ttf', '.plist', '.csb' -and
                $path -ne 'images/images_list.json') { continue }
            [pscustomobject]@{
                group = $group
                relativePath = $path
                bytes = $file.Length
                imageHeader = Get-ImageHeader $file
            }
        }
    }
}
if (!$rows) { throw '没有找到可映射的素材。' }

$quick = @{
    '角色' = 'hero'; '角色小图' = 'hero_small'; '角色皮肤' = 'slime_skin'
    '道具' = 'item'; '道具小图' = 'item_small'; '技能' = 'skill'
    '界面' = 'ui'; '创意工坊' = 'workshop'
}
foreach ($name in $quick.Keys) {
    $dir = Join-Path ($game + 'images') $quick[$name]
    if (Test-Path -LiteralPath $dir -PathType Container) { $links["images/$name"] = $dir }
}

# 在独立目录完成写入后再启用映射，避免失败时留下不完整的 assets。
$stage = Join-Path $parent ([guid]::NewGuid().ToString())
[void][IO.Directory]::CreateDirectory($stage)
$shell = New-Object -ComObject WScript.Shell
foreach ($key in $links.Keys) {
    $shortcutPath = Join-Path $stage ($key + '.lnk')
    [void][IO.Directory]::CreateDirectory((Split-Path $shortcutPath))
    $shortcut = $shell.CreateShortcut($shortcutPath)
    $shortcut.TargetPath = $links[$key]
    $shortcut.Description = '打开游戏原始素材目录'
    $shortcut.Save()
}
$encoding = if ($PSVersionTable.PSVersion.Major -ge 6) { 'utf8BOM' } else { 'UTF8' }
$rows | Sort-Object relativePath | Export-Csv -LiteralPath (Join-Path $stage 'index.csv') -NoTypeInformation -Encoding $encoding
[IO.Directory]::Move($stage, $out)
"已索引 $($rows.Count) 个文件，生成 $($links.Count) 个快捷方式。输出目录为 $out"
