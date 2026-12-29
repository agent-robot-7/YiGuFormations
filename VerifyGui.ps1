param(
    [Parameter(Mandatory)][string]$Game,
    [Parameter(Mandatory)][string]$Module,
    [Parameter(Mandatory)][Reflection.Assembly]$Assembly,
    [string]$Movie='YiGuOrders'
)
$ErrorActionPreference='Stop'
$bin=Join-Path $Game 'bin\Win64_Shipping_Client'
$file=Join-Path $Module "GUI\Prefabs\$Movie.xml"

# Resolve actual widgets and run the game's own XML parser with the data
# binding extension enabled. This also parses the item templates of lists.
$types=@{}
foreach($name in 'Library','InputSystem','TwoDimension','GauntletUI','GauntletUI.PrefabSystem','GauntletUI.Data','GauntletUI.ExtraWidgets','MountAndBlade.GauntletUI.Widgets') {
    $lib=[Reflection.Assembly]::LoadFrom("$bin\TaleWorlds.$name.dll")
    try {$entries=$lib.GetTypes()} catch [Reflection.ReflectionTypeLoadException] {$entries=$_.Exception.Types}
    foreach($type in $entries) {if($type){$types[$type.Name]=$type}}
}
$ctx=[TaleWorlds.GauntletUI.PrefabSystem.PrefabExtensionContext]::new()
$attrs=[TaleWorlds.GauntletUI.PrefabSystem.WidgetAttributeContext]::new()
$binding=[TaleWorlds.GauntletUI.Data.PrefabDatabindingExtension]::new()
$ctx.AddExtension($binding)
$binding.GetType().GetMethod('RegisterAttributeTypes',[Reflection.BindingFlags]'NonPublic,Instance').Invoke($binding,@($attrs))
$prefab=[TaleWorlds.GauntletUI.PrefabSystem.WidgetPrefab]::LoadFrom($ctx,$attrs,$file)
if(!$prefab.RootTemplate){throw "No root widget in $file"}
function Measure-WidgetTree($node) {
    $count=1
    for($i=0;$i -lt $node.ChildCount;$i++) { $count+=Measure-WidgetTree $node.GetChildAt($i) }
    $tpl=$node.GetExtensionData[TaleWorlds.GauntletUI.Data.ItemTemplateUsage]()
    if($tpl){$count+=Measure-WidgetTree $tpl.DefaultItemTemplate}
    return $count
}
$n=Measure-WidgetTree $prefab.RootTemplate
[xml]$doc=Get-Content -LiteralPath $file -Raw -Encoding utf8
$all=$doc.SelectNodes('/Prefab/Window/* | //Children/* | //ItemTemplate/*')
if($n -ne $all.Count){throw "Widget mismatch $n vs $($all.Count)"}

