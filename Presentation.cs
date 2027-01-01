// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using BepInEx;
using BepInEx.Configuration;
using UnityEngine;
using UnityEngine.UI;

public sealed partial class FrameWeave {
    const int PresentationTab=8;
    ConfigEntry<int> windowMode;
    ConfigEntry<bool> windowFit,windowCheck,windowResume,windowRelease;
    readonly PresentationWindow desktop=new PresentationWindow();
    float windowNext;
    bool windowPaused,windowBusy;
    Text windowState,windowOverlays,windowFlip;
    void BindPresentation(){
        windowMode=Config.Bind<int>("Presentation","Mode",1,"0 off, 1 auto on fullscreen overlay conflict, 2 foreground topmost");
        windowMode.Value=Mathf.Clamp(windowMode.Value,0,2);
        windowCheck=Config.Bind<bool>("Presentation","DetectOverlays",true,"Check layered topmost windows above VaM");
        windowFit=Config.Bind<bool>("Presentation","FitBorderless",false,"Remove borders only if client dimensions match the monitor");
        windowRelease=Config.Bind<bool>("Presentation","ReleaseOnBlur",true,"Release forced topmost when losing focus. Auto always releases.");
        windowResume=Config.Bind<bool>("Presentation","ResumeOnFocus",true,"Resume automatically on focus");
    }
    void OnApplicationFocus(bool active){
        windowNext=0;
        if(!active)ReleasePacing("游戏窗口失焦");
        if(!active)ShowOriginal(false);
        if(!active&&profiling)InvalidateSample("窗口失焦");
        if(active||windowMode==null)return;
        BlurPresentation();
    }
    void BlurPresentation(){
        if(!windowResume.Value&&windowMode.Value!=0)windowPaused=true;
        if(windowMode.Value!=2||windowRelease.Value||windowPaused)desktop.Unpin();
    }
    void OnDisable(){StopLegacyVr();StopCapture();cameraRefresh=true;ReleasePacing(null);StopMonitor();ReleasePresentation();}
    void OnDestroy(){ReleasePacing(null);ReleasePresentation();}
    void ReleasePresentation(){
        desktop.Restore();
        windowNext=0;
    }
    void TickPresentation(){
        bool page=opened&&advanced&&tab==PresentationTab;
        if(windowBusy||windowMode==null||Time.realtimeSinceStartup<windowNext)return;
        if(!page&&windowMode.Value==0&&!desktop.Changed)return;
        windowNext=Time.realtimeSinceStartup+.5f;
        windowBusy=true;
        try{
            if(dx12||UnityEngine.XR.XRSettings.enabled){
                desktop.Restore();desktop.State="仅支持桌面 DX11";return;
            }
            var h=GetForegroundWindow();
            if(!desktop.IsGame(h)||!Application.isFocused){
                if(desktop.HadFocus)BlurPresentation();
                desktop.HadFocus=false;
                desktop.State="窗口失焦";
                return;
            }
            desktop.HadFocus=true;
            desktop.Apply(h,windowPaused?0:windowMode.Value,windowFit.Value,windowCheck.Value);
            if(windowPaused)desktop.State="已暂停，点击「重新检测」恢复";
        }catch(Exception e){
            desktop.Restore();
            windowPaused=true;
            desktop.State="调整失败，已暂停";
            Logger.LogWarning("Presentation: "+e.Message);
        }finally{windowBusy=false;}
    }
    void ChangePresentation(){
        windowPaused=false;windowNext=0;
        if(windowMode.Value==0)desktop.Restore();
        else if(!windowFit.Value)desktop.RestoreBorder();
        TickPresentation();Persist();
    }
    void PresentationOptions(){
        Label("独立翻转优化",36,134,200,36,17,Paper,true,control:true);
        Select("WindowMode",new[]{"关闭","自动","强制置顶"},windowMode.Value,282,135,427,
            delegate(int i){windowMode.Value=i;ChangePresentation();},ready&&!dx12,1);
        Label(windowMode.Value==2?"强制模式也会置顶普通窗口。置顶可能遮挡其他应用或浮层。":
            "自动模式仅在全屏画面上方检测到置顶浮层时提升 VaM 层级。",36,175,671,28,14,Soft);
        Label("无边框全屏适配",36,212,141,34,15,Paper,control:true);
        Select("WindowFit",new[]{"关","开"},windowFit.Value?1:0,216,212,120,delegate(int i){windowFit.Value=i!=0;ChangePresentation();},!dx12);
        Label("浮层冲突检测",381,212,169,34,15,Paper,control:true);
        Select("WindowCheck",new[]{"关","开"},windowCheck.Value?1:0,589,212,120,delegate(int i){windowCheck.Value=i!=0;ChangePresentation();},!dx12,1);
        Label("失焦时取消置顶",36,263,141,34,15,Paper,control:true);
        Select("WindowRelease",new[]{"关","开"},windowMode.Value!=2||windowRelease.Value||!windowResume.Value?1:0,216,263,120,
            delegate(int i){windowRelease.Value=i!=0;ChangePresentation();},!dx12&&windowMode.Value==2&&windowResume.Value,1);
        Label("回到前台重新优化",381,263,169,34,15,Paper,control:true);
        Select("WindowResume",new[]{"关","开"},windowResume.Value?1:0,589,263,120,delegate(int i){windowResume.Value=i!=0;ChangePresentation();},!dx12,1);
        Fill(body,"PresentationStatus",35,314,676,119,Track);
        windowState=Label("",49,321,505,32,16,Green,true,control:true);
        Key("WindowRescan","重新检测",576,322,120,30,delegate{Change(delegate{windowPaused=false;windowNext=0;TickPresentation();});},false,ready&&!dx12,14);
        Label("浮层",49,359,60,30,14,Soft);
        windowOverlays=Label("",118,359,578,30,14,Paper);
        Label("呈现",49,393,60,30,14,Soft);
        windowFlip=Label("",118,393,578,30,14,Paper);
        Label("无边框适配要求游戏分辨率与显示器一致。自动模式失焦后会取消插件置顶。\n浮层检测关闭时自动置顶暂停。翻转状态取自 Streamline 最近一次报告。",36,440,675,61,14,Soft);
        windowNext=0;TickPresentation();RefreshPresentationPage();
    }
    void RefreshPresentationPage(){
        if(!windowState)return;
        windowState.text=desktop.State;
        windowOverlays.text=!windowCheck.Value?"检测已关闭":ShortName(desktop.Overlays,39);
        windowFlip.text=(!ready||dx12||!Dlssg||!session.EnableFg||UnityEngine.XR.XRSettings.enabled?
            "暂无 DX11 DLSS-G 报告":desktop.FlipReport());
    }

