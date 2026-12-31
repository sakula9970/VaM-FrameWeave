import hashlib,re,zipfile,base64,sys
from pathlib import Path
here=Path(__file__).resolve().parent
out=here.parent/'dist'
local=Path(sys.argv[3]) if len(sys.argv)==4 else None
if len(sys.argv)>4:raise ValueError('Expected backend, PresentMon and optional private source directory')
if local:out=out/'local-only'
out.mkdir(parents=True,exist_ok=True)
name='FrameWeave-0.3.1-preview-Win64'
if local:name=name.replace('-Win64','-LocalOnly-NR103-Win64')
def hash256(b):return hashlib.sha256(b).hexdigest()
src=(here/'Setup.cs').read_text(encoding='utf8')
links=[]
for url,size,digest in re.findall(r'"([^"\n]+/releases/download/[^|]+)\|(\d+)\|([0-9a-f]{64})"',src):
    base,tag,file=url.rsplit('/',2)
    links.append(f'<li><a href="https://github.com/{base.replace("/download","/tag")}/{tag}">{base.split("/")[1]} {tag}</a>　<a href="https://github.com/{url}">{file}</a>　{int(size)/1e6:.1f} MB<br>SHA-256 <code>{digest}</code></li>')
assert len(links)==4
guide=(here/'Guide.html').read_text(encoding='utf8').replace('{{PACKAGES}}',''.join(links))
if local:
    guide=guide.replace('<main>','<main><aside><b>本地内置版，限本人使用，请勿上传。</b>安装或升级时自动补齐 VamDlssNr 1.0.3 四个文件，已安装用户可直接选 10。下文选择本地原包的步骤仅适用于公开版。</aside>')
for image in ('Panel.png','../docs/images/legacy-nr.png','../docs/images/monitor.png'):
    encoded=base64.b64encode((here/image).read_bytes()).decode('ascii')
    guide=guide.replace(f'src="{image}"',f'src="data:image/png;base64,{encoded}"')
if re.search(r'<img\b[^>]*src="(?!data:image/png;base64,)', guide):
    raise RuntimeError('Missing inline illustration in offline guide')
for title in ('使用教程','Guide-zh-CN'):
    (out/f'FrameWeave-0.3.1-preview-{title}.html').write_bytes(guide.encode('utf8'))
start="""FrameWeave v0.3.1 预览版 · Windows 64 位
请先解压整个文件夹，打开“使用教程.html”查看图文教程和第三方组件说明。

1. 先安装 BepInEx 5 x64，确认 VaM 1.22 能以桌面模式启动，再退出游戏。
2. 运行 Setup.exe，输入数字并回车，选择游戏目录的 VaM.exe，核对后输入 Y 确认。
   1  NVIDIA RTX，默认选择 DLSS
   2  通用，默认选择 FSR
   3  通用加 AMD 实验组件
   4  卸载并恢复原有图形组件和配置
   5  检查 GitHub 更新并安装或升级，已安装用户保留配置
   6  离线安装或升级，只用本地文件。新装需准备运行库缓存。
   7  可选镜像或 HTTP 代理。回车使用第三方 gh-proxy.com，或输入自己的地址，再选 5 更新或选 1、2、3 安装。
   8  仅检测 ReShade，不写入游戏目录
   9  独立 GPU 自检，无需启动游戏
   10  从本地导入 VamDlssNr 1.0.3。先安装 FrameWeave，再选择原版 7z 或解压后的 VamDlssNrPlugin.dll。
镜像只负责传输文件，版本和更新包校验值仍由 GitHub API 提供。无法检查版本时使用当前安装包。
安装或升级时发现 ReShade，请核对来源，选 1 保留、2 停用或 0 取消。旧安装器在线更新不会替换安装器自身，请使用本版 Setup.exe。未知 dxgi.dll 只能备份停用或取消。请勿删除 PluginBackups。
RX 6000 及更新显卡可以选通用版，在 F10 中选择 FSR 4 实验模式，保存重启。
3. 首次联网获取并校验约 1.55 GB 运行库。离线模式请将上游原版 ZIP 放进 Setup.exe 旁的 Cache 文件夹。
4. 已内置实时倍率、启动恢复和 Win10 兼容处理。启动 VaM 后默认按 F10。若与 OFXR 冲突，默认设置下按 Ctrl + Shift + F8 可直接改键。首次超分默认关闭。桌面 DX11 下可单独开启帧生成或 NVIDIA 神经渲染，点击“应用并保存”，按面板提示重启游戏。

选 9 独立检测默认 DX11 设备、DLSS 和 NVIDIA NR，无需启动游戏。使用已安装文件或 Cache 内的配套依赖，不检测帧生成。
本版安装器已内置 Intel PresentMon 2.6.1 x64 和许可。已安装用户用本版 Setup.exe 选 6 即可补装，原依赖包不变。
F10 → 性能监控 → 开始监控。仅点击「实测 30 秒」时启动 PresentMon 并请求管理员权限。详见性能监控指南.txt。

系统设置中可选择渲染相机、录制快捷键。在“神经渲染”中可对比画面与分享预设。可选的旧版 NR 需本机已有 VamDlssNr 1.0.3 匹配组件，详见 DLSS-NR设置指南.txt。

安装时遇到占用会自动重试。按提示关闭相关程序，输入 R 再试。若本版替换文件时意外中断，请保留 PluginBackups 和 .fw- 暂存目录，重新选择相同的游戏目录并按提示输入 R 恢复。恢复完成后再安装。\n安装前会备份同名文件及旧版 VamDlssNr。请保留 PluginBackups 下的安装记录。
切勿把安装包直接放进 BepInEx 插件目录。请保留原始分发 ZIP，分享时不要包含 Cache、游戏文件或个人设置。
"""
build=here.parent/'.build'
setup=here/'work'/('local-only' if local else '')/'Setup.exe'
if local:
    start='本地内置版，仅供本人使用，请勿上传。\n安装或升级自动补齐旧版 NR 全部 4 个组件，保留原设置。已安装 FrameWeave 的用户可直接选 10 补齐组件。\n\n'+start
    start=start.replace('从本地导入 VamDlssNr 1.0.3。先安装 FrameWeave，再选择原版 7z 或解压后的 VamDlssNrPlugin.dll。','从安装器补齐旧版 NR，无需选择原包。')
    start=start.replace('可选的旧版 NR 需本机已有 VamDlssNr 1.0.3 匹配组件','已内置 VamDlssNr 1.0.3 匹配组件')
    start=start.replace('请保留原始分发 ZIP，分享时不要包含 Cache、游戏文件或个人设置。','本地内置版请勿分享。')
