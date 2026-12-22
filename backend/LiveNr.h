#pragma once
#include <atomic>
#include <Config.h>

// One immutable packet per Unity render event. Do not let a later mouse
// movement change the route for a frame that is already queued.
namespace FrameWeaveNr {
struct Packet {
    int enabled, engine, style, autoMask, protect, showMask, radius;
    float intensity, tone, structure, skin, transfer, colour, dark, bright;
    float skinDetail, skinColour, envDetail, envColour, white, ratio;
};
static_assert(sizeof(Packet) == 84);
static Packet slots[16];
static std::atomic<int> state[16], dispatches;

// Publish both dimensions together, not an estimate based on screen resolution.
static std::atomic<unsigned> workSize;
void Size(unsigned width,unsigned height) {
    workSize=(height<<16)|(width&65535u);
}

void Record(bool ok) {
    if (ok) {
        if (dispatches.load() < INT_MAX) ++dispatches;
    } else dispatches = -1;
}
}

extern "C" __declspec(dllexport) int __cdecl FrameWeaveNrStatusV1(int) {
    return FrameWeaveNr::dispatches.load();
}

extern "C" __declspec(dllexport) int __cdecl FrameWeaveNrSubmitV1(const FrameWeaveNr::Packet* packet, int bytes) {
    using namespace FrameWeaveNr;
    if (!packet || bytes != sizeof(Packet) || unsigned(packet->engine)>2 ||
        unsigned(packet->enabled)>1 || unsigned(packet->style)>2) return -1;
    for (int i=0; i<16; ++i) {
        int empty=0;
        if (!state[i].compare_exchange_strong(empty,1)) continue;
        slots[i]=*packet;
        state[i]=2;
        return i;
    }
    return -1;
}

extern "C" __declspec(dllexport) void __stdcall FrameWeaveNrApplyV1(int index) {
    using namespace FrameWeaveNr;
    if (unsigned(index)>=16 || state[index]!=2) return;
    const auto p=slots[index];
    state[index]=0;
    auto& c=*Config::Instance();
    const bool enabled=p.enabled!=0;
    if (enabled!=c.DlssNrEnabled.value_or_default()) {
        // A new feature is created by WeaveDX on the next texture set.
        const auto route=p.engine==0 ? (enabled ? Upscaler::DLSS_on12 : Upscaler::DLSS) :
                         p.engine==1 ? (enabled ? Upscaler::FFX_on12 : Upscaler::FSR31) : Upscaler::XeSS_on12;
        c.Dx11Upscaler.set_volatile_value(route);
        LOG_INFO("FrameWeave NR enabled={} engine={}",enabled,p.engine);
    }
    c.DlssNrEnabled.set_volatile_value(enabled);
    c.DlssNrStyle.set_volatile_value(p.style);
    c.DlssNrAutoMask.set_volatile_value(p.autoMask!=0);
    c.DlssNrSkinProtection.set_volatile_value(p.protect!=0);
    c.DlssNrShowSkinMask.set_volatile_value(p.showMask!=0);
    c.DlssNrHaloRadius.set_volatile_value(float(p.radius));
    c.DlssNrIntensity.set_volatile_value(p.intensity);
    c.DlssNrLocalTone.set_volatile_value(p.tone);
    c.DlssNrLocalStructure.set_volatile_value(p.structure);
    c.DlssNrSkinStructure.set_volatile_value(p.skin);
    c.DlssNrTransferStrength.set_volatile_value(p.transfer);
    c.DlssNrColourStrength.set_volatile_value(p.colour);
    c.DlssNrHaloSuppression.set_volatile_value(p.dark);
    c.DlssNrHaloBrightSuppression.set_volatile_value(p.bright);
    c.DlssNrSkinDetail.set_volatile_value(p.skinDetail);
    c.DlssNrSkinColour.set_volatile_value(p.skinColour);
    c.DlssNrEnvironmentDetail.set_volatile_value(p.envDetail);
    c.DlssNrEnvironmentColour.set_volatile_value(p.envColour);
    c.DlssNrWhitePointScale.set_volatile_value(p.white);
    c.DlssNrMaxRatio.set_volatile_value(p.ratio);
    if(!enabled) workSize=0;
    dispatches=0;
}

// Event bits 0..1 mode, 2 swap, 3 hold, 4..10 split in percent.
// These are preview controls. Never save them to the user's OptiScaler.ini.
extern "C" __declspec(dllexport) void __stdcall FrameWeaveNrCompareV1(int event) {
    const unsigned mode=event&3, split=unsigned(event)>>4;
    if (mode>2 || split>100) return;
    auto& c=*Config::Instance();
    c.DlssNrCompareModel.set_volatile_value(0u);
    c.DlssNrCompareZoom.set_volatile_value(1.f);
    c.DlssNrCompareSplit.set_volatile_value(split*.01f);
    c.DlssNrCompareSwap.set_volatile_value((event&4)!=0);
    c.DlssNrHoldFrame.set_volatile_value((event&8)!=0);
    c.DlssNrCompare.set_volatile_value(mode);
}
extern "C" __declspec(dllexport) int __cdecl FrameWeaveNrSizeV1(int) {
    return int(FrameWeaveNr::workSize.load());
}
