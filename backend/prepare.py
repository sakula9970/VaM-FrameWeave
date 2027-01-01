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

edit('hooks/FG_Hooks.cpp','617f49d27a2c039b5505f81b1c89ea8f64dc9459a9a34149ea84e9d4ad559069',[
    ('HRESULT FGHooks::FGPresent(', """namespace FrameWeaveBridge { bool Measuring(); void Record(int,double); }
HRESULT FGHooks::FGPresent("""),
    ('    // An old XeFG proxy can share this hook with the registered swapchain.',
     """    const bool weaveMeasure = !(Flags & DXGI_PRESENT_TEST) && FrameWeaveBridge::Measuring();
    // An old XeFG proxy can share this hook with the registered swapchain."""),
    ('    if (gameQueue != nullptr)', """    if (weaveMeasure) FrameWeaveBridge::Record(1, Util::MillisecondsNow()-presentStart);
    if (gameQueue != nullptr)"""),
    *[(line, """        const auto weaveStart = weaveMeasure ? Util::MillisecondsNow() : 0.0;
""" + line + f"""
        if (weaveMeasure) FrameWeaveBridge::Record({stage}, Util::MillisecondsNow()-weaveStart);""")
      for stage,line in [(0,'        fg->Present();'),
                         (2,'        StreamlineProxy::ReflexSleep()(*localToken);'),
                         (3,'        FrameLimit::sleep(fg != nullptr ? fg->IsActive() && !fg->IsPaused() : false);')]]])
edit('framegen/xefg/XeFG_Dx12.cpp','e25b5e754eb5931ac2386258d61956b11aaa5063cfb171d66a211436ceda284e',[
    ('#include <magic_enum.hpp>', '#include <magic_enum.hpp>\nnamespace FrameWeaveFG { void ConsumeXe(int, bool); }'),
    ('    // If FG Enabled from menu','    FrameWeaveFG::ConsumeXe(_maxInterpolationCount, XeFGProxy::SetNumInterpolatedFrames() != nullptr);\n\n    // If FG Enabled from menu')])
edit('framegen/dlssg/DLSSG_Dx12.cpp','59902ddcced142780b5aa2f74cbbabca45b591141b77c43622b9220ba9d52d8f',[
    ('#include <magic_enum.hpp>', '#include <magic_enum.hpp>\n#include "LiveDlssg.h"\nnamespace FrameWeaveUI { extern thread_local bool fencedTags; }'),
    ('resourceTag.lifecycle = fResource->validity == FG_ResourceValidity::UntilPresent',
     'resourceTag.lifecycle = (fResource->validity == FG_ResourceValidity::UntilPresent || FrameWeaveUI::fencedTags)'),
    ('    // If FG Enabled from menu','    FrameWeaveFG::Consume(_maxInterpolationCount);\n\n    // If FG Enabled from menu')])
