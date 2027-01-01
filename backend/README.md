# FrameWeave 集成后端

FrameWeave 使用 OptiScaler NR v0.10.3.3 的源码构建游戏目录下的 winmm.dll。prepare.py 校验上游文件并向 DLSSG_Dx12.cpp 和 XeFG_Dx12.cpp 的帧生成更新流程接入 LiveDlssg.h。Unity 提交请求，后端在渲染线程检查正在使用的引擎及插帧上限，再调用原有的切换流程。

## DX11 帧生成切换

FrameWeaveDlssgV1 保留旧接口。FrameWeaveDlssgV2 允许 dlssg-to-xefg 请求最高 6×，其他 DLSS-G 路径仍限 4×。FrameWeaveXeFGV1 单独处理原版 XeSS，受运行库的倍率上限和动态调节能力限制。两条新接口都用 -2 查询上限、-1 取消未消费的请求、0 查询回执、1 暂停、2 及以上设定总倍率。后端上限返回 0 表示尚未取得读数。

面板收到回执后再验证输出。DLSS-G 和增强版需要连续三次 Streamline 读数匹配。原版 XeSS 使用两段 DXGI 呈现计数与 Unity 基础帧数对照。切换期间释放基础帧限制，恢复时重新采样。启动时未加载对应交换链、切换引擎或切换 XeSS 后端仍需重启。

### DX11 插帧输入回收

原生分辨率插帧通过异步桥接提交深度和运动矢量。关闭 DLSS-G 或 XeSS 增强后，后端在成功呈现且帧生成已停用时开始计时。连续空闲 4 秒后检查读写和复制围栏。GPU 尚未完成时留到下次呈现再检查。重新写入或恢复插帧会取消本次计时。只清理插帧专用缓存和桥接持有的输入引用，保留超分、NR、最终画面呈现和同步资源。

相机直读连续成功至少 30 帧且达到 1.5 秒后，按现有的 12 帧延迟释放机制回收备用运动矢量和深度纹理。后处理组件或命令缓冲需要中转时会重新创建它们。

验证时分别测试短暂停、长暂停、恢复及切倍率。长暂停后应看到一次 `retired paused FG inputs`，短暂停时不应出现。相机直读恢复后检查 `retiring fallback motion and depth` 及 Unity 纹理计数。共享输入可能在进程统计中重复计数，评估显存收益时需同时采集整卡读数。

## DX11 神经渲染实时预览

LiveNr.h 随 DlssNr_Pipeline_Dx12.cpp 编译。托管面板优先通过 FrameWeaveNrSubmitV2 复制当前参数（96 字节），旧版 FrameWeaveNrSubmitV1 保留 84 字节前缀。V2 额外传输模型编号、计算比例和次数，Unity 在渲染线程按顺序执行 FrameWeaveNrApplyV1。开关改变时重建超分输入，让 WeaveDX 创建对应的原生或桥接功能。仅改变风格时使用原有纹理和模型。FrameWeaveNrStatusV1 返回最近一次参数提交后的成功调度次数，负数表示调度失败。调度成功无法证明最终显示效果，测试还应对比同机位画面。

## 构建

使用 Git、Python 3.11+、Visual Studio 2022 的 MSVC v143 和 Windows SDK。在开发者 PowerShell 中，从本仓库根目录运行以下命令，完成后再按主项目说明运行 build.ps1。上游仓库包含较大的子模块。

```powershell
git clone --branch v0.10.3.3 --depth 1 --recurse-submodules --shallow-submodules https://github.com/wilsjo2/OptiScaler-DLSSNR-PreSR-Multipass.git .build/OptiScalerNR
python backend/prepare.py .build/OptiScalerNR
msbuild .build/OptiScalerNR/OptiScaler/OptiScaler.vcxproj /m /p:Configuration=Release /p:Platform=x64 /p:SolutionDir="$PWD\.build\OptiScalerNR\" /p:OutDir="$PWD\.build\LiveBackend\"
cl /nologo /EHsc /std:c++20 /utf-8 backend/test_boot.cpp /Fo.build/ /Fe.build/test_boot.exe
.\.build\test_boot.exe
cl /nologo /EHsc /std:c++20 /utf-8 backend/test_live_fg.cpp /Fo.build/ /Fe.build/test_live_fg.exe
.\.build\test_live_fg.exe
cl /nologo /EHsc /std:c++20 /utf-8 backend/test_input_retirement.cpp /Fo.build/ /Fe.build/test_input_retirement.exe
.\.build\test_input_retirement.exe
```

