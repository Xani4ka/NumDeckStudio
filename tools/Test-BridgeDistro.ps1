# Checks which WSL distribution the bridge selects. Starts nothing and touches no USB device.
$ErrorActionPreference='Stop'
$errors=$null
$ast=[Management.Automation.Language.Parser]::ParseFile((Join-Path $PSScriptRoot 'pad-bridge\Start-ExclusivePad.ps1'),[ref]$null,[ref]$errors)
if($errors){throw "Bridge script does not parse: $($errors[0].Message)"}
$found=$ast.Find({param($n) $n -is [Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -eq 'Select-BridgeDistro'},$true)
if(!$found){throw 'Select-BridgeDistro was not found.'}
. ([scriptblock]::Create($found.Extent.Text))
function D($id,$name,$version=2,$state=1){[pscustomobject]@{Id=$id;Name=$name;Version=$version;State=$state}}
$cases=@(
 @('Docker default is skipped','Ubuntu-24.04','d',@((D 'd' 'docker-desktop'),(D 'u' 'Ubuntu-24.04'))),
 @('user default wins','Debian','b',@((D 'a' 'Alpine'),(D 'b' 'Debian'))),
 @('only Docker keeps the WSL default','','d',@((D 'd' 'docker-desktop'),(D 'e' 'docker-desktop-data'))),
 @('other container tools are skipped','Ubuntu','r',@((D 'r' 'rancher-desktop'),(D 'p' 'podman-machine-default'),(D 'u' 'Ubuntu'))),
 @('WSL 1 and unfinished installs are skipped','','a',@((D 'a' 'Old' 1),(D 'b' 'Half' 2 3))),
 @('unsafe names are skipped','','a',@(,(D 'a' 'bad name" --exec'))),
 @('nothing installed','',$null,@())
)
foreach($c in $cases){$got=Select-BridgeDistro $c[2] $c[3];if([string]$got -cne $c[1]){throw "$($c[0]): expected '$($c[1])', got '$got'"}}
"PASS: bridge distribution selection ($($cases.Count) cases)."
