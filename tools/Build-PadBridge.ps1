# Optional exclusive-mode payload. Build the Linux reader with the local Go standard
# library only. Normal editor builds still work without Go or WSL.
$bridge=Join-Path $out 'bridge'
New-Item -ItemType Directory -Force -Path $bridge | Out-Null
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Inspect-PairedPad.ps1'),(Join-Path $PSScriptRoot 'pad-bridge\Start-ExclusivePad.ps1') -Destination $bridge
$go=Get-Command go.exe -ErrorAction SilentlyContinue
if($go){
 $names='GOOS','GOARCH','CGO_ENABLED','GOPROXY','GOTOOLCHAIN';$old=@{};foreach($name in $names){$old[$name]=[Environment]::GetEnvironmentVariable($name)}
 try{$env:GOOS='linux';$env:GOARCH='amd64';$env:CGO_ENABLED='0';$env:GOPROXY='off';$env:GOTOOLCHAIN='local'; & $go.Source build -trimpath -ldflags '-s -w' -o (Join-Path $bridge 'reader-linux-amd64') (Join-Path $PSScriptRoot 'pad-bridge\reader.go');if($LASTEXITCODE){throw 'Pad reader build failed.'}}
 finally{foreach($name in $names){[Environment]::SetEnvironmentVariable($name,$old[$name])}}
} elseif(!(Test-Path (Join-Path $bridge 'reader-linux-amd64'))){Write-Warning 'Optional exclusive NumPad mode requires a Linux amd64 reader; install Go to build it.'}
