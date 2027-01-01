# SPDX-License-Identifier: GPL-3.0-only
"""Check integrated DX11 queue routing in an OptiScaler log from a native FG run."""
import argparse
import re
from pathlib import Path


def check(path, enabled):
    text = path.read_text(encoding="utf-8-sig", errors="replace")
    counters = re.findall(
        r"FrameWeave async copies=(\d+) alias=\d+ rects=\d+ directTags=(\d+) "
        r"GPUwait=\d+ ringBusy=\d+ readerSync=(\d+)", text)
    if not counters:
        raise ValueError("Missing readerSync counters. Verify the backend under test.")
    for issue in ("FrameWeave input completion failed", "FrameWeave async copy completion failed",
                  "Interop copy failed", "FrameWeave FG input sync failed", "fg Present failed",
                  "Dx11wDx12 FG input cache preparation failed", "Dx11WithDx12 Dx11 signal failed",
                  "Dx11WithDx12 Dx12 wait failed"):
        if issue in text:
            raise ValueError(issue)
    rows = [tuple(map(int, row)) for row in counters]
    if any(sync > tags for _, tags, sync in rows):
        raise ValueError("Reader-only handoffs exceeded directly tagged inputs")
    # Counters restart when a swap chain is recreated. Only compare rows
    # within one uninterrupted run, and reject logs containing only startup.
    intervals = [(b[1] - a[1], b[2] - a[2]) for a, b in zip(rows, rows[1:]) if b[0] > a[0]]
    if not any(tags >= 200 for tags, _ in intervals):
        raise ValueError("No sustained direct input tagging in this log")
    if any(not 0 <= sync <= tags for tags, sync in intervals):
        raise ValueError("Inconsistent handoff counter increments")
    if enabled:
        if not any(tags >= 200 and sync == tags for tags, sync in intervals):
            raise ValueError("No sustained native FG interval with reader-only handoffs")
    elif any(sync for _, _, sync in rows):
        raise ValueError("Reader-only handoff used outside the opt-in route")
    print(path.name, "PASS", rows[-1])


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("log", type=Path)
    parser.add_argument("--enabled", action="store_true")
    args = parser.parse_args()
    check(args.log, args.enabled)
