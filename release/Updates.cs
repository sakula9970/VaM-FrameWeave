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
    const string LocalTag="v0.3.3-preview";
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
    const string XeFolder=@"OptiScaler\custom\dlssg-to-xefg";
    const string XeBinary=@"dlssg\dlssg_to_xefg_intel_is_better.dll";
    static void VerifyXe(string folder){
        var lib=Join(folder,XeBinary);
        var license=Join(folder,"LICENSE");
        CheckLinks(lib);CheckLinks(license);
        if(!File.Exists(lib)||!File.Exists(license)||
           Directory.GetFiles(Path.GetDirectoryName(lib),"*.dll").Length!=1||
           Hash(lib)!="b33753405d17fe92963ad09e829c07e47d9420da353def267921c20160f20064"||
           Hash(license)!="230184f60bae2feaf244f10a8bac053c8ff33a183bcc365b4d8b876d2b7f4809")
            throw new IOException("XeSS 增强组件版本不同或文件不完整。请备份并移出该目录再升级。"+folder);
    }
    static void StageXe(string stage){
        string dir=Join(stage,XeFolder);
        using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("dlssg-to-xefg-37.zip"))
        using(var zip=new ZipArchive(stream,ZipArchiveMode.Read)){
            foreach(var name in new[]{"LICENSE",XeBinary}){
                var entry=zip.GetEntry(("custom/dlssg-to-xefg/"+name).Replace('\\','/'));
                if(entry==null)throw new IOException("XeSS 增强包缺少 "+name);
                Write(dir,name,entry.Open());
            }
        }
        VerifyXe(dir);
        Console.WriteLine("已校验内置 XeSS 增强组件 dlssg-to-xefg Build 37。");
    }
    static bool RecordedBackend(string root,string hash){
        string path=Join(root,Receipt);CheckLinks(path);
        return File.Exists(path)&&new FileInfo(path).Length==64&&File.ReadAllText(path)==hash;
    }
    const string Monitor=Plugin+"/PresentMon.exe",MonitorLicense=Plugin+"/PresentMon-LICENSE.txt";
    const string MonitorHash="809c339627136cb618b1c702a330045614d90bed42a9a4c74f0d817d8142845a";
    // Upgrades from builds predating the monitor must work without either file.
    static readonly string[] RequiredCore={Plugin+"/FrameWeave.dll",Plugin+"/WeaveDX.native",Native,"winmm.dll"};
    static readonly string[] Core=RequiredCore.Concat(new[]{Monitor,MonitorLicense}).ToArray();
    static readonly string[] Resources={"FrameWeave.dll","WeaveDX.dll","WeaveDX.dll","FrameWeaveBackend.dll","PresentMon.exe","PresentMon-LICENSE.txt"};
    static void CheckMonitor(string stage){
        if(Hash(Join(stage,Monitor))!=MonitorHash)
            throw new IOException("PresentMon 校验失败。请使用与插件配套的最新完整安装器。");
    }
    static void ExtractUpdate(string zip,Release release,string stage){
        var asset=release.Package();
        if(new FileInfo(zip).Length!=asset.size||"sha256:"+Hash(zip)!=asset.digest)
            throw new IOException("更新包校验失败，未替换任何文件。");
        using(var z=ZipFile.OpenRead(zip)){
            // Only accept fixed payloads, never extract arbitrary archive paths.
            for(int i=0;i<Core.Length;i++){
                var path=Path.GetFileNameWithoutExtension(asset.name)+"/Payload/v1/"+Resources[i];
                var item=z.Entries.SingleOrDefault(e=>e.FullName==path);
                if(item==null||item.Length<(Core[i]==MonitorLicense?256:1024)||item.Length>134217728)
                    throw new IOException("此发行版需要完整安装，请使用对应版本的安装器。");
                Write(stage,Core[i],item.Open());
            }
        }
        CheckMonitor(stage);
        var plugin=AssemblyName.GetAssemblyName(Join(stage,Core[0]));
        if(plugin.Name!="FrameWeave"||plugin.Version.ToString(3)!=Rank(release.tag_name).ToString(3))
            throw new IOException("插件版本与发行标签不一致");
    }
    static void StageUpdate(Release release,string stage){
        if(release==null){
            for(int i=0;i<Core.Length;i++)
                Write(stage,Core[i],Assembly.GetExecutingAssembly().GetManifestResourceStream(Resources[i]));
            CheckMonitor(stage);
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

    static void Upgrade(string root,Release release,RsPlan rs){
        if(!File.Exists(Join(root,"VaM.exe"))||!Directory.Exists(Join(root,"VaM_Data")))throw new IOException("请选择 VaM 目录");
        CheckGame(root);
        foreach(string rel in new[]{Monitor,MonitorLicense}){
            string file=Join(root,rel);CheckLinks(file);
            if(Directory.Exists(file))throw new IOException("同名目录占用文件位置，请先检查 "+rel);
        }
        foreach(string rel in RequiredCore.Concat(new[]{"OptiScaler.ini","dlssg_sm86.ini","OptiScaler/amd_fidelityfx_upscaler_dx12.dll","OptiScaler/amd_fidelityfx_loader_dx12.dll"})){
            var path=Join(root,rel);CheckLinks(path);
            if(!File.Exists(path))throw new IOException("安装不完整，请用完整安装方案恢复 "+rel);
        }
        var installed=AssemblyName.GetAssemblyName(Join(root,Core[0]));
        if(installed.Name!="FrameWeave")throw new IOException("未知插件，已停止更新");
        var target=Rank(release==null?LocalTag:release.tag_name);
        if(installed.Version.Major==0&&installed.Version>target)
            throw new IOException("已安装更高版本，取消降级。");
        CheckProxies(root,rs);
        var legacy=new LegacyPlan(root,false);
        string xe=Join(root,XeFolder);CheckLinks(xe);
        bool installXe=!Exists(xe);
        if(!installXe)VerifyXe(xe);
        if(!installXe&&release==null&&!rs.Changes&&Core.Select((rel,i)=>{
            if(!File.Exists(Join(root,rel)))return false;
            using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream(Resources[i]))
            using(var sha=System.Security.Cryptography.SHA256.Create())
                return Hash(Join(root,rel))==BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","").ToLowerInvariant();
        }).All(match=>match)){
            if(legacy.Needed)LegacyPlan.Import(root,null);
            else Console.WriteLine("当前版本已安装，文件一致，无需更新。");
            return;
        }
        var backup=Join(root,"PluginBackups/FrameWeave/Updates/"+Guid.NewGuid().ToString("N"));
        CheckLinks(backup);
        var stage=Join(backup,"new");
        var changes=Core.Concat(new[]{Receipt}).Concat(legacy.Changes).Concat(rs.Changes?new[]{RsIni,RsDll,"dxgi.dll","d3d11.dll"}:new string[0]);
        if(installXe)changes=changes.Concat(new[]{XeFolder});
        Preflight(root,changes,legacy.Bytes+rs.CopySize+(installXe?20L<<20:0)+(release==null?48L<<20:4*release.Package().size),release==null?0:release.Package().size);
        StageUpdate(release,stage);
        if(installXe)StageXe(stage);
        legacy.StageFiles(stage);
        rs.Prepare(root,stage,true);
        CheckGame(root);
        var undo=new Transaction(root);
        try{
            foreach(var rel in Core.Concat(new[]{Receipt})){
                Transfer(root,backup,rel,undo);
                Transfer(stage,root,rel,undo);
            }
            if(installXe)undo.Rename(Join(stage,XeFolder),xe);
            VerifyXe(xe);
            rs.Verify();
            legacy.Place(root,stage,backup,undo);
            UpgradeRs(rs,root,stage,backup,undo);
            undo.Commit();
        }catch{
            undo.OnFailure();
            throw;
        }
        legacy.Done();
        Console.WriteLine("更新完成，保留其他配置和运行库。备份位于 "+backup);
    }
}
