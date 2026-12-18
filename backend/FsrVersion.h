// SPDX-License-Identifier: GPL-3.0-only
#pragma once
#include <atomic>
#include <misc/IdentifyGpu.h>

namespace FrameWeaveFsr
{
    inline std::atomic<int> dispatched {0};
    inline void Select(const auto& versions, auto& index)
    {
        dispatched = 0;
        auto requested = Config::Instance()->GetRawValue("FrameWeave", "FsrVersion");
        if (!requested || (*requested != "3" && *requested != "4")) return;
        const auto gpu = IdentifyGpu::getPrimaryGpu();
        const bool allow4 = *requested == "4" && gpu.vendorId == VendorId::AMD &&
                            gpu.fsr4Support != FSR4Support::None;
        int best = -1;
        feature_version selected;
        for (size_t i = 0; i < versions.names.size(); ++i)
        {
            if (!versions.names[i]) continue;
            feature_version v(versions.names[i]);
            if (v.major != 3 && !(allow4 && v.major == 4)) continue;
            if (v > selected) { best = static_cast<int>(i); selected = v; }
        }
        if (best >= 0)
        {
            index.set_volatile_value(best);
            LOG_INFO("FrameWeave FSR {} requested, device provider {}", *requested, versions.names[best]);
        }
        else LOG_WARN("FrameWeave FSR requested version unavailable, using runtime default");
    }

    inline void Report(const feature_version& version)
    {
        const int code = version.major * 10000 + version.minor * 100 + version.patch;
        if (dispatched.load() != code)
        {
            dispatched.store(code);
            LOG_INFO("FrameWeave FSR dispatch succeeded {}.{}.{}", version.major, version.minor, version.patch);
        }
    }
}

extern "C" __declspec(dllexport) int __cdecl FrameWeaveFsrV1(int)
{
    return FrameWeaveFsr::dispatched.load();
}
