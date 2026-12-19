# 帧织 FrameWeave · v0.2.6 预览版

为 VaM 1.22 桌面模式开发的中文图形插件。按 **F10** 切换面板，分别设置超分、帧生成、RCAS 锐化和神经渲染。插件会识别 DX11 / DX12，面板顶部显示当前渲染路径。

**[更新说明](docs/release-v0.2.6-preview.md)**　桌面 DX11 下可单独使用帧生成或 NVIDIA 神经渲染。新增原生细节、NR 实时调校和实验性 UI 分离，改进相机后处理与 ReShade 兼容性。详见[预览版说明](docs/live-preview.md)。

**[下载 Windows x64 预览版](https://github.com/sakula9970/VaM-FrameWeave/releases/tag/v0.2.6-preview)**　·　[性能对照](docs/benchmarks.md)　·　[第三方组件](THIRD_PARTY.md)

![帧织面板，示例为 DX11 桥接到 DX12](release/Panel.png)

## 安装

1. 准备好 Windows 10/11 x64、.NET Framework 4.8、VaM 1.22 和 BepInEx 5 x64。用桌面模式启动一次，确认能正常运行，再保存场景并退出。
2. 下载 Release 里的 **FrameWeave-0.2.6-preview-Win64.zip**。安装器未签名，建议先运行 `Get-FileHash .\FrameWeave-0.2.6-preview-Win64.zip`，核对同名 `.sha256` 文件。GitHub 自动生成的 Source code 压缩包用于编译。
3. 先备份 BepInEx、VaM_Data 下的 Plugins、游戏根目录的图形代理 DLL、OptiScaler 和 dlssg_sm86 文件夹及同名 INI。已有其他画质补丁时请先确认兼容性。
4. 把 ZIP 解压到游戏目录外的可写目录，打开“使用教程.html”，阅读依赖说明。运行 `Setup.exe`，RTX 选择 1，通用 FSR 选择 2，需要 Radeon 实验组件才选 3。选中游戏目录下的 `VaM.exe`，核对路径后输入 Y。
5. 首次安装需从 GitHub 下载约 1.55 GB 运行库，AMD 实验组件另需约 202 MB。离线安装可将[对应的原版 ZIP](THIRD_PARTY.md) 按原名放到安装器旁的 `Cache` 文件夹，安装器会逐包核对 SHA-256。

**升级与离线安装**　已安装的用户可运行新版安装器，选 5 检查 GitHub 更新，或选 6 直接使用本地安装包升级。如需镜像，请下载本版 ZIP，运行新安装器，先选 7 再选 5。镜像仅用于下载公开文件。若无法访问 GitHub API，安装器会使用本地版本。首次离线安装需要运行库缓存。部分环境下安装器可能无法写入游戏目录，出现访问被拒绝时请检查目录权限。

**卸载与恢复**　退出 VaM，重新运行同一版本的安装器，选择 4 并指定原来的 VaM.exe。请保留 `PluginBackups/FrameWeave/Installer220` 中的备份和记录。仅删除面板 DLL 会留下图形代理。

## 第一次使用

首次安装所有效果默认关闭。桌面 DX11 下按 F10，可单独开启帧生成，超分可以保持关闭。若启动游戏时关闭了帧生成，开启后需要保存并重启。DX11 启动时已开启 DLSS 帧生成，可实时暂停、恢复或切换 2×、3×、4×。更换 A/B/C 预设或引擎仍需重启。保持窗口在前台观察插帧采样。

| 功能 | 使用建议 |
| --- | --- |
| 超分辨率 | DLSS、FSR、XeSS 可单独选择。DLSS 模型可选自动、K、L、M。 |
| 帧生成 | DLSS 可选 A 标准、B 画质优先、C 性能优先。从 2× 开始试，再比较 3× 和 4×。FSR 插帧限 2×。 |
| RCAS | 可独立开启。从 30% 开始试，出现白边就调低。 |
| 神经渲染 | “DLSS 5 风格”为第三方图像处理功能，提供写实、动漫和电影预设。Radeon 路径仍在实验中。 |
| DLSS 超分 INT8 | 仅为 RTX 20/30 提供实验选项。RTX 40 保持关闭。 |

**桌面 DX11 独立开关**　桌面 DX11 下，超分、帧生成、NVIDIA NR 可以分别开启或组合使用。关闭超分不会关闭插帧或 NR，也不会在后台运行 DLAA。保留原生分辨率时仍有深度、运动矢量与纹理复制开销。RTX 30、40、50 系列可在 F10 → 高级设置 → 图像设置中选择 NVIDIA 或关闭，当前场景就会切换 NR。首次启用需要加载模型。切换写实、动漫、电影及调整皮肤、光影滑块时可直接看效果。选择“应用并保存”保留设置，选择“重新读取”恢复磁盘上的参数。“性能与模型”页仍需重启。AMD 实验路径和旧后端不支持实时预览。

DLSS 画质最右侧的“原生细节”适合近看发丝。此模式保留全分辨率画面，暂停 RCAS 和抖动，可搭配插帧和 NVIDIA NR。直接关闭超分时，RCAS 仍按独立开关工作。

DX11 开启帧生成时会自动桥接至 DX12。DX12 使用原生后端。建议先试 DX11，安装器不会更改游戏启动参数。VR 模式会暂停桌面渲染。

## 兼容性与反馈

**ReShade**　桌面 DX11 建议先备份原 DLL、预设、着色器和扩展。确认是 64 位 ReShade 后，将副本以 `ReShade64.dll` 放在 VaM.exe 旁。安装完成后在 OptiScaler.ini 的 [Plugins] 下设置 `LoadReShade=true` 并重启，避免同时通过 dxgi.dll 或 d3d11.dll 加载。使用 ReShade 时实验性 UI 分离会自动回退。外部扩展请使用匹配的完整 Add-on 版。深度效果和汉化版请单独验证。详见[兼容说明](backend/README.md)。

RTX 4070 SUPER 已验证 DLSS B/C 的 2×、3×、4×。RTX 40 多帧依赖第三方补丁。FSR、XeSS 的实际显示倍率及 AMD 神经渲染仍需更多设备验证。DX11 首次启用超分时曾在场景加载前出现一次颜色与深度尺寸不一致的提示。测试用的 DX12 发丝修复不包含在本项目中。

反馈时请注明插件版本、GPU、驱动、分辨率、图形接口、引擎与预设，附必要的日志片段即可。分享前请遮掉个人目录和其他私密信息。

## 从源码构建

使用 PowerShell 7、.NET Framework 4.8 的 C# 编译器、Zig 0.13.0 和 Python 3.11 或更高版本。自行准备已安装 BepInEx 的 VaM 游戏目录。先按[后端构建说明](backend/README.md)生成集成后端。脚本只从游戏目录读取编译所需的程序集。

```powershell
.\build.ps1 -VamRoot 'D:\Games\VaM' -Zig 'D:\Tools\zig\zig.exe'
```

构建结果在 `dist/`。如已安装配套的 dlssg_sm86 配置，可运行 `.\test-settings.ps1 -VamRoot 'D:\Games\VaM'` 检查配置读写与图形接口选择。不同编译环境生成的文件哈希可能不同。

## 来源与许可

源自对 VaM DLSS 1.0.3（VamDlssNr）的汉化和重构，现已独立运行。原创代码采用 [GNU GPL v3.0](LICENSE)（GPL-3.0-only）。Unity 接口头文件及第三方运行组件保留各自的许可，详见[第三方说明](THIRD_PARTY.md)。
