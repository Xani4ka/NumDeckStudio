param([string]$OutputDirectory = (Join-Path $PSScriptRoot 'build\current'))
$ErrorActionPreference = 'Stop'
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
if (-not (Test-Path -LiteralPath (Join-Path $framework 'csc.exe'))) { throw 'The Windows .NET Framework C# compiler was not found.' }
$wpf = Join-Path $framework 'WPF'
$out = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory)
New-Item -ItemType Directory -Force -Path $out | Out-Null
$sources = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'src') -Filter '*.cs' | ForEach-Object FullName)
$exe = Join-Path $out 'NumDeckStudio.exe'
$xaml = Join-Path $PSScriptRoot 'src\MainWindow.xaml'
$splash = Join-Path $PSScriptRoot 'src\StartupSplash.xaml'
$manifest = Join-Path $PSScriptRoot 'src\NumDeck.manifest'
$icons = Join-Path $PSScriptRoot 'assets\material-icons'
$svgResources = @(Get-ChildItem -LiteralPath $icons -Filter '*.svg' | ForEach-Object { '/resource:' + $_.FullName + ',NumDeck.Material.' + $_.Name })
$brand = Join-Path $PSScriptRoot 'assets\brand\numdeck.ico'
$locale = Join-Path $PSScriptRoot 'assets\locales\interface.json'
$license = Join-Path $icons 'LICENSE'
. (Join-Path $PSScriptRoot 'tools\Write-Version.ps1')
$versionSource = Write-VersionSource $out 'NumDeck Studio'
$wpfRefs = @('WindowsBase.dll','PresentationCore.dll','PresentationFramework.dll') | ForEach-Object { '/reference:' + (Join-Path $wpf $_) }
& (Join-Path $framework 'csc.exe') /nologo /target:winexe "/win32icon:$brand" "/resource:$locale,NumDeck.Interface.json" "/resource:$brand,NumDeck.Brand.ico" /optimize+ /codepage:65001 "/out:$exe" "/win32manifest:$manifest" "/resource:$xaml,NumDeck.MainWindow.xaml" "/resource:$splash,NumDeck.StartupSplash.xaml" "/resource:$license,NumDeck.Material.LICENSE" @svgResources @wpfRefs /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.Xaml.dll /reference:System.Web.Extensions.dll $versionSource @sources
$code = $LASTEXITCODE; Remove-Item -LiteralPath $versionSource; $global:LASTEXITCODE = $code
if ($LASTEXITCODE -ne 0) { throw "Build failed ($LASTEXITCODE)." }
Copy-Item -LiteralPath $license -Destination (Join-Path $out 'Material-Icons-LICENSE.txt')
. (Join-Path $PSScriptRoot 'tools\Build-PadBridge.ps1')
Write-Output $exe
