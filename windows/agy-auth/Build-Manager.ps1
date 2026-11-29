$ErrorActionPreference = 'Stop'
$fw = Join-Path $env:SystemRoot 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $fw 'csc.exe'
$wpf = Join-Path $fw 'WPF'
$src = Join-Path $PSScriptRoot 'AgyAuthManager.cs'
$icon = Join-Path $PSScriptRoot 'ui\assets\agy-auth.ico'
$manifest = Join-Path $PSScriptRoot 'ui\assets\AgyAuthManager.manifest'
$target = Join-Path $PSScriptRoot 'bin\AgyAuthManager.exe'
$stage = Join-Path $PSScriptRoot 'bin\AgyAuthManager.next.exe'

$argsList = @(
    '/nologo',
    '/target:winexe',
    '/platform:x64',
    '/optimize+',
    '/utf8output',
    '/reference:System.dll',
    '/reference:System.Core.dll',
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

& $compiler @argsList
if ($LASTEXITCODE -ne 0) { throw 'AgyAuthManager build failed.' }
Move-Item -LiteralPath $stage -Destination $target -Force
Write-Output 'AGY_AUTH_MANAGER_BUILD_OK'
