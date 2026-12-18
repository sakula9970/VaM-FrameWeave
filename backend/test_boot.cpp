// SPDX-License-Identifier: GPL-3.0-only
// Build as a standalone MSVC console test, without a GPU or a game process.
#include "BootGuard.h"
#include <cassert>
#include <thread>
#include <filesystem>
#include <fstream>
#include <iostream>
using namespace FrameWeaveBoot;
namespace fs = std::filesystem;
void Interrupt()
{
    assert(file != INVALID_HANDLE_VALUE);
    CloseHandle(file);
    file = INVALID_HANDLE_VALUE;
}
int main()
{
    {
        InitScope outer;
        InitScope nested;
        assert(outer.entered && !nested.entered);
        std::thread other([] { InitScope competing; assert(!competing.entered); });
        other.join();
    }
    { InitScope retry; assert(retry.entered); }
    for (int mask=0; mask<16; ++mask)
        assert(SkipAutoUpgrade(mask&1,mask&2,mask&4,mask&8) == (mask==9));
    auto dir = fs::temp_directory_path() / ("FrameWeave-test-" + std::to_string(GetCurrentProcessId()));
    assert(fs::create_directory(dir));
    auto path = dir / "FrameWeave.fg-start";
    for (BYTE engine : {1,2,3})
    {
        for (Stage stage : {Starting,Streamline,Binding,Rendering})
        {
            assert(Begin(path.c_str(),engine)==0);
            Mark(stage);
            assert(CreateFileW(path.c_str(),GENERIC_READ,FILE_SHARE_READ,nullptr,OPEN_EXISTING,0,nullptr)==INVALID_HANDLE_VALUE);
            Interrupt();
            assert(Begin(path.c_str(),engine)==stage);
            Interrupt();
            assert(Begin(path.c_str(),engine)==stage);
            Finish();
            assert(!fs::exists(path));
        }
    }
    assert(Begin(path.c_str(),1)==0);
    Interrupt();
    assert(Begin(path.c_str(),2)==0);
    Interrupt();
    assert(Begin(path.c_str(),0)==0 && !fs::exists(path));
    std::ofstream(path)<<"unrelated";
    assert(Begin(path.c_str(),1)==-1);
    Finish();
    assert(fs::file_size(path)==9);
    fs::remove(path);
    fs::remove(dir);
    std::cout<<"PASS guard stages, cleanup, nested/concurrent init and Windows policy\n";
}
