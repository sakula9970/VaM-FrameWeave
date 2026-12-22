# FrameWeave 集成后端

FrameWeave 使用 OptiScaler NR v0.10.3.3 的源码构建游戏目录下的 winmm.dll。prepare.py 校验并修改 dllmain.cpp、Streamline_Proxy.h 、DLSSG_Dx12.cpp 和 FFXFeature_Dx12.cpp，加入 BootGuard.h、BootVaM.h 、LiveDlssg.h 和 FsrVersion.h。DX11 的 DLSS-G 桥接在这里执行。Unity 提交单个原子请求，后端在持锁的帧生成更新中检查路由和插帧上限，再走原有的倍率变更流程。返回成功仅说明后端接受请求，面板另行检查 Streamline 输出。

## DX11 神经渲染实时预览

LiveNr.h 随 DlssNr_Pipeline_Dx12.cpp 编译。托管面板通过 FrameWeaveNrSubmitV1 复制当前参数，Unity 在渲染线程按顺序执行 FrameWeaveNrApplyV1。开关改变时重建超分输入，让 WeaveDX 创建对应的原生或桥接功能。仅改变风格时使用原有纹理和模型。FrameWeaveNrStatusV1 返回最近一次参数提交后的成功调度次数，负数表示调度失败。调度成功无法证明最终显示效果，测试还应对比同机位画面。

## 构建

使用 Git、Python 3.11+、Visual Studio 2022 的 MSVC v143 和 Windows SDK。在开发者 PowerShell 中，从本仓库根目录运行以下命令，完成后再按主项目说明运行 build.ps1。上游仓库包含较大的子模块。

```powershell
git clone --branch v0.10.3.3 --depth 1 --recurse-submodules --shallow-submodules https://github.com/wilsjo2/OptiScaler-DLSSNR-PreSR-Multipass.git .build/OptiScalerNR
python backend/prepare.py .build/OptiScalerNR
msbuild .build/OptiScalerNR/OptiScaler/OptiScaler.vcxproj /m /p:Configuration=Release /p:Platform=x64 /p:SolutionDir="$PWD\.build\OptiScalerNR\" /p:OutDir="$PWD\.build\LiveBackend\"
cl /nologo /EHsc /std:c++20 /utf-8 backend/test_boot.cpp /Fo.build/ /Fe.build/test_boot.exe
.\.build\test_boot.exe
```

prepare.py 会核对上游源码摘要。build.ps1 会检查后端导出函数，并将同一份 DLL 嵌入安装器。上游和 FrameWeave 各自的许可及第三方声明仍适用。测试时可用 python backend/check_trial.py B.log C.log 复核隔离测试日志，需要同名 .opti.log 与 .sm86/logs/dlssg_sm86.log 文件。

## DX11、DLSS-G 与 ReShade

VaM 使用超分输入和 DLSS-G 输出时，旧版 ReShade 可能同时处理游戏画面和桥接输出，导致显示端的 RTGI 等效果读到全零深度。对根目录的 ReShade 5.x 到 6.6.x，FrameWeave 在枚举显卡之后、加载 ReShade 之前再次初始化 DXGI 工厂钩子，让 ReShade 在游戏的 DX11 交换链上处理画面。无需改动滤镜、深度选择参数或原有预设。

使用时把自己的 64 位 ReShade 放在 VaM.exe 同目录，文件名为 ReShade64.dll，在 OptiScaler.ini 的 [Plugins] 下启用 LoadReShade=true 并重启。确认没有以 dxgi.dll 重复加载，先辨明已有 DLL 的来源并备份。此路径不适用于 Special K、Luma、DXGI 工厂包装或显式 -force-d3d12 启动。ReShade 6.7 及以上沿用上游初始化顺序。

OptiScaler 日志中的 `FrameWeave ReShade: DXGI factory priority before DLSS-G` 只表示执行了兼容逻辑。验证时还应检查 ReShade 日志中只有一个运行环境、实际深度图能区分远近，并确认 Streamline 的多帧计数递增。

## DX11 桌面 UI 分离实验