    sealed class PresentationWindow {
        [StructLayout(LayoutKind.Sequential)] struct R {public int l,t,r,b;}
        [StructLayout(LayoutKind.Sequential)] struct Monitor {public int size; public R bounds,work; public uint flags;}
        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h,uint flags);
        [DllImport("user32.dll",EntryPoint="GetMonitorInfoW")] static extern bool MonitorInfo(IntPtr m,ref Monitor info);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h,out R r);
        [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr h,out R r);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h,uint cmd);
        [DllImport("user32.dll")] static extern IntPtr GetTopWindow(IntPtr parent);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr h);
        [DllImport("user32.dll",EntryPoint="GetWindowLongW")] static extern int Style(IntPtr h,int n);
        [DllImport("user32.dll",EntryPoint="SetWindowLongW")] static extern int SetStyle(IntPtr h,int n,int value);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h,IntPtr after,int x,int y,int w,int height,uint flags);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h,int attr,out int value,int size);
        const int Topmost=8,Layered=0x80000,Frame=0xCF0000,Popup=unchecked((int)0x80000000);
        const uint KeepGeometry=0x213,ChangeFrame=0x234; // NOACTIVATE | NOOWNERZORDER, plus geometry or frame flags
        [DllImport("user32.dll",EntryPoint="GetClassNameW",ExactSpelling=true,CharSet=CharSet.Unicode)]
        static extern int ReadClass(IntPtr h,[Out] char[] chars,int length);
        readonly char[] classBuffer=new char[128];
        string ClassOf(IntPtr h){
            int n=ReadClass(h,classBuffer,classBuffer.Length);
            return n>0?new string(classBuffer,0,n):"";
        }
        IntPtr pin,border;
        R saved;
        int original;
        public string State="等待前台游戏窗口",Overlays="等待检测";
        public bool HadFocus;
        public bool Changed {get{return pin!=IntPtr.Zero||border!=IntPtr.Zero;}}
        public bool IsGame(IntPtr h){
            uint pid;
            return h!=IntPtr.Zero&&GetWindowThreadProcessId(h,out pid)!=0&&pid==GetCurrentProcessId()&&
                ClassOf(h)=="UnityWndClass"&&GetWindow(h,4)==IntPtr.Zero;
        }
        static bool Pinned(IntPtr h){return (Style(h,-20)&Topmost)!=0;}
        public void Unpin(){
            var h=pin;
            if(h==IntPtr.Zero)return;
            if(!IsGame(h)||!Pinned(h)||SetWindowPos(h,new IntPtr(-2),0,0,0,0,KeepGeometry))pin=IntPtr.Zero;
        }
        public void RestoreBorder(){
            var h=border;
            if(h==IntPtr.Zero)return;
            if(!IsGame(h)){border=IntPtr.Zero;return;}
            int style=Style(h,-16);
            if(style==0||SetStyle(h,-16,(style&~(Frame|Popup))|(original&(Frame|Popup)))==0)return;
            if(SetWindowPos(h,IntPtr.Zero,saved.l,saved.t,saved.r-saved.l,saved.b-saved.t,ChangeFrame))border=IntPtr.Zero;
        }
        public void Restore(){Unpin();RestoreBorder();}
        static bool Same(R a,R b){return a.l==b.l&&a.t==b.t&&a.r==b.r&&a.b==b.b;}
        bool Fit(IntPtr h,R rect,R screen){
            int style=Style(h,-16);
            if(style==0||IsZoomed(h))return false;
            original=style;saved=rect;
            if(SetStyle(h,-16,(style&~Frame)|Popup)==0)return false;
            border=h;
            if(SetWindowPos(h,IntPtr.Zero,screen.l,screen.t,screen.r-screen.l,screen.b-screen.t,ChangeFrame))return true;
            RestoreBorder();return false;
        }
        // Inspect visible layered windows above our own HWND. Do not read captions or change other windows.
        bool Detect(IntPtr h,R rect){
            string found="";
            // The desktop may have hundreds of invisible windows. Walk from the front,
            // stopping at Unity or after finding two overlapping layers.
            IntPtr w=GetTopWindow(IntPtr.Zero);
            for(int n=0;n<2048&&w!=IntPtr.Zero&&w!=h;n++,w=GetWindow(w,2)){
                int ex=Style(w,-20);
                if((ex&(Topmost|Layered))!=(Topmost|Layered)||!IsWindowVisible(w)||IsIconic(w))continue;
                uint pid;R r;int hidden;
                if(GetWindowThreadProcessId(w,out pid)==0||pid==GetCurrentProcessId()||!GetWindowRect(w,out r)||
                   Math.Min(r.r,rect.r)-Math.Max(r.l,rect.l)<16||Math.Min(r.b,rect.b)-Math.Max(r.t,rect.t)<16||
                   (DwmGetWindowAttribute(w,14,out hidden,4)==0&&hidden!=0))continue;
                string label=ClassOf(w);
                if(label.Length==0)continue;
                if(label=="#32770"||label=="Shell_TrayWnd"||label=="Shell_SecondaryTrayWnd"||label=="#32768")continue;
                if(label=="CEF-OSC-WIDGET")label="NVIDIA 浮层";
                else{
                    if(label.StartsWith("Chrome_WidgetWin_",StringComparison.Ordinal))label="Chromium 浮层";
                    try{using(var proc=System.Diagnostics.Process.GetProcessById((int)pid)){
                        string app=proc.ProcessName;
                        if(!string.IsNullOrEmpty(app))label=app;
                    }}catch(ArgumentException){}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
                }
                if(label.Length>28)label=label.Substring(0,27)+"…";
                if(found.Length>0){found+="、"+label;break;}
                found=label;
            }
            if(found.Length>0)Overlays="检测到 "+found;
            else if(pin==h&&Overlays.StartsWith("检测到 ",StringComparison.Ordinal))Overlays="已越过 "+Overlays.Substring(4);
            else if(pin!=h||!Overlays.StartsWith("已越过 ",StringComparison.Ordinal))Overlays="未发现上方置顶浮层";
            return found.Length!=0;
        }
        public void Apply(IntPtr h,int mode,bool fit,bool detect){
            if(pin!=h||mode==0||(!detect&&mode==1))Unpin();
            if(border!=h||mode==0||!fit)RestoreBorder();
            if((pin!=IntPtr.Zero&&pin!=h)||(border!=IntPtr.Zero&&border!=h)){State="正在恢复原窗口";return;}
            R rect,client;
            var info=new Monitor{size=Marshal.SizeOf(typeof(Monitor))};
            if(!IsWindowVisible(h)||IsIconic(h)||!GetWindowRect(h,out rect)||!GetClientRect(h,out client)||
               !MonitorInfo(MonitorFromWindow(h,2),ref info)){
                Unpin();State="等待可见的游戏窗口";return;
            }
            var screen=info.bounds;
            bool matches=client.r==screen.r-screen.l&&client.b==screen.b-screen.t;
            if(border==h&&(!matches||!Same(screen,rect))){
                Unpin();RestoreBorder();State="窗口尺寸改变，已退出适配";return;
            }
            if(fit&&mode!=0&&matches&&!Same(rect,screen)&&border==IntPtr.Zero&&GetForegroundWindow()==h){
                if(!Fit(h,rect,screen)){Unpin();State="无法适配，请使用无边框全屏";return;}
                rect=screen;
            }
            bool full=matches&&Same(rect,screen);
            bool conflict=detect&&Detect(h,rect);
            string layout=full?"全屏覆盖":"普通窗口";
            if(mode==0){State=layout+"  ·  优化关闭";return;}
            if(mode==1&&(!full||!detect)){
                Unpin();State=layout+(!full?"  ·  等待全屏覆盖":"  ·  自动检测已关");return;
            }
            bool top=Pinned(h);
            if(!top)pin=IntPtr.Zero;
            if((mode==2||conflict)&&(!top||conflict)){
                if(GetForegroundWindow()!=h||!SetWindowPos(h,new IntPtr(-1),0,0,0,0,KeepGeometry)||!Pinned(h)){
                    State=layout+"  ·  未能置顶";return;
                }
                if(!top)pin=h;
                if(GetForegroundWindow()!=h){Unpin();return;}
                top=true;
            }
            State=layout+(pin==h?"  ·  插件已置顶":top?"  ·  原窗口已置顶":"  ·  自动待机");
        }

        // Streamline reports changes, not a sample for every frame. Only read while this page is open.
        long offset;
        string lastReport;
        DateTime start;
        public string FlipReport(){
            const string missing="暂无记录，可用 PresentMon 核实";
            try{
                if(start==default(DateTime)){
                    using(var p=System.Diagnostics.Process.GetCurrentProcess())start=p.StartTime.ToUniversalTime();
                }
                string path=Path.Combine(Paths.GameRootPath,"OptiScaler.log");
                if(File.GetLastWriteTimeUtc(path)<start)return missing;
                using(var f=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
                    long end=f.Length;
                    if(end<offset){offset=0;lastReport=null;}
                    if(end>offset){
                        f.Position=Math.Max(offset,end-(offset==0?4194304:131072));
                        var buf=new byte[(int)(end-f.Position)];
                        int read=f.Read(buf,0,buf.Length);
                        int lf=read==0?-1:Array.LastIndexOf(buf,(byte)10,read-1,read);
                        if(lf>=0){
                            offset=f.Position-read+lf+1;
                            string data=Encoding.ASCII.GetString(buf,0,lf+1);
                            const string key="fullscreen iFlip is ";
                            int pos=data.LastIndexOf(key,StringComparison.Ordinal);
                            if(pos>=0&&pos+key.Length<data.Length){
                                int begin=data.LastIndexOf('\n',pos)+1;
                                string line=data.Substring(begin,pos-begin);
                                if(line.Contains("checkGsyncAndVsync")){
                                    char code=data[pos+key.Length];
                                    string stamp=line.Length>=10&&line[0]=='['?line.Substring(1,8):"";
                                    lastReport=code=='1'?"独立翻转":code=='0'?"未进入独立翻转":null;
                                    if(lastReport!=null)lastReport+="    Streamline 最近报告  "+stamp;
                                }
                            }
                        }
                    }
                }
                return lastReport??missing;
            }catch(IOException){return missing;}catch(UnauthorizedAccessException){return missing;}
            catch(NotSupportedException){return missing;}catch(System.ComponentModel.Win32Exception){return missing;}
        }
    }
}