prepare.py 会核对上游源码摘要。build.ps1 会检查后端导出函数，并将同一份 DLL 嵌入安装器。上游和 FrameWeave 各自的许可及第三方声明仍适用。测试时可用 python backend/check_trial.py B.log C.log 复核隔离测试日志，需要同名 .opti.log 与 .sm86/logs/dlssg_sm86.log 文件。

## DX11、DLSS-G 与 ReShade

VaM 使用超分输入和 DLSS-G 输出时，旧版 ReShade 可能同时处理游戏画面和桥接输出，导致显示端的 RTGI 等效果读到全零深度。对根目录的 ReShade 5.x 到 6.6.x，FrameWeave 在枚举显卡之后、加载 ReShade 之前再次初始化 DXGI 工厂钩子，让 ReShade 在游戏的 DX11 交换链上处理画面。无需改动滤镜、深度选择参数或原有预设。

使用时把自己的 64 位 ReShade 放在 VaM.exe 同目录，文件名为 ReShade64.dll，在 OptiScaler.ini 的 [Plugins] 下启用 LoadReShade=true 并重启。确认没有以 dxgi.dll 重复加载，先辨明已有 DLL 的来源并备份。此路径不适用于 Special K、Luma、DXGI 工厂包装或显式 -force-d3d12 启动。ReShade 6.7 及以上沿用上游初始化顺序。

OptiScaler 日志中的 `FrameWeave ReShade: DXGI factory priority before DLSS-G` 只表示执行了兼容逻辑。验证时还应检查 ReShade 日志中只有一个运行环境、实际深度图能区分远近，并确认 Streamline 的多帧计数递增。

## DX11 桌面 UI 分离实验

DX11 桌面模式下，运行中的 DLSS-G 预设 B 必须同时提交无界面画面和 UI 图层。即使旧配置中 AutoPresetBUI 和 UIRecomposition 都为 false，也会自动补层。点击“必需”旁的状态按钮可查看原因。切换倍率时保持补层，重启切至 A 或 C 后恢复 [Render] 中 UIRecomposition 的手动设置。超分可以关闭。使用 ReShade 或后端不兼容时，面板会提示 B 缺图层，建议改用 A 或 C。请同步升级托管插件和后端。

DesktopHud 按 VaM 的场景路径识别 MainWindowUI 下的 MonitorModeUI 及其展开栏，并在每帧读取活动控件的屏幕边界。VaM 的主加载框通常在三维相机中绘制。确认后端就绪后，插件临时采用游戏同步更新的桌面 LoadingPanel，将其放在原加载框的投影位置。WaitHUD 和 ImageLoadingHUD 使用仅含图像和文字的只读副本，不接收点击。结束加载、关闭分离或停用相机时恢复原 Canvas。没有相应布局时保留游戏界面。

Render.cs 从输出相机的 OnRenderImage 取得桌面 UI 绘制前的底图，按最终方向和 sRGB 格式复制。FrameWeaveUISourceV2 按槽传递纹理和四个屏幕矩形。FrameWeaveUI.h 在桥接 Present 前以最终画面为场景底图，只在有效矩形内恢复绘制 UI 前的像素。每帧清空 UI 层并仅在矩形内部执行差分着色器。隐藏所有目标时提交透明图层，避免频繁重建 DLSS-G。