edit('with_dx12/dx11_with_dx12_sc.cpp','b81d3e2819d62b13674e20c8590ee3db202c7baaca813ba2a900e69bb0df7ee0',[
    ('static int scCount = 0;', '#include <BridgeAsync.h>\n#include <FrameWeaveUI.h>\n#include <BridgeStats.h>\n\nstatic int scCount = 0;'),
    ('    const bool dx11HudfixPresent =', '''    FrameWeaveBridge::Sample sample;
    const bool weaveHooked = State::Instance().currentFGSwapchain == _fgSwapChain &&
                             !FGHooks::IsDx12InteropPresentSC(_fgSwapChain);
    auto* weaveQueue=weaveHooked && _fg ? _fg->GetCommandQueue() : _dx12CommandQueue;
    auto& asyncBridge=FrameWeaveAsync::bridge;
    const bool weaveAsync=asyncBridge.Init(this,weaveQueue,_dx12Device,_dx11Device5);
    FrameWeaveAsync::Color sharedColor;
    const bool weaveUI = FrameWeaveUI::Submit(this,weaveQueue,sharedColor);
    const bool dx11HudfixPresent ='''),
    ('    auto result = _fgSwapChain->Present(SyncInterval, ValidPresentFlags(_fgSwapChain, SyncInterval, Flags));',
     '''    FrameWeaveUI::recompose = weaveUI && frameCopied;
    sample.BeforePresent(_bufferCount);
    auto result = _fgSwapChain->Present(SyncInterval, ValidPresentFlags(_fgSwapChain, SyncInterval, Flags));
    sample.Done(result);
    if (sample.on && State::Instance().currentSwapchain == this)
        FrameWeaveBridge::SampleOutput(_fgSwapChain, result);
    FrameWeaveUI::recompose = false;
    FrameWeaveUI::Presented(SUCCEEDED(result) ? presentQueue : nullptr);
    asyncBridge.Presented(this);
    asyncBridge.RetireInputs(this,_fg,weaveAsync && frameCopied && result==S_OK);'''),
    # Unity's DX11 discard chain has one game buffer. Keep its externally visible
    # index at zero, but rotate two independent, fenced transport slots internally.
    ('    return _currentFakeIndex;', '    return _bufferCount==1 ? 0 : _currentFakeIndex;'),
    ('_currentFakeIndex % _bufferCount : 0;', '_currentFakeIndex % std::max<UINT>(2,_bufferCount) : 0;'),
    ('(_currentFakeIndex + 1) % _bufferCount;', '(_currentFakeIndex + 1) % std::max<UINT>(2,_bufferCount);'),
    ("""        frameCopied = _RequestSharedBackBuffer(dx11Index) && _WaitForCopyAllocator(_currentFakeIndex) &&
                      _CopyDx11BackBufferToShared(dx11Index) && _WaitDx11ThenDx12() &&
                      _CopyDx11SharedToDx12FGBackBuffer(dx11Index);""",
     """        auto stageColor = [&](bool regions) {
            bool ready = _RequestSharedBackBuffer(dx11Index);
            if (!ready && _bufferCount==1 && _currentFakeIndex==1) {
                _currentFakeIndex=0;
                ready=_RequestSharedBackBuffer(dx11Index);
            }
            return ready && _WaitForCopyAllocator(_currentFakeIndex) &&
                (asyncBridge.owner!=this || asyncBridge.Writable(_openedDx11BackBuffers[_currentFakeIndex],_dx11Context4)) &&
                (regions ? sharedColor.Capture(_real,_dx11Context,_sharedDx11BackBufferCopies[_currentFakeIndex])
                         : _CopyDx11BackBufferToShared(dx11Index));
        };
        frameCopied = false;
        const bool whole=sharedColor.scene==nullptr;
        const bool staged=weaveAsync && ((!whole && !sharedColor.count) || stageColor(!whole));
        if (staged) {
            const auto point=_sharedFenceValue++;
            if (SUCCEEDED(_dx11Context4->Signal(_dx11Fence,point))) {
                _dx11Context4->Flush();
                frameCopied=asyncBridge.Transfer(_fgSwapChain,
                    _openedDx11BackBuffers[_currentFakeIndex],_dx12SharedFence,point,sharedColor);
            }
            if (asyncBridge.stopped) return DXGI_ERROR_DEVICE_REMOVED;
        }
        if (!frameCopied)
            frameCopied=((whole && staged) || stageColor(false)) && _WaitDx11ThenDx12() &&
                        _CopyDx11SharedToDx12FGBackBuffer(dx11Index);"""),
    ('bool Dx11wDx12SC::_WaitForCopyQueueIdle()\n{',
     'bool Dx11wDx12SC::_WaitForCopyQueueIdle()\n{\n    if (!FrameWeaveAsync::Idle(this)) return false;'),
    *[(name+tail, name+tail.replace('_bufferCount','std::max<UINT>(2,_bufferCount)'))
      for name in ('_sharedDx11BackBufferCopies','_openedDx11BackBuffers','_sharedBackBufferHandles','_openedDx11BackBufferStates')
      for tail in ('.size() != _bufferCount)', '.assign(_bufferCount,', '.size() <= index)\n        '+name+'.resize(_bufferCount,')],
    *[('            '+name+'.resize(_bufferCount,', '            '+name+'.resize(std::max<UINT>(2,_bufferCount),')
      for name in ('_sharedDx11BackBufferCopies','_openedDx11BackBuffers','_sharedBackBufferHandles','_openedDx11BackBufferStates')],
    # The caller checks the same slot before writing the shared texture.
    ('    if (!_WaitForCopyAllocator(copySlot))\n        return false;', '    // Slot and allocator already fenced by Present.'),
    ('    const auto waitResult = WaitForSingleObject(_copyFenceEvent, 5000);\n    const auto completedAfter',
     '    FrameWeaveBridge::WaitScope waitScope;\n    const auto waitResult = WaitForSingleObject(_copyFenceEvent, 5000);\n    const auto completedAfter'),
    ('    if (presentQueue == _dx12CommandQueue)', '    if (presentQueue == _dx12CommandQueue || _copyFence->GetCompletedValue() == _lastInteropCopyFenceValue)'),
    ('void Dx11wDx12SC::_ReleaseInteropBackBuffers()\n{','void Dx11wDx12SC::_ReleaseInteropBackBuffers()\n{\n    FrameWeaveAsync::Release(this);\n    FrameWeaveUI::Release(this);')])
