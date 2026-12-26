// SPDX-License-Identifier: GPL-3.0-only
// Standalone DX11 check. Run from Setup's private directory, without Unity.
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <d3d11.h>
#include <cstdio>
#include <cstring>
#include <vector>
#include "../Frame.h"

static ID3D11Device *device;
static ID3D11DeviceContext *ctx;
static int fail(const char* step,HRESULT hr){
    printf("FAIL %s 0x%08lX\n",step,(unsigned long)hr);
    return 1;
}
static bool tensor(ID3D11Texture2D** out,UINT w,UINT h,DXGI_FORMAT fmt,bool color=false){
    D3D11_TEXTURE2D_DESC desc={};
    desc.Width=w; desc.Height=h; desc.MipLevels=desc.ArraySize=desc.SampleDesc.Count=1;
    desc.Format=fmt;
    desc.BindFlags=D3D11_BIND_SHADER_RESOURCE|D3D11_BIND_RENDER_TARGET|D3D11_BIND_UNORDERED_ACCESS;
    const UINT stride=fmt==DXGI_FORMAT_R16G16B16A16_FLOAT?4:2;
    std::vector<unsigned short> data(w*h*stride);
    for(UINT i=0;i<w*h;++i){
        auto p=&data[i*stride];
        if(color){
            // FP16 red on the left and green on the right. A clear, stale or
            // incorrectly cropped output must not count as a successful test.
            p[i%w<w/2?0:1]=0x3c00;p[3]=0x3c00;
        }else if(fmt==DXGI_FORMAT_R32_FLOAT)p[1]=0x3f00;
    }
    D3D11_SUBRESOURCE_DATA init={data.data(),w*stride*2,0};
    return SUCCEEDED(device->CreateTexture2D(&desc,&init,out));
}
static bool pixels(ID3D11Texture2D* out){
    D3D11_TEXTURE2D_DESC d={};out->GetDesc(&d);
    d.Usage=D3D11_USAGE_STAGING;d.BindFlags=0;d.CPUAccessFlags=D3D11_CPU_ACCESS_READ;
    ID3D11Texture2D* tmp=nullptr;
    if(FAILED(device->CreateTexture2D(&d,nullptr,&tmp)))return false;
    ctx->CopyResource(tmp,out);
    D3D11_MAPPED_SUBRESOURCE map={};
    bool ok=SUCCEEDED(ctx->Map(tmp,0,D3D11_MAP_READ,0,&map));
    if(ok){
        auto row=(unsigned short*)((BYTE*)map.pData+d.Height/2*map.RowPitch);
        auto l=row+d.Width, r=row+3*d.Width;
        ok=l[0]>0x3000&&l[0]<0x7c00&&l[0]>(l[1]&32767)&&
           r[1]>0x3000&&r[1]<0x7c00&&r[1]>(r[0]&32767);
        ctx->Unmap(tmp,0);
    }
    tmp->Release();
    return ok;
}
int main(int argc,char** argv){
    SetErrorMode(SEM_FAILCRITICALERRORS|SEM_NOGPFAULTERRORBOX);
    setvbuf(stdout,nullptr,_IONBF,0);
    bool nr=argc==2&&!strcmp(argv[1],"nr");
    wchar_t path[MAX_PATH]={};
    auto size=GetCurrentDirectoryW(MAX_PATH,path);
    if(!size||size>=MAX_PATH)return fail("path",E_INVALIDARG);
    bool basic=argc==2&&!strcmp(argv[1],"device");
    HMODULE backend=basic?nullptr:LoadLibraryW(L".\\winmm.dll"),bridge=basic?nullptr:LoadLibraryW(L".\\WeaveDX.dll");
    if(!basic&&(!backend||!bridge||backend!=GetModuleHandleW(L"winmm.dll")))return fail("backend",GetLastError());
    using Event=void(__stdcall*)(int);
    auto find=[](HMODULE m,const char* name)->FARPROC{return m?GetProcAddress(m,name):nullptr;};
    auto open=(Event(*)(const wchar_t*))find(bridge,"fw_open");
    auto submit=(int(*)(int,Frame*))find(bridge,"fw_submit");
    auto count=(int(*)(int))find(bridge,"fw_count");
    auto status=(int(*)(int))find(backend,"FrameWeaveNrStatusV1");
    auto dims=(int(*)(int))find(backend,"FrameWeaveNrSizeV1");
    auto render=open?open(path):nullptr;
    if(!basic&&(!render||!submit||!count||!status||!dims))return fail("exports",E_NOINTERFACE);
    D3D_FEATURE_LEVEL level;
    auto hr=D3D11CreateDevice(nullptr,D3D_DRIVER_TYPE_HARDWARE,nullptr,0,nullptr,0,D3D11_SDK_VERSION,&device,&level,&ctx);
    if(FAILED(hr))return fail("D3D11",hr);
    IDXGIDevice* dx=nullptr;IDXGIAdapter* adapter=nullptr;DXGI_ADAPTER_DESC desc={};
    if(FAILED(device->QueryInterface(__uuidof(IDXGIDevice),(void**)&dx))||
       FAILED(dx->GetAdapter(&adapter))||FAILED(adapter->GetDesc(&desc)))return fail("adapter",E_FAIL);
    char gpu[512]={};WideCharToMultiByte(CP_UTF8,0,desc.Description,-1,gpu,sizeof gpu,nullptr,nullptr);
    printf("GPU %s  VRAM %llu MiB  DX11 FL %04X\n",gpu,(unsigned long long)(desc.DedicatedVideoMemory>>20),level);
    if(level<D3D_FEATURE_LEVEL_11_0)return fail("feature_level",E_NOTIMPL);
    if(desc.VendorId!=0x10de||!strstr(gpu,"RTX")){puts("SKIP NVIDIA RTX");return 2;}
    if(basic){puts("PASS device");adapter->Release();dx->Release();ctx->Release();device->Release();return 0;}
    if(nr && !strstr(gpu,"RTX 30") && !strstr(gpu,"RTX 40") && !strstr(gpu,"RTX 50")){
        puts("SKIP NR hardware");return 2;
    }
    Frame f={};
    f.w=640;f.h=360;f.ow=1280;f.oh=720;f.dt=16.67f;f.autoExp=1;f.nr=nr;
    if(!tensor(&f.color,f.w,f.h,DXGI_FORMAT_R16G16B16A16_FLOAT,true)||
       !tensor(&f.result,f.ow,f.oh,DXGI_FORMAT_R16G16B16A16_FLOAT)||
       !tensor(&f.motion,f.w,f.h,DXGI_FORMAT_R16G16_FLOAT)||
       !tensor(&f.depth,f.w,f.h,DXGI_FORMAT_R32_FLOAT))return fail("texture",E_FAIL);
    int total=nr?30:300;
    for(int i=0;i<total;++i){
        f.reset=i<3;
        if(!submit(0,&f))return fail("submit",E_FAIL);
        render(0);
        if(count(3)||count(0)!=i+1)return fail("NGX",count(3));
        if(FAILED(hr=device->GetDeviceRemovedReason()))return fail("device",hr);
        if(i==9||i==total-1){
            if(!pixels(f.result))return fail("output",E_FAIL);
        }else if(i%10==0)ctx->Flush();
    }
    if(nr){
        printf("NR dispatch=%d size=%dx%d\n",status(0),dims(0)&65535,dims(0)>>16);
        if(status(0)<=0||dims(0)!=(360<<16|640))return fail("NR",E_FAIL);
    }
    render(16);
    f.color->Release();f.result->Release();f.motion->Release();f.depth->Release();
    // The proxy retains its NGX client until process detach. Keep the
    // root device/context alive for the same lifetime in this one-shot tool.
    adapter->Release();dx->Release();ctx->ClearState();ctx->Flush();
    printf("PASS %s %d/%d pixels=OK\n",nr?"DLSS+NR":"DLSS",total,total);
    return 0;
}
