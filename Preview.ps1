# Offline geometry proof of both pages. Uses sample data and text placeholders.
param([string]$Root=$PSScriptRoot)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
[xml]$layout=Get-Content "$Root\Modules\YiGuFormations\GUI\Prefabs\YiGuOrders.xml" -Raw -Encoding UTF8
$icons=@{OIFollowMe="随";OICharge="攻";OIStop="止";OIMoveToPosition="移";OIAdvance="进";OIFallback="退";OIToggleFacing="向";OIGuardMe="守";OIFormLine="横";OIFormClose="盾";OIFormLoose="疏";OIFormSchiltron="方";OIFormCircular="圆";OIToggleFire="射";OIToggleFireActive="禁";OIToggleTransfer="归"}
$units=@('西凉长枪卫','白马义从','先登死士','青州兵','丹阳精兵','虎豹骑','长弓手','西凉铁骑')
$quantities=@(32,21,18,42,16,35,20,24)
$last=@('原地停止 · 横队','跟随我','向敌推进 · 盾墙','就地列阵','移至准星 · 疏散','冲锋','原地停止 · 自由射击','后退')
$rows=@(for($i=0;$i -lt 8;$i++){
    @{Title="第 $($i+9) 队";Mark=$units[$i];Key=$i+1;Active=($i -in 0,2);Detail=$last[$i];Count="$($quantities[$i]) 人";Enabled=$true}
})
$moves=@(foreach($l in (Get-Content "$Root\src\DirectOrders.cs")){
    if($l -match 'Tile\(\w+,\d+,"(.+?)","(.+?)","(.+?)"\)'){
        @{Key=$Matches[1];Title=$Matches[2];Detail=$Matches[3];Active=($Matches[1] -in 'A','X');Enabled=$true}
    }
})
$state=@{
    Banner="扩展队 8 支   ·   208 人";IsOrders=$true;IsGrid=$true;IsCombo=$true;CanSend=$true;Selection="已选 2 队   ·   50 人"
    SelectedList="队号  9、11";ModeLabel="切回直发    T";QueueText="向敌推进  +  盾墙";SearchHint="按队号或兵种查找"
    PageText="1 / 1";Squads=$rows;First=$moves[0..3];Second=$moves[4..7];Third=$moves[8..11];Fourth=$moves[12..15]
    Footer="1–8 选本页队伍     ·     0 全选扩展队     ·     退格清除     ·     滚轮翻页     ·     T 组合军令     ·     Esc 关闭"
}
$bitmap=[Drawing.Bitmap]::new(1780,1022)
$gr=[Drawing.Graphics]::FromImage($bitmap)
$gr.Clear([Drawing.Color]::FromArgb(21,24,25))
$gr.TextRenderingHint='AntiAliasGridFit'
function Get-LayoutInk([string]$hex,[double]$factor=1){
    $hex=$hex.TrimStart('#')
    $c=[Convert]::ToUInt32($hex,16)
    return [Drawing.Color]::FromArgb([int](($c -band 255)*$factor),($c -shr 24) -band 255,($c -shr 16) -band 255,($c -shr 8) -band 255)
}
function Add-PaintBox($x,$y,$width,$height,[string]$fill,[string]$line=''){
    $brush=[Drawing.SolidBrush]::new((Get-LayoutInk $fill))
    $gr.FillRectangle($brush,$x,$y,$width,$height);$brush.Dispose()
    if($line){$pen=[Drawing.Pen]::new((Get-LayoutInk $line),1);$gr.DrawRectangle($pen,$x,$y,$width-1,$height-1);$pen.Dispose()}
}
function Add-LayoutText($x,$y,$width,$height,$text,$size,$color,$align='Center',$top=$false) {
    $fmt=[Drawing.StringFormat]::new()
    $fmt.Alignment=if($align -eq 'Left'){'Near'}elseif($align -eq 'Right'){'Far'}else{'Center'}
    $fmt.LineAlignment=if($top){'Near'}else{'Center'}
    $brush=[Drawing.SolidBrush]::new((Get-LayoutInk $color))
    $font=[Drawing.Font]::new("楷体",[float]$size,[Drawing.FontStyle]::Regular,[Drawing.GraphicsUnit]::Pixel)
    $area=[Drawing.RectangleF]::new($x,$y,$width,$height)
    $measured=$gr.MeasureString([string]$text,$font,[int]$width,$fmt)
    if($measured.Height -gt $height+2){Write-Output "Check height $($measured.Height) vs $height · $text"}
    $gr.DrawString([string]$text,$font,$brush,$area,$fmt)
    $brush.Dispose();$fmt.Dispose();$font.Dispose()
}
function Add-LayoutNode($item,$ctx,$px,$py){
    $x=$px+[int]$item.PositionXOffset;$y=$py+[int]$item.PositionYOffset
    $width=[int]$item.SuggestedWidth;$height=[int]$item.SuggestedHeight
    if($item.IsVisible -and !$ctx[$item.IsVisible.TrimStart('@')]){return}
    if($item.LocalName -eq 'NavigatableListPanel'){
        $items=$ctx[$item.DataSource.Trim('{}')]
        $tpl=$item.ItemTemplate.FirstChild
        foreach($row in $items){
            Add-LayoutNode $tpl $row $x $y
            if($item.'StackLayout.LayoutMethod' -like 'Horizontal*'){$x+=[int]$tpl.SuggestedWidth}else{$y+=[int]$tpl.SuggestedHeight}
        }
        return
    }
    if($item.DataSource){$ctx=$ctx[$item.DataSource.Trim('{}')]}
    if($item.Sprite -eq 'BlankWhiteSquare_9'){Add-PaintBox $x $y $width $height $item.Color}
    if($item.Sprite -like '*\canvas'){Add-PaintBox $x $y $width $height '624734FF'}
    if($item.Sprite -like '*\divider'){Add-PaintBox $x ($y+8) $width 2 'BFA067FF'}
    if($item.Sprite -like '*portrait_slot'){Add-PaintBox $x $y $width $height '293737FF' 'B69965FF';Add-PaintBox ($x+4) ($y+4) ($width-8) ($height-8) '262F30FF' '927A53FF'}
    if($item.Sprite -like 'Order\ItemIconsRound*'){
        $sign=$icons[($item.Sprite -split '\\')[-1]]
        $pen=[Drawing.Pen]::new((Get-LayoutInk 'CFA969FF'),1.6)
        $gr.DrawEllipse($pen,$x+4,$y+4,$width-8,$height-8);$pen.Dispose()
        Add-LayoutText $x $y $width $height $sign 28 'ECC584FF'
    }
    if($item.Sprite -eq 'frame_9'){Add-PaintBox $x $y $width $height '00000000' 'D0AB6DFF';Add-PaintBox ($x-6) ($y-6) ($width+12) ($height+12) '00000000' '987653FF'}
    if($item.LocalName -eq 'ButtonWidget'){
        if($item.Brush -eq 'Popup.SelectionElement.Tuple'){Add-PaintBox ($x+2) ($y+2) ($width-4) ($height-4) '323937FF' '5F5441FF'}
        else {Add-PaintBox ($x+1) ($y+1) ($width-2) ($height-2) '48392CFF' 'B4945EFF'}
        if($item.Brush -eq 'Popup.CloseButton'){Add-LayoutText $x $y $width $height '×' 34 'E3BE84FF'}
    }
    if($item.LocalName -eq 'BrushWidget'){Add-PaintBox $x $y $width $height '181D1CFF' '90774FFF'}
    if($item.LocalName -eq 'EditableTextWidget'){$v=$ctx[$item.Text.TrimStart('@')];if(!$v){$v=$ctx['SearchHint']};Add-LayoutText $x $y $width $height $v $item.'Brush.FontSize' 'F2DCB6FF' 'Left'}
    if($item.LocalName -eq 'TextWidget'){
        $value=$item.GetAttribute('Text')
        if($value.StartsWith('@')){$value=$ctx[$value.Substring(1)]}
        Add-LayoutText $x $y $width $height $value $item.'Brush.FontSize' $item.'Brush.FontColor' $item.'Brush.TextHorizontalAlignment' ($item.'Brush.TextVerticalAlignment' -eq 'Top')
    }
    foreach($child in $item.SelectNodes('Children/*')) {Add-LayoutNode $child $ctx $x $y}
    if($item.IsEnabled -like '@*' -and !$ctx[$item.IsEnabled.TrimStart('@')]){Add-PaintBox $x $y $width $height '10141579'}
}

