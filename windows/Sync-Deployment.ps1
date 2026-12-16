[CmdletBinding()]
param(
    [string]$DeployRoot,
    [switch]$SkipShortcuts,
    [switch]$SkipSelfTest,
    [switch]$KeepPreviews
)

$ErrorActionPreference = 'Stop'
$srcWin = $PSScriptRoot
$srcAgy = Join-Path $srcWin 'agy-auth'
$srcLauncher = Join-Path $srcWin 'launcher'
$repoRoot = Split-Path -Parent $srcWin

if (!$DeployRoot) {
    $parentOfRepo = Split-Path -Parent $repoRoot
    if ((Split-Path -Leaf $repoRoot) -ieq 'source' -and (
        (Test-Path -LiteralPath (Join-Path $parentOfRepo 'settings.json') -PathType Leaf) -or
        (Test-Path -LiteralPath (Join-Path $parentOfRepo 'private') -PathType Container)
    )) {
        $DeployRoot = $parentOfRepo
    } else {
        $DeployRoot = $srcAgy
    }
}

$deployAgy = [IO.Path]::GetFullPath($DeployRoot)
$srcAgyFull = [IO.Path]::GetFullPath($srcAgy)
$isSplitDeploy = !($deployAgy.TrimEnd('\').Equals($srcAgyFull.TrimEnd('\'), [StringComparison]::OrdinalIgnoreCase))
$deployLauncher = [IO.Path]::GetFullPath((Join-Path $deployAgy '..\launcher'))

function Copy-FileIfChanged([string]$From, [string]$To) {
    if (!(Test-Path -LiteralPath $From -PathType Leaf)) { return $false }
    $dir = Split-Path -Parent $To
    if (!(Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Path $dir -Force | Out-Null }
    if (Test-Path -LiteralPath $To -PathType Leaf) {
        $h1 = (Get-FileHash -LiteralPath $From -Algorithm SHA256).Hash
        $h2 = (Get-FileHash -LiteralPath $To -Algorithm SHA256).Hash
        if ($h1 -eq $h2) { return $false }
    }
    Copy-Item -LiteralPath $From -Destination $To -Force
    return $true
}

if ($isSplitDeploy) {
    Write-Host "正在同步 Windows 界面、图标与脚本到部署目录：$deployAgy"
    $agyFiles = @(
        'AgyAuthManager.cs',
        'CloudCredits.cs',
        'SubscriptionQuotas.cs',
        'AppUpdater.cs',
        'Build-Manager.ps1',
        'Account-Manager.ps1',
        'Common.ps1',
        'Switch-Account.ps1',
        'Window-State.ps1',
        'Verify-Deployment.ps1',
        'Verify-WindowState.ps1',
        'Update-AgyAuth.ps1',
        '一键更新工具.cmd',
        '切回上个账号.cmd',
        '切换到Cloud赠金.cmd',
        '切换到Pro订阅.cmd',
        '打开账号管理.cmd'
    )
    foreach ($rel in $agyFiles) {
        $null = Copy-FileIfChanged (Join-Path $srcAgy $rel) (Join-Path $deployAgy $rel)
    }

    foreach ($xaml in @(Get-ChildItem -LiteralPath (Join-Path $srcAgy 'ui') -Filter '*.xaml' -File)) {
        $null = Copy-FileIfChanged $xaml.FullName (Join-Path (Join-Path $deployAgy 'ui') $xaml.Name)
    }
    $legacyNoteXaml = Join-Path $deployAgy 'ui\EditNote.xaml'
    if (Test-Path -LiteralPath $legacyNoteXaml -PathType Leaf) {
        Remove-Item -LiteralPath $legacyNoteXaml -Force
    }

    $srcAssetsDir = Join-Path $srcAgy 'ui\assets'
    if (Test-Path -LiteralPath $srcAssetsDir -PathType Container) {
        foreach ($asset in @(Get-ChildItem -LiteralPath $srcAssetsDir -File)) {
            $null = Copy-FileIfChanged $asset.FullName (Join-Path (Join-Path $deployAgy 'ui\assets') $asset.Name)
        }
    }

    Write-Host "正在同步无控制台启动器源码到：$deployLauncher"
    $launcherFiles = @(
        'AntigravityLauncher.cs',
        'Build-Launcher.ps1',
        'Verify-ProcessCompletion.cs',
        'Verify-QuietLaunch.ps1'
    )
    foreach ($rel in $launcherFiles) {
        $null = Copy-FileIfChanged (Join-Path $srcLauncher $rel) (Join-Path $deployLauncher $rel)
    }
}

# Non-destructively ensure minimizeToTray preference exists in settings.json without overwriting paths
$settingsPath = Join-Path $deployAgy 'settings.json'
if (Test-Path -LiteralPath $settingsPath -PathType Leaf) {
    try {
        $rawSettings = [IO.File]::ReadAllText($settingsPath, [Text.Encoding]::UTF8)
        $parsed = $rawSettings | ConvertFrom-Json
        if ($null -eq $parsed.PSObject.Properties['minimizeToTray']) {
            $parsed | Add-Member -NotePropertyName 'minimizeToTray' -NotePropertyValue $true
            [IO.File]::WriteAllText($settingsPath, ($parsed | ConvertTo-Json -Depth 5), (New-Object Text.UTF8Encoding($false)))
        }
    } catch { }
}

Write-Host '正在编译原生 WPF 账号管理器（bin\AgyAuthManager.exe）…'
& (Join-Path $deployAgy 'Build-Manager.ps1')
if ($LASTEXITCODE -ne 0) { throw '原生账号管理器编译失败。' }

if (Test-Path -LiteralPath (Join-Path $deployLauncher 'Build-Launcher.ps1') -PathType Leaf) {
    Write-Host '正在编译无控制台启动器（..\launcher\AntigravityLauncher.exe）…'
    & (Join-Path $deployLauncher 'Build-Launcher.ps1')
    if ($LASTEXITCODE -ne 0) { throw '启动器编译失败。' }
}

if ($isSplitDeploy) {
    try {
        $pkgPath = Join-Path $repoRoot 'package.json'
        $pkgVer = if (Test-Path -LiteralPath $pkgPath -PathType Leaf) { (Get-Content -LiteralPath $pkgPath -Raw | ConvertFrom-Json).version } else { '1.0.2' }
        $gitCmd = Get-Command git.exe -CommandType Application -ErrorAction SilentlyContinue
        $repoUrl = 'https://github.com/unisong/agy-auth.git'
        $headCommit = ''
        if ($gitCmd -and (Test-Path -LiteralPath (Join-Path $repoRoot '.git'))) {
            $rawUrl = @(& $gitCmd.Source -C $repoRoot remote get-url origin 2>$null)
            if ($LASTEXITCODE -eq 0 -and $rawUrl.Count -gt 0 -and $rawUrl[0]) { $repoUrl = $rawUrl[0].Trim() }
            $rawSha = @(& $gitCmd.Source -C $repoRoot rev-parse HEAD 2>$null)
            if ($LASTEXITCODE -eq 0 -and $rawSha.Count -gt 0 -and $rawSha[0]) { $headCommit = $rawSha[0].Trim() }
        }
        $cliExe = Join-Path $deployAgy 'bin\agy-auth.exe'
        $cliHash = if (Test-Path -LiteralPath $cliExe -PathType Leaf) { (Get-FileHash -LiteralPath $cliExe -Algorithm SHA256).Hash } else { '' }
        $manifest = [ordered]@{
            repository    = $repoUrl
            commit        = $headCommit
            version       = $pkgVer
            binary_sha256 = $cliHash
            updated_at    = [DateTimeOffset]::Now.ToString('o')
        }
        [IO.File]::WriteAllText((Join-Path $deployAgy 'deployment.json'), ($manifest | ConvertTo-Json), (New-Object Text.UTF8Encoding($false)))
    } catch {
    } finally {
        $global:LASTEXITCODE = 0
    }
}

if (!$SkipSelfTest) {
    Write-Host '正在运行新版账号管理界面自检…'
    & (Join-Path $deployAgy 'Account-Manager.ps1') -SelfTest
    if ($LASTEXITCODE -ne 0) { throw '账号管理界面自检未通过。' }
    if (!$KeepPreviews) {
        Get-ChildItem -LiteralPath $deployAgy -Filter 'ui-check*.png' -File -ErrorAction SilentlyContinue | Remove-Item -Force -ErrorAction SilentlyContinue
    }
}

if (!$SkipShortcuts) {
    $appIcon = Join-Path $deployAgy 'ui\assets\agy-auth.ico'
    $launcherExe = Join-Path $deployLauncher 'AntigravityLauncher.exe'
    if (Test-Path -LiteralPath $appIcon -PathType Leaf) {
        $iconLocation = $appIcon + ',0'
        $shell = New-Object -ComObject WScript.Shell
        $candidates = New-Object System.Collections.Generic.List[string]
        foreach ($f in @(Get-ChildItem -LiteralPath $deployAgy -Filter '*.lnk' -File -ErrorAction SilentlyContinue)) {
            $candidates.Add($f.FullName)
        }
        $quickDir = Join-Path $deployAgy '快捷切号'
        if (Test-Path -LiteralPath $quickDir -PathType Container) {
            foreach ($f in @(Get-ChildItem -LiteralPath $quickDir -Filter '*.lnk' -File -ErrorAction SilentlyContinue)) {
                $candidates.Add($f.FullName)
            }
        }
        $desktopDir = [Environment]::GetFolderPath('Desktop')
        if ($desktopDir -and (Test-Path -LiteralPath $desktopDir -PathType Container)) {
            foreach ($f in @(Get-ChildItem -LiteralPath $desktopDir -Filter '*.lnk' -File -ErrorAction SilentlyContinue)) {
                $candidates.Add($f.FullName)
            }
        }
        $updatedCount = 0
        foreach ($lnk in $candidates) {
            try {
                $sc = $shell.CreateShortcut($lnk)
                if ($sc.TargetPath -and $sc.TargetPath.Equals($launcherExe, [StringComparison]::OrdinalIgnoreCase)) {
                    if ($sc.IconLocation -ne $iconLocation) {
                        $sc.IconLocation = $iconLocation
                        $sc.Save()
                        $updatedCount++
                    }
                }
            } catch { }
        }
        if ($updatedCount -gt 0) {
            Write-Host "已更新 $updatedCount 个快捷方式图标为新版专属图标。"
            try {
                if (!('SyncShellIconNotify' -as [type])) {
                    Add-Type -TypeDefinition 'using System; using System.Runtime.InteropServices; public static class SyncShellIconNotify { [DllImport("shell32.dll")] public static extern void SHChangeNotify(int wEventId, int uFlags, IntPtr dwItem1, IntPtr dwItem2); }' -ErrorAction Stop
                }
                [SyncShellIconNotify]::SHChangeNotify(0x08000000, 0x0000, [IntPtr]::Zero, [IntPtr]::Zero)
            } catch { }
        }
    }
}

$runningMgr = @(Get-Process -Name 'AgyAuthManager' -ErrorAction SilentlyContinue)
if ($runningMgr.Count -gt 0) {
    Write-Host '提示：检测到账号管理窗口正在运行，关闭（或从系统托盘右键退出）后重新打开即可使用新版本。'
}

$global:LASTEXITCODE = 0
Write-Output 'WINDOWS_DEPLOYMENT_SYNC_OK'
