using System;
using System.IO;
using System.Runtime.InteropServices;
using BepInEx.Configuration;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR;
using UnityEngine.UI;

public sealed partial class FrameWeave {
    ConfigEntry<bool> legacyVr;
    WeaveVrCamera vrCapture;
    Text vrInfo;
    string vrFailure;
    readonly bool openXrRequested=Environment.GetEnvironmentVariable("FRAMEWEAVE_OPENXR")=="1";
    float xrCheckAt;
    int xrState;
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern bool GetModuleHandleExW(uint flags,string name,out IntPtr module);
    [DllImport("kernel32.dll",ExactSpelling=true)]
    static extern bool FreeLibrary(IntPtr module);

    // Unity still reports OpenVR through OpenComposite. Check successful stereo
    // submissions, including when NR is off, without loading the layer ourselves.
    void CheckOpenXr(){
        if(!openXrRequested||Time.realtimeSinceStartup<xrCheckAt)return;
        xrCheckAt=Time.realtimeSinceStartup+.5f;
        int state=0;
        IntPtr module;
        if(XRSettings.isDeviceActive&&XRSettings.loadedDeviceName=="OpenVR"&&
           GetModuleHandleExW(0,"FrameWeaveXR.dll",out module)){
            try{state=DX.Export<DX.Status>(module,"FrameWeaveXRStatus")();}
            catch(EntryPointNotFoundException){state=-1;}
            finally{FreeLibrary(module);}
        }
        if(state==xrState)return;
        xrState=state;
        Report("OpenXR via OpenComposite: "+(state>0?"stereo accepted":state<0?"submission failed":"waiting"));
    }
    string VrRuntime(){
        if(openXrRequested)return xrState>0?"OpenXR":xrState<0?"XR 提交失败":"XR 等待中";
        return string.IsNullOrEmpty(XRSettings.loadedDeviceName)?"VR":XRSettings.loadedDeviceName;
    }
    internal Neural VrValues {get{return draft.Legacy;}}
    void BindLegacyVr(){
        legacyVr=Config.Bind<bool>("LegacyVR","Enabled",false,
            "Experimental DX11 double-wide VR. Uses the saved VamDlssNr 1.0.3 settings independently of desktop NR.");
    }
    void VrRow(int x,int y,int width){
        Label("旧版 NR · VR（实验）",x,y,195,36,16,Paper,true);
        bool conflict=hotkey.Value.MainKey==KeyCode.F9&&ModifiersOf(hotkey.Value)==Ctrl;
        Label(conflict?"面板占用快捷键":"Ctrl + F9",x+195,y,138,36,14,Soft);
        Switch("LegacyVrEnabled",y,legacyVr.Value,ToggleLegacyVr,x+width);
        vrInfo=Label(LegacyVrStatus(),x+(width>500?334:0),y+(width>500?0:39),width>500?width-394:width,36,14,Soft);
    }
    void ToggleLegacyVr(){
        bool previous=legacyVr.Value;
        legacyVr.Value=!previous;
        try{Persist();}catch{legacyVr.Value=previous;throw;}
        vrFailure=null;
        Report("VR legacy NR "+(legacyVr.Value?"enabled":"disabled"));
    }
    internal void VrFailed(Exception e){
        vrFailure=e.GetBaseException().Message;
        Logger.LogWarning("VR legacy NR fallback: "+e);
    }
    string LegacyVrStatus(){
        if(openXrRequested&&xrState<=0)return xrState<0?"OpenXR 提交失败，NR 已暂停":"等待 OpenXR 双眼提交";
        if(!legacyVr.Value)return "VR 旧版 NR 已关";
        if(!XRSettings.enabled)return "已保存，下次进入 VR 时启用";
        if(vrFailure!=null)return "VR 回退 · "+vrFailure;
        if(VrValues["Intensity"]==0)return "VR 原图 · 混合为零";
        if(!XRSettings.isDeviceActive)return "VR 等待头显";
        if(!vrCapture)return "VR 等待双眼主相机";
        return vrCapture.Status;
    }
    void StopLegacyVr(){
        if(vrCapture)vrCapture.Detach();
        vrCapture=null;
    }
    internal static Camera VrMain(){
        var sc=SuperController.singleton;
        if(!XRSettings.enabled||!XRSettings.isDeviceActive||!sc||!sc.assetManagerReady||sc.isLoading)return null;
        var c=sc.isOpenVR?sc.ViveCenterCamera:sc.isOVR?sc.OVRCenterCamera:null;
        return c&&c.isActiveAndEnabled&&c.stereoEnabled&&c.stereoTargetEye==StereoTargetEyeMask.Both?c:null;
    }
    void TickLegacyVr(){
        CheckOpenXr();
        if(openXrRequested&&xrState<=0){if(vrCapture)StopLegacyVr();return;}
        var c=legacyVr.Value&&vrFailure==null&&VrValues["Intensity"]>0?VrMain():null;
        if(vrCapture&&(!c||vrCapture.Source!=c||!vrCapture.isActiveAndEnabled))StopLegacyVr();
        if(!c||vrCapture)return;
        try{
            if(SystemInfo.graphicsDeviceType!=GraphicsDeviceType.Direct3D11||SystemInfo.graphicsDeviceVendorID!=0x10de||
               !System.Text.RegularExpressions.Regex.IsMatch(gpu,@"RTX [345]0\d\d"))
                throw new NotSupportedException("需要 DX11 和 RTX 30 / 40 / 50");
            var desc=XRSettings.eyeTextureDesc;
            if(desc.vrUsage!=VRTextureUsage.TwoEyes||desc.dimension!=TextureDimension.Tex2D)
                throw new NotSupportedException("仅支持双宽立体纹理");
            LegacyNr.Prepare();
            vrCapture=c.gameObject.AddComponent<WeaveVrCamera>();
            vrCapture.Attach(this,c);
            Report("VR legacy NR camera="+c.name+" runtime="+VrRuntime());
        }catch(Exception ex){StopLegacyVr();VrFailed(ex);}
    }
}

