// SPDX-License-Identifier: GPL-3.0-only
#pragma once
// Single render-thread producer. Poll old sets once, never flush or spin.
namespace GpuTime {
struct Set {
    ID3D11Query* clock=nullptr;
    ID3D11Query* stamp[6]{};
    bool pending=false;
    int next=0;
    unsigned epoch=0;
    void release(){
        drop(clock); for(auto& q:stamp)drop(q);
        pending=false;next=0;
    }
    bool create(){
        if(clock)return true;
        D3D11_QUERY_DESC d={D3D11_QUERY_TIMESTAMP_DISJOINT,0};
        if(FAILED(dev->CreateQuery(&d,&clock)))return false;
        d.Query=D3D11_QUERY_TIMESTAMP;
        for(auto& q:stamp)if(FAILED(dev->CreateQuery(&d,&q))){release();return false;}
        return true;
    }
};
static Set ring[4],*current;
static unsigned epoch,index;
static volatile LONG data[6];
static void invalidate(){
    ++epoch;
    for(auto& n:data)InterlockedExchange(&n,0);
}
static void read(Set& s){
    D3D11_QUERY_DATA_TIMESTAMP_DISJOINT d{};
    const UINT flags=D3D11_ASYNC_GETDATA_DONOTFLUSH;
    HRESULT hr=ctx->GetData(s.clock,&d,sizeof(d),flags);
    if(hr==S_FALSE)return;
    if(FAILED(hr)||d.Disjoint||!d.Frequency||s.epoch!=epoch){s.pending=false;return;}
    UINT64 t[6]{};
    for(int i=0;i<6;++i){
        hr=ctx->GetData(s.stamp[i],&t[i],sizeof(t[i]),flags);
        if(hr==S_FALSE)return;
        if(FAILED(hr)||(i&&t[i]<t[i-1])){s.pending=false;return;}
    }
    s.pending=false;
    for(int i=0;i<5;++i){
        const LONG v=LONG((t[i+1]-t[i])*1000000.0/d.Frequency+.5);
        InterlockedExchange(&data[i],data[5]?(data[i]*7+v+4)/8:v);
    }
    InterlockedIncrement(&data[5]);
}
static void abort(){
    if(current){ctx->End(current->clock);current=nullptr;}
}
static void begin(){
    if(!ctx||!dev)return;
    abort();
    auto& s=ring[index++%4];
    if(s.pending)read(s);
    if(s.pending||!s.create())return;
    current=&s;s.next=1;s.epoch=epoch;
    ctx->Begin(s.clock);ctx->End(s.stamp[0]);
}
static void step(int n){
    if(!current)return;
    if(n!=current->next){abort();return;}
    ctx->End(current->stamp[n]);++current->next;
    if(n==5){
        ctx->End(current->clock);current->pending=true;current=nullptr;
    }
}
static void release(){
    abort();for(auto& s:ring)s.release();invalidate();
}
}
API int fw_timing_v1(int key){return key>=0&&key<=5?GpuTime::data[key]:-1;}
