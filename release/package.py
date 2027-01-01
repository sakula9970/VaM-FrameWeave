import hashlib,re,zipfile,base64,sys
from pathlib import Path
here=Path(__file__).resolve().parent
out=here.parent/'dist'
local=Path(sys.argv[3]) if len(sys.argv)==4 else None
if len(sys.argv)>4:raise ValueError('Expected backend, PresentMon and optional private source directory')
if local:out=out/'local-only'
out.mkdir(parents=True,exist_ok=True)
name='FrameWeave-0.3.3-preview-Win64'
if local:name=name.replace('-Win64','-LocalOnly-NR103-Win64')
def hash256(b):return hashlib.sha256(b).hexdigest()
src=(here/'Setup.cs').read_text(encoding='utf8')
links=[]
for url,size,digest in re.findall(r'"([^"\n]+/releases/download/[^|]+)\|(\d+)\|([0-9a-f]{64})"',src):
    base,tag,file=url.rsplit('/',2)
    links.append(f'<li><a href="https://github.com/{base.replace("/download","/tag")}/{tag}">{base.split("/")[1]} {tag}</a>　<a href="https://github.com/{url}">{file}</a>　{int(size)/1e6:.1f} MB<br>SHA-256 <code>{digest}</code></li>')
assert len(links)==4
guide_dir=here/'local-guide' if local else here
guide=(guide_dir/'Guide.html').read_text(encoding='utf8').replace('{{PACKAGES}}',''.join(links))
images=('style.png','regions.png','order.png') if local else ('Panel.png','../docs/images/legacy-nr.png','../docs/images/monitor.png')
for image in images:
    encoded=base64.b64encode((guide_dir/image).read_bytes()).decode('ascii')
    guide=guide.replace(f'src="{image}"',f'src="data:image/png;base64,{encoded}"')
if re.search(r'<img\b[^>]*src="(?!data:image/png;base64,)', guide):
    raise RuntimeError('Missing inline illustration in offline guide')
for title in ('使用教程','Guide-zh-CN'):
    (out/f'FrameWeave-0.3.3-preview-{title}.html').write_bytes(guide.encode('utf8'))
