param([string]$Game=([IO.Path]::Combine([Environment]::GetFolderPath("ProgramFilesX86"), "Steam\steamapps\common\Mount & Blade II Bannerlord")),
      [string]$Module=(Join-Path $PSScriptRoot 'Modules\YiGuFormations'),
      [string]$LegacyModule='')
$ErrorActionPreference='Stop'
$h=Join-Path (Split-Path (Split-Path $Game)) 'workshop\content\261550\2859188632'
if(-not(Test-Path -LiteralPath "$h\bin\Win64_Shipping_Client\0Harmony.dll")){$h=Join-Path $Game 'Modules\Bannerlord.Harmony'}
$out=Join-Path $PSScriptRoot '.checks'
[void][IO.Directory]::CreateDirectory($out)
$bin=Join-Path $Game 'bin\Win64_Shipping_Client'
$csc="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$opts=@('/nologo','/utf8output','/codepage:65001','/target:exe','/platform:x64',"/out:$out\Compatibility.exe",
    "/reference:$(Split-Path $csc)\netstandard.dll","/reference:$(Split-Path $csc)\System.ValueTuple.dll",
    "/reference:$bin\System.Numerics.Vectors.dll","/reference:$h\bin\Win64_Shipping_Client\0Harmony.dll")
foreach($name in 'Library','Core','Localization','ObjectSystem','Engine','DotNet','SaveSystem','NavigationSystem','InputSystem','MountAndBlade','MountAndBlade.ViewModelCollection'){
    $opts+="/reference:$bin\TaleWorlds.$name.dll"
}
& $csc @opts "$PSScriptRoot\offline\Compatibility.cs"
if($LASTEXITCODE -ne 0){throw 'Compatibility test compile failed'}
if($LegacyModule){
    & "$out\Compatibility.exe" $Game $h $LegacyModule 'old'
    if($LASTEXITCODE -ne 0){throw 'Legacy conflict baseline failed'}
}
& "$out\Compatibility.exe" $Game $h $Module 'current'
if($LASTEXITCODE -ne 0){throw 'Compatibility test failed'}
