[CmdletBinding()]param([string]$OutputDirectory=(Join-Path $PSScriptRoot '..\build\current'),[switch]$SkipWsl)
$ErrorActionPreference='Stop'
$exe=(Resolve-Path -LiteralPath (Join-Path $OutputDirectory 'NumDeckStudio.exe')).Path
$reports=Join-Path (Split-Path $PSScriptRoot) 'build\checks'
New-Item -ItemType Directory -Force -Path $reports | Out-Null
& (Join-Path $PSScriptRoot 'Test-BridgeDistro.ps1')
& (Join-Path $PSScriptRoot 'Test-Setup.ps1') -OutputDirectory $OutputDirectory
$checks=@('self-test','test-startup','test-splash-minimize','test-splash-hide','test-tray');if(!$SkipWsl){$checks+='test-wsl-bridge'}
foreach($check in $checks){
 $output=Join-Path $reports ($check+'.txt')
 $run=Start-Process -FilePath $exe -ArgumentList @(("--"+$check),('"'+$output+'"')) -WindowStyle Hidden -Wait -PassThru
 if($run.ExitCode -ne 0){if(Test-Path -LiteralPath "$output.error.txt"){Get-Content -LiteralPath "$output.error.txt"};throw "$check failed ($($run.ExitCode))"}
 Get-Content -LiteralPath $output
}
