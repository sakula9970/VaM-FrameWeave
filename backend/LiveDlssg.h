// SPDX-License-Identifier: GPL-3.0-only
// FrameWeave addition to OptiScaler NR v0.10.3.3. Included once in DLSSG_Dx12.cpp.
#pragma once
#include <atomic>

namespace FrameWeaveFG
{
    // One outstanding request. The Unity thread never accesses Config or SL.
    constexpr int pending = 16;
    constexpr int consuming = 32;
    std::atomic<int> command { 0 };

    void Consume(int maxGenerated)
    {
        int request = command.load();
        if (request <= pending || request > pending + 4 ||
            !command.compare_exchange_strong(request, consuming))
            return;

        const int rate = request - pending;
        auto& state = State::Instance();
        auto* config = Config::Instance();
        if (state.activeFgInput != FGInput::Upscaler || state.activeFgOutput != FGOutput::DLSSG ||
            config->FGDLSSGForceDMFG.value_or_default())
        {
            command.store(-1);
            return;
        }
        if (rate - 1 > maxGenerated)
        {
            LOG_WARN("FrameWeave rejected {}x, maximum {}x", rate, maxGenerated + 1);
            command.store(-2);
            return;
        }
        // Use the same change path as OptiScaler's own frame generation slider.
        // FrameWeave owns persistence. Keep the original SaveXeFG snapshot intact.
        bool enable = rate > 1;
        bool changed = config->IsFGEnabled() != enable ||
                       (enable && config->FGDLSSGInterpolationCount.value_or_default() != rate - 1);
        if (enable)
            config->FGDLSSGInterpolationCount.set_volatile_value(rate - 1);
        config->FGEnabled.set_volatile_value(enable);
        if (changed && enable)
            state.fgChanged = true;
        LOG_INFO("FrameWeave DLSS-G requested {}x, max {}x", rate, maxGenerated + 1);
        command.store(rate);
    }
}

// 1 pauses FG, 2..4 select the total multiplier, 0 polls, -1 cancels an
// unconsumed request. Acknowledgement is separate from presentation sampling.
extern "C" __declspec(dllexport) int __cdecl FrameWeaveDlssgV1(int op)
{
    using namespace FrameWeaveFG;
    int current = command.load();
    if (op == 0)
        return current >= pending ? 0 : current;
    if (op == -1)
    {
        if (current > pending && current <= pending + 4)
            command.compare_exchange_strong(current, 0);
        return 0;
    }
    if (op < 1 || op > 4 || current >= pending ||
        !command.compare_exchange_strong(current, pending + op))
        return -3;
    return 0;
}
