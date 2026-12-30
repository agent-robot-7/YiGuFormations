# Offline layout proofs. Capture the real panel view models with simulated troops,
# then replay from the JSON and the current Gauntlet XML without starting a game.
param(
    [string]$Root=$PSScriptRoot,
    [string]$Game=([IO.Path]::Combine([Environment]::GetFolderPath("ProgramFilesX86"), "Steam\steamapps\common\Mount & Blade II Bannerlord")),
    [string]$Destination=$Root,
    [string[]]$Only=@(),
    [switch]$Capture,
    [switch]$NativeText,
    [switch]$Strict
)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
$proofs=Join-Path $Root 'preview.json'

function Read-BoardState($model) {
    $fields=[ordered]@{}
    foreach($p in $model.GetType().GetProperties()){
        if(!$p.IsDefined([TaleWorlds.Library.DataSourceProperty],$true)){continue}
        $value=$p.GetValue($model)
        if($value -is [Collections.IEnumerable] -and $value -isnot [string]){
            $fields[$p.Name]=@(foreach($row in $value){Read-BoardState $row})
        }else{$fields[$p.Name]=$value}
    }
    return $fields
}

function New-SampleBoards {
    $bin=Join-Path $Game 'bin\Win64_Shipping_Client'
    $file=Join-Path $Root '.checks\Simulation.exe'
    if(!(Test-Path -LiteralPath $file)){throw 'Run Test.ps1 before capturing live view models.'}
    foreach($name in 'Library','Core','ObjectSystem','SaveSystem','Localization'){
        [void][Reflection.Assembly]::LoadFrom("$bin\TaleWorlds.$name.dll")
    }
    $assembly=[Reflection.Assembly]::LoadFrom($file)
    $simulation=$assembly.GetType('Simulation',$true)
    $flags=[Reflection.BindingFlags]'NonPublic,Public,Static,Instance'
    function Invoke-SampleMethod([string]$name,[object[]]$values=@()){
        $simulation.GetMethod($name,$flags).Invoke($null,$values)
    }
    function New-SampleModel([string]$name,[object[]]$values){
        $constructor=$assembly.GetType("YiGuFormations.$name",$true).GetConstructors($flags) |
            Where-Object {$_.GetParameters().Count -eq $values.Count}
        $constructor.Invoke($values)
    }
    [void](Invoke-SampleMethod 'Reset')
    $units=@(
        # Source formation, name, culture, tier, quantity and equipment.
        @(1,'西凉长枪卫','雍凉',4,22,'spear'), @(1,'荆州枪阵武卫','荆州',5,14,'spear'),
        @(1,'中原长戟甲士','兖州',4,24,'ji'), @(1,'幽州重装剑士','幽州',4,17,'shield'),
        @(1,'中垒禁军','兖州',6,18,'shield'), @(1,'河朔私兵','卡拉德',1,12,'shield'),
        @(1,'重装大戟士','冀州',6,21,'ji'), @(1,'并州材士','并州',2,12,'heavy'),
        @(2,'飘雪长弓','青州',6,18,'bow'), @(2,'中原射声引强','兖州',5,38,'bow'),
        @(2,'幽云劲弓手','幽州',5,16,'bow'), @(2,'十二石弩士','冀州',6,19,'crossbow'),
        @(3,'西凉铁骑','雍凉',6,16,'lance'), @(3,'并州狼骑','并州',7,12,'lance'),
        @(3,'虎豹骑','兖州',7,14,'lance'), @(3,'幽州轻骑','幽州',3,15,'horse'),
        @(3,'渔阳突骑','幽州',6,11,'horse'), @(4,'白马义从','幽州',7,32,'mountedBow'),
        @(4,'上谷骑射','幽州',6,13,'mountedBow'), @(4,'代北骑射','并州',6,17,'mountedBolt')
    )
    $classes=@{spear='TwoHandedPolearm';ji='TwoHandedPolearm';shield='OneHandedSword';bow='Bow';crossbow='Crossbow';horse='OneHandedSword';mountedBow='Bow';heavy='TwoHandedAxe';lance='TwoHandedPolearm';mountedBolt='Crossbow'}
    # Coprime name pools give distinct, reproducible muster entries.
    $families='郭周李侯陈张刘赵郑王薛崔顾余唐杜许吴申马蒋徐曹'
    $given='进衡毅兴平烈朔策杰安达恭清义威荣宣朗承'
    $honours=@('虎牢卫士','破阵先锋','北地骁勇','百战老卒','铁壁')
    $serial=0
    foreach($u in $units){
        $slot,$name,$culture,$tier,$count,$gear=$u
        $weapon=Invoke-SampleMethod 'Weapon' @($gear,[TaleWorlds.Core.WeaponClass[]]@($classes[$gear]))
        for($i=0;$i -lt $count;$i++){
            $a=Invoke-SampleMethod 'Add' @($slot,"sample_$name",$name)
            $a.Character.Tier=$tier
            $a.Character.CultureId="sample_$culture";$a.Character.CultureName=$culture
            # Interleave the service numbers across troop types.
            $a.ServiceNo=1001+(113*$serial)%361
            $a.ServiceName=[string]$families[$serial%$families.Length]+$given[$serial%$given.Length]
            $a.ServiceTitle=if($serial%3 -eq 0){$honours[$serial%$honours.Count]}else{''}
            $serial++
            $a.HasMount=$gear -in 'horse','mountedBow','lance','mountedBolt'
            $a.HasShieldCached=$gear -eq 'shield'
            $a.Equipment[0]=$weapon
        }
    }
    foreach($hero in '马超','马岱','庞德','黄忠','赵云','徐庶','魏延','关平','廖化'){
        [void](Invoke-SampleMethod 'OfficerAt' @(1,"hero_$hero",$hero))
    }
    $battle=Invoke-SampleMethod 'CurrentBattle'
    # A nonexistent path is sufficient. No preset can be loaded or saved here.
    $store=New-SampleModel 'PlanStore' @([IO.Path]::Combine($Root,'.checks','preview-'+[guid]::NewGuid()))
    $states=[ordered]@{}
    foreach($kind in 'preview','tier','name','culture','group'){
        $panel=New-SampleModel 'PlanVM' @($battle,$true,$null,$store,1,$null)
        switch($kind){
            'preview' {$panel.ExecuteRole();$title='长杆步兵'}
            'tier' {$panel.ExecuteTier();$title='6 阶'}
            'name' {$panel.ExecuteName();$title=$panel.Types[0].Title}
            'culture' {$panel.ExecuteCulture();$title='幽州'}
            'group' {
                $panel.ExecuteCulture()
                ($panel.Types|Where-Object Title -eq '幽州').ExecuteBrowse()
                $title='白马义从'
            }
        }
        $pick=$panel.Types|Where-Object Title -eq $title
        if(!$pick){throw "Missing preview row $title in $kind"}
        $pick.ExecutePick()
        $panel.Amount=([math]::Min(20,[int]$panel.Amount)).ToString()
        $panel.ExecutePosition()
        ($panel.People|Where-Object Title -eq '马超').ExecutePick()
        ($panel.People|Where-Object Title -eq '马岱').ExecuteMember()
        $states["deployment-$kind"]=Read-BoardState $panel
    }
    # Start with 20 White Horse Volunteers. Use the same controls as the
    # player to form a mixed cavalry unit, then add its last rider by name.
    $panel.ExecuteCrew()
    $panel.ExecuteCrewKinds()
    foreach($troop in '西凉铁骑','并州狼骑','虎豹骑','渔阳突骑','上谷骑射','代北骑射','幽州轻骑'){
        $panel.CrewQuery=$troop
        $candidate=$panel.Recruits|Where-Object Title -eq $troop
        if(!$candidate){throw "Missing crew candidate $troop"}
        if($troop -in '西凉铁骑','并州狼骑','虎豹骑'){$candidate.ExecuteMember()}
        else{$candidate.ExecutePick()}
    }
    $panel.ExecuteCrewNames()
    $panel.CrewQuery='虎豹骑'
    $panel.Recruits[0].ExecutePick()
    $panel.ExecuteClearCrew()
    if(!$panel.CrewNames -or $panel.MemberTotal -ne '40 人'){throw "Unexpected crew: $($panel.CrewSummary)"}
    $states['crew-names']=Read-BoardState $panel
    $panel.ExecuteCrewKinds()
    if(!$panel.CrewKinds -or $panel.Members.Count -ne 8){throw "Unexpected troop mix: $($panel.CrewSummary)"}
    $states['crew-kinds']=Read-BoardState $panel
    $orders=New-SampleModel 'OrdersVM' @($battle,$false,$null,$null,$null)
    $orders.ExecuteName()
    $orders.Troops[0].ExecuteChoose()
    $orders.ExecuteHalf()
    $states['split-preview']=Read-BoardState $orders
    return $states
}
if($Capture -or !(Test-Path -LiteralPath $proofs)){
    $samples=New-SampleBoards
    [IO.File]::WriteAllText($proofs,($samples|ConvertTo-Json -Depth 9))
}
$states=Get-Content -LiteralPath $proofs -Raw -Encoding utf8|ConvertFrom-Json -AsHashtable
$gui=Join-Path $Root 'Modules\YiGuFormations\GUI\Prefabs'
$plan=[xml](Get-Content -Raw -LiteralPath "$gui\YiGuLineup.xml" -Encoding utf8)
$split=[xml](Get-Content -Raw -LiteralPath "$gui\YiGuOrders.xml" -Encoding utf8)
[void][IO.Directory]::CreateDirectory($Destination)
$warnings=[Collections.Generic.List[string]]::new()
# Optional native line wrapping pass. The PNG uses a Windows font approximation.
if($NativeText){
    foreach($name in 'Library','InputSystem','TwoDimension','GauntletUI'){
        [void][Reflection.Assembly]::LoadFrom("$Game\bin\Win64_Shipping_Client\TaleWorlds.$name.dll")
    }
    $depot=[TaleWorlds.Library.ResourceDepot]::new()
    $depot.AddLocation("$Game\","GUI\GauntletUI\")
    foreach($folder in 'Native','SandBox','YiGuThreeKingdoms'){$depot.AddLocation("$Game\Modules\$folder\",'GUI\')}
    $depot.CollectResources()
    $atlas=[TaleWorlds.TwoDimension.SpriteData]::new('SpriteData')
    $atlas.Load($depot)
    $fontSet=[TaleWorlds.GauntletUI.FontFactory]::new($depot)
    $fontSet.LoadAllFonts($atlas)
    $fontSet.OnLanguageChange('简体中文')
    $resolver=$fontSet.GetType().GetMethod('GetUsableFontForCharacter').CreateDelegate([System.Func[int,TaleWorlds.TwoDimension.Font]],$fontSet)
    $styles=[TaleWorlds.GauntletUI.BrushFactory]::new($depot,'Brushes',$atlas,$fontSet)
    foreach($style in 'Base','LZ201Official'){$styles.LoadBrushFile($style)}
    $inkFont=$styles.GetBrush('Official.Ink').DefaultStyle.Font
    if($inkFont.Name -ne 'simkai'){throw 'Expected YiGu Chinese text style.'}
    $measures=[Collections.Generic.HashSet[string]]::new()
}
function Test-NativeText([string]$text,[float]$points,[int]$width,[int]$height){
    if(!$measures.Add("$width/$height/$points/$text")){return}
    foreach($ch in $text.ToCharArray()){
        if([int]$ch -gt 126 -and !$inkFont.Characters.ContainsKey([int]$ch)){
            $warnings.Add(("$view unavailable glyph U+{0:X4} in $text" -f [int]$ch))
        }
    }
    foreach($ratio in 1.0,0.6666667,0.5442177,2.0){
        $w=[int][math]::Floor($width*$ratio)
        $h=[int][math]::Floor($height*$ratio)
        $line=[TaleWorlds.TwoDimension.Text]::new($w,$h,$inkFont,$resolver)
        $line.CurrentLanguage=$fontSet.CurrentLanguage
        $line.FontSize=$points*$ratio
        $line.Value=$text
        $needed=$line.GetPreferredSize($true,$w,$false,0,$atlas,1)
        if($needed.Y -gt $h+1 -or $needed.X -gt $w+1){
            $warnings.Add("$view $width x $height ($points pt at $ratio) needs $needed vs $w x $h for $text")
            break
        }
    }
}
$buttons=[Collections.Generic.List[object]]::new()
$bitmap=[Drawing.Bitmap]::new(1780,1022)
$gr=[Drawing.Graphics]::FromImage($bitmap)
$gr.TextRenderingHint='AntiAlias'
function Get-LayoutInk([string]$hex){
    $c=[Convert]::ToUInt32($hex.TrimStart('#'),16)
    return [Drawing.Color]::FromArgb($c -band 255,($c -shr 24) -band 255,($c -shr 16) -band 255,($c -shr 8) -band 255)
}
function Add-PaintBox($x,$y,$width,$height,[string]$fill,[string]$line=''){
    $brush=[Drawing.SolidBrush]::new((Get-LayoutInk $fill))
    $gr.FillRectangle($brush,$x,$y,$width,$height);$brush.Dispose()
    if($line){
        $pen=[Drawing.Pen]::new((Get-LayoutInk $line),1)
        $gr.DrawRectangle($pen,$x,$y,$width-1,$height-1);$pen.Dispose()
    }
}
function Add-LayoutText($x,$y,$width,$height,$text,$size,$color,$align='Center',$top=$false){
    if([string]::IsNullOrEmpty($text)){return}
    if($NativeText -and $y -lt 990){Test-NativeText $text $size $width $height}
    $fmt=[Drawing.StringFormat]::new()
    $fmt.Alignment=if($align -eq 'Left'){'Near'}elseif($align -eq 'Right'){'Far'}else{'Center'}
    $fmt.LineAlignment=if($top){'Near'}else{'Center'}
    $brush=[Drawing.SolidBrush]::new((Get-LayoutInk $color))
    $font=[Drawing.Font]::new('楷体',[float]$size,[Drawing.FontStyle]::Regular,[Drawing.GraphicsUnit]::Pixel)
    $area=[Drawing.RectangleF]::new($x,$y,$width,$height)
    $measured=$gr.MeasureString([string]$text,$font,[int]$width,$fmt)
    if($measured.Height -gt $height+2 -or $measured.Width -gt $width+2){
        $warnings.Add("$view at $x,$y expected $width x $height, measured $measured for $text")
    }
    $gr.DrawString([string]$text,$font,$brush,$area,$fmt)
    $brush.Dispose();$fmt.Dispose();$font.Dispose()
}
function Get-Field([string]$key,$ctx){
    if(!$key.StartsWith('@')){return $key}
    $property=$key.Substring(1)
    if(!$ctx.Contains($property)){throw "$view missing binding $key"}
    return $ctx[$property]
}
function Add-LayoutNode($item,$ctx,$px,$py){
    if($item.IsVisible -and !(Get-Field $item.IsVisible $ctx)){return}
    $x=$px+[int]$item.PositionXOffset;$y=$py+[int]$item.PositionYOffset
    $width=[int]$item.SuggestedWidth;$height=[int]$item.SuggestedHeight
    if($item.LocalName -in 'NavigatableListPanel','ListPanel'){
        $list=$item.DataSource.Trim('{}')
        if(!$ctx.Contains($list)){throw "$view missing list $list"}
        $items=$ctx[$list]
        $tpl=$item.SelectSingleNode('ItemTemplate/*[1]')
        $horizontal=$item.'StackLayout.LayoutMethod' -like 'Horizontal*'
        if(($horizontal -and $items.Count*[int]$tpl.SuggestedWidth -gt $width) -or
           (!$horizontal -and $items.Count*[int]$tpl.SuggestedHeight -gt $height)){
            $warnings.Add("$view $list has $($items.Count) items and exceeds $width x $height")
        }
        foreach($row in $items){
            Add-LayoutNode $tpl $row $x $y
            if($horizontal){$x+=[int]$tpl.SuggestedWidth}else{$y+=[int]$tpl.SuggestedHeight}
        }
        return
    }
    if($item.DataSource){$ctx=$ctx[$item.DataSource.Trim('{}')]}
    if($item.LocalName -in 'ButtonWidget','EditableTextWidget'){
        $label=if($item.LocalName -eq 'ButtonWidget'){$item.'Command.Click'}else{$item.GetAttribute('Text')}
        $area=[Drawing.Rectangle]::new($x,$y,$width,$height)
        foreach($button in $buttons){
            if($area.IntersectsWith($button.Area)){
                $warnings.Add("$view $label overlaps $($button.Label): $area and $($button.Area)")
            }
        }
        $buttons.Add(@{Label=$label;Area=$area})
    }
    if($item.Sprite -eq 'BlankWhiteSquare_9'){Add-PaintBox $x $y $width $height $item.Color}
    if($item.Sprite -like '*\canvas'){Add-PaintBox $x $y $width $height '624734FF'}
    if($item.Sprite -like '*\divider'){Add-PaintBox $x ($y+8) $width 2 'BFA067FF'}
    if($item.Sprite -like '*portrait_slot'){
        Add-PaintBox $x $y $width $height '293737FF' 'B69965FF'
        Add-PaintBox ($x+4) ($y+4) ($width-8) ($height-8) '262F30FF' '927A53FF'
    }
    if($item.LocalName -eq 'ButtonWidget'){
        if($item.Brush -eq 'Popup.SelectionElement.Tuple'){
            Add-PaintBox ($x+1) ($y+1) ($width-2) ($height-2) '192C2CFF'
        }else{
            Add-PaintBox ($x+5) ($y+3) ($width-10) ($height-6) '32261FFF' '887252FF'
            Add-PaintBox ($x+8) ($y+6) ($width-16) ($height-12) '221C18FF' '524234FF'
        }
        if($item.Brush -eq 'Popup.CloseButton'){Add-LayoutText $x $y $width $height '×' 34 'E3BE84FF'}
    }
    if($item.LocalName -eq 'BrushWidget'){Add-PaintBox $x $y $width $height '181D1CFF' '90774FFF'}
    if($item.LocalName -eq 'EditableTextWidget'){
        $value=Get-Field $item.GetAttribute('Text') $ctx
        $ink='FFF2D7FF'
        if(!$value){$value=Get-Field $item.DefaultSearchText $ctx;$ink='C7C4B3FF'}
        Add-LayoutText $x $y $width $height $value $item.'Brush.FontSize' $ink 'Left'
    }
    if($item.LocalName -eq 'TextWidget'){
        $value=Get-Field $item.GetAttribute('Text') $ctx
        Add-LayoutText $x $y $width $height $value $item.'Brush.FontSize' $item.'Brush.FontColor' $item.'Brush.TextHorizontalAlignment' ($item.'Brush.TextVerticalAlignment' -eq 'Top')
    }
    foreach($child in $item.SelectNodes('Children/*')){Add-LayoutNode $child $ctx $x $y}
    if($item.IsEnabled -and !(Get-Field $item.IsEnabled $ctx)){
        Add-PaintBox $x $y $width $height '10141579'
    }
}
# Keep the four deployment selectors side by side at their original resolution.
$overviewTabs=@('deployment-preview','deployment-tier','deployment-name','deployment-culture')
$overview=$null
try{
    if(!$Only.Count){
        $overview=[Drawing.Bitmap]::new(1206,1558)
        $canvas=[Drawing.Graphics]::FromImage($overview)
        $canvas.Clear([Drawing.Color]::FromArgb(20,36,37))
    }
    foreach($name in $Only){
        if(!$states.Contains($name)){throw "No preview named $name"}
    }
    foreach($view in $states.Keys){
        if($Only.Count -and $view -notin $Only){continue}
        $buttons.Clear()
        $gr.Clear([Drawing.Color]::FromArgb(15,20,22))
        $state=$states[$view]
        if($view -like 'split-*'){$layout=$split;$label='战中调兵'}
        elseif($view -like 'crew-*'){$layout=$plan;$label='查看队员'}
        else{$layout=$plan;$label='战前部署'}
        Add-LayoutNode $layout.SelectSingleNode("//*[@Id='OrdersBoard']") $state 30 30
        Add-LayoutText 50 992 1680 29 "精细编组 3.1    ·    $label    ·    离线示例，人物与兵力为模拟数据" 18 'B7B4A8FF'
        if($overview -and $view -in $overviewTabs){
            $index=$overviewTabs.IndexOf($view)
            $target=[Drawing.Rectangle]::new(24+591*($index%2),24+748*($index -shr 1),567,724)
            $canvas.DrawImage($bitmap,$target,[Drawing.Rectangle]::new(542,142,567,724),[Drawing.GraphicsUnit]::Pixel)
        }
        $bitmap.Save("$Destination\$view.png",[Drawing.Imaging.ImageFormat]::Png)
    }
    if($overview){
        & {
            $gr=$canvas;$gr.TextRenderingHint='AntiAlias'
            Add-LayoutText 24 1508 1158 31 '精细编组 3.1    ·    战前选兵    ·    离线示例，兵力为模拟数据' 20 'B7B4A8FF'
        }
        $overview.Save("$Destination\selector-overview.png",[Drawing.Imaging.ImageFormat]::Png)
    }
}finally{
    if($overview){$canvas.Dispose();$overview.Dispose()}
    $gr.Dispose();$bitmap.Dispose()
}
if($NativeText){"Measured $($measures.Count) distinct text layouts at four game scales."}
if($Strict -and $warnings.Count){throw ($warnings -join [Environment]::NewLine)}
foreach($warning in $warnings){Write-Warning $warning}
