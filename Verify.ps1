param(
    [string]$Game = ([IO.Path]::Combine([Environment]::GetFolderPath("ProgramFilesX86"), "Steam\steamapps\common\Mount & Blade II Bannerlord")),
    [string]$Module = (Join-Path $PSScriptRoot 'Modules\YiGuFormations')
)
$ErrorActionPreference = 'Stop'
$bin = Join-Path $Game 'bin\Win64_Shipping_Client'
foreach ($lib in 'Library','ModuleManager','Core.ViewModelCollection','CampaignSystem.ViewModelCollection','MountAndBlade.ViewModelCollection') {
    [void][Reflection.Assembly]::LoadFrom("$bin\TaleWorlds.$lib.dll")
}
$harmony=Join-Path (Split-Path (Split-Path $Game)) 'workshop\content\261550\2859188632'
if(-not (Test-Path -LiteralPath "$harmony\SubModule.xml")){$harmony=Join-Path $Game 'Modules\Bannerlord.Harmony'}
[void][Reflection.Assembly]::LoadFrom("$harmony\bin\Win64_Shipping_Client\0Harmony.dll")
$info = [TaleWorlds.ModuleManager.ModuleInfo]::new()
$info.LoadWithFullPath($Module)
if ($info.Id -ne 'YiGuFormations' -or $info.Category.ToString() -ne 'Singleplayer' -or
    $info.Type.ToString() -ne 'Community' -or $info.SubModules.Count -ne 1) {
    throw 'Unexpected module metadata'
}
foreach ($dependency in $info.DependedModules) {
    $dep = [TaleWorlds.ModuleManager.ModuleInfo]::new()
    $depDir=if($dependency.ModuleId -eq 'Bannerlord.Harmony'){$harmony}else{Join-Path $Game "Modules\$($dependency.ModuleId)"}
    $dep.LoadWithFullPath($depDir)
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
    Assert-GameCalls 'OrderController' 'SetOrder' @('OrderController.get_SelectedFormations','Formation.SetMovementOrder','Formation.SetArrangementOrder')
    Assert-GameCalls 'OrderController' 'SetOrderWithPosition' @('OrderController.get_SelectedFormations','Formation.SetMovementOrder')
    Assert-GameCalls 'OrderController' 'SetOrderWithTwoPositions' @('OrderController.get_SelectedFormations','OrderController.MoveToLineSegment')
    Assert-GameCalls 'Formation' 'set_Captain' @('Formation.OnCaptainChanged')
    Assert-GameCalls 'Formation' 'OnCaptainChanged' @('Formation.ApplyActionOnEachUnit','Mission.OnFormationCaptainChanged')
    foreach ($controller in 'BattleDeploymentMissionController','SiegeDeploymentMissionController') {
        foreach ($stage in 'OnSetupTeamsFinished','BeforeDeploymentFinished') {
            $class = $engine.MainModule.GetType("TaleWorlds.MountAndBlade.$controller")
            $handler = $class.Methods | Where-Object Name -eq $stage
            $toggle = @($handler.Body.Instructions | Where-Object { $_.Operand.Name -eq 'set_IsTeleportingAgents' })
            $flag = if($stage -eq 'OnSetupTeamsFinished'){'ldc.i4.1'}else{'ldc.i4.0'}
            if($toggle.Count -ne 1 -or $toggle[0].Previous.OpCode.Name -ne $flag){throw "$controller.$stage unexpected deployment flag"}
        }
    }
    Write-Output 'PASS: native field/siege planning flags, captain callback and selected formations for movement, arrangement, point and line orders (static).'
    Write-Output 'PASS: static engine checks for reserved slots, tick, regular order bar, AI queries, transfers and reset.'
} finally {
    $engine.Dispose()
}
$view=[Mono.Cecil.AssemblyDefinition]::ReadAssembly("$Game\Modules\Native\bin\Win64_Shipping_Client\TaleWorlds.MountAndBlade.View.dll")
$ui=[Mono.Cecil.AssemblyDefinition]::ReadAssembly("$bin\TaleWorlds.MountAndBlade.ViewModelCollection.dll")
try {
    $provider=$view.MainModule.GetType('TaleWorlds.MountAndBlade.View.VisualOrders.DefaultVisualOrderProvider')
    foreach($layout in 'GetDefaultOrders','GetLegacyOrders'){
        $code=($provider.Methods | Where-Object Name -eq $layout).Body.Instructions
        $ids=@($code|Where-Object {$_.OpCode.Name -eq 'ldstr'}|ForEach-Object Operand)
        if('order_toggle_ai' -notin $ids -or 'order_movement_charge' -notin $ids -or
           !($code|Where-Object {$_.OpCode.Name -eq 'newobj' -and $_.Operand.DeclaringType.Name -eq 'TransferTroopsVisualOrder'})){
            throw "Unexpected command IDs or transfer order in $layout"
        }
    }
    $orders='TaleWorlds.MountAndBlade.ViewModelCollection.Order'
    $open=($ui.MainModule.GetType("$orders.MissionOrderVM").Methods|Where-Object Name -eq 'OpenToggleOrder').Body.Instructions
    $action=($ui.MainModule.GetType("$orders.OrderItemVM").Methods|Where-Object Name -eq 'OnExecuteAction').Body.Instructions
    if(!($open|Where-Object {$_.Operand.Name -eq 'SelectAllFormations' -and $_.Operand.DeclaringType.Name -eq 'OrderController'}) -or
       !($action|Where-Object {$_.Operand.Name -eq 'ExecuteOrder' -and $_.Operand.DeclaringType.Name -eq 'VisualOrder'})){
        throw 'Unexpected order UI routing'
    }
    Write-Output 'PASS: default and legacy orders, automatic selection and visual command dispatch.'
} finally {
    $view.Dispose()
    $ui.Dispose()
}
& "$PSScriptRoot\VerifyGui.ps1" -Game $Game -Module $Module -Assembly $mod
& "$PSScriptRoot\VerifyGui.ps1" -Game $Game -Module $Module -Assembly $mod -Movie 'YiGuLineup'
& "$PSScriptRoot\VerifyGui.ps1" -Game $Game -Module $Module -Assembly $mod -Movie 'YiGuDeployTab'
