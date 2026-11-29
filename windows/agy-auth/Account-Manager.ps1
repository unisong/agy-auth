[CmdletBinding()]
param([switch]$SelfTest)

$ErrorActionPreference = 'Stop'
$nativeExe = Join-Path $PSScriptRoot 'bin\AgyAuthManager.exe'
if (!(Test-Path -LiteralPath $nativeExe -PathType Leaf)) {
    & (Join-Path $PSScriptRoot 'Build-Manager.ps1') | Out-Null
}
if ($SelfTest) {
    $psi = New-Object Diagnostics.ProcessStartInfo
    $psi.FileName = $nativeExe
    $psi.Arguments = '--self-test'
    $psi.WorkingDirectory = $PSScriptRoot
    $psi.UseShellExecute = $false
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    $psi.StandardOutputEncoding = New-Object Text.UTF8Encoding($false)
    $psi.StandardErrorEncoding = New-Object Text.UTF8Encoding($false)
    $proc = [Diagnostics.Process]::Start($psi)
    $stdout = $proc.StandardOutput.ReadToEnd()
    $stderr = $proc.StandardError.ReadToEnd()
    $proc.WaitForExit()
    if ($stdout) { Write-Output $stdout.TrimEnd() }
    if ($stderr) { [Console]::Error.WriteLine($stderr.TrimEnd()) }
    if ($proc.ExitCode -ne 0) { throw "账号管理界面自检失败（退出码：$($proc.ExitCode)）。" }
    return
}
Start-Process -FilePath $nativeExe -WorkingDirectory $PSScriptRoot