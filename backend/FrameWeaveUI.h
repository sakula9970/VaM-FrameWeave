// SPDX-License-Identifier: GPL-3.0-only
// Included once in the DX11 bridge. All graphics work runs on the render thread.
#pragma once
#include <d3dcompiler.h>
#include <wrl/client.h>

namespace FrameWeaveUI
{
using Microsoft::WRL::ComPtr;
thread_local bool recompose = false;
thread_local bool fencedTags = false;
static std::atomic<int> status { 0 }, accepted { 0 };
static bool failed = false;
static IDXGISwapChain* owner = nullptr;
static UINT width = 0, height = 0;
static UINT64 pending = 0;
static ComPtr<ID3D11ComputeShader> split;
static ComPtr<ID3D11Buffer> bounds;
static ComPtr<ID3D11Texture2D> finalImage;
static ComPtr<ID3D11ShaderResourceView> finalView;
// Pixel edges in DXGI coordinates, right/bottom exclusive. Empty = hidden.
struct Region { int left, top, right, bottom; };
struct Regions { Region menu, loading, waiting, images; };
struct Source
{
    ComPtr<ID3D11Texture2D> texture;
    Regions areas {};
};
static Source captured;

struct Pair
{
    ComPtr<ID3D11Texture2D> scene, ui;
    ComPtr<ID3D11ShaderResourceView> sceneView;
    ComPtr<ID3D11UnorderedAccessView> uiView;
    Dx11WithDx12::D3D11_TEXTURE2D_RESOURCE_C sceneShare {}, uiShare {};
    // The same two textures are reused until the swapchain is released.
    ComPtr<ID3D11Fence> reuse11;
    ComPtr<ID3D12Fence> reuse12;
    UINT64 ticket = 0;
    bool tracked = false;
};
static Pair slots[BUFFER_COUNT];
static Pair* submitted = nullptr;
static void Presented(ID3D12CommandQueue* queue)
{
    Pair* p = std::exchange(submitted, nullptr);
    if (!p || !queue || !p->reuse12 || (queue!=Dx11WithDx12::GetD3D12CommandQueue() && !FrameWeaveAsync::Active(queue))) return;
    p->tracked = SUCCEEDED(queue->Signal(p->reuse12.Get(), ++p->ticket));
}
static bool Ready(Pair& p, ID3D11DeviceContext4* ctx)
{
    if (!p.tracked)
        return Dx11WithDx12::SyncDx12ToDx11();
    const auto complete = p.reuse11->GetCompletedValue();
    if (complete == UINT64_MAX) return false;
    // Only wait for this slot's last use, never for newer unrelated presents.
    return complete >= p.ticket || SUCCEEDED(ctx->Wait(p.reuse11.Get(), p.ticket));
}
static void CreateFence(Pair& p)
{
    auto* dev11 = Dx11WithDx12::GetD3D11Device();
    auto* dev12 = WithDx12::GetD3D12Device();
    if (!dev11 || !dev12 || State::Instance().isRunningOnLinux ||
        FAILED(dev11->CreateFence(0,D3D11_FENCE_FLAG_SHARED,IID_PPV_ARGS(&p.reuse11)))) return;
    HANDLE h = nullptr;
    if (FAILED(p.reuse11->CreateSharedHandle(nullptr, GENERIC_ALL, nullptr, &h))) return;
    dev12->OpenSharedHandle(h,IID_PPV_ARGS(&p.reuse12));
    CloseHandle(h);
}

static void Fail(int code)
{
    failed = true;
    status = code;
    LOG_WARN("FrameWeave UI fallback {}", code);
}

void Result(bool ok)
{
    if (!ok) { Fail(-4); return; }
    if (++accepted == 1)
        LOG_INFO("FrameWeave UI: DLSS-G accepted HUDLessColor + UIColor and recomposition");
    status = 1;
}

static void Release(IDXGISwapChain* sc)
{
    if (owner != sc) return;
    submitted=nullptr;
    for (auto& slot : slots)
    {
        Dx11WithDx12::ReleaseSharedResource(&slot.sceneShare);
        Dx11WithDx12::ReleaseSharedResource(&slot.uiShare);
        slot.reuse11.Reset(); slot.reuse12.Reset(); slot.ticket=0; slot.tracked=false;
        slot.sceneView.Reset(); slot.uiView.Reset();
        slot.scene.Reset(); slot.ui.Reset();
    }
    finalView.Reset(); finalImage.Reset(); split.Reset(); bounds.Reset();
    captured.texture.Reset();
    owner = nullptr;
    pending = 0;
    failed = false;
    status = 0;
}

static bool Init(ID3D11Device* dev, Pair& p, D3D11_TEXTURE2D_DESC desc)
{
    // Both snapshots are byte-identical outside late overlay draws. An opaque
    // mask retains the exact displayed RGB, including already blended edges.
    static const char shader[] = R"(
cbuffer Box : register(b0) { uint4 edges; };
Texture2D<float4> scene : register(t0);
Texture2D<float4> finalImage : register(t1);
RWTexture2D<float4> layer : register(u0);
[numthreads(8,8,1)]
void main(uint3 id : SV_DispatchThreadID) {
    id.xy += edges.xy;
    if (any(id.xy >= edges.zw)) return;
    float3 rgb = finalImage[id.xy].rgb;
    layer[id.xy] = any(rgb != scene[id.xy].rgb) ? float4(rgb,1) : float4(0,0,0,0);
})";
    if (!split)
    {
        D3D11_BUFFER_DESC cb {};
        cb.ByteWidth = sizeof(Region);
        cb.BindFlags = D3D11_BIND_CONSTANT_BUFFER;
        cb.Usage = D3D11_USAGE_DEFAULT;
        if (FAILED(dev->CreateBuffer(&cb, nullptr, &bounds))) return false;
        ComPtr<ID3DBlob> blob;
        if (FAILED(D3DCompile(shader, sizeof(shader)-1, nullptr, nullptr, nullptr, "main", "cs_5_0",
                              D3DCOMPILE_OPTIMIZATION_LEVEL3, 0, &blob, nullptr)) ||
            FAILED(dev->CreateComputeShader(blob->GetBufferPointer(), blob->GetBufferSize(), nullptr, &split)))
            return false;
    }
    desc.Format = DXGI_FORMAT_R8G8B8A8_UNORM;
    desc.Usage = D3D11_USAGE_DEFAULT;
    desc.BindFlags = D3D11_BIND_SHADER_RESOURCE;
    desc.CPUAccessFlags = desc.MiscFlags = 0;
    if (!finalImage && (FAILED(dev->CreateTexture2D(&desc, nullptr, &finalImage)) ||
        FAILED(dev->CreateShaderResourceView(finalImage.Get(), nullptr, &finalView)))) return false;
    desc.MiscFlags = D3D11_RESOURCE_MISC_SHARED;
    if (!Config::Instance()->DontUseNTShared.value_or_default())
        desc.MiscFlags |= D3D11_RESOURCE_MISC_SHARED_NTHANDLE;
    if (FAILED(dev->CreateTexture2D(&desc, nullptr, &p.scene)) ||
        FAILED(dev->CreateShaderResourceView(p.scene.Get(), nullptr, &p.sceneView))) return false;
    desc.BindFlags |= D3D11_BIND_UNORDERED_ACCESS;
    return SUCCEEDED(dev->CreateTexture2D(&desc, nullptr, &p.ui)) &&
           SUCCEEDED(dev->CreateUnorderedAccessView(p.ui.Get(), nullptr, &p.uiView));
}

