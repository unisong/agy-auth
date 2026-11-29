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
if (Test-Path -LiteralPath $target) {
    try { Copy-Item -LiteralPath $target -Destination $previous -Force } catch { }
}
Move-Item -LiteralPath $stage -Destination $target -Force
Write-Output 'WINDOWLESS_LAUNCHER_BUILD_OK'
