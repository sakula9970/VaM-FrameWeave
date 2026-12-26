// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Globalization;
using System.Runtime.InteropServices;

// QPC is shared with PresentMon. Never subtract Unity's scaled deltaTime or
// mix samples across an interruption. Keep actual long frames in the window.
internal sealed class FrameStats {
    [DllImport("kernel32.dll")] static extern bool QueryPerformanceCounter(out long value);
    [DllImport("kernel32.dll")] static extern bool QueryPerformanceFrequency(out long value);
    static long Frequency(){long n;QueryPerformanceFrequency(out n);return n;}
    internal static readonly long Hz=Frequency();
    internal static long Now {get{long n;QueryPerformanceCounter(out n);return n;}}
    const int Capacity=32768;
    readonly long[] ticks=new long[Capacity];
    readonly double[] ordered=new double[Capacity];
    internal readonly float[] graph=new float[120];
    int head,count;
    internal int Count {get{return Math.Max(0,count-1);}}
    internal long At(int i){return ticks[(head+i)%Capacity];}
    internal double Seconds {get{return count<2?0:(At(Count)-At(0))/(double)Hz;}}
    internal double Live,Average,P95,P99,Low,Peak;
    internal void Clear(){
        head=count=0;Live=Average=P95=P99=Low=Peak=0;
        Array.Clear(graph,0,graph.Length);
    }
    internal void Push(long q){
        if(count>0&&q<=At(Count))return;
        while(count>0&&(count==Capacity||q-At(0)>30*Hz)){
            head=(head+1)%Capacity;count--;
        }
        ticks[(head+count)%Capacity]=q;count++;
    }
    internal int Copy(long[] dst){
        for(int i=0;i<count;i++)dst[i]=At(i);
        return count;
    }
    internal void Measure(){
        int n=Count;
        if(n==0){Live=Average=P95=P99=Low=Peak=0;Array.Clear(graph,0,graph.Length);return;}
        int start=n-1;
        while(start>0&&At(n)-At(start)<2*Hz)start--;
        Live=(n-start)*(double)Hz/(At(n)-At(start));
        Average=n/Seconds;
        int offset=graph.Length-n;
        if(offset>0)Array.Clear(graph,0,offset);
        for(int i=0;i<n;i++){
            double t=(At(i+1)-At(i))*1000.0/Hz;
            ordered[i]=t;
            if(i+offset>=0)graph[i+offset]=(float)t;
        }
        Array.Sort(ordered,0,n);
        Peak=ordered[n-1];
        P95=ordered[(95*n-1)/100];P99=ordered[(99*n-1)/100];
        int k=(n+99)/100;double worst=0;
        for(int i=n-k;i<n;i++)worst+=ordered[i];
        Low=n>=100?1000*k/worst:0;
    }
    internal static string F(double v){return v>0?v.ToString("F1",CultureInfo.InvariantCulture):"—";}
}

// Optional board counters. Ignore a second adapter instead of attributing
// another GPU's load to VaM. Calls run off the game/render threads.
internal sealed class BoardStats {
    [StructLayout(LayoutKind.Sequential)] struct Util {public uint gpu,memory;}
    [StructLayout(LayoutKind.Sequential)] struct Memory {public ulong total,free,used;}
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern IntPtr LoadLibraryW(string file);
    [DllImport("nvml.dll")] static extern int nvmlInit_v2();
    [DllImport("nvml.dll")] static extern int nvmlShutdown();
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetCount_v2(out uint count);
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetHandleByIndex_v2(uint index,out IntPtr device);
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetName(IntPtr device,System.Text.StringBuilder text,uint size);
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetUtilizationRates(IntPtr device,out Util load);
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetMemoryInfo(IntPtr device,out Memory mem);
    static readonly object gate=new object();
    static IntPtr module;
    internal volatile string Summary="GPU —    显存 —";
    internal volatile int Load=-1;
    internal volatile bool Stop;
    internal void Start(string gpu){
        if(!gpu.StartsWith("NVIDIA",StringComparison.OrdinalIgnoreCase))return;
        var thread=new System.Threading.Thread(delegate(){Poll(gpu);});
        thread.IsBackground=true;thread.Start();
    }
    void Poll(string gpu){
        try{
            lock(gate){
                if(module==IntPtr.Zero)module=LoadLibraryW(System.IO.Path.Combine(Environment.SystemDirectory,"nvml.dll"));
                if(module==IntPtr.Zero||nvmlInit_v2()!=0)return;
            }
            try{
                IntPtr device;uint count;var name=new System.Text.StringBuilder(128);
                if(nvmlDeviceGetCount_v2(out count)!=0||count!=1||nvmlDeviceGetHandleByIndex_v2(0,out device)!=0||
                   nvmlDeviceGetName(device,name,128)!=0||!String.Equals(name.ToString(),gpu,StringComparison.OrdinalIgnoreCase))return;
                while(!Stop){
                    Util u;Memory m;
                    Load=nvmlDeviceGetUtilizationRates(device,out u)==0?(int)u.gpu:-1;
                    Summary="GPU "+(Load<0?"—":Load+"%")+"    显存 "+(nvmlDeviceGetMemoryInfo(device,out m)==0?
                        String.Format(CultureInfo.InvariantCulture,"{0:F1} / {1:F1} GiB",m.used/1073741824.0,m.total/1073741824.0):"—");
                    System.Threading.Thread.Sleep(1000);
                }
            }finally{nvmlShutdown();}
        }catch(Exception){Load=-1;Summary="GPU —    显存 —";}
    }
}
