// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Reflection;
using System.Windows.Forms;
using System.Collections.Generic;

partial class Setup {
    // Keep old managed code outside BepInEx's plugin discovery tree.
    sealed class LegacyPlan {
        internal const string Record=Plugin+@"\LegacyNR-1.0.3.txt";
        const string Folder=@"BepInEx\config\FrameWeave\LegacyNR\";
        const string Prefix="VamDlssNr-1.0.3/BepInEx/plugins/VamDlssNr/";
        const string ArchiveHash="6a12541408d7fbb06c946a12f2ae3b5a184911aac3bf3e930c8eebccd6782ff2";
        // Order on the wire for the pinned 7z. Never extract archive paths to disk.
        static readonly string[] Files={LegacyFiles.Bundle,LegacyFiles.Tracker,LegacyFiles.Model,LegacyFiles.Engine};
        static readonly string[] Hashes={LegacyFiles.BundleHash,LegacyFiles.TrackerHash,LegacyFiles.ModelHash,LegacyFiles.EngineHash};
        static readonly int[] Lengths={13033,271872,165840496,315904};
        internal static readonly string[] Targets=Files.Select(s=>Folder+s).ToArray();
        internal static readonly bool Embedded=Assembly.GetExecutingAssembly().GetManifestResourceInfo("LegacyNR.0")!=null;
        readonly List<int> missing=new List<int>();
        readonly HashSet<string> owned=new HashSet<string>(StringComparer.Ordinal);
        readonly string source;
        internal bool Needed {get{return missing.Count!=0;}}
        internal long Bytes {get{return missing.Sum(i=>(long)Lengths[i]);}}
        internal IEnumerable<string> Keys {get{return missing.Select(i=>Targets[i]);}}
        internal IEnumerable<string> Changes {get{return Needed?Keys.Concat(new[]{Record}):Keys;}}

