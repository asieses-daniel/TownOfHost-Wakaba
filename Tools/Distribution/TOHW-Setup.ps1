# Town Of Host-Wakaba かんたんセットアップ
#
# 配布用 ZIP の「インストール.bat」「アップデート.bat」から呼ばれる。
# - 完全版 ZIP(files フォルダがある): BepInEx ごと Among Us のフォルダに入れる
# - アップデート用 ZIP(TownOfHost-Wakaba.dll だけ): 入っている Mod の dll だけを入れ替える
# Among Us のフォルダは Steam / Epic Games から自動で探し、見つからなければフォルダを選んでもらう。

param(
    # Among Us のフォルダ(管理者として起動し直すときに引き継ぐ)
    [string]$GameDir,
    # 確認を省く(管理者として起動し直したとき・動作確認用)
    [switch]$Yes,
    # 見つかった Among Us のフォルダを表示するだけ(調査用)
    [switch]$ListGames
)

$ErrorActionPreference = 'Stop'
try { $Host.UI.RawUI.WindowTitle = 'Town Of Host-Wakaba セットアップ' } catch { }

$PluginName = 'TownOfHost-Wakaba.dll'
$ExeName = 'Among Us.exe'
$ZipRoot = Split-Path -Parent $PSScriptRoot
$PayloadDir = Join-Path $ZipRoot 'files'
$UpdateDll = Join-Path $ZipRoot $PluginName

function Write-Title([string]$text) {
    Write-Host ''
    Write-Host "■ $text" -ForegroundColor Cyan
}
function Write-Ok([string]$text) { Write-Host "  $text" -ForegroundColor Green }
function Write-Warn([string]$text) { Write-Host "  $text" -ForegroundColor Yellow }
function Write-Err([string]$text) { Write-Host "  $text" -ForegroundColor Red }

function Exit-Setup([int]$code) {
    if (-not $Yes) {
        Write-Host ''
        Read-Host 'Enter キーを押すと閉じます' | Out-Null
    }
    exit $code
}

function Read-YesNo([string]$question) {
    if ($Yes) { return $true }
    while ($true) {
        $answer = (Read-Host "$question (Y = はい / N = いいえ)").Trim().ToLower()
        if ($answer -in @('y', 'yes', 'はい', 'ｙ')) { return $true }
        if ($answer -in @('n', 'no', 'いいえ', 'ｎ')) { return $false }
        Write-Warn 'Y か N を入力して Enter キーを押してください。'
    }
}

# ---------------------------------------------------------------------------
# Among Us のフォルダを探す
# ---------------------------------------------------------------------------

