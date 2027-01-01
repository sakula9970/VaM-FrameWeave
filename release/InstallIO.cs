// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Security.Cryptography;

partial class Setup {
    // Diagnostic only. Never request shutdown of another application.
    static class Owners {
        [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
        struct Info {
            public uint pid;
            public System.Runtime.InteropServices.ComTypes.FILETIME started;
            [MarshalAs(UnmanagedType.ByValTStr,SizeConst=256)] public string name;
            [MarshalAs(UnmanagedType.ByValTStr,SizeConst=64)] public string service;
            public uint type,status,session;
            public int restartable;
        }
        [DllImport("rstrtmgr.dll",CharSet=CharSet.Unicode)]
        static extern int RmStartSession(out uint handle,int flags,StringBuilder key);
        [DllImport("rstrtmgr.dll",CharSet=CharSet.Unicode)]
        static extern int RmRegisterResources(uint handle,uint count,string[] files,uint apps,IntPtr appList,uint services,IntPtr serviceList);
        [DllImport("rstrtmgr.dll")]
        static extern int RmGetList(uint handle,out uint required,ref uint count,[In,Out] Info[] list,out uint reason);
        [DllImport("rstrtmgr.dll")]
        static extern int RmEndSession(uint handle);
        // Some Windows profiles cannot create an RM session. Query only the affected
        // file handles for FileProcessIdsUsingFileInformation, with attribute access.
        [DllImport("ntdll.dll")]
        static extern int NtQueryInformationFile(Microsoft.Win32.SafeHandles.SafeFileHandle file,
            [Out] IntPtr[] status,[Out] IntPtr[] info,int bytes,int informationClass);
        public static string Find(string path){
            var result=RestartManager(path);
            if(result!=null)return result;
            try{
                var ids=new HashSet<int>();
                var status=new IntPtr[2];
                var data=new IntPtr[129];
                foreach(var item in Tree(path)){
                    using(var h=CreateFile(item,0x80,7,IntPtr.Zero,3,0x02000000,IntPtr.Zero)){
                        if(h.IsInvalid||NtQueryInformationFile(h,status,data,data.Length*IntPtr.Size,47)!=0)continue;
                        int count=unchecked((int)data[0].ToInt64());
                        for(int i=1;i<=count&&i<data.Length;i++)ids.Add(data[i].ToInt32());
                    }
                }
                using(var current=System.Diagnostics.Process.GetCurrentProcess())ids.Remove(current.Id);
                return ids.Count==0?null:String.Join("、",ids.Select(id=>{
                    string label="PID "+id;
                    try{using(var process=System.Diagnostics.Process.GetProcessById(id))label=process.ProcessName+" ("+label+")";}
                    catch(ArgumentException){}catch(System.ComponentModel.Win32Exception){}
                    return label;
                }));
            }catch(Exception){return null;}
        }
        static string RestartManager(string path){
            try{
                var files=Directory.Exists(path)?Tree(path).Where(File.Exists).ToArray():new[]{path};
                uint h;
                if(files.Length==0||RmStartSession(out h,0,new StringBuilder(33))!=0)return null;
                try{
                    if(RmRegisterResources(h,(uint)files.Length,files,0,IntPtr.Zero,0,IntPtr.Zero)!=0)return null;
                    uint n=0,need,reason;
                    if(RmGetList(h,out need,ref n,null,out reason)!=234||need>512)return null;
                    var data=new Info[need];n=need;
                    if(RmGetList(h,out need,ref n,data,out reason)!=0||n==0)return null;
                    return String.Join("、",data.Take((int)n).Select(p=>p.name+" (PID "+p.pid+")"));
                }finally{RmEndSession(h);}
            }catch(Exception){return null;}
        }
    }
    static IEnumerable<string> Tree(string path){
        var attr=File.GetAttributes(path);
        if((attr&FileAttributes.ReparsePoint)!=0)throw new IOException("不能处理链接 "+path);
        yield return path;
        if((attr&FileAttributes.Directory)!=0)
            foreach(var sub in Directory.GetFileSystemEntries(path).OrderBy(s=>s,StringComparer.Ordinal))
                foreach(var entry in Tree(sub))yield return entry;
    }
    static readonly int[] Delays={500,1000,2000,3000,5000};
    static bool interactive;
    static void RetryIo(string op,string path,Action work,bool move=false){
        for(int i=0;;i++){
            try{work();return;}
            catch(Exception e){
                if(!(e is IOException||e is UnauthorizedAccessException))throw;
                int code=e.HResult&65535;
                bool busy=code==32||code==33||code==1224;
                // Locked descendants can make Directory.Move fail with ERROR_ACCESS_DENIED.
                if(!busy&&code!=5){
                    if(code==112||code==39)throw new IOException("磁盘空间不足 "+path,e);
                    throw;
                }
                if(i==0)Console.WriteLine("{0}失败  0x{1:X8}  {2}\n{3}",op,e.HResult,path,e.Message);
                if(i<Delays.Length&&(busy||move)){
                    Console.WriteLine("{0:N1} 秒后自动重试 {1}/{2}",Delays[i]/1000.0,i+1,Delays.Length);
                    Thread.Sleep(Delays[i]);continue;
                }
                string owners=Owners.Find(path);
                Console.WriteLine(owners==null?"未定位到占用进程。请检查目录修改权限、文件占用和 Windows 安全中心保护历史记录。":
                    "检测到相关进程 "+owners+"。请保存工作并关闭相关程序后重试。");
                if(interactive&&(busy||move)){
                    Console.Write("输入 R 重新检测并重试，回车停止重试  ");
                    if(String.Equals(Console.ReadLine(),"r",StringComparison.OrdinalIgnoreCase)){i=-1;continue;}
                }
                throw new IOException(op+"失败  "+path+"  0x"+e.HResult.ToString("X8")+"  "+e.Message,e);
            }
        }
    }
    static void Probe(string parent){
        CheckLinks(parent);
        string temp=Join(parent,".fw-probe-"+Guid.NewGuid().ToString("N"));
        string a=Join(temp,"a"),b=Join(temp,"b");
        try{
            Directory.CreateDirectory(a);
            File.WriteAllText(Join(a,"test"),"FrameWeave");
            File.Move(Join(a,"test"),Join(a,"renamed"));
            Move(a,b);
        }finally{
            foreach(string d in new[]{a,b})if(Directory.Exists(d)){
                foreach(string f in new[]{"test","renamed"})File.Delete(Join(d,f));
                Directory.Delete(d);
            }
            if(Directory.Exists(temp))Directory.Delete(temp);
        }
    }
    static void Space(string path,long bytes){
        if(bytes<=0)return;
        var drive=new DriveInfo(Path.GetPathRoot(path));
        long available=drive.AvailableFreeSpace;
        if(available<bytes)throw new IOException(String.Format("{0} 磁盘空间不足，预计需要 {1:N0} MB，可用 {2:N0} MB",drive.Name,bytes/1048576.0,available/1048576.0));
    }
    static void Preflight(string root,IEnumerable<string> keys,long required,long download){
        Console.WriteLine("安装检查  游戏已退出，检查空间、写入、重命名和目录移动权限…");
        bool same=String.Equals(Path.GetPathRoot(root),Path.GetPathRoot(Cache),StringComparison.OrdinalIgnoreCase);
        Space(root,required+(same?download:0));
        if(download>0&&!same)Space(Cache,download);
        var folders=new HashSet<string>(StringComparer.OrdinalIgnoreCase){root,Join(root,Store)};
        if(download>0)folders.Add(Cache);
        foreach(string key in keys){
            var path=Join(root,key);
            CheckLinks(path);
            string parent=Path.GetDirectoryName(path);
            while(!Directory.Exists(parent))parent=Path.GetDirectoryName(parent);
            folders.Add(parent);
            if(Exists(path))foreach(var file in Tree(path).Where(File.Exists)){
                // Request DELETE sharing without deleting or writing the file.
                RetryIo("检查占用",file,delegate{
                    using(var h=CreateFile(file,0x10000,7,IntPtr.Zero,3,0,IntPtr.Zero)){
                        if(h.IsInvalid){
                            int error=Marshal.GetLastWin32Error();
                            throw new IOException(new System.ComponentModel.Win32Exception(error).Message,unchecked((int)0x80070000)|error);
                        }
                    }
                });
            }
        }
        foreach(var folder in folders)RetryIo("目录权限检查",folder,delegate{Probe(folder);});
        if(Directory.GetDirectories(root,".fw-????????????").Any(d=>Regex.IsMatch(Path.GetFileName(d),@"^\.fw-[a-f0-9]{12}$")))
            Console.WriteLine("发现旧的 .fw- 暂存目录，将原样保留。请勿删除 PluginBackups。");
        Console.WriteLine("安装检查通过。");
    }
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern Microsoft.Win32.SafeHandles.SafeFileHandle CreateFile(string path,uint access,uint share,IntPtr security,uint creation,uint flags,IntPtr template);
    static long MissingBytes(bool amd){
        return Packages.Take(amd?4:3).Select(p=>p.Split('|')).Sum(p=>{
            var f=Join(Cache,Path.GetFileName(p[0]));
            return File.Exists(f)?0:Math.Max(0,long.Parse(p[1])-(File.Exists(f+".part")?new FileInfo(f+".part").Length:0));
        });
    }
}
partial class Setup {
    const string Pending=Store+@"\Pending";
    // Persist an intent BEFORE each rename. A crash can leave either side present.
    // Keep the verified suffix as .done so recovery itself can be interrupted.
    sealed class Transaction {
        readonly string root,dir;
        int serial;
        public Transaction(string folder,bool resume=false){
            root=folder.TrimEnd('\\')+"\\";
            dir=Join(root,Pending);
            CheckLinks(dir);
            if(!resume){
                if(Exists(dir))throw new IOException("请先恢复未完成的安装 "+dir);
                Directory.CreateDirectory(dir);
            }
        }
        static string Fingerprint(string path){
            CheckLinks(path);
            if(!Directory.Exists(path))return Hash(path);
            var entries=new StringBuilder();
            foreach(var p in Tree(path)){
                entries.Append(p.Substring(path.Length)).Append('\t');
                if(File.Exists(p))entries.Append(Hash(p));
                entries.Append('\n');
            }
            using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(entries.ToString()))).Replace("-","").ToLowerInvariant();
        }
        // Never interpret an arbitrary path from a saved record as an operation.
        static readonly string[] Names=Paths.Concat(Core).Concat(LegacyPlan.Targets)
            .Concat(new[]{RsDll,RsCopy,Receipt,LegacyPlan.Record,XeFolder,"before.txt"}).Select(k=>k.Replace('/','\\')).ToArray();
        static string Key(string rel){
            if(Names.Contains(rel))return rel;
            string normalized=rel.Replace('\\','/');
            const string store="PluginBackups/FrameWeave/Installer220/";
            if(normalized.StartsWith(store,StringComparison.Ordinal)){
                string sub=normalized.Substring(store.Length);
                if(sub=="active.txt"||Regex.IsMatch(sub,@"\A[0-9a-f]{32}-(AMD|STD)/(pending|restored)\.txt\z"))return "@active";
                if(sub=="ManualReShade"||Regex.IsMatch(sub,@"\ARestored-[0-9a-f]{32}/record\z"))return "@manual";
            }
            if(Regex.IsMatch(normalized,@"\APluginBackups/FrameWeave/Updates/[0-9a-f]{32}/manual\z"))return "@manual";
            var match=Regex.Match(normalized,@"\A(?:\.fw-[a-f0-9]{12}|PluginBackups/FrameWeave/(?:Updates/[a-f0-9]{32}(?:/new)?|Installer220/(?:(?:ManualReShade|[0-9a-f]{32}-(?:AMD|STD))(?:/before|/removed)?|Restored-[0-9a-f]{32}(?:/new)?)))/(.+)\z");
            string name=match.Groups[1].Value.Replace('/','\\');
            if(match.Success&&Names.Contains(name))return name;
            throw new IOException("不识别的安装记录路径 "+rel);
        }
        string Relative(string path){
            if(!path.StartsWith(root,StringComparison.OrdinalIgnoreCase))throw new IOException("目录不匹配 "+path);
            return path.Substring(root.Length);
        }
        public void Rename(string a,string b){
            CheckLinks(a);CheckLinks(b);
            string from=Relative(a),to=Relative(b);
            if(Key(from)!=Key(to)||Exists(b))throw new IOException("移动目标异常或已存在 "+b);
            string hash=Fingerprint(a);
            var record=Join(dir,(++serial).ToString("D4")+".move");
            var bytes=Encoding.UTF8.GetBytes(from+"\n"+to+"\n"+hash);
            using(var file=new FileStream(record+".tmp",FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                file.Write(bytes,0,bytes.Length);file.Flush(true);
            }
            Move(record+".tmp",record);
            try{Move(a,b);}
            catch{
                // The failed rename changed nothing. A locked new file must not
                // prevent undoing earlier successful moves of the originals.
                if(Exists(a)&&!Exists(b)&&from.StartsWith(".fw-",StringComparison.Ordinal))Move(record,record+".skipped");
                throw;
            }
        }
        void Archive(string status){
            Move(dir,Join(root,Store+"/"+status+"-"+Guid.NewGuid().ToString("N")));
        }
        public void Commit(){Archive("Committed");}
        public void Rollback(){
            Console.WriteLine("正在回滚并核对原始路径及 SHA-256…");
            var records=Directory.GetFiles(dir,"*.move").OrderByDescending(p=>p,StringComparer.Ordinal).ToArray();
            for(int i=0;i<records.Length;i++)
                if(Path.GetFileName(records[i])!=(records.Length-i).ToString("D4")+".move")
                    throw new IOException("缺少连续的移动记录，请核对备份 "+dir);
            int count=0;
            foreach(string file in records){
                CheckLinks(file);
                if(new FileInfo(file).Length>4096)
                    throw new IOException("安装记录异常 "+file);
                var lines=File.ReadAllLines(file);
                if(lines.Length!=3||Key(lines[0])!=Key(lines[1])||!Regex.IsMatch(lines[2],@"\A[0-9a-f]{64}\z"))
                    throw new IOException("安装记录不完整 "+file);
                var a=Join(root,lines[0]);var b=Join(root,lines[1]);CheckLinks(a);CheckLinks(b);
                if(Exists(a)==Exists(b))throw new IOException("恢复路径冲突或文件丢失，请保留两个目录 "+a+" 和 "+b);
                if(Exists(b)){
                    Verify(b,lines[2]);
                    Move(b,a);
                }
                Verify(a,lines[2]);
                if(Exists(b))throw new IOException("目标路径仍有残留 "+b);
                Move(file,file+".done");count++;
            }
            Archive("Recovered");
            Console.WriteLine("回滚完成，已核验 {0}/{1} 项移动记录。",count,records.Length);
        }
        static void Verify(string path,string expected){
            if(expected!=Fingerprint(path))throw new IOException("校验不一致，已停止恢复以保留现场 "+path);
        }
        public void OnFailure(){
            try{Rollback();}
            catch(Exception e){Console.WriteLine("回滚未完成，需手动恢复或重新运行安装器继续恢复。请保留 PluginBackups 和 .fw- 目录。\n"+dir+"\n"+e.Message);}
        }
    }
    static bool RecoverIfNeeded(string root,bool explicitRecovery){
        string path=Join(root,Pending);CheckLinks(path);
        if(!Exists(path)){
            if(explicitRecovery)Console.WriteLine("没有待恢复的安装记录。");
            return explicitRecovery;
        }
        Console.WriteLine("发现未完成的文件替换。请勿删除 PluginBackups 或 .fw- 目录。\n"+path);
        if(!explicitRecovery){
            if(!interactive)throw new IOException("请先运行 Setup.exe recover \""+root+"\"");
            Console.Write("输入 R 恢复到操作前状态，其他键退出  ");
            if(!String.Equals(Console.ReadLine(),"r",StringComparison.OrdinalIgnoreCase))return true;
        }
        CheckGame(root);
        new Transaction(root,true).Rollback();
        Console.WriteLine("请重新运行安装器进行安装或升级。");
        return true;
    }
}
