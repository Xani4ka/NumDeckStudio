# Read only. Resolve the *paired HID interface* upward; never select a keyboard by vendor/product alone.
[CmdletBinding()]param([string]$Settings=(Join-Path $env:LOCALAPPDATA 'NumDeckStudio\settings.json'),[string]$PadPath)
$ErrorActionPreference='Stop'
if($PSBoundParameters.ContainsKey('PadPath')){$config=[pscustomobject]@{PadPath=$PadPath;PadKeys=@{}}}
else{$config=Get-Content -LiteralPath $Settings -Encoding UTF8 -Raw|ConvertFrom-Json}
if($config.PadPath -notmatch '^\\\\\?\\(HID)#([^#]+)#([^#]+)#\{[^}]+\}$'){throw 'No paired HID keyboard interface in settings.'}
$keyboard="$($Matches[1])\$($Matches[2])\$($Matches[3])"
if(-not ('NumDeckPnp.CfgMgr' -as [type])){
Add-Type -Namespace NumDeckPnp -Name CfgMgr -MemberDefinition @"
[DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
public static extern int CM_Locate_DevNodeW(out uint devInst, string deviceId, uint flags);
[DllImport("cfgmgr32.dll")]
public static extern int CM_Get_Parent(out uint parent, uint devInst, uint flags);
[DllImport("cfgmgr32.dll")]
public static extern int CM_Get_Child(out uint child, uint devInst, uint flags);
[DllImport("cfgmgr32.dll")]
public static extern int CM_Get_Sibling(out uint sibling, uint devInst, uint flags);
[DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
public static extern int CM_Get_Device_IDW(uint devInst, System.Text.StringBuilder buffer, int bufferLen, uint flags);
[DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
public static extern int CM_Get_DevNode_Registry_PropertyW(uint devInst, uint property, out uint regDataType, System.Text.StringBuilder buffer, ref uint length, uint flags);
"@
}
function Get-DevProp([uint32]$dev,[uint32]$prop){
 [uint32]$type=0;[uint32]$len=1024;$sb=New-Object System.Text.StringBuilder 512
 if([NumDeckPnp.CfgMgr]::CM_Get_DevNode_Registry_PropertyW($dev,$prop,[ref]$type,$sb,[ref]$len,0) -eq 0){return $sb.ToString()}
 return $null
}
function Assert-DedicatedPad([uint32]$root,[uint32]$pairedNode){
 # usbipd transfers the entire USB parent, including every HID collection.
 $pending=New-Object 'System.Collections.Generic.Queue[uint32]'
 $pending.Enqueue($root)
 $found=$false
 $visited=0
 while($pending.Count){
  [uint32]$node=0
  $result=[NumDeckPnp.CfgMgr]::CM_Get_Child([ref]$node,$pending.Dequeue(),0)
  while($result -eq 0){
   if(++$visited -gt 128){throw 'AMBIGUOUS'}
   $class=Get-DevProp $node 8
   if(!$class){throw 'AMBIGUOUS'}
   if($node -eq $pairedNode -and $class -eq 'Keyboard'){$found=$true}
   elseif($class -ne 'HIDClass'){throw 'SHARED_USB'}
   $pending.Enqueue($node)
   [uint32]$next=0
   $result=[NumDeckPnp.CfgMgr]::CM_Get_Sibling([ref]$next,$node,0)
   $node=$next
  }
  if($result -ne 0x0D){throw 'AMBIGUOUS'} # CR_NO_SUCH_DEVNODE ends a child/sibling list
 }
 if(!$found){throw 'IDENTITY_CHANGED'}
}
$id=$keyboard
[uint32]$dev=0
if([NumDeckPnp.CfgMgr]::CM_Locate_DevNodeW([ref]$dev,$id,0) -ne 0){throw 'PAD_MISSING'}
$pairedNode=$dev
$cls=Get-DevProp $dev 8
if($cls -ne 'Keyboard'){throw 'AMBIGUOUS'}
for($depth=0;$depth -lt 8;$depth++){
 if($id -match '^USB\\VID_([A-F0-9]{4})&PID_([A-F0-9]{4})\\[^\\]+$'){
  $vid=$Matches[1];$pidHex=$Matches[2]
  Assert-DedicatedPad $dev $pairedNode
  $locRaw=Get-DevProp $dev 36;$location=if($locRaw){($locRaw -split "`0")[0]}else{$null}
  $usbipd=Get-Command usbipd.exe -CommandType Application -ErrorAction SilentlyContinue
  $bus=$null
  if($usbipd){$raw=& $usbipd.Source state;if($LASTEXITCODE -ne 0){throw 'usbipd state failed.'};$state=($raw -join "`n")|ConvertFrom-Json;$found=@($state.Devices|Where-Object {$_.InstanceId -eq $id});if($found.Count -eq 1){$bus=$found[0].BusId}}
  [pscustomobject]@{VendorId=$vid;ProductId=$pidHex;PhysicalLocation=$location;KeyboardInstance=$keyboard;UsbInstance=$id;UsbipdInstalled=[bool]$usbipd;ExactBusId=$bus;ConfiguredKeys=@($config.PadKeys.psobject.Properties.Value|Sort-Object -Unique).Count}
  return
 }
 if($id -match '^USB\\ROOT_HUB'){break}
 [uint32]$parent=0
 if([NumDeckPnp.CfgMgr]::CM_Get_Parent([ref]$parent,$dev,0) -ne 0){break}
 $sb=New-Object System.Text.StringBuilder 512
 if([NumDeckPnp.CfgMgr]::CM_Get_Device_IDW($parent,$sb,$sb.Capacity,0) -ne 0){break}
 $dev=$parent;$id=$sb.ToString()
}
throw 'No unambiguous physical USB parent for this keyboard. Do not detach a device.'
