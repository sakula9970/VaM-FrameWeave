// SPDX-License-Identifier: GPL-3.0-only
#include <cassert>
#include <cstdio>
#include "InputRetirement.h"

struct Fence {
    uint64_t completed;
    uint64_t GetCompletedValue() const { return completed; }
};
int main() {
    FrameWeaveAsync::InputRetirement idle;
    Fence copy{8}, read{6}, upload{4};
    auto poll = [&](uint64_t ms, uint64_t last) {
        return idle.Ready(ms, last, &copy, 6, &read, 4, &upload);
    };
    assert(!poll(100, 9));
    assert(!poll(4099, 10));
    assert(!poll(4100, 11)); // old copy still in flight
    copy.completed = 9;
    read.completed = 5;
    assert(!poll(4110, 12));
    read.completed = 6;
    upload.completed = UINT64_MAX;
    assert(!poll(4120, 13)); // device removed
    upload.completed = 3;
    assert(!poll(4130, 14));
    upload.completed = 4;
    assert(poll(4140, 15)); // presentation continues to advance the copy fence
    idle.Cancel();
    assert(!poll(9000, 16));
    idle.Cancel(); // resume or new input immediately before the timeout
    copy.completed = 100;
    assert(!poll(12999, 17));
    assert(!poll(13000, 18));
    assert(poll(16999, 19));
    std::puts("PASS paused inputs: grace, resume, copy snapshot, read, upload, device removal");
}
