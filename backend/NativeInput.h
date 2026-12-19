// SPDX-License-Identifier: GPL-3.0-only
#pragma once
#include <upscalers/IFeature_Dx11wDx12.h>

// Unity brackets the WeaveDX render event on the render thread. The normal
// DX11 input path still owns FG timing, motion, depth and swapchain state.
// No vendor SR/AA feature is created for a full-resolution input.
namespace FrameWeaveInput {
static thread_local int mode = 0;

class Native11 final : public IFeature_Dx11 {
public:
    Native11(unsigned id, NVSDK_NGX_Parameter* p) : IFeature(id,p), IFeature_Dx11(id,p) {
        _moduleLoaded=true;
    }
    Upscaler GetUpscalerType() const override { return Upscaler::Reset; }
    bool IsWithDx12() override { return false; }
    feature_version Version() override { return {}; }
    bool InitInternal(ID3D11DeviceContext*, NVSDK_NGX_Parameter* p) override {
        _initParameters=SetInitParameters(p);
        SetInit(_initParameters && _renderWidth && _renderHeight &&
                _renderWidth==_displayWidth && _renderHeight==_displayHeight);
        return IsInited();
    }
    bool EvaluateInternal(ID3D11DeviceContext* ctx, NVSDK_NGX_Parameter* p) override {
        ID3D11Resource *src=nullptr, *dst=nullptr;
        p->Get(NVSDK_NGX_Parameter_Color,&src);
        p->Get(NVSDK_NGX_Parameter_Output,&dst);
        if (!src || !dst) return false;
        if (src!=dst) ctx->CopyResource(dst,src);
        _hasColor=_hasDepth=_hasMV=_hasOutput=true;
        return true;
    }
};

// Only the NR path needs to share full-resolution color with the DX12
// compute queue. The existing post-processing pipeline owns the NR pass.
class NativeColor final : public IFeature_Dx12 {
public:
    NativeColor(unsigned id, NVSDK_NGX_Parameter* p) : IFeature(id,p), IFeature_Dx12(id,p) {
        _moduleLoaded=true;
    }
    Upscaler GetUpscalerType() const override { return Upscaler::Reset; }
    bool IsWithDx12() override { return false; }
    bool AutoExposure() override { return true; } // No external exposure texture.
    feature_version Version() override { return {}; }
    bool InitInternal(ID3D12GraphicsCommandList*, NVSDK_NGX_Parameter* p) override {
        _initParameters=SetInitParameters(p);
        SetInit(_initParameters && _renderWidth && _renderHeight &&
                _renderWidth==_displayWidth && _renderHeight==_displayHeight);
        return IsInited();
    }
    bool EvaluateInternal(ID3D12GraphicsCommandList* cmd, NVSDK_NGX_Parameter* p) override {
        auto src=GetUpscalerResource_Dx12(p,NVSDK_NGX_Parameter_Color);
        auto dst=GetUpscalerResource_Dx12(p,NVSDK_NGX_Parameter_Output);
        if (!src || !dst || src==dst) return false;
        const auto a=src->GetDesc(), b=dst->GetDesc();
        if (a.Width!=b.Width || a.Height!=b.Height || a.Format!=b.Format ||
            a.MipLevels!=b.MipLevels || a.DepthOrArraySize!=b.DepthOrArraySize ||
            a.SampleDesc.Count!=b.SampleDesc.Count) {
            LOG_ERROR("FrameWeave native NR color mismatch {}x{} ({}) -> {}x{} ({})",
                      a.Width,a.Height,(int)a.Format,b.Width,b.Height,(int)b.Format);
            return false;
        }
        constexpr auto read=D3D12_RESOURCE_STATE_NON_PIXEL_SHADER_RESOURCE;
        constexpr auto write=D3D12_RESOURCE_STATE_UNORDERED_ACCESS;
        ResourceBarrier(cmd,src,read,D3D12_RESOURCE_STATE_COPY_SOURCE);
        ResourceBarrier(cmd,dst,write,D3D12_RESOURCE_STATE_COPY_DEST);
        cmd->CopyResource(dst,src);
        ResourceBarrier(cmd,dst,D3D12_RESOURCE_STATE_COPY_DEST,write);
        ResourceBarrier(cmd,src,D3D12_RESOURCE_STATE_COPY_SOURCE,read);
        _hasColor=_hasDepth=_hasMV=_hasOutput=true;
        ++_frameCount;
        return true;
    }
};

class NativeNr final : public IFeature_Dx11wDx12 {
public:
    NativeNr(unsigned id, NVSDK_NGX_Parameter* p) :
        IFeature(id,p), IFeature_Dx11(id,p), IFeature_Dx11wDx12(id,p) {
        dx12Feature=std::make_unique<NativeColor>(id,p);
    }
    Upscaler GetUpscalerType() const override { return Upscaler::Reset; }
};
}

extern "C" __declspec(dllexport) void __stdcall FrameWeaveNativeInputV1(int mode) {
    FrameWeaveInput::mode=(mode==1 || mode==2) ? mode : 0;
}
