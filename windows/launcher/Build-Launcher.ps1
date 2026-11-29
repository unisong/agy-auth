$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:SystemRoot 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$target = Join-Path $PSScriptRoot 'AntigravityLauncher.exe'
$stage = Join-Path $PSScriptRoot 'AntigravityLauncher.next.exe'
$previous = Join-Path $PSScriptRoot 'AntigravityLauncher.previous.exe'
$icon = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\agy-auth\ui\assets\agy-auth.ico'))

$argsList = @(
    '/nologo',
    '/target:winexe',
    '/platform:x64',
    '/optimize+',
    '/reference:System.Windows.Forms.dll',
    '/reference:System.Drawing.dll',
    "/out:$stage"
)
if (Test-Path -LiteralPath $icon -PathType Leaf) { $argsList += "/win32icon:$icon" }
$argsList += (Join-Path $PSScriptRoot 'AntigravityLauncher.cs')

& $compiler @argsList
if ($LASTEXITCODE -ne 0) { throw 'Launcher build failed.' }

foreach ($stale in @(Get-ChildItem -LiteralPath $PSScriptRoot -Filter 'AntigravityLauncher.old.*.exe' -File -ErrorAction SilentlyContinue)) {
    try { Remove-Item -LiteralPath $stale.FullName -Force -ErrorAction Stop } catch { }
}
if (Test-Path -LiteralPath $target -PathType Leaf) {
    try { Copy-Item -LiteralPath $target -Destination $previous -Force -ErrorAction Stop } catch { }
    try {
        Move-Item -LiteralPath $stage -Destination $target -Force -ErrorAction Stop
        Write-Output 'WINDOWLESS_LAUNCHER_BUILD_OK'
        return
    } catch {
        $aside = Join-Path $PSScriptRoot ('AntigravityLauncher.old.' + ([Guid]::NewGuid().ToString('N').Substring(0, 8)) + '.exe')
        Move-Item -LiteralPath $target -Destination $aside -Force -ErrorAction Stop
    }
}
Move-Item -LiteralPath $stage -Destination $target -Force -ErrorAction Stop
Write-Output 'WINDOWLESS_LAUNCHER_BUILD_OK'