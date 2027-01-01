// SPDX-License-Identifier: GPL-3.0-only
#pragma once
#include <wrl/client.h>
#include "InputRetirement.h"

// Render-thread state belonging to the current DX11 wrapper. The DX12 game
// queue submitting Streamline commands can differ from the interop queue.
namespace FrameWeaveAsync {
using Microsoft::WRL::ComPtr;
using Cache = Dx11WithDx12::D3D11_UPSCALER_RESOURCE_CACHE_C;
Cache& DedicatedInputs();
struct Color {
    ID3D12Resource* scene = nullptr;
    D3D11_BOX boxes[4]{};
    UINT count = 0;
    // Capture only the original UI rectangles. Outside them the HUD-less
    // scene and game backbuffer have identical bytes, including alpha.
    bool Capture(IDXGISwapChain* sc, ID3D11DeviceContext* ctx, ID3D11Texture2D* target) const {
        ComPtr<ID3D11Texture2D> src;
        if (FAILED(sc->GetBuffer(0,IID_PPV_ARGS(&src)))) return false;
        for (UINT i=0;i<count;++i) {
            auto& r=boxes[i];
            ctx->CopySubresourceRegion(target,0,r.left,r.top,0,src.Get(),0,&r);
        }
        return true;
    }
};
struct SharedFence {
    ComPtr<ID3D11Fence> d11;
    ComPtr<ID3D12Fence> d12;
    UINT64 next = 0;
    bool Init(ID3D11Device5* a, ID3D12Device* b) {
        if (!a || !b || FAILED(a->CreateFence(0,D3D11_FENCE_FLAG_SHARED,IID_PPV_ARGS(&d11)))) return false;
        HANDLE h = nullptr;
        if (FAILED(d11->CreateSharedHandle(nullptr,GENERIC_ALL,nullptr,&h))) return false;
        const auto hr = b->OpenSharedHandle(h,IID_PPV_ARGS(&d12));
        CloseHandle(h);
        return SUCCEEDED(hr);
    }
};
struct Input {
    UINT64 ticket = 0;
    bool pending = false;
    ComPtr<ID3D12Resource> depth, mv;
};
struct Slot {
    ComPtr<ID3D12CommandAllocator> allocator;
    ComPtr<ID3D12GraphicsCommandList> list;
    ComPtr<ID3D12Resource> source, regions;
    UINT64 ticket = 0;
};
struct Bridge {
    IDXGISwapChain* owner = nullptr;
    ComPtr<ID3D12CommandQueue> game, copy;
    ComPtr<ID3D12Fence> before;
    SharedFence done;
    SharedFence read, upload;
    Slot slots[3];
    Input inputs[DX11_WITH_DX12_INPUT_FRAMES];
    InputRetirement retirement;
    UINT64 serial = 0, last = 0;
    UINT rectFrames=0;
    UINT frames = 0, reused = 0, tags = 0, waits = 0, busy = 0;
    bool stopped = false;
    bool readerSync = false;
    UINT readerHandoffs = 0;

