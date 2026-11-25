param([string]$OutputDirectory = (Join-Path $PSScriptRoot 'build\library'))
$ErrorActionPreference = 'Stop'
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
if (-not (Test-Path -LiteralPath (Join-Path $framework 'csc.exe'))) { throw 'The Windows .NET Framework C# compiler was not found.' }
$wpf = Join-Path $framework 'WPF'
$out = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory)
New-Item -ItemType Directory -Force -Path $out | Out-Null
$sources = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'src') -Filter '*.cs' | ForEach-Object FullName)
$exe = Join-Path $out 'NumDeckStudio.exe'
$xaml = Join-Path $PSScriptRoot 'src\MainWindow.xaml'
$manifest = Join-Path $PSScriptRoot 'src\NumDeck.manifest'
$icons = Join-Path $PSScriptRoot 'assets\material-icons'
$svgResources = @(Get-ChildItem -LiteralPath $icons -Filter '*.svg' | ForEach-Object { '/resource:' + $_.FullName + ',NumDeck.Material.' + $_.Name })
$license = Join-Path $icons 'LICENSE'
$wpfRefs = @('WindowsBase.dll','PresentationCore.dll','PresentationFramework.dll') | ForEach-Object { '/reference:' + (Join-Path $wpf $_) }
& (Join-Path $framework 'csc.exe') /nologo /target:winexe /optimize+ /codepage:65001 "/out:$exe" "/win32manifest:$manifest" "/resource:$xaml,NumDeck.MainWindow.xaml" "/resource:$license,NumDeck.Material.LICENSE" @svgResources @wpfRefs /reference:System.Xaml.dll /reference:System.Web.Extensions.dll @sources
if ($LASTEXITCODE -ne 0) { throw "Build failed ($LASTEXITCODE)." }
Copy-Item -LiteralPath $license -Destination (Join-Path $out 'Material-Icons-LICENSE.txt')
Write-Output $exe






