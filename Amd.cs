using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Globalization;

// AMDLSS5 2.5.0, optional universal Vulkan adapter. Never install a second
// version.dll proxy. Let the host resolve its private files from its own folder.
internal static class AmdAdapter {
    static readonly string[] Modules={"nr_host.dll","nr_native_adapter.dll","nr_vk_backend.dll"};
    static readonly string[] Hashes={
        "85860F02CB6A3CEB5F45114DE0239DEED1CCBAD9F5367520F96FC0C50BF382C1",
        "15464CD7DEC00EBE240E6C94158522DD92551EFF4D13F0BC04420FB814892A33",
        "2312815389534C47D1C0F57EB9FD0075E0EA61CC143F215396C746E790D990DD"
    };
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern IntPtr LoadLibraryExW(string name,IntPtr file,uint flags);
    static string Verify(string root,int vendor){
        if(vendor!=0x1002)throw new IOException("仅限 AMD Radeon");
        string dir=Path.Combine(root,@"FrameWeaveRuntime\AMD");
        if(!File.Exists(Path.Combine(dir,"universal.ini")))throw new IOException("缺少 AMDLSS5 2.5.0 实验运行库");
        for(int i=0;i<Modules.Length;i++){
            using(var stream=File.OpenRead(Path.Combine(dir,Modules[i])))
            using(var sha=SHA256.Create()){
                if(BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","")!=Hashes[i])
                    throw new IOException("AMD 运行库校验失败 "+Modules[i]);
            }
        }
        return dir;
    }
    internal static void Check(string root,int vendor){Verify(root,vendor);}
    internal static string Configure(string template,Neural n){
        var ini=new Ini(template);
        const string s="AMDLSS5";
        ini.Put(s,"Enabled","1");ini.Put(s,"NeuralHostBackend","vulkan");
        ini.Put(s,"NeuralAnrFg","0");ini.Put(s,"NeuralEntradaExternaDX11","1");ini.Put(s,"NeuralMenuDX11","0");
        ini.Put(s,"NeuralStyle",n["Style"].ToString());
        ini.Put(s,"NeuralCenaForca",(n["Intensity"]/100m).ToString("0.00",CultureInfo.InvariantCulture));
        ini.Put(s,"NeuralDetailStrength",(n["LocalStructure"]/100m).ToString("0.00",CultureInfo.InvariantCulture));
        ini.Put(s,"NeuralColorStrength",(n["ColourStrength"]/100m).ToString("0.00",CultureInfo.InvariantCulture));
        return ini.Data;
    }
    internal static void Start(string root,int vendor,Neural n){
        string dir=Verify(root,vendor);
        string config=Configure(File.ReadAllText(Path.Combine(dir,"universal.ini")),n);
        File.WriteAllText(Path.Combine(dir,"amdlss5.ini"),config,new UTF8Encoding(false));
        for(int i=0;i<2;i++)
            if(LoadLibraryExW(Path.Combine(dir,Modules[i]),IntPtr.Zero,0x1100)==IntPtr.Zero)
                throw new IOException("AMD 组件加载失败 "+Modules[i]+" "+Marshal.GetLastWin32Error());
    }
}