// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Collections.Generic;

partial class Setup {
    const string RsDll="ReShade64.dll", RsIni="OptiScaler.ini", RsCopy="ReShade-copy.sha256";
    static readonly string[] Proxies={"dxgi.dll","d3d11.dll"};
    static string InstallRun(string root){
        string path=Join(root,Store+"/active.txt");CheckLinks(path);
        if(!File.Exists(path))return null;
        string token=File.ReadAllText(path);
        if(!Regex.IsMatch(token,@"\A[0-9a-f]{32}-(AMD|STD)\z"))throw new IOException("安装记录异常");
        var run=Join(root,Store+"/"+token);
        CheckLinks(Join(run,"before.txt"));
        if(!File.Exists(Join(run,"before.txt")))throw new IOException("缺少原始安装清单");
        return run;
    }

    // Inspect version resources as data. Never load or execute a candidate during setup.
    static string IdentifyReShade(string path,string hash){
        using(var r=new BinaryReader(File.OpenRead(path))){
            if(r.BaseStream.Length<256||r.ReadUInt16()!=0x5a4d)return null;
            r.BaseStream.Position=60;
            int offset=r.ReadInt32();
            if(offset<64||offset>r.BaseStream.Length-26)return null;
            r.BaseStream.Position=offset;
            if(r.ReadUInt32()!=0x4550||r.ReadUInt16()!=0x8664)return null;
            r.BaseStream.Position=offset+22;
            if((r.ReadUInt16()&0x2000)==0||r.ReadUInt16()!=0x20b)return null;
        }
        using(var reader=new StreamReader(typeof(Setup).Assembly.GetManifestResourceStream("ReShadeVersions.txt"))){
            string line;
            while((line=reader.ReadLine())!=null)if(line.StartsWith(hash+" ",StringComparison.Ordinal)){
                var id=line.Substring(65);
                return "ReShade "+id.Split('_')[0]+(id.EndsWith("_Addon")?" 完整 Add-on 版":" 标准版")+"（已匹配官方文件）";
            }
        }
        var info=FileVersionInfo.GetVersionInfo(path);
        if(!String.Equals(info.ProductName,"ReShade",StringComparison.OrdinalIgnoreCase)||
            !String.Equals(info.OriginalFilename,RsDll,StringComparison.OrdinalIgnoreCase)||info.FileMajorPart<1)return null;
        return String.Format("ReShade {0}.{1}.{2}（仅版本信息匹配，可能是汉化或定制版，来源和扩展支持未验证）",
            info.FileMajorPart,info.FileMinorPart,info.FileBuildPart);
    }

    // Change only the key in [Plugins]. Reject ambiguous input instead of rewriting unrelated settings.
    static readonly Regex Sections=new Regex(@"(?m)^[ \t]*\[([^\]\r\n]+)\][ \t]*(?:[;#][^\r\n]*)?\r?$");
    static readonly Regex LoadKey=new Regex(@"(?im)^([ \t]*LoadReShade[ \t]*=[ \t]*)([^\r\n;#]*?)([ \t]*(?:[;#][^\r\n]*)?)\r?$");
    static string RsSetting(string text,bool? value,out bool enabled){
        enabled=false;
        string nl=text.Contains("\r\n")?"\r\n":"\n";
        var headers=Sections.Matches(text).Cast<Match>().ToArray();
        var plugins=headers.Where(m=>String.Equals(m.Groups[1].Value.Trim(),"Plugins",StringComparison.OrdinalIgnoreCase)).ToArray();
        if(plugins.Length>1)throw new IOException("OptiScaler.ini 中存在重复的 [Plugins]，请先合并。");
        if(plugins.Length==0)return value==true?text+nl+"[Plugins]"+nl+"LoadReShade=true"+nl:text;
        int start=plugins[0].Index;
        var next=headers.FirstOrDefault(m=>m.Index>start);
        int end=next==null?text.Length:next.Index;
        var matches=LoadKey.Matches(text.Substring(start,end-start));
        if(matches.Count>1)throw new IOException("OptiScaler.ini 中存在重复的 LoadReShade，请先合并。");
        if(matches.Count==0)return value==true?text.Insert(end,nl+"LoadReShade=true"+nl):text;
        var setting=matches[0].Groups[2];
        if(!Boolean.TryParse(setting.Value,out enabled)&&setting.Value!="1"&&setting.Value!="0"&&
            !String.Equals(setting.Value,"auto",StringComparison.OrdinalIgnoreCase))
            throw new IOException("无法识别 LoadReShade 的值，请检查 OptiScaler.ini。");
        // OptiScaler only accepts literal booleans. Keep trailing comments on their own line.
        string comment=matches[0].Groups[3].Value.Trim();
        if(comment.Length>0)enabled=false;
        if(!value.HasValue||value.Value==enabled)return text;
        string replacement=value.Value?"true":"false";
        if(comment.Length>0)
            return text.Remove(start+setting.Index,setting.Length+matches[0].Groups[3].Length)
                .Insert(start+setting.Index,replacement+nl+comment);
        return text.Remove(start+setting.Index,setting.Length).Insert(start+setting.Index,replacement);
    }
    static byte[] PatchIni(string path,bool? value,out bool enabled){
        byte[] data=File.ReadAllBytes(path);
        // Round-trip bytes, including a UTF-8 BOM and any legacy-encoded comments.
        if(Array.IndexOf(data,(byte)0)>=0)throw new IOException("请先将 OptiScaler.ini 保存为 UTF-8。");
        Encoding enc=Encoding.GetEncoding(28591);
        int skip=data.Take(3).SequenceEqual(new byte[]{239,187,191})?3:0;
        string text=enc.GetString(data,skip,data.Length-skip);
        return data.Take(skip).Concat(enc.GetBytes(RsSetting(text,value,out enabled))).ToArray();
    }

