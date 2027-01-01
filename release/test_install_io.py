"""Windows integration tests. Use only a private VaM layout and already cached ZIPs."""
import ctypes
from ctypes import wintypes as wt
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile

base = Path(__file__).resolve().parents[1]
kernel = ctypes.WinDLL('kernel32', use_last_error=True)
kernel.CreateFileW.argtypes = [wt.LPCWSTR, wt.DWORD, wt.DWORD, wt.LPVOID, wt.DWORD, wt.DWORD, wt.HANDLE]
kernel.CreateFileW.restype = wt.HANDLE
kernel.CloseHandle.argtypes = [wt.HANDLE]

def hold(file):
    handle = kernel.CreateFileW(str(file), 0x80000000, 1, None, 3, 0, None)
    if handle == wt.HANDLE(-1).value:
        raise ctypes.WinError(ctypes.get_last_error())
    return handle

def test(folder, cache):
    exe = folder/'Setup.exe'
    shutil.copyfile(base/'release/work/Setup.exe', exe)
    (folder/'Cache').mkdir()
    for p in cache.glob('*.zip'):
        os.link(p, folder/'Cache'/p.name)
    root = folder/'游戏 test'
    (root/'VaM_Data').mkdir(parents=True)
    (root/'BepInEx/core').mkdir(parents=True)
    (root/'BepInEx/core/BepInEx.dll').touch()
    (root/'VaM.exe').touch()
    old = root/'OptiScaler/original.dll'
    old.parent.mkdir()
    old.write_bytes(b'original')
    ini = root/'OptiScaler.ini'
    ini.write_bytes(b'original config')
    store = root/'PluginBackups/FrameWeave/Installer220'
    pending = store/'Pending'
    plugin = root/'BepInEx/plugins/FrameWeave/FrameWeave.dll'

    provider=root/'OptiScaler/custom/dlssg-to-xefg'
    def check_original():
        assert not provider.exists()
        assert old.read_bytes()==b'original' and ini.read_bytes()==b'original config'
        assert not (store/'active.txt').exists() and not pending.exists()
        assert not plugin.exists() and not (root/'winmm.dll').exists()

    def run(mode, code=0, lock=None, release=False, interrupt=False):
        h = hold(old) if lock=='old' else None
        lines = []
        with subprocess.Popen([exe,mode,root],stdout=subprocess.PIPE,stderr=subprocess.STDOUT,
                              encoding='utf-8',errors='replace') as proc:
            try:
                for line in proc.stdout:
                    lines.append(line)
                    if lock=='stage' and '备份目录 ' in line:
                        stage = next(d for d in root.glob('.fw-????????????') if (d/'OptiScaler').exists())
                        h = hold(stage/'OptiScaler/streamline/sl.interposer.dll')
                    if '自动重试' in line:
                        if release and h:
                            kernel.CloseHandle(h)
                            h=None
                        if interrupt:
                            assert plugin.exists() and not old.exists()
                            proc.kill()  # only this disposable test installer
                            proc.wait(timeout=10)
                            return ''.join(lines)
                log=''.join(lines)
                assert not interrupt and proc.wait(timeout=10)==code, log
                print(mode,lock,log.strip().splitlines()[-1][:90],flush=True)
                return log
            finally:
                if h: kernel.CloseHandle(h)
                if proc.poll() is None: proc.kill()

    log=run('offline',1,'old')
    assert log.count('自动重试')==5 and '正在解压' not in log and '0x80070020' in log,log
    assert f'PID {os.getpid()}' in log,log
    print('Owner lookup:',[s for s in log.splitlines() if '进程' in s],flush=True)
    check_original()
    log=run('offline',lock='stage',release=True)
    assert '自动重试' in log and '0x80070005' in log and plugin.is_file(), log
    assert (provider/'dlssg/dlssg_to_xefg_intel_is_better.dll').stat().st_size==19477504
    assert (provider/'LICENSE').is_file()
    assert 'FGNvngxReplacement=dlssg-to-xefg' not in ini.read_text(encoding='utf-8-sig')
    run('restore')
    check_original()
    log=run('offline',1,'stage')
    assert '回滚完成' in log and log.count('自动重试')==5,log
    check_original()
    # Retain the first failed stage as an unrelated stale directory.
    next(root.glob('.fw-????????????')).rename(root/'old-stage')
    run('offline',lock='stage',interrupt=True)
    assert pending.exists()
    assert 'recover' in run('offline',1)
    backup=next(store.glob('*/before/OptiScaler/original.dll'))
    backup.write_bytes(b'changed')
    assert '校验不一致' in run('recover',1)
    assert backup.read_bytes()==b'changed' and pending.is_dir()
    backup.write_bytes(b'original')
    assert '回滚完成' in run('recover')
    check_original()
    run('recover')
    assert not list(root.rglob('.fw-probe-*'))
    print('PASS lock detection, staged directory retry, restore, verified rollback, interruption, tamper refusal, resume')

if __name__=='__main__':
    with tempfile.TemporaryDirectory(dir=base/'.build',prefix='io-') as folder:
        test(Path(folder),Path(sys.argv[1]).resolve())
