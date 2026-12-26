// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Globalization;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;

// A user-initiated, time-limited ETW capture. Do not elevate VaM, reuse a
// global session, or treat the Streamline target multiplier as displayed FPS.
internal sealed class DisplayTrace {
    const string Trusted="809C339627136CB618B1C702A330045614D90BED42A9A4C74F0D817D8142845A";
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct ShellInfo {
        internal int size,mask;
        internal IntPtr hwnd;
        internal string verb,file,args,dir;
        internal int show;
        internal IntPtr app,id,cls,key;
        internal uint hot;
        internal IntPtr icon,process;
    }
    [DllImport("shell32.dll",SetLastError=true,CharSet=CharSet.Unicode)]
    static extern bool ShellExecuteExW(ref ShellInfo info);
    [DllImport("kernel32.dll")] static extern uint WaitForSingleObject(IntPtr h,uint ms);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    [DllImport("ole32.dll")] static extern int CoInitializeEx(IntPtr pv,int flags);
    [DllImport("ole32.dll")] static extern void CoUninitialize();
    internal sealed class Result {
        internal string Message,Mode;
        internal double Rate,Ratio,Base,Drop,Seconds,P99;
        internal Result(string message){Message=message;}
    }
    internal volatile Result Last=new Result("未实测");
    internal volatile bool Running,Cancelled;
    readonly long[] snapshot=new long[32768];
    readonly object sync=new object();
    int length,epoch;
    internal void Feed(FrameStats data){
        lock(sync)length=data.Copy(snapshot);
    }
    internal void Reset(){
        lock(sync){epoch++;length=0;Last=new Result(Running?"等待稳定采样":"未实测");}
    }
    internal void Start(string folder,uint pid){
        Running=true;Last=new Result("等待授权");
        var thread=new Thread(delegate(){Capture(folder,pid);});
        thread.IsBackground=true;thread.Start();
    }
    void Capture(string folder,uint pid){
        string file=null;
        try{
            string tool=Path.Combine(folder,"PresentMon.exe");
            if(!File.Exists(tool)){Last=new Result("未安装 PresentMon");return;}
            string id="FrameWeave-"+Guid.NewGuid().ToString("N");
            file=Path.Combine(Path.GetTempPath(),id+".csv");
            var sh=new ShellInfo{size=Marshal.SizeOf(typeof(ShellInfo)),mask=0x40|0x400|0x100,
                file=tool,dir=folder,verb="runas",show=0,
                args="--process_id "+pid+" --session_name "+id+" --output_file \""+file+"\" --v1_metrics --qpc_time --no_console_stats --no_track_input --timed 30 --terminate_after_timed --terminate_on_proc_exit"};
            // Pin the verified Intel build through process creation.
            using(var f=File.Open(tool,FileMode.Open,FileAccess.Read,FileShare.Read))
            using(var hash=System.Security.Cryptography.SHA256.Create()){
                if(BitConverter.ToString(hash.ComputeHash(f)).Replace("-","")!=Trusted){
                    Last=new Result("PresentMon 版本不匹配");return;
                }
                if(Cancelled){Last=new Result("已停止");return;}
                int init=CoInitializeEx(IntPtr.Zero,2);
                try{
                    if(!ShellExecuteExW(ref sh)||sh.process==IntPtr.Zero){
                        Last=new Result(Marshal.GetLastWin32Error()==1223?"已取消授权":"PresentMon 启动失败");return;
                    }
                }finally{if(init>=0)CoUninitialize();}
            }
            try{
                int left=30;
                while(true){
                    Last=new Result(Cancelled?"采集即将结束":left>0?"实测中  "+left+" 秒":"正在汇总");
                    uint wait=WaitForSingleObject(sh.process,1000);
                    if(wait==0)break;
                    if(wait!=258||--left < -15){Last=new Result("采集超时");return;}
                }
            }finally{CloseHandle(sh.process);}
            if(Cancelled){Last=new Result("已停止");return;}
            if(!File.Exists(file)){Last=new Result("采集失败，请检查 ETW 权限");return;}
            int segment;long[] frames;
            lock(sync){segment=epoch;frames=new long[length];Array.Copy(snapshot,frames,length);}
            Result result;
            using(var input=File.OpenText(file))result=Analyze(input,pid,frames,FrameStats.Hz);
            lock(sync)Last=epoch==segment?result:new Result("状态变化，请重新实测");
        }catch(Exception ex){Last=new Result("采集失败 · "+ex.GetType().Name);}
        finally{
            if(file!=null)try{File.Delete(file);}catch(IOException){}catch(UnauthorizedAccessException){}
            if(Cancelled)Last=new Result("已停止");
            Running=false;
        }
    }
    // Use only overlap with the current uninterrupted foreground segment.
    // Read the CSV by header because optional PresentMon columns can change.
    internal static Result Analyze(TextReader input,uint pid,long[] frames,long hz){
        if(frames.Length<3||frames[frames.Length-1]-frames[0]<2*hz)return new Result("有效前台样本不足");
        string[] header=(input.ReadLine()??"").TrimStart('\uFEFF').Split(',');
        int p=Array.IndexOf(header,"ProcessID"),c=Array.IndexOf(header,"SwapChainAddress"),
            q=Array.IndexOf(header,"QPCTime"),d=Array.IndexOf(header,"Dropped"),
            lag=Array.IndexOf(header,"msUntilDisplayed"),mode=Array.IndexOf(header,"PresentMode");
        if(p<0||c<0||q<0||d<0||lag<0||mode<0)return new Result("未取得显示事件列");
        long start=frames[0],end=frames[frames.Length-1],min=long.MaxValue,max=0;
        string line,chain=null,key=pid.ToString(CultureInfo.InvariantCulture),flip=null;
        var events=new List<long>();var submits=new List<long>();var dropped=new List<long>();
        while((line=input.ReadLine())!=null){
            string[] f=line.Split(',');
            long t;
            if(f.Length!=header.Length||f[p]!=key||!long.TryParse(f[q],out t)||t<start||t>end)continue;
            if(chain==null)chain=f[c];
            if(chain!=f[c])return new Result("多个交换链，请单独实测");
            min=Math.Min(min,t);max=Math.Max(max,t);
            submits.Add(t);
            if(f[d]=="1"){dropped.Add(t);continue;}
            double ms;
            if(f[d]!="0"||!double.TryParse(f[lag],NumberStyles.Float,CultureInfo.InvariantCulture,out ms)||!(ms>=0&&ms<60000))continue;
            events.Add(t+(long)Math.Round(ms*hz/1000.0));
            if(flip==null)flip=f[mode];else if(flip!=f[mode])flip="混合模式";
        }
        if(events.Count<2)return new Result("无有效显示事件");
        events.Sort();
        int a=0,b=frames.Length-1;
        while(a<b&&frames[a]<Math.Max(min,events[0]))a++;
        while(b>a&&frames[b]>Math.Min(max,events[events.Count-1]))b--;
        start=frames[a];end=frames[b];
        if(end-start<2*hz)return new Result("重叠样本不足 2 秒");
        int sent=0,lost=0;long last=0;
        foreach(long t in submits)if(t>=start&&t<end)sent++;
        foreach(long t in dropped)if(t>=start&&t<end)lost++;
        var dt=new List<double>();
        foreach(long t in events){
            if(t<start||t>=end||last==t)continue;
            if(last!=0)dt.Add((t-last)*1000.0/hz);
            last=t;
        }
        if(sent==0||dt.Count<1)return new Result("无可比样本");
        dt.Sort();
        double sec=(end-start)/(double)hz,rate=(dt.Count+1)/sec;
        return new Result("实测完成"){Seconds=sec,Rate=rate,Base=(b-a)/sec,Ratio=(dt.Count+1.0)/(b-a),
            Drop=100.0*lost/sent,Mode=flip,P99=dt[(dt.Count*99-1)/100]};
    }
}
