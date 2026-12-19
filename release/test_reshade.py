# Integration tests run against a disposable VaM layout, never against a running game.
import hashlib, os, shutil, subprocess, sys, tempfile, time, zipfile
from pathlib import Path

base = Path(__file__).resolve().parents[1]
versions, cache, oldzip = (Path(arg).resolve() for arg in sys.argv[1:4])
def digest(path):
    with path.open('rb') as f:
        return hashlib.file_digest(f, 'sha256').hexdigest()

def test(t):
    setup=t/'Setup.exe'
    shutil.copyfile(base/'release/work/Setup.exe',setup)
    old=t/'OldSetup.exe'
    with zipfile.ZipFile(oldzip) as z:
        old.write_bytes(z.read(oldzip.stem+'/Setup.exe'))
    (t/'Cache').mkdir()
    for p in cache.glob('*.zip'):
        os.link(p,t/'Cache'/p.name)
    g=t/'game'
    store=g/'PluginBackups/FrameWeave/Installer220'
    rs=g/'ReShade64.dll'
    dx=g/'dxgi.dll'
    d11=g/'d3d11.dll'
    ini=g/'OptiScaler.ini'
    std=versions/'5.9.1.dll'
    full=versions/'6.9.0_Addon.dll'
    assets=['ReShade.ini','自定义预设.ini','reshade-shaders/Shaders/Effect.fx','Addons/Example.addon64']
    def init():
        (g/'VaM_Data').mkdir(parents=True)
        (g/'BepInEx/core').mkdir(parents=True)
        (g/'VaM.exe').touch()
        (g/'BepInEx/core/BepInEx.dll').touch()
        for name in assets:
            p=g/name
            p.parent.mkdir(exist_ok=True,parents=True)
            p.write_bytes(name.encode())
    def run(*args,fail=False,exe=setup):
        r=subprocess.run([exe,*args,g],stdout=subprocess.PIPE,stderr=subprocess.STDOUT,timeout=100)
        log=r.stdout.decode('utf-8','replace')
        if r.returncode != int(fail):
            raise AssertionError((args,r.returncode,log))
        for name in assets:
            assert (g/name).read_bytes()==name.encode()
        print(exe.name,*args,log.strip().splitlines()[-1][:72],flush=True)
        return log
    def keep(**kwargs):return run('--reshade','keep','offline',**kwargs)
    def disable(**kwargs):return run('--reshade','disable','offline',**kwargs)
    def restore(**kwargs):return run('restore',**kwargs)
    def enabled():
        return 'loadreshade=true' in ini.read_text('utf-8-sig').lower().replace(' ','')
    init()
    assert '未找到' in run('scan')
    for official in sorted(versions.glob('[56].*.dll')):
        shutil.copyfile(official,dx)
        scan=subprocess.run([setup,'scan',g],capture_output=True,check=True,timeout=10)
        edition=' 完整 Add-on 版' if '_Addon' in official.stem else ' 标准版'
        assert 'ReShade '+official.stem.split('_')[0]+edition in scan.stdout.decode('utf-8')
        assert digest(official)==digest(dx) and not store.exists()
    dx.unlink()
    shutil.copyfile(std,dx)
    assert '5.9.1 标准版' in run('scan') and not store.exists()
    ini.write_bytes(b'old settings')
    run('--reshade','cancel','offline')
    run('offline',fail=True)
    assert ini.read_bytes()==b'old settings' and digest(dx)==digest(std) and not rs.exists()
    log=keep()
    assert '5.9.1 标准版' in log and '1 个 Add-on' in log
    assert enabled() and digest(rs)==digest(std) and not dx.exists()
    keep()
    disable()
    assert not enabled() and digest(rs)==digest(std)
    keep()
    assert enabled()
    shutil.copyfile(full,rs)
    restore(fail=True)
    assert digest(rs)==digest(full) and not dx.exists()
    shutil.copyfile(std,rs)
    restore()
    assert ini.read_bytes()==b'old settings' and not rs.exists() and digest(dx)==digest(std)
    dx.unlink()
    shutil.copyfile(full,d11)
    log=keep()
    assert '6.9.0 完整 Add-on 版' in log and enabled() and digest(rs)==digest(full) and not d11.exists()
    restore()
    assert digest(d11)==digest(full) and not rs.exists()
    d11.unlink()
    shutil.copyfile(std,rs)
    keep()
    assert enabled()
    restore()
    assert digest(rs)==digest(std)
    shutil.copyfile(full,dx)
    keep(fail=True)
    assert digest(rs)==digest(std) and digest(dx)==digest(full)
    rs.unlink()
    dx.write_bytes(b'unknown file')
    keep(fail=True)
    assert dx.read_bytes()==b'unknown file'
    disable()
    assert not dx.exists() and not enabled() and not rs.exists()
    restore()
    assert dx.read_bytes()==b'unknown file'
    dx.rename(d11)
    disable(fail=True)
    d11.unlink()
    # Older installers moved the original into the active installation backup.
    shutil.copyfile(std,dx)
    run('offline',exe=old)
    assert not dx.exists() and not rs.exists()
    before=b'\xef\xbb\xbf[Other]\r\nLoadReShade=false\r\n[PLUGINS]\r\n  LoadReshade = false ; keep\r\n[Last]\r\nValue=42\r\n'
    ini.write_bytes(before)
    assert '上次安装备份' in keep()
    assert ini.read_bytes()==before.replace(b'= false ;',b'= true\r\n;') and digest(rs)==digest(std)
    restore()
    assert digest(dx)==digest(std) and not rs.exists()
    dx.unlink()
    run('offline')
    assert not enabled()
    shutil.copyfile(full,d11)
    ini.write_bytes(b'[Plugins]\nLoadReShade=false\nLoadReShade=true\n')
    keep(fail=True)
    assert d11.exists() and not rs.exists()
    ini.write_bytes(b'[Other]\nTest=123\n')
    # Force a collision after configuration staging and verify transaction rollback.
    run_dir=store/(store/'active.txt').read_text()
    blocker=run_dir/'before/d3d11.dll'
    blocker.parent.mkdir(exist_ok=True)
    blocker.write_bytes(b'existing backup')
    prev=ini.read_bytes()
    keep(fail=True)
    assert ini.read_bytes()==prev and digest(d11)==digest(full) and not rs.exists()
    assert blocker.read_bytes()==b'existing backup' and not (run_dir/'ReShade-copy.sha256').exists()
    blocker.unlink()
    keep()
    assert enabled() and digest(rs)==digest(full) and not d11.exists()
    restore()
    assert digest(d11)==digest(full) and not rs.exists()
    d11.unlink()
    # Simulate an installation without an installer receipt.
    run('offline')
    (store/'active.txt').rename(t/'old-record')
    shutil.copyfile(full,dx)
    keep()
    assert enabled() and not dx.exists()
    with ini.open('ab') as f:f.write(b'\r\nUserSetting=unchanged\r\n')
    restore()
    assert not enabled() and digest(dx)==digest(full) and not rs.exists()
    assert b'UserSetting=unchanged' in ini.read_bytes() and (g/'winmm.dll').exists()
    print('PASS install, upgrade, legacy backup, conflict, disable, cancel, restore and manual install',flush=True)

if __name__=='__main__':
    with tempfile.TemporaryDirectory(dir=base/'.build',prefix='rs-setup-') as folder:
        try:test(Path(folder))
        finally:time.sleep(2)
