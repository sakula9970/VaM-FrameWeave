# FrameWeave · v0.3.1 预览版

为 **VaM 1.22 桌面模式**开发的中文图形插件。按 **F10** 打开控制中心，分别设置超分辨率、帧生成和神经渲染（NR）。想保留原生分辨率时，可以只开插帧。调人物光影时，可以把面板收成窄侧栏，按住按钮对照原图。

**[下载 Windows x64 安装包](https://github.com/sakula9970/VaM-FrameWeave/releases/download/v0.3.1-preview/FrameWeave-0.3.1-preview-Win64.zip)**　·　[中文安装教程](https://github.com/sakula9970/VaM-FrameWeave/releases/download/v0.3.1-preview/FrameWeave-0.3.1-preview-Guide-zh-CN.html)　·　[SHA-256](https://github.com/sakula9970/VaM-FrameWeave/releases/download/v0.3.1-preview/FrameWeave-0.3.1-preview-Win64.zip.sha256)　·　[版本更新](https://github.com/sakula9970/VaM-FrameWeave/releases/tag/v0.3.1-preview)

已有完整安装的用户，退出 VaM 后运行新版 **Setup.exe**，选 **6** 即可保留配置升级。通用运行库沿用上一版。可选的旧版 NR 需要本机已有的 [VamDlssNr 1.0.3 组件](docs/nr-guide.md#本地组件)。

![FrameWeave v0.3.0 控制中心，DLSS-G 3× 下的输出帧率、基础帧 1% Low 与整卡显存占用](release/Panel.png)

图为 v0.3.0 的 DX11 实机界面，v0.3.1 沿用相同布局。帧率仅用于展示读数位置，人物场景的表现取决于显卡、场景和渲染设置。

## v0.3.1 新增旧版 NR 本地导入

1. 退出 VaM，打开新版 **Setup.exe** 选 **10**，选中游戏的 **VaM.exe**。
2. 选择自己已有的 **VamDlssNr-1.0.3.7z**，或者解压后选 **VamDlssNrPlugin.dll**。安装器离线校验引擎、模型、人物跟踪和分区资源，只补齐缺少的文件。
3. 启动游戏，按 **F10 → 神经渲染 → 旧版 NR**。无需同时运行旧插件。

公开安装包不含 VamDlssNr 付费文件。旧版 NR 已正常工作的用户无需重新导入。在线升级不会替换旧版 Setup.exe，使用选项 10 请下载本版安装包。

## 控制中心与画面调节

- **常用设置放在一页。** 在控制中心切换开关、画质档位、倍率和风格。点左侧导航进入详细设置，底部可查看待应用的更改。面板记住上次访问的页面，支持缩放和关闭动效。
- **分开看输出帧率和基础帧率。** 控制中心统计包含生成帧的 DXGI 呈现次数，同时显示基础帧 1% Low 和整卡显存。性能监控页保留 Unity 基础 FPS、帧时间曲线和 GPU 分段耗时。
- **旧版 NR 兼容模式。** 保留标准、自然、电影三种风格、六区调节和超分前后处理。新版 NVIDIA NR 另有写实、动漫、电影、仿旧版预设，支持保存和分享 6 组自定义参数。

## 界面预览

<details>
<summary>超分辨率与帧生成 · 画质档位、模型和倍率</summary>

两项分别选择 DLSS、FSR 或 XeSS。DLSS 超分支持自动、K、L、M。DLSS 帧生成支持 A 标准、B 画质优先、C 性能优先。可用倍率取决于显卡、驱动和运行库。

![超分辨率设置，画质档位、模型预设与 INT8 加速](docs/images/super-resolution.png)

![帧生成设置，倍率、模型预设与 UI 分离](docs/images/frame-generation.png)

</details>

<details>
<summary>神经渲染 · 新版调色、旧版 NR 和窄侧栏</summary>

新版可调皮肤、环境、光影与色彩。点击滑杆旁的数字直接输入，按住「按住看原图」对比，点问号查看当前页的说明。

![NVIDIA NR 风格调节](docs/images/nr-style.png)

旧版从本地读取匹配的组件和配置。选择「旧版 NR」后可调画面混合、局部色调、局部结构与处理次数。新旧参数分开保存。

![旧版 NR 的风格和混合参数](docs/images/legacy-nr.png)

| 超分前后处理 | 窄侧栏调节人物分区 |
| --- | --- |
| ![旧版 NR 的处理顺序](docs/images/legacy-order.png) | ![窄侧栏调节头部与头发](docs/images/nr-sidebar.png) |

[查看 NR 设置指南和本地组件要求](docs/nr-guide.md)

</details>

<details>
<summary>性能监控 · 如何判断插帧是否生效</summary>

在场景载入完成后保持游戏在前台，点击「开始监控」。控制中心读取最近约 2 秒的输出计数，性能监控页显示基础 FPS。启动时未开插帧，控制中心会标明「Unity · 未插帧」。

![与控制中心同一轮的性能监控页面，显示 Unity 基础帧率、帧间隔、GPU 占用和实测入口](docs/images/monitor.png)

DXGI 计数包含 Windows 后续可能丢弃的帧。若要核对显示事件率、丢弃率和显示间隔 P99，点击「实测 30 秒」。只有这一步会启动安装包内的 Intel PresentMon 并请求 Windows 授权。停止监控前可导出 TXT 报告。

[监控使用指南](docs/performance-monitor.md) · [帧率术语](GLOSSARY.md) · [历史性能对照](docs/benchmarks.md)

</details>

## 安装

1. 准备好 Windows 10/11 x64、.NET Framework 4.8、VaM 1.22 和 BepInEx 5 x64。用桌面模式启动一次，确认能正常运行，再保存场景并退出。
2. 下载对应版本的 Windows x64 安装包。安装器未签名，建议先运行 `Get-FileHash .\FrameWeave-0.3.1-preview-Win64.zip`，核对同名 `.sha256` 文件。GitHub 自动生成的 Source code 压缩包用于编译。
3. 先备份 BepInEx、VaM_Data 下的 Plugins、游戏根目录的图形代理 DLL、OptiScaler 和 dlssg_sm86 文件夹及同名 INI。已有其他画质补丁时请先确认兼容性。
4. 把 ZIP 解压到游戏目录外的可写目录，打开“使用教程.html”，阅读依赖说明。运行 `Setup.exe`，RTX 选择 1，通用 FSR 选择 2，需要 Radeon 实验组件才选 3。选中游戏目录下的 `VaM.exe`，核对路径后输入 Y。
5. 首次安装需从 GitHub 下载约 1.55 GB 运行库，AMD 实验组件另需约 202 MB。离线安装可将[对应的原版 ZIP](THIRD_PARTY.md) 按原名放到安装器旁的 `Cache` 文件夹，安装器会逐包核对 SHA-256。

**升级与离线安装**　已安装的用户可运行新版安装器，选 5 检查 GitHub 更新，或选 6 直接使用本地安装包升级。如需镜像，请下载本版 ZIP，运行新安装器，先选 7 再选 5。镜像仅用于下载公开文件。若无法访问 GitHub API，安装器会使用本地版本。首次离线安装需要运行库缓存。部分环境下安装器可能无法写入游戏目录，出现访问被拒绝时请检查目录权限。

**卸载与恢复**　退出 VaM，重新运行同一版本的安装器，选择 4 并指定原来的 VaM.exe。请保留 `PluginBackups/FrameWeave/Installer220` 中的备份和记录。仅删除面板 DLL 会留下图形代理。

## 第一次使用

首次安装时所有效果默认关闭。推荐先用桌面 DX11。右上角显示游戏图形接口，左下角显示显卡、分辨率和渲染路径。需要跨接口处理时会自动桥接至 DX12。VR 模式会暂停桌面渲染。原生 DX12 适配暂缓，本版未复测。

| 目标 | 操作 |
| --- | --- |
| 只开插帧 | 关闭超分，打开帧生成，从 2× 开始。若启动游戏时帧生成关闭，点「应用并保存」后重启 VaM。 |
| 切换倍率 | DX11 启动时已加载 DLSS-G，可暂停、恢复或切换支持的 2×、3×、4×。更换引擎或 A/B/C 预设需保存并重启。FSR 插帧限 2×。 |
| 看清发丝 | 尝试 DLSS 的「原生细节」。它保留全分辨率并暂停抖动与 RCAS。直接关闭超分时仍可单独开 RCAS，建议从 30% 开始。 |
| 调人物光影 | 在「神经渲染」中选择适配器。新版 NVIDIA NR 支持实时调整风格、模型、处理次数和计算比例。旧版 NR 支持实时切换超分前后处理。 |
| 使用实验选项 | DLSS 超分 INT8 仅供 RTX 20/30 尝试。RX 6000 及以上可尝试 [FSR 4 超分](docs/live-preview.md)，Radeon 实机效果待验证。 |

**快捷键**　打开系统设置 → 快捷键，可录制主键与 Ctrl、Shift、Alt 的组合，也可以一键使用 Ctrl + F8、Shift + F9 或恢复 F10。录制后点“确认使用”，按 Esc 取消。快捷键单独保存，即时生效。默认 F10 与 OFXR 冲突时，按 Ctrl + Shift + F8 直达改键页。忘记快捷键可退出游戏后在 BepInEx/config/local.vam.frameweave.cfg 的 [Panel] 下将 Shortcut 改为 F10。

[本版说明](docs/release-v0.3.1-preview.md) · [开发方向与验收标准](docs/roadmap.md) · [第三方组件](THIRD_PARTY.md)

## 兼容性与反馈

**ReShade**　桌面 DX11 安装或升级时，检测到可信的 ReShade 可选 1，通过 OptiScaler 加载原 DLL 的副本。选 2 停用或选 0 取消。请备份原文件并保留安装记录。选 4 恢复原加载方式。使用 ReShade 时实验性 UI 分离会回退。第三方扩展、深度滤镜和汉化版请单独验证。详见[兼容说明](backend/README.md)。

RTX 4070 SUPER 已验证 DLSS B/C 的 2×、3×、4×。RTX 40 多帧依赖第三方补丁。FSR、XeSS 的实际显示倍率及 AMD 神经渲染仍需更多设备验证。DX11 首次启用超分时曾在场景加载前出现一次颜色与深度尺寸不一致的提示。测试用的 DX12 发丝修复不包含在本项目中。

反馈时请注明插件版本、GPU、驱动、分辨率、图形接口、引擎与预设，附必要的日志片段即可。分享前请遮掉个人目录和其他私密信息。

## 从源码构建

使用 PowerShell 7、.NET Framework 4.8 的 C# 编译器、Zig 0.13.0 和 Python 3.11 或更高版本。自行准备已安装 BepInEx 的 VaM 游戏目录。先按[后端构建说明](backend/README.md)生成集成后端。脚本只从游戏目录读取编译所需的程序集。

```powershell
.\build.ps1 -VamRoot 'D:\Games\VaM' -Zig 'D:\Tools\zig\zig.exe'
```

构建时会从 Intel 官方 GitHub 发布页获取 PresentMon 2.6.1 x64 并校验 SHA-256。离线构建可用 `-PresentMon` 指定官方命令行程序路径。

构建结果在 `dist/`。如已安装配套的 dlssg_sm86 配置，可运行 `.\test-settings.ps1 -VamRoot 'D:\Games\VaM'` 检查配置读写与图形接口选择。不同编译环境生成的文件哈希可能不同。

### 安装器检查

命令行可用 `Setup.exe scan <VaM目录>` 只读检测。无人值守安装遇到现有 ReShade 代理时，请显式指定 `--reshade keep` 或 `--reshade disable`，例如 `Setup.exe --reshade keep offline <VaM目录>`。仅保留可信的 DLL。版本表在 release/ReShadeVersions.txt，按 ReShade 官网各版安装包内的 ReShade64.dll 计算 SHA-256。未匹配的文件仅参考 64 位 DLL 类型和版本资源，不能据此验证文件来源。

可在构建后运行 `python release/test_reshade.py <官方DLL测试目录> <Cache目录> <v0.2.6安装包ZIP>`。测试使用本地原版运行库和官方 5.9.1.dll、6.9.0_Addon.dll 等样本，Cache 与构建目录需位于同一卷。请预留约 20 GB 测试空间。测试目录自动创建并清理。

## 来源与许可

源自对 VaM DLSS 1.0.3（VamDlssNr）的汉化和重构，现已独立运行。原创代码采用 [GNU GPL v3.0](LICENSE)（GPL-3.0-only）。Unity 接口头文件及第三方运行组件保留各自的许可，详见[第三方说明](THIRD_PARTY.md)。