static std::mutex slotMutex;
static Source sources[16];
static void Capture(int slot)
{
    Source source;
    {
        std::lock_guard lock(slotMutex);
        source = std::move(sources[slot]);
    }
    auto& scene = source.texture;
    pending = 0;
    captured.texture.Reset();
    if (!scene || failed) return;
    auto& s = State::Instance();
    auto* cfg = Config::Instance();
    auto* fg = s.currentFG;
    auto* sc = s.currentSwapchain;
    if (s.isShuttingDown || !sc || !fg || s.activeFgInput != FGInput::Upscaler ||
        s.activeFgOutput != FGOutput::DLSSG || s.swapchainInteropApi != SwapchainInteropApi::Dx11wDx12 ||
        !cfg->IsFGEnabled() || !fg->IsActive() || fg->IsPaused()) { status = 0; return; }
    // A whole-picture pass between snapshots would turn the entire frame into UI.
    if (cfg->LoadReShade.value_or_default() || GetModuleHandleW(L"ReShade64.dll") ||
        GetProcAddress(GetModuleHandleW(L"dxgi.dll"), "ReShadeRegisterAddon") ||
        GetProcAddress(GetModuleHandleW(L"d3d11.dll"), "ReShadeRegisterAddon"))
    { status = -1; return; }
    if (cfg->LoadSpecialK.value_or_default() || cfg->FGHUDFix.value_or_default() ||
        cfg->FGDrawUIOverFG.value_or_default() || cfg->FGDisableHudless.value_or_default() ||
        cfg->FGDisableUI.value_or_default() || cfg->FGHudlessFlip.value_or_default()) { status = -2; return; }
    if (owner && sc != owner) return;
    auto* ctx = Dx11WithDx12::GetD3D11DeviceContext();
    ComPtr<ID3D11Texture2D> back;
    if (!ctx || FAILED(sc->GetBuffer(0, IID_PPV_ARGS(&back)))) { status = 0; return; }
    ComPtr<ID3D11Device> device, sceneDevice;
    ctx->GetDevice(&device);
    scene->GetDevice(&sceneDevice);
    if (!device || device.Get() != sceneDevice.Get()) { status = -2; return; }
    D3D11_TEXTURE2D_DESC d {};
    back->GetDesc(&d);
    D3D11_TEXTURE2D_DESC src {};
    scene->GetDesc(&src);
    if ((src.Format != DXGI_FORMAT_R8G8B8A8_UNORM && src.Format != DXGI_FORMAT_R8G8B8A8_UNORM_SRGB &&
         src.Format != DXGI_FORMAT_R8G8B8A8_TYPELESS) || src.Width!=d.Width || src.Height!=d.Height ||
        src.MipLevels!=1 || src.ArraySize!=1 || src.SampleDesc.Count!=1) { status=-2; return; }
    if ((d.Format != DXGI_FORMAT_R8G8B8A8_UNORM && d.Format != DXGI_FORMAT_R8G8B8A8_UNORM_SRGB) ||
        d.SampleDesc.Count != 1 || d.MipLevels != 1 || d.ArraySize != 1 ||
        (owner && (width != d.Width || height != d.Height))) { status = -2; return; }
    owner = sc;
    width = d.Width; height = d.Height;
    auto& p = slots[fg->GetIndex()];
    if (!p.uiView)
    {
        if (!Init(device.Get(), p, d)) { Fail(-3); return; }
        CreateFence(p);
    }
    // Queue a GPU wait before reusing a slot read by previous DLSS-G presents.
    else if (!Ready(p,ctx)) { Fail(-3); return; }
    // Unity cannot update this texture again before Present on this context.
    // Keep its matching rectangles and reference together until then.
    captured = std::move(source);
    pending = fg->FrameCount();
}

