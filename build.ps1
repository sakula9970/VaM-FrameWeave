param(
    [Parameter(Mandatory=$true)][string]$VamRoot,
    [string]$Zig='zig',
    [string]$Backend="$PSScriptRoot\.build\LiveBackend\OptiScaler.dll",
    [string]$PresentMon="$PSScriptRoot\.build\PresentMon.exe",
    [string]$LocalLegacyRoot,
    [string]$XeArchive="$PSScriptRoot\.build\dlssg-to-xefg-37.zip"
)
$ErrorActionPreference='Stop'
if(!(Test-Path -LiteralPath $Backend)){throw 'Build the integrated backend first. See backend/README.md.'}
$Backend=(Resolve-Path -LiteralPath $Backend).Path
$symbols=[Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes($Backend))
foreach($name in 'FrameWeaveDlssgV2','FrameWeaveXeFGV1','FrameWeaveBridgeStatsV1','FrameWeaveOutputV1','FrameWeaveNativeInputV1','FrameWeaveNrSubmitV1','FrameWeaveNrSubmitV2','FrameWeaveNrApplyV1','FrameWeaveNrStatusV1','FrameWeaveNrSizeV1','FrameWeaveNrCompareV1'){
    if(!$symbols.Contains($name)){throw "Rebuild the integrated backend. Missing $name"}
}
if(!$symbols.Contains('FrameWeaveFsrV1') -or !$symbols.Contains('FrameWeaveBootV1') -or !$symbols.Contains('FrameWeaveDlssgV1')){throw 'FrameWeave backend exports missing'}
$root=(Resolve-Path -LiteralPath $VamRoot).Path
$compiler="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$refs=foreach($name in 'mscorlib','System','System.Core','UnityEngine','UnityEngine.CoreModule','UnityEngine.TextRenderingModule','UnityEngine.UI','UnityEngine.UIModule','UnityEngine.XRModule','UnityEngine.VRModule','UnityEngine.ImageConversionModule','UnityEngine.InputModule','Assembly-CSharp') {
    "/r:$root\VaM_Data\Managed\$name.dll"
}
$refs+="/r:$root\BepInEx\core\BepInEx.dll"
$out="$PSScriptRoot\.build"
$setup="$PSScriptRoot\release\work"
$extraResources=@()
$localInput=@()
if($LocalLegacyRoot){
    $LocalLegacyRoot=(Resolve-Path -LiteralPath $LocalLegacyRoot).Path
    $setup=Join-Path $setup 'local-only'
    $localInput=@($LocalLegacyRoot)
    $pins=[IO.File]::ReadAllText("$PSScriptRoot\LegacyFiles.cs")
    $index=0
    foreach($relative in 'vamdlssnr','VamDlssNrPlugin.dll','ngx\nvngx_dlssnr.dll','nvngx.dll\VamDlssNr.dll'){
        $file=Join-Path $LocalLegacyRoot $relative
        $hash=(Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash
        if(!$pins.Contains($hash)){throw "Unexpected VamDlssNr 1.0.3 component: $relative"}
        $extraResources+="/resource:$file,LegacyNR.$index"
        $index++
    }
}
New-Item -ItemType Directory -Path $out,$setup -Force | Out-Null
if(!(Test-Path -LiteralPath $XeArchive)){
    if($PSBoundParameters.ContainsKey('XeArchive')){throw "XeFG archive not found: $XeArchive"}
    Invoke-WebRequest -Uri 'https://github.com/FakeMichau/dlssg-to-xefg/releases/download/build-37/dlssg-to-xefg-37.zip' -OutFile $XeArchive
}
$XeArchive=(Resolve-Path -LiteralPath $XeArchive).Path
if((Get-FileHash -LiteralPath $XeArchive -Algorithm SHA256).Hash -ne '58E57BA6F5ED555ABAFCE7F237EB562F3A48371AD4C786391931E78240BDBC04'){
    throw 'Expected the original dlssg-to-xefg Build 37 archive'
}
$extraResources+="/resource:$XeArchive,dlssg-to-xefg-37.zip"
$xeSource=Join-Path $out 'dlssg-to-xefg-37-source.zip'
if(!(Test-Path -LiteralPath $xeSource)){
    Invoke-WebRequest -Uri 'https://codeload.github.com/FakeMichau/dlssg-to-xefg/zip/refs/tags/build-37' -OutFile $xeSource
}
if((Get-FileHash -LiteralPath $xeSource -Algorithm SHA256).Hash -ne 'EA7FF0B19222BFBB6BC7549BE6811AF1879470272BE26C50246EF743FA455C13'){
    throw 'Expected original Build 37 source'
}
if(!(Test-Path -LiteralPath $PresentMon)){
    if($PSBoundParameters.ContainsKey('PresentMon')){throw "PresentMon not found: $PresentMon"}
    Invoke-WebRequest -Uri 'https://github.com/GameTechDev/PresentMon/releases/download/v2.6.1/PresentMon-2.6.1-x64.exe' -OutFile $PresentMon
}
$PresentMon=(Resolve-Path -LiteralPath $PresentMon).Path
$digest=(Get-FileHash -LiteralPath $PresentMon -Algorithm SHA256).Hash
if(!(Select-String -LiteralPath "$PSScriptRoot\DisplayTrace.cs" -SimpleMatch "Trusted=`"$digest`"") -or
   !(Select-String -LiteralPath "$PSScriptRoot\release\Updates.cs" -SimpleMatch "MonitorHash=`"$digest`"")){
    throw 'Expected the official Intel PresentMon 2.6.1 x64 CLI. Check -PresentMon and the pinned checksums.'
}
Push-Location $PSScriptRoot
try {
    & $compiler /nologo /target:library /noconfig /nostdlib /optimize+ /codepage:65001 @refs "/out:$out\FrameWeave.dll" Plugin.cs Shortcuts.cs Panel.cs Dashboard.cs Advanced.cs NrPanel.cs NrHelp.cs LegacyFiles.cs LegacyNr.cs LegacyVr.cs Render.cs Routes.cs Neural.cs Amd.cs RuntimeState.cs Presentation.cs Monitor.cs FrameStats.cs DisplayTrace.cs PacingPlan.cs FramePacing.cs
    if($LASTEXITCODE){throw 'C# compilation failed'}
    & $Zig c++ -target x86_64-windows-gnu -std=c++17 -O2 -shared -o "$out\WeaveDX.dll" native.cpp -ld3d11
    if($LASTEXITCODE){throw 'C++ compilation failed'}
    & $Zig c++ -target x86_64-windows-gnu -std=c++17 -O2 -o "$out\GpuProbe.exe" release/GpuProbe.cpp -ld3d11
    if($LASTEXITCODE){throw 'GPU probe compilation failed'}
    & $compiler /nologo /codepage:65001 /platform:x64 /optimize+ /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll /r:System.Management.dll "/resource:$Backend,FrameWeaveBackend.dll" "/resource:$out\FrameWeave.dll,FrameWeave.dll" "/resource:$out\WeaveDX.dll,WeaveDX.dll" /resource:OptiScaler.ini,OptiScaler.ini "/out:$setup\Setup.exe" /resource:release\ReShadeVersions.txt,ReShadeVersions.txt `
        "/resource:$PresentMon,PresentMon.exe" /resource:release\PresentMon-LICENSE.txt,PresentMon-LICENSE.txt `
        "/resource:$out\GpuProbe.exe,GpuProbe.exe" /resource:release\ProbeNR.sha256,ProbeNR.sha256 @extraResources release\GpuCheck.cs release\Setup.cs release\Updates.cs release\ReShade.cs release\InstallIO.cs LegacyFiles.cs release\LegacyImport.cs
    if($LASTEXITCODE){throw 'Setup compilation failed'}
    python release\package.py "$Backend" "$PresentMon" @localInput
    if($LASTEXITCODE){throw 'Packaging failed'}
} finally {Pop-Location}
