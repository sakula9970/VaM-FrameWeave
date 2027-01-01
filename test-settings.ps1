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
foreach($fg in 0..2){foreach($preset in 0..2){
    $running=$state.Copy()
    $running.ChooseFg($fg)
    $running.Preset=$preset
    $target=$running.Copy()
    $target.Preset=($preset+1)%3
    $running.ApplyLive($target)
    if($running.RequiresUiLayers($false) -ne ($fg -eq 0 -and $preset -eq 1) -or
       $running.RequiresUiLayers($true)){throw "Mandatory UI layers fg=$fg preset=$preset"}
}}
'Passed DX11 DLSS-G B layer requirement, pending preset and engine guards.'
foreach($mode in 'Quality','Performance'){foreach($tier in 0..3){
    $patchIni=[Ini]::new($sm)
    $patchIni.Put('DLSSG','Mode',$mode)
    $patchIni.Put('DLSSG','Optimized',"$tier")
    $r=$state.Copy()
    $r.ChooseFg(0)
    $r.Preset=1
    $r.ChooseInt8(0)
    $r.Render([Ini]::new($original),$patchIni,$true)
    if($patchIni.Get('DLSSG','Mode') -cne $mode -or $patchIni.Get('DLSSG','Optimized') -ne "$tier"){
        throw 'FG kernel settings overwritten'
    }
}}
'Passed preservation of DLSS-G acceleration settings across SR and preset changes.'
function Assert-Config($route){
    $a=[Ini]::new($original)
    $b=[Ini]::new($sm)
    $route.Render($a,$b,$true)
    if(!$route.Same([Routes]::Read($a,$b)) -or !$a.Data.Contains('Note=KeepMe ; preserved')){throw 'Roundtrip'}
    if($a.Get('DlssNr','Enabled') -ne ($route.Adapter -eq 1).ToString()){throw 'Adapter'}
}
$legacy=[Routes]::ImportLegacy([Ini]::new("[General]`nIntensity = 0.6010858`nPasses = 2`nStyle = 2`n[Strength]`nLocalTone = 1`nLocalStructure = 1.32"))
if($legacy['Intensity'] -ne 60 -or $legacy['Style'] -ne 2 -or $legacy['Passes'] -ne 2 -or $legacy['LocalStructure'] -ne 132){throw 'VamDlssNr import'}
$r=$state.Copy()
$r.Adapter=3
$r.Legacy=$legacy
if(!$r.Nr.Same($state.Nr) -or $state.Legacy['Intensity'] -ne 100){throw 'Old and modern NR settings leaked'}
foreach($mode in 0,3,1,3,0){
    $r.Adapter=$mode
    Assert-Config $r
}
if($legacy['NRBeforeDLSS'] -ne 1 -or $legacy['ControlMask'] -ne 0 -or $legacy['Softness'] -ne 12){throw 'Legacy defaults'}
$mask="[General]`nNRBeforeDLSS=false`n[Mask]`nSoftness=64`nControlMask=true`n"
$regions='Scene','Head','Torso','Limbs','Genitals','Clothing'
foreach($part in $regions){$mask+="$($part)Intensity=0.66`n$($part)Tone=1.75`n$($part)Structure=0.69`n"}
$r.Legacy=[Routes]::ImportLegacy([Ini]::new($mask))
$r.Adapter=3
Assert-Config $r
if($r.Legacy['NRBeforeDLSS'] -ne 0 -or $r.Legacy['ControlMask'] -ne 1 -or $r.Legacy['Softness'] -ne 64){throw 'Mask import'}
foreach($part in $regions){
    if($r.Legacy[$part+'Intensity'] -ne 66 -or $r.Legacy[$part+'Tone'] -ne 175 -or $r.Legacy[$part+'Structure'] -ne 69){throw "Region $part"}
}
foreach($key in 'HeadIntensity','TorsoStructure','ControlMask','Softness','NRBeforeDLSS','SceneTone'){
    $copy=$r.Copy()
    $copy.Legacy[$key]=999
    $rejected=$false
    try{$copy.Validate($true)}catch{$rejected=$true}
    if(!$rejected -or $r.Same($copy)){throw "Invalid legacy $key accepted or leaked"}
}
$r.Legacy['Intensity']=101
$rejected=$false
try{$r.Validate($true)}catch{$rejected=$true}
if(!$rejected){throw 'Invalid old blend accepted'}
'Passed VamDlssNr 1.0.3 import, isolated settings, blend bounds and route persistence.'
foreach($index in 0..3){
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
"Passed. $([Neural]::Fields.Count) fields, 4 looks, manual change, non-English decimal locale, 9 engine pairs, invalid scale."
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
foreach($dx12 in $false,$true){
    $current=$state.Copy()
    $current.ChooseSr(0);$current.ChooseFg(0);$current.ChooseInt8(0)
    $current.EnableFg=$true
    $a=[Ini]::new($original);$b=[Ini]::new($sm)
    foreach($preset in 1,2,3,0,3,1,0){
        $next=$current.Copy()
        $next.Model=$preset
        $next.Render($a,$b,$true)
        $current.ApplyLive($next)
        if(!$current.Same($next) -or $current.RestartItems($next) -or $current.StartupOverride){throw 'Live SR'}
        $current=[Routes]::Read($a,$b,$dx12)
        if(!$current.Same($next) -or $current.StartupOverride){throw 'Persisted SR'}
    }
    $mixed=$current.Copy()
    $mixed.Model=1;$mixed.Rate=if($current.Rate -eq 2){4}else{2}
    $mixed.Preset=($current.Preset+1)%3
    $mixed.EnableFg=$false
    $current.ApplyLive($mixed)
    $live=$current.Copy()
    $live.DetectLiveRate($true)
    if($live.LiveRate -eq $dx12){throw 'Rate API scope'}
    foreach($target in 3,4,2){
        $change=$live.Copy();$change.Rate=$target
        $canApply=!$dx12 -and $target -ne $live.Rate
        if($live.CanChangeRate($change) -ne $canApply){throw 'Rate availability'}
        $previous=$live.Rate
        $live.ApplyLive($change)
        if($live.Rate -ne $previous){throw 'Rate updated without presentation confirmation'}
        if($canApply -and $live.RestartItems($change)){throw 'Unexpected restart'}
        $live.Rate=$target
    }
    $change=$live.Copy();$change.ChooseFg(2);$change.Rate=4
    if($live.CanChangeRate($change) -or !$live.RestartItems($change).Contains('倍率')){throw 'XeFG guard'}
    $off=$current.Copy();$off.EnableFg=$false
    $offIni=[Ini]::new($original);$offSm=[Ini]::new($sm)
    $off.Render($offIni,$offSm,$true)
    $off=[Routes]::Read($offIni,$offSm,$dx12);$off.DetectLiveRate($true)
    if($off.LiveRate){throw 'No swapchain at launch'}
    if($current.CanToggleFg($mixed) -eq $dx12){throw 'DLSS-G foreground route'}
    if(!$dx12){
        $paused=$current.Copy();$paused.EnableFg=$false
        if(!$paused.Bridge($false) -or !$paused.CanToggleFg($current)){throw 'Lost bridge while paused'}
        $custom=[Ini]::new($a.Data)
        $custom.Set('Menu','FGShortcutKey','0x23')
        if([Routes]::Read($custom,$b).CanToggleFg($mixed)){throw 'Custom shortcut'}
        $custom=[Ini]::new($a.Data)
        $custom.Put('DLSSG','ForceDMFG','true')
        if([Routes]::Read($custom,$b).CanToggleFg($mixed)){throw 'Dynamic FG'}
    }
    $pending=if($dx12){'帧生成、插帧预设、倍率'}else{'插帧预设、倍率'}
    if($current.Model -ne 1 -or !$current.EnableFg -or $current.Preset -eq $mixed.Preset -or $current.Rate -eq $mixed.Rate -or
       $current.RestartItems($mixed) -ne $pending){throw 'Mixed changes'}
    $a.Data=$a.Data -replace '(?m)^SrPreset=.*$',''
    $a.Set('DLSS','RenderPresetOverride','true');$a.Set('DLSS','RenderPresetForAll','12')
    $old=[Routes]::Read($a,$b,$dx12)
    if(!$old.StartupOverride -or $old.Model -ne 2 -or $old.CanChangeModel($current)){throw 'Legacy lock'}
    $old.ApplyLive($current)
    if($old.Model -ne 2){throw 'Legacy override ignored'}
    $current.Render($a,$b,$true)
    $new=[Routes]::Read($a,$b,$dx12)
    if(!$new.CanChangeModel($current) -or $new.Model -ne 1){throw 'Migration'}
    $next=$new.Copy();$next.ChooseInt8(3)
    $next.Render($a,$b,$true)
    if($new.CanChangeModel($next) -or $next.CanChangeModel($new) -or $a.Get('DLSS','RenderPresetOverride') -ne 'true'){throw 'INT8'}
    $next=$new.Copy();$next.ChooseSr(1)
    if($new.CanChangeModel($next) -or $next.CanChangeModel($new)){throw 'Another engine'}
}
"Passed DLSS SR live presets, mixed FG changes, legacy migration, INT8 and engine guards."
# Exercise crash recovery on disposable files, including an older pinned preset.
$temp=Join-Path ([IO.Path]::GetTempPath()) ("FrameWeave-verify-"+[guid]::NewGuid().ToString('N'))
[IO.Directory]::CreateDirectory($temp) | Out-Null
$op=Join-Path $temp 'OptiScaler.ini'
$patch=Join-Path $temp 'dlssg_sm86.ini'
try{
    foreach($engine in 0..2){
        $src=[Ini]::new($original)
        $models=[Ini]::new($sm)
        $r=$state.Copy(); $r.ChooseFg($engine); $r.EnableFg=$true
        if($engine -ne 1){$r.Rate=4}
        $r.Preset=1
        $r.Render($src,$models,$true)
        $src.Set('DLSS','RenderPresetForAll','13')
        $src.Data+="`r`n[FSR]`r`nFsrAgilitySDKUpgrade=true`r`n"
        [IO.File]::WriteAllText($op,$src.Data)
        [IO.File]::WriteAllText($patch,$models.Data)
        $expected=$src.Data.Replace("Enabled=true`nFGInput=upscaler","Enabled=false`nFGInput=nofg").Replace("Enabled=true`r`nFGInput=upscaler","Enabled=false`r`nFGInput=nofg") -replace '(?m)^FGOutput=\w+','FGOutput=nofg'
        $store=[RouteStore]::new($temp,$false)
        $off=$store.RecoverFg()
        $off.DetectLiveRate($true)
        if($off.EnableFg -or $off.LiveRate -or $off.Model -ne 3 -or $off.Preset -ne 1 -or $off.Rate -ne $r.Rate){throw 'Recovery state'}
        if([IO.File]::ReadAllText($op) -cne $expected -or [IO.File]::ReadAllText($patch) -cne $models.Data){throw 'Unexpected recovery edits'}
        $null=$store.RecoverFg()
        if([IO.File]::ReadAllText($op) -cne $expected){throw 'Recovery not idempotent'}
    }
}finally{
    [IO.File]::Delete($op);[IO.File]::Delete($patch)
    [IO.Directory]::Delete($temp)
}
'Passed startup recovery and preset preservation for DLSS, XeSS and FSR.'
foreach($card in @('AMD Radeon RX 6600','Radeon RX 6950 XT','RX 6800M','AMD Radeon RX 7800 XT','Radeon RX 7900 XTX','RX9070XT')){
    $route=$state.Copy()
    $route.SelectEngine($true,2,0x1002,$card)
    if(!$route.Fsr4 -or !$route.Bridge($false) -or $route.Bridge($true) -or $route.Upscaler($false) -ne 'ffx_12' -or $route.Upscaler($true) -ne 'ffx'){throw "FSR 4 route $card"}
    Assert-Config $route
    $old=$route.Copy();$old.Fsr4=$false
    if(!$old.RestartItems($route).Contains("FSR 版本") -or $old.Same($route)){throw "FSR version change"}
    $route.ChooseSr(0)
    if($route.Fsr4){throw 'FSR flag leaked'}
}
foreach($card in @('RX 580','Radeon RX 5700 XT','Radeon 780M','Radeon Pro W6800','RX 790','Radeon RX 600')){
    if([Routes]::RadeonModel(0x1002,$card)){throw $card}
}
if([Routes]::RadeonModel(0x10de,"RX 7900")){throw 'Unexpected vendor'}
'Passed RX 6000/7000/9000 automatic model routing, unsupported cards and FSR version round trips.'
foreach($engine in 0..2){
    $r=$state.Copy()
    $r.ChooseSr($engine)
    $next=$r.Copy()
    $next.Adapter=1
    $next.Nr.Apply(2)
    $next.Nr['WorkingScale']=40
    $next.Nr['RunBeforeSR']=1
    $next.Nr['ShowSkinMask']=1
    $next.Nr['WhitePointScale']=111
    $next.Nr['MaxRatio']=250
    $r.SetLiveNr(1,$r.Nr.WithLiveValues($next.Nr))
    if(!$r.Bridge($false) -or $r.Nr.Look() -ne 2 -or $r.Nr['WorkingScale'] -ne 50 -or $r.Nr['RunBeforeSR'] -ne 0){throw 'Live NR boundaries'}
    if($r.Nr['ShowSkinMask'] -ne 1 -or $r.Nr['WhitePointScale'] -ne 111 -or $r.Nr['MaxRatio'] -ne 250){throw 'Live NR colour'}
    if(!$r.RestartItems($next)){throw 'NR workload missing restart hint'}
    $v2=$r.Copy()
    $test=$next.Copy()
    $test.Nr['Preset']=28
    $test.Nr['Passes']=3
    $v2.SetLiveNr(1,$v2.Nr.WithLiveValues($test.Nr,$true))
    if($v2.Nr['Preset'] -ne 28 -or $v2.Nr['Passes'] -ne 3 -or $v2.Nr['WorkingScale'] -ne 40){throw 'V2 NR workload'}
    if(!$v2.RestartItems($test)){throw 'V2 NR order is still pending'}
    $test.Nr['RunBeforeSR']=0
    if($v2.RestartItems($test)){throw 'V2 NR workload must not request restart'}
    $next.Nr['WorkingScale']=50
    $next.Nr['RunBeforeSR']=0
    if($r.RestartItems($next) -or !$r.Same($next)){throw 'NR style should be live'}
    $r.SetLiveNr(0,$r.Nr)
    if($r.Bridge($false) -ne ($engine -eq 2)){throw 'NR retained bridge'}
}
'Passed NR live controls, V2 live workload and restart boundaries and bridge routing.'

foreach($engine in 0..2){
    foreach($sr in $false,$true){
        foreach($fg in $false,$true){
            foreach($nr in 0,1,3){
                $r=$state.Copy()
                $r.ChooseFg($engine)
                $r.EnableFg=$fg
                $r.Adapter=$nr
                $need=$fg -or ($nr -ne 0)
                if($r.NeedsNativeInput($sr,$false,$false) -ne (!$sr -and $need)){throw "Independent FG=$fg NR=$nr SR=$sr engine=$engine"}
                if($r.NeedsNativeInput($sr,$false,$true) -eq $sr){throw 'FG transition input'}
                if($r.NeedsNativeInput($true,$true,$false) -ne $need){throw 'Native detail input'}
                Assert-Config $r
            }
        }
    }
}
'Passed independent SR, FG and NVIDIA NR combinations, native detail and transitions.'

$temp=Join-Path ([IO.Path]::GetTempPath()) ([Guid]::NewGuid().ToString('N'))
$file=[Neural]::SlotFile($temp,0)
try{
    $a=[Neural]::new()
    $a.Apply(3)
    $a['WhitePointScale']=133
    $a['MaxRatio']=222
    $a['ShowSkinMask']=1
    $a.StoreLook($temp,0,'测试/一', $false)
    $b=[Neural]::new()
    $b['WorkingScale']=44
    $b['Passes']=3
    $b['Preset']=27
    $name=''
    $c=$b.ReadLook($file,0,[ref]$name)
    if($name -ne '测试/一' -or $c.Look() -ne 3 -or $c['ShowSkinMask'] -or $c['TransferStrength'] -ne 60 -or $c['WhitePointScale'] -ne 133 -or $c['MaxRatio'] -ne 222){throw 'Style import'}
    if($c['WorkingScale'] -ne 44 -or $c['Passes'] -ne 3 -or $c['Preset'] -ne 27){throw 'Performance changed'}
    $a.Apply(1)
    $a.StoreLook($temp,0,'', $true)
    if($b.LoadLook($temp,0,[ref]$name).Look() -ne 1 -or !$name){throw 'Replace'}
    $src=[IO.File]::ReadAllText($file)
    foreach($bad in 'junk',($src.Replace('Intensity=0.4','Intensity=99')),($src+"Preset=25"),('X'*4097)){
        [IO.File]::WriteAllText($file,$bad)
        $rejected=$false
        try{$null=$b.ReadLook($file,0,[ref]$name)}catch{$rejected=$true}
        if(!$rejected){throw 'Invalid style accepted'}
    }
}finally{
    [IO.File]::Delete($file)
    if([IO.Directory]::Exists($temp)){[IO.Directory]::Delete($temp)}
}
'Passed NR slot persistence, overwrite, import, validation and workload isolation.'

$enhanced=[Routes]::Read([Ini]::new($original),[Ini]::new($sm))
$enhanced.ChooseFg(2)
$enhanced.ChooseXe($true)
$enhanced.EnableFg=$true
foreach($rate in 2..6){
    $a=[Ini]::new($original)
    $b=[Ini]::new($sm)
    $enhanced.Rate=$rate
    $enhanced.Render($a,$b,$true)
    if($a.Get('FrameGen','FGInput') -ne 'upscaler' -or $a.Get('FrameGen','FGOutput') -ne 'dlssg' -or
       $a.Get('FrameGen','FGNvngxReplacement') -ne 'dlssg-to-xefg' -or $b.Get('General','Enabled') -ne '0' -or
       $a.Get('DLSSG','InterpolationCount') -ne ($rate-1) -or !$enhanced.Same([Routes]::Read($a,$b))){throw 'XeFG route'}
    $run=[Routes]::Read($a,$b)
    $run.DetectLiveRate($true)
    $next=$run.Copy()
    $next.Rate=if($rate -eq 2){3}else{2}
    if($run.CanChangeRate($next) -ne ($rate -le 4)){throw 'Legacy V1 rate guard'}
    $next.EnableFg=$false
    if($run.CanToggleFg($next)){throw 'Legacy V1 must not advertise Xe pause'}
    $run.DetectLiveRate($true,$true,$true)
    foreach($dest in 2..6){
        $next=$run.Copy();$next.Rate=$dest
        if(!$run.CanSetRate($next) -or $run.CanChangeRate($next) -ne ($dest -ne $rate) -or $run.RestartItems($next)){throw "Enhanced $rate -> $dest"}
        $next.EnableFg=$false
        if(!$run.CanToggleFg($next) -or !$next.CanToggleFg($run) -or $run.RestartItems($next)){throw "Pause/resume $rate -> $dest"}
    }
    $next=$run.Copy();$next.XeTarget=120;$next.Rate=2
    if(!$run.CanChangeRate($next) -or $run.RestartItems($next) -or !$next.CanChangeRate($run)){throw 'Automatic mode transition'}
    $off=$next.Copy();$off.EnableFg=$false
    if(!$next.CanToggleFg($off) -or !$off.CanToggleFg($next)){throw 'Auto pause/resume'}
    $next=$run.Copy();$next.Rate=7
    if($run.CanSetRate($next)){throw 'Out of range'}
    $cold=[Routes]::Read($a,$b,$true);$cold.DetectLiveRate($true,$true,$true)
    if($cold.LiveRate -or $cold.LiveFgRoute){throw 'DX12 live route'}
    $cold=[Routes]::Read($a,$b);$cold.DetectLiveRate($false,$false,$true)
    if($cold.LiveRate -or $cold.LiveFgRoute){throw 'Missing enhanced component'}
    foreach($engine in 0..2){
        $out=[Ini]::new($a.Data);$smOut=[Ini]::new($b.Data)
        $classic=$run.Copy()
        $classic.ChooseXe($false);$classic.ChooseFg($engine)
        $classic.Render($out,$smOut,$true)
        $otherRoute=[Routes]::Read($out,$smOut)
        $otherRoute.DetectLiveRate($true,$true,$true)
        $test=$otherRoute.Copy();$test.EnableFg=$false
        if($otherRoute.CanToggleFg($test) -ne ($engine -ne 1) -or $run.CanToggleFg($test)){throw 'Cross-engine or FSR toggle'}
        $test.Rate=5
        if($otherRoute.CanSetRate($test)){throw '5x leaked to another engine'}
        if($engine -eq 2){
            $test.Rate=3
            if(!$otherRoute.CanSetRate($test)){throw 'Stock XeFG live rate'}
            $out.Put('XeFG','DynamicMFG','true')
            $dynamic=[Routes]::Read($out,$smOut);$dynamic.DetectLiveRate($true,$true,$true)
            if($dynamic.LiveRate){throw 'External dynamic XeFG controller'}
        }
        if($classic.Rate -gt 4 -or $out.Get('FrameGen','FGNvngxReplacement') -ne 'None' -or
            $out.Get('FrameGen','FGOutput') -ne @('dlssg','fsrfg','xefg')[$engine] -or $run.CanChangeRate($classic)){
            throw 'Provider leaked to other route'
        }
    }
}
$enhanced.Rate=2
$off=$enhanced.Copy();$off.EnableFg=$false
$off.Render($a,$b,$true)
$cold=[Routes]::Read($a,$b);$cold.DetectLiveRate($true,$true,$true)
if($cold.LiveRate -or $cold.CanToggleFg($enhanced) -or !$cold.RestartItems($enhanced).Contains('帧生成')){throw 'Cold start requires restart'}
foreach($target in [Routes]::XeTargets){
    $enhanced.XeTarget=$target
    Assert-Config $enhanced
}
$other=[Ini]::new($original)
$other.Put('FrameGen','FGNvngxReplacement','OtherMod')
$rejected=$false
try{$enhanced.Render($other,[Ini]::new($sm),$true)}catch{$rejected=$true}
if(!$rejected -or $other.Get('FrameGen','FGNvngxReplacement') -ne 'OtherMod'){throw 'External provider overwritten'}
$plan=[XeRatePlan]::new()
foreach($fps in 40,40,0,40,48,49,47,40,40){
    if($plan.Observe(120,2,$fps) -ne 0){throw 'Premature rate switch'}
}
if($plan.Observe(120,2,40) -ne 3){throw 'Missing upshift'}
foreach($i in 1..3){$requested=$plan.Observe(120,3,60)}
if($requested -ne 2){throw 'Missing downshift'}
foreach($i in 1..8){if($plan.Observe(240,4,30) -or $plan.Observe(90,2,120)){throw 'Rate outside range'}}
'Passed XeFG enhanced routing, rate bounds, provider cleanup, target persistence and adaptive hysteresis.'
