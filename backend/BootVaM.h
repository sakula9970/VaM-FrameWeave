// SPDX-License-Identifier: GPL-3.0-only
// Included by dllmain.cpp before OptiScaler selects its frame generation route.
#pragma once
#include "BootGuard.h"

namespace FrameWeaveBoot
{
    // ReShade versions before the unwrapped-object API must see the game's
    // DX11 swap chain, not the bridge's separate presentation surface.
    inline bool NeedsReShadeOrder()
    {
        if (!tracked || State::Instance().activeFgInput != FGInput::Upscaler ||
            State::Instance().activeFgOutput != FGOutput::DLSSG ||
            Config::Instance()->LoadSpecialK.value_or_default() ||
            Config::Instance()->DxgiFactoryWrapping.value_or_default())
            return false;

        if (wcsstr(GetCommandLineW(), L"-force-d3d12") != nullptr)
            return false;

        const auto root = Util::ExePath().parent_path();
        if (GetFileAttributesW((root / L"dxgi.dll").c_str()) != INVALID_FILE_ATTRIBUTES)
            return false;

        version_t v {};
        return Util::GetFileVersion((root / L"ReShade64.dll").wstring(), &v) &&
               (v.major == 5 || (v.major == 6 && v.minor < 7));
    }

    inline void StartVaM()
    {
        const auto exe = Util::ExePath();
        if (_wcsicmp(exe.filename().c_str(), L"VaM.exe")) return;
        auto* cfg = Config::Instance();
        const auto output = cfg->FGOutput.value_or_default();
        const bool enabled = cfg->FGEnabled.value_or_default() && cfg->FGInput.value_or_default() == FGInput::Upscaler;
        const BYTE engine = !enabled ? 0 : output == FGOutput::DLSSG ? 1 :
                            output == FGOutput::FSRFG ? 2 : output == FGOutput::XeFG ? 3 : 0;
        const auto root = exe.parent_path();
        if (GetFileAttributesW((root / L"BepInEx/plugins/FrameWeave/FrameWeave.dll").c_str()) == INVALID_FILE_ATTRIBUTES)
            return;
        tracked = true;
        const auto prior = Begin((root / L"FrameWeave.fg-start").c_str(), engine);
        if (prior < 0)
            spdlog::warn("FrameWeave startup guard unavailable (locked, invalid or read-only marker)");
        if (prior > 0)
        {
            // Disable before device creation. Keep SaveXeFG's cached INI consistent.
            cfg->FGEnabled = false;
            cfg->FGInput = FGInput::NoFG;
            cfg->FGOutput = FGOutput::NoFG;
            cfg->SetRawValue("FrameGen", "Enabled", "false");
            cfg->SetRawValue("FrameGen", "FGInput", "nofg");
            cfg->SetRawValue("FrameGen", "FGOutput", "nofg");
            spdlog::warn("FrameWeave recovered from interrupted startup, engine={} stage={}, FG disabled", engine, prior);
        }
        else if (engine)
            spdlog::info("FrameWeave starting FG engine={}, guard={}", engine, prior == 0);

    }

    inline void ConfigureAgility()
    {
        if (!tracked) return;
        auto* cfg = Config::Instance();
        const bool dlssg = cfg->FGEnabled.value_or_default() && cfg->FGInput.value_or_default() == FGInput::Upscaler &&
                           cfg->FGOutput.value_or_default() == FGOutput::DLSSG;
        if (SkipAutoUpgrade(State::Instance().isWindows10, State::Instance().isRunningOnLinux,
                            cfg->FsrAgilitySDKUpgrade.has_value(), dlssg))
        {
            cfg->FsrAgilitySDKUpgrade.set_volatile_value(false);
            spdlog::info("FrameWeave Win10 DLSS-G: skipping automatic Agility SDK upgrade");
        }
    }
}

// 0 queries the interrupted stage. 1 acknowledges stable rendering or clean shutdown.
extern "C" __declspec(dllexport) int __cdecl FrameWeaveBootV1(int op)
{
    if (op == 1) FrameWeaveBoot::Finish();
    return FrameWeaveBoot::previous;
}
