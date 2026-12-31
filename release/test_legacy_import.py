"""Test Setup.exe with user-supplied local inputs in a disposable VaM directory."""
from pathlib import Path
import hashlib
import os
import shutil
import subprocess
import sys
import tempfile
import zipfile


def digest(p):
    with p.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def check(cache, source, archive, previous, public, local):
    names = ["vamdlssnr", "VamDlssNrPlugin.dll", "ngx/nvngx_dlssnr.dll", "nvngx.dll/VamDlssNr.dll"]
    expected = {name: digest(source / name) for name in names}
    with tempfile.TemporaryDirectory(dir=cache.parent, prefix="fw-nr-") as temp:
        folder = Path(temp)
        (folder / "Cache").mkdir()
        for item in cache.glob("*.zip"):
            os.link(item, folder / "Cache" / item.name)

        def installer(path, name):
            dest = folder / name
            if path.suffix.lower() == ".zip":
                with zipfile.ZipFile(path) as z:
                    dest.write_bytes(z.read(path.stem + "/Setup.exe"))
            else:
                shutil.copyfile(path, dest)
            return dest

        old = installer(previous, "Previous.exe")
        pub = installer(public, "Public.exe")
        own = installer(local, "Local.exe")
        for exe in [pub, own]:
            content = exe.read_bytes()
            for name in names:
                assert ((source / name).read_bytes() in content) == (exe == own), name
            del content

        root = folder / "VaM 测试"
        (root / "VaM_Data").mkdir(parents=True)
        (root / "VaM.exe").touch()
        (root / "BepInEx/core").mkdir(parents=True)
        (root / "BepInEx/core/BepInEx.dll").touch()
        target = root / "BepInEx/config/FrameWeave/LegacyNR"
        cfg = root / "BepInEx/config/local.vam.frameweave.cfg"
        record = root / "BepInEx/plugins/FrameWeave/LegacyNR-1.0.3.txt"

        def run(exe, mode, *args, fail=False):
            proc = subprocess.run([exe, mode, root, *args], capture_output=True,
                                  encoding="utf8", errors="replace", timeout=180)
            assert (proc.returncode == 1 if fail else proc.returncode == 0), (proc.stdout, proc.stderr)
            print(exe.name, mode, proc.stdout.splitlines()[-1][:54], flush=True)
            return proc.stdout

        def installed():
            assert all(digest(target / n) == expected[n] for n in names)
            assert not (root / "BepInEx/plugins/VamDlssNr").exists()

        run(pub, "import-nr", archive, fail=True)
        run(old, "offline")
        cfg.write_bytes(b"keep")
        (folder / "Cache").rename(folder / "disabled")
        broken = folder / "broken"
        broken.mkdir()
        (broken / names[0]).write_bytes(bytes((source / names[0]).stat().st_size))
        run(pub, "import-nr", broken, fail=True)
        run(pub, "import-nr", broken / names[0], fail=True)
        assert not target.exists() and not record.exists()
        run(pub, "import-nr", archive)
        installed()
        assert len(record.read_text().splitlines()) == 4
        assert "无需重复导入" in run(pub, "import-nr", archive)
        run(pub, "offline")
        installed()
        assert cfg.read_bytes() == b"keep"
        (target / names[1]).unlink()
        run(pub, "import-nr", source / names[1])
        installed()
        (target / names[0]).write_bytes(b"user")
        run(pub, "import-nr", source, fail=True)
        run(pub, "restore")
        assert (target / names[0]).read_bytes() == b"user"
        assert all(not (target / n).exists() for n in names[1:])
        shutil.copyfile(source / names[0], target / names[0])
        (folder / "disabled").rename(folder / "Cache")
        run(own, "offline")
        installed()
        assert len(record.read_text().splitlines()) == 3
        cfg.write_bytes(b"custom")
        (folder / "Cache").rename(folder / "disabled")
        (target / names[2]).unlink()
        run(own, "offline")
        installed()
        assert "无需更新" in run(own, "offline")
        assert cfg.read_bytes() == b"custom"
        run(own, "restore")
        assert digest(target / names[0]) == expected[names[0]]
        assert all(not (target / n).exists() for n in names[1:])
        (folder / "disabled").rename(folder / "Cache")
        run(old, "offline")
        cfg.write_bytes(b"upgrade")
        run(own, "offline")
        installed()
        assert cfg.read_bytes() == b"upgrade"
        run(pub, "restore")
        assert digest(target / names[0]) == expected[names[0]]
        assert all(not (target / n).exists() for n in names[1:])
        print("PASS public isolation, archive/folder, conflict, fresh install, update, repair and restore")


if __name__ == "__main__":
    check(*(Path(p).resolve() for p in sys.argv[1:]))
