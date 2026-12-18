# FrameWeave 集成后端

FrameWeave 使用 OptiScaler NR v0.10.3.3 的源码构建游戏目录下的 winmm.dll。prepare.py 校验并修改 dllmain.cpp、Streamline_Proxy.h 、DLSSG_Dx12.cpp 和 FFXFeature_Dx12.cpp，加入 BootGuard.h、BootVaM.h 、LiveDlssg.h 和 FsrVersion.h。DX11 的 DLSS-G 桥接在这里执行。Unity 提交单个原子请求，后端在持锁的帧生成更新中检查路由和插帧上限，再走原有的倍率变更流程。返回成功仅说明后端接受请求，面板另行检查 Streamline 输出。

## 构建

使用 Git、Python 3.11+、Visual Studio 2022 的 MSVC v143 和 Windows SDK。在开发者 PowerShell 中，从本仓库根目录运行以下命令，完成后再按主项目说明运行 build.ps1。上游仓库包含较大的子模块。

```powershell
git clone --branch v0.10.3.3 --depth 1 --recurse-submodules --shallow-submodules https://github.com/wilsjo2/OptiScaler-DLSSNR-PreSR-Multipass.git .build/OptiScalerNR
python backend/prepare.py .build/OptiScalerNR
msbuild .build/OptiScalerNR/OptiScaler/OptiScaler.vcxproj /m /p:Configuration=Release /p:Platform=x64 /p:SolutionDir="$PWD\.build\OptiScalerNR\" /p:OutDir="$PWD\.build\LiveBackend\"
cl /nologo /EHsc /std:c++20 /utf-8 backend/test_boot.cpp /Fo.build/ /Fe.build/test_boot.exe
.\.build\test_boot.exe
```

prepare.py 会核对上游源码摘要。build.ps1 会检查三个后端导出函数，并将同一份 DLL 嵌入安装器。上游和 FrameWeave 各自的许可及第三方声明仍适用。测试时可用 python backend/check_trial.py B.log C.log 复核隔离测试日志，需要同名 .opti.log 与 .sm86/logs/dlssg_sm86.log 文件。