static void Split(ID3D11DeviceContext* ctx, Pair& p, const Regions& areas)
{
    ID3D11ShaderResourceView* oldViews[2] {};
    ComPtr<ID3D11UnorderedAccessView> oldTarget;
    ComPtr<ID3D11ComputeShader> oldShader;
    ID3D11ClassInstance* classes[D3D11_SHADER_MAX_INTERFACES] {};
    UINT count = D3D11_SHADER_MAX_INTERFACES;
    ComPtr<ID3D11Buffer> oldBounds;
    ctx->CSGetConstantBuffers(0, 1, &oldBounds);
    ctx->CSGetShader(&oldShader, classes, &count);
    ctx->CSGetShaderResources(0, 2, oldViews);
    ctx->CSGetUnorderedAccessViews(0, 1, &oldTarget);
    ID3D11ShaderResourceView* views[] = {p.sceneView.Get(), finalView.Get()};
    ctx->CSSetShader(split.Get(), nullptr, 0);
    ctx->CSSetShaderResources(0, 2, views);
    ctx->CSSetUnorderedAccessViews(0, 1, p.uiView.GetAddressOf(), nullptr);
    ctx->CSSetConstantBuffers(0, 1, bounds.GetAddressOf());
    for (auto r : {areas.menu, areas.loading, areas.waiting, areas.images})
    {
        if (r.right == 0) continue;
        ctx->UpdateSubresource(bounds.Get(), 0, nullptr, &r, 0, 0);
        ctx->Dispatch((r.right-r.left+7)/8, (r.bottom-r.top+7)/8, 1);
    }
    ctx->CSSetConstantBuffers(0, 1, oldBounds.GetAddressOf());
    ctx->CSSetUnorderedAccessViews(0, 1, oldTarget.GetAddressOf(), nullptr);
    ctx->CSSetShaderResources(0, 2, oldViews);
    ctx->CSSetShader(oldShader.Get(), classes, count);
    for (auto* v : oldViews) if (v) v->Release();
    for (UINT i=0; i<count; ++i) if (classes[i]) classes[i]->Release();
}

