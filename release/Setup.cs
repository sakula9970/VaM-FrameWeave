using System;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Linq;
using System.Text;
using System.Reflection;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows.Forms;
using System.Security.Cryptography;
[assembly: AssemblyTitle("FrameWeave Setup")]
[assembly: AssemblyVersion("0.3.2.0")]
[assembly: AssemblyInformationalVersion("0.3.2-preview")]
[assembly: AssemblyFileVersion("0.3.2.0")]
partial class Setup {
    const string Plugin=@"BepInEx\plugins\FrameWeave";
    const string Native=@"VaM_Data\Plugins\WeaveDX.dll";
    const string Config=@"BepInEx\config\local.vam.frameweave.cfg";
    const string Amd=@"FrameWeaveRuntime\AMD";
    const string Old=@"BepInEx\plugins\VamDlssNr";
    const string Store=@"PluginBackups\FrameWeave\Installer220";
    static readonly string[] Paths={Plugin,Native,Config,"OptiScaler","OptiScaler.ini","winmm.dll","version.dll","dlssg_sm86","dlssg_sm86.ini","nvngx_dlss.dll","nvngx_dlssg.dll",Old,Amd,"dxgi.dll","d3d11.dll"};
    static readonly string Home=AppDomain.CurrentDomain.BaseDirectory;
    static readonly string Cache=Path.Combine(Home,"Cache");
    static readonly string[] Packages={
        "wilsjo2/OptiScaler-DLSSNR-PreSR-Multipass/releases/download/v0.10.3.3/OptiScaler-NR-v0.10.3.3.zip|1127787937|20074ab0efe88ba5b4de1e87d2b70d032385a64ac60183a4dc9d2c1fe74dda99",
        "NVIDIA-RTX/Streamline/releases/download/v2.14.16/streamline-sdk-v2.14.16.zip|276016170|32041e51db0cab709a271b72a352281b690c2abbd669a827809401a5dd23956b",
        "sdli1995/dlssg_for_sm86/releases/download/0.4.3-bugfix2/dlssg-release-0.4.3-bugfix2-x64.zip|145644848|032735c063d372d52961ca4583d449fa2f800be74d5d6373da3ee9b574bc0860",
        "Wehaveall/AMDLSS5/releases/download/v2.5.0/AMDLSS5-2.5.0.zip|201635240|99bf22363dad2f7470967841b50bee4604c9b27b5b0481200545380097ebcf64"
    };
    static string Join(string dir,string rel){
        var full=Path.GetFullPath(Path.Combine(dir,rel));
        if(!full.StartsWith(dir.TrimEnd('\\')+"\\",StringComparison.OrdinalIgnoreCase))throw new IOException(rel);
        return full;
    }
    static bool Exists(string file){return File.Exists(file)||Directory.Exists(file);}
    static void CheckLinks(string path){
        for(string p=path;p!=null;p=Path.GetDirectoryName(p))
            if(Exists(p)&&(File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0)
                throw new IOException("请先检查链接目录或文件 "+p);
    }
    static string Hash(string file){
        string result=null;
        RetryIo("读取文件",file,delegate{
            using(var f=File.OpenRead(file))using(var sha=SHA256.Create())
                result=BitConverter.ToString(sha.ComputeHash(f)).Replace("-","").ToLowerInvariant();
        });
        return result;
    }
    static void CheckGame(string root){
        foreach(var p in Process.GetProcessesByName("VaM"))using(p){
            try{
                if(!p.HasExited && string.Equals(p.MainModule.FileName,Join(root,"VaM.exe"),StringComparison.OrdinalIgnoreCase))
                    throw new IOException("请保存场景并完全退出所选 VaM 后重试。");
            }catch(System.ComponentModel.Win32Exception e){
                if(!p.HasExited)throw new IOException("无法确认 VaM 进程路径 (PID "+p.Id+")，请保存场景并退出 VaM 后重试。"+e.Message,e);
            }catch(InvalidOperationException){if(!p.HasExited)throw;}
        }
    }
    static string mirror;
    static void ConfigureNetwork(string address){
        if(String.IsNullOrWhiteSpace(address))return;
        Uri uri;
        if(!Uri.TryCreate(address.Trim(),UriKind.Absolute,out uri)||uri.UserInfo!=""||uri.Query!=""||uri.Fragment!=""||
           (uri.Scheme!="https"&&uri.Scheme!="http"))
            throw new IOException("请填 HTTPS 镜像前缀或 HTTP 代理地址。");
        if(uri.Scheme=="http"){
            if(uri.AbsolutePath!="/")throw new IOException("HTTP 代理只支持主机和端口。");
            WebRequest.DefaultWebProxy=new WebProxy(uri,false);
            Console.WriteLine("本次使用指定 HTTP 代理连接 GitHub。");
        }else{
            mirror=uri.AbsoluteUri.TrimEnd('/')+"/";
            Console.WriteLine("文件优先从 "+uri.Host+" 获取，失败后尝试 GitHub。");
        }
    }
    static void Download(string url,string dest,long length,string digest){
        if(offline)throw new IOException("离线模式禁止联网。");
        CheckLinks(dest);
        if(File.Exists(dest)&&new FileInfo(dest).Length==length&&Hash(dest)==digest)return;
        if(mirror!=null){
            string part=dest+".mirror";
            CheckLinks(part);
            try{
                DownloadFile(mirror+url,part,length,true);
                if(Hash(part)!=digest){
                    File.Move(part,part+".invalid-"+Guid.NewGuid().ToString("N"));
                    throw new IOException("镜像文件 SHA-256 不符，已隔离");
                }
                if(File.Exists(dest))File.Replace(part,dest,null);
                else File.Move(part,dest);
                Console.WriteLine("镜像文件 SHA-256 校验通过。");
                return;
            }catch(Exception e){
                if(!(e is IOException)&&!(e is WebException))throw;
                Console.WriteLine("镜像下载失败，尝试 GitHub 原始链接。"+e.Message);
            }
        }
        DownloadFile(url,dest,length,false);
        if(Hash(dest)!=digest){
            File.Move(dest,dest+".invalid-"+Guid.NewGuid().ToString("N"));
            throw new IOException("文件 SHA-256 不符，已隔离，原安装未更改。");
        }
    }
    static void DownloadFile(string url,string dest,long length,bool fromMirror){
        long done=File.Exists(dest)?new FileInfo(dest).Length:0;
        if(done>length)throw new IOException("请移走错误的临时文件 "+dest);
        ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
        int failures=0;
        var timer=Stopwatch.StartNew();
        long start=done;
        if(done>0)Console.WriteLine("继续下载，已完成 {0:N1} MB",done/1048576.0);
        while(done<length){
            long end=Math.Min(length-1,done+8388607);
            Console.Write("\r下载中 {0,3}%  ",done*100/length);
            try {
                var req=(HttpWebRequest)WebRequest.Create(url);
                req.UserAgent="FrameWeave/0.3.2-preview";req.Timeout=15000;req.ReadWriteTimeout=30000;
                req.AddRange(done,end);
                using(var res=(HttpWebResponse)req.GetResponse()){
                    if(res.ResponseUri.Scheme!="https")throw new IOException("需要 HTTPS");
                    if(res.StatusCode==HttpStatusCode.OK && done==0 && res.ContentLength==length)end=length-1;
                    else if(res.StatusCode!=HttpStatusCode.PartialContent||res.Headers["Content-Range"]!="bytes "+done+"-"+end+"/"+length)
                        throw new IOException("下载范围异常，请按教程手动下载 ZIP。");
                    using(var src=res.GetResponseStream())using(var dst=new FileStream(dest,FileMode.Append,FileAccess.Write,FileShare.None)){
                        if(dst.Length!=done)throw new IOException("下载文件已变化");
                        var buf=new byte[131072];
                        while(done<=end){
                            int n=src.Read(buf,0,(int)Math.Min(buf.Length,end+1-done));
                            if(n==0)throw new EndOfStreamException();
                            dst.Write(buf,0,n);done+=n;
                            if(timer.ElapsedMilliseconds>=750){
                                Console.Write("\r下载中 {0,3}%   {1:N1} / {2:N1} MB   {3:N0} KB/s    ",
                                    done*100/length,done/1048576.0,length/1048576.0,
                                    (done-start)/1024.0/timer.Elapsed.TotalSeconds);
                                start=done;timer.Restart();
                            }
                        }
                    }
                }
                failures=0;
            }catch(WebException ex){
                if(fromMirror||++failures>=2||ex.Status==WebExceptionStatus.ProtocolError)
                    throw new IOException("文件下载失败，原安装未更改。可使用完整的本地安装包，选择 6 离线安装或升级。"+ex.Message,ex);
                System.Threading.Thread.Sleep(1000);
            }
        }
        Console.WriteLine("\r下载完成       ");
    }
    static string Fetch(int index){
        var meta=Packages[index].Split('|');
        string f=Join(Cache,Path.GetFileName(meta[0])),tmp=f+".part";
        CheckLinks(f);CheckLinks(tmp);Directory.CreateDirectory(Cache);
        Console.WriteLine("校验 "+Path.GetFileName(f));
        bool need=!File.Exists(f);
        if(need){
            if(offline)throw new IOException("缺少离线文件 "+f);
            try{Download("https://github.com/"+meta[0],tmp,long.Parse(meta[1]),meta[2]);}
            catch(IOException ex){throw new IOException(ex.Message+"\n请将原版压缩包放入 "+f,ex);}
        }
        if(Hash(need?tmp:f)!=meta[2])throw new IOException("SHA-256 不符，请移走并重新下载 "+(need?tmp:f));
        if(need)File.Move(tmp,f);
        return f;
    }
    static void Write(string dir,string name,Stream src){
        using(src){
            string file=Join(dir,name);Directory.CreateDirectory(Path.GetDirectoryName(file));
            using(var dst=new FileStream(file,FileMode.CreateNew))src.CopyTo(dst);
        }
    }
    static void Extract(string archive,int id,string stage){
        using(var z=ZipFile.OpenRead(archive)){
            foreach(var e in z.Entries){
                var s=e.FullName.Replace('\\','/');
                if(s.EndsWith("/"))continue;
                if(id==0){
                    if(s.StartsWith("OptiScaler/"))Write(stage,s,e.Open());
                }
                if(id==1 && new[]{"sl.common","sl.dlss_g","sl.interposer","sl.reflex","sl.pcl","nvngx_dlssg"}.Any(n=>s=="bin/x64/"+n+".dll"))
                    Write(stage,"OptiScaler/streamline/"+e.Name,e.Open());
                if(id==2){
                    if(s=="version.dll"||s.StartsWith("dlssg_sm86/"))Write(stage,s,e.Open());
                    if(s=="dlssg_sm86/sr/nvngx_dlss.dll"||s=="dlssg_sm86/runtime/nvngx_dlssg.dll")Write(stage,e.Name,e.Open());
                    if(s=="dlssg_sm86.ini")using(var reader=new StreamReader(e.Open())){
                        string ini=reader.ReadToEnd().Replace("Preset=A","Preset=C");
                        if(!ini.Contains("Preset=C"))throw new IOException(s);
                        File.WriteAllText(Join(stage,s),ini,new UTF8Encoding(false));
                    }
                }
                if(id==3){
                    const string prefix="AMDLSS5-2.5.0/payload/";
                    if(s==prefix+"ini/_universal.ini")Write(stage,Amd+"/universal.ini",e.Open());
                    if(s.StartsWith(prefix+"mod/")){
                        string rel=s.Substring(prefix.Length+4);
                        if(rel.StartsWith("motor-0083/")||rel.StartsWith("pesos/")||
                           new[]{"nr_host.dll","nr_native_adapter.dll","nr_vk_backend.dll","nr_scrfd.bin"}.Contains(rel))
                            Write(stage,Amd+"/"+rel,e.Open());
                    }
                }
            }
        }
    }
    static bool offline;
    static void CheckCache(bool amd){
        var missing=Packages.Take(amd?4:3).Select(p=>Path.GetFileName(p.Split('|')[0]))
            .Where(name=>!File.Exists(Join(Cache,name))).ToArray();
        if(missing.Length!=0)
            throw new IOException("首次离线安装缺少运行库。请将以下原版 ZIP 放入 "+Cache+" 后重试，无需解压。\n"+String.Join("\n",missing));
    }
    static void Stage(string stage,bool amd,bool fsr,Release release){
        var archives=Enumerable.Range(0,amd?4:3).Select(Fetch).ToArray();
        for(int i=0;i<archives.Length;i++){
            Console.WriteLine("正在解压 "+Path.GetFileName(archives[i]));
            Extract(archives[i],i,stage);
        }
        var asm=Assembly.GetExecutingAssembly();
        StageUpdate(release,stage);
        StageXe(stage);
        using(var r=new StreamReader(asm.GetManifestResourceStream("OptiScaler.ini"))){
            string ini=r.ReadToEnd();
            if(fsr)ini=ini.Replace("Upscaler=dlss","Upscaler=fsr31").Replace("Generator=DLSS","Generator=FSR");
            File.WriteAllText(Join(stage,"OptiScaler.ini"),ini,new UTF8Encoding(false));
        }
        if(fsr){
            var sm=Join(stage,"dlssg_sm86.ini");
            File.WriteAllText(sm,File.ReadAllText(sm).Replace("Enabled=1","Enabled=0"),new UTF8Encoding(false));
        }
        Write(stage,Config,new MemoryStream(Encoding.ASCII.GetBytes("[Render]\r\nEnabled = false\r\nQuality = 0\r\nJitter = true\r\nAutoExposure = true\r\n\r\n[RCAS]\r\nEnabled = false\r\n")));
        foreach(var k in Paths)if(k!=Old && !Proxies.Contains(k) && (k!=Amd||amd) && !Exists(Join(stage,k)))throw new IOException("缺少 "+k);
        foreach(var k in new[]{"OptiScaler/amd_fidelityfx_loader_dx12.dll","OptiScaler/amd_fidelityfx_upscaler_dx12.dll","OptiScaler/streamline/sl.interposer.dll","OptiScaler/streamline/sl.dlss_g.dll","OptiScaler/D3D12_OptiScaler/D3D12Core.dll","dlssg_sm86/backend/sm86_backend.dll"})
            if(!File.Exists(Join(stage,k)))throw new IOException(k);
    }
    static void Move(string a,string b){
        RetryIo("移动至 "+b,a,delegate{
            CheckLinks(a);CheckLinks(b);
            Directory.CreateDirectory(Path.GetDirectoryName(b));
            if(Directory.Exists(a))Directory.Move(a,b);else File.Move(a,b);
        },true);
    }
    static void Transfer(string from,string to,string k,Transaction rollback){
        string a=Join(from,k),b=Join(to,k);
        CheckLinks(a);CheckLinks(b);
        if(!Exists(a))return;
        rollback.Rename(a,b);
    }
    static void CheckProxies(string root,RsPlan rs){
        foreach(var rel in new[]{"dxgi.dll","version.dll","winmm.dll"})CheckLinks(Join(root,rel));
        if(Directory.Exists(Join(root,"dxgi.dll")))throw new IOException("dxgi.dll 是目录，请先检查。");
            foreach(var name in new[]{"d3d11.dll","d3d12.dll"})
                if(Exists(Join(root,name))&&name!=rs.Proxy)throw new IOException("请先检查其他图形代理 "+name);
            foreach(var name in new[]{"version.dll","winmm.dll"}){
                var path=Join(root,name);
                if(!File.Exists(path))continue;
                var h=Hash(path);
                if(name=="version.dll"?h!="898190fe1521027cd6b3a2a881a2558a993be7dbf9c94ec90c6128e36f634a56":
                    h!="1996027464559ea06b2428a4b4608f6ed1ea8f1d81a2e13dcdebe3c55c8b1239"&&h!="e2300905b2b7e6e14c8c4b02c0c555c4582fafc92a2e36e117ce027b7e259d59"&&
                    h!="5b3f789ea59cf909aaa403819c8407f8334b0ec5056ddef645c224ac7e4cfb10"&&h!="538d82a468413336e636dfb7a9990eea5936e32a2204309788e935f0483e34d0"&&
                    h!="a02048e90ae462b2415800a08d108ee398b9461ceebd5b10f70f4b7451bd0536"&&
                    h!="3c908774056ba62dc5b3e537c6c215299794ff4f48b70e27ced35c8972250374"&&h!=BackendHash()&&!RecordedBackend(root,h))
                    throw new IOException("未知代理文件，请先手动确认并备份 "+path);
            }
    }
    static void Run(string root,bool remove,bool amd,bool fsr,Release release,RsPlan rs){
        CheckGame(root);
        if(!File.Exists(Join(root,"VaM.exe"))||!Directory.Exists(Join(root,"VaM_Data")))throw new IOException("请选择包含 VaM.exe 的游戏目录。");
        var store=Join(root,Store);CheckLinks(store);
        string active=Join(store,"active.txt");
        CheckLinks(active);
        foreach(string k in Paths)CheckLinks(Join(root,k));
        if(remove&&!File.Exists(active)&&File.Exists(Join(store,"ManualReShade/before.txt"))){
            RestoreManualRs(root,Join(store,"ManualReShade"));return;
        }
        if(remove!=File.Exists(active))throw new IOException(remove?"未找到本安装器的安装记录。":"已经安装过，请选 5 直接升级，切换方案请先卸载恢复。");
        if(!remove){
            if(!File.Exists(Join(root,@"BepInEx\core\BepInEx.dll")))throw new IOException("请先安装 BepInEx 5 x64。");
            if(Directory.Exists(Join(root,@"VaM_Data\Plugins\x86_64")))throw new IOException("检测到其他 Unity 原生插件目录 x86_64，请先检查兼容性。");
            CheckProxies(root,rs);
        }
        string token=remove?File.ReadAllText(active):Guid.NewGuid().ToString("N")+(amd?"-AMD":"-STD");
        if(!System.Text.RegularExpressions.Regex.IsMatch(token,@"\A[0-9a-f]{32}-(AMD|STD)\z"))throw new IOException("记录异常");
        var run=Join(store,token);CheckLinks(run);
        var before=Join(run,"before");var stage=Join(root,".fw-"+token.Substring(0,12));
        var keys=Paths.Where(k=>k!=Amd||token.EndsWith("-AMD")).ToArray();
        var legacy=remove?null:new LegacyPlan(root,true);
        var extra=remove?LegacyPlan.Removable(root):legacy.Keys.ToArray();
        string index=Join(run,"before.txt");
        string[] originals;
        if(remove){
            CheckLinks(index);
            originals=File.ReadAllLines(index);
            if(originals.Any(k=>Proxies.Contains(k))&&Proxies.Any(k=>Exists(Join(root,k))))
                throw new IOException("发现后来添加的图形代理，请先备份并移出后再恢复。");
            foreach(var k in originals)if(!keys.Contains(k)||!Exists(Join(before,k)))throw new IOException("备份不完整 "+k);
            if(Exists(Join(root,Old)))throw new IOException("请先移走后来安装的 VamDlssNr。");
        }else{
            if(offline)CheckCache(amd);
            // Pinned runtime payloads occupy about 2.45 GiB plus optional AMD assets.
            Preflight(root,keys.Concat(extra),legacy.Bytes+((amd?2990L:2640L)<<20)+(release==null?0:4*release.Package().size)+rs.CopySize,
                MissingBytes(amd)+(release==null?0:release.Package().size));
            if(Exists(stage))throw new IOException("临时目录已存在 "+stage);
            Directory.CreateDirectory(stage);
            try{Stage(stage,amd,fsr,release);legacy.StageFiles(stage);rs.Prepare(root,stage,false);}
            catch{Console.WriteLine("未替换游戏文件。临时文件位于 "+stage);throw;}
            originals=keys.Where(k=>Exists(Join(root,k))).ToArray();
            Directory.CreateDirectory(run);
            File.WriteAllLines(index,originals);
        }
        if(remove)Preflight(root,keys.Concat(extra),1048576,0);
        CheckGame(root);
        var undo=new Transaction(root);
        Console.WriteLine("备份目录 "+run);
        try{
            if(remove){
                RemoveRsCopy(root,run,Join(run,"removed"),undo);
                foreach(var k in extra)Transfer(root,Join(run,"removed"),k,undo);
                foreach(var k in keys)if(k!=Old&&(!Proxies.Contains(k)||originals.Contains(k)))Transfer(root,Join(run,"removed"),k,undo);
                foreach(var k in originals)Transfer(before,root,k,undo);
                undo.Rename(active,Join(run,"restored.txt"));
                undo.Commit();
            }else{
                rs.Verify();
                foreach(var k in originals)Transfer(root,before,k,undo);
                rs.PlaceCopy(stage,root,run,undo);
                foreach(var k in keys)if(k!=Old&&!Proxies.Contains(k))Transfer(stage,root,k,undo);
                foreach(var k in extra)Transfer(stage,root,k,undo);
                string tmp=Join(run,"pending.txt");
                File.WriteAllText(tmp,token);
                undo.Rename(tmp,active);
                undo.Commit();
                try {
                    foreach(var d in Directory.GetDirectories(stage,"*",SearchOption.AllDirectories).OrderByDescending(p=>p.Length))Directory.Delete(d);
                    Directory.Delete(stage);
                }catch(IOException){}catch(UnauthorizedAccessException){}
            }
        }catch{
            undo.OnFailure();
            throw;
        }
        if(!remove)legacy.Done();
        Console.WriteLine(remove?"卸载完成，原有文件已恢复。":"安装完成。请用桌面模式启动游戏，默认按 F10 打开面板。若 F10 冲突，默认设置下可按 Ctrl + Shift + F8 改键。");
    }
    static string BackendHash(){
        using(var s=Assembly.GetExecutingAssembly().GetManifestResourceStream("FrameWeaveBackend.dll"))
        using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(s)).Replace("-","").ToLowerInvariant();
    }
    [STAThread] static int Main(string[] args){
        bool ui=interactive=args.Length==0;
        System.Threading.Mutex guard=null;
        try{
            Console.OutputEncoding=new UTF8Encoding(false);
            Console.WriteLine("FrameWeave  v0.3.2 预览版   |   VaM 1.22   Windows x64");
            if(LegacyPlan.Embedded)Console.WriteLine("本地内置版  ·  安装和升级自动补齐 VamDlssNr 1.0.3。仅供本人使用，请勿上传。");
            if(args.Length>=2&&args[0]=="--network"){
                ConfigureNetwork(args[1]);
                args=args.Skip(2).ToArray();
            }
            string choice=null;
            if(args.Length>=2&&args[0]=="--reshade"){
                choice=args[1];args=args.Skip(2).ToArray();
                if(!new[]{"keep","disable","cancel"}.Contains(choice))throw new IOException("使用 --reshade keep|disable|cancel");
            }
            if(args.Length==1&&args[0]=="check"){
                var found=CheckOnline();
                Console.WriteLine("本地 "+LocalTag+"   GitHub "+found.tag_name+(Rank(found.tag_name)>Rank(LocalTag)?"   有可用更新":"   本地已是最新"));
                return 0;
            }
            if(choice=="cancel"){Console.WriteLine("已取消，未改动游戏文件。");return 0;}
            Release release=null;
            string root,mode;
            string localSource=null;
            if(ui){
                Console.WriteLine("\n1  安装 NVIDIA 版（DLSS 起步）\n2  安装通用版（FSR 起步）\n3  安装通用版和 AMD 实验组件\n4  卸载并恢复安装前的文件\n5  检查 GitHub 更新并一键安装或升级（保留设置）\n6  离线安装或升级（只用本地文件）\n7  本次使用下载镜像或 HTTP 代理\n8  仅检测 ReShade（不安装）\n9  独立 GPU 自检（DX11、DLSS、NR）\n10 "+(LegacyPlan.Embedded?"补齐内置旧版 NR 组件":"从本地导入 VamDlssNr 1.0.3（7z 原包或已解压文件）")+"\n0  退出");
                var n=Console.ReadLine();
                if(n=="7"){
                    Console.WriteLine("回车使用第三方 gh-proxy.com 下载公开文件，或输入 HTTPS 镜像前缀 / HTTP 代理地址。只对本次运行有效。");
                    var input=Console.ReadLine();
                    if(input==null)return 0;
                    ConfigureNetwork(input.Trim()==""?"https://gh-proxy.com/":input);
                    Console.WriteLine("请输入安装选项 1、2、3、5 或 6，输入 0 退出。");
                    n=Console.ReadLine();
                }
                if(!new[]{"1","2","3","4","5","6","8","9","10"}.Contains(n))return 0;
                mode=new[]{"","nvidia","general","amd","restore","update","offline","","scan","gpu","import-nr"}[int.Parse(n)];
                using(var dialog=new OpenFileDialog{Title="请选择游戏根目录下的 VaM.exe",Filter="VaM|VaM.exe"}){
                    if(dialog.ShowDialog()!=DialogResult.OK)return 0;
                    root=Path.GetDirectoryName(dialog.FileName);
                }
            }else{
                if(args.Length==3&&args[0]=="import-nr"){
                    localSource=Path.GetFullPath(args[2]);args=args.Take(2).ToArray();
                }
                if(args.Length!=2||!new[]{"nvidia","general","amd","restore","upgrade","update","offline","scan","gpu","recover","import-nr"}.Contains(args[0]))
                    throw new Exception("Setup.exe import-nr <VaM folder> <archive or folder>\nSetup.exe [--reshade keep|disable|cancel] check | gpu|scan|recover|nvidia|general|amd|restore|upgrade|update|offline <VaM folder>");
                mode=args[0];root=Path.GetFullPath(args[1]);
            }
            Console.WriteLine(root);
            if(mode=="gpu")return GpuCheck(root);
            if(mode=="scan"){
                if(!File.Exists(Join(root,"VaM.exe")))throw new IOException("请选择 VaM.exe 所在目录。");
                Console.WriteLine("只读检测，不修改任何文件。");
                RsPlan.Detect(root,File.Exists(Join(root,RsIni)),false,"scan");
                return 0;
            }
            if(!File.Exists(Join(root,"VaM.exe"))||!Directory.Exists(Join(root,"VaM_Data")))throw new IOException("请选择 VaM 目录。");
            bool acquired;
            string key=Path.GetFullPath(root).TrimEnd('\\').ToUpperInvariant();
            using(var sha=SHA256.Create())key=BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(key)));
            guard=new System.Threading.Mutex(true,"FrameWeaveSetup-"+key,out acquired);
            if(!acquired)throw new IOException("已有安装器正在处理该游戏目录。");
            if(RecoverIfNeeded(root,mode=="recover"))return 0;
            if(mode=="import-nr"){LegacyPlan.Import(root,localSource);return 0;}
            offline=mode=="offline";
            if(mode=="update"||offline){
                if(!offline)try{
                    var found=CheckOnline();
                    Console.WriteLine("GitHub "+found.tag_name+"   本地安装包 "+LocalTag);
                    if(Rank(found.tag_name)>Rank(LocalTag))release=found;
                }catch(Exception e){
                    offline=mirror==null;
                    Console.WriteLine((offline?"无法确认 GitHub 最新版本，已转为离线模式，仅使用本地安装包。":
                        "无法确认 GitHub 最新版本，使用本地插件。仅从镜像获取有内置校验值的依赖。")+e.Message);
                }
                if(File.Exists(Join(root,Core[0]))){
                    Console.WriteLine("当前插件 "+AssemblyName.GetAssemblyName(Join(root,Core[0])).Version);
                    mode="upgrade";
                }else{
                    mode="general";
                    try{
                        using(var search=new System.Management.ManagementObjectSearcher("SELECT Name FROM Win32_VideoController"))
                        using(var list=search.Get()){
                            foreach(System.Management.ManagementObject gpu in list)
                                if(System.Text.RegularExpressions.Regex.IsMatch(Convert.ToString(gpu["Name"]),@"\bRTX\s*\d",System.Text.RegularExpressions.RegexOptions.IgnoreCase))mode="nvidia";
                        }
                    }catch(Exception){Console.WriteLine("未能识别显卡，使用通用版。");}
                }
                Console.WriteLine("目标 "+(release==null?LocalTag:release.tag_name)+"   "+(mode=="upgrade"?"升级或修复现有插件":mode=="general"?"通用版":"NVIDIA 版"));
            }
            RsPlan rs=null;
            if(mode!="restore"){
                if(!File.Exists(Join(root,"VaM.exe"))||!Directory.Exists(Join(root,"VaM_Data")))throw new IOException("请选择 VaM 目录。");
                CheckGame(root);
                rs=RsPlan.Detect(root,mode=="upgrade",ui,choice);
                if(rs==null)return 0;
                CheckProxies(root,rs);
            }else if(!File.Exists(Join(root,Store+"/active.txt"))&&File.Exists(Join(root,Store+"/ManualReShade/before.txt")))
                Console.WriteLine("检测到手动安装。仅恢复 ReShade 原加载方式，不卸载 FrameWeave。");
            if(ui){
                if(mode!="restore")Console.WriteLine("默认安装 XeSS 增强组件（dlssg-to-xefg Build 37），不自动切换帧生成引擎。");
                if(mode!="restore")Console.WriteLine("含 Intel PresentMon 2.6.1 x64。仅在性能监控中选择实测时启动并请求管理员权限。");
                if(mode=="upgrade")Console.WriteLine("更新插件和图形后端，保留现有配置及配套运行库。");
                else if(mode!="restore")Console.WriteLine("将备份并替换图形组件和配置，停用 VamDlssNr。"+(offline?"从 Cache 读取运行库。":"运行库下载约 1.55 GB，AMD 另加 202 MB。"));
                Console.Write("确认继续请输入 Y 并回车  ");
                if(!String.Equals(Console.ReadLine(),"y",StringComparison.OrdinalIgnoreCase))return 0;
            }
            if(mode=="upgrade")Upgrade(root,release,rs);
            else Run(root,mode=="restore",mode=="amd",mode!="nvidia",release,rs);
            return 0;
        }catch(UnauthorizedAccessException e){
            Console.WriteLine("拒绝访问  0x{0:X8}  {1}。请检查文件占用、目录修改权限及安全软件的保护历史记录。",e.HResult,e.Message);
            return 1;
        }catch(Exception e){Console.WriteLine("操作失败  "+e.Message);return 1;}
        finally{if(guard!=null)guard.Dispose();if(ui){Console.Write("按回车关闭。");Console.ReadLine();}}
    }
}
