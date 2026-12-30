param([string]$Game=([IO.Path]::Combine([Environment]::GetFolderPath("ProgramFilesX86"), "Steam\steamapps\common\Mount & Blade II Bannerlord")),
      [string]$MusterDll="")
$ErrorActionPreference="Stop"
$bin="$Game\bin\Win64_Shipping_Client"
$native="$Game\Modules\Native\bin\Win64_Shipping_Client"
if(!$MusterDll){$MusterDll="$Game\Modules\YiGuMuster\bin\Win64_Shipping_Client\YiGuMuster.dll"}
$harmony=Join-Path (Split-Path (Split-Path $Game)) 'workshop\content\261550\2859188632\bin\Win64_Shipping_Client'
if(-not(Test-Path -LiteralPath "$harmony\0Harmony.dll")){$harmony=Join-Path $Game 'Modules\Bannerlord.Harmony\bin\Win64_Shipping_Client'}
$compiler="$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
[void][IO.Directory]::CreateDirectory("$PSScriptRoot\.checks")
$exe="$PSScriptRoot\.checks\VerifyRosterIdentity.exe"
$opts=@('/nologo','/utf8output','/codepage:65001','/target:exe','/platform:x64','/optimize+',"/out:$exe","/reference:$(Split-Path $compiler)\netstandard.dll","/reference:$(Split-Path $compiler)\System.ValueTuple.dll","/reference:$bin\System.Numerics.Vectors.dll")
foreach($name in 'MountAndBlade','Core','Library','ObjectSystem','CampaignSystem','Engine','DotNet','SaveSystem','Localization','InputSystem','NavigationSystem'){
  $opts+="/reference:$bin\TaleWorlds.$name.dll"
}
& $compiler @opts "$PSScriptRoot\src\Branches.cs" "$PSScriptRoot\src\Roster.cs" "$PSScriptRoot\src\RosterIdentity.cs" "$PSScriptRoot\offline\VerifyRosterIdentity.cs"
if($LASTEXITCODE){throw "Compilation failed"}
foreach($file in 'none',$MusterDll) {
  & $exe $file $bin $native $harmony
  if($LASTEXITCODE){throw "Verification failed"}
}
