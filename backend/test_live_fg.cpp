// SPDX-License-Identifier: GPL-3.0-only
// Standalone MSVC test. Replace vendor state with just the fields used by the
// command consumer. Presentation confirmation is tested separately in VaM.
#include <cassert>
#include <cstdio>
#include <cstring>
#include <string>

enum class FGInput { Upscaler, NoFG };
enum class FGOutput { DLSSG, XeFG };
enum class FGNvngxReplacement { None, Custom };
struct State {
    FGInput activeFgInput = FGInput::Upscaler;
    FGOutput activeFgOutput = FGOutput::DLSSG;
    FGNvngxReplacement activeFgNvngx = FGNvngxReplacement::None;
    std::string activeFgNvngxCustom;
    bool fgChanged = false;
    static State& Instance() { static State state; return state; }
};
template<class T> struct Setting {
    T value {};
    T value_or_default() const { return value; }
    void set_volatile_value(T n) { value = n; }
};
struct Config {
    Setting<bool> FGEnabled, FGDLSSGForceDMFG, FGXeFGDynamicMFG;
    Setting<int> FGDLSSGInterpolationCount, FGXeFGInterpolationCount;
    bool IsFGEnabled() const { return FGEnabled.value; }
    static Config* Instance() { static Config config; return &config; }
};
#define LOG_WARN(...) ((void)0)
#define LOG_INFO(...) ((void)0)
#include "LiveDlssg.h"

int main()
{
    auto& state = State::Instance();
    auto& cfg = *Config::Instance();
    using namespace FrameWeaveFG;
    auto dl = FrameWeaveDlssgV2;
    auto xe = FrameWeaveXeFGV1;
    assert(FrameWeaveDlssgV1(5) == -3 && xe(5) == -3 && dl(7) == -3);
    assert(dl(6) == 0 && dl(2) == -3 && dl(0) == 0);
    Consume(5);
    assert(dl(-2) == 6 && dl(0) == -2 && !cfg.IsFGEnabled());
    state.activeFgNvngx = FGNvngxReplacement::Custom;
    state.activeFgNvngxCustom = "dlssg-to-xefg";
    for (int rate : {2, 5, 6, 4, 1, 6, 1, 5}) {
        state.fgChanged = false;
        assert(dl(rate) == 0);
        Consume(5);
        assert(dl(0) == rate && cfg.IsFGEnabled() == (rate > 1));
        assert(state.fgChanged == (rate > 1));
        if (rate > 1) assert(cfg.FGDLSSGInterpolationCount.value == rate - 1);
    }
    assert(dl(6) == 0 && dl(-1) == 0);
    Consume(5);
    assert(dl(0) == 0 && cfg.FGDLSSGInterpolationCount.value == 4);
    assert(dl(5) == 0);
    Consume(3);
    assert(dl(0) == -2 && dl(-2) == 4);
    cfg.FGDLSSGForceDMFG.value = true;
    assert(dl(1) == 0);
    Consume(3);
    assert(dl(0) == -1 && cfg.IsFGEnabled());

    state.activeFgOutput = FGOutput::XeFG;
    assert(xe(1) == 0);
    ConsumeXe(1, true);
    assert(xe(0) == 1 && !cfg.IsFGEnabled() && xe(-2) == 2);
    assert(xe(3) == 0);
    ConsumeXe(1, true);
    assert(xe(0) == -2 && !cfg.IsFGEnabled());
    assert(xe(2) == 0);
    ConsumeXe(1, true);
    assert(xe(0) == 2 && cfg.IsFGEnabled() && cfg.FGXeFGInterpolationCount.value == 1);
    assert(xe(3) == 0);
    ConsumeXe(3, false);
    assert(xe(0) == -4 && cfg.FGXeFGInterpolationCount.value == 1);
    cfg.FGXeFGDynamicMFG.value = true;
    assert(xe(1) == 0);
    ConsumeXe(1, true);
    assert(xe(0) == -1 && cfg.IsFGEnabled());
    std::puts("PASS FG route limits, pause/resume, queue, cancellation and rejection");
}
