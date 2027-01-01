// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;

internal static class Launcher {
    const string LayerName="XR_APILAYER_FRAMEWEAVE_vam";
    static readonly string Root=AppDomain.CurrentDomain.BaseDirectory;
    static readonly string Bridge=Path.Combine(Root,"FrameWeave-OpenXR");
    static readonly JavaScriptSerializer Json=new JavaScriptSerializer();
    public sealed class RuntimeFile {
        public RuntimeInfo runtime {get;set;}
    }
    public sealed class RuntimeInfo {
        public string library_path {get;set;}
    }

    static void CheckFile(string path,string expected) {
        if(!File.Exists(path))throw new FileNotFoundException("找不到文件\n"+path);
        using(var file=File.OpenRead(path))
        using(var sha=SHA256.Create()){
            if(BitConverter.ToString(sha.ComputeHash(file)).Replace("-","")!=expected)
                throw new InvalidDataException("文件与验证版本不符，请检查安装或使用原来的启动方式。\n"+path);
        }
    }
    static string CheckRuntime() {
        string path=Environment.GetEnvironmentVariable("XR_RUNTIME_JSON");
        if(string.IsNullOrEmpty(path))
            path=Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Khronos\OpenXR\1","ActiveRuntime",null) as string;
        if(string.IsNullOrWhiteSpace(path)||!Path.IsPathRooted(path)||!File.Exists(path))
            throw new FileNotFoundException("找不到 64 位 OpenXR 运行时。请在头显配套软件中启用 OpenXR，连接头显后再试。\n也可以继续使用原来的 VaM 启动方式。");
        var manifest=Json.Deserialize<RuntimeFile>(File.ReadAllText(path));
        if(manifest==null||manifest.runtime==null||string.IsNullOrWhiteSpace(manifest.runtime.library_path)||
            !File.Exists(Path.Combine(Path.GetDirectoryName(path),manifest.runtime.library_path)))
            throw new InvalidDataException("OpenXR 运行时清单无效或组件缺失，请检查头显软件。\n"+path);
        return path;
    }
    static string Validate() {
        if(!File.Exists(Path.Combine(Root,"VaM.exe")))throw new FileNotFoundException("请把启动器放到 VaM.exe 所在目录。");
        CheckFile(Path.Combine(Root,@"VaM_Data\Plugins\openvr_api.dll"),"74EEB0C989D10E8AAF20DA5AE2BC1FA7DD34E74FD3C54F9CCE40544878E4E157");
        CheckFile(Path.Combine(Bridge,@"bin\vrclient_x64.dll"),Pins.Composite);
        CheckFile(Path.Combine(Bridge,@"bin\opencomposite.ini"),Pins.Settings);
        CheckFile(Path.Combine(Bridge,@"layer\FrameWeaveXR.json"),Pins.Manifest);
        CheckFile(Path.Combine(Bridge,@"layer\FrameWeaveXR.dll"),Pins.Layer);
        if(File.Exists(Path.Combine(Root,"opencomposite.ini")))
            throw new InvalidDataException("VaM 根目录已有 opencomposite.ini，可能覆盖双眼兼容设置。请先备份并移开该文件，或使用原来的启动方式。");
        return CheckRuntime();
    }
    static void Start() {
        var exe=Path.Combine(Root,"VaM.exe");
        var info=new ProcessStartInfo(exe,"-vrmode OpenVR -force-d3d11") {WorkingDirectory=Root,UseShellExecute=false};
        var env=info.EnvironmentVariables;
        var config=Directory.CreateDirectory(Path.Combine(Bridge,"config")).FullName;
        var log=Directory.CreateDirectory(Path.Combine(Bridge,"log")).FullName;
        var paths=Path.Combine(Bridge,"openvrpaths.vrpath");
        string content=Json.Serialize(new {version=1,jsonid="vrpathreg",runtime=new[]{Bridge},config=new[]{config},log=new[]{log}});
        if(!File.Exists(paths)||File.ReadAllText(paths)!=content)
            File.WriteAllText(paths,content,new UTF8Encoding(false));
        env["VR_OVERRIDE"]=Bridge;
        env["VR_PATHREG_OVERRIDE"]=paths;
        env["VR_CONFIG_PATH"]=config;
        env["VR_LOG_PATH"]=log;
        env["FRAMEWEAVE_OPENXR"]="1";
        string oldPath=env["XR_API_LAYER_PATH"], oldLayers=env["XR_ENABLE_API_LAYERS"];
        env["XR_API_LAYER_PATH"]=Path.Combine(Bridge,"layer")+(string.IsNullOrEmpty(oldPath)?"":";"+oldPath);
        env["XR_ENABLE_API_LAYERS"]=LayerName+(string.IsNullOrEmpty(oldLayers)?"":";"+oldLayers);
        using(var game=Process.Start(info)) {
            if(game==null)throw new IOException("VaM 未能启动。");
        }
    }
    [STAThread]
    static int Main(string[] args) {
        bool check=args.Length==1&&args[0]=="--check";
        try{
            string runtime=Validate();
            if(check)Console.WriteLine("OpenXR runtime manifest: "+runtime);
            else Start();
            return 0;
        }catch(Exception e){
            if(check)Console.Error.WriteLine(e.Message);
            else MessageBox.Show(e.Message,"FrameWeave OpenXR",MessageBoxButtons.OK,MessageBoxIcon.Warning);
            return 1;
        }
    }
}
