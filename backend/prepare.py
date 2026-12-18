"""Apply the integrated FrameWeave changes to pristine OptiScaler NR v0.10.3.3."""
import hashlib
from pathlib import Path
import sys

base = Path(sys.argv[1]) / 'OptiScaler'
changes = {}
def edit(rel, digest, replacements):
    path = base / rel
    source = path.read_text(encoding="utf-8")
    if hashlib.sha256(source.encode()).hexdigest() != digest:
        raise SystemExit(f"Expected unmodified OptiScaler NR v0.10.3.3 {rel}")
    for old, new in replacements:
        if source.count(old) != 1:
            raise SystemExit(f"Bad anchor {rel}: {old!r}")
        source = source.replace(old, new)
    changes[path] = source

edit('framegen/dlssg/DLSSG_Dx12.cpp','59902ddcced142780b5aa2f74cbbabca45b591141b77c43622b9220ba9d52d8f',[
    ('#include <magic_enum.hpp>', '#include <magic_enum.hpp>\n#include "LiveDlssg.h"'),
    ('    // If FG Enabled from menu','    FrameWeaveFG::Consume(_maxInterpolationCount);\n\n    // If FG Enabled from menu')])
edit('dllmain.cpp','8989dc3804782ea989874e1618adc218710d33865de8f5ac6d7946c1afec3052',[
    ('#include "Logger.h"', '#include "Logger.h"\n#include "BootVaM.h"'),
    ('        State::Instance().isRunningOnLinux = IsRunningOnWine();',
     '        State::Instance().isRunningOnLinux = IsRunningOnWine();\n        FrameWeaveBoot::ConfigureAgility();'),
    ('        // Initial state of FG', '        FrameWeaveBoot::StartVaM();\n\n        // Initial state of FG')])
edit('proxies/Streamline_Proxy.h','bf8f1a3546e9238c114160442f54367b97fd232c77dba8b6a90fdb6871805551',[
    ('#include <wrl/client.h>', '#include <wrl/client.h>\n#include <BootGuard.h>'),
    ('inline static bool _isD3D12Inited = false;', 'inline static std::atomic<bool> _isD3D12Inited { false };'),
    ('        if (_isD3D12Inited)\n            return true;', '''        FrameWeaveBoot::InitScope scope;
        if (!scope.entered)
        {
            LOG_WARN("FrameWeave skipped nested Streamline device initialization");
            return false;
        }
        if (_isD3D12Inited)
            return true;
        if (device == nullptr)
            return false;'''),
    ('        _isD3D12Requested = true;', '''        FrameWeaveBoot::Mark(FrameWeaveBoot::Streamline);
        _isD3D12Requested = true;'''),
    ('        // slSetD3DDevice moved to hkD3D12CreateDevice', '''        FrameWeaveBoot::Mark(FrameWeaveBoot::Binding);
        // slSetD3DDevice moved to hkD3D12CreateDevice'''),
    ('            ShutdownD3D12();\n\n        return _isD3D12Inited;', '''            ShutdownD3D12();
        else
            FrameWeaveBoot::Mark(FrameWeaveBoot::Rendering);

        return _isD3D12Inited;'''),
    ('        if (!StreamlineProxy::LoadStreamline())\n            return false;\n\n        sl::Preferences pref;\n\n#if _DEBUG',
     '''        if (!StreamlineProxy::LoadStreamline() || !_slInit || !_slGetFeatureFunction ||
            (renderApi == sl::RenderAPI::eD3D12 && !_slSetD3DDevice))
        {
            LOG_ERROR("FrameWeave missing required Streamline exports");
            return false;
        }

        sl::Preferences pref;

#if _DEBUG'''),
    ('        auto result = _slSetD3DDevice(device);\n        if (result != sl::Result::eOk || !_isD3D12Requested)\n            return result;',
     '''        if (!_slSetD3DDevice || !_slGetFeatureFunction)
            return sl::Result::eErrorFeatureMissing;
        auto result = _slSetD3DDevice(device);
        if (result != sl::Result::eOk)
            return result;
        if (!_isD3D12Requested)
            return sl::Result::eErrorMissingOrInvalidAPI;'''),
    ('return _slReflexSetOptions(options) == sl::Result::eOk;', 'return _slReflexSetOptions != nullptr && _slReflexSetOptions(options) == sl::Result::eOk;')])
edit('upscalers/ffx/FFXFeature_Dx12.cpp','48175620232296f199021f371528ea86c20470d3e0098c6715df0f465fa3c3c2',[
    ('#include "MathUtils.h"', '#include "MathUtils.h"\n#include <FsrVersion.h>'),
    ('        parse_version(versions.names[upscalerIndex.value_or_default()]);',
     '        if (!_customUpscaler) FrameWeaveFsr::Select(versions, upscalerIndex);\n        parse_version(versions.names[upscalerIndex.value_or_default()]);'),
    ('    _frameCount++;','    FrameWeaveFsr::Report(Version());\n    _frameCount++;'),
    ('        LOG_ERROR("_dispatch error:', '        FrameWeaveFsr::dispatched = 0;\n        LOG_ERROR("_dispatch error:')])
for path, source in changes.items():
    path.write_text(source, encoding='utf-8', newline='\n')
for rel in ['framegen/dlssg/LiveDlssg.h','BootGuard.h','BootVaM.h','FsrVersion.h']:
    (base/rel).write_bytes(Path(__file__).with_name(Path(rel).name).read_bytes())