start="""FrameWeave v0.3.3 预览版 · Windows 64 位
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
    start=(guide_dir/'Start.txt').read_text(encoding='utf8')
start+="\nXeSS 增强帧生成（实验）\n新版 Setup.exe 默认安装 dlssg-to-xefg Build 37，保留已有帧生成引擎。已有完整安装可运行新版安装器选 6，沿用原依赖包。旧安装器的在线更新不会补装此组件。\n选择 F10 → 帧生成 → XeSS → XeSS 后端 → 增强 · 实验，打开帧生成，点击“应用并保存”并重启 VaM。回到“原版”或切换其他引擎也要重启。\n启动时已加载 XeSS 帧生成，原版和增强版都可以用总开关暂停或恢复。选择倍率后点“应用并保存”，让 VaM 保持前台，等面板确认输出。原版按运行库上限开放档位，增强版最高可选 6×。在关闭状态退出游戏，下次再开启仍需重启。\n增强版支持在固定倍率和自动倍率之间切换。自动模式按基础帧率在 2× 到 4× 之间调节，目标可选 90、120、144、165 或 240 FPS。目标值不限制帧率，也不保证达到。\n桌面 DX11 使用 DX12 桥接。增强模式会停用 SM86 和 DLSS INT8。AMD、Intel 显卡尚待实机验证。\n"
start+="\n限制帧率与恢复原生直出\n桌面 DX11 下，按 F10 → 帧生成，选择「目标输出帧率」，再打开「动态基础帧限制」。默认关闭。固定倍率确认后，目标 120 FPS 配合 3× 插帧会把游戏基础帧上限设为 40 FPS。垂直同步或 XeSS 自动倍率开启时暂停限帧。\n想恢复原生直出，关闭超分、帧生成、NR，再关闭 RCAS 或「超分关闭时也锐化」。等暂停确认后，在「桌面输出相机」页查看「原生直出 · 未采集画面」。暂停插帧会保留呈现链。要对照未加载插帧的性能，请关闭插帧、保存并重启 VaM。\n"
vr_guide=(here.parent/'docs/legacy-vr.md').read_text(encoding='utf8')
if local:
    vr_guide=vr_guide.replace('缺少组件时退出 VaM，用安装器选 10 导入自己的文件。','内置版已提供组件，缺少时退出 VaM，用本版安装器选 10 补齐。')
    vr_guide=re.sub(r'\[OpenXR 选装包\]\([^)]+\)', 'OpenXR 选装包（见本包的「选装」目录）',vr_guide)
start+="\n旧版 NR 双眼模式（实验）\n"+('内置版已包含旧版组件。' if local else '先用安装器选 10 导入自己的 VamDlssNr 1.0.3。')+'DX11、RTX 30 / 40 / 50、单通道双宽画面。按 F10 → 系统设置 → 界面，打开「旧版 NR · VR（实验）」。开关单独保存，默认关闭。先试标准风格、处理 1 次。进入 VR 后按 Ctrl + F9 切换，观察左右眼计数是否都在增加。'+"\n"+('OpenXR 选装包在本包「选装」目录。' if local else 'OpenXR 选装包请从同版 GitHub 发布页单独下载。')+'原 OpenVR 入口可以直接用。只有需要 OpenXR 时，才要先启用头显的 64 位 OpenXR 运行时，再把选装包中「复制到VaM目录」里的两个项目放到 VaM.exe 旁。双击 VaM (FrameWeave OpenXR).exe 启动。\nVR 会暂停桌面超分、帧生成和锐化。已通过模拟运行时验证，实体头显、手柄操作和延迟待测。详见「VR与OpenXR指南.txt」。'+"\n"
files={'先读我.txt':start.replace('\n','\r\n').encode('utf-8-sig'),'使用教程.html':guide.encode(),'Setup.exe':setup.read_bytes()}
if local:
    (out/'FrameWeave-0.3.3-preview-内置版安装教程.html').write_bytes(files['使用教程.html'])
    (out/'FrameWeave-0.3.3-preview-内置版快速入门.txt').write_bytes(files['先读我.txt'])
    pins=(here.parent/'LegacyFiles.cs').read_text(encoding='utf8')
    for i,(key,file) in enumerate([('Bundle','vamdlssnr'),('Tracker','VamDlssNrPlugin.dll'),('Model','ngx/nvngx_dlssnr.dll'),('Engine','nvngx.dll/VamDlssNr.dll')]):
        data=(local/file).read_bytes()
        if f'{key}Hash="{hash256(data).upper()}"' not in pins or data not in files['Setup.exe']:
            raise RuntimeError('Missing or invalid local component: '+file)
elif b'LegacyNR.0' in files['Setup.exe'] or len(files['Setup.exe'])>64*1024*1024:
    raise RuntimeError('Unexpected resources in public installer')
# Include the matching source for the unmodified provider embedded in Setup.
xe_source=(build/'dlssg-to-xefg-37-source.zip').read_bytes()
if hash256(xe_source)!='ea7ff0b19222bfbb6bc7549be6811af1879470272be26c50246ef743fa455c13':
    raise RuntimeError('Unrecognized dlssg-to-xefg Build 37 source')
files['Source/ThirdParty/dlssg-to-xefg-37-source.zip']=xe_source
with zipfile.ZipFile(build/'dlssg-to-xefg-37-source.zip') as z:
    if z.testzip() or z.comment!=b'5ce02161d077cecb043b6e3ad1a4838216dab55f':
        raise RuntimeError('Expected original Build 37 source')
    files['Source/ThirdParty/dlssg-to-xefg-LICENSE.txt']=z.read('dlssg-to-xefg-build-37/LICENSE')
if b'dlssg-to-xefg-37.zip' not in files['Setup.exe']:
    raise RuntimeError('Missing XeSS FG provider')
nr_guide=(here.parent/'docs/nr-guide.md').read_text(encoding='utf8')
if local:
    # Keep the shared tuning reference, but use the embedded installer's instructions.
    begin=nr_guide.index('### 本地组件')
    end=nr_guide.index('## 新版 NVIDIA NR',begin)
    nr_guide=nr_guide[:begin]+r"""内置版如何补齐组件

