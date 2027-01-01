// SPDX-License-Identifier: GPL-3.0-only
#pragma once
#include <cstdint>

namespace FrameWeaveAsync {
// The color bridge keeps presenting while FG is off. Only wait for the copy
// watermark at the start of the pause, never chase the newest color frame.
struct InputRetirement {
    uint64_t since = 0, copyPoint = 0;
    bool armed = false;
    void Cancel() { armed = false; }

    template<class Fence>
    static bool Complete(Fence* fence, uint64_t point) {
        if (!fence) return false;
        const auto value = fence->GetCompletedValue();
        return value != UINT64_MAX && value >= point;
    }
    template<class Fence>
    bool Ready(uint64_t now, uint64_t last, Fence* copy, uint64_t reader, Fence* read,
               uint64_t writer, Fence* upload) {
        if (!armed) {
            since = now;
            copyPoint = last;
            armed = true;
            return false;
        }
        return now - since >= 4000 && Complete(copy, copyPoint) &&
               Complete(read, reader) && Complete(upload, writer);
    }
};
}
