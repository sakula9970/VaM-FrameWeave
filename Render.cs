using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Collections.Generic;

internal static class DX {
    [StructLayout(LayoutKind.Sequential)]internal struct Frame{
        internal IntPtr color,motion,depth,result,finalTex;
        internal int w,h,ow,oh,q,model,reset,autoExp;
        internal float jx,jy,amount,dt; internal int dlssg,nr;
    }
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]static extern IntPtr LoadLibraryW(string name);
    [DllImport("kernel32.dll",ExactSpelling=true)]static extern IntPtr GetProcAddress(IntPtr module,string symbol);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]internal static extern IntPtr GetModuleHandleW(string name);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate int DlssgCommand(int operation);
    internal static DlssgCommand dlssgCommand,xeCommand,fsrVersion,uiStatus,bridgeStats,timing;
    internal static bool extendedRate;
    internal delegate void OutputSample(out long time,out uint count,out uint epoch);
    internal static OutputSample outputSample;
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate int CameraInputs(IntPtr motion,IntPtr depth,int w,int h);
    internal static CameraInputs cameraInputs;
    internal static bool lean;
    [StructLayout(LayoutKind.Sequential)] internal struct Region {
        internal int left,top,right,bottom;
    }
    [StructLayout(LayoutKind.Sequential)] internal struct Regions {
        internal Region menu,loading,waiting,images;
    }
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate int UiSource(int slot, IntPtr texture,ref Regions areas);
    internal static UiSource uiSource;
    internal static IntPtr captureUI,nativeInput;
    // LiveNr.h V2 appends three integers to the V1 prefix.
    [StructLayout(LayoutKind.Sequential)] internal struct NrPacket {
        internal int enabled,engine,style,autoMask,protect,showMask,radius;
        internal float intensity,tone,structure,skin,transfer,colour,dark,bright;
        internal float skinDetail,skinColour,envDetail,envColour,white,ratio;
        internal int preset,scale,passes;
        internal NrPacket(int adapter,int sr,Neural n){
            preset=n["Preset"];scale=n["WorkingScale"];passes=n["Passes"];
            enabled=adapter;engine=sr;style=n["Style"];autoMask=n["AutoMask"];
            protect=n["SkinProtection"];showMask=n["ShowSkinMask"];radius=n["HaloRadius"];
            intensity=n["Intensity"]*.01f;tone=n["LocalTone"]*.01f;structure=n["LocalStructure"]*.01f;
            skin=n["SkinStructure"]<0?-1f:n["SkinStructure"]*.01f;
            transfer=n["TransferStrength"]*.01f;colour=n["ColourStrength"]*.01f;
            dark=n["HaloSuppression"]*.01f;bright=n["HaloBrightSuppression"]*.01f;
            skinDetail=n["SkinDetail"]*.01f;skinColour=n["SkinColour"]*.01f;
            envDetail=n["EnvironmentDetail"]*.01f;envColour=n["EnvironmentColour"]*.01f;
            white=n["WhitePointScale"]*.01f;ratio=n["MaxRatio"]*.01f;
        }
    }
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate int NrSubmit(ref NrPacket packet,int bytes);
    internal static NrSubmit nrSubmit;
    internal static bool nrV2,canRecover;
    internal static DlssgCommand nrStatus,nrSize;
    internal static IntPtr nrApply,nrCompare;
    internal static DlssgCommand BootGuard(){
        var opti=GetModuleHandleW("winmm.dll");
        if(opti==IntPtr.Zero||GetProcAddress(opti,"FrameWeaveBootV1")==IntPtr.Zero)return null;
        return Export<DlssgCommand>(opti,"FrameWeaveBootV1");
    }
    // Loading this DLL through kernel32 does not notify Unity's native-plugin
    // manager, so UnityPluginLoad would never run. A DllImport call makes Unity
    // load the plugin from VaM_Data/Plugins and dispatch its callbacks.
    [DllImport("WeaveDX",EntryPoint="fw_status",ExactSpelling=true,CallingConvention=CallingConvention.Cdecl)]
    static extern int UnityPluginStatus();
      [DllImport("WeaveDX",EntryPoint="fw_d3d12_versions",ExactSpelling=true,CallingConvention=CallingConvention.Cdecl)]
      static extern int UnityD3D12InterfaceVersions();
      [DllImport("WeaveDX",EntryPoint="fw_d3d12_device_queue",ExactSpelling=true,CallingConvention=CallingConvention.Cdecl)]
      static extern int UnityD3D12DeviceQueue();
    delegate IntPtr Open([MarshalAs(UnmanagedType.LPWStr)]string path);
    internal delegate int Submit(int slot,ref Frame frame);
    internal delegate int Count(int key);
    internal delegate int Renderer();
    internal delegate int Status();
    internal static Submit fw_submit;
    internal static Count fw_count;
    internal static Renderer fw_is_d3d12;
    internal static Status fw_status,deviceStatus;
    internal static T Export<T>(IntPtr m,string name) where T:class{
        var p=GetProcAddress(m,name);
        if(p==IntPtr.Zero)throw new EntryPointNotFoundException(name);
        return (T)(object)Marshal.GetDelegateForFunctionPointer(p,typeof(T));
    }
    internal static IntPtr render,finishNr;
    internal static void Start(string folder,string gameRoot,bool requireUnityLoad) {
        var unityPlugin=Path.Combine(Path.Combine(Path.Combine(gameRoot,"VaM_Data"),"Plugins"),"WeaveDX.dll");
        var native=requireUnityLoad?unityPlugin:(File.Exists(unityPlugin)?unityPlugin:Path.Combine(folder,"WeaveDX.native"));
        if(requireUnityLoad){int state=UnityPluginStatus();if((state&0x7F)!=0x7F)throw new IOException("Unity D3D12 plugin initialization incomplete, status=0x"+state.ToString("X2")+", D3D12 interface versions=0x"+UnityD3D12InterfaceVersions().ToString("X2")+", device/queue=0x"+UnityD3D12DeviceQueue().ToString("X2"));}
        var m=LoadLibraryW(native);
        if(m==IntPtr.Zero)throw new IOException("WeaveDX load failed");
        fw_submit=Export<Submit>(m,"fw_submit");fw_count=Export<Count>(m,"fw_count");
        if(!requireUnityLoad)finishNr=GetProcAddress(m,"fw_finish_nr_v1");
        lean=!requireUnityLoad&&GetProcAddress(m,"fw_timing_v1")!=IntPtr.Zero;
        if(lean&&GetProcAddress(m,"fw_camera_inputs_v1")!=IntPtr.Zero)
            cameraInputs=Export<CameraInputs>(m,"fw_camera_inputs_v1");
        canRecover=lean&&GetProcAddress(m,"fw_device_status_v1")!=IntPtr.Zero;
        if(canRecover)deviceStatus=Export<Status>(m,"fw_device_status_v1");
        if(lean)timing=Export<DlssgCommand>(m,"fw_timing_v1");
        fw_is_d3d12=Export<Renderer>(m,"fw_is_d3d12");
        fw_status=Export<Status>(m,"fw_status");
        if((fw_is_d3d12()!=0)!=requireUnityLoad)throw new IOException("Unity / WeaveDX renderer mismatch, status=0x"+fw_status().ToString("X2"));
        render=Export<Open>(m,"fw_open")(folder);
        if(render==IntPtr.Zero)throw new IOException("OptiScaler NGX "+(requireUnityLoad?"D3D12":"D3D11")+" entry points missing");
        var opti=GetModuleHandleW("winmm.dll");
        if(!requireUnityLoad&&opti!=IntPtr.Zero&&GetProcAddress(opti,"FrameWeaveBridgeStatsV1")!=IntPtr.Zero)
            bridgeStats=Export<DlssgCommand>(opti,"FrameWeaveBridgeStatsV1");
        if(bridgeStats!=null&&GetProcAddress(opti,"FrameWeaveOutputV1")!=IntPtr.Zero)
            outputSample=Export<OutputSample>(opti,"FrameWeaveOutputV1");
        if(!requireUnityLoad&&opti!=IntPtr.Zero)nativeInput=GetProcAddress(opti,"FrameWeaveNativeInputV1");
        if(!requireUnityLoad && opti!=IntPtr.Zero && GetProcAddress(opti,"FrameWeaveNrSubmitV1")!=IntPtr.Zero &&
           GetProcAddress(opti,"FrameWeaveNrStatusV1")!=IntPtr.Zero){
            nrApply=GetProcAddress(opti,"FrameWeaveNrApplyV1");
            if(nrApply!=IntPtr.Zero){
                nrV2=GetProcAddress(opti,"FrameWeaveNrSubmitV2")!=IntPtr.Zero;
                nrSubmit=Export<NrSubmit>(opti,nrV2?"FrameWeaveNrSubmitV2":"FrameWeaveNrSubmitV1");
                nrStatus=Export<DlssgCommand>(opti,"FrameWeaveNrStatusV1");
                nrCompare=GetProcAddress(opti,"FrameWeaveNrCompareV1");
                if(GetProcAddress(opti,"FrameWeaveNrSizeV1")!=IntPtr.Zero)
                    nrSize=Export<DlssgCommand>(opti,"FrameWeaveNrSizeV1");
            }
        }
        if(!requireUnityLoad && opti!=IntPtr.Zero && GetProcAddress(opti,"FrameWeaveUIStatusV1")!=IntPtr.Zero){
            captureUI=GetProcAddress(opti,"FrameWeaveCaptureUIV1");
            if(captureUI!=IntPtr.Zero && GetProcAddress(opti,"FrameWeaveUISourceV2")!=IntPtr.Zero){
                uiSource=Export<UiSource>(opti,"FrameWeaveUISourceV2");
                uiStatus=Export<DlssgCommand>(opti,"FrameWeaveUIStatusV1");
            }
        }
        if(opti!=IntPtr.Zero && GetProcAddress(opti,"FrameWeaveFsrV1")!=IntPtr.Zero)
            fsrVersion=Export<DlssgCommand>(opti,"FrameWeaveFsrV1");
        if(!requireUnityLoad&&opti!=IntPtr.Zero){
            extendedRate=GetProcAddress(opti,"FrameWeaveDlssgV2")!=IntPtr.Zero;
            if(extendedRate||GetProcAddress(opti,"FrameWeaveDlssgV1")!=IntPtr.Zero)
                dlssgCommand=Export<DlssgCommand>(opti,extendedRate?"FrameWeaveDlssgV2":"FrameWeaveDlssgV1");
            if(outputSample!=null&&GetProcAddress(opti,"FrameWeaveXeFGV1")!=IntPtr.Zero)
                xeCommand=Export<DlssgCommand>(opti,"FrameWeaveXeFGV1");
        }
    }
}
public sealed class WeavePresent:MonoBehaviour{
    internal Texture image;
    internal WeaveCamera source;
    void OnRenderImage(RenderTexture src,RenderTexture dst){
        if(source!=null)source.FinishCamera();
        Graphics.Blit(image==null?src:image,dst);
        if(source!=null){source.CaptureOverlayBase(dst);source.EndTiming();}
    }
}
// Cache only VaM's own desktop controls. Do not tag an entire canvas or
// find arbitrary plug-in controls by their short names.
internal sealed class DesktopHud {
    // The waiting and image loading panels have no built-in desktop variant.
    // Copy only their visual primitives, never their scripts or input handlers.
    sealed class ReadOnlyPanel {
        Canvas source;
        RectTransform original,root;
        Graphic[] originals,copies;
        bool hidden;
        internal RectTransform Target {get{return root;}}
        internal void Bind(Transform canvas){
            Dispose();
            if(!canvas)return;
            source=canvas.GetComponent<Canvas>();
            original=canvas.Find("Panel") as RectTransform;
        }
        internal void Restore(){
            if(hidden&&source)source.enabled=true;
            hidden=false;
            if(root&&root.gameObject.activeSelf)root.gameObject.SetActive(false);
        }
        internal void Dispose(){
            Restore();
            if(root)UnityEngine.Object.Destroy(root.gameObject);
            source=null;original=root=null;originals=copies=null;
        }
        void Create(RectTransform parent){
            root=new GameObject("FrameWeave "+source.name,typeof(RectTransform)).GetComponent<RectTransform>();
            root.gameObject.SetActive(false);
            root.SetParent(parent,false);
            root.gameObject.layer=parent.gameObject.layer;
            originals=original.GetComponentsInChildren<Graphic>(true);
            copies=new Graphic[originals.Length];
            for(int i=0;i<originals.Length;i++){
                var src=originals[i];
                if(!(src is Text)&&!(src is Image))continue;
                var go=new GameObject(src.name,typeof(RectTransform));
                go.layer=root.gameObject.layer;
                go.transform.SetParent(root,false);
                var txt=src as Text;
                if(txt){
                    var t=go.AddComponent<Text>();
                    t.font=txt.font;t.fontSize=txt.fontSize;t.fontStyle=txt.fontStyle;
                    t.alignment=txt.alignment;t.lineSpacing=txt.lineSpacing;t.supportRichText=txt.supportRichText;
                    t.horizontalOverflow=txt.horizontalOverflow;t.verticalOverflow=txt.verticalOverflow;
                    t.resizeTextMinSize=txt.resizeTextMinSize;t.resizeTextMaxSize=txt.resizeTextMaxSize;
                    t.resizeTextForBestFit=txt.resizeTextForBestFit;
                    copies[i]=t;
                }else{
                    var img=go.AddComponent<Image>();
                    img.sprite=((Image)src).sprite;img.type=((Image)src).type;
                    copies[i]=img;
                }
                copies[i].raycastTarget=false;
            }
        }
        internal void Sync(DesktopHud hud,Camera main,Camera screen,RectTransform parent){
            if(!source||!original||!original.gameObject.activeInHierarchy||(!hidden&&!source.enabled)||
               source.renderMode!=RenderMode.WorldSpace){Restore();return;}
            if(!root)Create(parent);
            if(copies.Length==0||!copies[0]||!hud.Project(original,root,main,screen)){Restore();return;}
            for(int i=0;i<copies.Length;i++){
                var src=originals[i];var dst=copies[i];
                if(!dst)continue;
                dst.enabled=src&&src.isActiveAndEnabled;
                if(!dst.enabled)continue;
                var tr=src.rectTransform;
                var rt=dst.rectTransform;
                rt.sizeDelta=tr.rect.size;
                rt.localPosition=original.InverseTransformPoint(tr.TransformPoint(tr.rect.center))- (Vector3)original.rect.center;
                dst.color=src.color;
                if(dst is Text)((Text)dst).text=((Text)src).text;
            }
            if(!root.gameObject.activeSelf)root.gameObject.SetActive(true);
            if(!root.gameObject.activeInHierarchy){Restore();return;}
            hidden=true;
            source.enabled=false;
        }
    }
    readonly ReadOnlyPanel waiting=new ReadOnlyPanel(),images=new ReadOnlyPanel();
    Canvas window,world;
    RectTransform menu,aux,layout,more,loading,panel;
    readonly Vector3[] corners=new Vector3[4];
    float retry;
    bool redirected;
    Vector3 position,scale;

