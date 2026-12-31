// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Text;
using System.Globalization;
using System.Collections.Generic;

static class MonitorTests {
    static void Check(bool ok,string msg){if(!ok)throw new Exception(msg);}
    static void OutputRates(){
        var s=new FrameStats();
        long half=FrameStats.Hz/2;
        for(int i=1;i<=5;i++){
            s.Push(i*half);
            s.MeasureOutput(i*half,(uint)(10+60*i),1);
            if(i==1)Check(s.Output==0,"need two readings");
        }
        Check(Math.Abs(s.Output-120)<.01,"post-FG counter");
        s.Push(6*half);s.MeasureOutput(6*half,340,1);
        Check(Math.Abs(s.Output-105)<.01,"partial generation and rolling window");
        s.Push(7*half);s.MeasureOutput(7*half,600,2);
        Check(s.Output==0,"new swap chain");
        s.Push(8*half);s.MeasureOutput(8*half,3,2);
        Check(s.Output==0,"counter reset");
        s.Push(9*half);s.MeasureOutput(9*half,3,2);
        Check(s.Output==0,"no new presents");
        s.Clear();s.Push(10*half);s.MeasureOutput(9*half,90,2);
        s.Push(11*half);s.MeasureOutput(11*half,uint.MaxValue-14,2);
        Check(s.Output==0,"reject pre-warmup samples");
        s.Push(12*half);s.MeasureOutput(12*half,15,2);
        Check(Math.Abs(s.Output-60)<.01,"unsigned counter rollover");
        s.Push(15*half);s.MeasureOutput(13*half,45,2);
        Check(s.Output==0,"expired output");
        s.MeasureOutput(15*half,105,2);
        s.Push(16*half);s.MeasureOutput(16*half,135,2);
        Check(Math.Abs(s.Output-60)<.01,"recovered");
        s.Clear();Check(s.Output==0,"clear output");
        Console.WriteLine("PASS measured output, partial generation, chain changes, rollover, expiry and reset");
    }
    const string Header="ProcessID,SwapChainAddress,QPCTime,Dropped,msUntilDisplayed,PresentMode\n";
    static void Main(string[] args){
        OutputRates();
        var data=new FrameStats();
        long tick=FrameStats.Hz/100;
        for(int i=0;i<=99;i++)data.Push(i*tick);
        data.Measure();Check(data.Low==0&&data.Count==99,"1% minimum");
        data.Push(109*tick);data.Measure();
        Check(Math.Abs(data.Low-10)<.01&&Math.Abs(data.P99-10)<.01&&Math.Abs(data.Peak-100)<.01,"long frame");
        data.Clear();data.Measure();Check(data.Live==0&&data.Peak==0&&data.Count==0,"reset");
        for(int i=0;i<40001;i++)data.Push(i*tick);
        data.Measure();Check(data.Seconds<=30&&Math.Abs(data.Live-100)<.01&&data.graph[119]>9.9,"rolling");
        var f=new long[201];
        var csv=new StringBuilder(Header);
        for(int i=0;i<f.Length;i++){
            f[i]=1000+20*i;
            csv.AppendLine("1,A,"+f[i]+",0,0,Flip");
            csv.AppendLine("1,A,"+f[i]+",0,0,Flip"); // duplicate timestamp
            csv.AppendLine("1,A,"+(f[i]+5)+",0,5,Flip");
            csv.AppendLine("1,A,"+(f[i]+8)+",1,0,Flip");
            csv.AppendLine("2,B,"+f[i]+",0,0,Flip");
        }
        var r=DisplayTrace.Analyze(new StringReader(csv.ToString()),1,f,1000);
        Check(r.Base==50&&r.Rate==100&&r.Drop==25&&r.Ratio==2&&r.P99==10,"events");
        csv.AppendLine("1,B,2000,0,0,Flip");
        Check(DisplayTrace.Analyze(new StringReader(csv.ToString()),1,f,1000).Rate==0,"multiple chains");
        Check(DisplayTrace.Analyze(new StringReader(Header),1,f,1000).Rate==0,"empty");
        Console.WriteLine("PASS rolling window, percentiles, sample reset, deduplication, dropped frames, PID and swapchain filters");
        if(args.Length==0)return;
        foreach(string line in File.ReadAllLines(args[0])){
            var x=line.Split(',');
            var ticks=Array.ConvertAll(x[3].Split(' '),long.Parse);
            using(var input=File.OpenText(x[0])){
                r=DisplayTrace.Analyze(input,uint.Parse(x[1]),ticks,10000000);
                var expected=double.Parse(x[2],CultureInfo.InvariantCulture);
                Console.WriteLine("PID "+x[1]+" measured "+r.Ratio+"x target "+expected+"x");
                Check(r.Rate>0&&Math.Abs(r.Ratio-expected)<.04,"trace replay");
            }
        }
    }
}
