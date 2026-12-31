// SPDX-License-Identifier: GPL-3.0-only
#pragma once
#include <atomic>
#include <chrono>
#include <mutex>

// Wall time on the DX11 present thread. Never calls slDLSSGGetState (a
// destructive counter read), changes MaxFrameLatency or forces a GPU drain.
namespace FrameWeaveBridge {
using Clock=std::chrono::steady_clock;
inline std::atomic<int> values[16]{};
inline std::atomic<bool> enabled{false};
// Only the presenting thread touches DXGI. The UI reads one coherent snapshot,
// never a swap-chain pointer. Count includes generated presents, even when the
// requested multiplier isn't reached. It does not filter compositor drops.
static std::mutex outputLock;
static uintptr_t outputChain;
static unsigned outputEpoch,outputCount;
static long long outputTime;
static void SampleOutput(IDXGISwapChain* chain,HRESULT result){
    static thread_local Clock::time_point next{};
    auto now=Clock::now();
    if(now<next)return;
    next=now+std::chrono::milliseconds(100);
    UINT count=0;
    bool valid=result==S_OK && chain->GetLastPresentCount(&count)==S_OK;
    LARGE_INTEGER qpc;
    QueryPerformanceCounter(&qpc);
    std::unique_lock<std::mutex> lock(outputLock,std::try_to_lock);
    if(!lock)return;
    auto id=reinterpret_cast<uintptr_t>(chain);
    if(!valid||id!=outputChain)++outputEpoch;
    outputChain=id;
    outputTime=valid?qpc.QuadPart:0;
    outputCount=count;
}
static long long us(Clock::time_point t) {
    return std::chrono::duration_cast<std::chrono::microseconds>(Clock::now()-t).count();
}
struct Window {
    int count=0, rate=0, waits=0, failures=0;
    long long bridge=0, present=0, stall=0, peak=0;
    long long dispatch=0, swap=0, reflex=0, limiter=0;
    int hits=0, sleeps=0;
    Clock::time_point prev{};
    long long interval=0;
};
static thread_local Window win;
// Only time calls nested in this thread's real DX11 bridge Present.
// A different presenter or a bypassed hook must not look like a zero-cost stage.
static thread_local bool inside=false;
void Record(int stage, double ms) {
    if(!inside)return;
    const auto elapsed=static_cast<long long>(ms*1000+.5);
    switch(stage){
        case 0:win.dispatch+=elapsed;break;
        case 1:win.swap+=elapsed;++win.hits;break;
        case 2:win.reflex+=elapsed;++win.sleeps;break;
        case 3:win.limiter+=elapsed;break;
    }
}
bool Measuring(){return inside;}
struct WaitScope {
    bool on=enabled.load();
    Clock::time_point t=on?Clock::now():Clock::time_point{};
    ~WaitScope(){ if(on){win.stall+=us(t);++win.waits;} }
};
struct Sample {
    bool on=enabled.load();
    Clock::time_point t{};
    UINT buffers=0;
    Sample(){
        if(!on){if(win.rate)win={};return;}
        auto* cfg=Config::Instance();
        const int rate=cfg->IsFGEnabled()&&State::Instance().activeFgOutput==FGOutput::DLSSG ?
            1+cfg->FGInterpolationCount(cfg->FGDLSSGInterpolationCount.value_or_default()):1;
        if(win.rate!=rate){win={};win.rate=rate;values[0]=0;}
        if(win.prev!=Clock::time_point{}){
            auto dt=us(win.prev);
            win.interval+=dt;
            if(dt>win.peak)win.peak=dt;
        }
        win.prev=t=Clock::now();
    }
    void BeforePresent(UINT count){
        if(!on)return;
        inside=true; buffers=count; win.bridge+=us(t); t=Clock::now();
    }
    void Done(HRESULT result){
        if(!on)return;
        inside=false;
        win.present+=us(t);
        if(FAILED(result))++win.failures;
        if(++win.count<60)return;
        values[1]=int(win.bridge/60); values[2]=int(win.present/60);
        values[3]=int(win.stall/60); values[4]=win.waits;
        values[5]=buffers; values[6]=win.failures;
        values[7]=int(win.interval/59); values[8]=int(win.peak);
        values[10]=int(win.dispatch/60); values[11]=int(win.swap/60);
        values[12]=int(win.reflex/60); values[13]=int(win.limiter/60);
        values[14]=win.hits; values[15]=win.sleeps;
        values[9]++;values[0]=win.rate;
        win={};win.rate=values[0].load();
    }
};
}
extern "C" __declspec(dllexport) void __cdecl FrameWeaveOutputV1(long long* time,unsigned* count,unsigned* epoch){
    using namespace FrameWeaveBridge;
    std::lock_guard<std::mutex> lock(outputLock);
    *time=outputTime;
    *count=outputCount;
    *epoch=outputEpoch;
}
extern "C" __declspec(dllexport) int __cdecl FrameWeaveBridgeStatsV1(int op){
    using namespace FrameWeaveBridge;
    if(op==-1 || op==-2){
        enabled=op==-1;
        if(op==-2) values[0]=0;
        return 0;
    }
    return op>=0&&op<16?values[op].load():-1;
}
