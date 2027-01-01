using System;
using System.IO;
using BepInEx;
using BepInEx.Configuration;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

[assembly: System.Reflection.AssemblyVersion("0.3.3.0")]
[assembly: System.Reflection.AssemblyInformationalVersion("0.3.3-preview")]
[BepInPlugin("local.vam.frameweave","FrameWeave","0.3.3")]
public sealed partial class FrameWeave:BaseUnityPlugin
{
    Font font;
    RectTransform canvas;
    CanvasScaler scaler;
    ConfigEntry<bool> srOn,rcas,jitter,exposure,uiSplit,nativeDetail,nativeRcas;
    internal bool profiling;
    // Use the running preset, never a pending change or the legacy AutoPresetBUI flag.
    bool AutoB {get{return ready&&session.RequiresUiLayers(dx12);}}
    bool WantsUi {get{return uiSplit.Value||AutoB;}}
    internal bool UseUiSplit {get{return ready&&!dx12&&WantsUi&&DX.uiStatus!=null&&Active&&
        session.Fg==0&&(waitingFg?fgTarget:session.EnableFg)&&!fgUnknown;}}
    string UiSplitLabel(){
        if(!WantsUi)return "UI 分离 · 关";
        if(DX.uiStatus==null)return AutoB?"B 缺图层 · 需更新后端":"UI 分离 · 后端缺失";
        if(!UseUiSplit)return AutoB?"B 自动补层 · 待机":"UI 分离 · 待机";
        int s=DX.uiStatus(0);
        if(AutoB){
            if(s==-1)return "B 缺图层 · ReShade";
            if(s<0||DX.fw_count(3)!=0)return "B 缺图层 · 已回退";
            return s==1?"B 图层 · 已提交":"B 图层 · 等待提交";
        }
        if(s==-1)return "ReShade · 已回退";
        if(s<0)return "UI 分离 · 已回退";
        return s==1?"UI 分离 · 已提交":"UI 分离 · 等待";
    }
    ConfigEntry<int> quality,power;
    ConfigEntry<float> scale,px,py;
    ConfigEntry<KeyboardShortcut> hotkey;
    RouteStore store;
    Routes session,saved,draft;
    bool supported,ready,advanced,opened,dx12,liveNr,nrRetry;
    string apiName;
    string ApiLabel(){
        if(!ready)return apiName+"  ·  后端未就绪";
        if(UnityEngine.XR.XRSettings.enabled)return apiName+"  ·  "+VrRuntime();
        if(openXrRequested)return apiName+"  ·  XR 未启动";
        if(!dx12&&session.LiveFgRoute&&!session.EnableFg&&!waitingFg&&!fgUnknown&&
           !NvidiaNr&&(!srOn.Value||NativeDetail))return "DX11  ·  桥接待机";
        if(renderSuspended)return "DX11  ·  原生回退";
        if(!Active&&(!srOn.Value||NativeDetail))return apiName+"  ·  原生";
        if(!Active)return apiName+"  ·  已暂停";
        if(DX.fw_count(3)!=0)return apiName+"  ·  渲染回退";
        if(!dx12&&Quality<0)return "DX11  ·  RCAS";
        if(NativeInput||(srOn.Value&&session.Bridge(dx12)))return "DX11  ·  桥接至 DX12";
        return apiName+"  ·  原生";
    }
    string gpu,notice,radeon;
    string SrLabel(){return session.Sr!=1?Routes.Engines[session.Sr]:session.Fsr4?"FSR 4 请求":"FSR 3.1";}
    string FsrOutput(){
        if(!session.Fsr4&&!dx12)return "FSR 3.1";
        int code=DX.fsrVersion==null?0:DX.fsrVersion(0);
        if(code<=0)return "FSR 版本待确认";
        return (session.Fsr4&&code<40000?"回退 ":"")+"FSR "+(code/10000)+"."+(code/100%100)+"."+(code%100);
    }
    float sampleAt,scan;
    WeaveCamera capture;
    // Camera discovery serves monitoring and hot toggles even without a render hook.
    Camera manualCamera,outputCamera,sourceCamera;
    bool HasSource {get{return sourceCamera&&sourceCamera.isActiveAndEnabled&&outputCamera&&outputCamera.isActiveAndEnabled;}}
    bool CaptureReady {get{return capture&&capture.CameraActive;}}
    Camera[] cameraBuffer=new Camera[8];
    readonly System.Collections.Generic.List<Camera> views=new System.Collections.Generic.List<Camera>();
    int previousCameraCount=-1,previousMask;
    CameraClearFlags previousClear;
    float cameraScan;
    bool cameraRefresh=true;
    bool DesktopView(Camera c){
        return c&&c.isActiveAndEnabled&&c.cameraType==CameraType.Game&&!c.stereoEnabled&&
            c.targetDisplay==0&&(!c.targetTexture||(capture&&capture.Redirects(c)))&&c.cullingMask!=0&&c.rect==new Rect(0,0,1,1);
    }
    bool WorldView(Camera c){
        if(!DesktopView(c))return false;
        string n=c.name;
        if(n=="MiniCamera"||n=="ScreenUICamera"||n=="ScreenCameraClear"||
           n.IndexOf("Preview",StringComparison.OrdinalIgnoreCase)>=0||
           n.IndexOf("Mirror",StringComparison.OrdinalIgnoreCase)>=0||
           n.IndexOf("Reflection",StringComparison.OrdinalIgnoreCase)>=0)return false;
        if(n=="MonitorRig"||n=="MainWindowCamera")return true;
        // Only opaque, full-screen game cameras can replace the desktop view.
        return !c.orthographic&&(c.cullingMask&1)!=0&&
            (c.clearFlags==CameraClearFlags.Color||c.clearFlags==CameraClearFlags.Skybox);
    }
    Camera FilterSource(Camera parent){
        if(parent.clearFlags!=CameraClearFlags.Depth&&parent.clearFlags!=CameraClearFlags.Nothing)return parent;
        Camera best=null;
        var t=parent.transform;
        for(int i=0;i<t.childCount;i++){
            var child=t.GetChild(i).GetComponent<Camera>();
            if(!DesktopView(child)||child.depth>=parent.depth||(child.cullingMask&parent.cullingMask)!=0)continue;
            if(child.name=="Moyashi_PostProcessingCamera"||child.name=="CopiedMainCamera")return child;
            if(!WorldView(child))continue;
            if(!best||child.depth>best.depth)best=child;
        }
        return best;
    }
    // Auto considers VaM's desktop outputs and explicitly tagged game cameras.
    // Other full-screen cameras can be selected manually for the current scene.
    void ScanCameras(int total,bool render){
        cameraScan=Time.unscaledTime+.25f;
        previousCameraCount=total;
        if(cameraBuffer.Length<total)cameraBuffer=new Camera[total+4];
        int count=Camera.GetAllCameras(cameraBuffer);
        Camera target=null;
        views.Clear();
        for(int i=0;i<count;i++){
            var c=cameraBuffer[i];cameraBuffer[i]=null;
            if(!c)continue;
            if(dx12){
                if(c.name=="MonitorRig"&&c.isActiveAndEnabled)target=c;
                continue;
            }
            if(!WorldView(c))continue;
            views.Add(c);
            if(c.name!="MonitorRig"&&c.name!="MainWindowCamera"&&!c.CompareTag("MainCamera"))continue;
            if(!target||c.depth>target.depth||(c.depth==target.depth&&c.name=="MonitorRig"))target=c;
        }
        if(!target&&views.Count==1)target=views[0];
        if(manualCamera&&views.Contains(manualCamera))target=manualCamera;
        else manualCamera=null;
        outputCamera=target;
        if(target){
            previousMask=target.cullingMask;previousClear=target.clearFlags;
            if(!dx12)target=FilterSource(target);
        }
        sourceCamera=target;
        // Even an identity OnRenderImage makes Unity render through an intermediate
        // target. Do not add or re-enable the effect until a client needs it.
        if(!render||!target){
            if(capture&&!target)Report("Capture paused: no desktop world camera");
            StopCapture();
            return;
        }
        if(CaptureReady&&capture.Source==target)return;
        var before=capture;
        capture=target.GetComponent<WeaveCamera>()??target.gameObject.AddComponent<WeaveCamera>();
        if(before&&before!=capture)before.Detach(dx12?null:capture);
        capture.Attach(this);
        Report("Capture camera: "+target.name+" id="+target.GetInstanceID()+" depth="+target.depth+
            " output="+outputCamera.name+" mode="+(manualCamera?"manual":"auto"));
    }
    void StopCapture(){
        if(capture)capture.Detach();
        capture=null;
    }
    void LateUpdate(){
        WeaveCamera.Drain(false);
        if(!ready)return;
        if(UnityEngine.XR.XRSettings.enabled){
            if(capture)StopCapture();
            TickLegacyVr();
            return;
        }
        if(vrCapture)StopLegacyVr();
        bool render=Active;
        int total=Camera.allCamerasCount;
        if(!cameraRefresh&&Time.unscaledTime<cameraScan&&total==previousCameraCount&&
            ((!outputCamera&&!capture)||(HasSource&&
            outputCamera.cullingMask==previousMask&&outputCamera.clearFlags==previousClear&&
            (render?CaptureReady:!capture)&&(dx12||DesktopView(sourceCamera)))))return;
        cameraRefresh=false;
        ScanCameras(total,render);
    }
    internal bool DetailAvailable {get{return ready&&!dx12&&session.Sr==0&&(Independent||(session.Adapter==0&&session.Fg==0));}}
    internal bool NativeDetail {get{return DetailAvailable&&srOn.Value&&quality.Value==5&&nativeDetail.Value;}}
    internal bool Independent {get{return !dx12&&DX.nativeInput!=IntPtr.Zero;}}
    internal bool NativeInput {get{return Independent&&session.NeedsNativeInput(srOn.Value,NativeDetail,waitingFg||fgUnknown)
        &&(session.Adapter!=3||LegacyActive||session.EnableFg||waitingFg||fgUnknown);}}
    public bool Active {get{return ready&&!renderSuspended&&!UnityEngine.XR.XRSettings.enabled&&
        (NativeInput||(NativeDetail?!Independent&&Dlssg:srOn.Value||Strength>0));}}
    internal bool LegacyActive {get{return session.Adapter==3&&legacyError==null;}}
    internal Neural LegacyValues {get{return session.Legacy;}}
    internal string legacyError;
    internal int legacyFrames;
    internal void LegacyFailed(Exception ex){
        legacyError=ex.Message;Logger.LogWarning("VamDlssNr fallback: "+ex);
    }
    public bool NvidiaNr {get{return session.Adapter==1;}}
    internal bool DlssColorUav {get{return !dx12&&session.Sr==0&&(session.Adapter==0||session.Adapter==3);}}
    // Keep sampling after suspension so that a resume can be verified.
    // This flag selects Streamline telemetry and input submission, including the XeFG provider.
    public bool Dlssg {get{return (session.EnableFg||session.LiveFgRoute)&&(session.Fg==0||session.Enhanced);}}
    // Code 5 only specifies equal input/output dimensions in the transport.
    // The native input event selects a copy pass instead of an AA model.
    public int Quality {get{return NativeInput?5:srOn.Value?quality.Value:-1;}}
    public bool Exposure {get{return exposure.Value;}}
    public bool Jitter {get{return srOn.Value&&!NativeDetail&&jitter.Value;}}
    public int SelectedPreset {get{return NativeInput||session.Model==0?0:10+session.Model;}}
    public float Strength {get{return !NativeDetail&&rcas.Value&&(srOn.Value||nativeRcas.Value||dx12)?power.Value*.1f:0;}}
    public void Report(string s){Logger.LogInfo(s);}
    DX.DlssgCommand bootGuard;
    float bootStarted;
    bool showRecovery;
    void ReadStartup(){
        bootStarted=Time.realtimeSinceStartup;
        bootGuard=DX.BootGuard();
        int stage=bootGuard==null?0:bootGuard(0);
        if(stage<=0){
            session=store.Read();
            if(stage<0)Logger.LogWarning("启动保护标记被占用或不可写，本次无法记录启动状态");
            if(!session.EnableFg||stage<0)bootGuard=null;
            return;
        }
        string[] stages={"","图形后端启动","Streamline 初始化","设备绑定","首次渲染"};
        string at=stage<stages.Length?stages[stage]:"帧生成启动";
        notice="上次在"+at+"阶段中断，已自动关闭帧生成。";
        showRecovery=true;
        try{
            session=store.RecoverFg();
            FinishStartup();
        }catch(IOException e){
            RecoveryWriteFailed(e);
        }catch(UnauthorizedAccessException e){
            RecoveryWriteFailed(e);
        }
        Logger.LogWarning(notice);
    }
    void RecoveryWriteFailed(Exception ex){
        // The early backend has already suppressed FG. Keep the marker for another attempt.
        bootGuard=null;
        session=store.Read();
        session.DisableFgRoute();
        notice="上次启动中断，本次已关闭帧生成。配置写入失败，请检查权限。";
        Logger.LogWarning(ex.Message);
    }
    void FinishStartup(){
        if(bootGuard==null)return;
        bootGuard(1);bootGuard=null;
        Report("FrameWeave startup guard cleared");
    }
    void Persist(){Config.Save();}
    void Awake(){
        useGUILayout=false;
        try{
            Config.SaveOnConfigSet=false;
            motion=Config.Bind<bool>("Panel","Motion",true,"Short transitions in the control panel");
            scale=Config.Bind<float>("Panel","Scale",Mathf.Clamp(Screen.height/1080f,1,2),"UI scale");
            px=Config.Bind<float>("Panel","X",24f,"Left position");
            py=Config.Bind<float>("Panel","Y",36f,"Top position");
            hotkey=Config.Bind<KeyboardShortcut>("Panel","Shortcut",new KeyboardShortcut(KeyCode.F10),"Toggle FrameWeave");
            srOn=Config.Bind<bool>("Render","Enabled",true,"Super resolution");
            nativeDetail=Config.Bind<bool>("Render","NativeDetail",false,"Use native resolution without temporal AA or sharpening at quality 5");
            uiSplit=Config.Bind<bool>("Render","UIRecomposition",false,"Experimental DX11 DLSS-G loading panel and monitor menu separation");
            quality=Config.Bind<int>("Render","Quality",0,"NGX quality 0..5");
            jitter=Config.Bind<bool>("Render","Jitter",true,"Temporal sampling");
            exposure=Config.Bind<bool>("Render","AutoExposure",true,"Automatic exposure");
            nativeRcas=Config.Bind<bool>("RCAS","WhenSROff",false,"Also sharpen native frames when super resolution is switched off");
            rcas=Config.Bind<bool>("RCAS","Enabled",false,"Apply contrast adaptive sharpening after upscaling");
            power=Config.Bind<int>("RCAS","Strength",3,"1..10");
            power.Value=Mathf.Clamp(power.Value,1,10);quality.Value=Mathf.Clamp(quality.Value,0,5);
            scale.Value=Mathf.Clamp(scale.Value,.75f,2.5f);
            BindPresentation();
            BindPacing();
            BindLegacyVr();
            gpu=SystemInfo.graphicsDeviceName;
            radeon=Routes.RadeonModel(SystemInfo.graphicsDeviceVendorID,gpu);
            supported=Routes.SupportsInt8(SystemInfo.graphicsDeviceVendorID,gpu);
            var api=SystemInfo.graphicsDeviceType;
            dx12=api==GraphicsDeviceType.Direct3D12;
            apiName=dx12?"DX12":api==GraphicsDeviceType.Direct3D11?"DX11":api.ToString();
            store=new RouteStore(Paths.GameRootPath,dx12);
            ReadStartup(); saved=session.Copy(); draft=session.Copy();
            savedChoice=lastAdapterChoice=draft.Adapter!=0?draft.Adapter:SystemInfo.graphicsDeviceVendorID==0x1002?2:1;
            if(session.Adapter==2){
                try{AmdAdapter.Start(Paths.GameRootPath,SystemInfo.graphicsDeviceVendorID,session.Nr);amdLoaded=true;}
                catch(Exception ex){Logger.LogWarning(ex);notice="AMD 适配器加载失败，详见日志";}
            }
            Persist();
            font=Font.CreateDynamicFontFromOSFont(new string[]{"Microsoft YaHei","SimHei","Arial","Segoe UI Symbol"},16);
            var go=new GameObject("FrameWeave",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster));
            DontDestroyOnLoad(go);canvas=(RectTransform)go.transform;
            var c=go.GetComponent<Canvas>();c.renderMode=RenderMode.ScreenSpaceOverlay;c.sortingOrder=32000;
            scaler=go.GetComponent<CanvasScaler>();scaler.scaleFactor=scale.Value;
            go.SetActive(false);
            if(!dx12&&api!=GraphicsDeviceType.Direct3D11)throw new NotSupportedException(apiName);
            DX.Start(Path.GetDirectoryName(Info.Location),Paths.GameRootPath,dx12);
            if(!Independent&&!srOn.Value&&(session.EnableFg||session.Adapter==1)){
                srOn.Value=true;
                notice=dx12?"原生 DX12 暂不支持独立输入，本次启用超分":"请同步更新 winmm.dll，本次启用超分";
            }
            session.DetectLiveRate(DX.dlssgCommand!=null,DX.extendedRate,DX.xeCommand!=null);
            BeginXe();
            liveNr=DX.nrSubmit!=null&&session.Adapter!=2&&!session.Fsr4&&
                SystemInfo.graphicsDeviceVendorID==0x10de&&System.Text.RegularExpressions.Regex.IsMatch(gpu,@"RTX [345]0\d\d");
            if(session.Adapter==3&&!UnityEngine.XR.XRSettings.enabled){
                try{CheckLegacy();}catch(Exception e){LegacyFailed(e);}
            }
            Report("NR live controls="+liveNr);
            ready=true;
            Report((session.StockXe?"XeFG":"DLSS-G")+" live rate control="+session.LiveRate+" Xe live="+session.LiveXe);
            Report("Standalone "+ApiLabel()+" | "+gpu+" | SR "+(srOn.Value?Routes.Engines[session.Sr]:"off")+" | FG "+(session.EnableFg?session.FgName+" "+session.RateLabel:"off")+" | NR "+session.Adapter+" | RCAS "+Strength);
        }catch(Exception ex){Logger.LogError(ex);}
    }
    void Advanced(){Navigate(advanced?HomeTab:0);}
    void Close(){
        ShowOriginal(false);RememberPage();ClearShortcutEdit();ResetNrPage();
        opened=false;menu=false;popup=null;RestoreSubpage();
        canvas.gameObject.SetActive(false);
    }
    string ApplyHint(bool dirty,string idle){
        if(waitingFg)return "正在检查帧生成切换结果，请保持游戏在前台";
        if(notice!=null)return notice;
        Routes next=dirty?draft:saved;
        string pending=session.RestartItems(next);
        bool live=session.CanChangeModel(next)&&session.Model!=next.Model;
        if(session.CanChangeRate(next))return (next.EnableFg?"应用后切换至 ":"下次开启插帧时使用 ")+next.RateLabel+(pending==""?"":"，"+pending+"需重启");
        if(session.CanToggleFg(next))return "应用后尝试切换帧生成"+(pending.Length==0?"，请保持游戏在前台":"，"+pending+"需重启");
        if(pending.Length!=0)
            return (dirty?(live?"可切换超分模型，":"应用后，"):"已保存，")+pending+"需重启";
        if(live)return dirty?"应用后切换 DLSS 超分模型，无需重启":"点击应用以切换已读取的模型";
        if(dirty&&liveNr&&(draft.Adapter!=saved.Adapter||!draft.Nr.Same(saved.Nr)||!draft.Legacy.Same(saved.Legacy)))
            return draft.Adapter!=0?"NR 实时预览中，点击应用并保存以保留下次设置":"神经渲染已关，点击应用并保存以保留下次设置";
        return dirty?"点击应用并保存":idle;
    }
    bool CanApply(){
        return !waitingFg&&(!draft.Same(saved)||(session.CanChangeModel(draft)&&session.Model!=draft.Model)||NeedsFgRequest(draft));
    }
    bool NeedsFgRequest(Routes next){
        return session.CanToggleFg(next)||(session.CanChangeRate(next)&&next.EnableFg)||
            (fgUnknown&&session.CanSwitchFg(next));
    }
    void Save(){
        if(!CanApply())return;
        int maxRate=RateLimit(draft);
        if(draft.EnableFg&&draft.Rate>maxRate)
            throw new IOException("当前 "+draft.FgName+" 最高支持 "+maxRate+"×，请调低倍率再应用");
        if(draft.Enhanced&&draft.EnableFg)CheckXeFiles();
        if(!Independent&&!srOn.Value&&(draft.EnableFg||draft.Adapter==1))throw new IOException("独立输入需要新版后端和桌面 DX11");
        if(draft.Fsr4&&radeon==null)throw new IOException("当前显卡请使用 FSR 3.1");
        if(draft.Adapter==1 && (SystemInfo.graphicsDeviceVendorID!=0x10de|| !System.Text.RegularExpressions.Regex.IsMatch(gpu,@"RTX [345]0\d\d")))
            throw new IOException("独立 INT8 模型需要 RTX 30 / 40 / 50");
        if(draft.Adapter==2 && SystemInfo.graphicsDeviceVendorID!=0x1002)
            throw new IOException("AMD 实验路径需要 Radeon 显卡，当前显卡不能应用");
        if(draft.Adapter==3){
            CheckLegacy();
            if(session.Adapter==3&&legacyError!=null)throw new IOException("旧版 NR 异常，请先关闭后重新选择");
        }
        if(draft.Adapter==2)AmdAdapter.Check(Paths.GameRootPath,SystemInfo.graphicsDeviceVendorID);
        PreviewNr();
        if(nrRetry)throw new IOException("正在切换神经渲染，请稍后保存");
        if(!draft.Same(saved)){store.Save(draft,supported);saved=draft.Copy();}
        savedChoice=NrChoice;
        int previous=session.Model;
        session.ApplyLive(saved);
        bool changed=previous!=session.Model;
        if(changed)Report("DLSS SR preset request "+Routes.Models[previous]+" -> "+Routes.Models[session.Model]);
        string pending=session.RestartItems(saved);
        string result=!changed?"已保存":srOn.Value?"已请求切换超分模型":"下次开启超分时切换模型";
        notice=pending.Length==0?result:result+"，"+pending+"需重启";
        if(NeedsFgRequest(saved))RequestFg();
        else if(session.CanChangeRate(saved)&&!saved.EnableFg)notice+="，下次开启插帧时使用 "+saved.RateLabel;
    }
    void CheckSaved(){
        if(!session.LiveFgRoute&&!session.EnableFg)return;
        try{if(store.RepairRewrite())Report("Restored saved settings after OptiScaler SaveXeFG");}
        catch(Exception e){Logger.LogWarning(e.Message);}
    }
    void Reload(){
        if(waitingFg)return;
        RememberPage();StopCompare();CheckSaved();
        saved=store.Read();draft=saved.Copy();
        // With NR off the adapter is not encoded in the settings file. Restore the
        // selection that accompanied the saved values, including its subpage.
        if(saved.Adapter!=0)savedChoice=saved.Adapter;
        lastAdapterChoice=savedChoice;
        if(Section==3){LeaveNrPage();tab=nrTabs[NrChoice];RestoreSubpage();}
        notice="已重新读取磁盘配置";
    }
    void CheckLegacy(bool checkMask=true){
        if(!liveNr||!Independent)throw new IOException("旧版 NR 需要桌面 DX11 和 RTX 30 / 40 / 50");
        if(DX.finishNr==IntPtr.Zero)throw new IOException("请同步更新 WeaveDX 渲染组件");
        LegacyNr.Prepare();
        if(checkMask&&draft.Legacy["ControlMask"]!=0)LegacyNr.PrepareMask();
    }
    void PreviewNr(){
        if(compareMode!=0&&(!CanCompare||draft.Nr["ShowSkinMask"]!=0))StopCompare();
        nrRetry=false;
        if(!ready||!liveNr||draft.Adapter==2||UnityEngine.XR.XRSettings.enabled)return;
        if(draft.Adapter==3){
            try{CheckLegacy();}catch(Exception e){notice=e.Message;return;}
        }
        if(!draft.Legacy.Same(session.Legacy))session.Legacy=draft.Legacy.Copy();
        if(!Independent&&draft.Adapter==1&&!srOn.Value){notice="独立输入需要新版后端和桌面 DX11";return;}
        if(draft.Adapter==session.Adapter&&draft.Nr.Same(session.Nr))return;
        Neural values=session.Nr.WithLiveValues(draft.Nr,DX.nrV2);
        if(draft.Adapter==session.Adapter&&values.Same(session.Nr))return;
        if(draft.Adapter==1||NvidiaNr){
            var packet=new DX.NrPacket(draft.Adapter==1?1:0,session.Sr,values);
            int slot=DX.nrSubmit(ref packet,DX.nrV2?System.Runtime.InteropServices.Marshal.SizeOf(typeof(DX.NrPacket)):84);
            if(slot<0){nrRetry=true;return;}
            GL.IssuePluginEvent(DX.nrApply,slot);
        }
        if(draft.Adapter!=session.Adapter){legacyError=null;legacyFrames=0;}
        session.SetLiveNr(draft.Adapter,values);
    }
    void Change(Action change){
        notice=null;menu=false;
        try{change();PreviewNr();}catch(Exception ex){notice=ex.GetBaseException().Message;Logger.LogWarning(ex);}
        Draw();
    }
    bool renderSuspended,deviceLost,retryQueued;
    int renderFault,recoverySerial;
    void WatchRender(){
        if(dx12||!DX.canRecover||!ready)return;
        int code=DX.fw_count(3);
        if(retryQueued&&DX.fw_count(12)==recoverySerial)return;
        retryQueued=false;
        if(code==0||renderSuspended)return;
        renderFault=code;
        deviceLost=DX.deviceStatus()!=0;
        renderSuspended=true;
        Report("DX11 render suspended, using game camera. Error=0x"+code.ToString("X8")+" deviceLost="+deviceLost);
        if(opened)Draw();
    }
    void ToggleSr(){
        if(renderSuspended&&deviceLost){notice="显卡设备已丢失，请重启游戏";return;}
        if(renderSuspended){
            // Explicit retry only. A failing driver must never be retried every frame.
            recoverySerial=DX.fw_count(12);
            GL.IssuePluginEvent(DX.render,21);
            retryQueued=true;renderSuspended=false;
            notice="已重置图形处理，重新开启超分可重试";
        }
        if(!Independent&&srOn.Value&&(waitingFg||fgUnknown||session.EnableFg||session.Adapter==1||draft.EnableFg||draft.Adapter==1)){
            notice="独立输入需要新版后端和桌面 DX11";return;
        }
        srOn.Value=!srOn.Value;Persist();
    }
    void ToggleFg(){
        if(!Independent&&!draft.EnableFg&&!srOn.Value){notice="独立输入需要新版后端和桌面 DX11";return;}
        draft.EnableFg=!draft.EnableFg;
    }
    void Rate(int i){draft.Rate=draft.Fg==1?2:i+2;}
    void Update(){
        if(canvas==null){ReleasePacing("等待插件就绪");return;}
        if(ready&&(bootGuard!=null||showRecovery)){
            float elapsed=Time.realtimeSinceStartup-bootStarted;
            if(bootGuard!=null&&((capture!=null&&DX.fw_count(0)>=30)||elapsed>=60f))
                FinishStartup();
            if(showRecovery&&(HasSource||elapsed>=12f)){
                showRecovery=false;
                if(!opened){opened=true;canvas.gameObject.SetActive(true);Draw();}
            }
        }
        WatchRender();
        if(ready)TickPresentation();
        if(ready&&waitingFg)CheckFg();
        if(ready&&xeAssets!=null)TickXeRate();
        if(ready)TickPacing();
        if(nrRetry){PreviewNr();if(!nrRetry&&opened)Draw();}
        HandleShortcuts(KeyDown,KeyHeld);
        if(profiling)MonitorTick();
        if(ready&&Time.unscaledTime>scan){
            CheckSaved();
            scan=Time.unscaledTime+1;
        }
        if(!opened)return;
        AnimateControls();
        if(drawnWidth!=Screen.width||drawnHeight!=Screen.height||(!advanced||tab==SrTab||tab==FgTab)&&(drawnQuality!=quality.Value||drawnRate!=draft.Rate||drawnSr!=srOn.Value||drawnFg!=draft.EnableFg))Draw();
        Fit();
        if(Time.unscaledTime<sampleAt)return;
        sampleAt=Time.unscaledTime+.5f;
        if(advanced&&tab==1&&nrPage==2&&!nrHelp&&!compact&&!IsLegacyPage)RefreshNrInfo();
        if(advanced&&tab==5)RefreshCameraPage();
        if(advanced&&tab==PresentationTab)RefreshPresentationPage();
        if(advanced&&tab==7)RefreshPerf();
        if(!advanced)RefreshHome();
        if(vrInfo)vrInfo.text=LegacyVrStatus();
        if(apiLabel!=null)apiLabel.text=ApiLabel();
        if(uiLabel!=null)uiLabel.text=UiSplitLabel();
        if(paceLabel!=null)SetReadout(paceLabel,PacingStatus());
        PollRuntime();
        if(runtimeLabel!=null && (advanced||session.Adapter!=0))runtimeLabel.text=RuntimeText();
        if(metrics!=null)metrics.text=(session.Sr==1&&srOn.Value?FsrOutput()+"   ":"")+Status();
    }
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window,out uint pid);
    [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern uint GetCurrentProcessId();
    static bool Foreground(){
        uint pid;
        return GetWindowThreadProcessId(GetForegroundWindow(),out pid)!=0&&pid==GetCurrentProcessId();
    }
    string Status(){
        if(!ready)return "后端加载失败，请检查 BepInEx 日志";
        if(UnityEngine.XR.XRSettings.enabled)return LegacyVrStatus();
        int err=DX.fw_count(3);
        if(renderSuspended)return (deviceLost?"设备丢失，请重启":"原生回退，切换超分重试")+"  0x"+renderFault.ToString("X8");
        if(err!=0)return "渲染回退   0x"+err.ToString("X8");
        if(NativeDetail&&!Active&&!Dlssg)return "原生细节   插帧已关";
        if(!HasSource||Active&&!CaptureReady)return "等待桌面输出相机";
        if(Active&&!capture.Recent)return "等待画面提交 · "+capture.Source.name;
        if(Strength>0 && DX.fw_count(4)!=0)return "锐化已暂停  0x"+DX.fw_count(4).ToString("X8");
        if(!srOn.Value&&!NativeInput&&!dx12)return Strength>0?"独立 RCAS  "+power.Value*10+"%   累计 "+DX.fw_count(1)+" 帧":"原生直出   插帧已关";
        string input=NativeDetail?"原生细节":!srOn.Value?"原生画面":"超分";
        string count=input+(Active&&Quality>=0?"   累计提交 "+DX.fw_count(0):"");
        if(session.EnableFg&&session.Enhanced&&!xeLoaded)return "XeSS 增强未加载，请检查组件或切回原版";
        if(session.EnableFg&&session.XeTarget>0)count="自动 "+session.XeTarget+" FPS   当前 "+RunningRate+"×";
        if(waitingFg)return count+"   正在确认 "+fgRate+"×"+(session.StockXe?"   DXGI":"   "+fgGood+"/3");
        if(fgUnknown)return count+"   插帧切换未确认";
        if(session.LiveFgRoute&&!session.EnableFg)return count+"   插帧已暂停";
        if(session.EnableFg && !Dlssg)return count+"   "+Routes.Engines[session.Fg]+" 插帧"+fgState+(Strength>0?"   锐化 "+DX.fw_count(1):"");
        if(Dlssg&&!Foreground())return count+"   窗口失焦，插帧可能暂停";
        if(Dlssg && DX.fw_count(6)>=0)
            return count+"   "+(DX.fw_count(6)!=0?"插帧异常 "+DX.fw_count(6):"插帧采样 "+DX.fw_count(5)+" 帧")+(Strength>0?"   锐化 "+DX.fw_count(1):"");
        return count+"     跳过  "+DX.fw_count(2)+"     RCAS  "+(Strength>0?DX.fw_count(1)+" 帧":"关闭");
    }
    void OnApplicationQuit(){
        ReleasePacing(null);
        StopMonitor();
        ReleasePresentation();
        FinishStartup();
        if(!ready)return;
        if(waitingFg&&session.LiveRate)FgCommand(-1);
        ReleaseShortcut();
        CheckSaved();Report("Final "+Status());
        ready=false;StopLegacyVr();StopCapture();
        WeaveCamera.Drain(true);
        GL.IssuePluginEvent(DX.render,16);
    }
}
