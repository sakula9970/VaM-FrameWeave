param([Parameter(Mandatory=$true)][string]$VamRoot)
$ErrorActionPreference='Stop'

Add-Type -Path "$PSScriptRoot\Neural.cs","$PSScriptRoot\Routes.cs"
$original=Get-Content "$PSScriptRoot\OptiScaler.ini" -Raw
$sm=Get-Content "$VamRoot\dlssg_sm86.ini" -Raw
[Threading.Thread]::CurrentThread.CurrentCulture=[Globalization.CultureInfo]::GetCultureInfo('de-DE')
$original+=[Environment]::NewLine+"[Other]"+[Environment]::NewLine+"Note=KeepMe ; preserved"
$ini=[Ini]::new($original)
$smIni=[Ini]::new($sm)
$state=[Routes]::Read($ini,$smIni)
function Assert-Config($route){
    $a=[Ini]::new($original)
    $b=[Ini]::new($sm)
    $route.Render($a,$b,$true)
    if(!$route.Same([Routes]::Read($a,$b)) -or !$a.Data.Contains('Note=KeepMe ; preserved')){throw 'Roundtrip'}
    if($a.Get('DlssNr','Enabled') -ne ($route.Adapter -eq 1).ToString()){throw 'Adapter'}
}
foreach($index in 0..2){
    $r=$state.Copy()
    $r.Nr['WorkingScale']=55
    $r.Nr['Preset']=28
    $r.Nr.Apply($index)
    if($r.Nr.Look() -ne $index -or $state.Nr.Look() -ne -1 -or $r.Nr['WorkingScale'] -ne 55 -or $r.Nr['Preset'] -ne 28 -or $r.Adapter -ne 0){throw 'Look'}
    $r.Nr['Intensity']+=1
    if($r.Nr.Look() -ne -1){throw 'Edit'}
    Assert-Config $r
}
foreach($edge in 'Min','Max','Default'){
    $r=$state.Copy()
    foreach($spec in [Neural]::Fields){$r.Nr[$spec.Id]=$spec.$edge}
    Assert-Config $r
}
foreach($engine in 0..2){foreach($fg in 0..2){
    $r=$state.Copy()
    $r.ChooseSr($engine);$r.ChooseFg($fg);$r.Adapter=1;$r.EnableFg=$true
    Assert-Config $r
}}
$r=$state.Copy();$r.Nr['WorkingScale']=201
$rejected=$false
try{$r.Validate($true)}catch{$rejected=$true}
if(!$rejected){throw 'out of bounds'}
"Passed. $([Neural]::Fields.Count) fields, 3 looks, manual change, non-English decimal locale, 9 engine pairs, invalid scale."
foreach($engine in 0..2){foreach($adapter in 0..1){foreach($enable in $false,$true){
    $r=$state.Copy()
    $r.ChooseSr($engine);$r.Adapter=$adapter;$r.EnableFg=$enable
    $a=[Ini]::new($original); $b=[Ini]::new($sm)
    $r.Render($a,$b,$true)
    $name=@('dlss','fsr31','xess')[$engine]
    if($a.Get('Upscalers','Dx12Upscaler') -ne $name -or [Routes]::Read($a,$b,$true).Bridge($true)){throw 'DX12 must be native'}
    $bridgeSr=$engine -eq 2 -or $adapter -eq 1
    if($bridgeSr){$name+='_12'}
    if($a.Get('Upscalers','Dx11Upscaler') -ne $name -or [Routes]::Read($a,$b).Bridge($false) -ne ($bridgeSr -or $enable)){throw 'DX11 route'}
}}}
"Passed 12 DX11/DX12 route combinations."
