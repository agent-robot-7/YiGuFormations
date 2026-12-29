param([string]$Game = ([IO.Path]::Combine([Environment]::GetFolderPath("ProgramFilesX86"), "Steam\steamapps\common\Mount & Blade II Bannerlord")))
$ErrorActionPreference = 'Stop'
$bin = Join-Path $Game 'bin\Win64_Shipping_Client'
$harmony=Join-Path (Split-Path (Split-Path $Game)) 'workshop\content\261550\2859188632\bin\Win64_Shipping_Client\0Harmony.dll'
if(-not (Test-Path -LiteralPath $harmony)){$harmony=Join-Path $Game 'Modules\Bannerlord.Harmony\bin\Win64_Shipping_Client\0Harmony.dll'}
$out = Join-Path $PSScriptRoot 'Modules\YiGuFormations\bin\Win64_Shipping_Client'
$compiler = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$refs = 'MountAndBlade','Core','Library','InputSystem','Localization','DotNet','Engine','ObjectSystem','SaveSystem','NavigationSystem',
        'CampaignSystem','Engine.GauntletUI','GauntletUI','GauntletUI.Data','GauntletUI.PrefabSystem','ScreenSystem','TwoDimension',
        'MountAndBlade.ViewModelCollection'
$options = @('/nologo', '/utf8output', '/codepage:65001', '/optimize+', '/target:library', '/platform:x64', "/out:$out\YiGuFormations.dll",
    "/reference:$(Split-Path $compiler)\netstandard.dll","/reference:$(Split-Path $compiler)\System.ValueTuple.dll",
    "/reference:$bin\System.Numerics.Vectors.dll",
    "/reference:$Game\Modules\Native\bin\Win64_Shipping_Client\TaleWorlds.MountAndBlade.View.dll")
foreach ($ref in $refs) {
    $file = Join-Path $bin "TaleWorlds.$ref.dll"
    if (-not (Test-Path -LiteralPath $file)) { throw "Missing dependency $file" }
    $options += "/reference:$file"
}
$options += "/reference:$harmony"
$options += (Get-ChildItem -LiteralPath "$PSScriptRoot\src" -Filter '*.cs' -File | ForEach-Object FullName)
[void][System.IO.Directory]::CreateDirectory($out)
& $compiler @options
if ($LASTEXITCODE -ne 0) { throw 'Build failed' }
Get-FileHash -LiteralPath "$out\YiGuFormations.dll" -Algorithm SHA256 | Select-Object Hash,Path
