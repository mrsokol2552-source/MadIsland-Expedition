[CmdletBinding()]
param(
 [Parameter(Mandatory=$true)][string]$GameDir,
 [string]$LoaderRoot,
 [switch]$Test
)
$ErrorActionPreference='Stop'
$root=$PSScriptRoot
if(!$LoaderRoot){$LoaderRoot=$GameDir}
$game=(Resolve-Path -LiteralPath (Join-Path $GameDir 'Mad Island_Data\Managed')).Path
$core=(Resolve-Path -LiteralPath (Join-Path $LoaderRoot 'BepInEx\core')).Path
$expected='BEC736197EB114DC62F3C6C4DF5425C58DF9F5456546A05A2112ADAFB2B743DB'
if((Get-FileHash -LiteralPath "$game\Assembly-CSharp.dll").Hash -ne $expected){throw 'Unsupported Mad Island build. See docs/INSTALL.md.'}
$dotnet="$env:ProgramW6432\dotnet\dotnet.exe"
if(!(Test-Path -LiteralPath $dotnet)){$dotnet=(Get-Command dotnet.exe -CommandType Application -ErrorAction Stop | Select-Object -First 1).Source}
$sdks=@(& $dotnet --list-sdks | ForEach-Object {
 if($_ -match '^(\d+\.\d+\.\d+) \[(.+)\]$' -and [version]$Matches[1] -ge [version]'8.0.100'){
  [pscustomobject]@{Version=[version]$Matches[1]; Csc=(Join-Path $Matches[2] "$($Matches[1])\Roslyn\bincore\csc.dll")}
 }
})
$compiler=$sdks | Sort-Object Version -Descending | Select-Object -First 1
if(!$compiler -or !(Test-Path -LiteralPath $compiler.Csc)){throw 'Install .NET SDK 8 or later (stable) with Roslyn.'}
Write-Host "SDK $($compiler.Version)"
$refs=@('mscorlib','netstandard','System','System.Core','System.Xml','UnityEngine','UnityEngine.CoreModule','UnityEngine.TerrainModule','UnityEngine.UI','UnityEngine.UIModule','UnityEngine.TextRenderingModule','Unity.TextMeshPro','Unity.Localization','Unity.ResourceManager','Unity.Addressables','Assembly-CSharp','spine-unity','UnityEngine.PhysicsModule','UnityEngine.Physics2DModule','UnityEngine.AnimationModule','UnityEngine.AssetBundleModule','UnityEngine.AudioModule','UnityEngine.InputLegacyModule','UnityEngine.ImageConversionModule')|ForEach-Object {"/r:$game\$_.dll"}
$refs+=@('BepInEx','0Harmony')|ForEach-Object {"/r:$core\$_.dll"}
$flags=@('/noconfig','/nologo','/nostdlib+','/deterministic+','/optimize+','/langversion:11','/codepage:65001')
$out=Join-Path $root 'out'
[void][IO.Directory]::CreateDirectory($out)
if($Test){
 $fx=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
 $exe=Join-Path $out 'CheckRules.exe'
 & $dotnet $compiler.Csc @flags /target:exe "/out:$exe" "/r:$fx\mscorlib.dll" "/r:$fx\System.dll" "/r:$fx\System.Xml.dll" "$root\src\FieldKit\HintLayout.cs" "$root\src\Settlement\Bearing.cs" "$root\src\AutoTools\ToolRules.cs" "$root\src\AutoSave\Rotation.cs" "$root\src\AutoSave\SaveLabel.cs" "$root\tests\AutoSave.cs" "$root\tests\Rules.cs"
 if($LASTEXITCODE -ne 0){throw 'Rule test compilation failed'}
 & $exe
 if($LASTEXITCODE -ne 0){throw 'Rule checks failed'}
}
foreach($name in 'Settlement','FieldKit','AutoTools','AutoSave'){
 $files=@(Get-ChildItem -LiteralPath "$root\src\$name" -File -Filter '*.cs'| Sort-Object Name | ForEach-Object FullName)
 $folder=Join-Path $out "BepInEx\plugins\MadIsland.$name"
 [void][IO.Directory]::CreateDirectory($folder)
 $dll="$folder\MadIsland.$name.dll"
 & $dotnet $compiler.Csc @flags /target:library @refs "/out:$dll" @files
 if($LASTEXITCODE -ne 0){throw "Compilation failed for $name"}
 Get-FileHash -LiteralPath $dll | Format-List Path,Hash
}
