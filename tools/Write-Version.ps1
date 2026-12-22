# The VERSION file is the only place with the release number. Raise the last part by one for each release.
function Write-VersionSource([string]$Directory,[string]$Product){
 $version=[IO.File]::ReadAllText((Join-Path $PSScriptRoot '..\VERSION')).Trim()
 if($version -notmatch '^\d+\.\d+\.\d+$'){throw 'VERSION must look like 1.0.0.'}
 $file=Join-Path $Directory ('version-'+[Guid]::NewGuid().ToString('N')+'.cs')
 [IO.File]::WriteAllText($file,"using System.Reflection;[assembly:AssemblyVersion(`"$version.0`")][assembly:AssemblyFileVersion(`"$version.0`")][assembly:AssemblyInformationalVersion(`"$version`")][assembly:AssemblyTitle(`"$Product`")][assembly:AssemblyProduct(`"NumDeck Studio`")]")
 return $file
}
