[CmdletBinding()]
param([Parameter(Mandatory=$true)][string]$GameDir,[string]$LoaderRoot)
$ErrorActionPreference='Stop'
$root=$PSScriptRoot
& "$root\Build.ps1" -GameDir $GameDir -LoaderRoot $LoaderRoot -Test
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
$files=[ordered]@{}
foreach($mod in 'AutoTools','FieldKit','Settlement','AutoSave'){
 $path="BepInEx/plugins/MadIsland.$mod/MadIsland.$mod.dll"
 $files[$path]=Join-Path "$root\out" $path
}
foreach($file in 'README.md','CHANGELOG.md','docs/INSTALL.md','docs/GUIDE.md','docs/SETTLEMENT.md','docs/CONFIG.md','docs/DEVELOPMENT.md','docs/TESTING.md','docs/hud.png'){
 $files[$file]=Join-Path $root $file
}
$release=Join-Path $root 'out\MadIsland-Expedition-v1.2.0-win-x64.zip'
$checks=foreach($key in $files.Keys){
 $f=Get-Item -LiteralPath $files[$key]
 if($f.LinkType -or $f.PSIsContainer -or !$f.Length){throw "Unexpected release file $key"}
 (Get-FileHash -LiteralPath $f.FullName).Hash+'  '+$key
}
$files['SHA256SUMS.txt']="$root\out\SHA256SUMS.txt"
[IO.File]::WriteAllLines($files['SHA256SUMS.txt'],[string[]]$checks,[Text.Encoding]::ASCII)
$stream=[IO.File]::Open($release,[IO.FileMode]::Create,[IO.FileAccess]::Write)
try{
 $archive=[IO.Compression.ZipArchive]::new($stream,[IO.Compression.ZipArchiveMode]::Create,$true)
 try{
  foreach($key in $files.Keys){
   $entry=$archive.CreateEntry($key)
   $entry.LastWriteTime=[DateTimeOffset]::new(2026,12,26,0,0,0,[TimeSpan]::Zero)
   $dest=$entry.Open()
   try{
    $source=[IO.File]::OpenRead($files[$key])
    try{$source.CopyTo($dest)}finally{$source.Dispose()}
   }finally{$dest.Dispose()}
  }
 }finally{$archive.Dispose()}
}finally{$stream.Dispose()}
$hash=(Get-FileHash -LiteralPath $release).Hash
[IO.File]::WriteAllText("$release.sha256",$hash+'  '+[IO.Path]::GetFileName($release)+[Environment]::NewLine,[Text.Encoding]::ASCII)
Write-Host "Built $release $hash"
