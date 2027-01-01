// SPDX-License-Identifier: GPL-3.0-only
// FrameWeave addition to OptiScaler NR v0.10.3.3. Included once in DLSSG_Dx12.cpp.
#pragma once
#include <atomic>

namespace FrameWeaveFG
{
    // One outstanding request for each route. Only the render thread touches
    // Config, State and the vendor APIs. Acknowledgement is not output proof.
    constexpr int pending = 16;
    constexpr int consuming = 32;
    constexpr int maxRate = 6;
    std::atomic<int> dlssg { 0 }, xefg { 0 };
    // Publish only the total limit, never a vendor object or Config pointer.
    std::atomic<int> dlssgMax { 0 }, xefgMax { 0 };

    // 1 pauses, 2..limit select the total multiplier, 0 polls, -1 cancels
    // a request which hasn't reached the render thread yet.
    int Submit(std::atomic<int>& command, int op, int limit)
    {
        int current = command.load();
        if (op == 0)
            return current >= pending ? 0 : current;
        if (op == -1)
        {
            if (current > pending && current <= pending + maxRate)
                command.compare_exchange_strong(current, 0);
            return 0;
        }
        if (op < 1 || op > limit || current >= pending ||
            !command.compare_exchange_strong(current, pending + op))
            return -3;
        return 0;
    }

    void Apply(std::atomic<int>& command, bool stock, int maxGenerated, bool canSetCount)
    {
        int request = command.load();
        if (request <= pending || request > pending + maxRate ||
            !command.compare_exchange_strong(request, consuming))
            return;

        const int rate = request - pending;
        auto& state = State::Instance();
        auto* config = Config::Instance();
        if (state.activeFgInput != FGInput::Upscaler ||
            state.activeFgOutput != (stock ? FGOutput::XeFG : FGOutput::DLSSG) ||
            (stock ? config->FGXeFGDynamicMFG.value_or_default() : config->FGDLSSGForceDMFG.value_or_default()))
        {
            command.store(-1);
            return;
        }
        if (rate - 1 > maxGenerated || (rate > 4 &&
            (stock || state.activeFgNvngx != FGNvngxReplacement::Custom ||
             _stricmp(state.activeFgNvngxCustom.c_str(), "dlssg-to-xefg") != 0)))
        {
            LOG_WARN("FrameWeave rejected {}x, maximum {}x", rate, maxGenerated + 1);
            command.store(-2);
            return;
        }
        auto& count = stock ? config->FGXeFGInterpolationCount : config->FGDLSSGInterpolationCount;
        const bool enable = rate > 1;
        const bool changeCount = enable && count.value_or_default() != rate - 1;
        if (changeCount && !canSetCount)
        {
            command.store(-4);
            return;
        }
        const bool toggle = config->IsFGEnabled() != enable;
        // Stock XeFG applies its own SetNumInterpolatedFrames on the next frame.
        // Keep both original SaveXeFG snapshots intact.
        if (enable)
            count.set_volatile_value(rate - 1);
        config->FGEnabled.set_volatile_value(enable);
        if (enable && (toggle || (!stock && changeCount)))
            state.fgChanged = true;
        LOG_INFO("FrameWeave {} requested {}x, max {}x", stock ? "XeFG" : "DLSS-G", rate, maxGenerated + 1);
        command.store(rate);
    }

    void Consume(int maxGenerated)
    {
        dlssgMax.store(maxGenerated > 0 ? maxGenerated + 1 : 0, std::memory_order_relaxed);
        Apply(dlssg, false, maxGenerated, true);
    }
    void ConsumeXe(int maxGenerated, bool canSetCount)
    {
        xefgMax.store(maxGenerated > 0 ? maxGenerated + 1 : 0, std::memory_order_relaxed);
        Apply(xefg, true, maxGenerated, canSetCount);
    }
}

extern "C" __declspec(dllexport) int __cdecl FrameWeaveDlssgV1(int op)
{
    return FrameWeaveFG::Submit(FrameWeaveFG::dlssg, op, 4);
}
extern "C" __declspec(dllexport) int __cdecl FrameWeaveDlssgV2(int op)
{
    if (op == -2) return FrameWeaveFG::dlssgMax.load(std::memory_order_relaxed);
    return FrameWeaveFG::Submit(FrameWeaveFG::dlssg, op, FrameWeaveFG::maxRate);
}
extern "C" __declspec(dllexport) int __cdecl FrameWeaveXeFGV1(int op)
{
    if (op == -2) return FrameWeaveFG::xefgMax.load(std::memory_order_relaxed);
    return FrameWeaveFG::Submit(FrameWeaveFG::xefg, op, 4);
}
