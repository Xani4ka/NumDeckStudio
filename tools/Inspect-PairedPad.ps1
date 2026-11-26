# Read only. Resolve the *paired HID interface* upward; never select a keyboard by vendor/product alone.
[CmdletBinding()]param([string]$Settings=(Join-Path $env:LOCALAPPDATA 'NumDeckStudio\settings.json'))
$ErrorActionPreference='Stop'
$config=Get-Content -LiteralPath $Settings -Encoding UTF8 -Raw|ConvertFrom-Json
if($config.PadPath -notmatch '^\\\\\?\\(HID)#([^#]+)#([^#]+)#\{[^}]+\}$'){throw 'No paired HID keyboard interface in settings.'}
$keyboard="$($Matches[1])\$($Matches[2])\$($Matches[3])"
$id=$keyboard
for($depth=0;$depth -lt 8;$depth++){
 $node=Get-PnpDevice -PresentOnly -InstanceId $id
 if($depth -eq 0 -and $node.Class -ne 'Keyboard'){throw 'Paired interface is not a present keyboard.'}
 if($id -match '^USB\\VID_([A-F0-9]{4})&PID_([A-F0-9]{4})\\[^\\]+$'){
  $vid=$Matches[1];$pidHex=$Matches[2];$location=(Get-PnpDeviceProperty -InstanceId $id -KeyName DEVPKEY_Device_LocationPaths).Data|Select-Object -First 1
  $usbipd=Get-Command usbipd.exe -CommandType Application -ErrorAction SilentlyContinue
  $bus=$null
  if($usbipd){$raw=& $usbipd.Source state;if($LASTEXITCODE -ne 0){throw 'usbipd state failed.'};$state=($raw -join "`n")|ConvertFrom-Json;$found=@($state.Devices|Where-Object {$_.InstanceId -eq $id});if($found.Count -eq 1){$bus=$found[0].BusId}}
  [pscustomobject]@{VendorId=$vid;ProductId=$pidHex;PhysicalLocation=$location;KeyboardInstance=$keyboard;UsbInstance=$id;UsbipdInstalled=[bool]$usbipd;ExactBusId=$bus;ConfiguredKeys=@($config.PadKeys.psobject.Properties.Value|Sort-Object -Unique).Count}
  return
 }
 if($id -match '^USB\\ROOT_HUB'){break};$id=(Get-PnpDeviceProperty -InstanceId $id -KeyName DEVPKEY_Device_Parent).Data;if(!$id){break}
}
throw 'No unambiguous physical USB parent for this keyboard. Do not detach a device.'
