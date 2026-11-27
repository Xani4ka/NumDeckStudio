param([string]$OutputDirectory=(Join-Path $PSScriptRoot '..\build\current'))
$ErrorActionPreference='Stop'
if(!(Get-Command go.exe -CommandType Application -ErrorAction SilentlyContinue)){throw 'A fresh Go reader is required to build the installer.'}
$root=Split-Path $PSScriptRoot
& (Join-Path $root 'build.ps1') -OutputDirectory $OutputDirectory
$dir=(Resolve-Path -LiteralPath $OutputDirectory).Path
$files='NumDeckStudio.exe','Material-Icons-LICENSE.txt','bridge\Start-ExclusivePad.ps1','bridge\Inspect-PairedPad.ps1','bridge\reader-linux-amd64'
$payload=for($i=0;$i -lt $files.Length;$i++){$path=(Resolve-Path -LiteralPath (Join-Path $dir $files[$i])).Path;"/resource:$path,Payload.$i"}
$out=Join-Path $dir 'NumDeckSetup.exe'
& (Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319\csc.exe') /nologo /target:winexe /optimize+ /codepage:65001 /reference:System.Web.Extensions.dll "/resource:$root\assets\locales\interface.json,Setup.Locales" /reference:Microsoft.CSharp.dll /reference:System.Windows.Forms.dll /reference:System.Drawing.dll "/win32manifest:$root\src\NumDeck.manifest" "/win32icon:$root\assets\brand\numdeck.ico" "/out:$out" @payload (Join-Path $PSScriptRoot 'setup\Setup.cs') (Join-Path $root 'src\LogonStart.cs')
if($LASTEXITCODE){throw 'Installer build failed.'};Write-Output $out
