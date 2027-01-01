param([string]$Zig='zig',[string]$Cache="$PSScriptRoot\..\.build\openxr-cache")
$ErrorActionPreference='Stop'
$out="$PSScriptRoot\..\.build\OpenXR"
$bridge="$out\FrameWeave-OpenXR"
New-Item -ItemType Directory -Force -Path $Cache,"$bridge\bin","$bridge\layer","$bridge\licenses" | Out-Null
$Cache=(Resolve-Path -LiteralPath $Cache).Path

function Get-VerifiedInput([string]$Name,[string]$Uri,[string]$Digest) {
    $file=Join-Path $Cache $Name
    if(!(Test-Path -LiteralPath $file)){
        Invoke-WebRequest -UseBasicParsing -Uri $Uri -OutFile $file
    }
    if((Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash -ne $Digest){
        throw "Unrecognized $Name. Supply the pinned build in $Cache."
    }
}
$headers='https://raw.githubusercontent.com/KhronosGroup/OpenXR-SDK/release-1.1.67/include/openxr'
Get-VerifiedInput openxr.h "$headers/openxr.h" '81966F81935C7A6F48D5215656379CF7C7BD7B87C20D17E8FC3E187009AE5287'
Get-VerifiedInput openxr_platform_defines.h "$headers/openxr_platform_defines.h" 'A458BA5777415F2DE518FDCDCC87FCF8651BA0468C9F69A101378672AAD80946'
Get-VerifiedInput openxr_loader_negotiation.h "$headers/openxr_loader_negotiation.h" 'EBCCA0946B4B738EBEE41943B821ABE4DF518B3A37766E0CE6883BCEFCE65124'
$revision='a27e7e6a64bdcd1eff6b7fba1ea2ea34bcf1273d'
$source='https://gitlab.com/api/v4/projects/7491305/repository/files'
$hash='827AD85F3606A4DC4A8F5561A8CA69E4C6C1B5D2B9CD3315A461B9270B08242C'
Get-VerifiedInput vrclient_x64.dll 'https://znix.xyz/OpenComposite/download.php?arch=x64&branch=openxr' $hash
$licenses=@{
    'LICENSE.txt'='3972DC9744F6499F0F9B2DBF76696F2AE7AD8AF9B23DDE66D6AF86C9DFB36986'
    'LICENSE_INIH.txt'='9AE3B39E83E9158E44B67733BAA3BB2D84E80EFDCFB14A5820210A42C7ABDF7F'
    'LICENSE_OPENVR.txt'='F56FF606104D4EF18E617921A75C73AD73B5A1A1D70C69590C29DE16919E04AD'
    'LICENCE_BUILD_UTIL.txt'='82B2114E1BD21B9EED85B57A2C25189C5704B1710B6B7CF9C09348A64E8117E7'
    'LICENCE_DEBUG_BREAK.txt'='47F53625FDF363D653ABF6888D694FD2558739CF9551C51EDB4324164DC2429F'
}
foreach($file in $licenses.Keys){
    Get-VerifiedInput $file "$source/$file/raw?ref=$revision" $licenses[$file]
    Copy-Item -LiteralPath "$Cache\$file" -Destination "$bridge\licenses"
}
Copy-Item -LiteralPath "$Cache\vrclient_x64.dll","$PSScriptRoot\opencomposite.ini" -Destination "$bridge\bin"
Copy-Item -LiteralPath "$PSScriptRoot\FrameWeaveXR.json" -Destination "$bridge\layer"
Copy-Item -LiteralPath "$PSScriptRoot\..\docs\legacy-vr.md" -Destination "$bridge\OpenXR.md"
$target=@('c++','-target','x86_64-windows-gnu','-std=c++17','-O2',"-I$Cache")
& $Zig @target "$PSScriptRoot\..\tests\OpenXRTests.cpp" -o "$Cache\OpenXRTests.exe"
if($LASTEXITCODE){throw 'Test compilation failed'}
& "$Cache\OpenXRTests.exe"
if($LASTEXITCODE){throw 'OpenXR tests failed'}
& $Zig @target -shared "$PSScriptRoot\FrameWeaveXR.cpp" -o "$Cache\FrameWeaveXR.dll"
if($LASTEXITCODE){throw 'Layer compilation failed'}
Copy-Item -LiteralPath "$Cache\FrameWeaveXR.dll" -Destination "$bridge\layer"
@"
internal static class Pins {
    internal const string Composite="$hash";
    internal const string Layer="$((Get-FileHash -LiteralPath "$bridge\layer\FrameWeaveXR.dll").Hash)";
    internal const string Manifest="$((Get-FileHash -LiteralPath "$bridge\layer\FrameWeaveXR.json").Hash)";
    internal const string Settings="$((Get-FileHash -LiteralPath "$bridge\bin\opencomposite.ini").Hash)";
}
"@ | Set-Content -LiteralPath "$Cache\Pins.cs" -Encoding ASCII
$compiler="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
& $compiler /nologo /platform:x64 /target:winexe /optimize+ /codepage:65001 /r:System.Web.Extensions.dll /r:System.Windows.Forms.dll "/out:$out\VaM (FrameWeave OpenXR).exe" "$Cache\Pins.cs" "$PSScriptRoot\Launcher.cs"
if($LASTEXITCODE){throw 'Launcher compilation failed'}
