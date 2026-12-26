using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Text;
using System.Linq;

partial class Setup {
    // Pinned to dlssg-release-0.4.3-bugfix2-x64.zip, dlssg_sm86/sr.
    const string ProbeDlss="858ccff96360c3098db9264cd6f13d04a027e09b6ce7ad5bbc297570e824b4f2";
    static bool ProbeInputs(string root,string temp,bool nr){
        var expected=new System.Collections.Generic.Dictionary<string,string>();
        if(nr){
            using(var sr=new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("ProbeNR.sha256"))){
                while(!sr.EndOfStream){
                    var pair=sr.ReadLine().Split(' ');
                    expected.Add(pair[1],pair[0]);
                }
            }
        }else expected.Add("nvngx_dlss.dll",ProbeDlss);
        bool local=expected.Keys.All(rel=>File.Exists(Join(root,rel)));
        string zip=Join(Cache,Path.GetFileName(Packages[nr?0:2].Split('|')[0]));
        if(!local&&!File.Exists(zip))return false;
        offline=true;
        using(var z=local?null:ZipFile.OpenRead(Fetch(nr?0:2))){
            foreach(var kv in expected){
                if(local){
                    string src=Join(root,kv.Key);CheckLinks(src);
                    Write(temp,kv.Key,File.OpenRead(src));
                }else{
                    string entry=nr?kv.Key:"dlssg_sm86/sr/nvngx_dlss.dll";
                    var e=z.GetEntry(entry)??z.GetEntry(entry.Replace('/','\\'));
                    if(e==null)throw new IOException("依赖包缺少 "+kv.Key);
                    Write(temp,kv.Key,e.Open());
                }
                if(Hash(Join(temp,kv.Key))!=kv.Value)
                    throw new IOException("自检文件版本不匹配，已停止加载。请使用配套依赖包。 "+kv.Key);
            }
        }
        return true;
    }
    static int ProbeRun(string temp,string mode){
        var info=new ProcessStartInfo(Join(temp,"GpuProbe.exe"),mode){
            UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=temp,
            RedirectStandardOutput=true,StandardOutputEncoding=Encoding.UTF8
        };
        var output=new StringBuilder();
        using(var p=new Process{StartInfo=info}){
            p.OutputDataReceived+=delegate(object sender,DataReceivedEventArgs e){
                if(e.Data!=null)lock(output)output.AppendLine(e.Data);
            };
            p.Start();p.BeginOutputReadLine();
            if(!p.WaitForExit(60000)){
                if(!p.HasExited)p.Kill();
                p.WaitForExit();
                throw new IOException("自检超时，已结束独立测试进程。");
            }
            p.WaitForExit();
            var log=output.ToString();
            foreach(string line in log.Split('\n'))
                if(line.StartsWith("GPU ")||line.StartsWith("PASS ")||line.StartsWith("FAIL ")||line.StartsWith("NR "))Console.WriteLine(line.Trim());
            if(p.ExitCode==2&&log.Contains("SKIP NR hardware")){
                Console.WriteLine("DLSS 已通过。NR 测试仅面向 RTX 30、40、50 系。");return 2;
            }
            if(p.ExitCode==2&&log.Contains("SKIP NVIDIA RTX")){
                Console.WriteLine("DX11 设备可用。当前默认适配器不支持本项 RTX 检测，未测试 FSR 或 XeSS。");return 2;
            }
            if(p.ExitCode!=0||!log.Contains(mode=="nr"?"PASS DLSS+NR 30/30 pixels=OK":mode=="device"?"PASS device":"PASS DLSS 300/300 pixels=OK")){
                Console.WriteLine("自检未通过，进程退出码 0x{0:X8}。请检查驱动和运行库。",p.ExitCode);
                return 1;
            }
            if(mode=="nr"){
                var file=Join(temp,"OptiScaler.log");
                if(!File.Exists(file)||!File.ReadAllText(file).Contains("native model 25 set up")){
                    Console.WriteLine("未确认 NR 模型实际创建。");return 1;
                }
            }
            return 0;
        }
    }
    static int GpuCheck(string root){
        Console.WriteLine("独立 GPU 自检，使用安装器内置后端和本地运行库。无需启动 VaM，不写入游戏目录。");
        Console.WriteLine("测试默认 DX11 设备、DLSS 性能档和 NVIDIA NR 模型 25。未覆盖帧生成或游戏内稳定性。");
        string temp=Path.Combine(Path.GetTempPath(),"FrameWeave-GPU-"+Guid.NewGuid().ToString("N"));
        CheckLinks(temp);
        Directory.CreateDirectory(temp);
        try{
            var asm=Assembly.GetExecutingAssembly();
            Write(temp,"GpuProbe.exe",asm.GetManifestResourceStream("GpuProbe.exe"));
            int result=ProbeRun(temp,"device");
            if(result!=0)return result;
            if(!Directory.Exists(root))throw new IOException("找不到所选目录。");
            if(!ProbeInputs(root,temp,false)){
                Console.WriteLine("未找到配套 nvngx_dlss.dll 或本地缓存。仅完成 DX11 设备检查。");return 2;
            }
            Write(temp,"WeaveDX.dll",asm.GetManifestResourceStream("WeaveDX.dll"));
            Write(temp,"winmm.dll",asm.GetManifestResourceStream("FrameWeaveBackend.dll"));
            string ini;
            using(var sr=new StreamReader(asm.GetManifestResourceStream("OptiScaler.ini")))
                ini=sr.ReadToEnd().Replace("\r\n","\n").Replace("TargetProcessName=VaM.exe","TargetProcessName=GpuProbe.exe");
            var cfg=Join(temp,"OptiScaler.ini");
            File.WriteAllText(cfg,ini,Encoding.ASCII);
            result=ProbeRun(temp,"dlss");
            if(result!=0)return result;
            if(!ProbeInputs(root,temp,true)){
                Console.WriteLine("DLSS 已通过。缺少配套 NR 文件，未验证神经渲染。");return 2;
            }
            File.Delete(Join(temp,"OptiScaler.log"));
            File.WriteAllText(cfg,ini.Replace("Dx11Upscaler=dlss","Dx11Upscaler=dlss_12")
                .Replace("Adapter=0","Adapter=1").Replace("[DlssNr]\nEnabled=false","[DlssNr]\nEnabled=true"),Encoding.ASCII);
            result=ProbeRun(temp,"nr");
            if(result==0)Console.WriteLine("DLSS 和 NR 测试通过，已核对输出色块、模型加载记录及工作尺寸。");
            return result;
        }finally{
            try{Directory.Delete(temp,true);}
            catch(IOException){Console.WriteLine("自检临时文件被占用 "+temp);}
        }
    }
}
