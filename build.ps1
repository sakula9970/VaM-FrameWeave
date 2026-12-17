param(
    [Parameter(Mandatory=$true)][string]$VamRoot,
    [string]$Zig='zig'
)
$ErrorActionPreference='Stop'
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
    & $compiler /nologo /target:library /noconfig /nostdlib /optimize+ /codepage:65001 @refs "/out:$out\FrameWeave.dll" Plugin.cs Panel.cs Advanced.cs Render.cs Routes.cs Neural.cs Amd.cs RuntimeState.cs
    if($LASTEXITCODE){throw 'C# compilation failed'}
    & $Zig c++ -target x86_64-windows-gnu -std=c++17 -O2 -shared -o "$out\WeaveDX.dll" native.cpp -ld3d11
    if($LASTEXITCODE){throw 'C++ compilation failed'}
    & $compiler /nologo /codepage:65001 /platform:x64 /optimize+ /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll /r:System.Windows.Forms.dll "/resource:$out\FrameWeave.dll,FrameWeave.dll" "/resource:$out\WeaveDX.dll,WeaveDX.dll" /resource:OptiScaler.ini,OptiScaler.ini "/out:$setup\Setup.exe" release\Setup.cs
    if($LASTEXITCODE){throw 'Setup compilation failed'}
    python release\package.py
    if($LASTEXITCODE){throw 'Packaging failed'}
} finally {Pop-Location}
