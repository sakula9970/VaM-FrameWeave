"""Check DX11 foreground trial logs without losing repeated rates after a pause."""
from itertools import groupby
from pathlib import Path
import re
import sys

def check(path, preset):
    # BepInEx and Unity mirror the same log events on adjacent lines.
    lines = path.read_text(encoding="utf-8-sig", errors="replace").splitlines()
    text = "\n".join(line for line, _ in groupby(lines))
    opt = path.with_suffix(".opti.log").read_text(encoding="utf8", errors="replace")
    patch = (path.with_suffix(".sm86") / "logs/dlssg_sm86.log").read_text(encoding="utf8", errors="replace")
    assert any('"event":"install"' in line and '"active":true' in line and
               f'"preset":"{preset}"' in line for line in patch.splitlines())
    assert "PROBE API Direct3D11 " in text and "PROBE PASS" in text
    assert "WEAVE trace 60 output=2 foreground=True activeRate=2" in text
    assert "WEAVE UI=DX11  ·  桥接至 DX12" in text
    assert "NVSDK_NGX_D3D11_EvaluateFeature" in opt and "DLSSG_Dx12::Dispatch Result: Ok" in opt
    seq = ["3","4","2","1","3"]
    assert re.findall(r"FrameWeave DLSS-G requested (\d)x",opt) == seq
    assert re.findall(r"DLSS-G live rate=(\d)x confirmed=True samples=3",text) == seq
    assert re.findall(r"DLSS-G output=(\d) target=\1 consecutive=3",text) == seq
    sample = text[text.index("WEAVE trace 60 "):]
    assert not any(s in sample for s in ("foreground=False","confirmed=False","[Error  :", "Exception:", "Render error"))
    stat = next(line for line in lines if "WEAVE SR=" in line)
    counts = {k:int(v) for k,v in re.findall(r"(\w+)=(-?\d+)",stat)}
    assert counts["fgPeak"]==4 and counts["fgMultiple"]>0 and counts["nonuniform"]==3
    assert counts["presenter"]>=315 and counts["SR"]>=315
    assert all(counts[k]==0 for k in ["submitted12","error","sharpError","fgStatus"])
    print(preset, "PASS 2->3->4->2->pause->3", stat, "startup errors:", text.count("[Error  :"))

if __name__ == "__main__":
    if len(sys.argv)!=3 or not __debug__:
        raise SystemExit("python backend/check_trial.py B.log C.log")
    for name, preset in zip(sys.argv[1:], "BC"):
        check(Path(name), preset)
