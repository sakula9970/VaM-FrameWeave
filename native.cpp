#include <stddef.h>
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <d3d11_1.h>
#include <d3d12.h>

#include <d3dcompiler.h>
#include "IUnityGraphics.h"
#include "UnityGraphicsD3D12.h"
// NGX parameter table on Win64. MSVC orders the overloaded Set methods
// in reverse declaration order. Give the slots distinct names for MinGW.
struct Param {
    virtual void pointer(const char*,void*)=0;
    virtual void texture12(const char*,void*)=0;
    virtual void texture(const char*,ID3D11Resource*)=0;
    virtual void integer(const char*,int)=0;
    virtual void positive(const char*,unsigned)=0;
    virtual void real64(const char*,double)=0;
    virtual void real(const char*,float)=0;
    virtual void wide(const char*,unsigned long long)=0;
    void Set(const char*k,int x){integer(k,x);}
    void Set(const char*k,unsigned x){positive(k,x);}
    void Set(const char*k,float x){real(k,x);}
    void Set(const char*k,ID3D11Resource* x){texture(k,x);}
    void Set(const char*k,ID3D12Resource* x){texture12(k,x);}
};
struct Handle;
const unsigned NVSDK_NGX_Version_API=0x15;
#define API extern "C" __declspec(dllexport)
using U=unsigned;
using Tex=ID3D11Texture2D;
template<class T>void drop(T*& x){if(x){x->Release();x=nullptr;}}
static ID3D11Device* dev;
static ID3D11DeviceContext* ctx;
#include "GpuTiming.h"
static ID3D11ComputeShader* sharpen;
static ID3D11Buffer* constants;
static HMODULE shaderCompilerModule;
static decltype(&D3DCompile) compileShader;
static ID3D11ShaderResourceView* input;
static ID3D11UnorderedAccessView* output;
static volatile LONG srFrames,sharpFrames,error,skips,sharpError,presents,fgStatus=-1;
// Streamline 2.14.16, sl_struct.h / sl_dlss_g.h. Query only on the render
// thread with the v1 state prefix. The read resets Streamline's counter.
struct SlBase {void* next; GUID type; size_t version;};
struct View {SlBase base; U value;};
struct State {SlBase base; UINT64 bytes; U status,minimum,presented; char reserved[80];};
static_assert(offsetof(State,presented)==48,"DLSSGState layout");
static volatile LONG fgReads,fgMultiple,fgPeak;
static void measure(){
    if(srFrames<60 || srFrames%30)return;
    auto sl=GetModuleHandleW(L"sl.interposer.dll");
    if(!sl)return;
    using Resolve=int(*)(U,const char*,void**);
    using Read=int(*)(const View*,State*,const void*);
    auto resolve=(Resolve)GetProcAddress(sl,"slGetFeatureFunction");
    void* fn=nullptr;
    if(!resolve || resolve(1000,"slDLSSGGetState",&fn)!=0 || !fn)return;
    View viewport={{nullptr,{0x171b6435,0x9b3c,0x4fc8,{0x99,0x94,0xfb,0xe5,0x25,0x69,0xaa,0xa4}},1},0};
    State state={{nullptr,{0xcc8ac8e1,0xa179,0x44f5,{0x97,0xfa,0xe7,0x41,0x12,0xf9,0xbc,0x61}},1}};
    if(((Read)fn)(&viewport,&state,nullptr)==0){
        fgStatus=state.status;
        presents=(LONG)state.presented;
        ++fgReads;
        if(!state.status&&presents>1)++fgMultiple;
        if(!state.status&&presents>fgPeak)fgPeak=presents;
    }
}
static wchar_t dir[MAX_PATH];
static Param *params;
static Handle *handle;
static U(*init)(unsigned long long,const wchar_t*,ID3D11Device*,U,const Param*);
static U(*alloc)(Param**);
static U(*destroy)(Param*);
static U(*create)(ID3D11DeviceContext*,U,const Param*,Handle**);
static U(*evaluate)(ID3D11DeviceContext*,const Handle*,Param*,void*);
static U(*release)(Handle*);
static U(*shutdown1)(ID3D11Device*);
static bool initialized;
static IUnityGraphics* unityGraphics;