    sealed class RsPlan {
        public string Proxy,Source,Run;
        public bool? Enable;
        public bool MakeCopy,ChangeIni,Previous;
        public long CopySize {get{return MakeCopy?new FileInfo(Source).Length:0;}}
        public bool Changes {get{return Proxy!=null||MakeCopy||ChangeIni;}}
        readonly Dictionary<string,string> snapshot=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        string Watch(string path){
            CheckLinks(path);
            if(Directory.Exists(path))throw new IOException("需要文件，但发现目录 "+path);
            return snapshot[path]=File.Exists(path)?Hash(path):null;
        }
        public void Verify(){
            foreach(var pair in snapshot){
                CheckLinks(pair.Key);
                if(Directory.Exists(pair.Key)||(File.Exists(pair.Key)?Hash(pair.Key):null)!=pair.Value)
                    throw new IOException("检测后文件发生变化，请重新运行安装器。"+pair.Key);
            }
        }
        public static RsPlan Detect(string root,bool upgrade,bool ui,string choice){
            var p=new RsPlan();
            string active=InstallRun(root);
            string manual=Join(root,Store+"/ManualReShade");
            CheckLinks(Join(manual,"before.txt"));
            bool hasManual=File.Exists(Join(manual,"before.txt"));
            if(hasManual&&(!upgrade||active!=null))throw new IOException("请先选 4 恢复手动安装的 ReShade 记录。");
            p.Run=active??(hasManual?manual:null);
            var config=Join(root,"ReShade.ini");
            if(File.Exists(config)){
                Console.WriteLine("检测到 ReShade.ini，保留原预设和配置。");
                if((File.GetAttributes(config)&FileAttributes.ReparsePoint)==0&&new FileInfo(config).Length<1048576){
                    var preset=File.ReadLines(config).Select(line=>Regex.Match(line,@"(?i)^\s*PresetPath\s*=\s*(.+)$")).FirstOrDefault(m=>m.Success);
                    if(preset!=null){
                        string name=preset.Groups[1].Value.Split('\\','/').Last();
                        Console.WriteLine("配置指定的预设  "+new string(name.Where(c=>!Char.IsControl(c)).Take(120).ToArray()));
                    }
                }
            }
            if(File.Exists(Join(root,"ReShadePreset.ini")))Console.WriteLine("检测到 ReShadePreset.ini。");
            if(Directory.Exists(Join(root,"reshade-shaders")))Console.WriteLine("检测到 reshade-shaders，保留原着色器。");
            int count=0;
            foreach(string dir in new[]{root,Join(root,"Addons"),Join(root,"ReShade-Addons")}){
                if(!Directory.Exists(dir)||(File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0)continue;
                count+=Directory.EnumerateFiles(dir).Count(f=>Regex.IsMatch(f,@"\.addon(64)?$",RegexOptions.IgnoreCase));
            }
            if(count>0)Console.WriteLine("检测到 "+count+" 个 Add-on 文件，将保留。外部扩展需匹配的完整 Add-on 版。");
            var proxies=Proxies.Where(k=>p.Watch(Join(root,k))!=null).ToArray();
            if(proxies.Length>1)throw new IOException("同时存在 dxgi.dll 和 d3d11.dll，请先确认加载方式，避免重复加载。");
            p.Proxy=proxies.FirstOrDefault();
            string target=Join(root,RsDll),alt=Join(root,"d3d12-ReShade64.dll");
            string targetHash=p.Watch(target),altHash=p.Watch(alt);
            if(altHash!=null)throw new IOException("检测到 d3d12-ReShade64.dll，请先备份并检查 DX12 专用加载方式。");
            string original=null;
            if(p.Run!=null){
                var names=File.ReadAllLines(Join(p.Run,"before.txt")).Where(k=>Proxies.Contains(k)).ToArray();
                if(names.Length>1)throw new IOException("存在多份代理备份，请先检查安装记录。");
                if(names.Length==1){
                    original=Join(p.Run,"before/"+names[0]);
                    if(p.Watch(original)==null)throw new IOException("缺少原代理备份 "+original);
                    if(p.Proxy!=null&&p.Proxy!=names[0])throw new IOException("原代理备份与当前加载方式冲突，请先恢复原安装。");
                }
            }
            string dll=p.Proxy!=null?Join(root,p.Proxy):targetHash!=null?target:original;
            string label=dll==null?null:IdentifyReShade(dll,p.snapshot[dll]);
            if(dll==null||label==null&&dll==original){
                if(choice=="keep")throw new IOException("没有可识别的 64 位 ReShade DLL。");
                Console.WriteLine("未找到可接入的 64 位 ReShade DLL。");
                return p;
            }
            if(targetHash!=null&&p.Proxy!=null&&targetHash!=p.snapshot[dll])
                throw new IOException("已有不同的 ReShade64.dll，未覆盖。请确认要保留的版本。");
            if(label==null){
                if(p.Proxy!="dxgi.dll")throw new IOException("无法确认是 64 位 ReShade，未修改 "+Path.GetFileName(dll));
                Console.WriteLine("无法确认 dxgi.dll 来源。只能备份并停用，依赖它的效果会暂停。");
            }else{
                Console.WriteLine((dll==original?"检测到上次安装备份中的 ":"检测到 ")+Path.GetFileName(dll)+"  "+label);
                Console.WriteLine("仅保留原文件，不替换汉化或扩展。第三方 Add-on 和深度滤镜请单独验证。启用后 UI 分离自动回退。");
            }
            string ini=Join(root,RsIni);
            if(upgrade){
                if(p.Watch(ini)==null)throw new IOException("缺少 OptiScaler.ini。");
                PatchIni(ini,null,out p.Previous);
                Console.WriteLine("当前 OptiScaler 加载 ReShade 选项已"+(p.Previous?"开启。":"关闭。"));
            }
            if(choice=="scan"){
                if(label!=null)Console.WriteLine("此文件可选择通过 OptiScaler 加载。");
                return p;
            }
            if(ui){
                Console.WriteLine((label!=null?"1  保留并通过 OptiScaler 加载（仅选择你信任的 DLL）\n":"")+
                    "2  备份并停用     0  取消安装");
                string input=Console.ReadLine();
                choice=input=="1"?"keep":input=="2"?"disable":"cancel";
            }
            if(choice=="cancel"){Console.WriteLine("已取消，未改动游戏文件。");return null;}
            if(choice==null&&upgrade&&dll==target) return p; // Keep an existing explicit choice in unattended upgrades.
            if(choice==null&&dll==original)return p;
            if(choice==null)throw new IOException("请明确指定 --reshade keep 或 --reshade disable，未修改游戏文件。");
            if(choice=="keep"&&label==null)throw new IOException("未知 dxgi.dll 不允许自动接入。");
            p.Enable=choice=="keep";
            p.Source=dll;
            p.MakeCopy=p.Enable.Value&&targetHash==null;
            p.ChangeIni=upgrade&&p.Enable.Value!=p.Previous;
            if(p.Enable.Value&&upgrade&&Regex.IsMatch(File.ReadAllText(ini),@"(?im)^\s*(LoadSpecialK|CreateD3D12DeviceForLuma)\s*=\s*(true|1)\b"))
                throw new IOException("请先检查 Special K 或 Luma 的加载配置，避免重复加载。");
            Console.WriteLine(p.Enable.Value?"将通过 OptiScaler 加载原有 ReShade。":"将停用 ReShade，保留原文件和配置。");
            return p;
        }
        public void Prepare(string root,string stage,bool upgrade){
            Verify();
            if(MakeCopy){
                var copy=Join(stage,RsDll);
                File.Copy(Source,copy);
                if(Hash(copy)!=snapshot[Source])throw new IOException("ReShade 副本校验失败。");
            }
            if(!Enable.HasValue||upgrade&&!ChangeIni)return;
            var ini=Join(stage,RsIni);
            bool unused;
            File.WriteAllBytes(ini,PatchIni(upgrade?Join(root,RsIni):ini,Enable,out unused));
        }
        public void PlaceCopy(string stage,string root,string run,Transaction undo){
            if(!MakeCopy)return;
            var record=Join(run,RsCopy);CheckLinks(record);
            if(File.Exists(record)){
                if(File.ReadAllText(record)!=snapshot[Source])throw new IOException("原 ReShade 副本记录与当前文件不符。");
            }else{
                Write(stage,RsCopy,new MemoryStream(Encoding.ASCII.GetBytes(snapshot[Source])));
                Transfer(stage,run,RsCopy,undo);
            }
            Transfer(stage,root,RsDll,undo);
        }
    }

