// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using BepInEx;
using UnityEngine;
using UnityEngine.UI;

public sealed class WeaveFrameGraph : MaskableGraphic {
    internal float[] samples;
    protected override void OnPopulateMesh(VertexHelper mesh){
        mesh.Clear();
        if(samples==null)return;
        Rect r=rectTransform.rect;
        float step=r.width/samples.Length;
        for(int i=0;i<samples.Length;i++){
            float t=samples[i];if(t<=0)continue;
            float x=r.xMin+step*i,y=r.yMin,h=Mathf.Clamp(t*r.height/50,1,r.height);
            Color32 ink=t>33.34f?new Color32(255,128,31,255):new Color32(134,223,187,255);
            int n=mesh.currentVertCount;
            mesh.AddVert(new Vector3(x,y),ink,Vector2.zero);
            mesh.AddVert(new Vector3(x,y+h),ink,Vector2.zero);
            mesh.AddVert(new Vector3(x+step,y+h),ink,Vector2.zero);
            mesh.AddVert(new Vector3(x+step,y),ink,Vector2.zero);
            mesh.AddTriangle(n,n+1,n+2);mesh.AddTriangle(n,n+2,n+3);
        }
    }
}

public sealed partial class FrameWeave {
    // VaM 1.22 has no public signal for the end of asynchronous texture and
    // bundle loading. Probe optional queues only while monitoring.
    sealed class AssetWatch {
        const BindingFlags Flags=BindingFlags.Static|BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
        static FieldInfo Field(string type,string name){
            var t=typeof(SuperController).Assembly.GetType(type);
            return t==null?null:t.GetField(name,Flags);
        }
        readonly FieldInfo images=Field("ImageLoaderThreaded","numRealQueuedImages"),
            loader=Field("MeshVR.AssetLoader","singleton"),
            files=Field("MeshVR.AssetLoader","assetBundleFromFileQueue"),
            scenes=Field("MeshVR.AssetLoader","sceneLoadIntoTransformQueue"),
            bundles=Field("AssetBundles.AssetBundleManager","m_LoadingBundles"),
            ops=Field("AssetBundles.AssetBundleManager","m_InProgressOperations");
        internal bool Partial;
        static bool Pending(FieldInfo f,object obj){
            var list=f.GetValue(obj) as ICollection;
            return list!=null&&list.Count!=0;
        }
        internal bool Busy(){
            if(Partial)return false;
            try{
                object instance=loader.GetValue(null);
                return (ImageLoaderThreaded.singleton&&(int)images.GetValue(ImageLoaderThreaded.singleton)>0)
                    ||Pending(bundles,null)||Pending(ops,null)||instance!=null&&(Pending(files,instance)||Pending(scenes,instance));
            }catch(Exception){Partial=true;return false;}
        }
    }

