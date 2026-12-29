param([string]$Game=([IO.Path]::Combine([Environment]::GetFolderPath("ProgramFilesX86"), "Steam\steamapps\common\Mount & Blade II Bannerlord")),
      [string]$Module=(Join-Path $PSScriptRoot 'Modules\YiGuFormations'))
$ErrorActionPreference='Stop'
$h=Join-Path (Split-Path (Split-Path $Game)) 'workshop\content\261550\2859188632\bin\Win64_Shipping_Client'
if(-not(Test-Path -LiteralPath "$h\0Harmony.dll")){$h=Join-Path $Game 'Modules\Bannerlord.Harmony\bin\Win64_Shipping_Client'}
$out=Join-Path $PSScriptRoot '.checks'
[void][IO.Directory]::CreateDirectory($out)
$bin=Join-Path $Game 'bin\Win64_Shipping_Client'
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /utf8output /codepage:65001 /target:exe /platform:x64 "/out:$out\NativeCheck.exe" "$PSScriptRoot\offline\NativeCheck.cs"
if($LASTEXITCODE -ne 0){throw 'Native check did not compile'}
& "$out\NativeCheck.exe" "$Module\bin\Win64_Shipping_Client\YiGuFormations.dll" $bin "$Game\Modules\Native\bin\Win64_Shipping_Client" $h
if($LASTEXITCODE -ne 0){throw 'Hook verification failed'}
