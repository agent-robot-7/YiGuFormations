param([string]$Game = ([IO.Path]::Combine([Environment]::GetFolderPath("ProgramFilesX86"), "Steam\steamapps\common\Mount & Blade II Bannerlord")))
$ErrorActionPreference = 'Stop'
$bin = Join-Path $Game 'bin\Win64_Shipping_Client'
$compiler = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$testDir = Join-Path $PSScriptRoot '.checks'
[void][System.IO.Directory]::CreateDirectory($testDir)
$exe = Join-Path $testDir 'Simulation.exe'
# Exercise the actual order model and VM against the simulated mission.
# Build and Verify compile and validate the real window and portrait code.
$options = @('/nologo', '/utf8output', '/codepage:65001', '/optimize+', '/target:exe', '/platform:x64', '/define:SIMULATION', "/out:$exe",
    "/reference:$(Split-Path $compiler)\netstandard.dll", "/reference:$bin\TaleWorlds.Core.dll", "/reference:$bin\TaleWorlds.Library.dll",
    "/reference:$bin\System.Numerics.Vectors.dll","/reference:$(Split-Path $compiler)\System.ValueTuple.dll")
$options += (Get-ChildItem -LiteralPath "$PSScriptRoot\src" -Filter '*.cs' -File |
    Where-Object Name -NotIn 'OrdersWindow.cs','TroopArt.cs' | ForEach-Object FullName)
$options += (Get-ChildItem -LiteralPath "$PSScriptRoot\tests" -Filter '*.cs' -File | ForEach-Object FullName)
& $compiler @options
if ($LASTEXITCODE -ne 0) { throw 'Test compilation failed' }
& $exe $bin
if ($LASTEXITCODE -ne 0) { throw 'Simulation failed' }
