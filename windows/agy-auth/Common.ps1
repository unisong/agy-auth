$ErrorActionPreference = 'Stop'
$script:DeploymentRoot = $PSScriptRoot
$script:SourceRoot = Join-Path $PSScriptRoot 'source'
if (!(Test-Path -LiteralPath (Join-Path $script:SourceRoot 'go.mod'))) { $script:SourceRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..')) }
$settingsFile = Join-Path $PSScriptRoot 'settings.json'
if (Test-Path -LiteralPath $settingsFile -PathType Leaf) {
    $script:Settings = Get-Content -LiteralPath $settingsFile -Raw -Encoding UTF8 | ConvertFrom-Json
} else {
    $script:Settings = [pscustomobject]@{ agyBinary = ''; desktopBinary = ''; minimizeToTray = $true }
}
$script:AuthBinary = Join-Path $PSScriptRoot 'bin\agy-auth.exe'
$env:AGY_AUTH_HOME = Join-Path $PSScriptRoot 'private\accounts'
$env:AGY_AUTH_AGY_PATH = $script:Settings.agyBinary
$env:AGY_DESKTOP_BIN = $script:Settings.desktopBinary
$env:AGY_AUTH_NO_UPDATE_CHECK = '1'

function ConvertTo-NativeArgument([string]$Value) {
    '"' + [regex]::Replace([regex]::Replace($Value, '(\\*)"', '$1$1\"'), '(\\+)$', '$1$1') + '"'
}

function New-AuthProcess {
    param([string[]]$Arguments, [hashtable]$Environment = @{})
    $processInfo = New-Object Diagnostics.ProcessStartInfo
    $processInfo.FileName = $script:AuthBinary
    $processInfo.Arguments = (@('--json') + $Arguments | ForEach-Object { ConvertTo-NativeArgument $_ }) -join ' '
    $processInfo.WorkingDirectory = $script:DeploymentRoot
    $processInfo.UseShellExecute = $false
    $processInfo.CreateNoWindow = $true
    $processInfo.RedirectStandardOutput = $true
    $processInfo.RedirectStandardError = $true
    $processInfo.RedirectStandardInput = $true
    $processInfo.StandardOutputEncoding = New-Object Text.UTF8Encoding($false)
    $processInfo.StandardErrorEncoding = New-Object Text.UTF8Encoding($false)
    foreach ($entry in $Environment.GetEnumerator()) { $processInfo.EnvironmentVariables[$entry.Key] = $entry.Value }
    $process = New-Object Diagnostics.Process
    $process.StartInfo = $processInfo
    if (!$process.Start()) { throw '无法启动 agy-auth。' }
    return $process
}

function Invoke-AuthJson {
    param([string[]]$Arguments, [hashtable]$Environment = @{})
    $process = New-AuthProcess -Arguments $Arguments -Environment $Environment
    try {
        $outputTask = $process.StandardOutput.ReadToEndAsync()
        $errorTask = $process.StandardError.ReadToEndAsync()
        if (!$process.WaitForExit(60000)) {
            $process.Kill()
            throw '操作超时。若刚才正在切号，请刷新列表并核对客户端状态。'
        }
        $output = $outputTask.GetAwaiter().GetResult()
        $null = $errorTask.GetAwaiter().GetResult()
        try { $envelope = $output | ConvertFrom-Json } catch { throw 'agy-auth 未返回可识别的结果。请运行一键更新或检查客户端路径。' }
        if ($process.ExitCode -ne 0 -or $envelope.error) {
            throw ($envelope.error.message + "`r`n" + $envelope.error.hint)
        }
        return $envelope.data
    } finally { $process.Dispose() }
}

function Get-AuthAccounts {
    Invoke-AuthJson -Arguments @('list', '--no-sync', '--no-usage')
}

function Get-AliasValidationMessage([string]$Alias) {
    if ($Alias -notmatch '\A[\p{L}0-9][\p{L}0-9_.-]*\z' -or $Alias -match '\A[0-9]+\z') {
        return '别名以字母、汉字或数字开头，可包含点、下划线和短横线；不能是纯数字。'
    }
    if ([Text.Encoding]::UTF8.GetByteCount($Alias) -gt 32) { return '别名不能超过 32 个 UTF-8 字节（一般汉字每个占 3 字节）。' }
}

function Set-SavedProfileAlias {
    param([Parameter(Mandatory=$true)][string]$ProfileId, [Parameter(Mandatory=$true)][string]$Alias, [hashtable]$Environment = @{})
    $data = Invoke-AuthJson -Arguments @('list', '--no-sync', '--no-usage') -Environment $Environment
    $saved = @($data.accounts | Where-Object { $_.stored -and $_.id -ceq $ProfileId })
    if ($saved.Count -ne 1) { throw '该配置已不存在或未保存，请刷新列表。' }
    if (@($data.accounts | Where-Object { $_.id -cne $ProfileId -and $_.alias -eq $Alias }).Count) { throw '此别名已被其他配置使用。' }
    $result = Invoke-AuthJson -Arguments @('alias','set',$ProfileId,$Alias) -Environment $Environment
    if ($result.id -cne $ProfileId -or $result.alias -cne $Alias) { throw '别名修改结果与目标配置不一致，请刷新列表。' }
}

function Resolve-AuthProfile([string]$Profile) {
    $data = Get-AuthAccounts
    $matches = @($data.accounts | Where-Object { $_.id -eq $Profile -or $_.alias -eq $Profile })
    if ($matches.Count -ne 1) { throw "没有找到唯一的配置：$Profile。请在账号管理窗口添加账号或设置别名。" }
    return $matches[0]
}

function Remove-SavedProfile {
    param([Parameter(Mandatory=$true)][string]$ProfileId, [hashtable]$Environment = @{})
    $data = Invoke-AuthJson -Arguments @('list', '--no-sync', '--no-usage') -Environment $Environment
    $saved = @($data.accounts | Where-Object { $_.id -ceq $ProfileId -and $_.stored })
    if ($saved.Count -ne 1) { throw '该配置已不存在或未保存，请刷新列表后重试。' }
    # The GUI has already confirmed this specific ID. Never use --all or --logout.
    $result = Invoke-AuthJson -Arguments @('remove', '--yes', $ProfileId) -Environment $Environment
    if ($result.logged_out -or @($result.removed).Count -ne 1 -or $result.removed[0].id -cne $ProfileId) {
        throw '删除结果与目标配置不一致，请刷新列表核对。'
    }
    return $result
}

function Start-OfficialDesktop {
    if (!(Test-Path -LiteralPath $script:Settings.desktopBinary -PathType Leaf)) { throw '未找到 Antigravity 客户端，请修改 settings.json 中的 desktopBinary。' }
    Start-Process -FilePath $script:Settings.desktopBinary -ArgumentList '--remote-debugging-port=0'
}

function Switch-AuthProfile([string]$Profile) {
    if ($Profile -ne '-') { $null = Resolve-AuthProfile $Profile }
    $result = Invoke-AuthJson -Arguments @('switch', '--target=all', '--close-desktop', $Profile)
    if (!$result.cli_switched -or !$result.desktop_switched) {
        throw '凭据可能已更新，但客户端同步没有完整完成。请刷新列表并核对状态，勿连续重复切换。'
    }
    $current = (Get-AuthAccounts).current
    if (!$current -or $current.id -ne $result.account.id) { throw '切换后核对的账号与目标配置不一致。' }
    Start-OfficialDesktop
    return $result.account
}

function Remove-LoginWorkspace([string]$Path) {
    $allowed = [IO.Path]::GetFullPath((Join-Path $script:DeploymentRoot 'private\login')) + [IO.Path]::DirectorySeparatorChar
    $resolved = [IO.Path]::GetFullPath($Path)
    if (!$resolved.StartsWith($allowed, [StringComparison]::OrdinalIgnoreCase)) { throw '拒绝清理登录目录以外的路径。' }
    if (Test-Path -LiteralPath $resolved) { Remove-Item -LiteralPath $resolved -Recurse -Force }
}
