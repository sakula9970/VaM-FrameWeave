param(
    [Parameter(Mandatory=$true)][string]$VamRoot,
    [string]$Zig='zig',
    [string]$Backend="$PSScriptRoot\.build\LiveBackend\OptiScaler.dll"
)
$ErrorActionPreference='Stop'
if(!(Test-Path -LiteralPath $Backend)){throw 'Build the integrated backend first. See backend/README.md.'}
$Backend=(Resolve-Path -LiteralPath $Backend).Path
$symbols=[Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes($Backend))
foreach($name in 'FrameWeaveNativeInputV1','FrameWeaveNrSubmitV1','FrameWeaveNrApplyV1','FrameWeaveNrStatusV1','FrameWeaveNrSizeV1','FrameWeaveNrCompareV1'){
    if(!$symbols.Contains($name)){throw "Rebuild the integrated backend. Missing $name"}
}
if(!$symbols.Contains('FrameWeaveFsrV1') -or !$symbols.Contains('FrameWeaveBootV1') -or !$symbols.Contains('FrameWeaveDlssgV1')){throw 'FrameWeave backend exports missing'}
$root=(Resolve-Path -LiteralPath $VamRoot).Path
$compiler="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$refs=foreach($name in 'mscorlib','System','System.Core','UnityEngine','UnityEngine.CoreModule','UnityEngine.TextRenderingModule','UnityEngine.UI','UnityEngine.UIModule','UnityEngine.XRModule','UnityEngine.VRModule','UnityEngine.ImageConversionModule','UnityEngine.InputModule') {
    "/r:$root\VaM_Data\Managed\$name.dll"
}
$refs+="/r:$root\BepInEx\core\BepInEx.dll"
$out="$PSScriptRoot\.build"
$setup="$PSScriptRoot\release\work"
New-Item -ItemType Directory -Path $out,$setup -Force | Out-Null
Push-Location $PSScriptRoot
try {
    & $compiler /nologo /target:library /noconfig /nostdlib /optimize+ /codepage:65001 @refs "/out:$out\FrameWeave.dll" Plugin.cs Shortcuts.cs Panel.cs Advanced.cs NrPanel.cs NrHelp.cs Render.cs Routes.cs Neural.cs Amd.cs RuntimeState.cs
    if($LASTEXITCODE){throw 'C# compilation failed'}
    & $Zig c++ -target x86_64-windows-gnu -std=c++17 -O2 -shared -o "$out\WeaveDX.dll" native.cpp -ld3d11
    if($LASTEXITCODE){throw 'C++ compilation failed'}
    & $compiler /nologo /codepage:65001 /platform:x64 /optimize+ /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll /r:System.Management.dll "/resource:$Backend,FrameWeaveBackend.dll" "/resource:$out\FrameWeave.dll,FrameWeave.dll" "/resource:$out\WeaveDX.dll,WeaveDX.dll" /resource:OptiScaler.ini,OptiScaler.ini "/out:$setup\Setup.exe" /resource:release\ReShadeVersions.txt,ReShadeVersions.txt release\Setup.cs release\Updates.cs release\ReShade.cs release\InstallIO.cs
    if($LASTEXITCODE){throw 'Setup compilation failed'}
    python release\package.py "$Backend"
    if($LASTEXITCODE){throw 'Packaging failed'}
} finally {Pop-Location}