edit('inputs/FG/Upscaler_Inputs_Dx11wDx12.cpp','29cced7957084f22c78fe5205bc63b215f7c87a7f46b88077a4c2e0a3a255541',[
    ('using namespace OptiMath;', """using namespace OptiMath;
namespace FrameWeaveAsync {
    bool BeforeWrite(UINT);
    bool CanDeferInputSync();
    bool Tag(const Dx11WithDx12::D3D11_UPSCALER_RESOURCE_CACHE_C&, ID3D12CommandQueue*, bool);
}"""),
    ('static Dx11WithDx12::D3D11_UPSCALER_RESOURCE_CACHE_C FgResourceCache = {};',
     """static Dx11WithDx12::D3D11_UPSCALER_RESOURCE_CACHE_C FgResourceCache = {};
namespace FrameWeaveAsync {
    Dx11WithDx12::D3D11_UPSCALER_RESOURCE_CACHE_C& DedicatedInputs() { return FgResourceCache; }
}"""),
    ('NVSDK_NGX_Parameter* parameters, UINT64 frameKey)',
     'NVSDK_NGX_Parameter* parameters, UINT64 frameKey, bool deferSync)'),
    ('frameKey, dontUseNtShared, false, true);',
     'frameKey, dontUseNtShared, false, !deferSync);'),
    ('    const Dx11WithDx12::D3D11_UPSCALER_RESOURCE_CACHE_C* cache = &FgResourceCache;',
     """    // Only the dedicated native FG cache contains just depth and motion.
    // SR and NR may use interop resources before the FG tags are submitted.
    const bool deferSync = feature->GetUpscalerType()==Upscaler::Reset &&
        FrameWeaveAsync::CanDeferInputSync();
    const Dx11WithDx12::D3D11_UPSCALER_RESOURCE_CACHE_C* cache = &FgResourceCache;"""),
    ('PrepareFgResourceCache(InParameters, Dx11WithDx12::NextUpscalerFrameId())',
     'PrepareFgResourceCache(InParameters, Dx11WithDx12::NextUpscalerFrameId(), deferSync)'),
    ('    // Next slot, the previous ones can still be in use by FG',
     """    if (!FrameWeaveAsync::BeforeWrite(FgResourceCache.FrameIndex+1)) return false;
    // Next slot, the previous ones can still be in use by FG"""),
    ('    const auto frameIndex = fg->GetIndex();', """    const auto frameIndex = fg->GetIndex();
    const bool weaveDirect = cache==&FgResourceCache && feature->GetUpscalerType()==Upscaler::Reset &&
        State::Instance().activeFgOutput==FGOutput::DLSSG && !fg->IsPaused() &&
        fg->GetIndexWillBeDispatched()==frameIndex && !Config::Instance()->FGEnableDepthScale.value_or_default() &&
        FrameWeaveAsync::Tag(*cache,fg->GetCommandQueue(),deferSync);
    // EvaluateState can change the route or invalidate direct tags. Restore
    // the ordinary interop dependency before any fallback access.
    if (deferSync && cache==&FgResourceCache && !weaveDirect && !Dx11WithDx12::SyncDx11ToDx12())
    {
        LOG_ERROR("FrameWeave FG input sync failed");
        return;
    }"""),
    *[(prefix+'setResource.validity = FG_ResourceValidity::ValidNow;',
       prefix+'setResource.validity = weaveDirect ? FG_ResourceValidity::UntilPresent : FG_ResourceValidity::ValidNow;')
      for prefix in ('\n        ','\n            ')]])