// The XR camera owns its viewport and presentation. Never redirect it to a
// desktop target or modify projection, eye resolution, IPD or compositor state.
public sealed class WeaveVrCamera:MonoBehaviour {
    internal Camera Source {get;private set;}
    FrameWeave owner;
    DepthTextureMode added;
    readonly LegacyNr.Stereo pair=new LegacyNr.Stereo();
    static readonly int depthId=Shader.PropertyToID("_CameraDepthTexture");
    static readonly int motionId=Shader.PropertyToID("_CameraMotionVectorsTexture");
    internal string Status {get{return pair.Status;}}
    internal void Attach(FrameWeave plugin,Camera camera){
        owner=plugin;Source=camera;
        AcquireInputs();
    }
    void OnEnable(){AcquireInputs();}
    void AcquireInputs(){
        var camera=Source;
        if(!camera)return;
        added=(DepthTextureMode.Depth|DepthTextureMode.MotionVectors)&~camera.depthTextureMode;
        camera.depthTextureMode|=added;
    }
    void OnDisable(){
        pair.Close();
        if(Source)Source.depthTextureMode&=~added;
        added=DepthTextureMode.None;
    }
    internal void Detach(){
        enabled=false;
        owner=null;Source=null;
        Destroy(this);
    }
    void OnRenderImage(RenderTexture src,RenderTexture dst){
        bool processed=false;
        if(owner&&owner.isActiveAndEnabled&&Source&&Source==FrameWeave.VrMain()){
            var before=RenderTexture.active;
            try{
                processed=pair.Process(owner,Source,src,dst,Shader.GetGlobalTexture(motionId) as RenderTexture,
                    Shader.GetGlobalTexture(depthId) as RenderTexture);
            }catch(Exception ex){
                pair.Close();owner.VrFailed(ex);
            }finally{RenderTexture.active=before;}
        }
        if(!processed)Graphics.Blit(src,dst);
    }
}