    static void RemoveRsCopy(string root,string run,string removed,Transaction undo){
        string record=Join(run,RsCopy),dll=Join(root,RsDll);
        CheckLinks(record);CheckLinks(dll);
        if(!File.Exists(record)||!File.Exists(dll))return;
        if(File.ReadAllText(record)!=Hash(dll))throw new IOException("ReShade64.dll 已被更换，请先另存并移出游戏目录再恢复。");
        Transfer(root,removed,RsDll,undo);
    }

    static void UpgradeRs(RsPlan rs,string root,string stage,string backup,Transaction undo){
        if(!rs.Changes)return;
        string run=rs.Run??Join(root,Store+"/ManualReShade");
        string index=Join(run,"before.txt"), before=Join(run,"before");
        CheckLinks(index);
        bool manual=rs.Run==null;
        if(manual&&Exists(run))throw new IOException("已有未完成的 ReShade 备份，请检查 "+run);
        var originals=manual?new string[0]:File.ReadAllLines(index);
        if(manual){
            string dir=Join(backup,"manual");
            Directory.CreateDirectory(Join(dir,"before"));
            File.WriteAllText(Join(dir,"previous.txt"),rs.Previous.ToString());
            Directory.CreateDirectory(Join(root,Store));
            undo.Rename(dir,run);
        }
        if(rs.ChangeIni){
            Transfer(root,backup,RsIni,undo);
            Transfer(stage,root,RsIni,undo);
        }
        rs.PlaceCopy(stage,root,run,undo);
        if(rs.Proxy!=null){
            bool saved=originals.Contains(rs.Proxy);
            Transfer(root,saved?backup:before,rs.Proxy,undo);
            if(!saved)originals=originals.Concat(new[]{rs.Proxy}).ToArray();
            else return;
        }
        if(manual||rs.Proxy!=null){
            File.WriteAllLines(Join(stage,"before.txt"),originals);
            if(!manual)Transfer(run,backup,"before.txt",undo);
            Transfer(stage,run,"before.txt",undo);
        }
    }

