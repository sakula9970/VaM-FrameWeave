using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Collections.Generic;

partial class Setup {
    const string Repo="sakula9970/VaM-FrameWeave";
    const string LocalTag="v0.2.6-preview";
    public sealed class Asset {
        public string name {get;set;}
        public string digest {get;set;}
        public long size {get;set;}
    }
    public sealed class Release {
        public string tag_name {get;set;}
        public bool draft {get;set;}
        public Asset[] assets {get;set;}
        public Asset Package(){
            string name="FrameWeave-"+tag_name.Substring(1)+"-Win64.zip";
            return (assets??new Asset[0]).FirstOrDefault(a=>a!=null&&a.name==name&&a.size>0&&a.size<=268435456
                && Regex.IsMatch(a.digest??"",@"\Asha256:[0-9a-f]{64}\z"));
        }
    }
    static Version Rank(string tag){
        var m=Regex.Match(tag??"",@"\Av(\d{1,4}\.\d{1,4}\.\d{1,4})(-beta|-preview)?\z");
        if(!m.Success)return new Version(0,0);
        return new Version(m.Groups[1].Value+"."+(m.Groups[2].Value=="-preview"?"0":m.Groups[2].Value=="-beta"?"1":"2"));
    }
    static Release Latest(string json){
        var list=new JavaScriptSerializer().Deserialize<Release[]>(json);
        return list.Where(r=>r!=null&&!r.draft&&Rank(r.tag_name)>new Version(0,0)&&r.Package()!=null)
            .OrderByDescending(r=>Rank(r.tag_name)).FirstOrDefault();
    }
    static Release CheckOnline(){
        ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
        var req=(HttpWebRequest)WebRequest.Create("https://api.github.com/repos/"+Repo+"/releases?per_page=30");
        req.UserAgent="FrameWeave/"+LocalTag;req.Timeout=12000;req.ReadWriteTimeout=12000;req.AllowAutoRedirect=false;
        using(var res=(HttpWebResponse)req.GetResponse())
        using(var reader=new StreamReader(res.GetResponseStream())){
            if(res.StatusCode!=HttpStatusCode.OK||res.ContentLength>2097152)throw new IOException("GitHub 响应异常");
            var data=new char[2097153];
            int count=reader.ReadBlock(data,0,data.Length);
            if(count==data.Length)throw new IOException("GitHub 响应过大");
            var latest=Latest(new string(data,0,count));
            if(latest==null)throw new IOException("未找到带 SHA-256 的 Win64 安装包");
            return latest;
        }
    }
    const string Receipt=Plugin+"/FrameWeaveBackend.sha256";
    static bool RecordedBackend(string root,string hash){
        string path=Join(root,Receipt);CheckLinks(path);
        return File.Exists(path)&&new FileInfo(path).Length==64&&File.ReadAllText(path)==hash;
    }
    static readonly string[] Core={Plugin+"/FrameWeave.dll",Plugin+"/WeaveDX.native",Native,"winmm.dll"};
    static readonly string[] Resources={"FrameWeave.dll","WeaveDX.dll","WeaveDX.dll","FrameWeaveBackend.dll"};
    static void ExtractUpdate(string zip,Release release,string stage){
        var asset=release.Package();
        if(new FileInfo(zip).Length!=asset.size||"sha256:"+Hash(zip)!=asset.digest)
            throw new IOException("更新包校验失败，未替换任何文件。");
        using(var z=ZipFile.OpenRead(zip)){
            // Only accept the three fixed payloads, never extract arbitrary archive paths.
            for(int i=0;i<Core.Length;i++){
                var path=Path.GetFileNameWithoutExtension(asset.name)+"/Payload/v1/"+Resources[i];
                var item=z.Entries.SingleOrDefault(e=>e.FullName==path);
                if(item==null||item.Length<1024||item.Length>134217728)
                    throw new IOException("此发行版需要完整安装，请使用对应版本的安装器。");
                Write(stage,Core[i],item.Open());
            }
        }
        var plugin=AssemblyName.GetAssemblyName(Join(stage,Core[0]));
        if(plugin.Name!="FrameWeave"||plugin.Version.ToString(3)!=Rank(release.tag_name).ToString(3))
            throw new IOException("插件版本与发行标签不一致");
    }
    static void StageUpdate(Release release,string stage){
        if(release==null){
            for(int i=0;i<Core.Length;i++)
                Write(stage,Core[i],Assembly.GetExecutingAssembly().GetManifestResourceStream(Resources[i]));
            File.WriteAllText(Join(stage,Receipt),Hash(Join(stage,"winmm.dll")));
            return;
        }
        var asset=release.Package();
        var dir=Join(Cache,"Updates/"+asset.digest.Substring(7));
        CheckLinks(dir);Directory.CreateDirectory(dir);
        string zip=Join(dir,asset.name);
        Download("https://github.com/"+Repo+"/releases/download/"+release.tag_name+"/"+asset.name,zip,asset.size,asset.digest.Substring(7));
        ExtractUpdate(zip,release,stage);
        File.WriteAllText(Join(stage,Receipt),Hash(Join(stage,"winmm.dll")));
    }