function Write-BoardPreview([string]$Name){
    $gr.Clear([Drawing.Color]::FromArgb(15,20,22))
    Add-LayoutNode $layout.SelectSingleNode("//*[@Id='OrdersBoard']") $state 30 30
    Add-LayoutText 50 992 1680 29 '界面示意    ·    模拟数据    ·    游戏内显示原生图标与兵种肖像' 18 'B7B4A8FF'
    $bitmap.Save("$Root\$Name.png",[Drawing.Imaging.ImageFormat]::Png)
}
try{
    Write-BoardPreview 'orders'
    $state.IsOrders=$false;$state.IsGrid=$false;$state.IsSplit=$true
    $state.TroopCount="二    选择兵种  7";$state.SwitchLabel="按装备分类";$state.SearchHint="查找兵种或分类"
    $state.SourcePage="1 / 2";$state.ChosenName=$units[0];$state.Available="可调 32 人";$state.Amount="20"
    $state.ExtraNumber="17";$state.IsExtra=$true;$state.CanExtend=$true;$state.CanSubmit=$true
    $state.ReviewLine="调出 20 人    →    第 17 队    ·    余 12 人"
    $state.Footer="滚轮分栏翻页     ·     点击人数可直接输入     ·     原版队用数字键指挥，扩展队用 Ctrl + N     ·     Esc 关闭"
    $state.Sources=@(@{Title="未分队兵力";Detail="跳过已单独分出的队伍";Count="184 人";Mark="全";Enabled=$true;Active=$true})
    $state.Sources+=@(foreach($i in 1,2,3,4,9,10){
        $info=@{1='西凉长枪卫 等';2='长弓手';3='虎豹骑';4='白马义从';9='西凉长枪卫';10='白马义从'}
        $count=@{1=108;2=20;3=35;4=21;9=32;10=21}
        @{Title="第 $i 队";Mark=if($i -gt 8){'扩'}else{'原'};Detail=$info[$i];Count="$($count[$i]) 人";Enabled=$true}
    })
    $state.Troops=@(foreach($i in 0..6){
        @{Title=$units[$i];Mark=$units[$i][0];ShowMark=$true;Enabled=$true;Detail="第$(@(1,4,1,1,1,3,2)[$i])队 $($quantities[$i])人";Count="$($quantities[$i]) 人";Active=$i -eq 0}
    })
    $state.TopSlots=@(foreach($i in 1..4){@{Title="第 $i 队";Detail="$(@(108,20,35,21)[$i-1]) 人";Enabled=$false;Locked=$true}})
    $state.BottomSlots=@(foreach($i in 5..8){@{Title="第 $i 队";Detail="空位";Enabled=$true}})
    Write-BoardPreview 'split'
}finally{$gr.Dispose();$bitmap.Dispose()}