internal sealed partial class LegacyNr {
    // ABI 4 addresses an eye as a subrectangle of the shared full-width textures.
    // Two view IDs keep temporal histories, resets and evaluation counters separate.
    internal sealed class Stereo {
        readonly int[] ids={-1,-1},counts=new int[2],stalls=new int[2];
        readonly bool[] warmed=new bool[2];
        RenderTexture color,output,motion,depth,regions;
        LegacyMask mask;
        int passes,style,lastFrame;
        string waiting="等待双眼输入";
        internal string Status {get{
            return waiting!=null?"VR · "+waiting:"VR 旧版 NR · 左 "+counts[0]+" / 右 "+counts[1];
        }}
        static bool Alive(RenderTexture t){return t&&t.IsCreated();}
        static bool Matches(RenderTexture t,RenderTexture src){
            return Alive(t)&&t.dimension==TextureDimension.Tex2D&&t.width==src.width&&t.height==src.height;
        }
        static void Free(ref RenderTexture t){
            if(t)UnityEngine.Object.Destroy(t);
            t=null;
        }
        internal void Close(){
            bool allocated=ids[0]>=0||ids[1]>=0;
            if(allocated)begin();
            try{
                for(int i=0;i<2;i++){
                    if(ids[i]>=0)close(ids[i]);
                    ids[i]=-1;counts[i]=stalls[i]=0;
                }
                if(mask!=null){mask.Dispose();mask=null;}
                Free(ref regions);Free(ref depth);Free(ref motion);Free(ref output);Free(ref color);
            }finally{if(allocated)end();}
        }
        void Start(FrameWeave owner,int width,int height,int nextPasses,bool regional,RenderTexture mv,RenderTexture z){
            Close();
            passes=nextPasses;
            color=Create(width,height,true);
            output=Create(width,height,true);
            // Blitting a regular texture to TwoEyes makes Unity copy the entire
            // image into each eye. Keep the same layout flag on both sides.
            motion=Surface(width,height,RenderTextureFormat.RGHalf,mv.vrUsage==VRTextureUsage.TwoEyes);
            depth=Surface(width,height,RenderTextureFormat.RFloat,z.vrUsage==VRTextureUsage.TwoEyes);
            if(regional){
                PrepareMask();
                mask=new LegacyMask();
                mask.Start(trackerAssembly,width,height,width,height,true);
                regions=Surface(width,height,RenderTextureFormat.ARGB32);
            }
            IntPtr c=color.GetNativeTexturePtr(),m=motion.GetNativeTexturePtr(),depthPtr=depth.GetNativeTexturePtr(),
                   o=output.GetNativeTexturePtr(),r=regional?regions.GetNativeTexturePtr():IntPtr.Zero;
            if(c==IntPtr.Zero||m==IntPtr.Zero||depthPtr==IntPtr.Zero||o==IntPtr.Zero||(regional&&r==IntPtr.Zero))
                throw new IOException("双眼纹理不可用");
            int eyeWidth=width/2;
            for(int eye=0;eye<2;eye++){
                int id=ids[eye]=open();
                if(id<0)throw new IOException("没有空闲的双眼 NR 视图");
                int rc=init(id,model,eyeWidth,height,passes,regional?1:0,c);
                if(rc!=0)throw new IOException("双眼 NR 初始化失败 "+rc);
                rc=bind(id,c,m,depthPtr,o,r,width,height,eye*eyeWidth,0);
                if(rc!=0)throw new IOException("双眼 NR 纹理绑定失败 "+rc);
                counts[eye]=evaluated(id);
            }
            owner.Report("VR legacy NR views="+ids[0]+","+ids[1]+" perEye="+eyeWidth+"x"+height+" passes="+passes+" mask="+regional);
        }
        static void Flip(Texture src,RenderTexture dst){
            Graphics.Blit(src,dst,new Vector2(1,-1),new Vector2(0,1));
        }
        internal bool Process(FrameWeave owner,Camera cam,RenderTexture src,RenderTexture dst,RenderTexture mv,RenderTexture z){
            if(!Alive(src)||src.vrUsage!=VRTextureUsage.TwoEyes||src.dimension!=TextureDimension.Tex2D||
               (src.width&1)!=0||!Matches(dst,src)||dst.vrUsage!=VRTextureUsage.TwoEyes){
                waiting="不支持的立体布局，显示原图";Close();return false;
            }
            // Unity 2018 marks its double-wide depth and velocity buffers as VRUsage.None.
            if(!Matches(mv,src)||!Matches(z,src)||mv.vrUsage==VRTextureUsage.OneEye||z.vrUsage==VRTextureUsage.OneEye){
                waiting="等待匹配的深度与运动矢量";Close();return false;
            }
            var n=owner.VrValues;
            bool regional=n["ControlMask"]!=0;
            bool rebuild=!Matches(color,src)||!Alive(output)||!Alive(motion)||!Alive(depth)||
                motion.vrUsage!=mv.vrUsage||depth.vrUsage!=z.vrUsage||passes!=n["Passes"]||regional!=(mask!=null)||(regional&&(!mask.Ready||!Alive(regions)));
            if(rebuild)Start(owner,src.width,src.height,n["Passes"],regional,mv,z);
            bool reset=rebuild||style!=n["Style"]||lastFrame+1!=Time.frameCount;
            lastFrame=Time.frameCount;style=n["Style"];
            bool ready=!reset;
            for(int eye=0;eye<2;eye++){
                int id=ids[eye];
                if(removed(id)!=0)throw new IOException("旧版 NR 设备异常");
                int frames=evaluated(id);
                if(reset)warmed[eye]=false;
                if(frames!=counts[eye]){
                    counts[eye]=frames;stalls[eye]=0;
                    if(!reset)warmed[eye]=true;
                }
                else if(++stalls[eye]>30)throw new IOException("双眼 NR 输出停滞");
                if(!warmed[eye]||frames<=0||stalls[eye]>2)ready=false;
            }
            Vector3 strength=new Vector3(n["Intensity"],n["LocalTone"],n["LocalStructure"])*.01f;
            if(regional){
                strength=mask.Draw(cam,z,n,strength);
                Flip(mask.Texture,regions);
            }
            Flip(src,color);Flip(mv,motion);Flip(z,depth);
            for(int eye=0;eye<2;eye++)
                set(ids[eye],strength.x,strength.y,strength.z,-1,-src.width/2,src.height,0,style,
                    SystemInfo.usesReversedZBuffer?1:0,0,regional?1:0,reset?1:0);
            GL.IssuePluginEvent(render,0x100|ids[0]);
            GL.IssuePluginEvent(render,0x100|ids[1]);
            GL.InvalidateState();
            waiting=ready?null:"等待双眼输出";
            if(!ready||owner.OriginalHeld)return false;
            Flip(output,dst);
            return true;
        }
    }
}