files={'先读我.txt':start.replace('\n','\r\n').encode('utf-8-sig'),'使用教程.html':guide.encode(),'Setup.exe':setup.read_bytes()}
if local:
    pins=(here.parent/'LegacyFiles.cs').read_text(encoding='utf8')
    for i,(key,file) in enumerate([('Bundle','vamdlssnr'),('Tracker','VamDlssNrPlugin.dll'),('Model','ngx/nvngx_dlssnr.dll'),('Engine','nvngx.dll/VamDlssNr.dll')]):
        data=(local/file).read_bytes()
        if f'{key}Hash="{hash256(data).upper()}"' not in pins or data not in files['Setup.exe']:
            raise RuntimeError('Missing or invalid local component: '+file)
elif b'LegacyNR.0' in files['Setup.exe'] or len(files['Setup.exe'])>64*1024*1024:
    raise RuntimeError('Unexpected resources in public installer')
nr_guide=(here.parent/'docs/nr-guide.md').read_text(encoding='utf8')
nr_txt=re.sub(r'^#{1,2} ','',nr_guide.replace('**',''),flags=re.M).replace('\n','\r\n').encode('utf-8-sig')
files['DLSS-NR设置指南.txt']=nr_txt
(out/'DLSS-NR设置指南.txt').write_bytes(nr_txt)
monitor=(here.parent/'docs/performance-monitor.md').read_text(encoding='utf8')
files['性能监控指南.txt']=re.sub(r'^#{1,2} ','',monitor,flags=re.M).replace('\n','\r\n').encode('utf-8-sig')
for pattern in ('release/LegacyImport.cs','release/test_legacy_import.py','docs/release-v0.3.0-preview.md','docs/performance-monitor.md','docs/presentation.md','tests/MonitorTests.cs','release/PresentMon-LICENSE.txt','backend/*.h','backend/*.py','backend/*.cpp','backend/*.md','*.cs','*.h','native.cpp',
                'LICENSE','THIRD_PARTY.md','README.md','GLOSSARY.md','docs/roadmap.md','docs/adr/*.md','docs/images/*.png','docs/release-v0.2.9-preview.md','OptiScaler.ini','build.ps1','test-settings.ps1',
                'release/Setup.cs','release/GpuCheck.cs','release/GpuProbe.cpp','release/ProbeNR.sha256','release/Updates.cs','release/ReShade.cs','release/InstallIO.cs','release/test_install_io.py','release/test_presentmon.py','release/ReShadeVersions.txt','release/VerifyUpdate.cs','release/test_reshade.py','release/package.py','release/Guide.html','release/Panel.png','docs/nr-guide.md','docs/live-preview.md','docs/camera-follow.md','docs/release-v0.3.1-preview.md','docs/benchmarks.md'):
    for path in here.parent.glob(pattern):
        files['Source/'+path.relative_to(here.parent).as_posix()]=path.read_bytes()
# Fixed update layout for installers that already have the v1 dependencies.
backend=Path(sys.argv[1]) if len(sys.argv)>1 else build/'LiveBackend/OptiScaler.dll'
present=Path(sys.argv[2]) if len(sys.argv)>2 else build/'PresentMon.exe'
if hash256(present.read_bytes()) not in (here/'Updates.cs').read_text(encoding='utf8'):
    raise RuntimeError('Unrecognized PresentMon CLI')
for label,path in [('PresentMon.exe',present),('PresentMon-LICENSE.txt',here/'PresentMon-LICENSE.txt'),('FrameWeave.dll',build/'FrameWeave.dll'),('WeaveDX.dll',build/'WeaveDX.dll'),('FrameWeaveBackend.dll',backend)]:
    data=path.read_bytes()
    if data not in files['Setup.exe']:raise RuntimeError('Stale installer resource: '+label)
    files['Payload/v1/'+label]=data
files['SHA256SUMS.txt']=''.join(hash256(data)+'  '+file+'\r\n' for file,data in files.items()).encode()
zip_path=out/(name+'.zip')
with zipfile.ZipFile(zip_path,'w',zipfile.ZIP_DEFLATED,compresslevel=9) as z:
    for file,data in files.items():z.writestr(name+'/'+file,data)
with zipfile.ZipFile(zip_path) as z:
    assert not z.testzip()
    for file,data in files.items():
        assert z.read(name+'/'+file)==data
        assert not re.search(rb'[A-Za-z]:\\Users\\',data,re.I)
digest=hash256(zip_path.read_bytes())
(out/(name+'.zip.sha256')).write_text(digest+'  '+zip_path.name+'\n')
print(zip_path,zip_path.stat().st_size,digest)
