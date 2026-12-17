// Included by native.cpp. Unity owns the device, queue and frame fence.
// Only the render callback records work. No independent queue or CPU waits per frame.
using Resource12=ID3D12Resource;
using List12=ID3D12GraphicsCommandList;
static U(*init12)(UINT64,const wchar_t*,ID3D12Device*,U,const void*);
static U(*create12)(List12*,U,const Param*,Handle**);
static U(*evaluate12)(List12*,const Handle*,Param*,void*);
static U(*shutdown12)(ID3D12Device*);
static volatile LONG submitted12,completed12;
static bool quitting;
static ID3D12Fence* fence12;
static ID3D12PipelineState* pipeline12;
static ID3D12RootSignature* root12;
struct Batch12 {
    ID3D12CommandAllocator* allocator;
    List12* list;
    ID3D12DescriptorHeap* heap;
    UINT64 until;
    UnityGraphicsD3D12ResourceState states[5];
    int count;
    void track(Resource12* tex,D3D12_RESOURCE_STATES state){
        tex->AddRef();
        states[count++]={tex,state,state};
    }
    void retire(){
        for(int i=0;i<count;i++)drop(states[i].resource);
        count=0;
        if(until)InterlockedIncrement(&completed12);
        until=0;
    }
};
static Batch12 batches[16];
static bool collect12(){
    if(!fence12)return true;
    UINT64 done=fence12->GetCompletedValue();
    if(done==~UINT64(0)){error=DXGI_ERROR_DEVICE_REMOVED;return false;}
    bool idle=true;
    for(auto& b:batches)if(b.until){
        if(done>=b.until)b.retire();
        else idle=false;
    }
    return idle;
}
static void clear12(){
    // Never stall Unity waiting for the end of the frame currently being recorded.
    // If still busy, the shutdown device callback will retry after Unity flushes.
    if(!collect12()&&error!=DXGI_ERROR_DEVICE_REMOVED)return;
    clear();
    if(initialized&&!quitting)shutdown12(dev12);
    initialized=false;
    for(auto& b:batches){
        b.retire();drop(b.list);drop(b.allocator);drop(b.heap);
    }
    drop(pipeline12);drop(root12);drop(fence12);
}
static bool ok12(HRESULT hr){
    if(SUCCEEDED(hr))return true;
    error=hr;return false;
}
static bool begin12(Batch12& b){
    if(b.until)return false;
    if(!b.allocator&&!ok12(dev12->CreateCommandAllocator(D3D12_COMMAND_LIST_TYPE_DIRECT,IID_PPV_ARGS(&b.allocator))))return false;
    if(!b.list)return ok12(dev12->CreateCommandList(0,D3D12_COMMAND_LIST_TYPE_DIRECT,b.allocator,nullptr,IID_PPV_ARGS(&b.list)));
    return ok12(b.allocator->Reset())&&ok12(b.list->Reset(b.allocator,nullptr));
}
static constexpr auto read12=D3D12_RESOURCE_STATE_NON_PIXEL_SHADER_RESOURCE;
static constexpr auto write12=D3D12_RESOURCE_STATE_UNORDERED_ACCESS;
static void barrier12(List12* list,Resource12* tex,D3D12_RESOURCE_STATES before,D3D12_RESOURCE_STATES after){
    D3D12_RESOURCE_BARRIER barrier={};
    barrier.Type=D3D12_RESOURCE_BARRIER_TYPE_TRANSITION;
    barrier.Transition={tex,D3D12_RESOURCE_BARRIER_ALL_SUBRESOURCES,before,after};
    list->ResourceBarrier(1,&barrier);
}
#include "Sharp12.h"
static bool run12(Frame f,int slot){
    if(!unityD3d12v5||!dev12||!queue12)return false;
    if(!fence12){
        fence12=unityD3d12v5->GetFrameFence();
        if(!fence12){error=E_POINTER;return false;}
        fence12->AddRef();
    }
    bool idle=collect12();
    if(error==DXGI_ERROR_DEVICE_REMOVED)return false;
    if(active.color!=f.color||active.result!=f.result||active.q!=f.q||active.model!=f.model||active.autoExp!=f.autoExp){
        if(!idle)return false;
        clear();active=f;error=sharpError=0;f.reset=1;
    }
    if(error)return false;
    auto& b=batches[slot];
    bool sr=f.q>=0;
    bool sharp=f.amount>0&&!sharpError&&prepareSharp12(b);
    if(!sr&&!sharp)return false;
    if(sr&&!initialized){
        if(!check(init12(101950511,dir,dev12,NVSDK_NGX_Version_API,nullptr)))return false;
        initialized=true;
    }
    if(sr&&!params&&(!check(alloc(&params))||!params))return false;
    if(!begin12(b))return false;
    auto list=b.list;
    Resource12 *color=(Resource12*)f.color,*mv=(Resource12*)f.motion,*z=(Resource12*)f.depth,
               *up=(Resource12*)f.result,*out=(Resource12*)f.finalTex;
    b.track(color,read12);
    bool good=true;
    if(sr){
        b.track(mv,read12);b.track(z,read12);b.track(up,write12);
        if(!handle){
            creation(f);
            params->Set("CreationNodeMask",1u);params->Set("VisibilityNodeMask",1u);
            good=check(create12(list,1,params,&handle))&&handle;
            if(!good&&!error)error=E_FAIL;
        }
        if(good){
            params->Set("Color",color);params->Set("MotionVectors",mv);
            params->Set("Depth",z);params->Set("Output",up);
            evaluation(f);
            good=check(evaluate12(list,handle,params,nullptr));
        }
        barrier12(list,up,write12,read12);
        b.states[3].current=read12;
    }
    if(good&&sharp){
        b.track(out,write12);
        sharpen12(b,f,sr?up:color,out);
        barrier12(list,out,write12,read12);
        b.states[b.count-1].current=read12;
    }
    if(!ok12(list->Close())){b.retire();drop(b.list);return false;}
    b.until=unityD3d12v5->ExecuteCommandList(list,b.count,b.states);
    if(!b.until){error=E_FAIL;return false;}
    InterlockedIncrement(&submitted12);
    if(good&&sr)InterlockedIncrement(&srFrames);
    if(good&&sharp)InterlockedIncrement(&sharpFrames);
    return good;
}
