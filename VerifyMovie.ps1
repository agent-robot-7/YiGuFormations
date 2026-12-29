param([string]$Game=([IO.Path]::Combine([Environment]::GetFolderPath("ProgramFilesX86"), "Steam\steamapps\common\Mount & Blade II Bannerlord")),
      [string]$Module=(Join-Path $PSScriptRoot 'Modules\YiGuFormations'),
      [switch]$Quick)
$ErrorActionPreference='Stop'
$h=Join-Path (Split-Path (Split-Path $Game)) 'workshop\content\261550\2859188632\bin\Win64_Shipping_Client'
if(-not(Test-Path -LiteralPath "$h\0Harmony.dll")){$h=Join-Path $Game 'Modules\Bannerlord.Harmony\bin\Win64_Shipping_Client'}
$dir=Join-Path $PSScriptRoot '.checks'
[void][IO.Directory]::CreateDirectory($dir)
$out=Join-Path $dir 'MovieCheck.exe'
$bin=Join-Path $Game 'bin\Win64_Shipping_Client'
$compiler="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$options=@('/nologo','/utf8output','/codepage:65001','/optimize+','/target:exe','/platform:x64','/warn:4',
    "/out:$out","/reference:$(Split-Path $compiler)\netstandard.dll","/reference:$(Split-Path $compiler)\System.ValueTuple.dll")
foreach($name in 'MountAndBlade','Core','Library','Localization','DotNet','Engine','ObjectSystem','SaveSystem',
                  'CampaignSystem','NavigationSystem','InputSystem','GauntletUI','GauntletUI.Data',
                  'GauntletUI.PrefabSystem','ScreenSystem','TwoDimension'){
    $options+="/reference:$bin\TaleWorlds.$name.dll"
}
$options+="/reference:$bin\System.Numerics.Vectors.dll"
& $compiler @options "$PSScriptRoot\offline\MovieCheck.cs"
if($LASTEXITCODE -ne 0){throw 'Movie check did not compile'}
foreach($size in @(@(1920,1080),@(1280,720),@(1366,768),@(2560,1080),@(3840,2160),@(1024,768))){
    & $out $Game $Module $h $size[0] $size[1]
    if($LASTEXITCODE -ne 0){throw "Movie check failed at $size"}
    if($Quick){break}
}
