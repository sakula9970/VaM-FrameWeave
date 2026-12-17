import hashlib,re,zipfile,base64
from pathlib import Path
here=Path(__file__).resolve().parent
out=here.parent/'dist'
out.mkdir(exist_ok=True)
name='FrameWeave-0.2.2-beta-Win64'
def hash256(b):return hashlib.sha256(b).hexdigest()
src=(here/'Setup.cs').read_text(encoding='utf8')
links=[]
for url,size,digest in re.findall(r'"([^"\n]+/releases/download/[^|]+)\|(\d+)\|([0-9a-f]{64})"',src):
    base,tag,file=url.rsplit('/',2)
    links.append(f'<li><a href="https://github.com/{base.replace("/download","/tag")}/{tag}">{base.split("/")[1]} {tag}</a>　<a href="https://github.com/{url}">{file}</a>　{int(size)/1e6:.1f} MB<br>SHA-256 <code>{digest}</code></li>')
assert len(links)==4
pic=(here/'Panel.png').read_bytes()
guide=(here/'Guide.html').read_text(encoding='utf8').replace('{{PACKAGES}}',''.join(links)).replace('src="Panel.png"','src="data:image/png;base64,'+base64.b64encode(pic).decode()+'"')
(out/'FrameWeave-0.2.2-beta-使用教程.html').write_text(guide,encoding='utf8')
start="""帧织 FrameWeave v0.2.2 测试版 · Windows 64 位
请先解压整个文件夹，打开“使用教程.html”查看图文教程和第三方组件说明。

1. 先安装 BepInEx 5 x64，确认 VaM 1.22 能以桌面模式启动，再退出游戏。
2. 运行 Setup.exe，输入数字并回车，选择游戏目录的 VaM.exe，核对后输入 Y 确认。
   1  NVIDIA RTX，默认选择 DLSS
   2  通用，默认选择 FSR
   3  通用加 AMD 实验组件
   4  卸载并恢复原有图形组件和配置
3. 首次联网获取并校验约 1.55 GB 运行库。离线模式请将上游原版 ZIP 放进 Setup.exe 旁的 Cache 文件夹。
4. 启动 VaM 后按 F10。首次超分默认关闭。先开启超分，再尝试帧生成，保存配置并重启游戏。

安装前会备份同名文件及旧版 VamDlssNr。请保留 PluginBackups 下的安装记录。
切勿把安装包直接放进 BepInEx 插件目录。请保留原始分发 ZIP，分享时不要包含 Cache、游戏文件或个人设置。
"""
files={'先读我.txt':start.replace('\n','\r\n').encode('utf-8-sig'),'使用教程.html':guide.encode(),'Setup.exe':(here/'work/Setup.exe').read_bytes(),'Source/Setup.cs':src.encode('utf-8-sig')}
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
