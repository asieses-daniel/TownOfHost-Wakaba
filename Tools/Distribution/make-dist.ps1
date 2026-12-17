# 配布用 ZIP を4つ作る(部屋主・開発者用)
#
#   完全版:         bin\dist\TownOfHost-Wakaba-<版>.zip         (初めて入れる人向け。インストール.bat で BepInEx ごと入る)
#   アップデート用: bin\dist\TownOfHost-Wakaba-<版>-update.zip  (入れ替える人向け。アップデート.bat で dll だけ入れ替える)
#   手動導入用:     bin\dist\TownOfHost-Wakaba-<版>-manual.zip  (自分で導入できる人向け。中身を Among Us のフォルダにそのままコピー)
#   dll のみ:       bin\dist\TownOfHost-Wakaba-<版>-dll.zip     (自分で入れ替えられる人向け。dll だけ)
#
# 使い方(リポジトリのフォルダで):
#   powershell -NoProfile -ExecutionPolicy Bypass -File Tools\Distribution\make-dist.ps1
#
# 先に Release でビルドしておくこと(bin\Release\net6.0\TownOfHost-Wakaba.dll を使う)。
# BepInEx 一式は、-BaseZip で渡した完全版 ZIP(省略時は bin\dist にある最新の完全版)から取り出す。
# 取り出すのは決まったファイル(winhttp.dll など・BepInEx\core・dotnet)だけで、
# 設定ファイルやログ、TOH_WAKABA_DATA(Discord の Bot トークンなど)は入らない。

