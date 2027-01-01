# 第三方组件与许可

FrameWeave 原创代码使用 GPL-3.0-only。下列第三方内容按各自条款使用。大型运行库由安装器从发布方下载原版 ZIP，并按 [Setup.cs](release/Setup.cs) 中列出的 SHA-256 校验。安装前请阅读对应项目的许可、发布说明和第三方声明。

| 项目 | 版本和下载文件 | 用途 |
| --- | --- | --- |
| [OptiScaler NR](https://github.com/wilsjo2/OptiScaler-DLSSNR-PreSR-Multipass/releases/tag/v0.10.3.3) | OptiScaler-NR-v0.10.3.3.zip | 图形后端、超分、帧生成与神经渲染 |
| [NVIDIA Streamline](https://github.com/NVIDIA-RTX/Streamline/releases/tag/v2.14.16) | streamline-sdk-v2.14.16.zip | DLSS 帧生成和运行状态 |
| [dlssg_for_sm86](https://github.com/sdli1995/dlssg_for_sm86/releases/tag/0.4.3-bugfix2) | dlssg-release-0.4.3-bugfix2-x64.zip | 多帧生成适配和可选 INT8 加速 |
| [AMDLSS5](https://github.com/Wehaveall/AMDLSS5/releases/tag/v2.5.0) | AMDLSS5-2.5.0.zip | 仅安装器选项 3 使用的 Radeon 实验组件 |

安装器默认安装 [FakeMichau/dlssg-to-xefg Build 37](https://github.com/FakeMichau/dlssg-to-xefg/releases/tag/build-37) 的原版 DLL 及 GPL-3.0 许可，位置为 OptiScaler/custom/dlssg-to-xefg。安装包内 Source/ThirdParty 随附 [对应源码](https://github.com/FakeMichau/dlssg-to-xefg/tree/5ce02161d077cecb043b6e3ad1a4838216dab55f) 和许可，外部子模块按上游 .gitmodules 获取。自动倍率由 FrameWeave 控制。

安装器另内置 [Intel PresentMon 2.6.1 x64 命令行版](https://github.com/GameTechDev/PresentMon/releases/tag/v2.6.1)，用于按需实测 Windows 显示事件。程序保留原始 Intel 签名，随附 [MIT 许可](release/PresentMon-LICENSE.txt)。安装器将两者一同放入插件目录。

Unity Native Plugin API 的 IUnityGraphics.h、IUnityInterface.h 和 UnityGraphicsD3D12.h 保留 Unity Technologies ApS 的版权及 [Unity Companion License](https://unity.com/legal/licenses/unity-companion-license) 声明。仅供依赖 Unity 的项目按该许可使用。

[BepInEx](https://github.com/BepInEx/BepInEx) 和 VaM 的程序集由使用者自行提供。仓库不包含游戏程序、模型权重、授权信息或第三方运行库。各厂商商标归其权利人所有。

0.3.3 预览版安装器内置基于 OptiScaler NR v0.10.3.3 源码编译的修改版游戏后端 winmm.dll。上游采用 GPL v3。修改包括启动保护、Win10 兼容、Streamline 初始化保护、DLSS-G 和 XeSS 实时倍率、暂停后回收共享输入、原生分辨率输入、NR 实时控制、画面对比和工作尺寸查询、UI 分离与 ReShade 兼容处理。详见 [修改与构建说明](backend/README.md)。上游原始压缩包继续提供配套运行库。

## 可选的 OpenXR 转接

`openxr/build.ps1` 单独准备 [OpenComposite 1.0.1539](https://gitlab.com/znixian/OpenOVR/-/tree/a27e7e6a64bdcd1eff6b7fba1ea2ea34bcf1273d) 的原版 x64 构建及上游许可文件。OpenComposite 采用 GPL-3.0-or-later。FrameWeave 的显式层使用 [Khronos OpenXR SDK 1.1.67](https://github.com/KhronosGroup/OpenXR-SDK/tree/release-1.1.67) 头文件（Apache-2.0 或 MIT）。下载及校验在独立构建步骤中完成。主安装器不含此组件。独立 OpenXR 选装包在 Source/ThirdParty 中附有 OpenComposite 对应版本源码、固定版本的子模块源码和 Khronos 头文件，许可证随包提供。

## 可选的 VamDlssNr 兼容组件

旧版 NR 支持 [VaM DLSS Suite](https://hub.virtamate.com/resources/vam-dlss-suite-upscaling-neural-rendering-frame-gen.69122/) 的 VamDlssNr 1.0.3 构建 1B41E01D。四个文件由用户自行提供，遵循各自原有许可。GitHub 公开安装器仅提供本地导入，校验值见 [LegacyFiles.cs](LegacyFiles.cs)。请勿将这些文件或内置这些文件的个人安装包上传到公开仓库。