    bool Init(IDXGISwapChain* sc, ID3D12CommandQueue* q, ID3D12Device* dev, ID3D11Device5* dx11) {
        if (owner) return owner==sc && game.Get()==q && copy && !stopped;
        auto& s=State::Instance();
        if (!q || !dev || !dx11 || s.currentSwapchain!=sc || s.isRunningOnLinux ||
            s.activeFgOutput!=FGOutput::DLSSG || s.activeFgInput!=FGInput::Upscaler ||
            !s.currentFG || s.currentFG->GetCommandQueue()!=q) return false;
        owner=sc;
        game=q;
        D3D12_COMMAND_QUEUE_DESC desc{};
        desc.Type=D3D12_COMMAND_LIST_TYPE_COPY;
        if (!read.Init(dx11,dev) || !upload.Init(dx11,dev) ||
            !done.Init(dx11,dev) ||
            FAILED(dev->CreateFence(0,D3D12_FENCE_FLAG_NONE,IID_PPV_ARGS(&before)))) return false;
        for (auto& slot:slots) {
            if (FAILED(dev->CreateCommandAllocator(desc.Type,IID_PPV_ARGS(&slot.allocator))) ||
                FAILED(dev->CreateCommandList(0,desc.Type,slot.allocator.Get(),nullptr,IID_PPV_ARGS(&slot.list))) ||
                FAILED(slot.list->Close())) return false;
        }
        if (FAILED(dev->CreateCommandQueue(&desc,IID_PPV_ARGS(&copy)))) return false;
        // Read only when the bridge is created. No INI access on the frame path.
        auto* cfg=Config::Instance();
        readerSync=cfg->GetRawValue("FrameWeave","FgReaderSync")=="1" &&
            cfg->GetRawValue("FrameWeave","Generator")=="DLSS" &&
            cfg->FGNvngxReplacement.value_or_default()!=FGNvngxReplacement::Custom;
        LOG_INFO("FrameWeave async COPY active, shared input slots {}, separate FG queue {}",
                 DX11_WITH_DX12_INPUT_FRAMES,q!=Dx11WithDx12::GetD3D12CommandQueue());
        return true;
    }
    bool Writable(ID3D12Resource* src,ID3D11DeviceContext4* ctx) {
        if (!src || !last) return true;
        for (auto& slot:slots) if((slot.source.Get()==src || slot.regions.Get()==src) && slot.ticket) {
            const auto completed=done.d11->GetCompletedValue();
            if (completed==UINT64_MAX) return false;
            if (completed<slot.ticket) {
                if (FAILED(ctx->Wait(done.d11.Get(),slot.ticket))) return false;
                ++waits;
            }
        }
        return true;
    }
    // Sources are ordinary shared textures in COMMON. COPY queue accesses
    // implicitly promote to COPY_SOURCE/DEST and decay at Execute completion.
    bool Transfer(IDXGISwapChain4* chain, ID3D12Resource* shadow, ID3D12Fence* written,
                  UINT64 ready, const Color& color) {
        auto* src=color.scene ? color.scene : shadow;
        const bool patch=color.scene && color.count;
        if (!src || (patch && !shadow)) return false;
        ComPtr<ID3D12Resource> dst;
        if (FAILED(chain->GetBuffer(chain->GetCurrentBackBufferIndex(),IID_PPV_ARGS(&dst)))) return false;
        const auto a=src->GetDesc(), b=dst->GetDesc();
        auto rgba=[](DXGI_FORMAT f) {return f==DXGI_FORMAT_R8G8B8A8_TYPELESS ||
            f==DXGI_FORMAT_R8G8B8A8_UNORM || f==DXGI_FORMAT_R8G8B8A8_UNORM_SRGB;};
        if ((a.Format!=b.Format && !(rgba(a.Format)&&rgba(b.Format))) || a.Width!=b.Width || a.Height!=b.Height ||
            a.SampleDesc.Count!=1 || b.SampleDesc.Count!=1 || a.MipLevels!=b.MipLevels ||
            a.DepthOrArraySize!=b.DepthOrArraySize) return false;
        if (patch) {
            const auto d=shadow->GetDesc();
            if (d.Width!=a.Width || d.Height!=a.Height || !rgba(d.Format) || d.SampleDesc.Count!=1) return false;
        }
        const auto complete=done.d12->GetCompletedValue();
        if (complete==UINT64_MAX) return false;
        Slot* slot=nullptr;
        for (UINT i=0;i<3;++i) {
            auto& candidate=slots[(frames+i)%3];
            if (candidate.ticket<=complete) {slot=&candidate;break;}
        }
        // Never reset an allocator still being executed. The original direct
        // path remains available if the copy engine has exhausted its ring.
        if (!slot) {++busy;return false;}
        if (FAILED(slot->allocator->Reset()) || FAILED(slot->list->Reset(slot->allocator.Get(),nullptr))) return false;
        slot->list->CopyResource(dst.Get(),src);
        if (patch) {
            D3D12_TEXTURE_COPY_LOCATION to{},from{};
            to.pResource=dst.Get(); from.pResource=shadow;
            to.Type=from.Type=D3D12_TEXTURE_COPY_TYPE_SUBRESOURCE_INDEX;
            for (UINT i=0;i<color.count;++i) {
                const auto& r=color.boxes[i];
                const D3D12_BOX box{r.left,r.top,0,r.right,r.bottom,1};
                slot->list->CopyTextureRegion(&to,r.left,r.top,0,&from,&box);
            }
        }
        if (FAILED(slot->list->Close())) return false;
        const UINT64 id=++serial;
        // Drain only preceding use of this swapchain on its owning queue.
        // No CPU wait and no cyclic dependency on the signal below.
        if (FAILED(game->Signal(before.Get(),id)) || FAILED(copy->Wait(before.Get(),id)) ||
            FAILED(copy->Wait(written,ready))) return false;
        slot->source=src;
        slot->regions=patch ? shadow : nullptr;
        ID3D12CommandList* lists[]={slot->list.Get()};
        copy->ExecuteCommandLists(1,lists);
        slot->ticket=last=id;
        if (FAILED(copy->Signal(done.d12.Get(),id)) || FAILED(game->Wait(done.d12.Get(),id))) {
            stopped=true;
            LOG_ERROR("FrameWeave async copy completion failed");
            return false;
        }
        ++frames;
        if (color.scene) ++reused;
        if (patch) ++rectFrames;
        if (frames==1 || frames%300==0)
            LOG_INFO("FrameWeave async copies={} alias={} rects={} directTags={} GPUwait={} ringBusy={} readerSync={}",
                     frames,reused,rectFrames,tags,waits,busy,readerHandoffs);
        return true;
    }
    void Presented(IDXGISwapChain* sc) {
        if (owner!=sc || !copy || stopped) return;
        bool used=false;
        for (auto& input:inputs) used|=input.pending;
        if (!used) return;
        const auto id=++read.next;
        if (FAILED(game->Signal(read.d12.Get(),id))) {
            stopped=true;
            LOG_ERROR("FrameWeave input completion failed");
            return;
        }
        for (auto& input:inputs) if(input.pending) {input.pending=false;input.ticket=id;}
    }
    void RetireInputs(IDXGISwapChain* sc, IFGFeature_Dx12* fg, bool presented) {
        if (owner!=sc) return;
        auto& s=State::Instance();
        if (!presented || stopped || s.isShuttingDown || s.currentSwapchain!=sc ||
            !fg || s.currentFG!=fg || s.activeFgOutput!=FGOutput::DLSSG ||
            s.activeFgInput!=FGInput::Upscaler || Config::Instance()->IsFGEnabled() ||
            fg->IsActive() || fg->GetCommandQueue()!=game.Get()) {
            retirement.Cancel();
            return;
        }
        unsigned held=0;
        for (const auto& slot:inputs) {
            if (slot.pending) { retirement.Cancel(); return; }
            if (slot.depth) ++held;
            if (slot.mv) ++held;
        }
        if (!held || !retirement.Ready(GetTickCount64(),last,done.d12.Get(),
                                      read.next,read.d12.Get(),upload.next,upload.d12.Get())) return;
        // This is the FG-only cache. The feature's SR/NR cache, color slots,
        // presentation queues and shared sync objects must survive a pause.
        for (auto& slot:inputs) slot=Input{};
        Dx11WithDx12::ResetUpscalerResourceCache(DedicatedInputs(),false);
        retirement.Cancel();
        LOG_INFO("FrameWeave retired paused FG inputs, {} shared references",held);
    }
};
static Bridge bridge;
static bool Active(ID3D12CommandQueue* q) {
    auto& b=bridge;
    return b.owner && b.owner==State::Instance().currentSwapchain && b.copy && !b.stopped && b.game.Get()==q;
}
bool BeforeWrite(UINT index) {
    auto& b=bridge;
    b.retirement.Cancel();
    auto& input=b.inputs[index%DX11_WITH_DX12_INPUT_FRAMES];
    if (input.pending) return false;
    if (!input.ticket) return true;
    auto* ctx=Dx11WithDx12::GetD3D11DeviceContext();
    const auto completed=b.read.d11->GetCompletedValue();
    if (!ctx || completed==UINT64_MAX) return false;
    if (completed<input.ticket) {
        if (FAILED(ctx->Wait(b.read.d11.Get(),input.ticket))) return false;
        ++b.waits;
    }
    input.ticket=0;
    return true;
}
static bool Forward(ID3D12CommandQueue* q) {
    auto& b=bridge;
    if (!Active(q)) return false;
    auto* ctx=Dx11WithDx12::GetD3D11DeviceContext();
    const auto value=++b.upload.next;
    return ctx && SUCCEEDED(ctx->Signal(b.upload.d11.Get(),value)) && SUCCEEDED(q->Wait(b.upload.d12.Get(),value));
}
bool CanDeferInputSync() {
    if (!bridge.readerSync) return false;
    auto& s=State::Instance();
    if (!s.currentFG || s.activeFgOutput!=FGOutput::DLSSG || s.activeFgInput!=FGInput::Upscaler ||
        s.currentFG->IsPaused() || !s.currentFG->IsActive() ||
        Config::Instance()->FGEnableDepthScale.value_or_default()) return false;
    auto* q=s.currentFG->GetCommandQueue();
    return Active(q) && q!=Dx11WithDx12::GetD3D12CommandQueue();
}
bool Tag(const Cache& cache, ID3D12CommandQueue* q, bool deferred) {
    auto& b=bridge;
    const auto& mv=cache.CurrentMv();
    const auto& depth=cache.CurrentDepth();
    if (!Active(q) || !mv.OwnsSharedTexture || !depth.OwnsSharedTexture ||
        !mv.Dx12Resource || !depth.Dx12Resource) return false;
    // With deferred preparation no queue has waited yet. Always fence the
    // actual consumer, even when the queue changed during EvaluateState.
    if ((deferred || q!=Dx11WithDx12::GetD3D12CommandQueue()) && !Forward(q)) return false;
    auto& input=b.inputs[cache.FrameIndex%DX11_WITH_DX12_INPUT_FRAMES];
    input.mv=mv.Dx12Resource;
    input.depth=depth.Dx12Resource;
    input.pending=true;
    if (deferred) ++b.readerHandoffs;
    ++b.tags;
    return true;
}
static bool Drain(ID3D12Fence* fence, UINT64 id) {
    if (!fence || !id) return true;
    auto v=fence->GetCompletedValue();
    if (v==UINT64_MAX) return false;
    if (v>=id) return true;
    HANDLE event=CreateEvent(nullptr,FALSE,FALSE,nullptr);
    if (!event) return false;
    bool ok=SUCCEEDED(fence->SetEventOnCompletion(id,event)) && WaitForSingleObject(event,5000)==WAIT_OBJECT_0;
    CloseHandle(event);
    return ok;
}
static bool Idle(IDXGISwapChain* sc) {
    auto& b=bridge;
    return b.owner!=sc || (Drain(b.done.d12.Get(),b.last) && Drain(b.read.d12.Get(),b.read.next));
}
static void Release(IDXGISwapChain* sc) {
    if (bridge.owner!=sc) return;
    bridge=Bridge{};
}
}
