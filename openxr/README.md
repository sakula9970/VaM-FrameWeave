# FrameWeave OpenXR 本地构建

此目录提供可选启动器和一个显式 OpenXR API 层。使用与主项目相同的 Windows x64、.NET Framework 4.x 编译器和 Zig 0.13。在项目根目录运行以下命令。

    .\openxr\build.ps1 -Zig 'C:\工具\zig.exe'

脚本会单独编译并运行 tests/OpenXRTests.cpp，随后构建兼容层与启动器。输出位于 .build\OpenXR。主插件仍按仓库根目录的 build.ps1 构建。此步骤不会更改游戏、系统 OpenXR 配置或安装器。将输出中的两个项目一起复制到 VaM.exe 所在目录，配合已支持旧版 VR 的 FrameWeave.dll 使用。

下载缓存为 .build\openxr-cache。脚本锁定了 OpenComposite 1.0.1539 x64、Khronos 头文件和上游许可文件的 SHA-256。若上游滚动下载地址已更新，请将验证过的同版原始 DLL 放入缓存并命名为 vrclient_x64.dll。源码与许可信息见仓库根目录 THIRD_PARTY.md。启动器同时检查游戏原版 openvr_api.dll 及本次构建的层、配置和清单，文件应整套替换。

可在 PowerShell 里运行下面的命令检查文件和运行时清单。返回 0 表示文件检查通过，返回 1 时会输出原因。此命令不会启动 VaM 或验证头显连接。

    & '.\VaM (FrameWeave OpenXR).exe' --check 2>&1 | Out-String
    $LASTEXITCODE

显式层仅面向应用名 OpenComposite_VaM 和该版本单实例生命周期，处理单个双眼投影和随附叠加层。游戏原入口不会加载它。启动器会在子进程中为 XR_API_LAYER_PATH 和 XR_ENABLE_API_LAYERS 添加本层，同时保留已有的环境变量列表。依赖注册表发现的额外显式层可能需要单独检查兼容性。头显运行时由用户现有设置选择。

测试与使用步骤见 docs/legacy-vr.md。
