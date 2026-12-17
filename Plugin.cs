using System;
using System.IO;
using BepInEx;
using BepInEx.Configuration;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

[assembly: System.Reflection.AssemblyVersion("0.2.2.0")]
[assembly: System.Reflection.AssemblyInformationalVersion("0.2.2-beta")]
[BepInPlugin("local.vam.frameweave","FrameWeave","0.2.2")]
public sealed partial class FrameWeave:BaseUnityPlugin
{
    Font font;
    RectTransform canvas;
    CanvasScaler scaler;
    ConfigEntry<bool> srOn,rcas,jitter,exposure;
    ConfigEntry<int> quality,power;
    ConfigEntry<float> scale,px,py;
    ConfigEntry<KeyboardShortcut> hotkey;
    RouteStore store;
    Routes session,saved,draft;
    bool supported,ready,advanced,opened,dx12;
    string apiName;
    string ApiLabel(){
        if(!ready)return apiName+"  ·  后端未就绪";
        if(!Active)return apiName+"  ·  已暂停";
        if(DX.fw_count(3)!=0)return apiName+"  ·  渲染回退";
        if(srOn.Value&&session.Bridge(dx12))return "DX11  ·  桥接至 DX12";
        return apiName+"  ·  原生";
    }
    string gpu,notice;
    float sampleAt,scan;
    WeaveCamera capture;
    public bool Active {get{return ready&&(srOn.Value||rcas.Value)&&!UnityEngine.XR.XRSettings.enabled;}}
    public bool NvidiaNr {get{return session.Adapter==1;}}
    public bool Dlssg {get{return session.EnableFg && session.Fg==0;}}
    public int Quality {get{return srOn.Value?quality.Value:-1;}}
    public bool Exposure {get{return exposure.Value;}}
    public bool Jitter {get{return jitter.Value;}}
    public int SelectedPreset {get{return session.Model==0?0:10+session.Model;}}
    public float Strength {get{return rcas.Value?power.Value*.1f:0;}}
    public void Report(string s){Logger.LogInfo(s);}
    void Persist(){Config.Save();}
    void Awake(){
        useGUILayout=false;
        try{
            Config.SaveOnConfigSet=false;
            scale=Config.Bind<float>("Panel","Scale",Mathf.Clamp(Screen.height/1080f,1,2),"UI scale");
            px=Config.Bind<float>("Panel","X",24f,"Left position");
            py=Config.Bind<float>("Panel","Y",36f,"Top position");
            hotkey=Config.Bind<KeyboardShortcut>("Panel","Shortcut",new KeyboardShortcut(KeyCode.F10),"Toggle FrameWeave");
            srOn=Config.Bind<bool>("Render","Enabled",true,"Super resolution");
            quality=Config.Bind<int>("Render","Quality",0,"NGX quality 0..5");
            jitter=Config.Bind<bool>("Render","Jitter",true,"Temporal sampling");
            exposure=Config.Bind<bool>("Render","AutoExposure",true,"Automatic exposure");
            rcas=Config.Bind<bool>("RCAS","Enabled",false,"Apply contrast adaptive sharpening after upscaling");
            power=Config.Bind<int>("RCAS","Strength",3,"1..10");
            power.Value=Mathf.Clamp(power.Value,1,10);quality.Value=Mathf.Clamp(quality.Value,0,5);
            scale.Value=Mathf.Clamp(scale.Value,.75f,2.5f);
            gpu=SystemInfo.graphicsDeviceName;
            supported=Routes.SupportsInt8(SystemInfo.graphicsDeviceVendorID,gpu);
            var api=SystemInfo.graphicsDeviceType;
            dx12=api==GraphicsDeviceType.Direct3D12;
            apiName=dx12?"DX12":api==GraphicsDeviceType.Direct3D11?"DX11":api.ToString();
            store=new RouteStore(Paths.GameRootPath,dx12);
            session=store.Read(); saved=session.Copy(); draft=session.Copy();
            if(session.EnableFg||session.Adapter!=0)srOn.Value=true;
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
            ready=true;
            Report("Standalone "+apiName+(session.Bridge(dx12)?" bridge to DX12":" native")+" | "+gpu+" | SR "+Routes.Engines[session.Sr]+" | FG "+(session.EnableFg?Routes.Engines[session.Fg]:"off")+" | NR "+session.Adapter+" | RCAS "+Strength);
        }catch(Exception ex){Logger.LogError(ex);}
    }
    void Advanced(){advanced=!advanced;if(advanced)tab=0;menu=false;notice=null;Draw();}
    void Close(){opened=false;advanced=false;menu=false;canvas.gameObject.SetActive(false);}
    void Save(){
        if(draft.Same(saved))return;
        if((draft.EnableFg||draft.Adapter!=0)&&!srOn.Value)throw new IOException("请先开启超分以提供渲染输入");
        if(draft.Adapter==1 && (SystemInfo.graphicsDeviceVendorID!=0x10de|| !System.Text.RegularExpressions.Regex.IsMatch(gpu,@"RTX [345]0\d\d")))
            throw new IOException("独立 INT8 模型需要 RTX 30 / 40 / 50");
        if(draft.Adapter==2 && SystemInfo.graphicsDeviceVendorID!=0x1002)
            throw new IOException("AMD 实验路径需要 Radeon 显卡，当前显卡不能应用");
        if(draft.Adapter==2)AmdAdapter.Check(Paths.GameRootPath,SystemInfo.graphicsDeviceVendorID);
        store.Save(draft,supported);saved=draft.Copy();
        notice=saved.Same(session)?"已恢复启动配置":"已保存，重启 VaM 后生效";
    }
    void CheckSaved(){
        if(!session.EnableFg || saved.Same(session))return;
        try{if(store.RepairRewrite())Report("Restored saved settings after OptiScaler SaveXeFG");}
        catch(Exception e){Logger.LogWarning(e.Message);}
    }
    void Reload(){saved=store.Read();draft=saved.Copy();notice="已重新读取磁盘配置";}
    void Change(Action change){
        notice=null;menu=false;
        try{change();}catch(Exception ex){notice=ex.GetBaseException().Message;Logger.LogWarning(ex);}
        Draw();
    }
    void ToggleSr(){
        if(srOn.Value && (session.EnableFg||session.Adapter!=0||draft.EnableFg||draft.Adapter!=0)){
            notice="请先停用神经渲染和帧生成，保存并重启";return;
        }
        srOn.Value=!srOn.Value;Persist();
    }
    void ToggleFg(){
        if(!draft.EnableFg&&!srOn.Value){notice="请先开启超分以提供运动矢量";return;}
        draft.EnableFg=!draft.EnableFg;
    }
    void Rate(int i){draft.Rate=draft.Fg==1?2:i+2;}
    void Update(){
        if(canvas==null)return;
        if(hotkey.Value.IsDown()){
            if(opened)Close();else {opened=true;canvas.gameObject.SetActive(true);Draw();}
        }
        if(opened&&Input.GetKeyDown(KeyCode.Escape)){if(menu)Change(delegate{});else if(advanced)Advanced();else Close();}
        if(ready&&Time.unscaledTime>scan){
            CheckSaved();
            scan=Time.unscaledTime+1;
            if(capture==null||!capture.gameObject.activeInHierarchy){
                foreach(var c in Camera.allCameras)if(c.name=="MonitorRig"&&c.enabled){
                    capture=c.GetComponent<WeaveCamera>()??c.gameObject.AddComponent<WeaveCamera>();capture.owner=this;break;
                }
            }
        }
        if(!opened)return;
        if(!advanced&&(drawnQuality!=quality.Value||drawnRate!=draft.Rate||drawnSr!=srOn.Value||drawnFg!=draft.EnableFg))Draw();
        Fit();
        if(Time.unscaledTime<sampleAt)return;
        sampleAt=Time.unscaledTime+.5f;
        if(apiLabel!=null)apiLabel.text=ApiLabel();
        PollRuntime();
        if(runtimeLabel!=null && (advanced||session.Adapter!=0))runtimeLabel.text=RuntimeText();
        if(metrics!=null)metrics.text=Status();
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
        int err=DX.fw_count(3);
        if(err!=0)return "渲染回退   0x"+err.ToString("X8");
        if(capture==null)return "等待 MonitorRig 桌面相机";
        if(UnityEngine.XR.XRSettings.enabled)return "VR 模式已暂停桌面渲染";
        if(rcas.Value && DX.fw_count(4)!=0)return "锐化已暂停  0x"+DX.fw_count(4).ToString("X8");
        if(session.EnableFg && !Dlssg)return "超分 "+DX.fw_count(0)+"   "+Routes.Engines[session.Fg]+" 插帧"+fgState+(rcas.Value?"   锐化 "+DX.fw_count(1):"");
        if(Dlssg&&!Foreground())return "超分 "+DX.fw_count(0)+"   窗口失焦，插帧可能暂停";
        if(Dlssg && DX.fw_count(6)>=0)
            return "超分 "+DX.fw_count(0)+"   "+(DX.fw_count(6)!=0?"插帧异常 "+DX.fw_count(6):"插帧采样 "+DX.fw_count(5)+" 帧")+(rcas.Value?"   锐化 "+DX.fw_count(1):"");
        return (srOn.Value?"超分  "+DX.fw_count(0)+" 帧":"超分已关")+"     跳过  "+DX.fw_count(2)+"     RCAS  "+(rcas.Value?DX.fw_count(1)+" 帧":"关闭");
    }
    void OnApplicationQuit(){
        if(!ready)return;
        CheckSaved();Report("Final "+Status());
        ready=false;if(capture!=null)capture.enabled=false;
        GL.IssuePluginEvent(DX.render,16);
    }
}