param(
    [string]$BaseZip,
    [string]$OutDir
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem

$repo = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$here = $PSScriptRoot
if (-not $OutDir) { $OutDir = Join-Path $repo 'bin\dist' }
New-Item -ItemType Directory -Path $OutDir -Force | Out-Null

# 版
$main = Get-Content -LiteralPath (Join-Path $repo 'main.cs') -Raw -Encoding UTF8
$m = [regex]::Match($main, 'PluginShowVersion\s*=\s*"([^"]+)"')
if (-not $m.Success) { throw 'main.cs から版が読み取れません' }
$version = $m.Groups[1].Value

# Mod 本体
$dll = Join-Path $repo 'bin\Release\net6.0\TownOfHost-Wakaba.dll'
if (-not (Test-Path -LiteralPath $dll)) { throw "先に Release でビルドしてください: $dll" }

# BepInEx 一式の元になる完全版 ZIP
if (-not $BaseZip) {
    $BaseZip = Get-ChildItem -LiteralPath $OutDir -Filter 'TownOfHost-Wakaba-*.zip' |
        Where-Object { $_.Name -notlike '*-update.zip' -and $_.Name -notlike '*-dll.zip' } |
        Sort-Object LastWriteTime -Descending |
        ForEach-Object {
            $z = [System.IO.Compression.ZipFile]::OpenRead($_.FullName)
            try { if ($z.Entries | Where-Object { $_.FullName -match '(^|/)winhttp\.dll$' }) { $_.FullName } } finally { $z.Dispose() }
        } | Select-Object -First 1
    if (-not $BaseZip) { throw "BepInEx 一式の入った完全版 ZIP が $OutDir にありません。-BaseZip で指定してください" }
}
Write-Host "BepInEx 一式の元: $BaseZip"

$work = Join-Path ([System.IO.Path]::GetTempPath()) ('tohw-dist-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work | Out-Null
try {
    $base = Join-Path $work 'base'
    [System.IO.Compression.ZipFile]::ExtractToDirectory($BaseZip, $base)
    # 新しい形の ZIP(files フォルダの中にゲームのファイル)にも、古い形(ZIP の直下)にも対応する
    $baseFiles = if (Test-Path -LiteralPath (Join-Path $base 'files\winhttp.dll')) { Join-Path $base 'files' } else { $base }

    $full = Join-Path $work 'full'
    $payload = Join-Path $full 'files'
    New-Item -ItemType Directory -Path $payload -Force | Out-Null
    foreach ($name in @('winhttp.dll', 'doorstop_config.ini', '.doorstop_version', 'changelog.txt')) {
        $src = Join-Path $baseFiles $name
        if (Test-Path -LiteralPath $src) { Copy-Item -LiteralPath $src -Destination $payload }
        elseif ($name -in @('winhttp.dll', 'doorstop_config.ini')) { throw "元の ZIP に $name がありません" }
    }
    foreach ($sub in @('BepInEx\core', 'dotnet')) {
        $src = Join-Path $baseFiles $sub
        if (-not (Test-Path -LiteralPath $src)) { throw "元の ZIP に $sub がありません" }
        $dst = Join-Path $payload $sub
        New-Item -ItemType Directory -Path (Split-Path -Parent $dst) -Force | Out-Null
        Copy-Item -LiteralPath $src -Destination $dst -Recurse
    }
    New-Item -ItemType Directory -Path (Join-Path $payload 'BepInEx\plugins') -Force | Out-Null
    Copy-Item -LiteralPath $dll -Destination (Join-Path $payload 'BepInEx\plugins')

    $utf8Bom = New-Object System.Text.UTF8Encoding($true)
    $sjis = [System.Text.Encoding]::GetEncoding(932)
    function Write-Text([string]$path, [string]$text, [System.Text.Encoding]$encoding) {
        $dir = Split-Path -Parent $path
        if (-not (Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Path $dir -Force | Out-Null }
        $text = ($text -replace "`r`n", "`n") -replace "`n", "`r`n"
        [System.IO.File]::WriteAllText($path, $text, $encoding)
    }
    $setup = Get-Content -LiteralPath (Join-Path $here 'TOHW-Setup.ps1') -Raw -Encoding UTF8
    # bat はダブルクリックで動かすので、Windows の標準(Shift_JIS・CRLF)で書く
    $bat = @'
@echo off
if not exist "%~dp0setup\TOHW-Setup.ps1" (
  echo.
  echo  ZIP の中から直接実行しています。
  echo  ZIP を右クリック → 「すべて展開」で展開してから、
  echo  展開したフォルダの中の bat をダブルクリックしてください。
  echo.
  pause
  exit /b 1
)
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0setup\TOHW-Setup.ps1"
'@

    # 完全版
    Write-Text (Join-Path $full 'setup\TOHW-Setup.ps1') $setup $utf8Bom
    Write-Text (Join-Path $full 'インストール.bat') $bat $sjis
    Write-Text (Join-Path $full 'はじめにお読みください.txt') (Get-Content -LiteralPath (Join-Path $here 'readme-full.txt') -Raw -Encoding UTF8) $utf8Bom

    # アップデート用
    $update = Join-Path $work 'update'
    New-Item -ItemType Directory -Path $update | Out-Null
    Copy-Item -LiteralPath $dll -Destination $update
    Write-Text (Join-Path $update 'setup\TOHW-Setup.ps1') $setup $utf8Bom
    Write-Text (Join-Path $update 'アップデート.bat') $bat $sjis
    Write-Text (Join-Path $update 'はじめにお読みください.txt') (Get-Content -LiteralPath (Join-Path $here 'readme-update.txt') -Raw -Encoding UTF8) $utf8Bom

    # 手動導入用(ゲームのフォルダにそのままコピーする形)
    $manual = Join-Path $work 'manual'
    Copy-Item -LiteralPath $payload -Destination $manual -Recurse
    Write-Text (Join-Path $manual 'はじめにお読みください.txt') (Get-Content -LiteralPath (Join-Path $here 'readme-manual.txt') -Raw -Encoding UTF8) $utf8Bom

    # dll のみ
    $dllOnly = Join-Path $work 'dll'
    New-Item -ItemType Directory -Path $dllOnly | Out-Null
    Copy-Item -LiteralPath $dll -Destination $dllOnly
    Write-Text (Join-Path $dllOnly 'はじめにお読みください.txt') (Get-Content -LiteralPath (Join-Path $here 'readme-dll.txt') -Raw -Encoding UTF8) $utf8Bom

    $outputs = @()
    foreach ($pair in @(@($full, "TownOfHost-Wakaba-$version.zip"), @($update, "TownOfHost-Wakaba-$version-update.zip"),
            @($manual, "TownOfHost-Wakaba-$version-manual.zip"), @($dllOnly, "TownOfHost-Wakaba-$version-dll.zip"))) {
        $zip = Join-Path $OutDir $pair[1]
        if (Test-Path -LiteralPath $zip) { Remove-Item -LiteralPath $zip -Force }
        [System.IO.Compression.ZipFile]::CreateFromDirectory($pair[0], $zip, [System.IO.Compression.CompressionLevel]::Optimal, $false, [System.Text.Encoding]::UTF8)
        $outputs += $zip
    }

    # 入れてはいけないものが入っていないか確かめる
    foreach ($zip in $outputs) {
        $z = [System.IO.Compression.ZipFile]::OpenRead($zip)
        try {
            $bad = $z.Entries | Where-Object { $_.FullName -match 'TOH_WAKABA_DATA|DiscordAutoMute|WakabaPresets|BepInEx/config/|BepInEx/interop/|LogOutput' }
            if ($bad) { throw "$zip に入れてはいけないファイルがあります: $($bad.FullName -join ', ')" }
            Write-Host ("作成: {0}  ({1} 個, {2:N1} MB)" -f $zip, $z.Entries.Count, ((Get-Item -LiteralPath $zip).Length / 1MB))
        } finally { $z.Dispose() }
    }
} finally {
    Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue
}