    static void RestoreManualRs(string root,string run){
        CheckGame(root);
        if(!File.Exists(Join(root,"VaM.exe"))||!Directory.Exists(Join(root,"VaM_Data")))throw new IOException("请选择 VaM 目录。");
        foreach(var name in new[]{"before.txt","previous.txt"})CheckLinks(Join(run,name));
        var originals=File.ReadAllLines(Join(run,"before.txt"));
        if(originals.Length>1||originals.Any(k=>!Proxies.Contains(k)||!File.Exists(Join(run,"before/"+k))))
            throw new IOException("手动安装的 ReShade 备份不完整。");
        if(originals.Length!=0&&Proxies.Any(k=>Exists(Join(root,k))))throw new IOException("发现后来添加的代理，请先移出后再恢复。");
        bool previous=Boolean.Parse(File.ReadAllText(Join(run,"previous.txt"))),current;
        var ini=Join(root,RsIni);CheckLinks(ini);
        byte[] settings=PatchIni(ini,previous,out current);
        var backup=Join(root,Store+"/Restored-"+Guid.NewGuid().ToString("N"));
        CheckLinks(backup);
        Preflight(root,new[]{RsIni,RsDll}.Concat(originals),settings.Length+1048576L,0);
        var undo=new Transaction(root);
        try{
            RemoveRsCopy(root,run,backup,undo);
            if(previous!=current){
                string stage=Join(backup,"new");
                Write(stage,RsIni,new MemoryStream(settings));
                Transfer(root,backup,RsIni,undo);
                Transfer(stage,root,RsIni,undo);
            }
            foreach(var k in originals)Transfer(Join(run,"before"),root,k,undo);
            undo.Rename(run,Join(backup,"record"));
            undo.Commit();
        }catch{
            undo.OnFailure();
            throw;
        }
        Console.WriteLine("已恢复原 ReShade 加载方式。手动安装的 FrameWeave 仍保留。");
    }
}