    int monitorView,bridgeStart,slStart,lastMsaa,lastWidth,lastHeight,lastQuality,lastModel,lastRate,lastCamera,lastCompare;
    float lastStrength;
    bool collecting,showHud=true,lastJitter,lastExposure,lastUi,lastNative,lastSr,haveRoute;
    Neural lastStyle;
    int lastAdapter;
    long warmUntil,refreshDue;
    string sampleState="未开始",exportMessage;
    long messageUntil;
    FrameStats stats;
    BoardStats board;
    AssetWatch assets;
    DisplayTrace trace;
    RectTransform hud;
    Text hudTop,hudLows,hudBoard,hudStatus,hudTiming,hudFlip;
    Text summaryState,summaryBase,summaryLow,summaryHigh,summaryBoard,summaryTrace,summaryOutput,summaryTip,summaryTime;
    WeaveFrameGraph chart,hudChart;
    static string Num(double v){return FrameStats.F(v);}
    static void SetReadout(Text label,string value){if(label&&label.text!=value)label.text=value;}
    bool TraceBusy {get{return trace!=null&&trace.Running;}}
    void StartMonitor(){
        if(!ready||dx12||profiling)return;
        if(stats==null)stats=new FrameStats();
        stats.Clear();assets=new AssetWatch();board=new BoardStats();board.Start(gpu);
        if(!TraceBusy)trace=new DisplayTrace();
        else trace.Reset();
        profiling=true;haveRoute=false;collecting=false;exportMessage=null;
        warmUntil=refreshDue=0;sampleState="等待稳定";
    }
    void StopMonitor(){
        if(!profiling)return;
        profiling=collecting=false;
        if(board!=null)board.Stop=true;
        if(trace!=null)trace.Cancelled=true;
        if(hud){hud.gameObject.SetActive(false);Destroy(hud.gameObject);hud=null;}
        if(DX.bridgeStats!=null)DX.bridgeStats(-2);
        if(DX.lean&&ready)GL.IssuePluginEvent(DX.render,20);
        stats.Clear();sampleState="已停止";exportMessage=null;
    }
    bool SettingsChanged(){
        int cam=capture?capture.GetInstanceID():0;
        int rate=session.EnableFg?session.Rate:0;
        if(haveRoute&&lastWidth==Screen.width&&lastHeight==Screen.height&&lastCamera==cam&&
           lastMsaa==QualitySettings.antiAliasing&&lastQuality==Quality&&lastModel==session.Model&&
           lastRate==rate&&lastNative==NativeDetail&&lastSr==srOn.Value&&lastStrength==Strength&&
           lastExposure==Exposure&&lastJitter==Jitter&&lastUi==WantsUi&&lastAdapter==session.Adapter&&
           lastCompare==compareMode&&lastStyle==session.Nr)return false;
        lastWidth=Screen.width;lastHeight=Screen.height;lastCamera=cam;lastMsaa=QualitySettings.antiAliasing;
        lastQuality=Quality;lastModel=session.Model;lastRate=rate;lastNative=NativeDetail;lastSr=srOn.Value;
        lastStrength=Strength;lastExposure=Exposure;lastJitter=Jitter;lastUi=WantsUi;
        lastAdapter=session.Adapter;lastCompare=compareMode;lastStyle=session.Nr;haveRoute=true;
        return true;
    }
    void InvalidateSample(string state){
        if(collecting||warmUntil!=0){
            stats.Clear();trace.Reset();refreshDue=0;exportMessage=null;
            if(DX.bridgeStats!=null)DX.bridgeStats(-2);
            if(DX.lean)GL.IssuePluginEvent(DX.render,20);
        }
        collecting=false;warmUntil=0;sampleState=state;
    }
    bool FreshBridge(){
        var b=DX.bridgeStats;
        // Discard the first complete group in case a partial group from the
        // preceding scene was still on the render thread.
        return collecting&&b!=null&&b(9)-bridgeStart>=2&&b(0)>0;
    }
    string PauseReason(){
        if(!Application.isFocused||!Foreground())return "窗口失焦";
        if(UnityEngine.XR.XRSettings.enabled)return "仅限桌面模式";
        var sc=SuperController.singleton;
        if(!sc||!sc.assetManagerReady||sc.isLoading||(sc.loadingIcon&&sc.loadingIcon.gameObject.activeSelf)||assets.Busy())return "素材加载中";
        if(waitingFg||nrRetry)return "设置切换中";
        if(fgUnknown)return "倍率未确认";
        if(!capture||!capture.CameraActive||Active&&!capture.Recent)return "等待输出相机";
        if(DX.fw_count(3)!=0)return "渲染回退";
        return null;
    }
    void MonitorTick(){
        try{
            long now=FrameStats.Now;
            string pause=PauseReason();
            if(SettingsChanged())InvalidateSample("设置变化");
            if(pause!=null)InvalidateSample(pause);
            else{
                if(warmUntil==0)warmUntil=now+FrameStats.Hz*3;
                if(now<warmUntil)sampleState="预热中";
                else{
                    if(!collecting){
                        collecting=true;sampleState="采样中";refreshDue=0;
                        slStart=DX.fw_count(9);
                        if(DX.bridgeStats!=null){bridgeStart=DX.bridgeStats(9);DX.bridgeStats(-1);}
                        if(DX.lean)GL.IssuePluginEvent(DX.render,20);
                    }
                    stats.Push(now);
                }
            }
            if(hud&&hud.gameObject.activeSelf!=(showHud&&!opened))hud.gameObject.SetActive(showHud&&!opened);
            if(now<refreshDue)return;
            refreshDue=now+FrameStats.Hz/2;
            stats.Measure();
            if(TraceBusy&&!trace.Cancelled)trace.Feed(stats);
            if(!opened&&showHud)UpdateHud();
        }catch(Exception e){
            StopMonitor();notice="监控已停止，请检查日志";Logger.LogWarning(e);
            if(opened&&advanced&&tab==7)Draw();
        }
    }
    internal bool MeasureGpu {get{return profiling&&collecting;}}
    string FgReading(){
        if(!session.EnableFg)return "插帧已关";
        if(!Dlssg)return Routes.Engines[session.Fg]+" 目标 "+session.Rate+"×";
        string prefix="目标 "+session.Rate+"×   SL ";
        if(!collecting||DX.fw_count(9)==slStart)return prefix+"—";
        return prefix+(DX.fw_count(6)!=0?"异常":DX.fw_count(5)+" 帧");
    }
    string Health(){
        if(!collecting)return sampleState+"，稳定 3 秒后重新采集。";
        if(assets.Partial)return "部分素材队列不可读，当前仅按游戏加载状态筛选。";
        if(session.EnableFg&&Dlssg&&DX.fw_count(9)!=slStart){
            if(DX.fw_count(6)!=0)return "Streamline 报告异常，请检查后端与驱动。";
            if(DX.fw_count(5)!=session.Rate)return "最近一次插帧输出未达目标，建议用实测确认。";
        }
        var result=trace.Last;
        if(result.Rate>0&&result.Drop>=2)return "显示丢弃较多，建议检查限帧、刷新率与同步设置。";
        if(result.Rate>0&&session.EnableFg&&result.Ratio<session.Rate*.9)return "实测倍率低于目标，请对照呈现模式和插帧输出。";
        if(FreshBridge()&&DX.bridgeStats(3)>1000)return "复制槽平均等待超过 1 ms，可对照降低倍率后的结果。";
        if(FreshBridge()&&DX.bridgeStats(6)>0)return "本组存在呈现失败，请检查呈现明细。";
        if(stats.Count>=100&&stats.P99>2500/stats.Average)return "长帧较多，建议查看呈现明细与复制等待。";
        if(board.Load>=95)return "整卡负载较高，可对照关闭 NR 或降低渲染分辨率。";
        return "帧时间图显示最近 120 帧，橙色超过 33.3 ms。";
    }
    string TraceReading(){
        var r=trace.Last;
        return r.Rate>0?"显示 "+Num(r.Rate)+" FPS    同期基础 "+Num(r.Base)+"    实测 "+r.Ratio.ToString("F2",CultureInfo.InvariantCulture)+"×":r.Message;
    }
    WeaveFrameGraph Graph(Transform parent,int x,int y,int w,int h){
        var graph=Box(parent,"FrameTimes",x,y,w,h).gameObject.AddComponent<WeaveFrameGraph>();
        graph.raycastTarget=false;graph.samples=stats.graph;return graph;
    }
    string FlipAndUi(){
        var r=trace.Last;
        string flip=r.Rate<=0?"翻转未实测":r.Mode=="Hardware: Independent Flip"?"独立翻转":
            r.Mode=="Composed: Flip"?"合成翻转":r.Mode=="Hardware Composed: Independent Flip"?"硬件合成翻转":"其他呈现模式";
        return flip+"     "+(session.EnableFg&&Dlssg?UiSplitLabel():"UI 分离待机");
    }
    string HudTiming(){
        bool timed=collecting&&Active&&DX.lean&&DX.timing(5)>0;
        string input=timed&&Quality>=0?Ms(DX.timing(2)):"—";
        return "输入 "+input+"    复制等待 "+(FreshBridge()?Ms(DX.bridgeStats(3)):"—");
    }
    void UpdateHud(){
        if(!hud){
            var root=new GameObject("FrameWeave Monitor",typeof(RectTransform),typeof(Canvas));
            DontDestroyOnLoad(root);hud=(RectTransform)root.transform;
            var layer=root.GetComponent<Canvas>();layer.renderMode=RenderMode.ScreenSpaceOverlay;layer.sortingOrder=31999;
            var bg=Fill(hud,"Telemetry",0,0,320,225,Ink);
            bg.color=new Color(.075f,.07f,.06f,.91f);bg.raycastTarget=false;
            var save=body;
            try{
                body=bg.rectTransform;
                hudTop=Label("",14,8,292,28,17,Paper,true,literal:true,control:true);
                hudLows=Label("",14,38,292,22,13,Soft,literal:true);
                hudChart=Graph(body,14,68,292,37);
                hudBoard=Label("",14,110,292,24,14,Green,literal:true);
                hudStatus=Label("",14,137,292,26,13,Soft,literal:true);
                hudTiming=Label("",14,164,292,24,13,Soft,literal:true);
                hudFlip=Label("",14,190,292,24,13,Green,literal:true);
            }finally{body=save;}
        }
        var rect=(RectTransform)hud.GetChild(0);
        rect.anchorMin=rect.anchorMax=rect.pivot=new Vector2(1,1);
        rect.anchoredPosition=new Vector2(-12,-12);
        float z=Mathf.Min(scale.Value,(Screen.width-24)/320f,(Screen.height-24)/225f);
        rect.localScale=new Vector3(z,z,1);
        SetReadout(hudTop,"基础 "+Num(stats.Live)+" FPS     "+(collecting?FgReading():sampleState));
        SetReadout(hudLows,"1% Low  "+Num(stats.Low)+"    P95  "+Num(stats.P95)+"    P99  "+Num(stats.P99)+" ms");
        SetReadout(hudBoard,board.Summary);
        SetReadout(hudStatus,trace.Last.Rate>0?"上次实测  "+Num(trace.Last.Rate)+" FPS    "+trace.Last.Ratio.ToString("F2")+"×":TraceBusy?trace.Last.Message:
            "基础帧时间   "+(stats.Live>0?Num(1000/stats.Live):"—")+" ms      样本 "+stats.Count);
        SetReadout(hudTiming,HudTiming());
        SetReadout(hudFlip,FlipAndUi());
        hudChart.SetVerticesDirty();
    }
    void DrawMonitorControls(){
        bool ok=ready&&!dx12;
        Key("Summary","帧率总览",36,133,113,34,delegate{monitorView=0;Draw();},monitorView==0,ok);
        Key("Stages","阶段耗时",156,133,113,34,delegate{monitorView=1;Draw();},monitorView==1,profiling&&DX.lean);
        Key("PresentDetails","呈现明细",276,133,113,34,delegate{monitorView=2;Draw();},monitorView==2,profiling&&DX.bridgeStats!=null&&DX.lean);
        Key("Overlay",showHud?"浮窗  开":"浮窗  关",414,133,122,34,delegate{showHud=!showHud;Draw();},showHud,ok);
        Key("Profile",profiling?"停止监控":"开始监控",545,133,164,34,delegate{
            monitorView=0;notice=null;
            if(profiling)StopMonitor();else StartMonitor();
            Draw();
        },!profiling,ok);
    }
    void DrawSummary(){
        Fill(body,"Timeline",36,180,673,157,Track);
        if(!profiling){
            Label(!ready||dx12?"需要桌面 DX11 和可用的图形后端":"开始监控后，关闭面板即可查看浮窗",45,204,655,45,19,Paper,true,true);
            Label("记录最近 30 秒的基础帧时间。失焦、加载和切换设置时清空样本。\n普通监控无需管理员权限，实测显示事件时单独请求授权。",45,255,655,61,15,Soft,false,true,true);
            Label("基础 FPS 取自 Unity。SL 为 Streamline 最近输出帧数。\nPresentMon 统计 Windows 显示事件，允许撕裂时可能高于刷新率。\n1% Low 至少需要 100 帧。GPU 负载和显存为整卡数据。",36,350,673,115,15,Soft,literal:true);
            return;
        }
        summaryBase=Label("",50,188,320,34,19,Paper,true,literal:true,control:true);
        summaryState=Label("",375,188,318,34,14,Green,true,literal:true,control:true);
        summaryState.alignment=TextAnchor.MiddleRight;
        chart=Graph(body,50,232,644,56);
        summaryLow=Label("",50,296,285,30,14,Soft,literal:true);
        summaryHigh=Label("",341,296,353,30,14,Soft,literal:true);
        summaryHigh.alignment=TextAnchor.MiddleRight;
        summaryBoard=Label("",36,342,340,27,14,Green,true,literal:true);
        summaryTime=Label("",382,342,327,27,14,Soft,literal:true);
        summaryTime.alignment=TextAnchor.MiddleRight;
        summaryTrace=Label("",36,372,673,26,15,Paper,true,literal:true);
        summaryTip=Label("",36,400,673,29,14,Soft,literal:true);
        Key("Trace","实测 30 秒 · 需授权",36,453,213,37,BeginTrace,false,true,14);
        Key("RestartSample","重置样本",257,453,126,37,delegate{InvalidateSample("重新采样");exportMessage=null;RefreshSummary();});
        Key("ExportReport","导出报告",391,453,151,37,WriteReport,true);
        Key("ReportFolder","打开目录",550,453,159,37,OpenReports);
        summaryOutput=Label("",36,426,673,23,13,Accent,literal:true);
        RefreshSummary();
    }
    void RefreshSummary(){
        if(!profiling||!summaryBase)return;
        SetReadout(summaryBase,"基础 "+Num(stats.Live)+" FPS    "+(stats.Live>0?Num(1000/stats.Live):"—")+" ms");
        SetReadout(summaryState,sampleState+"     "+FgReading());
        SetReadout(summaryLow,"平均 "+Num(stats.Average)+"      1% Low  "+Num(stats.Low));
        SetReadout(summaryHigh,"P95  "+Num(stats.P95)+" ms      P99  "+Num(stats.P99)+" ms");
        SetReadout(summaryBoard,board.Summary);
        SetReadout(summaryTime,"有效 "+stats.Count+" 帧    "+stats.Seconds.ToString("F1")+" / 30 秒");
        SetReadout(summaryTrace,"PresentMon     "+TraceReading());
        SetReadout(summaryTip,Health());
        var r=trace.Last;
        if(exportMessage!=null&&FrameStats.Now>messageUntil)exportMessage=null;
        SetReadout(summaryOutput,exportMessage??(r.Rate>0?
            r.Mode+"    丢弃 "+r.Drop.ToString("F2")+"%    同期 "+Num(r.Seconds)+" 秒":"SL 为输出采样。实测按 Windows 显示事件计数，开启撕裂时可超过刷新率。"));
        chart.SetVerticesDirty();
    }
    void BeginTrace(){
        if(TraceBusy)return;
        exportMessage=null;
        trace=new DisplayTrace();
        trace.Start(Path.GetDirectoryName(Info.Location),GetCurrentProcessId());
        RefreshSummary();
    }
    static string ReportDir {get{return Path.Combine(Path.Combine(Paths.GameRootPath,"BepInEx"),"FrameWeaveReports");}}
    void OpenReports(){
        try{
            Directory.CreateDirectory(ReportDir);
            System.Diagnostics.Process.Start("explorer.exe","\""+ReportDir+"\"");
        }catch(Exception){messageUntil=FrameStats.Now+5*FrameStats.Hz;exportMessage="打开失败，请查看 BepInEx 下的 FrameWeaveReports。";}
    }
    void WriteReport(){
        messageUntil=FrameStats.Now+5*FrameStats.Hz;
        if(TraceBusy){exportMessage="正在实测，请稍后导出。";return;}
        if(!collecting||stats.Seconds<2){exportMessage="请保持前台，等待至少 2 秒有效样本。";return;}
        try{
            stats.Measure();
            var r=trace.Last;
            var text=new StringBuilder();
            text.AppendLine("FrameWeave "+Info.Metadata.Version+"    "+DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            text.AppendLine(gpu+"    "+SystemInfo.graphicsDeviceVersion+"    "+Screen.width+" × "+Screen.height+"    MSAA "+QualitySettings.antiAliasing);
            text.AppendLine(ApiLabel()+"    "+desktop.State);
            text.AppendLine("超分 "+(!srOn.Value?"关闭":NativeDetail?"原生细节":SrLabel()+" "+new[]{"性能","均衡","质量","超级性能","超高质量","原生 AA"}[Quality]+(session.Sr==0?" 模型 "+Routes.Models[session.Model]:""))+
                "    RCAS "+Strength.ToString("F1")+"    NR "+new[]{"关闭","NVIDIA","AMD"}[session.Adapter]+(session.Adapter==0?"":"    计算比例 "+session.Nr["WorkingScale"]+"%"));
            text.AppendLine("帧生成 "+(session.EnableFg?Routes.Engines[session.Fg]+(Dlssg?" "+Routes.Frames[session.Preset]:""):"关闭")+"    "+FgReading()+"    "+FlipAndUi());
            text.AppendLine("采样 "+stats.Count+" 个基础帧间隔    "+Num(stats.Seconds)+" 秒    "+(assets.Partial?"加载检测不完整":"已检查场景、贴图与资源队列"));
            text.AppendLine("平均 "+Num(stats.Average)+" FPS    1% Low "+Num(stats.Low)+" FPS    P95 "+Num(stats.P95)+" ms    P99 "+Num(stats.P99)+" ms    最长 "+Num(stats.Peak)+" ms");
            text.AppendLine("整卡快照    "+board.Summary);
            text.AppendLine("PresentMon    "+TraceReading());
            if(r.Rate>0)text.AppendLine("实测区间 "+Num(r.Seconds)+" 秒    "+r.Mode+"    丢弃 "+r.Drop.ToString("F2")+"%    显示间隔 P99 "+Num(r.P99)+" ms");
            text.AppendLine("SL 是 Streamline 输出采样。Windows 显示事件率可超过物理刷新率。");
            if(DX.lean&&Active&&DX.timing(5)>0){
                text.AppendLine("GPU 平滑耗时    每 4 帧采一次    "+DX.timing(5)+" 次");
                string[] labels={"深度与运动矢量","画面准备","DX11 输入处理","RCAS","输出与 UI"};
                for(int i=0;i<5;i++)text.AppendLine(labels[i]+"    "+((Quality<0&&(i==0||i==2)||i==3&&Strength<=0)?"跳过":Ms(DX.timing(i))));
            }else text.AppendLine("GPU 阶段计时不可用或未经过插件。");
            if(FreshBridge()){
                var b=DX.bridgeStats;
                text.AppendLine("CPU 最近 60 次    桥接 "+Ms(b(1))+"    Present "+Ms(b(2))+"    复制等待 "+Ms(b(3))+"    等待 "+b(4)+" 次    失败 "+b(6)+" 次");
                if(b(14)==60)text.AppendLine("交换链 "+Ms(b(11))+"    生成提交 "+Ms(b(10))+"    Reflex "+Ms(b(12))+"    限帧 "+Ms(b(13)));
            }else text.AppendLine("无可用桥接数据。");
            text.AppendLine("CPU 与 GPU 阶段可能重叠。DLSS-G 内部推理耗时不可单独测量。");
            text.AppendLine("提示    "+Health());
            text.AppendLine("基础帧间隔（毫秒，按时间顺序）");
            for(int i=0;i<stats.Count;i++)text.AppendLine(((stats.At(i+1)-stats.At(i))*1000.0/FrameStats.Hz).ToString("F4",CultureInfo.InvariantCulture));
            Directory.CreateDirectory(ReportDir);
            string name="FrameWeave-"+DateTime.Now.ToString("yyyyMMdd-HHmmss-fff")+".txt";
            using(var f=new FileStream(Path.Combine(ReportDir,name),FileMode.CreateNew,FileAccess.Write))
            using(var writer=new StreamWriter(f,new UTF8Encoding(true)))writer.Write(text);
            exportMessage="已导出到 BepInEx / FrameWeaveReports / "+name;
        }catch(Exception e){exportMessage="导出失败，请检查目录写入权限。";Logger.LogWarning(e.Message);}
        RefreshSummary();
    }
}