在帧生成卡片点击“UI 分离”。默认关闭，设置保存在 BepInEx 的 [Render] UIRecomposition。需要开启 DLSS-G，超分可以关闭。插件与后端必须同时升级，新版托管插件检测到旧的 FrameWeaveUISourceV1 时会禁用开关。

DesktopHud 按 VaM 的场景路径识别 MainWindowUI 下的 MonitorModeUI 及其展开栏，并在每帧读取活动控件的屏幕边界。VaM 的主加载框通常在三维相机中绘制。确认后端就绪后，插件临时采用游戏同步更新的桌面 LoadingPanel，将其放在原加载框的投影位置。WaitHUD 和 ImageLoadingHUD 使用仅含图像和文字的只读副本，不接收点击。结束加载、关闭分离或停用相机时恢复原 Canvas。没有相应布局时保留游戏界面。

Render.cs 从输出相机的 OnRenderImage 取得桌面 UI 绘制前的底图，按最终方向和 sRGB 格式复制。FrameWeaveUISourceV2 按槽传递纹理和四个屏幕矩形。FrameWeaveUI.h 在桥接 Present 前以最终画面为场景底图，只在有效矩形内恢复绘制 UI 前的像素。每帧清空 UI 层并仅在矩形内部执行差分着色器。隐藏所有目标时提交透明图层，避免频繁重建 DLSS-G。

prepare.py 修改 with_dx12/dx11_with_dx12_sc.cpp 和 framegen/dlssg/DLSSG_Common.cpp。检查同一帧的 HudlessColor 和 UIColor 资源及 enableUserInterfaceRecomposition。面板“已提交”表示后端已接受，请另行检查前台输出倍率和画面。重合成由 [Streamline](https://github.com/NVIDIA-RTX/Streamline/blob/main/docs/ProgrammingGuideDLSS_G.md#66-enabling-user-interface-recomposition) 执行。

半透明像素会保留原帧背景，其他浮窗与目标重叠时，重叠部分也可能进入 UI 层。未单独分离旋转图标、场景主菜单、Timeline 或人物。ReShade、Special K、其他 HUD 修复或不支持的缓冲格式会触发回退。原生 DX12、VR、FSR FG、XeFG 不启用该实验功能。

## DX11 原生分辨率输入

在桌面 DX11 关闭超分或选择原生细节时，若需要插帧、确认插帧状态或使用 NVIDIA NR，Render.cs 通过 FrameWeaveNativeInputV1 在渲染线程标记本次提交。WeaveDX 的质量码 5 在这里仅指定等尺寸。NativeInput.h 传递原图、深度和运动矢量，不创建 DLSS、FSR 或 XeSS 超分实例。仅需插帧时使用 DX11 复制，NR 通过现有共享纹理在 DX12 计算队列做后处理。NR 模型的内部工作比例与相机渲染比例独立。每次提交后清除标记。切换等尺寸 DLAA 与原生输入也会重建资源。

OptiScaler 配置中的 FGInput=upscaler 选择深度和运动矢量的来源。关超分时仍保留该配置。后端日志出现 FrameWeave native input, SR off 表示选用了原生路径。面板累计提交包括原生输入和超分。验证 DLSS-G 请看前台窗口的插帧采样，验证 NR 请看处理帧数与画面变化。首次从未加载插帧的进程启用时，交换链仍需保存并重启。

## NR 对比与工作尺寸

重新运行 prepare.py 时使用干净的上游源码，并重新编译 DlssNr_Pipeline_Dx12.cpp 和 DlssNr_Dx12_Encode.cpp。FrameWeaveNrSizeV1 返回最近一次 NR 合成的工作尺寸，低 16 位为宽度，高 16 位为高度。尚未处理时不显示尺寸。

FrameWeaveNrCompareV1 是 Unity 渲染线程事件。低两位表示关闭、左右并排或滑动分割，第 2 位交换左右，第 3 位冻结输入，第 4 位起为 0 到 100 的分割位置。对比对象固定为进入 NR 前的原图。所有对比参数仅在当前进程生效，关闭设置面板时清除。旧版后端缺少此接口时禁用对比。中文使用说明见 docs/nr-guide.md。
