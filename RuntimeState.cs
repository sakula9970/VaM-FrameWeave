using System;
using System.IO;
using System.Text;
using BepInEx;
using UnityEngine.UI;

public sealed partial class FrameWeave {
    // OptiScaler NR 0.10.3.3 handles its configured shortcut on release.
    // Only post the reserved F24 to our own foreground Unity window.
    [System.Runtime.InteropServices.DllImport("user32.dll",EntryPoint="PostMessageW")]
    static extern bool PostKey(IntPtr window,uint message,int key,uint bits);
    [System.Runtime.InteropServices.DllImport("user32.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode)]
    static extern int GetClassName(IntPtr window,StringBuilder name,int size);
    bool waitingFg,fgUnknown,fgTarget,fgSent;
    float fgDeadline;
    int fgSample,fgGood,fgBefore,fgMismatch,fgAttempts;
    int fgRate;
    bool fgAccepted;
    bool fgBridge;
    readonly OutputProof fgProof=new OutputProof();
    int FgCommand(int op){
        return session.StockXe?DX.xeCommand(op):DX.dlssgCommand(op);
    }
    int RateLimit(Routes next){
        int limit=next.Enhanced?6:4;
        if(!session.LiveXe||!session.CanSwitchFg(next))return limit;
        int reported=FgCommand(-2);
        return reported>=2?Math.Min(limit,reported):limit;
    }
    IntPtr keyWindow;
    int keyFrame;
    const string XeDll="dlssg_to_xefg_intel_is_better.dll";
    const string XeDir=@"OptiScaler\custom\dlssg-to-xefg\dlssg";
    const string XeHash="B33753405D17FE92963AD09E829C07E47D9420DA353DEF267921C20160F20064";
    bool xeLoaded,xeAdjusting,xeInterrupted;
    int xeActual,xeSample,xeFrames;
    float xeStart,xeCooldown;
    AssetWatch xeAssets;
    readonly XeRatePlan xePlan=new XeRatePlan();
    int RunningRate {get{return session.XeTarget>0&&xeActual!=0?xeActual:session.Rate;}}
    void CheckXeFiles(){
        string root=Paths.GameRootPath,dir=Path.Combine(root,XeDir),file=Path.Combine(dir,XeDll);
        if(dx12||DX.dlssgCommand==null)throw new IOException("XeSS 增强需要桌面 DX11 和配套的 FrameWeave 后端");
        if(!File.Exists(file))throw new IOException("缺少 XeSS 增强组件，请先安装 dlssg-to-xefg Build 37");
        if(Directory.GetFiles(dir,"*.dll").Length!=1)throw new IOException("XeSS 增强目录存在多个 DLL，请检查版本");
        foreach(string name in new[]{@"OptiScaler\libxess_fg.dll",@"OptiScaler\streamline\sl.dlss_g.dll",@"OptiScaler\streamline\sl.interposer.dll"})
            if(!File.Exists(Path.Combine(root,name)))throw new IOException("缺少 "+name);
        using(var input=File.OpenRead(file))
        using(var sha=System.Security.Cryptography.SHA256.Create())
            if(input.Length!=19477504||BitConverter.ToString(sha.ComputeHash(input)).Replace("-","")!=XeHash)
                throw new IOException("XeSS 增强组件校验失败，请使用 Build 37");
    }
    void BeginXe(){
        if(!session.Enhanced||!session.EnableFg)return;
        xeLoaded=DX.GetModuleHandleW(XeDll)!=IntPtr.Zero&&session.LiveRate;
        if(!xeLoaded){
            session.DetectLiveRate(false);
            notice="XeSS 增强未加载，请切回原版并重启";
            Logger.LogWarning(notice);return;
        }
        if(session.XeTarget>0){
            xeAssets=new AssetWatch();
            ResetXeWindow(UnityEngine.Time.realtimeSinceStartup);
        }
    }
    void ResetXeWindow(float now){
        xeStart=now;xeFrames=UnityEngine.Time.frameCount;xeSample=DX.fw_count(9);
    }
    void TickXeRate(){
        float now=UnityEngine.Time.realtimeSinceStartup;
        if(!session.EnableFg||waitingFg||fgUnknown)return;
        if(now<xeCooldown){xeStart=now;xeFrames=UnityEngine.Time.frameCount;return;}
        if(now-xeStart<1f)return;
        var sc=SuperController.singleton;
        float span=now-xeStart;
        double fps=(UnityEngine.Time.frameCount-xeFrames)/span;
        // Native SL telemetry updates once every 30 submissions. At low FPS
        // a one-second interval may legitimately contain no new reading.
        bool valid=span<2.5f&&DX.fw_count(6)==0&&
            DX.fw_count(5)==RunningRate&&DX.fw_count(3)==0&&saved.EnableFg&&saved.Enhanced&&
            saved.XeTarget==session.XeTarget&&!TraceBusy&&!nrRetry&&!originalHeld&&
            UnityEngine.Application.isFocused&&Foreground()&&Active&&capture&&capture.CameraActive&&capture.Recent&&
            sc&&sc.assetManagerReady&&!sc.isLoading&&(!sc.loadingIcon||!sc.loadingIcon.gameObject.activeSelf)&&!xeAssets.Busy();
        if(valid&&DX.fw_count(9)==xeSample)return;
        ResetXeWindow(now);
        int choice=xePlan.Observe(session.XeTarget,RunningRate,valid?fps:0);
        if(choice==0||choice>RateLimit(session))return;
        Report("XeFG auto target="+session.XeTarget+" base="+fps.ToString("F1")+" next="+choice+"x");
        RequestFg(choice);
    }
    void RequestFg(int automatic=0){
        ReleasePacing("等待确认插帧倍率");
        xeAdjusting=automatic!=0;
        fgTarget=saved.EnableFg;
        fgRate=xeAdjusting?automatic:fgTarget?(session.LiveRate?saved.Rate:session.Rate):1;
        fgAccepted=xeInterrupted=false;
        fgDeadline=UnityEngine.Time.realtimeSinceStartup+15;
        fgGood=fgMismatch=fgAttempts=0;
        fgSent=false;waitingFg=true;
        fgSample=DX.fw_count(9);
        fgBefore=DX.fw_count(0);
        if(session.LiveRate){
            // A paused route has no image effect. waitingFg makes LateUpdate
            // attach it before the next render, including native-only FG.
            if(!Foreground()||!Active||!HasSource){
                FinishFg(false,"已保存，请在游戏前台渲染时重新应用");return;
            }
            if(FgCommand(fgRate)!=0){
                FinishFg(false,"帧生成后端忙，请稍后重试");return;
            }
            Report(session.FgName+" submitted "+fgRate+"x");
        }
    }
    void FinishFg(bool confirmed,string message){
        waitingFg=false;
        if(fgBridge){fgBridge=false;RefreshBridgeSampling();}
        fgUnknown=!confirmed;
        if(confirmed){
            session.EnableFg=fgTarget;
            if(xeAdjusting)xeActual=fgRate;
            else if(fgTarget){
                session.Rate=fgRate;
                if(session.Enhanced){
                    session.XeTarget=saved.XeTarget;
                    xeActual=0;
                    if(session.XeTarget>0&&xeAssets==null)xeAssets=new AssetWatch();
                    if(session.XeTarget==0)xeAssets=null;
                }
            }
        }
        bool automatic=xeAdjusting;
        xeAdjusting=false;
        if(session.Enhanced){
            xeCooldown=UnityEngine.Time.realtimeSinceStartup+6f;
            xePlan.Reset();
            ResetXeWindow(UnityEngine.Time.realtimeSinceStartup);
            if(automatic&&!confirmed)message="自动倍率未确认，请回到前台重新应用";
        }
        string pending=session.RestartItems(saved);
        if(!automatic||!confirmed)notice=message+(pending==""?"":"，"+pending+"需重启");
        Report((session.Fg==0?"DLSS-G":session.FgName)+" live rate="+fgRate+"x confirmed="+confirmed+" samples="+fgGood+(confirmed?"":" "+message));
        if(opened&&!automatic)Draw();
    }
    bool ReleaseShortcut(){
        IntPtr hwnd=keyWindow;
        keyWindow=IntPtr.Zero;
        uint pid;
        return hwnd==IntPtr.Zero||(GetWindowThreadProcessId(hwnd,out pid)!=0&&pid==GetCurrentProcessId()&&
            PostKey(hwnd,257,0x87,0xc0760001u));
    }
    void CheckFg(){
        if(keyWindow!=IntPtr.Zero){
            if(UnityEngine.Time.frameCount-keyFrame<3)return;
            if(!ReleaseShortcut()){FinishFg(false,"无法完成插帧切换，请重启");return;}
        }
        bool focus=Foreground();
        int error=DX.fw_count(3);
        bool expired=UnityEngine.Time.realtimeSinceStartup>fgDeadline;
        // The replacement can lose focus briefly as it recreates the context.
        // Keep a single outstanding command and discard interrupted readings.
        if(session.Fg==2&&!expired&&(!focus||error!=0)){
            if(!xeInterrupted)Report("XeFG waiting for valid output, foreground="+focus+" render="+error);
            xeInterrupted=true;fgGood=0;
            fgProof.Reset(0);
            fgSample=DX.fw_count(9);fgBefore=DX.fw_count(0);
            return;
        }
        if(!focus||expired||error!=0){
            if(session.Enhanced)Report("XeFG confirmation stopped, foreground="+focus+" timeout="+expired+" render="+error);
            if(session.LiveRate)FgCommand(-1);
            FinishFg(false,"已保存，插帧未确认，可在前台重试或重启");return;
        }
        if(session.LiveRate&&!fgAccepted){
            int ack=FgCommand(0);
            if(ack==0)return;
            if(ack!=fgRate){
                FinishFg(false,ack==-2?"超出后端支持的倍率，请调低倍率":ack==-4?"当前 XeSS 组件不支持动态倍率，需重启":"后端拒绝切换，请检查帧生成配置");return;
            }
            fgAccepted=true;
            fgSample=DX.fw_count(9);fgBefore=DX.fw_count(0);
            if(session.StockXe){
                fgBridge=true;RefreshBridgeSampling();fgProof.Reset(0);
            }
            Report((session.Fg==0?"DLSS-G":session.FgName)+" accepted "+fgRate+"x, checking output");
            return;
        }
        if(session.StockXe){
            // This route has no Streamline telemetry. Use two independent
            // DXGI intervals after the change, even with monitoring disabled.
            long stamp;uint count,epoch;
            DX.outputSample(out stamp,out count,out epoch);
            if(DX.fw_count(0)-fgBefore<15||!capture||!capture.Recent)return;
            if(fgProof.Dxgi(fgRate,UnityEngine.Time.frameCount,FrameStats.Now,FrameStats.Hz,stamp,count,epoch)){
                fgProof.Reset(0);
                if(++fgGood>=2)FinishFg(true,fgTarget?"已确认 XeSS 插帧 "+fgRate+"×":"已确认暂停插帧");
            }
            return;
        }
        int sample=DX.fw_count(9);
        if(sample==fgSample)return;
        fgSample=sample;
        int frames=DX.fw_count(5);
        if(DX.fw_count(6)!=0||frames<1||DX.fw_count(0)-fgBefore<30){
            fgGood=fgMismatch=0;return;
        }
        if(session.LiveRate){
            fgGood=frames==fgRate?fgGood+1:0;
            Report(session.FgName+" output="+frames+" target="+fgRate+" consecutive="+fgGood);
            if(fgGood>=3)FinishFg(true,fgTarget?"已确认 "+session.FgName+" 插帧 "+fgRate+"×":"已确认暂停插帧");
            return;
        }
        if((frames>1)==fgTarget){
            fgMismatch=0;
            // A run of single-frame samples alone can mean a paused window.
            // Require a transition from multi-frame output for a fresh disable.
            if(!fgTarget&&!fgSent&&!fgUnknown)return;
            if(++fgGood>=3)FinishFg(true,fgTarget?"已检测到多帧输出":"已检测到单帧输出");
            return;
        }
        fgGood=0;
        // Never re-toggle on ambiguous 1-frame samples. Repeated multi-frame
        // output confirms a missed disable, so a single retry is safe.
        if(++fgMismatch<(fgSent?4:2)||fgAttempts>=2||(fgSent&&fgTarget))return;
        IntPtr hwnd=GetForegroundWindow();
        uint pid;
        var name=new StringBuilder(64);
        if(GetWindowThreadProcessId(hwnd,out pid)==0||pid!=GetCurrentProcessId()||
           GetClassName(hwnd,name,name.Capacity)==0||name.ToString()!="UnityWndClass"||
           !PostKey(hwnd,256,0x87,0x00760001u)){
            FinishFg(false,"已保存，无法切换，请将 VaM 主窗口置于前台");return;
        }
        fgSent=true;
        keyWindow=hwnd;keyFrame=UnityEngine.Time.frameCount;
        fgAttempts++;fgMismatch=0;
        fgBefore=DX.fw_count(0);
        Report("DLSS-G live switch requested");
    }
    Text runtimeLabel;
    bool amdLoaded;
    long logPosition;
    string nrState="等待日志",fgState="待确认",partialLine="";
    string RuntimeText(){
        if(session.Adapter==0)return "神经渲染已关";
        if(session.Adapter==3)return legacyError!=null?"旧版 NR 已回退 · "+legacyError:
            session.Legacy["Intensity"]==0?"VamDlssNr  ·  混合 0%  ·  原图直通":
            "VamDlssNr  ·  "+(legacyFrames>0?"已处理 "+legacyFrames+" 帧":"等待输入")+"  ·  混合 "+session.Legacy["Intensity"]+"%";
        if(session.Adapter==2)return amdLoaded?"AMD 组件已载入 · 效果未验证":"AMD 组件未载入";
        if(DX.nrStatus!=null){
            int count=DX.nrStatus(0);
            nrState=count>0?"已处理 "+count+" 帧":count<0?"处理失败":"等待处理";
        }
        return "NR "+nrState+"  ·  计算 "+session.Nr["WorkingScale"]+"%  ·  强度 "+session.Nr["Intensity"]+"%";
    }
    // Only poll while the panel is visible. A model creation record alone
    // is not evidence that it reached the composition stage.
    void PollRuntime(){
        if((!NvidiaNr||DX.nrStatus!=null) && (!session.EnableFg||Dlssg))return;
        try{
            using(var f=new FileStream(Path.Combine(Paths.GameRootPath,"OptiScaler.log"),FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
                if(f.Length<logPosition){logPosition=0;partialLine="";nrState="等待日志";fgState="待确认";}
                if(f.Length==logPosition)return;
                if(f.Length-logPosition>524288){logPosition=f.Length-524288;partialLine="";}
                f.Position=logPosition;
                byte[] buffer=new byte[(int)(f.Length-logPosition)];
                int count=f.Read(buffer,0,buffer.Length);logPosition=f.Position;
                string[] lines=(partialLine+Encoding.UTF8.GetString(buffer,0,count)).Split('\n');
                partialLine=lines[lines.Length-1];
                for(int i=0;i<lines.Length-1;i++){
                    string line=lines[i];
                    if(line.Contains("DLSS-NR composition:"))nrState="已合成";
                    if(line.Contains("OpenSharedHandle error")||line.Contains("changing backend to FSR 2.2"))nrState="异常回退";
                    if(line.Contains("XeFG_Dx12::Activate SetEnabled: true, result: XEFG_SWAPCHAIN_RESULT_SUCCESS"))fgState="已启用";
                    if(line.Contains("FSRFG_Dx12::CreateContext D3D12_CreateContext result: 0"))fgState="已初始化";
                    if(line.Contains("XeFG_Dx12::Deactivate")||line.Contains("FSRFG_Dx12::Deactivate"))fgState="已暂停";
                }
            }
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
}