$brushes=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
foreach($folder in 'Native','SandBox','YiGuThreeKingdoms'){
    foreach($path in Get-ChildItem -LiteralPath "$Game\Modules\$folder\GUI\Brushes" -File -Filter '*.xml' -Recurse){
        $raw=[IO.File]::ReadAllText($path.FullName)
        foreach($match in [regex]::Matches($raw,'<Brush\s+Name="([^"]+)"')){[void]$brushes.Add($match.Groups[1].Value)}
    }
}
$sprites=[IO.File]::ReadAllText("$Game\Modules\Native\GUI\NativeSpriteData.xml")
$vmName=@{YiGuOrders='OrdersVM';YiGuLineup='PlanVM';YiGuDeployTab='DeployTab'}[$Movie]
$rowName=if($Movie -eq 'YiGuLineup'){'PlanLineVM'}else{'OrderRowVM'}
$vm=$Assembly.GetType("YiGuFormations.$vmName",$true)
$row=$Assembly.GetType("YiGuFormations.$rowName",$true)
function Get-ModelProperty([type]$owner,[string]$name) {
    $p=$owner.GetProperty($name)
    if(!$p -or !$p.GetGetMethod() -or !$p.IsDefined([TaleWorlds.Library.DataSourceProperty],$true)){
        throw "Not an exposed property $($owner.Name).$name"
    }
    return $p
}
function Test-FixedAxis($e,[string]$axis,[string]$dimension,[string]$align,[string]$end){
    if($e.GetAttribute($dimension+'SizePolicy') -ne 'Fixed'){return}
    $suggested='Suggested'+$dimension
    $parent=$e.SelectSingleNode("ancestor::*[@$suggested][1]")
    if(!$parent -or $parent.GetAttribute($dimension+'SizePolicy') -ne 'Fixed'){return}
    $available=[double]$parent.GetAttribute($suggested)
    $size=[double]$e.GetAttribute($suggested)
    $position=[double]$e.GetAttribute('Position'+$axis+'Offset')
    $alignment=$e.GetAttribute($align+'Alignment')
    if($alignment -eq 'Center'){$position+=($available-$size)/2}
    if($alignment -eq $end){$position+=$available-$size}
    if($position -lt 0 -or $position+$size -gt $available){
        throw "Overflow on $axis ($position + $size of $available) for $($e.OuterXml.Substring(0,[Math]::Min(235,$e.OuterXml.Length)))"
    }
}
$bound=0
foreach($e in $all){
    $kind=$e.LocalName
    $type=$types[$kind]
    if(!$type -or $type.Name -cne $kind){throw "No widget $kind"}
    if($kind -eq 'NavigationScopeTargeter' -and $e.ScopeParent -match '^\.\.\\([^\\]+)$'){
        $scope=$Matches[1]
        if(@($e.ParentNode.ChildNodes | Where-Object Id -CEQ $scope).Count -ne 1){
            throw "Invalid navigation scope target $scope"
        }
    }
    $source=if($e.SelectSingleNode('ancestor::ItemTemplate')){$row}else{$vm}
    foreach($attr in $e.Attributes){
        $key=$attr.LocalName; $v=$attr.Value
        if($key -eq 'DataSource'){
            $p=Get-ModelProperty $source $v.Trim('{}')
            if($e.SelectSingleNode('ItemTemplate') -and $row -notin $p.PropertyType.GetGenericArguments()){
                throw "Expected $row list on $v"
            }
            $bound++
            continue
        }
        if($key.StartsWith('Command.')){
            $command=$source.GetMethod($v,[type[]]@())
            if(!$command -or $command.IsStatic -or $command.ReturnType -ne [void]){throw "Invalid command $v on $source"}
            $bound++
            continue
        }
        if($key -eq 'Brush' -and !$brushes.Contains($v)){throw "Missing brush $v"}
        if($key -eq 'Sprite' -and !$sprites.Contains("<Name>$v</Name>")){throw "Missing sprite $v"}
        $property=if($key.StartsWith('Brush.')){$types['Brush'].GetProperty($key.Substring(6))}
            elseif($key -eq 'StackLayout.LayoutMethod'){$type.GetProperty('StackLayout').PropertyType.GetProperty('LayoutMethod')}
            else{$type.GetProperty($key)}
        if(!$property){throw "Unknown attribute $kind.$key"}
        if($v.StartsWith('@')){
            $p=Get-ModelProperty $source $v.Substring(1)
            if($p.PropertyType -ne $property.PropertyType){throw "Invalid binding $source.$v to $kind.$key"}
            if($kind -eq 'EditableTextWidget' -and $key -eq 'Text' -and !$p.GetSetMethod()){throw "Missing text setter on $v"}
            $bound++
        }elseif($property.PropertyType.IsEnum){[void][Enum]::Parse($property.PropertyType,$v)}
    }
    Test-FixedAxis $e 'X' 'Width' 'Horizontal' 'Right'
    Test-FixedAxis $e 'Y' 'Height' 'Vertical' 'Bottom'
}
if($Movie -eq 'YiGuDeployTab'){
    Write-Output "PASS: deployment tab, $n widgets, $bound bindings"
    return
}
$sheet=$doc.SelectSingleNode("//*[@Id='OrdersBoard']")
if(!$sheet -or $sheet.HorizontalAlignment -ne 'Center' -or $sheet.VerticalAlignment -ne 'Center' -or
    $sheet.SuggestedWidth -ne '1720' -or $sheet.SuggestedHeight -ne '960'){
    throw 'Expected a centered 1720 x 960 OrdersBoard.'
}
# UIContext.UpdateScale at the default scale modifier. This is a geometry
# check only; the game's renderer and text shaping are not running here.
$sizes=@(@(1024,768),@(1280,720),@(1366,768),@(1920,1080),@(2560,1080),@(3840,2160),@(1080,2340))
foreach($size in $sizes){
    $scale=[Math]::Min($size[0]/(1920*0.98),$size[1]/1080)
    if((28+[int]$sheet.SuggestedWidth)*$scale -ge $size[0] -or (28+[int]$sheet.SuggestedHeight)*$scale -ge $size[1]){
        throw "Overflow at $size"
    }
}
Write-Output "PASS: native prefab, $n widgets, $bound bindings/commands, brush and sprite references, $($sizes.Count) layout sizes (geometry only)."
