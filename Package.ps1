$ErrorActionPreference='Stop'
$ff=$PSScriptRoot
$dest=Join-Path $ff ("check-"+[guid]::NewGuid().ToString('N').Substring(0,8))
foreach($source in $false,$true){
    $suffix=if($source){'-source'}else{''}
    $file=Join-Path $ff "YiGuFormations-v3.1.1$suffix.zip"
    $paths=@('Modules/YiGuFormations/SubModule.xml','Modules/YiGuFormations/GUI/Prefabs/YiGuDeployTab.xml','Modules/YiGuFormations/GUI/Prefabs/YiGuLineup.xml','Modules/YiGuFormations/GUI/Prefabs/YiGuOrders.xml','LICENSE.md','使用说明.md','deployment-preview.png','selector-overview.png','crew-names.png','crew-kinds.png','deployment-group.png','deployment-tier.png','deployment-culture.png','deployment-name.png','split-preview.png')
    if($source){
        $paths+=@('Build.ps1','Test.ps1','VerifyGui.ps1','VerifyHooks.ps1','Verify.ps1','Preview.ps1','VerifyCompatibility.ps1','VerifyMovie.ps1','VerifyRosterIdentity.ps1','preview.json','Package.ps1')
        foreach($part in 'src','tests','offline'){$paths+=@(Get-ChildItem -LiteralPath "$ff\$part" -Filter '*.cs' -File|Sort-Object Name|ForEach-Object {"$part/$($_.Name)"})}
    }else{$paths+='Modules/YiGuFormations/bin/Win64_Shipping_Client/YiGuFormations.dll'}
    $tmp=Join-Path $ff ([io.path]::GetRandomFileName()+'.zip')
    $z=[IO.Compression.ZipFile]::Open($tmp,[IO.Compression.ZipArchiveMode]::Create)
    try{foreach($path in $paths){
        [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($z,"$ff/$path",$path,[IO.Compression.CompressionLevel]::Optimal)
    }}finally{$z.Dispose()}
    [IO.Compression.ZipFile]::ExtractToDirectory($tmp,"$dest$suffix")
    foreach($entry in $paths){
        if((Get-FileHash -LiteralPath "$dest$suffix/$entry").Hash -ne (Get-FileHash -LiteralPath "$ff/$entry").Hash){throw "wrong $entry"}
    }
    [IO.File]::Move($tmp,$file,$true)
    Write-Output "$file $($paths.Count) files $((Get-Item $file).Length) bytes verified"
}
Write-Output $dest
