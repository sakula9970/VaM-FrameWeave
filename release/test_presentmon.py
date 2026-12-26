"""Exercise only a disposable VaM layout on the same drive as the runtime cache."""
import hashlib
import os
from pathlib import Path
import subprocess
import sys
import tempfile
import zipfile

def setup(archive, dest):
    with zipfile.ZipFile(archive) as z:
        dest.write_bytes(z.read(archive.stem + "/Setup.exe"))
    return dest

def check(cache, old, new):
    with tempfile.TemporaryDirectory(dir=cache.parent, prefix="fw-monitor-") as work:
        folder = Path(work)
        previous = setup(old, folder / "Previous.exe")
        exe = setup(new, folder / "Setup.exe")
        runtime = folder / "Cache"
        runtime.mkdir()
        for path in cache.glob("*.zip"):
            os.link(path, runtime / path.name)
        root = folder / "VaM 测试"
        (root / "VaM_Data").mkdir(parents=True)
        (root / "VaM.exe").touch()
        (root / "BepInEx/core").mkdir(parents=True)
        (root / "BepInEx/core/BepInEx.dll").touch()
        plugin = root / "BepInEx/plugins/FrameWeave"
        pm = plugin / "PresentMon.exe"
        notice = plugin / "PresentMon-LICENSE.txt"
        cfg = root / "BepInEx/config/local.vam.frameweave.cfg"
        def run(binary, mode="offline"):
            r = subprocess.run([binary, mode, root], capture_output=True, encoding="utf8", errors="replace", timeout=180)
            assert r.returncode == 0, (r.stdout, r.stderr)
            print(binary.name, mode, r.stdout.splitlines()[-1], flush=True)
            return r.stdout
        def installed():
            assert hashlib.sha256(pm.read_bytes()).hexdigest() == "809c339627136cb618b1c702a330045614d90bed42a9a4c74f0d817d8142845a"
            assert notice.read_bytes() == Path(__file__).with_name(notice.name).read_bytes()
        run(previous)
        assert not pm.exists()
        cfg.write_bytes(b"custom config")
        runtime.rename(folder / "Cache-disabled")
        run(exe)
        installed()
        assert cfg.read_bytes() == b"custom config"
        assert "无需更新" in run(exe)
        pm.write_bytes(b"third party")
        run(exe)
        installed()
        assert any(p.read_bytes() == b"third party" for p in (root / "PluginBackups/FrameWeave/Updates").rglob(pm.name))
        notice.unlink()
        run(exe)
        installed()
        assert cfg.read_bytes() == b"custom config"
        run(exe, "restore")
        assert not pm.exists() and not notice.exists()
        (folder / "Cache-disabled").rename(runtime)
        plugin.mkdir(parents=True, exist_ok=True)
        pm.write_bytes(b"original file")
        run(exe)
        installed()
        run(exe, "restore")
        assert pm.read_bytes() == b"original file" and not notice.exists()
        print("PASS offline fresh install, old setup upgrade without Cache, repair, backup, idempotence and restore")

if __name__ == "__main__":
    check(*(Path(s).resolve() for s in sys.argv[1:]))