static IUnityGraphicsD3D12v5* unityD3d12v5;
static IUnityInterfaces* unityInterfaces;
static volatile LONG pluginLoadCalled,deviceInitCalled;
static volatile LONG d3d12InterfaceVersions;
static ID3D12Device* dev12;
static ID3D12CommandQueue* queue12;
static bool renderer12;
#include "Frame.h"
static volatile LONG deviceFault,recoverySerial;
API int fw_device_status_v1(){return deviceFault;}
static bool healthy(){
    if(!deviceFault && dev)deviceFault=dev->GetDeviceRemovedReason();
    if(!deviceFault)return true;
    error=deviceFault;
    return false;
}
// Camera RenderTextures are owned by Unity. Validate the actual DX11 resources
// before bypassing the persistent, format-converted input textures.
static bool cameraTexture(IUnknown* ptr,U w,U h,bool depth){
    Tex* texture=nullptr;
    if(!ptr||FAILED(ptr->QueryInterface(__uuidof(Tex),(void**)&texture)))return false;
    D3D11_TEXTURE2D_DESC d={};
    texture->GetDesc(&d);
    bool sameInterface=ptr==static_cast<IUnknown*>(texture);
    texture->Release();
    if(!sameInterface||d.Width!=w||d.Height!=h||d.SampleDesc.Count!=1||
       d.MipLevels!=1||d.ArraySize!=1||d.MiscFlags||!(d.BindFlags&D3D11_BIND_SHADER_RESOURCE))return false;
    // DepthTransfer_Dx11 writes packed depth directly into the shared R32_FLOAT surface.
    return depth?(d.Format==DXGI_FORMAT_R32G8X24_TYPELESS||d.Format==DXGI_FORMAT_R24G8_TYPELESS):
                 (d.Format==DXGI_FORMAT_R16G16_TYPELESS||d.Format==DXGI_FORMAT_R16G16_FLOAT);
}
API int fw_camera_inputs_v1(IUnknown* motion,IUnknown* depth,U w,U h){
    return !renderer12&&cameraTexture(motion,w,h,false)&&cameraTexture(depth,w,h,true);
}
static Frame frames[16], active;
static SRWLOCK lock=SRWLOCK_INIT;
// Contrast-adaptive five-tap sharpen with RCAS's min/max lobe bounds.
// Apply in a locally normalised signal to retain highlights above 1.0.
static const char* cs=R"(
Texture2D<float4> src:register(t0);
RWTexture2D<float4> dst:register(u0);
cbuffer Params:register(b0){float gain;uint W;uint H;float pad;}
float3 tap(int2 p){return max(0,src.Load(int3(clamp(p,0,int2(W-1,H-1)),0)).rgb);}
[numthreads(8,8,1)]
void main(uint3 id:SV_DispatchThreadID){
    if(id.x>=W||id.y>=H)return;
    int2 p=id.xy;float4 raw=src.Load(int3(p,0));
    float3 e=max(0,raw.rgb),b=tap(p+int2(0,-1)),d=tap(p+int2(-1,0)),f=tap(p+int2(1,0)),h=tap(p+int2(0,1));
    float3 lo=min(min(b,d),min(f,h)),hi=max(max(b,d),max(f,h));
    float3 white=max(1.0,max(hi,e));
    float3 a=min(lo,e)/max(4*hi,0.00001);
    float3 z=(white-max(hi,e))/max(4*(white-lo),0.00001);
    float3 bounds=max(-a,-z);
    float lobe=clamp(max(bounds.x,max(bounds.y,bounds.z)),-0.1875,0)*gain;
    float3 result=(lobe*(b+d+f+h)+e)/(1+4*lobe);
    dst[p]=float4(max(0,result),raw.a);
})";
static bool shaderCode(ID3DBlob*& code){
    if(!compileShader){
        if(!shaderCompilerModule)shaderCompilerModule=LoadLibraryW(L"d3dcompiler_47.dll");
        if(shaderCompilerModule)compileShader=(decltype(&D3DCompile))GetProcAddress(shaderCompilerModule,"D3DCompile");
        if(!compileShader){sharpError=HRESULT_FROM_WIN32(GetLastError());return false;}
    }
    ID3DBlob *msg=nullptr;
    HRESULT hr=compileShader(cs,strlen(cs),"FrameWeave RCAS",nullptr,nullptr,"main","cs_5_0",D3DCOMPILE_OPTIMIZATION_LEVEL3,0,&code,&msg);
    if(msg){OutputDebugStringA((char*)msg->GetBufferPointer());drop(msg);}
    if(FAILED(hr)){sharpError=hr;return false;}
    return true;
}
static bool compile(){
    if(sharpen&&constants)return true;
    ID3DBlob *code=nullptr;
    if(!shaderCode(code))return false;
    HRESULT hr=dev->CreateComputeShader(code->GetBufferPointer(),code->GetBufferSize(),nullptr,&sharpen);
    drop(code);
    if(FAILED(hr)){sharpError=hr;return false;}
    D3D11_BUFFER_DESC desc={};desc.ByteWidth=16;desc.BindFlags=D3D11_BIND_CONSTANT_BUFFER;
    hr=dev->CreateBuffer(&desc,nullptr,&constants);
    if(FAILED(hr)){drop(sharpen);sharpError=hr;return false;}
    return true;
}
static bool rcas(Frame& f,Tex* src){
    if(!compile())return false;
    if(!input||!output){
        drop(input);drop(output);
        D3D11_SHADER_RESOURCE_VIEW_DESC v={};v.Format=DXGI_FORMAT_R16G16B16A16_FLOAT;
        v.ViewDimension=D3D11_SRV_DIMENSION_TEXTURE2D;v.Texture2D.MipLevels=1;
        D3D11_UNORDERED_ACCESS_VIEW_DESC u={};u.Format=v.Format;u.ViewDimension=D3D11_UAV_DIMENSION_TEXTURE2D;
        HRESULT hr=dev->CreateShaderResourceView(src,&v,&input);
        if(SUCCEEDED(hr))hr=dev->CreateUnorderedAccessView(f.finalTex,&u,&output);
        if(FAILED(hr)){sharpError=hr;return false;}
    }
    struct {float gain;int w,h,pad;} data={f.amount,f.ow,f.oh,0};
    ID3D11ComputeShader* old=nullptr;ID3D11ShaderResourceView* srv=nullptr;
    ID3D11UnorderedAccessView* uav=nullptr;ID3D11Buffer* buf=nullptr;
    ctx->CSGetShader(&old,nullptr,nullptr);ctx->CSGetShaderResources(0,1,&srv);
    ctx->CSGetUnorderedAccessViews(0,1,&uav);ctx->CSGetConstantBuffers(0,1,&buf);
    ctx->UpdateSubresource(constants,0,nullptr,&data,0,0);
    ctx->CSSetShader(sharpen,nullptr,0);ctx->CSSetConstantBuffers(0,1,&constants);
    ctx->CSSetUnorderedAccessViews(0,1,&output,nullptr);ctx->CSSetShaderResources(0,1,&input);
    ctx->Dispatch((f.ow+7)/8,(f.oh+7)/8,1);
    ctx->CSSetShaderResources(0,1,&srv);ctx->CSSetUnorderedAccessViews(0,1,&uav,nullptr);
    ctx->CSSetConstantBuffers(0,1,&buf);ctx->CSSetShader(old,nullptr,0);
    drop(buf);drop(srv);drop(uav);drop(old);
    InterlockedIncrement(&sharpFrames);return true;
}
// NR takes explicit floating-point textures. Unity creates typeless resources.
static Tex *typed[4];
static bool prepare(Tex *src,int i,DXGI_FORMAT format){
    if(typed[i])return true;
    D3D11_TEXTURE2D_DESC desc={};src->GetDesc(&desc);
    desc.Format=format;desc.MiscFlags=0;desc.CPUAccessFlags=0;
    desc.BindFlags=D3D11_BIND_SHADER_RESOURCE|D3D11_BIND_RENDER_TARGET|D3D11_BIND_UNORDERED_ACCESS;
    HRESULT hr=dev->CreateTexture2D(&desc,nullptr,&typed[i]);
    if(FAILED(hr)){error=hr;return false;}
    return true;
}
static void clear(){
    drop(input);drop(output);
    if(handle){release(handle);handle=nullptr;}
    if(params){destroy(params);params=nullptr;} for(auto& t:typed)drop(t);
    active={};
}
static bool check(U r){if(r==1)return true;error=r;return false;}
static void creation(const Frame& f){
        params->Set("Width",(U)f.w);params->Set("Height",(U)f.h);
        params->Set("OutWidth",(U)f.ow);params->Set("OutHeight",(U)f.oh);
        params->Set("PerfQualityValue",f.q==4?2:f.q);
        params->Set("DLSS.Feature.Create.Flags",1|2|8|(f.autoExp?64:0));
        const char *hints[]={"DLSS.Hint.Render.Preset.Performance","DLSS.Hint.Render.Preset.Balanced","DLSS.Hint.Render.Preset.Quality","DLSS.Hint.Render.Preset.UltraPerformance","DLSS.Hint.Render.Preset.UltraQuality","DLSS.Hint.Render.Preset.DLAA"};
        for(int k=0;k<6;k++)params->Set(hints[k],(U)(f.model?f.model:k==0?13:k==3?12:11));
}
static void evaluation(const Frame& f){
    params->Set("Reset",f.reset);params->Set("MV.Scale.X",-(float)f.w);params->Set("MV.Scale.Y",(float)f.h);
    params->Set("Jitter.Offset.X",f.jx);params->Set("Jitter.Offset.Y",f.jy);
    params->Set("DLSS.Render.Subrect.Dimensions.Width",(U)f.w);params->Set("DLSS.Render.Subrect.Dimensions.Height",(U)f.h);
    params->Set("DLSS.Pre.Exposure",1.f);params->Set("DLSS.Exposure.Scale",1.f);
    params->Set("FrameTimeDeltaInMsec",f.dt);
}
static bool run(Frame f){
    if(!initialized){
        if(!check(init(101950511,dir,dev,NVSDK_NGX_Version_API,nullptr)))return false;
        initialized=true;
    }
    if(!handle){
        if(!params && !check(alloc(&params)))return false;
        creation(f);
        if(!check(create(ctx,1,params,&handle)))return false;
        if(!handle){error=LONG(0xBAD00000u);return false;}
    }
    Tex* destination=f.result;
    if(f.nr){
        if(!prepare(f.color,0,DXGI_FORMAT_R16G16B16A16_FLOAT) ||
           !prepare(f.motion,1,DXGI_FORMAT_R16G16_FLOAT) ||
           !prepare(f.depth,2,DXGI_FORMAT_R32_FLOAT) ||
           !prepare(f.result,3,DXGI_FORMAT_R16G16B16A16_FLOAT))return false;
        ctx->CopyResource(typed[0],f.color);ctx->CopyResource(typed[1],f.motion);ctx->CopyResource(typed[2],f.depth);
        f.color=typed[0];f.motion=typed[1];f.depth=typed[2];f.result=typed[3];
    }
    params->Set("Color",(ID3D11Resource*)f.color);params->Set("Output",(ID3D11Resource*)f.result);
    params->Set("Depth",(ID3D11Resource*)f.depth);params->Set("MotionVectors",(ID3D11Resource*)f.motion);
    evaluation(f);
    if(!check(evaluate(ctx,handle,params,nullptr)))return false;
    if(f.nr)ctx->CopyResource(destination,f.result);
    InterlockedIncrement(&srFrames);return true;
}
#include "Backend12.h"
static void __stdcall deviceEvent(UnityGfxDeviceEventType eventType){
    if(eventType==kUnityGfxDeviceEventShutdown){GpuTime::release();if(renderer12)clear12();dev12=nullptr;queue12=nullptr;return;}
    if(eventType==kUnityGfxDeviceEventInitialize)InterlockedIncrement(&deviceInitCalled);
    if(unityGraphics){renderer12=unityGraphics->GetRenderer()==kUnityGfxRendererD3D12;
        if(renderer12&&unityInterfaces){
            LONG versions=0;
            if(unityInterfaces->Get<IUnityGraphicsD3D12v7>())versions|=1<<6;
            if(unityInterfaces->Get<IUnityGraphicsD3D12v6>())versions|=1<<5;
            if(unityInterfaces->Get<IUnityGraphicsD3D12v5>())versions|=1<<4;
            if(unityInterfaces->Get<IUnityGraphicsD3D12v4>())versions|=1<<3;
            if(unityInterfaces->Get<IUnityGraphicsD3D12v3>())versions|=1<<2;
            if(unityInterfaces->Get<IUnityGraphicsD3D12v2>())versions|=1<<1;
            if(unityInterfaces->Get<IUnityGraphicsD3D12>())versions|=1;
            d3d12InterfaceVersions=versions;
            unityD3d12v5=unityInterfaces->Get<IUnityGraphicsD3D12v5>();
            if(unityD3d12v5){dev12=unityD3d12v5->GetDevice();queue12=unityD3d12v5->GetCommandQueue();}
        }
        else{unityD3d12v5=nullptr;dev12=nullptr;queue12=nullptr;}}
}
extern "C" UNITY_INTERFACE_EXPORT void UNITY_INTERFACE_API UnityPluginLoad(IUnityInterfaces* interfaces){
    InterlockedIncrement(&pluginLoadCalled);
    if(!interfaces)return;unityInterfaces=interfaces;unityGraphics=interfaces->Get<IUnityGraphics>();
    if(unityGraphics){unityGraphics->RegisterDeviceEventCallback(deviceEvent);deviceEvent(kUnityGfxDeviceEventInitialize);}
}
extern "C" UNITY_INTERFACE_EXPORT void UNITY_INTERFACE_API UnityPluginUnload(){
    if(unityGraphics)unityGraphics->UnregisterDeviceEventCallback(deviceEvent);
    if(renderer12)clear12();unityD3d12v5=nullptr;dev12=nullptr;queue12=nullptr;unityGraphics=nullptr;unityInterfaces=nullptr;
}
// DX11 post-SR NR runs on the Unity render thread between two events.
// Keep the submitted references and slot until the matching finish event.
static void releaseFrame(Frame& f){
    drop(f.color);drop(f.motion);drop(f.depth);drop(f.result);drop(f.finalTex);
}
API void __stdcall fw_finish_nr_v1(int slot){
    if(slot<0||slot>=16||renderer12)return;
    AcquireSRWLockExclusive(&lock);
    Frame f=frames[slot];frames[slot]={};
    ReleaseSRWLockExclusive(&lock);
    if(!f.color)return;
    // Include the model in image processing, never charge it to RCAS.
    GpuTime::step(3);
    if(!error&&!deviceFault&&f.amount>0&&!sharpError)rcas(f,f.result);
    GpuTime::step(4);
    releaseFrame(f);
}
static void __stdcall process(int slot){
    if(slot==21 && !renderer12){
        if(healthy()){
            GpuTime::invalidate();clear();error=sharpError=0;
        }
        InterlockedIncrement(&recoverySerial);
        return;
    }
    if(slot==16){
        // OnApplicationQuit only. Release our feature and resources, leave
        // global NGX teardown to the proxy on process exit.
        quitting=true;
        if(renderer12){clear12();return;}
        GpuTime::release();if(!deviceFault)clear();drop(sharpen);drop(constants);

        initialized=false;drop(ctx);drop(dev);return;
    }
    if(slot==17){GpuTime::begin();return;}
    if(slot==18){GpuTime::step(1);return;}
    if(slot==19){GpuTime::step(5);return;}
    if(slot==20){GpuTime::abort();GpuTime::invalidate();return;}
    const bool deferred=!renderer12&&slot>=32&&slot<48;
    if(deferred)slot-=32;
    if(slot<0||slot>=16)return;
    AcquireSRWLockExclusive(&lock);
    Frame f=frames[slot];if(!deferred)frames[slot]={};
    ReleaseSRWLockExclusive(&lock);
    if(!f.color)return;
    if(!renderer12&&!dev){f.color->GetDevice(&dev);dev->GetImmediateContext(&ctx);}
    if(!renderer12 && (active.color!=f.color||active.result!=f.result||active.finalTex!=f.finalTex||active.q!=f.q||active.model!=f.model||active.autoExp!=f.autoExp)){
        if(healthy()){
            GpuTime::invalidate();clear();active=f;error=sharpError=0;f.reset=1;
        }
    }
    GpuTime::step(2);
    bool good=renderer12?run12(f,slot):(!error&&(f.q<0||run(f)));
    if(!renderer12&&!good&&!deviceFault)healthy();
    if(!good)InterlockedIncrement(&skips);
    if(deferred){
        if(good&&f.dlssg)measure();
        if(!good){
            AcquireSRWLockExclusive(&lock);
            frames[slot].amount=0;
            ReleaseSRWLockExclusive(&lock);
        }
        return;
    }
    GpuTime::step(3);
    if(good && f.amount>0 && !sharpError&&!renderer12)rcas(f,f.q<0?f.color:f.result);
    GpuTime::step(4);
    if(good && f.dlssg && f.q>=0)measure();
    releaseFrame(f);
}
API void* fw_open(const wchar_t* path){
    if(!path||wcslen(path)>=MAX_PATH)return nullptr;
    wcscpy(dir,path);
    HMODULE lib=GetModuleHandleW(L"winmm.dll");
    if(!lib)return nullptr;
    if(renderer12){
        if(!unityD3d12v5||!dev12||!queue12||!unityD3d12v5->ExecuteCommandList||!unityD3d12v5->GetFrameFence)return nullptr;
#define FN12(ptr,fn) ptr=(decltype(ptr))GetProcAddress(lib,"NVSDK_NGX_D3D12_" #fn);if(!ptr)return nullptr
        FN12(init12,Init_Ext);FN12(alloc,AllocateParameters);FN12(destroy,DestroyParameters);
        FN12(create12,CreateFeature);FN12(evaluate12,EvaluateFeature);FN12(release,ReleaseFeature);FN12(shutdown12,Shutdown1);
#undef FN12
        return (void*)&process;
    }
#define FN(ptr,fn) ptr=(decltype(ptr))GetProcAddress(lib,"NVSDK_NGX_D3D11_" #fn);if(!ptr)return nullptr
    FN(init,Init_Ext);FN(alloc,AllocateParameters);FN(destroy,DestroyParameters);
    FN(create,CreateFeature);FN(evaluate,EvaluateFeature);FN(release,ReleaseFeature);FN(shutdown1,Shutdown1);
    return (void*)&process;
}
API int fw_submit(int slot,Frame* source){
    if(slot<0||slot>=16||!source||!source->color||!source->result||
       ((renderer12||source->q>=0)&&(!source->motion||!source->depth))||
       ((renderer12||source->amount>0)&&!source->finalTex))return 0;
    AcquireSRWLockExclusive(&lock);
    if(frames[slot].color){ReleaseSRWLockExclusive(&lock);return 0;}
    Frame &f=frames[slot];f=*source;
    f.color->AddRef();f.result->AddRef();
    if(f.motion)f.motion->AddRef();
    if(f.depth)f.depth->AddRef();
    if(f.finalTex)f.finalTex->AddRef();
    ReleaseSRWLockExclusive(&lock);return 1;
}
API int fw_count(int key){return key==0?srFrames:key==1?sharpFrames:key==2?skips:key==4?sharpError:key==5?presents:key==6?fgStatus:key==7?submitted12:key==8?completed12:key==9?fgReads:key==10?fgMultiple:key==11?fgPeak:key==12?recoverySerial:error;}
API int fw_is_d3d12(){return renderer12&&unityD3d12v5&&dev12&&queue12?1:0;}
API int fw_status(){return (pluginLoadCalled?1:0)|(deviceInitCalled?2:0)|(unityGraphics?4:0)|(renderer12?8:0)|(unityD3d12v5?16:0)|(dev12?32:0)|(queue12?64:0);}
API int fw_d3d12_versions(){return d3d12InterfaceVersions;}
API int fw_d3d12_device_queue(){return (dev12?1:0)|(queue12?2:0);}
