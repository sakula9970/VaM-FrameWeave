// SPDX-License-Identifier: GPL-3.0-only
#pragma once
#include <atomic>
#include <windows.h>

namespace FrameWeaveBoot
{
    // Guard slInit through feature binding, including calls from nested device creation.
    struct InitScope
    {
        inline static std::atomic_flag busy = ATOMIC_FLAG_INIT;
        const bool entered = !busy.test_and_set();
        InitScope() = default;
        InitScope(const InitScope&) = delete;
        ~InitScope() { if (entered) busy.clear(); }
    };

    enum Stage : BYTE { Starting = 1, Streamline, Binding, Rendering };
    struct Record { char magic[4]; BYTE engine, stage; };
    inline HANDLE file = INVALID_HANDLE_VALUE;
    inline SRWLOCK gate = SRWLOCK_INIT;
    inline Record record = {{'F','W','G','1'},0,Starting};
    inline int previous = 0;
    inline bool tracked = false;

    struct Lock
    {
        Lock() { AcquireSRWLockExclusive(&gate); }
        ~Lock() { ReleaseSRWLockExclusive(&gate); }
    };

    inline bool WriteRecord()
    {
        DWORD bytes = 0;
        return SetFilePointer(file, 0, nullptr, FILE_BEGIN) == 0 &&
               WriteFile(file, &record, sizeof(record), &bytes, nullptr) && bytes == sizeof(record);
    }

    inline void Clear()
    {
        if (file == INVALID_HANDLE_VALUE) return;
        FILE_DISPOSITION_INFO info { TRUE };
        if (!SetFileInformationByHandle(file, FileDispositionInfo, &info, sizeof(info)))
        {
            record.stage = 0;
            WriteRecord();
        }
        CloseHandle(file);
        file = INVALID_HANDLE_VALUE;
    }

    // An exclusive handle prevents a second live VaM instance from consuming the first one's record.
    // Never overwrite unknown files, links or reparse points.
    inline int Begin(const wchar_t* path, BYTE engine)
    {
        Lock lock;
        if (file != INVALID_HANDLE_VALUE) return previous;
        file = CreateFileW(path, GENERIC_READ | GENERIC_WRITE | DELETE, 0, nullptr,
                           engine ? OPEN_ALWAYS : OPEN_EXISTING,
                           FILE_ATTRIBUTE_NORMAL | FILE_FLAG_OPEN_REPARSE_POINT, nullptr);
        DWORD error = GetLastError();
        if (file == INVALID_HANDLE_VALUE)
            return previous = (!engine && error == ERROR_FILE_NOT_FOUND) ? 0 : -1;
        const bool existing = !engine || error == ERROR_ALREADY_EXISTS;
        BY_HANDLE_FILE_INFORMATION meta {};
        Record old {};
        DWORD bytes = 0;
        if (!GetFileInformationByHandle(file, &meta) || meta.nNumberOfLinks != 1 ||
            (meta.dwFileAttributes & FILE_ATTRIBUTE_REPARSE_POINT) ||
            (existing && (meta.nFileSizeHigh || meta.nFileSizeLow != sizeof(old) ||
              !ReadFile(file, &old, sizeof(old), &bytes, nullptr) || bytes != sizeof(old) ||
              memcmp(record.magic, old.magic, 4) || old.engine < 1 || old.engine > 3 || old.stage > Rendering)))
        {
            CloseHandle(file);
            file = INVALID_HANDLE_VALUE;
            return previous = -1;
        }
        if (!engine) { Clear(); return previous = 0; }
        if (old.engine == engine && old.stage) return previous = old.stage;
        record.engine = engine;
        record.stage = Starting;
        if (!WriteRecord()) { Clear(); return previous = -1; }
        return previous = 0;
    }

    inline void Mark(Stage stage)
    {
        Lock lock;
        if (file != INVALID_HANDLE_VALUE && previous == 0 && record.stage < stage)
        {
            record.stage = stage;
            WriteRecord();
        }
    }

    inline void Finish()
    {
        Lock lock;
        Clear();
    }

    inline bool SkipAutoUpgrade(bool win10, bool linuxHost, bool explicitSetting, bool dlssg)
    {
        return win10 && !linuxHost && !explicitSetting && dlssg;
    }
}
