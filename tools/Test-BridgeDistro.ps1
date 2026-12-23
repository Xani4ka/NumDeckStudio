# Checks which WSL distribution and USB row the bridge selects. Starts nothing and touches no USB device.
$ErrorActionPreference='Stop'
$errors=$null
$ast=[Management.Automation.Language.Parser]::ParseFile((Join-Path $PSScriptRoot 'pad-bridge\Start-ExclusivePad.ps1'),[ref]$null,[ref]$errors)
if($errors){throw "Bridge script does not parse: $($errors[0].Message)"}
foreach($name in 'Select-BridgeDistro','Select-PadRow'){
 $found=$ast.Find({param($n) $n -is [Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -eq $name},$true)
 if(!$found){throw "$name was not found."}
 . ([scriptblock]::Create($found.Extent.Text))
}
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
function U($id,$bus,$client=$null){[pscustomobject]@{InstanceId=$id;BusId=$bus;ClientIPAddress=$client}}
$pad='USB\VID_1234&PID_ABCD\NEW';$old='USB\VID_1234&PID_ABCD\OLD';$other='USB\VID_9999&PID_0001\X'
$rows=@(
 @('old port is ignored','OK',@((U $old $null),(U $pad '3-4'),(U $other '1-1'))),
 @('two connected keypads are refused','AMBIGUOUS',@((U $old '3-5'),(U $pad '3-4'))),
 @('only the old port is known','AMBIGUOUS',@(,(U $old $null))),
 @('another device took the port','IDENTITY_CHANGED',@((U $pad '3-5'),(U $other '3-4'))),
 @('keypad in use','BUSY',@(,(U $pad '3-4' '127.0.0.1')))
)
foreach($r in $rows){
 try{$row=Select-PadRow $r[2] 'USB\VID_1234&PID_ABCD' $pad '3-4';$got=if($row.InstanceId -eq $pad){'OK'}else{'WRONG'}}catch{$got=$_.Exception.Message}
 if($got -cne $r[1]){throw "$($r[0]): expected '$($r[1])', got '$got'"}
}
"PASS: bridge distribution selection ($($cases.Count) cases) and USB row selection ($($rows.Count) cases)."