        static bool Valid(string path,int i){
            CheckLinks(path);
            return File.Exists(path)&&new FileInfo(path).Length==Lengths[i]&&
                String.Equals(Hash(path),Hashes[i],StringComparison.OrdinalIgnoreCase);
        }
        static string[] ReadRecord(string root){
            var file=Join(root,Record);CheckLinks(file);
            if(!File.Exists(file))return new string[0];
            if(new FileInfo(file).Length>1024)throw new IOException("旧版 NR 安装记录异常");
            var rows=File.ReadAllLines(file);
            if(rows.Any(k=>!Targets.Contains(k)))throw new IOException("无法识别旧版 NR 安装记录");
            return rows;
        }
        internal static string[] Removable(string root){
            var rows=ReadRecord(root);
            return Targets.Where((key,i)=>rows.Contains(key)&&Valid(Join(root,key),i)).ToArray();
        }
        internal LegacyPlan(string root,bool fresh,string local=null){
            source=local;
            if(source==null&&!Embedded)return;
            if(!fresh)owned.UnionWith(ReadRecord(root));
            for(int i=0;i<Targets.Length;i++){
                var path=Join(root,Targets[i]);CheckLinks(path);
                if(!Exists(path)){missing.Add(i);owned.Add(Targets[i]);}
                else if(!Valid(path,i))throw new IOException("已有旧版 NR 文件不匹配，未覆盖。请先备份并移出 "+path);
            }
            if(!Needed)Console.WriteLine("已核验全部 4 个 VamDlssNr 1.0.3 组件，无需重复导入。");
        }
        void CopyPart(string stage,int i,Stream input){
            string path=Join(stage,Targets[i]);
            CheckLinks(path);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            using(var dest=new FileStream(path,FileMode.CreateNew,FileAccess.Write)){
                byte[] buffer=new byte[81920];
                int left=Lengths[i];
                while(left>0){
                    int n=input.Read(buffer,0,Math.Min(buffer.Length,left));
                    if(n==0)throw new IOException("旧版 NR 数据不完整 "+Files[i]);
                    dest.Write(buffer,0,n);left-=n;
                }
            }
            if(!Valid(path,i))throw new IOException("旧版 NR 校验不符 "+Files[i]+"，需要 1.0.3 构建 1B41E01D。");
            if(!missing.Contains(i))File.Delete(path);
        }
        void FromArchive(string stage,string path){
            string tar=Path.Combine(Environment.SystemDirectory,"tar.exe");
            if(!File.Exists(tar))throw new IOException("系统缺少 tar.exe。请先解压原包，再选择 VamDlssNrPlugin.dll。");
            using(var pin=File.OpenRead(path)){
                if(pin.Length!=142907753||Hash(path)!=ArchiveHash)
                    throw new IOException("请选择原版 VamDlssNr-1.0.3.7z，或解压后选择 VamDlssNrPlugin.dll。");
                var args="-xOf \""+path+"\" "+String.Join(" ",Files.Select(s=>Prefix+s.Replace('\\','/')));
                var start=new ProcessStartInfo(tar,args){UseShellExecute=false,CreateNoWindow=true,
                    RedirectStandardOutput=true,RedirectStandardInput=true};
                using(var p=Process.Start(start)){
                    p.StandardInput.Close();
                    try{
                        var stream=p.StandardOutput.BaseStream;
                        for(int i=0;i<Files.Length;i++)CopyPart(stage,i,stream);
                        if(stream.ReadByte()!=-1||!p.WaitForExit(10000)||p.ExitCode!=0)
                            throw new IOException("读取压缩包失败，请先解压后选择 VamDlssNrPlugin.dll。");
                    }finally{if(!p.HasExited)p.Kill();}
                }
            }
        }
        internal void StageFiles(string stage){
            if(!Needed)return;
            Console.WriteLine("正在校验 VamDlssNr 1.0.3 的引擎、模型、人物跟踪与分区资源…");
            var folder=source;
            if(folder!=null){
                CheckLinks(folder);
                if(File.Exists(folder)&&String.Equals(Path.GetFileName(folder),LegacyFiles.Tracker,StringComparison.OrdinalIgnoreCase))
                    folder=Path.GetDirectoryName(folder);
            }
            if(folder!=null&&File.Exists(folder))FromArchive(stage,folder);
            else for(int i=0;i<Files.Length;i++){
                if(folder==null){
                    if(!missing.Contains(i))continue;
                    using(var data=Assembly.GetExecutingAssembly().GetManifestResourceStream("LegacyNR."+i)){
                        if(data==null||data.Length!=Lengths[i])throw new IOException("缺少内置组件 "+Files[i]);
                        CopyPart(stage,i,data);
                    }
                }else{
                    var path=Join(folder,Files[i]);CheckLinks(path);
                    if(!File.Exists(path)||new FileInfo(path).Length!=Lengths[i])
                        throw new IOException("组件缺失或版本不匹配 "+Files[i]+"，请选择 VamDlssNr 1.0.3。");
                    using(var input=File.OpenRead(path))CopyPart(stage,i,input);
                }
            }
            var record=Join(stage,Record);CheckLinks(record);
            Directory.CreateDirectory(Path.GetDirectoryName(record));
            using(var writer=new StreamWriter(new FileStream(record,FileMode.CreateNew)))
                foreach(var path in Targets.Where(owned.Contains))writer.WriteLine(path);
        }
        internal void Place(string root,string stage,string backup,Transaction undo){
            if(!Needed)return;
            Transfer(root,backup,Record,undo);
            foreach(var key in Changes)Transfer(stage,root,key,undo);
        }
        internal void Done(){
            if(Needed)Console.WriteLine("旧版 NR 组件已补齐。进入游戏后按 F10 → 神经渲染 → 旧版 NR。");
        }
        internal static void Import(string root,string local){
            CheckGame(root);
            var plugin=Join(root,Core[0]);CheckLinks(plugin);
            if(!File.Exists(plugin)||AssemblyName.GetAssemblyName(plugin).Name!="FrameWeave"||
               AssemblyName.GetAssemblyName(plugin).Version<new Version(0,3,0))
                throw new IOException("请先安装 FrameWeave v0.3.0 或更高版本，再选 10 导入。");
            if(Exists(Join(root,Old)))throw new IOException("请先备份并停用 plugins 中独立运行的 VamDlssNr。");
            if(interactive&&!Embedded){
                Console.WriteLine("请选择你已有的 VamDlssNr-1.0.3.7z，或解压目录内的 VamDlssNrPlugin.dll。");
                using(var pick=new OpenFileDialog{Title="选择 VamDlssNr 1.0.3 原包或解压后的插件",Filter="VamDlssNr 1.0.3|*.7z;VamDlssNrPlugin.dll",RestoreDirectory=true}){
                    if(pick.ShowDialog()!=DialogResult.OK)return;
                    local=pick.FileName;
                }
            }
            if(local==null&&!Embedded)throw new IOException("请指定本地 7z 原包或 VamDlssNr 文件夹。");
            var plan=new LegacyPlan(root,false,local);
            if(!plan.Needed)return;
            Console.WriteLine("只补齐旧版 NR 组件，不启用独立插件，不更改画质设置。");
            if(interactive){
                Console.Write("确认导入请输入 Y 并回车  ");
                if(!String.Equals(Console.ReadLine(),"y",StringComparison.OrdinalIgnoreCase))return;
            }
            Preflight(root,plan.Changes,170L<<20,0);
            var backup=Join(root,"PluginBackups/FrameWeave/Updates/"+Guid.NewGuid().ToString("N"));
            var stage=Join(backup,"new");CheckLinks(stage);
            try{plan.StageFiles(stage);}
            catch{
                foreach(var key in Targets.Concat(new[]{Record})){
                    string file=Join(stage,key);CheckLinks(file);
                    if(File.Exists(file))File.Delete(file);
                }
                throw;
            }
            CheckGame(root);
            var undo=new Transaction(root);
            try{plan.Place(root,stage,backup,undo);undo.Commit();}
            catch{undo.OnFailure();throw;}
            plan.Done();
        }
    }
}
