using UnityEngine;
using UnityEngine.Rendering;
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
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]static extern IntPtr GetModuleHandleW(string name);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate int DlssgCommand(int operation);
    internal static DlssgCommand dlssgCommand,fsrVersion;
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
    internal static Status fw_status;
    static T Export<T>(IntPtr m,string name) where T:class{
        var p=GetProcAddress(m,name);
        if(p==IntPtr.Zero)throw new EntryPointNotFoundException(name);
        return (T)(object)Marshal.GetDelegateForFunctionPointer(p,typeof(T));
    }
    internal static IntPtr render;
    internal static void Start(string folder,string gameRoot,bool requireUnityLoad) {
        var unityPlugin=Path.Combine(Path.Combine(Path.Combine(gameRoot,"VaM_Data"),"Plugins"),"WeaveDX.dll");
        var native=requireUnityLoad?unityPlugin:(File.Exists(unityPlugin)?unityPlugin:Path.Combine(folder,"WeaveDX.native"));
        if(requireUnityLoad){int state=UnityPluginStatus();if((state&0x7F)!=0x7F)throw new IOException("Unity D3D12 plugin initialization incomplete, status=0x"+state.ToString("X2")+", D3D12 interface versions=0x"+UnityD3D12InterfaceVersions().ToString("X2")+", device/queue=0x"+UnityD3D12DeviceQueue().ToString("X2"));}
        var m=LoadLibraryW(native);
        if(m==IntPtr.Zero)throw new IOException("WeaveDX load failed");
        fw_submit=Export<Submit>(m,"fw_submit");fw_count=Export<Count>(m,"fw_count");
        fw_is_d3d12=Export<Renderer>(m,"fw_is_d3d12");
        fw_status=Export<Status>(m,"fw_status");
        if((fw_is_d3d12()!=0)!=requireUnityLoad)throw new IOException("Unity / WeaveDX renderer mismatch, status=0x"+fw_status().ToString("X2"));
        render=Export<Open>(m,"fw_open")(folder);
        if(render==IntPtr.Zero)throw new IOException("OptiScaler NGX "+(requireUnityLoad?"D3D12":"D3D11")+" entry points missing");
        var opti=GetModuleHandleW("winmm.dll");
        if(opti!=IntPtr.Zero && GetProcAddress(opti,"FrameWeaveFsrV1")!=IntPtr.Zero)
            fsrVersion=Export<DlssgCommand>(opti,"FrameWeaveFsrV1");
        if(!requireUnityLoad && opti!=IntPtr.Zero && GetProcAddress(opti,"FrameWeaveDlssgV1")!=IntPtr.Zero)
            dlssgCommand=Export<DlssgCommand>(opti,"FrameWeaveDlssgV1");
    }
}
public sealed class WeavePresent:MonoBehaviour{
    internal Texture image;
    void OnRenderImage(RenderTexture src,RenderTexture dst){
        Graphics.Blit(image==null?src:image,dst);
    }
}
public sealed class WeaveCamera:MonoBehaviour{
    internal FrameWeave owner;
    Camera cam,presenter;
    WeavePresent display;
    RenderTexture scene,color,mv,z,up,sharp;
    DX.Frame frame;
    Matrix4x4 clean,oldNonJitter;
    bool applied,redirected;
    int serial,reset,failures,baseSr,baseSharp;
    float jitterX,jitterY;
    readonly List<RenderTexture> retired=new List<RenderTexture>();
    readonly List<int> due=new List<int>();
    static readonly float[] Ratios={.5f,.58f,2f/3,1f/3,1f/1.3f,1};
    static readonly int depthID=Shader.PropertyToID("_CameraDepthTexture");
    static readonly int motionID=Shader.PropertyToID("_CameraMotionVectorsTexture");
    DepthTextureMode oldMode;
    void Awake(){
        cam=GetComponent<Camera>(); oldMode=cam.depthTextureMode;
        GameObject go=new GameObject("FrameWeave • Output");
        go.transform.SetParent(cam.transform,false);
        presenter=go.AddComponent<Camera>(); presenter.enabled=false;
        presenter.clearFlags=CameraClearFlags.Nothing;presenter.cullingMask=0;
        presenter.allowMSAA=false;presenter.allowHDR=false;
        presenter.stereoTargetEye=StereoTargetEyeMask.None;
        display=go.AddComponent<WeavePresent>();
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
    void Rebuild(int w,int h,int ow,int oh,int q){
        Retire();
        scene=Make(w,h,RenderTextureFormat.ARGBHalf,false,24);
        color=Make(w,h,RenderTextureFormat.ARGBHalf,false);
        mv=Make(w,h,RenderTextureFormat.RGHalf,false);
        z=Make(w,h,RenderTextureFormat.RFloat,false);
        up=Make(ow,oh,RenderTextureFormat.ARGBHalf,true);
        sharp=Make(ow,oh,RenderTextureFormat.ARGBHalf,true);
        frame=new DX.Frame{w=w,h=h,ow=ow,oh=oh,q=q,color=color.GetNativeTexturePtr(),motion=mv.GetNativeTexturePtr(),
            depth=z.GetNativeTexturePtr(),result=up.GetNativeTexturePtr(),finalTex=sharp.GetNativeTexturePtr()};
        baseSr=DX.fw_count(0);baseSharp=DX.fw_count(1);reset=3;
        owner.Report("Camera "+cam.name+" "+w+"x"+h+" -> "+ow+"x"+oh+" mode="+q);
    }
    void Retire(){
        foreach(var t in new[]{scene,color,mv,z,up,sharp})if(t!=null){retired.Add(t);due.Add(Time.frameCount+12);}
        scene=color=mv=z=up=sharp=null;
    }
    void Drain(bool all){
        for(int i=retired.Count-1;i>=0;i--)if(all||due[i]<=Time.frameCount){
            if(retired[i]!=null){retired[i].Release();Destroy(retired[i]);}
            retired.RemoveAt(i);due.RemoveAt(i);
        }
    }
    void Restore(){
        if(applied){cam.projectionMatrix=clean;cam.nonJitteredProjectionMatrix=oldNonJitter;applied=false;}
        if(redirected && cam.targetTexture==scene)cam.targetTexture=null;
        redirected=false;
    }
    void LateUpdate(){
        Drain(false);
        if(!cam.enabled || !owner||!owner.Active){presenter.enabled=false;Restore();if(scene!=null)Retire();}
    }
    void OnPreCull(){
        Restore();presenter.enabled=false;
        if(!owner||!owner.Active || cam.targetTexture!=null || cam.stereoEnabled || failures>2)return;
        try{
            int ow=Screen.width,oh=Screen.height,q=owner.Quality;
            if(ow<=0||oh<=0)return;
            float s=q<0?1f:Ratios[q];
            int w=Mathf.RoundToInt(ow*s),h=Mathf.RoundToInt(oh*s);
            if(scene==null||!scene.IsCreated()||w!=frame.w||h!=frame.h||ow!=frame.ow||oh!=frame.oh||q!=frame.q)Rebuild(w,h,ow,oh,q);
            cam.depthTextureMode|=DepthTextureMode.MotionVectors|DepthTextureMode.Depth;
            clean=cam.projectionMatrix;oldNonJitter=cam.nonJitteredProjectionMatrix;
            presenter.depth=cam.depth+.25f;
            cam.targetTexture=scene;redirected=true;
            presenter.enabled=true;display.image=scene;
            int n=1+(serial%Mathf.RoundToInt(8/(s*s)));
            jitterX=q<0||!owner.Jitter?0:Halton(n,2);jitterY=q<0||!owner.Jitter?0:Halton(n,3);
            Matrix4x4 p=clean;p.m02+=2*jitterX/w;p.m12+=2*jitterY/h;
            cam.nonJitteredProjectionMatrix=clean;cam.projectionMatrix=p;applied=true;
        }catch(Exception ex){Fail(ex);}
    }
    void Fail(Exception e){failures++;Restore();owner.Report("Render error "+e);}
    void OnRenderImage(RenderTexture src,RenderTexture dst){
        if(!redirected || src.width!=frame.w || src.height!=frame.h){
            Graphics.Blit(src,dst);Restore();return;
        }
        try{
            Texture velocity=Shader.GetGlobalTexture(motionID),depth=Shader.GetGlobalTexture(depthID);
            Graphics.Blit(src,color);
            Graphics.Blit(velocity==null?Texture2D.blackTexture:velocity,mv);
            Graphics.Blit(depth==null?Texture2D.blackTexture:depth,z);
            if(serial==0)owner.Report("Inputs depth="+(depth!=null)+" motion="+(velocity!=null));
            frame.jx=-jitterX;frame.jy=-jitterY;
            frame.dlssg=owner.Dlssg?1:0;frame.nr=owner.NvidiaNr?1:0;frame.amount=owner.Strength;frame.autoExp=owner.Exposure?1:0;
            if(frame.model!=owner.SelectedPreset){
                frame.model=owner.SelectedPreset;
                reset=3;baseSr=DX.fw_count(0);baseSharp=DX.fw_count(1);
            }
            frame.dt=Time.unscaledDeltaTime*1000;frame.reset=reset>0?1:0;
            if(reset>0)reset--;
            int slot=serial++&15;
            int code=DX.fw_count(3);
            if(DX.fw_submit(slot,ref frame)!=0){
                GL.IssuePluginEvent(DX.render,slot);
                GL.InvalidateState();
                if(code==0 && serial>2){
                    if(frame.amount>0 && DX.fw_count(1)>baseSharp && DX.fw_count(4)==0)display.image=sharp;
                    else if(frame.q>=0 && DX.fw_count(0)>baseSr)display.image=up;
                    else display.image=color;
                }else display.image=color;
            }else display.image=color;
            Graphics.Blit(src,dst);
        }catch(Exception ex){Graphics.Blit(src,dst);Fail(ex);}
        finally{Restore();}
    }
    void OnDisable(){
        Restore();if(cam!=null)cam.depthTextureMode=oldMode;
        if(presenter!=null)presenter.enabled=false;
    }
    void OnDestroy(){
        if(presenter!=null)Destroy(presenter.gameObject);
        Retire();Drain(true);
    }
}
