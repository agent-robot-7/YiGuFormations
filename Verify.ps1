param(
    [string]$Game = ([IO.Path]::Combine([Environment]::GetFolderPath("ProgramFilesX86"), "Steam\steamapps\common\Mount & Blade II Bannerlord")),
    [string]$Module = (Join-Path $PSScriptRoot 'Modules\YiGuFormations')
)
$ErrorActionPreference = 'Stop'
$bin = Join-Path $Game 'bin\Win64_Shipping_Client'
foreach ($lib in 'Library','ModuleManager','Core.ViewModelCollection','CampaignSystem.ViewModelCollection','MountAndBlade.ViewModelCollection') {
    [void][Reflection.Assembly]::LoadFrom("$bin\TaleWorlds.$lib.dll")
}
$info = [TaleWorlds.ModuleManager.ModuleInfo]::new()
$info.LoadWithFullPath($Module)
if ($info.Id -ne 'YiGuFormations' -or $info.Category.ToString() -ne 'Singleplayer' -or
    $info.Type.ToString() -ne 'Community' -or $info.SubModules.Count -ne 1) {
    throw 'Unexpected module metadata'
}
foreach ($dependency in $info.DependedModules) {
    $dep = [TaleWorlds.ModuleManager.ModuleInfo]::new()
    $dep.LoadWithFullPath((Join-Path "$Game\Modules" $dependency.ModuleId))
    $expected = $dependency.Version.ToString().Split('.')[0..2] -join '.'
    $actual = $dep.Version.ToString().Split('.')[0..2] -join '.'
    if ($dep.Id -ne $dependency.ModuleId -or $actual -ne $expected) {
        throw "Unexpected dependency $($dep.Id) $($dep.Version). Expected $($dependency.ModuleId) $expected"
    }
    Write-Output ("Dependency {0} {1}" -f $dep.Id, $dep.Version)
}
$sub = $info.SubModules[0]
if ($sub.DLLName -ne 'YiGuFormations.dll' -or $sub.SubModuleClassTypeName -ne 'YiGuFormations.SubModule') {
    throw 'Unexpected entry point'
}
$file = Join-Path $Module "bin\Win64_Shipping_Client\$($sub.DLLName)"
$mod = [Reflection.Assembly]::LoadFrom($file)
foreach ($ref in $mod.GetReferencedAssemblies()) {
    if ($ref.Name -eq 'TaleWorlds.MountAndBlade.View') {
        [void][Reflection.Assembly]::LoadFrom("$Game\Modules\Native\bin\Win64_Shipping_Client\TaleWorlds.MountAndBlade.View.dll")
    } elseif ($ref.Name.StartsWith('TaleWorlds.')) {
        [void][Reflection.Assembly]::LoadFrom((Join-Path $bin ($ref.Name + '.dll')))
    }
}
$entry = $mod.GetType($sub.SubModuleClassTypeName, $true)
if ($entry.BaseType.FullName -ne 'TaleWorlds.MountAndBlade.MBSubModuleBase' -or
    $mod.GetName().Version.ToString() -ne $info.Version.ToString().TrimStart('v')) { throw 'Entry point or version mismatch' }
[void][System.Activator]::CreateInstance($entry)
$flags = [Reflection.BindingFlags]'Instance,Static,Public,NonPublic,DeclaredOnly'
$prepared = 0
foreach ($t in $mod.GetTypes()) {
    foreach ($m in @($t.GetMethods($flags)) + @($t.GetConstructors($flags))) {
        if (-not $m.ContainsGenericParameters -and $m.GetMethodBody()) {
            [Runtime.CompilerServices.RuntimeHelpers]::PrepareMethod($m.MethodHandle)
            $prepared++
        }
    }
}
Write-Output ("PASS: {0} {1} ({2} compiled methods), {3}" -f $info.Name, $info.Version, $prepared, $file)

# Read only. Check the version-specific assumptions behind additional formations.
$cecil = Join-Path $bin 'mono\lib\mono\gac\Mono.Cecil\0.11.0.0__0738eb9f132ed756\Mono.Cecil.dll'
[void][Reflection.Assembly]::LoadFrom($cecil)
if ([int][TaleWorlds.Core.FormationClass]::NumberOfRegularFormations -ne 8 -or
    [int][TaleWorlds.Core.FormationClass]::General -ne 8 -or
    [int][TaleWorlds.Core.FormationClass]::Bodyguard -ne 9 -or
    [int][TaleWorlds.Core.FormationClass]::NumberOfAllFormations -ne 10) {
    throw 'Unexpected reserved slots'
}
$engine = [Mono.Cecil.AssemblyDefinition]::ReadAssembly((Join-Path $bin 'TaleWorlds.MountAndBlade.dll'))
try {
    function Assert-GameCalls([string]$type, [string]$method, [string[]]$required) {
        $class = $engine.MainModule.GetType("TaleWorlds.MountAndBlade.$type")
        $calls = @($class.Methods | Where-Object Name -eq $method | ForEach-Object {
            $_.Body.Instructions | Where-Object { $_.OpCode.Name -in 'call','callvirt' } |
                ForEach-Object { $_.Operand.DeclaringType.Name + '.' + $_.Operand.Name }
        })
        foreach ($item in $required) {
            if ($item -notin $calls) { throw "$type.$method missing $item" }
        }
    }
    Assert-GameCalls 'Team' 'Tick' @('Team.get_FormationsIncludingSpecialAndEmpty','Formation.Tick')
    Assert-GameCalls 'OrderController' 'SelectAllFormations' @('Team.get_FormationsIncludingEmpty')
    Assert-GameCalls 'Formation' 'CacheClosestEnemyFormation' @('Team.get_FormationsIncludingSpecialAndEmpty')
    Assert-GameCalls 'Agent' 'set_Formation' @('Agent.SetNativeFormationNo','Formation.RemoveUnit','Formation.AddUnit')
    Assert-GameCalls 'Mission' 'ResetMission' @('MissionBehavior.OnClearScene','Team.Reset')
    Write-Output 'PASS: static engine checks for reserved slots, tick, regular order bar, AI queries, transfers and reset.'
} finally {
    $engine.Dispose()
}
& "$PSScriptRoot\VerifyGui.ps1" -Game $Game -Module $Module -Assembly $mod
