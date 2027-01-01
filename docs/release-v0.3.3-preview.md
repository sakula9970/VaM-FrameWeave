# FrameWeave v0.3.3 预览版

## 旧版 NR 可以在 VR 里用了（实验）

- **双眼独立处理**。支持标准、自然、电影三种风格，保留人物六区和 1～3 次处理。输入不完整时返回原图。
- **单独开关**。按 F10 → 系统设置 → 界面，打开「旧版 NR · VR」。默认关闭，进入 VR 后按 Ctrl + F9 切换。无需开启桌面 NR。
- **OpenXR 选装包**。通过 OpenComposite 启动，只影响本次游戏进程。原有 OpenVR 入口和系统运行时设置保持不变。

## 安装与升级

1. 下载 **FrameWeave-0.3.3-preview-Win64.zip**。已有完整安装的用户退出 VaM，运行新版 Setup.exe 选 6 保留配置升级。通用依赖包沿用 v0.2.5。
2. 旧版 NR 需要 DX11、RTX 30 / 40 / 50 和单通道双宽画面。公开版不包含 VamDlssNr 1.0.3 付费组件，首次使用时用安装器选 10 导入自己的文件。已有组件可直接沿用。
3. 只用桌面或原 OpenVR 入口可跳过选装包。使用 OpenXR 时，先配置好 64 位运行时，再把选装包中「复制到VaM目录」里的启动器与 FrameWeave-OpenXR 文件夹一起放到 VaM.exe 旁，双击 VaM (FrameWeave OpenXR).exe。

## 验证范围

RTX 4070 SUPER 上已用隔离版 VaM 和模拟 OpenVR、OpenXR 运行时检查双眼输出、风格切换和异常恢复。实体头显、实际手柄操作、画面方向和延迟待验证。VR 中暂停桌面超分、锐化和帧生成。

[双眼设置与验证记录](https://github.com/sakula9970/VaM-FrameWeave/blob/v0.3.3-preview/docs/legacy-vr.md) · [中文安装教程](https://github.com/sakula9970/VaM-FrameWeave/releases/download/v0.3.3-preview/FrameWeave-0.3.3-preview-Guide-zh-CN.html) · [OpenXR 选装包](https://github.com/sakula9970/VaM-FrameWeave/releases/download/v0.3.3-preview/FrameWeave-0.3.3-preview-OpenXR-Win64.zip)
