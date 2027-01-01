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
    internal bool miniature;
    internal Color32 stroke;
    protected override void OnPopulateMesh(VertexHelper mesh){
        mesh.Clear();
        if(samples==null)return;
        Rect r=rectTransform.rect;
        float step=r.width/(samples.Length-1);
        float bottom=0,span=50;
        if(miniature){
            float hi=0,lo=float.MaxValue;
            foreach(float n in samples)if(n>=0){lo=Mathf.Min(lo,n);hi=Mathf.Max(hi,n);}
            if(lo>hi)return;
            span=Mathf.Max(hi-lo,Mathf.Max(.1f,hi*.04f))*1.4f;
            bottom=(lo+hi-span)*.5f;
        }
        Vector2 prev=Vector2.zero;bool started=false;
        for(int i=0;i<samples.Length;i++){
            float t=samples[i];if(miniature?t<0:t<=0){started=false;continue;}
            var p=new Vector2(r.xMin+step*i,r.yMin+Mathf.Clamp((t-bottom)*r.height/span,1,r.height));
            if(started){
                Vector2 v=(p-prev).normalized;
                Vector2 n=new Vector2(-v.y,v.x)*.92f;
                Color32 line=miniature?stroke:t>33.34f?new Color32(255,159,80,255):new Color32(127,216,251,255);
                Color32 area=line;area.a=40;
                Quad(mesh,new Vector2(prev.x,r.yMin),prev,p,new Vector2(p.x,r.yMin),area,true);
                Quad(mesh,prev-n,prev+n,p+n,p-n,line);
            }
            prev=p;started=true;
            if(miniature?i==samples.Length-1:t>33.34f){
                Color32 dot=miniature?stroke:new Color32(255,150,81,255);
                int idx=mesh.currentVertCount;
                mesh.AddVert(p,dot,Vector2.zero);
                for(int j=0;j<=12;j++){
                    float a=j*Mathf.PI/6;
                    mesh.AddVert(p+new Vector2(Mathf.Sin(a),Mathf.Cos(a))*2.4f,dot,Vector2.zero);
                    if(j>0)mesh.AddTriangle(idx,idx+j,idx+j+1);
                }
            }
        }
    }
    static void Quad(VertexHelper mesh,Vector2 a,Vector2 b,Vector2 c,Vector2 d,Color32 ink,bool shade=false){
        int n=mesh.currentVertCount;
        var baseColor=ink;if(shade)baseColor.a=0;
        mesh.AddVert(a,baseColor,Vector2.zero);mesh.AddVert(b,ink,Vector2.zero);
        mesh.AddVert(c,ink,Vector2.zero);mesh.AddVert(d,baseColor,Vector2.zero);
        mesh.AddTriangle(n,n+1,n+2);mesh.AddTriangle(n,n+2,n+3);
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
    Neural lastStyle,lastLegacy;
    int lastAdapter,lastBaseLimit;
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
    void RefreshBridgeSampling(){
        if(DX.bridgeStats!=null)DX.bridgeStats(collecting||paceBridge||fgBridge?-1:-2);
    }
    void StartMonitor(){
        if(!ready||dx12||profiling)return;
        if(stats==null)stats=new FrameStats();
        stats.Clear();ClearTrends();assets=new AssetWatch();board=new BoardStats();board.Start(gpu);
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
        RefreshBridgeSampling();
        if(DX.lean&&ready)GL.IssuePluginEvent(DX.render,20);
        stats.Clear();ClearTrends();sampleState="已停止";exportMessage=null;
    }
    bool SettingsChanged(){
        int cam=sourceCamera?sourceCamera.GetInstanceID():0;
        int rate=session.EnableFg?RunningRate:0;
        if(haveRoute&&lastWidth==Screen.width&&lastHeight==Screen.height&&lastCamera==cam&&
           lastMsaa==QualitySettings.antiAliasing&&lastQuality==Quality&&lastModel==session.Model&&
           lastRate==rate&&lastBaseLimit==pacing.Limit&&lastNative==NativeDetail&&lastSr==srOn.Value&&lastStrength==Strength&&
           lastExposure==Exposure&&lastJitter==Jitter&&lastUi==WantsUi&&lastAdapter==session.Adapter&&
           lastCompare==compareMode&&lastStyle==session.Nr&&lastLegacy==session.Legacy)return false;
        lastWidth=Screen.width;lastHeight=Screen.height;lastCamera=cam;lastMsaa=QualitySettings.antiAliasing;
        lastQuality=Quality;lastModel=session.Model;lastRate=rate;lastNative=NativeDetail;lastSr=srOn.Value;
        lastBaseLimit=pacing.Limit;
        lastStrength=Strength;lastExposure=Exposure;lastJitter=Jitter;lastUi=WantsUi;
        lastAdapter=session.Adapter;lastCompare=compareMode;lastStyle=session.Nr;lastLegacy=session.Legacy;haveRoute=true;
        return true;
    }
    void InvalidateSample(string state){
        if(collecting)ClearTrends();
        if(collecting||warmUntil!=0){
            stats.Clear();trace.Reset();refreshDue=0;exportMessage=null;
            collecting=false;
            RefreshBridgeSampling();
            if(DX.lean)GL.IssuePluginEvent(DX.render,20);
        }
        warmUntil=0;sampleState=state;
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
        if(originalHeld)return "原图对比";
        if(waitingFg||nrRetry)return "设置切换中";
        if(fgUnknown)return "倍率未确认";
        if(!HasSource||Active&&(!CaptureReady||!capture.Recent))return "等待输出相机";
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
                        if(DX.bridgeStats!=null){bridgeStart=DX.bridgeStats(9);RefreshBridgeSampling();}
                        if(DX.lean)GL.IssuePluginEvent(DX.render,20);
                    }
                    stats.Push(now);
                }
            }
            if(hud&&hud.gameObject.activeSelf!=(showHud&&!opened))hud.gameObject.SetActive(showHud&&!opened);
            if(now<refreshDue)return;
            refreshDue=now+FrameStats.Hz/2;
            stats.Measure();
            if(collecting){
                if(HasFgChain&&DX.outputSample!=null){
                    long time;uint presents,epoch;
                    DX.outputSample(out time,out presents,out epoch);
                    stats.MeasureOutput(time,presents,epoch);
                }
                RecordTrends();
            }
            if(TraceBusy&&!trace.Cancelled)trace.Feed(stats);
            if(!opened&&showHud)UpdateHud();
        }catch(Exception e){
            StopMonitor();notice="监控已停止，请检查日志";Logger.LogWarning(e);
            if(opened&&(!advanced||tab==7&&advanced))Draw();
        }
    }
    internal bool MeasureGpu {get{return profiling&&collecting;}}
    string FgReading(){
        if(!session.EnableFg)return "插帧已关";
        if(!Dlssg)return Routes.Engines[session.Fg]+" 目标 "+session.Rate+"×";
        string prefix=(session.XeTarget>0?"自动 ":"目标 ")+RunningRate+"×   SL ";
        if(!collecting||DX.fw_count(9)==slStart)return prefix+"—";
        return prefix+(DX.fw_count(6)!=0?"异常":DX.fw_count(5)+" 帧");
    }
    string Health(){
        if(!collecting)return sampleState+"，稳定 3 秒后重新采集。";
        if(assets.Partial)return "部分素材队列不可读，当前仅按游戏加载状态筛选。";
        if(session.EnableFg&&Dlssg&&DX.fw_count(9)!=slStart){
            if(DX.fw_count(6)!=0)return "Streamline 报告异常，请检查后端与驱动。";
            if(DX.fw_count(5)!=RunningRate)return "最近一次插帧输出未达目标，建议用实测确认。";
        }
        var result=trace.Last;
        if(result.Rate>0&&result.Drop>=2)return "显示丢弃较多，建议检查限帧、刷新率与同步设置。";
        if(result.Rate>0&&session.EnableFg&&result.Ratio<RunningRate*.9)return "实测倍率低于目标，请对照呈现模式和插帧输出。";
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
        Rule(241,126,808);
        SubTab("Summary","总览",241,82,40,monitorView==0,delegate{monitorView=0;Draw();},ok);
        SubTab("Stages","阶段耗时",300,82,69,monitorView==1,delegate{monitorView=1;Draw();},profiling&&DX.lean);
        SubTab("PresentDetails","呈现明细",389,82,69,monitorView==2,delegate{monitorView=2;Draw();},profiling&&DX.bridgeStats!=null&&DX.lean);
        SubTab("Records","采样记录",477,82,69,monitorView==3,delegate{monitorView=3;Draw();},profiling);
        Key("Overlay",showHud?"浮窗  开":"浮窗  关",791,86,108,34,delegate{showHud=!showHud;Draw();},showHud,ok,14);
        Key("Profile",profiling?"停止监控":"开始监控",914,86,135,34,delegate{
            monitorView=0;notice=null;
            if(profiling)StopMonitor();else StartMonitor();
            Draw();
        },!profiling,ok,14);
    }
    void DrawSummary(){
        DrawReadings(142);
        Surface("Timeline",241,287,808,235);
        Surface("Measured",241,534,808,91);
        if(!profiling){
            Label(!ready||dx12?"需要桌面 DX11 和可用的图形后端":"开始监控后，关闭面板即可查看浮窗",260,332,770,45,19,Paper,true,true);
            Label("记录最近 30 秒的基础帧时间。失焦、加载和切换设置时清空样本。\n普通监控无需管理员权限，实测显示事件时单独请求授权。",260,390,770,61,15,Soft,false,true,true);
            Label("基础 FPS 取自 Unity，1% Low 至少需要 100 帧。GPU 负载和显存为整卡数据。\nPresentMon 统计 Windows 显示事件，允许撕裂时可能高于刷新率。",261,546,769,66,14,Soft,literal:true);
            return;
        }
        Label("基础帧间隔",262,298,109,38,17,Paper,true,control:true);
        summaryBase=Label("",375,298,167,38,14,Ice,literal:true);
        summaryState=Label("",542,298,216,38,14,Soft,literal:true);
        summaryState.alignment=TextAnchor.MiddleRight;
        Label("最近 120 帧",781,298,112,38,14,Soft);
        Label("超过 33.3 ms",930,298,105,38,13,Accent);
        for(int i=0;i<4;i++){
            Label(new[]{"50","33.3","16.7","0"}[i],262,339+i*36,33,25,12,Dim);
            if(i==1){
                for(int j=0;j<73;j++)Fill(body,"Limit",292+j*10,387,5,1,0x87603E,false).raycastTarget=false;
            }else Rule(292,351+i*36,727);
        }
        chart=Graph(body,292,351,727,108);
        summaryLow=Label("",262,463,320,24,13,Soft,literal:true);
        summaryHigh=Label("",590,463,439,24,13,Soft,literal:true);summaryHigh.alignment=TextAnchor.MiddleRight;
        summaryBoard=Label("",262,487,413,26,13,Soft,literal:true);
        summaryTime=Label("",678,487,351,26,13,Soft,literal:true);summaryTime.alignment=TextAnchor.MiddleRight;
        Label("PresentMon",262,547,131,35,16,Paper,true,control:true);
        summaryTrace=Label("",396,547,470,35,15,Ice,true,literal:true);
        summaryTip=Label("",262,581,599,30,13,Soft,literal:true);
        Key("Trace","实测 30 秒",881,560,148,39,BeginTrace,true,true,14);
        RefreshSummary();
    }
    void DrawRecords(){
        Surface("Records",241,142,808,309);
        Label("本次监控",261,156,290,39,18,Paper,true);
        summaryTime=Label("",573,156,453,39,14,Green,literal:true);summaryTime.alignment=TextAnchor.MiddleRight;
        Rule(261,207,766);
        summaryTrace=Label("",261,223,768,35,16,Paper,true,literal:true);
        summaryOutput=Label("",261,263,768,38,14,Soft,literal:true);
        summaryLow=Label("",261,301,361,36,14,Soft,literal:true);
        summaryHigh=Label("",620,301,406,36,14,Soft,literal:true);summaryHigh.alignment=TextAnchor.MiddleRight;
        summaryTip=Label("",261,344,768,36,14,Accent,literal:true);
        Key("Trace","实测 30 秒 · 需授权",261,396,202,37,BeginTrace,true,true,14);
        Key("RestartSample","重置样本",477,396,158,37,delegate{InvalidateSample("重新采样");exportMessage=null;RefreshSummary();});
        Key("ExportReport","导出报告",650,396,180,37,WriteReport);
        Key("ReportFolder","打开目录",845,396,181,37,OpenReports);
        Label("SL 是 Streamline 输出采样。实测按 Windows 显示事件计数，开启撕裂时可超过刷新率。\n有效样本会在失焦、场景加载、切换选项或停止监控时清空，请先导出报告。",261,477,769,75,14,Soft,literal:true);
        RefreshSummary();
    }
    void RefreshSummary(){
        if(!profiling||!summaryTime)return;
        RefreshHome();
        SetReadout(summaryBase,stats.Live>0?Num(1000/stats.Live)+" ms":"— ms");
        SetReadout(summaryState,sampleState+"     "+FgReading());
        SetReadout(summaryLow,"平均 "+Num(stats.Average)+" FPS      1% Low  "+Num(stats.Low));
        SetReadout(summaryHigh,"基础 P95  "+Num(stats.P95)+" ms    P99  "+Num(stats.P99)+" ms");
        SetReadout(summaryBoard,board.Summary);
        SetReadout(summaryTime,"有效 "+stats.Count+" 帧    "+stats.Seconds.ToString("F1")+" / 30 秒");
        var r=trace.Last;
        SetReadout(summaryTrace,(monitorView==3?"PresentMon    ":"")+(r.Rate>0?"显示事件率 "+Num(r.Rate)+" /s     显示间隔 P99 "+Num(r.P99)+" ms     同期 "+r.Ratio.ToString("F2")+"×":r.Message));
        SetReadout(summaryTip,Health());
        if(exportMessage!=null&&FrameStats.Now>messageUntil)exportMessage=null;
        SetReadout(summaryOutput,exportMessage??(r.Rate>0?
            r.Mode+"    丢弃 "+r.Drop.ToString("F2")+"%    同期 "+Num(r.Seconds)+" 秒    同期基础 "+Num(r.Base)+" FPS":"尚无有效显示事件采样。"));
        if(chart)chart.SetVerticesDirty();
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
                "    RCAS "+Strength.ToString("F1")+"    NR "+new[]{"关闭","NVIDIA","AMD","VamDlssNr"}[session.Adapter]+(session.Adapter==0||session.Adapter==3?"":"    计算比例 "+session.Nr["WorkingScale"]+"%"));
            text.AppendLine("帧生成 "+(session.EnableFg?session.FgName+(session.Fg==0?" "+Routes.Frames[session.Preset]:session.XeTarget>0?" "+session.RateLabel:""):"关闭")+"    "+FgReading()+"    "+FlipAndUi());
            text.AppendLine("动态基础帧限制    "+(paceEnabled.Value?PacingStatus():"关闭"));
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