    bool Bind(){
        if(window&&menu&&loading&&world&&panel)return true;
        Restore();
        if(Time.unscaledTime<retry)return false;
        retry=Time.unscaledTime+1f;
        var core=GameObject.Find("/SceneAtoms/CoreControl");
        if(!core)return false;
        var root=core.transform.Find("MainWindowUI");
        var hud=core.transform.Find("WorldScaleAdjust/LoadingHUD/Loading Canvas");
        if(!root||!hud)return false;
        waiting.Bind(core.transform.Find("WorldScaleAdjust/WaitHUD/WaitCanvas"));
        images.Bind(core.transform.Find("WorldScaleAdjust/ImageLoadingHUD/Loading Canvas"));
        window=root.GetComponent<Canvas>();
        world=hud.GetComponent<Canvas>();
        panel=hud.Find("Panel") as RectTransform;
        loading=root.Find("LoadingPanel") as RectTransform;
        menu=root.Find("MonitorModeUI/Panel") as RectTransform;
        aux=root.Find("MonitorModeUI/MonitorModeAuxUI") as RectTransform;
        layout=aux?aux.Find("LayoutGroup") as RectTransform:null;
        more=layout?layout.Find("AdditionalPanel") as RectTransform:null;
        return window&&menu&&loading&&world&&panel;
    }
    Camera ScreenCamera(){
        if(!window||!window.isActiveAndEnabled||window.renderMode!=RenderMode.ScreenSpaceCamera)return null;
        var c=window.worldCamera;
        return c&&c.isActiveAndEnabled&&!c.targetTexture&&c.targetDisplay==0?c:null;
    }
    internal void Dispose(){
        Restore();waiting.Dispose();images.Dispose();
        window=world=null;menu=aux=layout=more=loading=panel=null;retry=0;
    }
    internal void Restore(){
        waiting.Restore();images.Restore();RestoreMain();
    }
    void RestoreMain(){
        if(!redirected)return;
        redirected=false;
        if(world)world.enabled=true;
        if(loading){
            loading.gameObject.SetActive(false);
            loading.localPosition=position;
            loading.localScale=scale;
        }
    }
    bool Project(RectTransform src,RectTransform dst,Camera main,Camera screen){
        src.GetWorldCorners(corners);
        Vector3 lo=main.WorldToScreenPoint(corners[0]),hi=main.WorldToScreenPoint(corners[2]);
        Vector2 a,b;
        var parent=(RectTransform)dst.parent;
        if(lo.z<=0||hi.z<=0||hi.x<=lo.x||hi.y<=lo.y||src.rect.width<=0||
           !RectTransformUtility.ScreenPointToLocalPointInRectangle(parent,lo,screen,out a)||
           !RectTransformUtility.ScreenPointToLocalPointInRectangle(parent,hi,screen,out b))return false;
        if(dst!=loading)dst.sizeDelta=src.rect.size;
        if(dst.rect.width<=0)return false;
        float factor=(b.x-a.x)/dst.rect.width;
        var center=(a+b)*.5f-dst.rect.center*factor;
        dst.localScale=new Vector3(factor,factor,1);
        dst.localPosition=new Vector3(center.x,center.y,0);
        return true;
    }
    // VaM updates both native progress bars and both status labels. On
    // desktop the default is a world canvas, already inside the SR input.
    // Use the synchronized desktop variant only while we own its visibility.
    internal void Prepare(Camera main){
        if(!Bind())return;
        var screen=ScreenCamera();
        if(!screen||screen.depth<=main.depth+.25f){Restore();return;}
        var parent=(RectTransform)window.transform;
        waiting.Sync(this,main,screen,parent);
        images.Sync(this,main,screen,parent);
        if(!panel.gameObject.activeInHierarchy||world.renderMode!=RenderMode.WorldSpace){
            RestoreMain();return;
        }
        if(!redirected){
            if(!world.enabled||loading.gameObject.activeSelf)return;
            scale=loading.localScale;position=loading.localPosition;
            redirected=true;
            loading.gameObject.SetActive(true);
        }
        if(!loading.gameObject.activeInHierarchy||!Project(panel,loading,main,screen)){RestoreMain();return;}
        world.enabled=false;
    }
    void Include(ref DX.Region area,RectTransform t,Camera c,int w,int h){
        if(!t||!t.gameObject.activeInHierarchy)return;
        t.GetWorldCorners(corners);
        float x0=w,y0=h,x1=0,y1=0;
        for(int i=0;i<4;i++){
            Vector3 p=c.WorldToScreenPoint(corners[i]);
            if(p.z<=0)return;
            x0=Mathf.Min(x0,p.x);x1=Mathf.Max(x1,p.x);
            y0=Mathf.Min(y0,p.y);y1=Mathf.Max(y1,p.y);
        }
        if(x1<=x0||y1<=y0)return;
        int left=Mathf.Max(0,Mathf.FloorToInt(x0)),top=Mathf.Max(0,h-Mathf.CeilToInt(y1));
        area.left=area.right==0?left:Mathf.Min(area.left,left);
        area.top=area.bottom==0?top:Mathf.Min(area.top,top);
        area.right=Mathf.Min(w,Mathf.Max(area.right,Mathf.CeilToInt(x1)));
        area.bottom=Mathf.Min(h,Mathf.Max(area.bottom,h-Mathf.FloorToInt(y0)));
    }
    internal DX.Regions Read(int w,int h){
        var r=new DX.Regions();
        var c=ScreenCamera();
        if(!c)return r;
        Include(ref r.menu,menu,c,w,h);
        Include(ref r.menu,aux,c,w,h);
        Include(ref r.menu,layout,c,w,h);
        Include(ref r.menu,more,c,w,h);
        Include(ref r.loading,loading,c,w,h);
        Include(ref r.waiting,waiting.Target,c,w,h);
        Include(ref r.images,images.Target,c,w,h);
        return r;
    }
}
public sealed class WeaveCamera:MonoBehaviour{
    FrameWeave owner;
    internal bool CameraActive {get{return isActiveAndEnabled&&cam&&cam.isActiveAndEnabled;}}
    internal bool Redirects(Camera c){return redirected&&cam==c&&scene&&cam.targetTexture==scene;}
    internal Camera Source {get{return cam;}}
    internal bool Recent {get{return submittedFrame>=0&&Time.frameCount-submittedFrame<=3;}}
    internal string InputInfo {
        get{return !Recent?"等待采样":sharpOnly?"独立锐化 · 已跳过深度和运动矢量":"深度 "+(hasDepth?"已获取":"缺失")+"     运动矢量 "+(hasMotion?"已获取":"缺失")+
            "     图像效果 "+effectCount+"     命令缓冲 "+lastBuffers;}
    }
    bool hasDepth,hasMotion;
    int effectCount;
    Camera cam,presenter,originalOutput;
    WeavePresent display;
    RenderTexture scene,color,mv,z,up,sharp;
    DX.Frame frame;
    Matrix4x4 clean,oldNonJitter;
    bool applied,redirected,restoreAutomatic,wasJittered,showNative,nativeInput;
    int gameSamples=1;
    bool checkTargets;
    float lastFov;
    void OnApplicationFocus(bool focused){if(focused)checkTargets=true;}
    bool direct,sharpOnly,profileFrame,cameraInputs;
    int lastDirectFrame=-1,firstDirectFrame;
    float directSince;
    bool NativeFg {get{return direct&&nativeInput&&!sharpOnly&&owner.Dlssg&&!owner.LegacyActive&&!owner.NvidiaNr&&owner.Strength<=0;}}
    static bool Lost(RenderTexture tex){return !tex||!tex.IsCreated();}
    bool TargetsLost(){
        if(Lost(scene)||(!direct&&Lost(color))||(frame.motion!=IntPtr.Zero&&(Lost(mv)||Lost(z)))||
           (frame.result!=frame.color&&Lost(up))||(frame.finalTex!=IntPtr.Zero&&Lost(sharp)))return true;
        if(!checkTargets)return false;
        checkTargets=false;
        reset=3;
        return (direct?scene:color).GetNativeTexturePtr()!=frame.color||
            (frame.motion!=IntPtr.Zero&&(mv.GetNativeTexturePtr()!=frame.motion||z.GetNativeTexturePtr()!=frame.depth))||
            (up&&up.GetNativeTexturePtr()!=frame.result)||(sharp&&sharp.GetNativeTexturePtr()!=frame.finalTex);
    }
    Matrix4x4 jittered;
    // A matrix assignment puts Unity into manual projection mode. Only
    // preserve that mode when the caller supplied a custom lens.
    void ReadProjection(int ow,int oh){
        clean=cam.projectionMatrix;oldNonJitter=cam.nonJitteredProjectionMatrix;
        restoreAutomatic=false;
        if(!finalColor||cam.orthographic||cam.rect!=new Rect(0,0,1,1))return;
        if(Mathf.Abs(cam.fieldOfView-lastFov)>5f)reset=3;
        lastFov=cam.fieldOfView;
        float aspect=(float)ow/oh;
        var lens=Matrix4x4.Perspective(cam.fieldOfView,aspect,cam.nearClipPlane,cam.farClipPlane);
        if(!SameLens(clean,lens))return;
        // Preserve deliberate off-axis lenses and partial viewports. A
        // temporary square capture can leave a symmetric lens on MonitorRig.
        bool mismatch=Mathf.Abs(clean.m00-lens.m00)>.001f;
        if(mismatch&&cam.name!="MonitorRig")return;
        if(Mathf.Abs(cam.aspect-aspect)>.001f||mismatch){
            if(cam.name!="MonitorRig")return;
            cam.ResetAspect();
            cam.ResetProjectionMatrix();
            clean=cam.projectionMatrix;
            reset=3;
        }
        restoreAutomatic=true;
    }
    static bool SameLens(Matrix4x4 a,Matrix4x4 b){
        for(int i=1;i<16;i++)if(Mathf.Abs(a[i]-b[i])>.0001f)return false;
        return true;
    }
    bool finalColor;
    int pendingFrame=-1;
    int submittedFrame=-1;
    bool capturingUI;
    int hudReady;
    RenderTexture uiBase;
    IntPtr uiPtr;
    bool uiFailed;
    readonly DesktopHud hud=new DesktopHud();
    void StopOverlay(){
        hud.Restore();
        if(capturingUI)GL.IssuePluginEvent(DX.captureUI,0);
        capturingUI=false;hudReady=0;
        if(uiBase!=null){
            retired.Add(uiBase);due.Add(Time.frameCount+12);
            uiBase=null;uiPtr=IntPtr.Zero;
        }
    }
    internal void CaptureOverlayBase(RenderTexture dst){
        if(!owner || !owner.UseUiSplit){
            StopOverlay();uiFailed=false;return;
        }
        if(uiFailed || submittedFrame!=Time.frameCount || DX.fw_count(3)!=0 || !dst)return;
        // Don't keep copying frames after a backend rejection. A toggle retries.
        if(capturingUI && DX.uiStatus(0)<0)return;
        var previous=RenderTexture.active;
        try{
            if(!uiBase || !uiBase.IsCreated()){
                StopOverlay();
                uiBase=new RenderTexture(frame.ow,frame.oh,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
                uiBase.name="FrameWeave Pre-UI";
                if(!uiBase.Create())throw new InvalidOperationException("UI texture allocation");
                uiPtr=uiBase.GetNativeTexturePtr();
                if(uiPtr==IntPtr.Zero)throw new InvalidOperationException("UI texture pointer");
            }
            // Unity's final DX11 blit flips the presenter intermediate into the sRGB back buffer.
            var areas=hud.Read(frame.ow,frame.oh);
            if(areas.menu.right>0||areas.loading.right>0||areas.waiting.right>0||areas.images.right>0)Graphics.Blit(dst,uiBase,new Vector2(1,-1),new Vector2(0,1));
            int slot=serial&15;
            if(DX.uiSource(slot,uiPtr,ref areas)!=0){
                GL.IssuePluginEvent(DX.captureUI,slot+1);
                capturingUI=true;
            }
        }catch(Exception ex){
            StopOverlay();uiFailed=true;owner.Report("UI separation paused: "+ex.Message);
        }finally{RenderTexture.active=previous;}
    }
    readonly List<MonoBehaviour> components=new List<MonoBehaviour>(24);
    readonly Dictionary<Type,bool> effectTypes=new Dictionary<Type,bool>();
    int lastOrder,lastBuffers=-1;
    float nextCheck;
    int serial,reset,failures,baseSr,baseSharp;
    float jitterX,jitterY;
    static readonly List<RenderTexture> retired=new List<RenderTexture>();
    static readonly List<int> due=new List<int>();
    internal static int RenderSize(int pixels,int quality){return quality<0?pixels:Mathf.RoundToInt(pixels*Ratios[quality]);}
    static readonly float[] Ratios={.5f,.58f,2f/3,1f/3,1f/1.3f,1};
    static readonly int depthID=Shader.PropertyToID("_CameraDepthTexture");
    static readonly int motionID=Shader.PropertyToID("_CameraMotionVectorsTexture");
    DepthTextureMode requestedMode;
    void Awake(){
        cam=GetComponent<Camera>();
        GameObject go=new GameObject("FrameWeave • Output");
        go.transform.SetParent(cam.transform,false);
        presenter=go.AddComponent<Camera>(); presenter.enabled=false;
        presenter.clearFlags=CameraClearFlags.Nothing;presenter.cullingMask=0;
        presenter.allowMSAA=false;presenter.allowHDR=false;
        presenter.stereoTargetEye=StereoTargetEyeMask.None;
        display=go.AddComponent<WeavePresent>();
        finalColor=SystemInfo.graphicsDeviceType==GraphicsDeviceType.Direct3D11;
        if(finalColor)display.source=this;
    }
    // VaM can load another scene without replacing MonitorRig. Inspect the live
    // chain, not just Unity scene notifications. Never reorder third-party scripts.
    void CheckEffects(){
        if(Time.unscaledTime<nextCheck)return;
        nextCheck=Time.unscaledTime+.25f;
        cam.GetComponents<MonoBehaviour>(components);
        int order=17,count=0;
        foreach(var c in components){
            if(c==null||!c.isActiveAndEnabled)continue;
            if(c==this){order=unchecked(order*31+c.GetInstanceID());continue;}
            Type type=c.GetType();
            bool effect;
            if(!effectTypes.TryGetValue(type,out effect)){
                const System.Reflection.BindingFlags flags=System.Reflection.BindingFlags.Instance|
                    System.Reflection.BindingFlags.Public|System.Reflection.BindingFlags.NonPublic;
                effect=false;
                try{
                    for(Type t=type;t!=null&&t!=typeof(MonoBehaviour);t=t.BaseType)
                        if(t.GetMethod("OnRenderImage",flags|System.Reflection.BindingFlags.DeclaredOnly,null,
                            new[]{typeof(RenderTexture),typeof(RenderTexture)},null)!=null){effect=true;break;}
                }catch(System.Reflection.AmbiguousMatchException){effect=true;}
                effectTypes[type]=effect;
            }
            if(!effect)continue;
            order=unchecked(order*31+c.GetInstanceID());
            count++;
        }
        components.Clear();
        int buffers=cam.commandBufferCount;
        if(order==lastOrder&&buffers==lastBuffers)return;
        reset=3;
        effectCount=count;lastOrder=order;lastBuffers=buffers;
        owner.Report(cam.name+" final color: image effects="+count+" command buffers="+buffers);
    }
    internal void Attach(FrameWeave plugin){
        owner=plugin;
        nextCheck=0;lastBuffers=-1;failures=0;reset=3;
        submittedFrame=lastDirectFrame=-1;hasDepth=hasMotion=false;uiFailed=false;
        if(display)display.image=null;
        enabled=true;
        // Unity builds the camera list before OnPreCull. Include the presenter
        // on the very first render so a camera cut cannot lose a submission.
        if(finalColor&&owner.Active){
            try{
                if(finalColor&&DX.lean&&owner.Quality<0)ReleaseDepth();else RequestDepth();
                presenter.depth=cam.depth+.25f;
                presenter.enabled=true;
                // On the first render Unity allocates depth before OnPreCull.
                // Prime the matching color target without applying jitter early.
                if(owner.Quality>=0&&owner.Quality<5&&Screen.width>0&&Screen.height>0&&!cam.targetTexture){
                    EnsureTargets(Screen.width,Screen.height,owner.Quality);
                    Redirect();
                }
            }catch(Exception ex){Fail(ex);}
        }
    }
    void RequestDepth(){
        const DepthTextureMode needed=DepthTextureMode.MotionVectors|DepthTextureMode.Depth;
        requestedMode|=needed&~cam.depthTextureMode;
        cam.depthTextureMode|=needed;
    }
    void ReleaseDepth(){
        if(cam&&requestedMode!=DepthTextureMode.None)cam.depthTextureMode&=~requestedMode;
        requestedMode=DepthTextureMode.None;
    }
    void Redirect(){
        // In VaM's Unity player, setting targetTexture to null does not restore
        // the initial display buffers even though the getter returns null.
        // Save the untouched output once, before the first redirect.
        if(finalColor&&!originalOutput&&!cam.targetTexture&&!cam.stereoEnabled){
            var go=new GameObject("FrameWeave • Display state");
            go.SetActive(false);
            go.transform.SetParent(cam.transform,false);
            originalOutput=go.AddComponent<Camera>();
            originalOutput.enabled=false;
            originalOutput.CopyFrom(cam);
        }
        cam.targetTexture=scene;redirected=true;
    }
    void RestoreDisplay(){
        var state=originalOutput;
        originalOutput=null;
        if(!state)return;
        try{
            // Leave custom outputs, command buffers and custom camera matrices alone.
            if(!cam||cam.targetTexture||cam.stereoEnabled||cam.commandBufferCount!=0||
               cam.targetDisplay!=state.targetDisplay||cam.cameraType!=state.cameraType||
               cam.rect!=state.rect||cam.stereoTargetEye!=state.stereoTargetEye)return;
            // CopyFrom also copies the lens and culling settings. Carry live
            // changes back to the snapshot without touching its buffer binding.
            state.nearClipPlane=cam.nearClipPlane;state.farClipPlane=cam.farClipPlane;
            state.fieldOfView=cam.fieldOfView;state.orthographic=cam.orthographic;
            state.orthographicSize=cam.orthographicSize;
            state.depth=cam.depth;state.depthTextureMode=cam.depthTextureMode;
            state.clearFlags=cam.clearFlags;state.backgroundColor=cam.backgroundColor;
            state.cullingMask=cam.cullingMask;state.eventMask=cam.eventMask;
            state.layerCullDistances=cam.layerCullDistances;state.layerCullSpherical=cam.layerCullSpherical;
            state.useOcclusionCulling=cam.useOcclusionCulling;
            state.allowHDR=cam.allowHDR;state.allowMSAA=cam.allowMSAA;
            state.allowDynamicResolution=cam.allowDynamicResolution;
            state.forceIntoRenderTexture=cam.forceIntoRenderTexture;
            state.renderingPath=cam.renderingPath;
            state.opaqueSortMode=cam.opaqueSortMode;
            state.transparencySortMode=cam.transparencySortMode;
            state.transparencySortAxis=cam.transparencySortAxis;
            state.clearStencilAfterLightingPass=cam.clearStencilAfterLightingPass;
            state.useJitteredProjectionMatrixForTransparentRendering=cam.useJitteredProjectionMatrixForTransparentRendering;
            state.nonJitteredProjectionMatrix=cam.nonJitteredProjectionMatrix;
            if(cam.projectionMatrix!=state.projectionMatrix||cam.worldToCameraMatrix!=state.worldToCameraMatrix||
               cam.cullingMatrix!=state.cullingMatrix)return;
            cam.CopyFrom(state);
        }finally{Destroy(state.gameObject);}
    }
    internal void Detach(WeaveCamera next=null){
        legacy.Close();
        Restore();
        ReleaseDepth();
        if(presenter)presenter.enabled=false;
        if(display)display.image=null;
        StopOverlay();hud.Dispose();owner=null;
        enabled=false;
        // A different native texture pointer forces the DX11 bridge to tear
        // down DLSS-G. Transfer exclusive ownership before the next pre-cull.
        // Rebuild() still validates size, quality, MSAA, native input and NR.
        if(next&&scene&&!next.scene&&failures==0&&DX.fw_count(3)==0){
            next.scene=scene;next.color=color;next.mv=mv;next.z=z;next.up=up;next.sharp=sharp;
            next.frame=frame;next.gameSamples=gameSamples;next.nativeInput=nativeInput;next.direct=direct;next.sharpOnly=sharpOnly;
            next.serial=serial;next.checkTargets=true;
            next.baseSr=DX.fw_count(0);next.baseSharp=DX.fw_count(1);
            scene=color=mv=z=up=sharp=null;
            frame=new DX.Frame();
        }else if(scene!=null)Retire();
    }
    static float Halton(int n,int b){
        float x=0,p=1;
        for(;n>0;n/=b){p/=b;x+=(n%b)*p;}return x-.5f;
    }
    RenderTexture Make(int w,int h,RenderTextureFormat format,bool rw,int bits=0){
        var t=new RenderTexture(w,h,bits,format,RenderTextureReadWrite.Linear);
        t.name="FrameWeave "+format;t.enableRandomWrite=rw;t.wrapMode=TextureWrapMode.Clamp;
        if(!t.Create())throw new InvalidOperationException(t.name);
        return t;
    }
    void Rebuild(int w,int h,int ow,int oh,int q,int samples){
        Retire();
        gameSamples=samples;
        nativeInput=owner.NativeInput;
        checkTargets=false;
        // Unity resolves the game's MSAA before OnRenderImage. Keep the
        // post-effects destination single-sampled for CopyTexture and NGX.
        scene=Make(w,h,RenderTextureFormat.ARGBHalf,false,24);
        // DX11 submits after the last image effect, from a separate presenter.
        // Native11 treats identical input/output as read-only. NR and SR need a writable output.
        bool lean=finalColor&&DX.lean;
        sharpOnly=lean&&q<0;
        bool passthrough=lean&&nativeInput&&!owner.NvidiaNr;
        direct=passthrough||sharpOnly;
        // With DX11 DLSS a non-UAV color input can yield a cropped output
        // after a quality switch even when NGX reports success. Keep the
        // existing full-frame copy and change only the texture bind flags.
        if(!direct)color=Make(w,h,RenderTextureFormat.ARGBHalf,owner.DlssColorUav&&!nativeInput);
        if(!sharpOnly&&!(NativeFg&&DX.cameraInputs!=null)){
            mv=Make(w,h,RenderTextureFormat.RGHalf,false);
            z=Make(w,h,RenderTextureFormat.RFloat,false);
        }
        if(!direct)up=Make(ow,oh,RenderTextureFormat.ARGBHalf,true);
        if(!lean||owner.Strength>0)sharp=Make(ow,oh,RenderTextureFormat.ARGBHalf,true);
        IntPtr src=(direct?scene:color).GetNativeTexturePtr();
        frame=new DX.Frame{w=w,h=h,ow=ow,oh=oh,q=q,nr=owner.NvidiaNr?1:0,color=src,
            motion=mv?mv.GetNativeTexturePtr():IntPtr.Zero,depth=z?z.GetNativeTexturePtr():IntPtr.Zero,
            result=up?up.GetNativeTexturePtr():src,finalTex=sharp?sharp.GetNativeTexturePtr():IntPtr.Zero};
        baseSr=DX.fw_count(0);baseSharp=DX.fw_count(1);reset=3;
        owner.Report("Camera "+cam.name+" "+w+"x"+h+" -> "+ow+"x"+oh+" mode="+(nativeInput?"native":q.ToString())+" gameMSAA="+gameSamples+" direct="+direct+" vectors="+(!sharpOnly)+" up="+(up!=null)+" sharp="+(sharp!=null));
    }
    readonly LegacyNr legacy=new LegacyNr();
    void Retire(){
        legacy.Close();
        StopOverlay();
        lastDirectFrame=-1;
        foreach(var t in new[]{scene,color,mv,z,up,sharp})if(t!=null){retired.Add(t);due.Add(Time.frameCount+12);}
        scene=color=mv=z=up=sharp=null;
    }
    internal static void Drain(bool all){
        for(int i=retired.Count-1;i>=0;i--)if(all||due[i]<=Time.frameCount){
            if(retired[i]!=null){retired[i].Release();Destroy(retired[i]);}
            retired.RemoveAt(i);due.RemoveAt(i);
        }
    }
    void Restore(){
        pendingFrame=-1;
        if(redirected&&cam&&cam.targetTexture==scene)cam.targetTexture=null;
        redirected=false;
        if(applied&&cam){
            if(!finalColor||cam.projectionMatrix==jittered){
                if(restoreAutomatic)cam.ResetProjectionMatrix();
                else cam.projectionMatrix=clean;
            }
            cam.nonJitteredProjectionMatrix=oldNonJitter;
        }
        applied=false;
    }
    void LateUpdate(){
        if(!cam){Destroy(this);return;}
        if(!owner||!owner.UseUiSplit||!cam.enabled||cam.stereoEnabled||cam.targetTexture!=null||failures>2)hud.Restore();
        if(!cam.enabled || !owner||!owner.Active){
            presenter.enabled=false;Restore();ReleaseDepth();
            if(scene!=null&&(!owner||!owner.Active))Retire();
        }
        if(!owner)enabled=false;
    }
    void EnsureTargets(int ow,int oh,int q){
        int w=RenderSize(ow,q),h=RenderSize(oh,q);
        int samples=finalColor&&cam.allowMSAA&&cam.actualRenderingPath==RenderingPath.Forward?
            Mathf.Max(1,QualitySettings.antiAliasing):1;
        if(gameSamples!=samples||w!=frame.w||h!=frame.h||ow!=frame.ow||oh!=frame.oh||q!=frame.q||
            frame.nr!=(owner.NvidiaNr?1:0)||nativeInput!=owner.NativeInput||(finalColor&&DX.lean&&(sharp!=null)!=(owner.Strength>0))||TargetsLost())Rebuild(w,h,ow,oh,q,samples);
    }
    void OnPreCull(){
        Restore();presenter.enabled=false;
        if(!owner||!owner.Active || cam.targetTexture!=null || cam.stereoEnabled || failures>2||
           submittedFrame==Time.frameCount)return;
        if(finalColor&&(cam.targetDisplay!=0||cam.rect!=new Rect(0,0,1,1)||cam.cullingMask==0))return;
        try{
            if(finalColor)CheckEffects();
            int ow=Screen.width,oh=Screen.height,q=owner.Quality;
            if(ow<=0||oh<=0)return;
            EnsureTargets(ow,oh,q);
            int w=frame.w,h=frame.h;
            float s=q<0?1f:Ratios[q];
            if(finalColor&&DX.lean&&owner.Quality<0)ReleaseDepth();else RequestDepth();
            ReadProjection(ow,oh);
            // DLSS-G can briefly report zero while rebuilding after a toggle.
            // Avoid switching panels for a single frame during that transition.
            int state=owner.UseUiSplit&&!uiFailed&&DX.fw_count(3)==0?DX.uiStatus(0):-1;
            if(state<0)hudReady=0;
            else if(hudReady<2)hudReady=state==1?hudReady+1:0;
            if(hudReady==2){
                try{hud.Prepare(cam);}
                catch(Exception e){StopOverlay();uiFailed=true;owner.Report("Desktop HUD fallback: "+e.Message);}
            }else hud.Restore();
            presenter.depth=cam.depth+.25f;
            Redirect();
            presenter.enabled=true;display.image=scene;
            if(wasJittered!=owner.Jitter||showNative!=owner.NativeDetail)reset=3;
            wasJittered=owner.Jitter;showNative=owner.NativeDetail;
            int n=1+(serial%Mathf.RoundToInt(8/(s*s)));
            jitterX=q<0||!wasJittered?0:Halton(n,2);jitterY=q<0||!wasJittered?0:Halton(n,3);
            if(wasJittered){
                Matrix4x4 p=clean;p.m02+=2*jitterX/w;p.m12+=2*jitterY/h;
                cam.nonJitteredProjectionMatrix=clean;jittered=p;cam.projectionMatrix=p;applied=true;
            }
        }catch(Exception ex){Fail(ex);}
    }
    void Fail(Exception e){hud.Restore();failures++;Restore();owner.Report("Render error "+e);}
    bool CameraTexture(RenderTexture rt,RenderTextureFormat format){
        return rt&&rt.IsCreated()&&rt.width==frame.w&&rt.height==frame.h&&rt.format==format&&
            rt.dimension==TextureDimension.Tex2D&&rt.antiAliasing==1&&!rt.useMipMap;
    }
    bool TryCameraInputs(RenderTexture dst,Texture velocity,Texture depth,out IntPtr m,out IntPtr d){
        m=d=IntPtr.Zero;
        if(!NativeFg||DX.cameraInputs==null||dst!=scene||effectCount!=0||cam.commandBufferCount!=0||
           !CameraTexture(velocity as RenderTexture,RenderTextureFormat.RGHalf)||
           !CameraTexture(depth as RenderTexture,RenderTextureFormat.Depth))return false;
        // Temporary camera surfaces can be recycled between frames, even with the same Unity ID.
        m=velocity.GetNativeTexturePtr();
        d=depth.GetNativeTexturePtr();
        return DX.cameraInputs(m,d,frame.w,frame.h)!=0;
    }
    void StageInputs(Texture velocity,Texture depth){
        // Keep fallbacks through short camera cuts and intermittent effects.
        lastDirectFrame=-1;
        if(!mv)mv=Make(frame.w,frame.h,RenderTextureFormat.RGHalf,false);
        if(!z)z=Make(frame.w,frame.h,RenderTextureFormat.RFloat,false);
        if(frame.motion==IntPtr.Zero||frame.depth==IntPtr.Zero){
            frame.motion=mv.GetNativeTexturePtr();
            frame.depth=z.GetNativeTexturePtr();
        }
        CopyInput(velocity,mv);
        CopyInput(depth,z);
    }
    void RetireFallbackInputs(){
        int now=Time.frameCount;
        if(lastDirectFrame<0||now!=lastDirectFrame+1){
            firstDirectFrame=now;
            directSince=Time.realtimeSinceStartup;
        }
        lastDirectFrame=now;
        if(now-firstDirectFrame<29||Time.realtimeSinceStartup-directSince<1.5f)return;
        // Only successful direct submissions reach here. Queued native frames
        // hold their own references. Use the normal camera retirement delay.
        retired.Add(mv);due.Add(now+12);
        retired.Add(z);due.Add(now+12);
        mv=z=null;
        frame.motion=frame.depth=IntPtr.Zero;
        lastDirectFrame=-1;
        owner.Report("Camera direct inputs stable, retiring fallback motion and depth");
    }
    void OnRenderImage(RenderTexture src,RenderTexture dst){
        if(!redirected || src.width!=frame.w || src.height!=frame.h){
            Graphics.Blit(src,dst);Restore();return;
        }
        bool written=false;
        try{
            profileFrame=finalColor&&DX.lean&&owner.MeasureGpu&&(serial&3)==0;
            if(profileFrame)GL.IssuePluginEvent(DX.render,17);
            IntPtr m=IntPtr.Zero,d=IntPtr.Zero;
            bool immediate=false;
            if(!sharpOnly){
                Texture velocity=Shader.GetGlobalTexture(motionID),depth=Shader.GetGlobalTexture(depthID);
                hasDepth=depth!=null;hasMotion=velocity!=null;
                immediate=TryCameraInputs(dst,velocity,depth,out m,out d);
                if(!immediate)StageInputs(velocity,depth);
                if(submittedFrame<0||cameraInputs!=immediate){
                    cameraInputs=immediate;
                    owner.Report("Inputs depth="+hasDepth+" motion="+hasMotion+" camera="+cam.name+" directInputs="+immediate);
                }
            }else cameraInputs=hasDepth=hasMotion=false;
            if(profileFrame)GL.IssuePluginEvent(DX.render,18);
            if(finalColor){
                pendingFrame=Time.frameCount;
                // Queue consumption before Unity recycles camera inputs. The presenter
                // still owns restore, UI capture and output. Effects use deferred submission.
                if(immediate){
                    Graphics.Blit(src,dst);
                    written=true;
                    SubmitImage(scene,m,d);
                }
            }else SubmitImage(src);
        }catch(Exception ex){Fail(ex);}
        finally{
            if(!written)Graphics.Blit(src,dst);
            if(pendingFrame<0)Restore();
        }
    }
    void CopyInput(Texture input,RenderTexture dst){
        var rt=input as RenderTexture;
        // Unity depth/stencil, MSAA, scaled or array inputs require a shader conversion.
        if(finalColor&&rt&&rt.IsCreated()&&rt.width==dst.width&&rt.height==dst.height&&
           rt.dimension==dst.dimension&&rt.format==dst.format&&rt.antiAliasing==1&&
           !rt.useMipMap&&rt!=dst&&
           (rt.sRGB==dst.sRGB||(NativeFg&&dst==mv&&rt.format==RenderTextureFormat.RGHalf)))
            Graphics.CopyTexture(rt,dst);
        else Graphics.Blit(input==null?Texture2D.blackTexture:input,dst);
    }
    internal void EndTiming(){
        if(profileFrame){GL.IssuePluginEvent(DX.render,19);profileFrame=false;}
    }
    internal void FinishCamera(){
        if(pendingFrame<0)return;
        try{
            if(!cameraInputs&&pendingFrame==Time.frameCount&&redirected&&cam.targetTexture==scene&&owner&&owner.Active)
                SubmitImage(scene);
        }catch(Exception ex){Fail(ex);}
        finally{Restore();}
    }
    bool previousPost;
    void SubmitImage(RenderTexture input,IntPtr motion=default(IntPtr),IntPtr depth=default(IntPtr)){
        bool processed=false;
        bool useLegacy=owner.LegacyActive&&hasMotion&&hasDepth&&mv&&z&&owner.LegacyValues["Intensity"]>0;
        bool post=useLegacy&&!nativeInput&&up&&owner.LegacyValues["NRBeforeDLSS"]==0;
        if(post!=previousPost){reset=3;previousPost=post;}
        if(useLegacy){
            if(!post)processed=legacy.Process(owner,cam,input,mv,z,direct?scene:color,reset>0,false);
        }else {
            legacy.Close();
            if(owner.LegacyActive)owner.legacyFrames=0;
        }
        // Avoid leaving color bound as an RTV when RCAS immediately reads it.
        if(!direct&&!processed){
            if(finalColor)Graphics.CopyTexture(input,color);
            else Graphics.Blit(input,color);
        }
        var original=direct?scene:color;
        frame.jx=-jitterX;frame.jy=-jitterY;
        frame.dlssg=owner.Dlssg?1:0;frame.amount=owner.Strength;frame.autoExp=nativeInput||owner.Exposure?1:0;
        if(frame.model!=owner.SelectedPreset){
            frame.model=owner.SelectedPreset;
            reset=3;baseSr=DX.fw_count(0);baseSharp=DX.fw_count(1);
        }
        frame.dt=Time.unscaledDeltaTime*1000;frame.reset=reset>0?1:0;
        if(reset>0)reset--;
        int slot=serial++&15;
        int code=DX.fw_count(3);
        DX.Frame submission=frame;
        if(motion!=IntPtr.Zero){submission.motion=motion;submission.depth=depth;}
        if(DX.fw_submit(slot,ref submission)!=0){
            submittedFrame=Time.frameCount;
            if(nativeInput)GL.IssuePluginEvent(DX.nativeInput,frame.nr==1?2:1);
            try{GL.IssuePluginEvent(DX.render,post?32+slot:slot);}
            finally{if(nativeInput)GL.IssuePluginEvent(DX.nativeInput,0);}
            GL.InvalidateState();
            if(motion!=IntPtr.Zero&&depth!=IntPtr.Zero&&code==0&&mv&&z&&NativeFg)
                RetireFallbackInputs();
            if(post){
                // Reuse the SR output after its read into the old model's private input.
                // Always complete the slot, even during model warm-up or fallback.
                try{
                    if(code==0&&DX.fw_count(0)>baseSr)
                        legacy.Process(owner,cam,up,mv,z,up,frame.reset!=0,true);
                }finally{
                    GL.IssuePluginEvent(DX.finishNr,slot);
                    GL.InvalidateState();
                }
            }
            if(code==0 && serial>2){
                if((showNative&&!nativeInput)||(nativeInput&&frame.nr==0&&frame.amount<=0))display.image=original;
                else if(frame.amount>0 && DX.fw_count(1)>baseSharp && DX.fw_count(4)==0)display.image=sharp;
                else if(up&&frame.q>=0 && DX.fw_count(0)>baseSr)display.image=up;
                else display.image=original;
            }else display.image=original;
        }else display.image=original;
    }
    void OnDisable(){
        StopOverlay();nextCheck=0;
        Restore();ReleaseDepth();
        if(presenter!=null)presenter.enabled=false;
        RestoreDisplay();
    }
    void OnDestroy(){
        if(presenter!=null)Destroy(presenter.gameObject);
        Retire();hud.Dispose();
    }
}