安装或升级会自动补齐 VamDlssNr 1.0.3 的四个组件，无需另装旧插件。
若提示缺少组件，请退出游戏，打开本地内置版 Setup.exe，选 10，再选 VaM.exe。
如果四个组件已通过核验，直接启动游戏即可。文件不匹配时，先备份并移出报错的文件再试。
组件保存在 BepInEx\config\FrameWeave\LegacyNR 下。请勿把它们放回 plugins。

"""+nr_guide[end:]
nr_txt=re.sub(r'^#{1,2} ','',nr_guide.replace('**',''),flags=re.M).replace('\n','\r\n').encode('utf-8-sig')
files['VR与OpenXR指南.txt']=re.sub(r'^#{1,3} ','',vr_guide.replace(chr(96),''),flags=re.M).replace('\n','\r\n').encode('utf-8-sig')
if local:
    optional=out.parent/'FrameWeave-0.3.3-preview-OpenXR-Win64.zip'
    if hash256(optional.read_bytes())!=optional.with_suffix('.zip.sha256').read_text().split()[0]:
        raise RuntimeError('Invalid OpenXR add-on checksum')
    files['选装/'+optional.name]=optional.read_bytes()
files['DLSS-NR设置指南.txt']=nr_txt
(out/'DLSS-NR设置指南.txt').write_bytes(nr_txt)
monitor=(here.parent/'docs/performance-monitor.md').read_text(encoding='utf8')
files['性能监控指南.txt']=re.sub(r'^#{1,2} ','',monitor,flags=re.M).replace('\n','\r\n').encode('utf-8-sig')
for pattern in ('release/LegacyImport.cs','release/test_legacy_import.py','docs/release-v0.3.0-preview.md','docs/performance-monitor.md','docs/presentation.md','tests/MonitorTests.cs','tests/PacingTests.cs','release/PresentMon-LICENSE.txt','backend/*.h','backend/*.py','backend/*.cpp','backend/*.md','*.cs','*.h','native.cpp',
                'LICENSE','THIRD_PARTY.md','README.md','GLOSSARY.md','docs/roadmap.md','docs/adr/*.md','docs/images/*.png','docs/release-v0.2.9-preview.md','OptiScaler.ini','build.ps1','test-settings.ps1',
                'release/Setup.cs','release/GpuCheck.cs','release/GpuProbe.cpp','release/ProbeNR.sha256','release/Updates.cs','release/ReShade.cs','release/InstallIO.cs','release/test_install_io.py','release/test_presentmon.py','release/ReShadeVersions.txt','release/VerifyUpdate.cs','release/test_reshade.py','release/package.py','release/Guide.html','release/Panel.png','docs/nr-guide.md','docs/live-preview.md','docs/camera-follow.md','docs/release-v0.3.1-preview.md','docs/release-v0.3.2-preview.md','docs/release-v0.3.3-preview.md','docs/legacy-vr.md','openxr/README.md','openxr/build.ps1','openxr/FrameWeaveXR.cpp','openxr/FrameWeaveXR.json','openxr/Launcher.cs','openxr/opencomposite.ini','tests/OpenXRTests.cpp','docs/benchmarks.md'):
    for path in here.parent.glob(pattern):
        files['Source/'+path.relative_to(here.parent).as_posix()]=path.read_bytes()
if local:
    for file in ('Guide.html','Start.txt',*images):
        files['Source/release/local-guide/'+file]=(guide_dir/file).read_bytes()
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
