# Checks install, cleanup and removal in a temporary folder and temporary registry keys. Never touches the real installation.
[CmdletBinding()]param([string]$OutputDirectory)
$ErrorActionPreference='Stop'
if(!$OutputDirectory){$OutputDirectory=Join-Path $PSScriptRoot '..\build\current'}
$setup=(Resolve-Path -LiteralPath (Join-Path $OutputDirectory 'NumDeckSetup.exe')).Path
$type=[Reflection.Assembly]::LoadFile($setup).GetType('NumDeckSetup')
function Call($name,$arguments){$m=$type.GetMethod($name,[Reflection.BindingFlags]'NonPublic,Static');if(!$m){throw "No method $name"};$plain=New-Object object[] $arguments.Count;for($i=0;$i -lt $plain.Length;$i++){$plain[$i]=$arguments[$i].PSObject.BaseObject};return $m.Invoke($null,$plain)}
function Check($ok,$what){if(!$ok){throw "Test failed: $what"}}
$id=[Guid]::NewGuid().ToString('N');$temp=Join-Path ([IO.Path]::GetTempPath()) "NumDeckSetupTest-$id";$root=Join-Path $temp 'NumDeck Studio';$links=Join-Path $temp 'links'
$key="Software\NumDeckSetupTest-$id";$run="$key\Run";$uninstall="$key\Uninstall"
New-Item -ItemType Directory $links -Force | Out-Null
try{
 $exe=Call InstallFiles @($root);$current=Split-Path $exe
 $version=[IO.File]::ReadAllText((Join-Path $PSScriptRoot '..\VERSION')).Trim()
 foreach($file in $exe,$setup){Check ((Get-Item $file).VersionInfo.FileVersion -eq "$version.0") "version of $file"}
 $old=Join-Path $root '0123456789ABCDEF';Copy-Item $current $old -Recurse
 $mixed=Join-Path $root 'FEDCBA9876543210';Copy-Item $current $mixed -Recurse;Set-Content (Join-Path $mixed 'my notes.txt') 'keep'
 $busy=Join-Path $root 'AAAAAAAAAAAAAAAA';Copy-Item $current $busy -Recurse
 $foreign=Join-Path $root 'My folder';New-Item -ItemType Directory $foreign | Out-Null;Set-Content (Join-Path $foreign 'NumDeckStudio.exe') 'keep'
 $lock=[IO.File]::Open((Join-Path $busy 'NumDeckStudio.exe'),'Open','Read','Read')
 try{Call RemoveOldVersions @($exe) | Out-Null}finally{$lock.Dispose()}
 Check (!(Test-Path $old)) 'an old packaged version is removed'
 Check (@(Get-ChildItem $current -Recurse -File).Count -eq 5) 'the current version is intact'
 Check (@(Get-ChildItem $mixed -Recurse -File).Count -eq 6) 'a folder with a user file is untouched'
 Check (@(Get-ChildItem $busy -Recurse -File).Count -eq 5) 'a version in use is untouched'
 Check (Test-Path (Join-Path $foreign 'NumDeckStudio.exe')) 'other folders are untouched'
 Call RegisterUninstall @($uninstall,$exe) | Out-Null
 $entry=Get-ItemProperty "HKCU:\$uninstall"
 Check ($entry.DisplayVersion -eq $version -and $entry.InstallLocation -eq $root -and $entry.UninstallString -eq ('"'+(Join-Path $root 'NumDeckUninstall.exe')+'" --uninstall') -and (Test-Path (Join-Path $root 'NumDeckUninstall.exe'))) 'entry in Windows installed apps'
 Call Shortcut @($exe,$links) | Out-Null
 New-Item "HKCU:\$run" -Force | Out-Null;Set-ItemProperty "HKCU:\$run" NumDeckStudio ('"'+$exe+'" --tray');Set-ItemProperty "HKCU:\$run" Other 'keep'
 $folders=[string[]]@($links)
 Check (!(Call RemoveProgram @($root,$uninstall,$run,$folders))) 'leftover user files are reported'
 Check (!(Test-Path $current) -and !(Test-Path $busy) -and (Test-Path (Join-Path $mixed 'my notes.txt')) -and (Test-Path $foreign)) 'removal keeps files that are not ours'
 Check (!(Test-Path (Join-Path $links 'NumDeck Studio.lnk'))) 'shortcut removed'
 $left=Get-ItemProperty "HKCU:\$run";Check (!$left.NumDeckStudio -and $left.Other -eq 'keep') 'only the NumDeck logon entry is removed'
 Remove-Item -LiteralPath (Join-Path $mixed 'my notes.txt')
 Check (Call RemoveProgram @($root,$uninstall,$run,$folders)) 'complete removal'
 Check (!(Test-Path "HKCU:\$uninstall") -and !(Test-Path $mixed)) 'entry disappears after complete removal'
 'PASS: install, version, cleanup of old versions, removal; temporary folder and registry only.'
}finally{
 if(Test-Path -LiteralPath $temp){Remove-Item -LiteralPath $temp -Recurse -Force}
 if(Test-Path "HKCU:\$key"){Remove-Item "HKCU:\$key" -Recurse -Force}
}