function Get-SteamLibraries {
    $steamRoots = @()
    foreach ($key in @(
            @{ Path = 'HKCU:\Software\Valve\Steam'; Name = 'SteamPath' },
            @{ Path = 'HKLM:\SOFTWARE\WOW6432Node\Valve\Steam'; Name = 'InstallPath' },
            @{ Path = 'HKLM:\SOFTWARE\Valve\Steam'; Name = 'InstallPath' })) {
        try {
            $value = (Get-ItemProperty -Path $key.Path -Name $key.Name -ErrorAction Stop).($key.Name)
            if ($value) { $steamRoots += ($value -replace '/', '\') }
        } catch { }
    }
    $steamRoots += "${env:ProgramFiles(x86)}\Steam"
    $libraries = @()
    foreach ($root in $steamRoots | Select-Object -Unique) {
        if (-not (Test-Path -LiteralPath $root)) { continue }
        $libraries += $root
        $vdf = Join-Path $root 'steamapps\libraryfolders.vdf'
        if (Test-Path -LiteralPath $vdf) {
            $text = Get-Content -LiteralPath $vdf -Raw -Encoding UTF8
            foreach ($m in [regex]::Matches($text, '"path"\s+"([^"]+)"')) {
                $libraries += ($m.Groups[1].Value -replace '\\\\', '\')
            }
        }
    }
    return $libraries | Select-Object -Unique
}

function Find-AmongUs {
    $found = New-Object System.Collections.Generic.List[object]
    $add = {
        param($dir, $kind)
        if (-not $dir) { return }
        $dir = $dir.TrimEnd('\')
        if (-not (Test-Path -LiteralPath (Join-Path $dir $ExeName))) { return }
        $full = (Resolve-Path -LiteralPath $dir).Path
        if ($found | Where-Object { $_.Path -eq $full }) { return }
        $found.Add([pscustomobject]@{ Path = $full; Kind = $kind })
    }

    foreach ($lib in Get-SteamLibraries) {
        & $add (Join-Path $lib 'steamapps\common\Among Us') 'Steam'
    }

    $manifests = Join-Path $env:ProgramData 'Epic\EpicGamesLauncher\Data\Manifests'
    if (Test-Path -LiteralPath $manifests) {
        foreach ($item in Get-ChildItem -LiteralPath $manifests -Filter '*.item' -ErrorAction SilentlyContinue) {
            try {
                $json = Get-Content -LiteralPath $item.FullName -Raw -Encoding UTF8 | ConvertFrom-Json
                if ($json.DisplayName -like 'Among Us*' -or ($json.InstallLocation -and (Split-Path -Leaf $json.InstallLocation) -like 'AmongUs*')) {
                    & $add $json.InstallLocation 'Epic Games'
                }
            } catch { }
        }
    }
    foreach ($dir in @("$env:ProgramFiles\Epic Games\AmongUs", "${env:ProgramFiles(x86)}\Epic Games\AmongUs")) {
        & $add $dir 'Epic Games'
    }
    return , $found
}

function Select-FolderDialog {
    Add-Type -AssemblyName System.Windows.Forms
    $owner = New-Object System.Windows.Forms.Form
    $owner.TopMost = $true
    $dialog = New-Object System.Windows.Forms.FolderBrowserDialog
    $dialog.Description = "Among Us のフォルダ(「$ExeName」があるフォルダ)を選んでください"
    $dialog.ShowNewFolderButton = $false
    try {
        if ($dialog.ShowDialog($owner) -eq [System.Windows.Forms.DialogResult]::OK) { return $dialog.SelectedPath }
    } finally {
        $owner.Dispose()
    }
    return $null
}

function Resolve-GameDir {
    if ($GameDir) {
        if (Test-Path -LiteralPath (Join-Path $GameDir $ExeName)) { return (Resolve-Path -LiteralPath $GameDir).Path }
        Write-Err "「$GameDir」に $ExeName が見つかりません。"
        Exit-Setup 1
    }

    Write-Title 'Among Us のフォルダを探しています'
    $games = Find-AmongUs
    if ($games.Count -eq 1) {
        Write-Ok "見つかりました($($games[0].Kind) 版): $($games[0].Path)"
        if (Read-YesNo 'このフォルダに入れてよいですか？') { return $games[0].Path }
    } elseif ($games.Count -gt 1) {
        Write-Ok '複数見つかりました。'
        for ($i = 0; $i -lt $games.Count; $i++) {
            Write-Host ("    {0}. ({1} 版) {2}" -f ($i + 1), $games[$i].Kind, $games[$i].Path)
        }
        while ($true) {
            $answer = (Read-Host "入れる先の番号を入力してください(ほかのフォルダを選ぶときは 0)").Trim()
            $n = 0
            if ([int]::TryParse($answer, [ref]$n)) {
                if ($n -ge 1 -and $n -le $games.Count) { return $games[$n - 1].Path }
                if ($n -eq 0) { break }
            }
            Write-Warn '一覧の番号を入力してください。'
        }
    } else {
        Write-Warn '自動では見つかりませんでした。'
    }

    while ($true) {
        Write-Host '  フォルダを選ぶ画面を開きます。Among Us のフォルダを選んでください。'
        Write-Host '  (Steam 版: Steam のライブラリで Among Us を右クリック →「管理」→「ローカルファイルを閲覧」で開くフォルダ)'
        $picked = Select-FolderDialog
        if (-not $picked) {
            Write-Err 'フォルダが選ばれなかったので、中止しました。'
            Exit-Setup 1
        }
        if (Test-Path -LiteralPath (Join-Path $picked $ExeName)) { return $picked }
        Write-Warn "そのフォルダには $ExeName がありません。もう一度選んでください。"
    }
}

# ---------------------------------------------------------------------------
# 入れる前の準備
# ---------------------------------------------------------------------------

function Wait-GameClosed {
    if (-not (Get-Process -Name 'Among Us' -ErrorAction SilentlyContinue)) { return }
    Write-Title 'Among Us が起動しています'
    Write-Warn 'Among Us を終了してください。終了すると自動で続きます。'
    while (Get-Process -Name 'Among Us' -ErrorAction SilentlyContinue) { Start-Sleep -Seconds 1 }
    Start-Sleep -Seconds 2
}

function Test-Writable([string]$dir) {
    $probe = Join-Path $dir ('.tohw_write_test_' + [guid]::NewGuid().ToString('N'))
    try {
        [System.IO.File]::WriteAllText($probe, 'test')
        Remove-Item -LiteralPath $probe -Force
        return $true
    } catch {
        return $false
    }
}

function Restart-AsAdmin([string]$dir) {
    Write-Warn 'このフォルダに書き込むには管理者の許可が必要です。許可を求める画面が出たら「はい」を押してください。'
    $arguments = "-NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`" -GameDir `"$dir`" -Yes"
    try {
        $p = Start-Process -FilePath 'powershell.exe' -ArgumentList $arguments -Verb RunAs -Wait -PassThru
        if ($p.ExitCode -eq 0) { Write-Ok '管理者として入れ終わりました。' }
        else { Write-Err '管理者としての処理がうまくいきませんでした。' }
        Exit-Setup $p.ExitCode
    } catch {
        Write-Err '管理者の許可が得られなかったので、中止しました。'
        Exit-Setup 1
    }
}

function Get-Stamp { (Get-Date).ToString('yyyyMMdd_HHmmss') }

function Unblock-Quietly([string]$path) {
    try { Unblock-File -LiteralPath $path -ErrorAction Stop } catch { }
}

# ---------------------------------------------------------------------------
# 完全版のインストール
# ---------------------------------------------------------------------------

function Install-Full([string]$dir) {
    $plugins = Join-Path $dir 'BepInEx\plugins'

    # ほかの Mod の dll は一緒に動かないことが多いので、Among Us のフォルダの外ではなく TOHW_backup へよける
    if (Test-Path -LiteralPath $plugins) {
        $others = Get-ChildItem -LiteralPath $plugins -Recurse -File -Filter '*.dll' -ErrorAction SilentlyContinue |
            Where-Object { $_.Name -ne $PluginName }
        if ($others) {
            $backup = Join-Path $dir ("TOHW_backup\plugins_" + (Get-Stamp))
            New-Item -ItemType Directory -Path $backup -Force | Out-Null
            foreach ($f in $others) { Move-Item -LiteralPath $f.FullName -Destination (Join-Path $backup $f.Name) -Force }
            Write-Warn "ほかの Mod のファイル($($others.Count) 個)を、次のフォルダへよけました:"
            Write-Warn "  $backup"
        }
    }

    # BepInEx の中身が違う版なら、前の版が作った変換済みファイルを消して作り直させる(起動しないのを防ぐ)
    $oldCore = Join-Path $dir 'BepInEx\core\BepInEx.Core.dll'
    $newCore = Join-Path $PayloadDir 'BepInEx\core\BepInEx.Core.dll'
    if ((Test-Path -LiteralPath $oldCore) -and (Test-Path -LiteralPath $newCore) -and
        (Get-FileHash -LiteralPath $oldCore).Hash -ne (Get-FileHash -LiteralPath $newCore).Hash) {
        foreach ($sub in @('interop', 'cache', 'unity-libs')) {
            $p = Join-Path $dir "BepInEx\$sub"
            if (Test-Path -LiteralPath $p) { Remove-Item -LiteralPath $p -Recurse -Force }
        }
        Write-Warn '前に入っていた BepInEx と版が違うので、次の起動時に作り直します(数分かかります)。'
    }

    $files = Get-ChildItem -LiteralPath $PayloadDir -Recurse -File -Force
    $i = 0
    foreach ($f in $files) {
        $i++
        $relative = $f.FullName.Substring($PayloadDir.Length).TrimStart('\')
        $target = Join-Path $dir $relative
        $targetDir = Split-Path -Parent $target
        if (-not (Test-Path -LiteralPath $targetDir)) { New-Item -ItemType Directory -Path $targetDir -Force | Out-Null }
        Copy-Item -LiteralPath $f.FullName -Destination $target -Force
        Unblock-Quietly $target
        if ($i % 20 -eq 0 -or $i -eq $files.Count) {
            Write-Progress -Activity 'ファイルをコピーしています' -Status "$i / $($files.Count)" -PercentComplete ($i * 100 / $files.Count)
        }
    }
    Write-Progress -Activity 'ファイルをコピーしています' -Completed
    Write-Ok "ファイルを $($files.Count) 個コピーしました。"
}

# ---------------------------------------------------------------------------
# dll だけの入れ替え
# ---------------------------------------------------------------------------

function Update-Dll([string]$dir) {
    $core = Join-Path $dir 'BepInEx\core'
    if (-not (Test-Path -LiteralPath $core) -or -not (Test-Path -LiteralPath (Join-Path $dir 'winhttp.dll'))) {
        Write-Err 'このフォルダには、まだ Mod(BepInEx)が入っていません。'
        Write-Err '先に完全版の ZIP(「インストール.bat」が入っているもの)でインストールしてください。'
        Exit-Setup 1
    }
    $plugins = Join-Path $dir 'BepInEx\plugins'
    if (-not (Test-Path -LiteralPath $plugins)) { New-Item -ItemType Directory -Path $plugins -Force | Out-Null }
    $target = Join-Path $plugins $PluginName

    if (Test-Path -LiteralPath $target) {
        if ((Get-FileHash -LiteralPath $target).Hash -eq (Get-FileHash -LiteralPath $UpdateDll).Hash) {
            Write-Ok 'すでに同じ版が入っています。入れ替える必要はありません。'
            return
        }
        # 前の dll は BepInEx が読み込まない場所(plugins の外)へ取っておく。古いものは3つまで残す
        $backupDir = Join-Path $dir 'TOHW_backup'
        New-Item -ItemType Directory -Path $backupDir -Force | Out-Null
        $backup = Join-Path $backupDir ("TownOfHost-Wakaba_" + (Get-Stamp) + '.dll')
        Copy-Item -LiteralPath $target -Destination $backup -Force
        Get-ChildItem -LiteralPath $backupDir -Filter 'TownOfHost-Wakaba_*.dll' |
            Sort-Object Name -Descending | Select-Object -Skip 3 | Remove-Item -Force
        Write-Ok "前の版を取っておきました: $backup"
    }

    Copy-Item -LiteralPath $UpdateDll -Destination $target -Force
    Unblock-Quietly $target
    if ((Get-FileHash -LiteralPath $target).Hash -ne (Get-FileHash -LiteralPath $UpdateDll).Hash) {
        Write-Err 'ファイルの入れ替えに失敗しました。Among Us が終了しているか確かめて、もう一度実行してください。'
        Exit-Setup 1
    }
    Write-Ok 'Mod のファイルを入れ替えました。'
}

# ---------------------------------------------------------------------------
# 本体
# ---------------------------------------------------------------------------

if ($ListGames) {
    foreach ($g in Find-AmongUs) { Write-Host "$($g.Kind)`t$($g.Path)" }
    exit 0
}

if (Test-Path -LiteralPath (Join-Path $PayloadDir 'winhttp.dll')) {
    $mode = 'Full'
    $modeName = 'インストール'
} elseif (Test-Path -LiteralPath $UpdateDll) {
    $mode = 'Update'
    $modeName = 'アップデート'
} else {
    Write-Err '入れるファイルが見つかりません。'
    Write-Err 'ZIP を右クリック →「すべて展開」で展開してから、展開したフォルダの中の bat を実行してください。'
    Exit-Setup 1
}

Write-Host '============================================================'
Write-Host "  Town Of Host-Wakaba  $modeName"
Write-Host '============================================================'

try {
    $dir = Resolve-GameDir
    Wait-GameClosed
    if (-not (Test-Writable $dir)) { Restart-AsAdmin $dir }

    Write-Title "$modeName しています"
    if ($mode -eq 'Full') { Install-Full $dir } else { Update-Dll $dir }

    Write-Title '完了しました'
    Write-Ok 'いつもどおり Among Us を起動してください。'
    if ($mode -eq 'Full') {
        Write-Ok '初回だけ、起動までに数分かかります(黒い画面や反応がない状態が続きます)。そのまま待ってください。'
    }
    Write-Ok 'タイトル画面の右上に「Town Of Host-Wakaba」と出ていれば成功です。'
    Exit-Setup 0
} catch {
    Write-Host ''
    Write-Err "エラーが起きたので中止しました: $($_.Exception.Message)"
    Write-Err 'Among Us を終了してから、もう一度実行してください。直らないときは、この画面を撮影して部屋主に送ってください。'
    Exit-Setup 1
}