static bool Submit(IDXGISwapChain* sc, ID3D12CommandQueue* presentQueue, FrameWeaveAsync::Color& sharedColor)
{
    if (sc != owner || !pending) return false;
    const auto frame = std::exchange(pending, UINT64(0));
    Source source = std::move(captured);
    auto& s = State::Instance();
    auto* fg = s.currentFG;
    if (s.currentSwapchain != sc || s.activeFgOutput != FGOutput::DLSSG ||
        !fg || fg->FrameCount() != frame || !fg->IsActive() || fg->IsPaused() ||
        fg->GetIndex() != fg->GetIndexWillBeDispatched()) { status = 0; return false; }
    const int index = fg->GetIndex();
    auto& p = slots[index];
    auto* dev = WithDx12::GetD3D12Device();
    auto* ctx = Dx11WithDx12::GetD3D11DeviceContext();
    auto* cmd = fg->GetUICommandList(index);
    ComPtr<ID3D11Texture2D> back;
    if (!dev || !ctx || !cmd || FAILED(sc->GetBuffer(0, IID_PPV_ARGS(&back)))) { status = 0; return false; }
    // Preserve all unrelated overlays in the scene. Only replace pixels
    // inside VaM's active controls with their pre-UI background.
    p.tracked=false;
    ctx->CopyResource(p.scene.Get(), back.Get());
    bool visible = false;
    const float clear[4] {};
    ctx->ClearUnorderedAccessViewFloat(p.uiView.Get(), clear);
    auto& areas = source.areas;
    for (auto* rect : {&areas.menu, &areas.loading, &areas.waiting, &areas.images})
    {
        Region& r = *rect;
        if (r.left < 0 || r.top < 0 || r.right <= r.left || r.bottom <= r.top ||
            UINT(r.right) > width || UINT(r.bottom) > height) { r = {}; continue; }
        D3D11_BOX box{UINT(r.left),UINT(r.top),0,UINT(r.right),UINT(r.bottom),1};
        sharedColor.boxes[sharedColor.count++]=box;
        ctx->CopySubresourceRegion(p.scene.Get(), 0, box.left, box.top, 0, source.texture.Get(), 0, &box);
        ctx->CopySubresourceRegion(finalImage.Get(), 0, box.left, box.top, 0, back.Get(), 0, &box);
        visible = true;
    }
    // Keep recomposition stable even with no visible UI. Only dispatch on
    // validated pixels, since finalImage is undefined outside those regions.
    if (visible) Split(ctx, p, areas);
    const bool legacy = Config::Instance()->DontUseNTShared.value_or_default();
    auto share = [&](const char* name, ID3D11Texture2D* tex, auto& cache) {
        if (cache.Dx12Resource && cache.OpenedDx12Device==dev && cache.SourceTexture==tex &&
            cache.Dx11Handle && cache.Dx12Handle==cache.Dx11Handle) return true;
        return Dx11WithDx12::PrepareTextureFrom11To12(name,dev,tex,&cache,false,false,legacy,frame);
    };
    const bool asyncUI=FrameWeaveAsync::Active(presentQueue) && fg->GetCommandQueue()==presentQueue;
    if (!share("WeaveScene", p.scene.Get(), p.sceneShare) || !share("WeaveUI", p.ui.Get(), p.uiShare) ||
        !(asyncUI ? FrameWeaveAsync::Forward(presentQueue) : Dx11WithDx12::SyncDx11ToDx12())) { Fail(-3); return false; }
    // DLSS-G consumes this slot before returning the presenting queue.
    // Advertise the longer lifetime only for that exact queue and slot.
    struct TagScope {
        ~TagScope(){fencedTags=false;}
    } scope;
    fencedTags=p.reuse12 && presentQueue && fg->GetCommandQueue()==presentQueue &&
        (asyncUI || fg->GetCommandQueue()==Dx11WithDx12::GetD3D12CommandQueue());
    submitted=&p;
    Dx12Resource r {};
    r.frameIndex = index;
    r.width = width; r.height = height;
    r.cmdList = cmd;
    r.type = FG_ResourceType::HudlessColor;
    r.resource = p.sceneShare.Dx12Resource;
    if (!fg->SetResource(&r)) { Fail(-4); return false; }
    r.type = FG_ResourceType::UIColor;
    r.resource = p.uiShare.Dx12Resource;
    if (!fg->SetResource(&r)) { Fail(-4); return false; }
    // The copy queue restores original backbuffer bytes only inside these boxes.
    if (fencedTags && asyncUI)
        sharedColor.scene=p.sceneShare.Dx12Resource;
    return true;
}
}

extern "C" __declspec(dllexport) int __cdecl FrameWeaveUISourceV2(
    int slot, ID3D11Texture2D* tex, const FrameWeaveUI::Regions* areas)
{
    if (!tex || !areas || slot < 0 || slot >= 16) return 0;
    std::lock_guard lock(FrameWeaveUI::slotMutex);
    auto& source = FrameWeaveUI::sources[slot];
    if (source.texture) return 0;
    source.texture = tex;
    source.areas = *areas;
    return 1;
}

extern "C" __declspec(dllexport) void __stdcall FrameWeaveCaptureUIV1(int op)
{
    if (op >= 1 && op <= 16) FrameWeaveUI::Capture(op-1);
    else
    {
        if (FrameWeaveUI::owner) FrameWeaveUI::Release(FrameWeaveUI::owner);
        FrameWeaveUI::status = 0;
    }
}

extern "C" __declspec(dllexport) int __cdecl FrameWeaveUIStatusV1(int op)
{
    return op == 1 ? FrameWeaveUI::accepted.load() : FrameWeaveUI::status.load();
}