prepare.py 修改 with_dx12/dx11_with_dx12_sc.cpp 和 framegen/dlssg/DLSSG_Common.cpp。检查同一帧的 HudlessColor 和 UIColor 资源及 enableUserInterfaceRecomposition。面板“已提交”表示后端已接受，请另行检查前台输出倍率和画面。重合成由 [Streamline](https://github.com/NVIDIA-RTX/Streamline/blob/main/docs/ProgrammingGuideDLSS_G.md#66-enabling-user-interface-recomposition) 执行。

半透明像素会保留原帧背景，其他浮窗与目标重叠时，重叠部分也可能进入 UI 层。未单独分离旋转图标、场景主菜单、Timeline 或人物。ReShade、Special K、其他 HUD 修复或不支持的缓冲格式会触发回退。原生 DX12、VR、FSR FG、XeFG 不启用该实验功能。

## DX11 原生分辨率输入

在桌面 DX11 关闭超分或选择原生细节时，若需要插帧、确认插帧状态或使用 NVIDIA NR，Render.cs 通过 FrameWeaveNativeInputV1 在渲染线程标记本次提交。WeaveDX 的质量码 5 在这里仅指定等尺寸。NativeInput.h 传递原图、深度和运动矢量，不创建 DLSS、FSR 或 XeSS 超分实例。仅需插帧时新版 WeaveDX 直接读取相机最终画面，Native11 的输入和输出指向同一张只读纹理，NR 通过现有共享纹理在 DX12 计算队列做后处理。NR 模型的内部工作比例与相机渲染比例独立。每次提交后清除标记。切换等尺寸 DLAA 与原生输入也会重建资源。

OptiScaler 配置中的 FGInput=upscaler 选择深度和运动矢量的来源。关超分时仍保留该配置。后端日志出现 FrameWeave native input, SR off 表示选用了原生路径。面板累计提交包括原生输入和超分。验证 DLSS-G 请看前台窗口的插帧采样，验证 NR 请看处理帧数与画面变化。首次从未加载插帧的进程启用时，交换链仍需保存并重启。

## NR 对比与工作尺寸

重新运行 prepare.py 时使用干净的上游源码，并重新编译 DlssNr_Pipeline_Dx12.cpp 和 DlssNr_Dx12_Encode.cpp。FrameWeaveNrSizeV1 返回最近一次 NR 合成的工作尺寸，低 16 位为宽度，高 16 位为高度。尚未处理时不显示尺寸。

FrameWeaveNrCompareV1 是 Unity 渲染线程事件。低两位表示关闭、左右并排或滑动分割，第 2 位交换左右，第 3 位冻结输入，第 4 位起为 0 到 100 的分割位置。对比对象固定为进入 NR 前的原图。所有对比参数仅在当前进程生效，关闭设置面板时清除。旧版后端缺少此接口时禁用对比。中文使用说明见 docs/nr-guide.md。

## DX11 计时与性能检查

控制中心通过 FrameWeaveOutputV1 读取最终交换链的累计呈现次数、QPC 时间戳及计数所属的交换链代号。性能监控采样、原版 XeSS 确认切换、FSR 或原版 XeSS 验证动态基础帧限制时，桥接呈现线程仅在主交换链上约每 100 毫秒调用一次 GetLastPresentCount，不额外读取 Streamline 状态。停止监控不影响其他两项读取计数。监控面板每半秒读取一次快照，取最近五次有效读数计算输出帧率。交换链变化、读取失败或采样中断会清空统计。此计数包含生成帧，Windows 丢弃的帧需通过 PresentMon 另行核查。

F10 → 高级设置 → 耗时监控，点击开始监控。此开关只在本次运行生效，关闭面板后仍会采集，点击停止监控即可关闭。GPU 时间戳按四帧一次轮换四组查询，读取时禁止强制刷新。画面准备包括从采集结束到提交前的相机处理和其他滤镜。DX11 输入处理统计本队列的操作，无法拆出 DLSS-G 内部计算或测量生成帧的上屏间隔。CPU 统计每 60 次基础帧提交更新一次，复制槽等待已包含在桥接提交内。Present 耗时包含同步和调度，两侧时间会重叠。

“呈现明细”拆分同一线程上的帧生成提交、交换链调用、显式 Reflex 休眠和限帧等待。重新构建后端时请一并编译 hooks/FG_Hooks.cpp 与 with_dx12/dx11_with_dx12_sc.cpp。FrameWeaveBridgeStatsV1 的 10 至 13 号读数按每次外层 Present 平均，单位为微秒。14 和 15 分别记录交换链调用和显式休眠的次数。交换链记录不足或超过 60 次时隐藏分项。各项已包含在外层 Present 中。显式休眠很短也不能排除驱动侧排队。核对实际显示事件需要用 PresentMon 等外部工具结合采样时间窗口。

游戏只有一个 DX11 后缓冲时，内部轮换两个共享复制槽，保留对外缓冲编号和每槽围栏。UI 纹理按槽确认上次使用已完成，跨队列时由实际读取纹理的帧生成队列发出完成信号。保留 Streamline 管理的呈现队列和延迟限制。

DX11 超分关闭时，RCAS 默认一起暂停。若要独立使用，打开高级设置 → 图像设置中的 RCAS 和“超分关闭时也锐化”。原生细节仍暂停锐化。仅锐化时不请求深度和运动矢量。原生插帧仍需要这两项，尺寸、采样数、格式和颜色空间匹配时用纹理复制，否则保留着色器转换。只要启动时加载过 DLSS-G，暂停插帧后交换链仍可能在桥接。

回归时保持游戏前台，固定相机、分辨率和 MSAA。等场景加载结束，分别记录原生细节、仅锐化、全关、再开锐化、再回原生细节。另测 B 预设 3× → 4× → 3×，每次等输出连续三次确认后再取样。检查 OptiScaler.log 的两层接收记录和补丁日志的 preset_ineffective。遇到 ReShade 等不兼容状态，应报告回退。切换时出现的单次丢帧应与稳态样本区分。


## DX11 到 DX12 的异步桥接

Unity 仍以 DX11 运行。后端对 Windows 下由 Upscaler 提供输入的 DLSS-G 交换链尝试创建独立的 DX12 COPY 队列。三个命令分配器按完成值轮换。复制队列等候 DX11 写入和呈现队列先前的命令，呈现队列只在使用新后缓冲前等待本次复制。没有空闲分配器、共享围栏创建失败或格式不兼容时沿用原有桥接。已经提交的复制如果无法发出完成信号，会报告设备错误，避免再次写入仍在使用的缓冲。

原生插帧时，后端对自身持有的深度和运动矢量共享纹理使用四槽轮换，在满足条件时直接向 Streamline 标记其有效期至 Present。DX11 再次写入前检查对应槽的完成值，必要时向 GPU 排入等待。超分复用的外部缓存、深度缩放和不符合条件的输入继续沿用原有的标签生命周期。

UI 分离启用并且共享纹理可用时，最终呈现与 HUDLessColor 复用同一份场景。DX11 只另存菜单和加载框所在矩形，DX12 复制场景后用这些矩形恢复原来的 RGBA 像素。未显示这些控件时无需保存矩形。复用仅适用于符合条件的共享资源，仍需写入交换链后缓冲，且相机输入可能需要格式转换或复制。

从干净的上游代码执行 prepare.py。涉及的编译单元有 with_dx12/dx11_with_dx12_sc.cpp 和 inputs/FG/Upscaler_Inputs_Dx11wDx12.cpp。BridgeAsync.h 仅在交换链编译单元包含一次。升级旧后端还需包含原有的 DLSSG_Dx12.cpp 等改动，建议使用完整构建。

OptiScaler.log 中的 FrameWeave async COPY active 表示队列创建成功。随后每 300 次成功复制记录一次累计值。copies 是异步复制次数，alias 是复用场景纹理次数，rects 是需要补回矩形的帧数，directTags 是直接标记共享深度和运动矢量的帧数，GPUwait 是桥接复用槽时额外排入的 GPU 等待次数，ringBusy 是复制命令槽都在使用而回退的次数。计数包含载入和菜单阶段，不能用来推算基础帧率。复测时应核对前台状态、实际倍率、UI 接收、PresentMon 呈现模式和丢弃比例。

### 实验项 · 仅在读取深度和运动矢量的队列上同步

本实验默认关闭。使用包含本改动的后端，在 OptiScaler.ini 已有的 `[FrameWeave]` 段中设置 `FgReaderSync=1` 并重启游戏。删除该项或改为 0 后重启即可恢复。只在桥接创建时读取开关。

使用 DX11 原生分辨率独立插帧、Generator 为 DLSS、深度缩放关闭并且帧生成使用独立队列时，允许把共享深度和运动矢量的同步推迟到实际读取队列。直接标记不可用时会在读取输入前恢复互操作队列的等待。保留共享纹理复用围栏、场景颜色和 UI 的同步。超分和 NR 的外部缓存、XeSS 增强等自定义替换组件沿用原路径。

OptiScaler.log 的 `readerSync` 是使用新同步方式的累计帧数，属于 `directTags` 的子集。保持游戏前台，用相同机位和设置分别运行两次。开启时执行 `python backend/check_queue_trial.py OptiScaler.log --enabled`，关闭时执行 `python backend/check_queue_trial.py OptiScaler.log`。请在下一次启动前保存日志。检查只验证路由和已知同步错误，性能对照另需 Unity 基础帧时间、PresentMon 显示间隔和实际倍率。