edit('framegen/dlssg/DLSSG_Common.cpp','66a573c5eb6f68776e43caf2c2e11454086844d70454ddf44845f845a35db1d4',[
    ('using namespace DirectX;', '''using namespace DirectX;
namespace FrameWeaveUI {
    extern thread_local bool recompose;
    void Result(bool ok);
}'''),
    ('    StreamlineHooks::applyMenuDlssgInterlock(options, true);','''    if (FrameWeaveUI::recompose)
        options.enableUserInterfaceRecomposition = sl::Boolean::eTrue;
    StreamlineHooks::applyMenuDlssgInterlock(options, true);'''),
    ('    if (dlssgSetOptionsResult != sl::Result::eOk)','''    if (FrameWeaveUI::recompose && options.mode == sl::DLSSGMode::eOn)
    {
        FrameWeaveUI::Result(dlssgSetOptionsResult == sl::Result::eOk);
        if (dlssgSetOptionsResult != sl::Result::eOk)
        {
            options.enableUserInterfaceRecomposition = sl::Boolean::eFalse;
            dlssgSetOptionsResult = StreamlineProxy::DLSSGSetOptions()(_viewport, options);
        }
    }
    if (dlssgSetOptionsResult != sl::Result::eOk)''')])
edit('dllmain.cpp','8989dc3804782ea989874e1618adc218710d33865de8f5ac6d7946c1afec3052',[
    ('#include "Logger.h"', '#include "Logger.h"\n#include "BootVaM.h"'),
    ('    DxgiHooks::LoadForLuma();', '''    // The initial attempt can precede DXGI discovery in Unity. Retry
    // after GPU identification, before loading the legacy ReShade runtime.
    if (ShouldLoadReShade() && FrameWeaveBoot::NeedsReShadeOrder())
    {
        DxgiProxy::Init();
        DxgiHooks::Hook();
        DxgiHooks::HookFactoryMethods();
        LOG_INFO("FrameWeave ReShade: DXGI factory priority before DLSS-G");
    }
    DxgiHooks::LoadForLuma();'''),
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
edit('shaders/dlssnr/DlssNr_Dx12_Encode.cpp','c7a5a31dc0599ae4a9be77e45f4af44e1bcf1f87b0701375cf909fee0972c10d',[
    ('#include "DlssNr_Dx12_State.h"', '#include "DlssNr_Dx12_State.h"\nnamespace FrameWeaveNr { void Size(unsigned,unsigned); }'),
    ('    resolveParams.CompareMode = cfg.DlssNrCompare.value_or_default();',
     '    FrameWeaveNr::Size(nr.workWidth,nr.workHeight);\n    resolveParams.CompareMode = cfg.DlssNrCompare.value_or_default();')])
edit('dlssnr/DlssNr_Pipeline_Dx12.cpp','02475007d0b03d84f73b98299c2ed2b5efea96afcdebe96b0c8cc25730df1042',[
    ('#include <Config.h>', '#include <Config.h>\n#include <LiveNr.h>'),
    ('const bool result = shader.Dispatch(commandList, input, depth, motion, output, frame, timingQueue);', 'const bool result = shader.Dispatch(commandList, input, depth, motion, output, frame, timingQueue);\n            FrameWeaveNr::Record(result);')])
edit('inputs/NVNGX_DLSS_Dx11.cpp','f04b25661dcc58d88ac17b4dbe19fdff982d22d119557f8326d2189f91ad2bba',[
    ('#include <misc/IdentifyGpu.h>', '#include <misc/IdentifyGpu.h>\n#include <NativeInput.h>'),
    ('        LOG_INFO("Creating new {} feature", UpscalerDisplayName(upscalerChoice));',
     '''        if (FrameWeaveInput::mode)
            LOG_INFO("FrameWeave native input, SR off, NR={}", FrameWeaveInput::mode==2);
        else
            LOG_INFO("Creating new {} feature", UpscalerDisplayName(upscalerChoice));'''),
    ('        if (!FeatureProvider_Dx11::GetFeature(upscalerChoice,',
     '''        if (FrameWeaveInput::mode==1)
            Dx11Contexts[handleId].feature=std::make_unique<FrameWeaveInput::Native11>(handleId,InParameters);
        else if (FrameWeaveInput::mode==2)
            Dx11Contexts[handleId].feature=std::make_unique<FrameWeaveInput::NativeNr>(handleId,InParameters);
        else if (!FeatureProvider_Dx11::GetFeature(upscalerChoice,'''),
    ('    if (InFeatureID == NVSDK_NGX_Feature_SuperSampling)\n    {\n        Upscaler upscalerChoice',
     '''    Upscaler weaveRequest = Upscaler::Reset;
    if (InFeatureID == NVSDK_NGX_Feature_SuperSampling)
    {
        Upscaler upscalerChoice'''),
    ('        if (FrameWeaveInput::mode)\n            LOG_INFO("FrameWeave native input',
     '''        if (!FrameWeaveInput::mode) weaveRequest=upscalerChoice;
        if (FrameWeaveInput::mode)
            LOG_INFO("FrameWeave native input'''),
    ('    if (deviceContext->ModuleLoaded() && deviceContext->Init(D3D11Device, InDevCtx, InParameters))',
     '''    const bool weaveDlss=weaveRequest==Upscaler::DLSS || weaveRequest==Upscaler::DLSS_on12;
    if (weaveDlss && deviceContext->GetUpscalerType()!=weaveRequest) {
        Config::Instance()->Dx11Upscaler.set_volatile_value(weaveRequest);
        LOG_ERROR("FrameWeave: requested DLSS unavailable, refusing silent backend change");
        return NVSDK_NGX_Result_FAIL_FeatureNotSupported;
    }
    bool initialized=false;
    try { initialized=deviceContext->ModuleLoaded() && deviceContext->Init(D3D11Device, InDevCtx, InParameters); }
    catch (...) {
        LOG_ERROR("FrameWeave: C++ exception during DX11 feature initialization");
        return NVSDK_NGX_Result_FAIL_PlatformError;
    }
    if (initialized)'''),
    ('    LOG_ERROR("CreateFeature failed");','''    LOG_ERROR("CreateFeature failed");
    if (weaveDlss || FrameWeaveInput::mode) return NVSDK_NGX_Result_FAIL_PlatformError;'''),
    ('    auto upscaleResult = deviceContext->Evaluate(InDevCtx, InParameters);',
     '''    bool upscaleResult=false;
    try { upscaleResult=deviceContext->Evaluate(InDevCtx, InParameters); }
    catch (...) {
        if (suppressDx11HudfixTracking) Hudfix_Dx11::SetSkipStatus(false);
        LOG_ERROR("FrameWeave: C++ exception during DX11 feature evaluation");
        return NVSDK_NGX_Result_FAIL_PlatformError;
    }
    if (!upscaleResult && (deviceContext->GetUpscalerType()==Upscaler::DLSS ||
                           deviceContext->GetUpscalerType()==Upscaler::DLSS_on12)) {
        if (suppressDx11HudfixTracking) Hudfix_Dx11::SetSkipStatus(false);
        LOG_ERROR("FrameWeave: DLSS evaluation failed, retaining original image");
        return NVSDK_NGX_Result_Fail;
    }
    if (FrameWeaveInput::mode && (!upscaleResult || deviceContext->GetUpscalerType()!=Upscaler::Reset))
    {
        if (suppressDx11HudfixTracking) Hudfix_Dx11::SetSkipStatus(false);
        LOG_ERROR("FrameWeave native input failed");
        return NVSDK_NGX_Result_Fail;
    }''')])
edit('upscalers/IFeature_Dx11wDx12.cpp','3dd8ec233fc12d1bb0cb8ad014d541ce3f10ae3bcac9ec50a0493b8b495d9c60',[
    ('const bool reactiveRequired = Config::Instance()->Dx11Upscaler.value_or_default() == Upscaler::XeSS ||',
     'const bool reactiveRequired = GetUpscalerType()!=Upscaler::Reset && (Config::Instance()->Dx11Upscaler.value_or_default() == Upscaler::XeSS ||'),
    ('Config::Instance()->Dx11Upscaler.value_or_default() == Upscaler::XeSS_on12;',
     'Config::Instance()->Dx11Upscaler.value_or_default() == Upscaler::XeSS_on12);')])
edit('upscalers/IFeature_Dx12.cpp','c6efe7142a437ea74065143122fa0135a0c2542e5166fe2aad9f29c68d03ce27',[
    ('    const bool nrBeforeUpscale =', '    const bool nrBeforeUpscale = upscaler!=Upscaler::Reset &&')])
for path, source in changes.items():
    path.write_text(source, encoding='utf-8', newline='\n')
for rel in ['framegen/dlssg/LiveDlssg.h','BootGuard.h','BootVaM.h','FsrVersion.h','FrameWeaveUI.h','BridgeAsync.h','InputRetirement.h','BridgeStats.h','LiveNr.h','NativeInput.h']:
    (base/rel).write_bytes(Path(__file__).with_name(Path(rel).name).read_bytes())
