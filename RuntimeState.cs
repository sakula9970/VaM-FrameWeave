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
    IntPtr keyWindow;
    int keyFrame;
    void RequestFg(){
        fgTarget=saved.EnableFg;
        fgRate=fgTarget?(session.LiveRate?saved.Rate:session.Rate):1;
        fgAccepted=false;
        fgDeadline=UnityEngine.Time.realtimeSinceStartup+15;
        fgGood=fgMismatch=fgAttempts=0;
        fgSent=false;waitingFg=true;
        fgSample=DX.fw_count(9);
        fgBefore=DX.fw_count(0);
        if(session.LiveRate){
            if(!Foreground()||!Active||capture==null){
                FinishFg(false,"已保存，请在游戏前台渲染时重新应用");return;
            }
            if(DX.dlssgCommand(fgRate)!=0){
                FinishFg(false,"帧生成后端忙，请稍后重试");return;
            }
            Report("DLSS-G submitted "+fgRate+"x");
        }
    }
    void FinishFg(bool confirmed,string message){
        waitingFg=false;
        fgUnknown=!confirmed;
        if(confirmed){
            session.EnableFg=fgTarget;
            if(fgTarget)session.Rate=fgRate;
        }
        string pending=session.RestartItems(saved);
        notice=message+(pending==""?"":"，"+pending+"需重启");
        Report("DLSS-G live rate="+fgRate+"x confirmed="+confirmed+" samples="+fgGood+" "+notice);
        if(opened)Draw();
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
        if(!Foreground()||UnityEngine.Time.realtimeSinceStartup>fgDeadline||DX.fw_count(3)!=0){
            if(session.LiveRate)DX.dlssgCommand(-1);
            FinishFg(false,"已保存，插帧未确认，可在前台重试或重启");return;
        }
        if(session.LiveRate&&!fgAccepted){
            int ack=DX.dlssgCommand(0);
            if(ack==0)return;
            if(ack!=fgRate){
                FinishFg(false,ack==-2?"超出后端支持的倍率，请调低倍率":"后端拒绝切换，请检查帧生成配置");return;
            }
            fgAccepted=true;
            fgSample=DX.fw_count(9);fgBefore=DX.fw_count(0);
            Report("DLSS-G accepted "+fgRate+"x, checking output");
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
            Report("DLSS-G output="+frames+" target="+fgRate+" consecutive="+fgGood);
            if(fgGood>=3)FinishFg(true,fgTarget?"已确认 DLSS 插帧 "+fgRate+"×":"已确认暂停插帧");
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
