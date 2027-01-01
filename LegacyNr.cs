using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using UnityEngine;
using BepInEx;
using BepInEx.Configuration;
using System.Reflection;

// VamDlssNr 1.0.3, ABI 4. Only the NR view API is used. Unity, camera,
// SR, FG, UI and hotkeys remain under FrameWeave's exclusive control.
internal sealed partial class LegacyNr {
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true,SetLastError=true)]
    static extern IntPtr LoadLibraryExW(string file,IntPtr reserved,uint flags);
    delegate IntPtr Status(int view);
    delegate int Open();
    delegate IntPtr Event();
    delegate int Init(int view,[MarshalAs(UnmanagedType.LPWStr)]string model,int w,int h,int passes,int mask,IntPtr texture);
    delegate int Bind(int view,IntPtr color,IntPtr mv,IntPtr depth,IntPtr output,IntPtr mask,int w,int h,int x,int y);
    delegate void Params(int view,float mix,float tone,float detail,float skin,float mx,float my,
                         int preset,int style,int reverseZ,int ui,int mask,int reset);
    delegate void Release(int view);
    delegate void Barrier();
    static Open open;
    static Init init;
    static Bind bind;
    static Params set;
    static Release close;
    static Barrier begin,end;
    static DX.Count evaluated,removed;
    static IntPtr render,module;
    static string model;
    static string Folder {get{return Path.Combine(Paths.ConfigPath,@"FrameWeave\LegacyNR");}}
    static bool Valid(string path,string hash){
        if(!File.Exists(path)||(File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)return false;
        using(var f=File.OpenRead(path))using(var sha=SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(f)).Replace("-","")==hash;
    }
    static bool Import(string source){
        string engine=Path.Combine(source,LegacyFiles.Engine),weights=Path.Combine(source,LegacyFiles.Model);
        if(!Valid(engine,LegacyFiles.EngineHash)||!Valid(weights,LegacyFiles.ModelHash))return false;
        string temp=Folder+"-"+Guid.NewGuid().ToString("N");
        Directory.CreateDirectory(Path.Combine(temp,"nvngx.dll"));
        Directory.CreateDirectory(Path.Combine(temp,"ngx"));
        try{
            File.Copy(engine,Path.Combine(temp,LegacyFiles.Engine));
            File.Copy(weights,Path.Combine(temp,LegacyFiles.Model));
            Directory.Move(temp,Folder);
        }finally{
            if(Directory.Exists(temp)){
                File.Delete(Path.Combine(temp,LegacyFiles.Engine));File.Delete(Path.Combine(temp,LegacyFiles.Model));
                Directory.Delete(Path.Combine(temp,"nvngx.dll"));Directory.Delete(Path.Combine(temp,"ngx"));Directory.Delete(temp);
            }
        }
        return true;
    }
    static bool ImportMask(string source){
        if(!Valid(Path.Combine(source,LegacyFiles.Tracker),LegacyFiles.TrackerHash)||!Valid(Path.Combine(source,LegacyFiles.Bundle),LegacyFiles.BundleHash))return false;
        foreach(string name in new[]{LegacyFiles.Tracker,LegacyFiles.Bundle}){
            string destination=Path.Combine(Folder,name);
            if(!File.Exists(destination))File.Copy(Path.Combine(source,name),destination,false);
        }
        return true;
    }
    static Assembly trackerAssembly;
    internal static void PrepareMask(){
        if(trackerAssembly!=null)return;
        string dll=Path.Combine(Folder,LegacyFiles.Tracker),bundle=Path.Combine(Folder,LegacyFiles.Bundle);
        if(!File.Exists(dll)||!File.Exists(bundle))FindBackup(ImportMask);
        if(!Valid(dll,LegacyFiles.TrackerHash)||!Valid(bundle,LegacyFiles.BundleHash))
            throw new IOException("分区控制需要旧版 VamDlssNrPlugin.dll 和 vamdlssnr 资源包");
        var a=Assembly.LoadFrom(dll);
        if(!string.Equals(a.Location,dll,StringComparison.OrdinalIgnoreCase))
            throw new IOException("检测到另一份旧版插件，请停用后重启");
        trackerAssembly=a;
    }
    static void FindBackup(Func<string,bool> import){
        string root=Path.Combine(Paths.GameRootPath,@"PluginBackups\FrameWeave");
        if(!Directory.Exists(root))return;
        foreach(string dir in Directory.GetDirectories(root,"standalone-*"))
            if(import(Path.Combine(dir,"VamDlssNr")))return;
        root=Path.Combine(root,"Installer220");
        if(Directory.Exists(root))foreach(string dir in Directory.GetDirectories(root))
            if(import(Path.Combine(dir,@"before\BepInEx\plugins\VamDlssNr")))return;
    }
    internal static void Prepare(){
        if(render!=IntPtr.Zero)return;
        if(BepInEx.Bootstrap.Chainloader.PluginInfos.ContainsKey("uncleburrito.vamdlssnr")||
           (module==IntPtr.Zero&&DX.GetModuleHandleW("VamDlssNr.dll")!=IntPtr.Zero))
            throw new IOException("请先停用独立运行的 VamDlssNr");
        if(!Directory.Exists(Folder))FindBackup(Import);
        string path=Path.Combine(Folder,LegacyFiles.Engine);
        model=Path.Combine(Folder,LegacyFiles.Model);
        if(!Valid(path,LegacyFiles.EngineHash)||!Valid(model,LegacyFiles.ModelHash))
            throw new IOException("缺少旧版 NR 组件，请退出游戏后用安装器选 10 导入");
        if(module==IntPtr.Zero)module=LoadLibraryExW(path,IntPtr.Zero,0x800);
        if(module==IntPtr.Zero)throw new IOException("旧版 NR 加载失败 "+Marshal.GetLastWin32Error());
        if(DX.Export<Open>(module,"vdn_abi_version")()!=4)throw new IOException("旧版 NR 接口不匹配");
        open=DX.Export<Open>(module,"vdn_view_open");
        init=DX.Export<Init>(module,"vdn_view_init");
        bind=DX.Export<Bind>(module,"vdn_set_textures");
        set=DX.Export<Params>(module,"vdn_set_params");
        close=DX.Export<Release>(module,"vdn_view_close");
        begin=DX.Export<Barrier>(module,"vdn_rebuild_begin");
        end=DX.Export<Barrier>(module,"vdn_rebuild_end");
        evaluated=DX.Export<DX.Count>(module,"vdn_frames_evaluated");
        removed=DX.Export<DX.Count>(module,"vdn_nr_device_removed");
        render=DX.Export<Event>(module,"vdn_get_render_event_func")();
        if(render==IntPtr.Zero)throw new IOException("旧版 NR 无渲染回调");
    }

    int view=-1,passes,style,stalled,previous;
    RenderTexture input,output,motion,depth,scaledMotion,scaledDepth;
    LegacyMask mask;
    bool after;
    static RenderTexture Surface(int w,int h,RenderTextureFormat format,bool stereo=false){
        var t=new RenderTexture(w,h,0,format,RenderTextureReadWrite.Linear);
        if(stereo)t.vrUsage=VRTextureUsage.TwoEyes;
        t.name="FrameWeave NR "+format;t.filterMode=FilterMode.Point;t.wrapMode=TextureWrapMode.Clamp;
        if(!t.Create()){UnityEngine.Object.Destroy(t);throw new IOException("旧版 NR 辅助纹理分配失败");}
        return t;
    }
    static RenderTexture Create(int w,int h,bool stereo=false){
        var t=new RenderTexture(w,h,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
        if(stereo)t.vrUsage=VRTextureUsage.TwoEyes;
        t.name="FrameWeave VamDlssNr";t.filterMode=FilterMode.Point;
        if(!t.Create()){UnityEngine.Object.Destroy(t);throw new IOException("旧版 NR 纹理分配失败");}
        return t;
    }
    internal void Close(){
        if(view<0)return;
        begin();
        try{
            close(view);view=-1;
            if(input)UnityEngine.Object.Destroy(input);
            if(output)UnityEngine.Object.Destroy(output);
            if(mask!=null){mask.Dispose();mask=null;}
            if(scaledMotion)UnityEngine.Object.Destroy(scaledMotion);
            if(scaledDepth)UnityEngine.Object.Destroy(scaledDepth);
            input=output=motion=depth=scaledMotion=scaledDepth=null;
        }finally{end();}
    }
    internal bool Process(FrameWeave owner,Camera camera,RenderTexture source,RenderTexture mv,RenderTexture z,RenderTexture target,bool reset,bool post){
        var savedTarget=RenderTexture.active;
        try{
            var n=owner.LegacyValues;
            // A zero mix must be an exact passthrough, including HDR highlights.
            if(n["Intensity"]==0){Close();owner.legacyFrames=0;return false;}
            int w=source.width,h=source.height;
            bool regional=n["ControlMask"]!=0;
            if(after!=post||regional!=(mask!=null)||view<0||motion!=mv||depth!=z||!input||!output||!input.IsCreated()||!output.IsCreated()||passes!=n["Passes"]||
               input.width!=w||input.height!=h||(scaledMotion&&(!scaledMotion.IsCreated()||!scaledDepth.IsCreated()))||
               (mask!=null&&!mask.Ready)){
                Close();
                view=open();
                if(view<0)throw new IOException("没有空闲旧版 NR 视图");
                motion=mv;depth=z;passes=n["Passes"];
                after=post;
                input=Create(w,h);output=Create(w,h);
                if(mv.width!=w||mv.height!=h){
                    scaledMotion=Surface(w,h,RenderTextureFormat.RGHalf);
                    scaledDepth=Surface(w,h,RenderTextureFormat.RFloat);
                }
                if(regional){
                    PrepareMask();
                    mask=new LegacyMask();
                    mask.Start(trackerAssembly,mv.width,mv.height,w,h);
                }
                IntPtr color=input.GetNativeTexturePtr();
                int rc=init(view,model,w,h,passes,regional?1:0,color);
                if(rc!=0){
                    owner.Report("VamDlssNr init "+rc+" "+Marshal.PtrToStringAnsi(DX.Export<Status>(module,"vdn_status_text")(view)));
                    throw new IOException("初始化失败 "+rc);
                }
                rc=bind(view,color,(scaledMotion?scaledMotion:mv).GetNativeTexturePtr(),(scaledDepth?scaledDepth:z).GetNativeTexturePtr(),
                        output.GetNativeTexturePtr(),regional?mask.Texture.GetNativeTexturePtr():IntPtr.Zero,0,0,0,0);
                if(rc!=0)throw new IOException("绑定纹理失败 "+rc);
                owner.Report("VamDlssNr view="+view+" "+w+"x"+h+" passes="+passes+" post="+post+" mask="+regional);
                reset=true;previous=stalled=owner.legacyFrames=0;
            }
            if(removed(view)!=0)throw new IOException("旧版 NR 设备异常");
            int count=evaluated(view);
            if(count!=previous){previous=count;stalled=0;}
            else if(++stalled>30)throw new IOException("旧版 NR 未输出画面");
            owner.legacyFrames=count;
            if(scaledMotion){Graphics.Blit(mv,scaledMotion);Graphics.Blit(z,scaledDepth);}
            var strengths=new Vector3(n["Intensity"],n["LocalTone"],n["LocalStructure"])*.01f;
            if(regional)strengths=mask.Draw(camera,z,n,strengths);
            Graphics.Blit(source,input);
            set(view,strengths.x,strengths.y,strengths.z,-1,-w,h,0,
                n["Style"],1,0,regional?1:0,reset||style!=n["Style"]?1:0);
            style=n["Style"];
            GL.IssuePluginEvent(render,0x100|view);
            GL.InvalidateState();
            // Do not show uninitialized or stalled output.
            if(count==0||stalled>2||owner.OriginalHeld)return false;
            Graphics.Blit(output,target);
            return true;
        }catch(Exception e){Close();owner.LegacyFailed(e.GetBaseException());return false;}
        finally{RenderTexture.active=savedTarget;}
    }

    // Use only the original mesh tracker and mask shaders. Do not instantiate
    // the old BepInEx entry point, camera capture, menu or NGX manager.
    sealed class LegacyMask {
        const BindingFlags All=BindingFlags.Instance|BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
        RenderTexture raw,soft;
        internal RenderTexture Texture;
        internal bool Ready {get{return raw&&raw.IsCreated()&&Texture&&Texture.IsCreated()&&tracker;}}
        Component tracker;
        object hair;
        object[] eyeViews;
        Array views;
        FieldInfo current,clean,position;
        MethodInfo drawSkin,drawHair;
        Material blur;
        readonly Color[] colors=new Color[6];
        readonly object[] skinArgs=new object[6],hairArgs=new object[6];
        readonly string[,] keys=new string[6,3];
        static void Configure(Type t){
            // Bind in memory. Leave the user's config and hotkeys untouched.
            var cfg=new ConfigFile(Path.Combine(Folder,Guid.NewGuid().ToString("N")+".cfg"),false);
            cfg.SaveOnConfigSet=false;
            foreach(string name in new[]{"Enabled","SkinMotionVectors","HairMotionVectors","SeamClip","SrEnabled","HairInjectVelocity","PerObjectTestMotion"})
                t.GetField("Cfg"+name,All).SetValue(null,cfg.Bind<bool>("Mask",name,
                    name=="Enabled"||name=="SkinMotionVectors"||name=="HairMotionVectors"||name=="SeamClip",""));
            t.GetField("CfgSkinMotionAlphaCutoff",All).SetValue(null,cfg.Bind<float>("Mask","Cutoff",.5f,""));
            t.GetField("CfgSkinMotionMax",All).SetValue(null,cfg.Bind<float>("Mask","Max",.25f,""));
            t.GetField("CfgMaskAnatomyNames",All).SetValue(null,cfg.Bind<string>("Mask","Parts",
                "gums,tongue,teeth,tooth,lacrimal,tear,lash,brow,scalp,cornea,sclera,iris,pupil,nail",""));
        }
        internal void Start(Assembly a,int w,int h,int ow,int oh,bool stereo=false){
            var type=a.GetType("VamDlssNr.SkinMotionTracker",true);
            var vt=a.GetType("VamDlssNr.MotionView",true);
            Configure(a.GetType("VamDlssNr.VamDlssNrPlugin",true));
            int eyes=stereo?2:1;
            views=Array.CreateInstance(vt,eyes);
            eyeViews=new object[eyes];
            for(int i=0;i<eyes;i++){
                eyeViews[i]=Activator.CreateInstance(vt);
                vt.GetField("TargetXRange",All).SetValue(eyeViews[i],new Vector2((float)i/eyes,(i+1f)/eyes));
            }
            current=vt.GetField("CurrentVP",All);
            clean=vt.GetField("NonJitteredVP",All);
            position=vt.GetField("CameraPos",All);
            for(int i=0;i<6;i++)for(int c=0;c<3;c++)keys[i,c]=Routes.Regions[i]+Routes.Channels[c];
            raw=Surface(w,h,RenderTextureFormat.ARGB32);
            Texture=Surface(ow,oh,RenderTextureFormat.ARGB32);
            var go=new GameObject("FrameWeave Legacy Mask");
            go.hideFlags=HideFlags.HideAndDontSave;
            try{tracker=go.AddComponent(type);}
            catch{UnityEngine.Object.Destroy(go);throw;}
            if(!(bool)type.GetMethod("EnsureMaterial",All).Invoke(tracker,null))throw new IOException("旧版分区着色器不可用");
            blur=(Material)type.GetProperty("MaskBlurMaterial",All).GetValue(null,null);
            if(!blur||!blur.shader.isSupported)throw new IOException("旧版分区柔化着色器不可用");
            hair=type.GetField("Hair",All).GetValue(tracker);
            drawSkin=type.GetMethod("DrawMaskInto",All);
            drawHair=hair.GetType().GetMethod("DrawMaskInto",All);
            foreach(var args in new[]{skinArgs,hairArgs}){args[0]=raw;args[1]=views;args[2]=.005f;args[4]=false;}
            skinArgs[3]=colors;
        }
        Vector3 SetColors(Neural n,Vector3 global){
            Vector3 peak=Vector3.zero;
            for(int i=0;i<6;i++){
                var v=new Vector3(n[keys[i,0]],n[keys[i,1]],n[keys[i,2]])*.01f;
                peak=Vector3.Max(peak,v);
                colors[i]=new Color(v.x,v.y,v.z,i==0?0:i==5?.5f:1);
            }
            var sent=Vector3.Min(Vector3.Scale(global,peak),new Vector3(1,2,2));
            for(int i=0;i<6;i++)for(int c=0;c<3;c++)
                colors[i][c]=sent[c]>0?Mathf.Clamp01(global[c]*colors[i][c]/sent[c]):1;
            return sent;
        }
        internal Vector3 Draw(Camera cam,RenderTexture depth,Neural n,Vector3 global){
            var sent=SetColors(n,global);
            bool stereo=views.Length==2;
            for(int i=0;i<views.Length;i++){
                var eye=(Camera.StereoscopicEye)i;
                var view=stereo?cam.GetStereoViewMatrix(eye):cam.worldToCameraMatrix;
                var projection=stereo?cam.GetStereoProjectionMatrix(eye):cam.projectionMatrix;
                var vp=GL.GetGPUProjectionMatrix(projection,true)*view;
                current.SetValue(eyeViews[i],vp);
                clean.SetValue(eyeViews[i],stereo?vp:GL.GetGPUProjectionMatrix(cam.nonJitteredProjectionMatrix,true)*view);
                position.SetValue(eyeViews[i],stereo?(Vector3)view.inverse.GetColumn(3):cam.transform.position);
                views.SetValue(eyeViews[i],i);
            }
            hairArgs[3]=colors[1];
            var previous=RenderTexture.active;
            var saved=Shader.GetGlobalTexture("_CameraDepthTexture");
            try{
                Shader.SetGlobalTexture("_CameraDepthTexture",depth);
                RenderTexture.active=raw;
                GL.Clear(false,true,colors[0]);
                drawSkin.Invoke(tracker,skinArgs);
                drawHair.Invoke(hair,hairArgs);
            }finally{
                RenderTexture.active=previous;
                Shader.SetGlobalTexture("_CameraDepthTexture",saved);
            }
            int radius=n["Softness"];
            if(radius==0)Graphics.Blit(raw,Texture);
            else{
                if(!soft||!soft.IsCreated()){
                    if(soft)UnityEngine.Object.Destroy(soft);
                    soft=Surface(raw.width,raw.height,RenderTextureFormat.ARGB32);
                    soft.filterMode=FilterMode.Bilinear;
                }
                blur.SetFloat("_VdnEyes",views.Length);
                blur.SetVector("_VdnBlurStep",new Vector4(radius*.25f/raw.width,0,0,0));
                Graphics.Blit(raw,soft,blur);
                blur.SetVector("_VdnBlurStep",new Vector4(0,radius*.25f/raw.height,0,0));
                Graphics.Blit(soft,Texture,blur);
            }
            return sent;
        }
        internal void Dispose(){
            if(tracker)UnityEngine.Object.Destroy(tracker.gameObject);
            if(raw)UnityEngine.Object.Destroy(raw);
            if(soft)UnityEngine.Object.Destroy(soft);
            if(Texture)UnityEngine.Object.Destroy(Texture);
        }
    }
}