    static void Upgrade(string root,Release release){
        if(!File.Exists(Join(root,"VaM.exe"))||!Directory.Exists(Join(root,"VaM_Data")))throw new IOException("请选择 VaM 目录");
        CheckGame(root);
        foreach(string rel in Core.Concat(new[]{"OptiScaler.ini","dlssg_sm86.ini","OptiScaler/amd_fidelityfx_upscaler_dx12.dll","OptiScaler/amd_fidelityfx_loader_dx12.dll"})){
            var path=Join(root,rel);CheckLinks(path);
            if(!File.Exists(path))throw new IOException("安装不完整，请用完整安装方案恢复 "+rel);
        }
        var installed=AssemblyName.GetAssemblyName(Join(root,Core[0]));
        if(installed.Name!="FrameWeave")throw new IOException("未知插件，已停止更新");
        var target=Rank(release==null?LocalTag:release.tag_name);
        if(installed.Version.Major==0&&installed.Version>target)
            throw new IOException("已安装更高版本，取消降级。");
        CheckProxies(root);
        var record=Join(root,Store+"/active.txt");CheckLinks(record);
        string run=null;
        if(File.Exists(record)){
            var token=File.ReadAllText(record);
            if(!Regex.IsMatch(token,@"\A[0-9a-f]{32}-(AMD|STD)\z"))throw new IOException("安装记录异常");
            run=Join(root,Store+"/"+token);CheckLinks(run);
            CheckLinks(Join(run,"before.txt"));
            if(!File.Exists(Join(run,"before.txt")))throw new IOException("缺少原始安装清单");
        }
        if(release==null&&!File.Exists(Join(root,"dxgi.dll"))&&Core.Select((rel,i)=>{
            using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream(Resources[i]))
            using(var sha=System.Security.Cryptography.SHA256.Create())
                return Hash(Join(root,rel))==BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","").ToLowerInvariant();
        }).All(match=>match)){
            Console.WriteLine("当前版本已安装，文件一致，无需更新。");return;
        }
        var backup=Join(root,"PluginBackups/FrameWeave/Updates/"+Guid.NewGuid().ToString("N"));
        CheckLinks(backup);
        var stage=Join(backup,"new");
        StageUpdate(release,stage);
        var undo=new Stack<Action>();
        CheckGame(root);
        try{
            foreach(var rel in Core.Concat(new[]{Receipt})){
                Transfer(root,backup,rel,undo);
                Transfer(stage,root,rel,undo);
            }
            if(File.Exists(Join(root,"dxgi.dll"))){
                string index=run==null?null:Join(run,"before.txt");
                if(index!=null&&!File.ReadAllLines(index).Contains("dxgi.dll")){
                    string before=Join(run,"before");CheckLinks(Join(before,"dxgi.dll"));
                    Transfer(root,before,"dxgi.dll",undo);
                    string manifest=Join(backup,"manifest.txt");
                    File.WriteAllLines(manifest,File.ReadAllLines(index).Concat(new[]{"dxgi.dll"}));
                    File.Replace(manifest,index,null);
                    Console.WriteLine("已备份 dxgi.dll 至 "+before);
                }else Transfer(root,backup,"dxgi.dll",undo);
            }
        }catch{
            while(undo.Count>0)try{undo.Pop()();}catch(Exception e){Console.WriteLine("需手动恢复 "+e.Message);}
            throw;
        }
        Console.WriteLine("更新完成，保留原有配置和运行库。备份位于 "+backup);
    }
}
