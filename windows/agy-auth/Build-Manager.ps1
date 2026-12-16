$ErrorActionPreference = 'Stop'
$fw = Join-Path $env:SystemRoot 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $fw 'csc.exe'
$wpf = Join-Path $fw 'WPF'
$src = Join-Path $PSScriptRoot 'AgyAuthManager.cs'
$creditsSrc = Join-Path $PSScriptRoot 'CloudCredits.cs'
$quotaSrc = Join-Path $PSScriptRoot 'SubscriptionQuotas.cs'
$updaterSrc = Join-Path $PSScriptRoot 'AppUpdater.cs'
$icon = Join-Path $PSScriptRoot 'ui\assets\agy-auth.ico'
$manifest = Join-Path $PSScriptRoot 'ui\assets\AgyAuthManager.manifest'
$binDir = Join-Path $PSScriptRoot 'bin'
New-Item -ItemType Directory -Path $binDir -Force | Out-Null
$target = Join-Path $binDir 'AgyAuthManager.exe'
$stage = Join-Path $binDir 'AgyAuthManager.next.exe'
$previous = Join-Path $binDir 'AgyAuthManager.previous.exe'

$argsList = @(
    '/nologo',
    '/target:winexe',
    '/platform:x64',
    '/optimize+',
    '/utf8output',
    '/reference:System.dll',
    '/reference:System.Core.dll',
    '/reference:System.IO.Compression.dll',
    '/reference:System.IO.Compression.FileSystem.dll',
    '/reference:System.Web.Extensions.dll',
    '/reference:System.Xaml.dll',
    ('/reference:' + (Join-Path $wpf 'PresentationFramework.dll')),
    ('/reference:' + (Join-Path $wpf 'PresentationCore.dll')),
    ('/reference:' + (Join-Path $wpf 'WindowsBase.dll')),
    ('/out:' + $stage)
)
if (Test-Path -LiteralPath $icon -PathType Leaf) { $argsList += ('/win32icon:' + $icon) }
if (Test-Path -LiteralPath $manifest -PathType Leaf) { $argsList += ('/win32manifest:' + $manifest) }
$argsList += $src
if (Test-Path -LiteralPath $creditsSrc -PathType Leaf) { $argsList += $creditsSrc }
if (Test-Path -LiteralPath $quotaSrc -PathType Leaf) { $argsList += $quotaSrc }
if (Test-Path -LiteralPath $updaterSrc -PathType Leaf) { $argsList += $updaterSrc }

& $compiler @argsList
if ($LASTEXITCODE -ne 0) { throw 'AgyAuthManager build failed.' }

foreach ($stale in @(Get-ChildItem -LiteralPath $binDir -Filter 'AgyAuthManager.old.*.exe' -File -ErrorAction SilentlyContinue)) {
    try { Remove-Item -LiteralPath $stale.FullName -Force -ErrorAction Stop } catch { }
}
if (Test-Path -LiteralPath $target -PathType Leaf) {
    try { Copy-Item -LiteralPath $target -Destination $previous -Force -ErrorAction Stop } catch { }
    try {
        Move-Item -LiteralPath $stage -Destination $target -Force -ErrorAction Stop
        Write-Output 'AGY_AUTH_MANAGER_BUILD_OK'
        return
    } catch {
        $aside = Join-Path $binDir ('AgyAuthManager.old.' + ([Guid]::NewGuid().ToString('N').Substring(0, 8)) + '.exe')
        Move-Item -LiteralPath $target -Destination $aside -Force -ErrorAction Stop
    }
}
Move-Item -LiteralPath $stage -Destination $target -Force -ErrorAction Stop
Write-Output 'AGY_AUTH_MANAGER_BUILD_OK'