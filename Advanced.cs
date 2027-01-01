using System;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

public sealed class WeaveSlider : MonoBehaviour,IPointerDownHandler,IDragHandler,IPointerUpHandler {
    internal Action<float> updateValue;
    internal Action finish;
    public void OnDrag(PointerEventData e){
        Vector2 p;
        var r=(RectTransform)transform;
        if(RectTransformUtility.ScreenPointToLocalPointInRectangle(r,e.position,e.pressEventCamera,out p))
            updateValue(Mathf.Clamp01((p.x-7)/(r.rect.width-14)));
    }
    public void OnPointerDown(PointerEventData e){OnDrag(e);}
    public void OnPointerUp(PointerEventData e){finish();}
}

public sealed partial class FrameWeave{
    int tab;
    static readonly string[] tabs={"图像设置","DLSS 5 风格","皮肤与环境","光影与色彩","性能与模型","渲染相机","快捷键","性能监控","呈现优化"};
    static readonly string[] styles={"写实","动漫","电影","仿旧版"};
    static readonly string[] tips={
        "写实   自然光照，保留皮肤纹理，减少肤色偏移。",
        "动漫   减弱细碎纹理和面部起伏，保留色块与线条。属于风格调校。",
        "电影   加强局部明暗与色彩变化，适当压低高光边缘。",
        "仿旧版   使用当前模型，混合 60%。要运行 VamDlssNr 请在神经渲染中选「旧版 NR」。"
    };
    Neural N {get{return IsLegacyPage?draft.Legacy:draft.Nr;}}
    void DrawAdvanced(){
        DrawPageHeader();
        var root=body;
        if((!nrHelp&&Section==3&&(IsLegacyPage||tab==4))||tab==7)DrawPage();
        else{
            // Original preset and camera controls use a 746-unit grid.
            float scale=Section==3?1.09f:1.135f;
            body=Box(root,"PageContent",645-373*scale,(Section==3?194:142)-120*scale,746,510);
            body.localScale=new Vector3(scale,scale,1);
            try{DrawPage();}finally{body=root;}
        }
        if(nrHelp){
            Label("按 Esc 返回当前页，查看说明不会修改设置。",239,643,610,40,16,Soft,control:true);
            Key("HelpBack","返回设置",894,643,156,40,delegate{nrHelp=false;Draw();},true);
            return;
        }
        string hint=tab==SystemTab?"界面设置自动保存。":tab==PresentationTab?"呈现选项即时保存，仅作用于桌面 DX11。":tab==7?"仅本次运行有效。关闭面板后继续采样，停止监控后清空。":tab==ShortcutTab?"快捷键在本页单独保存，下方按钮管理图形设置。":tab==5?"相机选择立即生效，失效后自动跟随。":tab==0?"锐化、抖动、曝光和缩放即时生效。":draft.Adapter==0?"NR 已关闭，可使用上方开关开启。":
            draft.Adapter==3?"旧版风格实时预览，应用并保存可保留设置。":liveNr&&draft.Adapter==1?(tab==4?(DX.nrV2?"模型、次数和比例实时预览，处理顺序和重建方法需重启。":"本页参数保存后重启生效。"):"风格、皮肤和光影参数实时预览，重新读取可还原。"):"神经渲染参数需保存后重启 VaM。";
        Footer(hint);
    }
    void DrawPage(){
        if(nrHelp){DrawNrHelp();return;}
        if(tab==SystemTab){SystemOptions();return;}
        if(IsLegacyPage&&tab>=1&&tab<=4){LegacyOptions();return;}
        if(tab==0)ImageOptions();
        if(tab==1)StyleOptions();
        if(tab==2)SkinOptions();
        if(tab==3)ColourOptions();
        if(tab==4)WorkOptions();
        if(tab==5)CameraOptions();
        if(tab==ShortcutTab)ShortcutOptions();
        if(tab==7)PerfOptions();
        if(tab==PresentationTab)PresentationOptions();
    }
    Text camMode,camName,camStats,camInputs,camChoices;
    void PickView(int step){
        if(step==0)manualCamera=null;
        else if(views.Count>0){
            int index=manualCamera?views.IndexOf(manualCamera):views.IndexOf(outputCamera);
            manualCamera=views[(Mathf.Max(index,0)+step+views.Count)%views.Count];
        }
        cameraRefresh=true;
        RefreshCameraPage();
    }
    readonly Text[] perfValues=new Text[12];
    Text perfLeft,perfRight;
    bool presentDetails;
    void PerfOptions(){
        DrawMonitorControls();
        if(!profiling||monitorView==0){DrawSummary();return;}
        if(monitorView==3){DrawRecords();return;}
        Surface("Timings",241,142,808,448);
        var root=body;
        body=Box(root,"TimingColumns",221,-29,746,510);body.localScale=new Vector3(1.135f,1.135f,1);
        try{DrawTimingColumns();}finally{body=root;}
    }
    void DrawTimingColumns(){
        presentDetails=monitorView==2;
        Fill(body,"TimeRows",35,179,676,238,Track);
        if(DX.lean&&ready){
            Fill(body,"PerfDivider",355,192,1,212,FieldBg,false).raycastTarget=false;
            perfLeft=PerfColumn(0,49,292,presentDetails?"CPU · 呈现":"GPU · 图像处理",presentDetails?
                new[]{"Present 总耗时","目标倍率","呈现失败","交换链记录","基础帧提交间隔","最长间隔"}:
                new[]{"深度与运动矢量","画面准备","DX11 输入处理","RCAS 锐化","输出与 UI 采集","有效样本"});
            perfRight=PerfColumn(6,371,324,presentDetails?"CPU · 调用明细":"CPU · 桥接与呈现",presentDetails?
                new[]{"交换链调用","帧生成提交","Reflex 休眠","休眠调用","限帧等待"}:
                new[]{"桥接提交","Present","复制槽等待","基础帧提交间隔","最长间隔","游戏缓冲 / 失败次数"});
            RefreshPerf();
        }
        Label(presentDetails?
            "各项均为 60 次基础帧提交的 CPU 平均耗时，明细已计入 Present 总耗时。\n交换链调用包含 GPU 和队列等待，无法单独测出插帧推理耗时。":
            "GPU 每 4 帧采一次，显示平滑均值。CPU 统计最近一组 60 次基础帧提交。\n提交等待与 GPU 可能重叠。DLSS-G 内部推理和生成帧间隔不在 GPU 计时内。",38,430,670,63,14,Soft,literal:true);
    }
    Text PerfColumn(int start,int x,int width,string title,string[] names){
        Label(title,x,185,135,30,15,Green,true,literal:true);
        var state=Label("",x+133,185,width-133,30,13,Soft,literal:true);
        state.alignment=TextAnchor.MiddleRight;
        for(int i=0;i<names.Length;i++){
            int y=217+i*32;
            Label(names[i],x,y,140,31,14,Soft,literal:true);
            var value=Label("—",x+142,y,width-142,31,15,Paper,literal:true);
            value.alignment=TextAnchor.MiddleRight;
            value.resizeTextForBestFit=false;
            value.horizontalOverflow=HorizontalWrapMode.Overflow;
            perfValues[start+i]=value;
        }
        return state;
    }
    static string Ms(int us){return (us*.001).ToString("F3",System.Globalization.CultureInfo.InvariantCulture)+" ms";}
    void PerfValue(int i,string value){
        if(perfValues[i].text!=value)perfValues[i].text=value;
    }
    void ClearPerf(int start,int end){
        for(int i=start;i<end;i++)PerfValue(i,"—");
    }
    void RefreshPerf(){
        if(!profiling||monitorView==0||monitorView==3){RefreshSummary();return;}
        if(!DX.lean||!ready)return;
        if(!collecting){
            perfLeft.text="";perfRight.text=sampleState;
            ClearPerf(0,presentDetails?11:12);return;
        }
        var g=DX.timing;var b=DX.bridgeStats;
        if(!presentDetails){
            int samples=g(5);
            if(!Active||!capture||!capture.Recent||samples<=0){
                perfLeft.text=!Active?"相机直出":"等待 GPU 时间戳";
                ClearPerf(0,6);
            }else{
                perfLeft.text="";
                PerfValue(0,Quality<0?"跳过":Ms(g(0)));
                PerfValue(1,Ms(g(1)));
                PerfValue(2,Quality<0?"跳过":Ms(g(2)));
                PerfValue(3,Strength>0?Ms(g(3)):"跳过");
                PerfValue(4,Ms(g(4)));
                PerfValue(5,samples.ToString());
            }
        }
        int rate=FreshBridge()?b(0):0;
        bool focused=Foreground();
        if(!focused||rate<=0||(presentDetails&&b(14)<0)){
            if(presentDetails)perfLeft.text="";
            perfRight.text=!focused?"窗口失焦，插帧可能暂停":b==null||presentDetails&&b(14)<0?
                "请更新图形后端":presentDetails?"等待有效桥接样本":"暂无桥接样本";
            ClearPerf(presentDetails?0:6,presentDetails?11:12);
            return;
        }
        if(presentDetails){
            int hits=b(14),sleeps=b(15);
            perfLeft.text="";
            PerfValue(0,Ms(b(2)));
            PerfValue(1,rate+"×");
            PerfValue(2,b(6)+" 次");
            PerfValue(3,hits+" / 60");
            PerfValue(4,Ms(b(7)));
            PerfValue(5,Ms(b(8)));
            perfRight.text=hits==60?"":"本组记录不完整";
            if(hits!=60){ClearPerf(6,11);return;}
            PerfValue(6,Ms(b(11)));
            PerfValue(7,rate>1?Ms(b(10)):"已暂停");
            PerfValue(8,sleeps>0?Ms(b(12)):"未调用");
            PerfValue(9,sleeps+" 次");
            PerfValue(10,Ms(b(13)));
        }else{
            perfRight.text="目标 "+rate+"×  ·  "+(session.EnableFg&&Dlssg?"最近输出 "+DX.fw_count(5)+" 帧":"DLSS 插帧已关");
            PerfValue(6,Ms(b(1)));
            PerfValue(7,Ms(b(2)));
            PerfValue(8,Ms(b(3))+"  /  "+b(4)+" 次");
            PerfValue(9,Ms(b(7)));
            PerfValue(10,Ms(b(8)));
            PerfValue(11,b(5)+"  /  "+b(6)+" 次");
        }
    }
    void CameraOptions(){
        Label("桌面输出相机",36,139,260,32,17,Paper,true);
        camMode=Label("",312,139,397,32,15,Green,true,literal:true);
        camMode.alignment=TextAnchor.MiddleRight;
        Fill(body,"CameraInfo",36,186,673,140,Track);
        camName=Label("",52,195,637,36,17,Paper,true,literal:true);
        camStats=Label("",52,240,637,30,15,Soft,literal:true);
        camInputs=Label("",52,282,637,30,15,Soft,literal:true);
        camChoices=Label("",36,337,672,32,15,Paper,literal:true);
        Key("CameraPrev","上一台",36,381,162,38,delegate{PickView(-1);},false,!dx12);
        Key("CameraNext","下一台",206,381,162,38,delegate{PickView(1);},false,!dx12);
        Key("CameraScan","重新检测",376,381,162,38,delegate{cameraRefresh=true;});
        Key("CameraAuto","恢复自动选择",546,381,163,38,delegate{PickView(0);},false,!dx12);
        Label(dx12?"运镜跟随仅支持桌面 DX11。":"自动跟随 VaM 桌面和 MMD 运镜。手动选择仅在当前相机有效时保留。\n预览纹理、镜面和界面相机不参与自动选择。",36,437,673,58,14,Soft);
        RefreshCameraPage();
    }
    void RefreshCameraPage(){
        if(!camMode)return;
        camMode.text=dx12?"DX12 · 默认相机":manualCamera?"手动选择":"自动跟随";
        bool valid=HasSource;
        camName.text=valid?"取景   "+ShortName(sourceCamera.name,28):"等待桌面输出相机";
        camStats.text=valid?"输出   "+ShortName(outputCamera.name,22)+"     "+Screen.width+" × "+Screen.height+
            "     视野 "+sourceCamera.fieldOfView.ToString("F1")+"°":"等待画面";
        camInputs.text=valid&&!Active?"原生直出 · 未采集画面":valid&&CaptureReady?capture.InputInfo:"未采样";
        camChoices.text=dx12?"仅使用 MonitorRig":"可用相机   "+views.Count+" 台"+(outputCamera?"       当前   "+ShortName(outputCamera.name,22):"");
    }
    void ImageOptions(){
        Label("RCAS 锐化",36,135,151,34,17,Paper,true,control:true);
        if(!dx12){
            Label("超分关闭时也锐化",201,135,135,34,14,Soft,control:true);
            Select("NativeRCAS",new[]{"关","开"},nativeRcas.Value?1:0,375,135,107,delegate(int i){nativeRcas.Value=i==1;Persist();},true,1);
            Label(NativeDetail?"细节档暂停":Strength>0?"运行中":"未启用",493,135,142,34,14,Soft,false,true);
        }
        Switch("RCAS",134,rcas.Value,delegate{rcas.Value=!rcas.Value;Persist();});
        Label("强度",36,182,90,34,15,Soft,control:true);
        if(power.Value!=3)ResetKey("Gain",134,182,delegate{power.Value=3;Persist();},true);
        StepKey("GainMinus",false,170,182,36,delegate{Change(delegate{power.Value--;Persist();});},power.Value>1);
        var slider=Fill(body,"Gain",214,182,355,34,Card,false);
        Fill(slider.transform,"Track",7,15,341,5,Line).sprite=Rounded(2);
        var filled=Fill(slider.transform,"Level",7,15,1,5,Accent);
        filled.sprite=Rounded(2);
        var knob=Fill(slider.transform,"Point",0,9,16,16,Accent,false);knob.sprite=Pill();
        Disc(knob.transform,"Gap",1,1,14,Track);Disc(knob.transform,"Core",2,2,12,Accent);
        var value=Label("",628,182,81,34,15,Paper,false,true,true);
        Action refresh=delegate{
            float x=(power.Value-1)*341f/9;
            filled.rectTransform.sizeDelta=new Vector2(x,5);
            knob.rectTransform.anchoredPosition=new Vector2(x-1,-9);
            value.text=power.Value*10+"%";
        };
        refresh();
        StepKey("GainPlus",true,580,182,36,delegate{Change(delegate{power.Value++;Persist();});},power.Value<10);
        var drag=slider.gameObject.AddComponent<WeaveSlider>();
        drag.updateValue=delegate(float t){power.Value=1+Mathf.RoundToInt(9*t);refresh();};
        drag.finish=delegate{Change(Persist);};
        Label("采样抖动",36,233,96,34,15,Soft,control:true);
        Select("Jitter",new[]{"关","开"},jitter.Value?1:0,170,233,98,delegate(int i){jitter.Value=i==1;Persist();},true,1);
        Label("自动曝光",283,233,68,34,15,Soft,control:true);
        Select("AutoExp",new[]{"关","开"},exposure.Value?1:0,390,233,98,delegate(int i){exposure.Value=i==1;Persist();},true,1);
        Label("缩放",506,233,58,34,15,Soft,control:true);
        StepKey("Minus",false,570,233,40,delegate{Zoom(-.125f);});
        Label(Mathf.RoundToInt(scale.Value*100)+"%",612,233,55,34,13,Paper,false,true);
        StepKey("Plus",true,669,233,40,delegate{Zoom(.125f);});
        Fill(body,"Line",36,286,673,1,FieldBg,false);
        Label("DLSS 5 神经渲染",36,300,270,35,17,Paper,true,control:true);
        Label(liveNr&&draft.Adapter!=2?"NVIDIA 开关实时生效":"第三方适配    /    需重启",406,300,303,35,14,Soft,control:true).alignment=TextAnchor.MiddleRight;
        Label("适配器",36,350,96,34,15,Soft,control:true);
        Select("Adapter",new[]{"关闭","NVIDIA · 实验","AMD · 实验","旧版 NR"},draft.Adapter,170,350,539,delegate(int i){ChooseAdapter(i);});
        Label(draft.Adapter==3?"VamDlssNr 1.0.3  ·  可独立运行。在「性能与模型」选择超分前或超分后。":
            draft.Adapter==2?"Radeon 未实测。仅映射基础风格、整体强度、局部结构与颜色混合。":
            Independent&&(!srOn.Value||NativeDetail)?"可在原生画面上单独运行 NVIDIA 神经渲染。建议采用 40% 或 50% 单次处理。":"建议超分后 40% 或 50% 单次处理。超分前曾出现设备丢失。",36,397,670,40,14,Accent);
        Key("GoStyle","调整风格",36,448,202,38,delegate{Navigate(1);});
        Label("›",207,448,24,38,21,Soft,false,true,true);
        Label(IsLegacyPage?"旧版和新版参数分别保存，切换后不会相互覆盖。":"风格预设不会自动开启神经渲染或改动锐化。",263,448,441,38,14,Soft,control:true);
    }
    static readonly string[] regionNames={"场景","头部与头发","躯干","四肢","私密部位","服装"};
    int regionIndex=1;
    int Region {get{return regionIndex;}}
    string NrTiming(string id){
        if(draft.Adapter==0)return "";
        if(draft.Adapter==2||!liveNr)return RestartText;
        if(!IsLegacyPage&&(id=="RunBeforeSR"||id=="Transfer"||!DX.nrV2&&(id=="Preset"||id=="WorkingScale"||id=="Passes")))return RestartText;
        return LiveText;
    }
    void NrCaption(string id,string title,int x,int y,bool enabled=true){
        Label(title,x,y,125,34,15,enabled?Paper:Dim,control:true);
        if(enabled)Timing(NrTiming(id),x+title.Length*15+9,y+7);
    }
    void NrLine(string id,int cy,string[] labels,int first=0){
        var f=N.Find(id);
        NrCaption(id,f.Title,261,cy-17);
        if(id=="RunBeforeSR"||id=="NRBeforeDLSS")OrderPicker(627,cy-19,361);
        else Strip(id,labels,N[id]-first,627,cy-19,361,delegate(int i){N[id]=i+first;});
        if(N[id]!=f.Default)ResetKey(id,1000,cy-17,delegate{N[id]=f.Default;},true);
    }
    void RegionToggle(int x,int center){
        Switch("ControlMask",center-18,N["ControlMask"]==1,delegate{N["ControlMask"]=1-N["ControlMask"];},x+43);
    }
    void LegacyRegions(){
        bool enabled=N["ControlMask"]==1;
        Surface("RegionTop",241,194,808,115);
        Label("分区控制",261,206,68,34,15,Paper,control:true);RegionToggle(330,223);
        Label("各分区系数与全局值相乘",695,206,334,34,13,Dim).alignment=TextAnchor.MiddleRight;
        Rule(261,251,768);
        TuneBar("Softness",261,263,426,458,897,90,enabled);
        Surface("Regions",241,321,184,279);
        Surface("Zone",439,321,610,279);
        for(int i=0;i<6;i++){
            int k=(i+1)%6,y=331+i*44;
            var row=ButtonBase("Region"+k,251,y,164,39,delegate{regionIndex=k;Draw();},false,true,true);
            row.color=ColorOf(k==Region?Tint:Card);
            Label(regionNames[k],263,y,124,39,14,k==Region?Accent:Soft,control:true);
            Glyph(9,388,y+12,15,k==Region?Accent:Soft);
        }
        Label(regionNames[Region],459,332,178,36,17,Paper,true,control:true);
        Badge("",931,337,98);mixReadout=Label("",931,337,98,26,13,Accent,false,true,true);UpdateMix();
        Rule(459,378,570);
        for(int i=0;i<3;i++){
            int y=390+56*i;
            if(i>0)Rule(459,y-11,570);
            TuneBar(Routes.Regions[Region]+Routes.Channels[i],459,y,607,298,912,83,enabled,new[]{"强度","色调","结构"}[i]);
        }
    }
    void LegacyOptions(){
        if(tab==2||tab==3){LegacyRegions();return;}
        Surface("Legacy",241,194,808,tab==4?238:300);
        if(tab==4){
            Label("模型来源",261,205,180,38,15,Paper);
            Label("VamDlssNr 1.0.3   ·   nvngx_dlssnr.dll",630,205,356,38,15,Soft).alignment=TextAnchor.MiddleRight;
            Rule(261,253,768);
            NrLine("NRBeforeDLSS",283,null);
            Rule(261,313,768);
            NrLine("Passes",343,passes,1);
            Rule(261,373,768);
            Label("计算尺寸",261,385,156,35,15,Paper);
            Label(UnityEngine.XR.XRSettings.enabled?"VR 按每眼原生尺寸处理。":!srOn.Value||NativeDetail?"当前按原生分辨率处理。":N["NRBeforeDLSS"]!=0?"内部渲染尺寸    ·    旧版 NR → 超分 → 锐化":"输出尺寸    ·    超分 → 旧版 NR → 锐化",447,385,540,35,14,Soft).alignment=TextAnchor.MiddleRight;
            Surface("LegacyVr",241,508,808,92);
            VrRow(261,516,768);
            Label("仅双宽立体画面。沿用旧版风格和分区，独立于桌面 NR 开关。",261,556,760,33,14,Soft);
            Key("LegacyStyle","调整旧版风格",241,458,166,39,delegate{Navigate(1);});
            Label("每次处理有独立的历史帧和显存开销，建议先试 1 次。",428,458,607,39,14,Soft);
            return;
        }
        for(int i=0;i<4;i++)Rule(261,254+i*60,768);
        NrLine("Style",224,looks);
        TuneBar("Intensity",261,267,426,458,897,90);
        TuneBar("LocalTone",261,327,426,458,897,90);
        TuneBar("LocalStructure",261,387,426,458,897,90);
        NrLine("Passes",464,passes,1);
        Surface("LegacyActions",241,506,808,66);
        Label("VamDlssNr 1.0.3   ·   旧版神经渲染",261,520,355,38,14,Soft);
        Key("LegacyDefault","出厂设置",712,520,132,38,delegate{Change(delegate{draft.Legacy=Routes.LegacyDefaults();});});
        Key("LegacyConfig","读取旧版配置",854,520,175,38,delegate{Change(delegate{
            var file=System.IO.Path.Combine(BepInEx.Paths.ConfigPath,"uncleburrito.vamdlssnr.cfg");
            if(!System.IO.File.Exists(file))throw new System.IO.IOException("未找到旧版配置文件");
            draft.Legacy=Routes.ImportLegacy(new Ini(System.IO.File.ReadAllText(file)));
            notice="已读取旧版风格、处理顺序、次数和全部分区参数";
        });});
    }
    void TuneBar(string id,int x,int y,int start,int width,int number,int fieldWidth,bool enabled=true,string label=null,bool slim=false){
        var f=N.Find(id);int lower=Math.Max(0,f.Min);
        NrCaption(id,label??f.Title,x,y,enabled);
        if(enabled&&N[id]!=f.Default)ResetKey(id,number+fieldWidth+5,y,delegate{N[id]=f.Default;},true);
        var val=Numeric(id,number,y,fieldWidth,enabled);
        var hit=Fill(body,id,start-7,y+(slim?31:1),width+14,32,Card,false);
        hit.color=Color.clear;
        var track=Fill(hit.transform,"Track",7,14,width,5,Line);
        track.sprite=Rounded(2);track.raycastTarget=false;
        var fill=Fill(hit.transform,"Value",7,14,1,5,enabled?Accent:Dim);
        fill.sprite=Rounded(2);fill.raycastTarget=false;
        var knob=Fill(hit.transform,"Handle",0,8,16,16,enabled?Accent:Dim,false);
        knob.sprite=Pill();knob.raycastTarget=false;
        Disc(knob.transform,"Gap",1,1,14,Track);
        Disc(knob.transform,"Point",2,2,12,enabled?Accent:Dim);
        Action refresh=delegate{
            float v=width*(float)Mathf.Max(N[id]-lower,0)/(f.Max-lower);
            fill.rectTransform.sizeDelta=new Vector2(v,5);
            knob.rectTransform.anchoredPosition=new Vector2(v-1,-8);
            val.text=ValueText(id);UpdateMix();
            if(id=="WorkingScale")UpdateWorkSize();
        };
        refresh();
        if(!enabled)return;
        var s=hit.gameObject.AddComponent<WeaveSlider>();
        s.updateValue=delegate(float t){N[id]=lower+Mathf.RoundToInt(t*(f.Max-lower));refresh();if(id!="WorkingScale")PreviewNr();};
        s.finish=delegate{Change(delegate{});};
    }
    void Row(string id,int y,string[] labels,int first=0){
        var f=N.Find(id);
        Label(f.Title,36,y,96,34,15,Paper,control:true);
        Select(id,labels,N[id]-first,170,y,539,delegate(int i){N[id]=first+i;if(id=="SkinProtection"&&i==0)N["ShowSkinMask"]=0;},true,f.Default-first);
    }
    void Bar(string id,int y,bool enabled=true){
        TuneBar(id,36,y,192,394,598,78,enabled);
    }
    void StyleOptions(){
        Label(nrPage==1?"自定义预设":nrPage==2?"原图与渲染对比":"风格调节",36,132,630,34,16,Paper,true);
        if(nrPage==1){DrawSlots();return;}
        if(nrPage==2){DrawCompare();return;}
        int look=N.Look();
        Label("推荐预设",36,179,110,34,15,Paper,true,control:true);
        for(int i=0;i<styles.Length;i++){
            int k=i;
            Key("Look"+i,styles[i],170+100*i,179,94,34,delegate{Change(delegate{N.Apply(k);});},look==i);
        }
        Key("DefaultLook","重置全部 NR",576,179,133,34,delegate{Change(delegate{draft.Nr=new Neural();notice="已重置全部神经渲染参数";});});
        Label(look<0?"自定义    拖动滑块，或点击数值输入。皮肤结构可复位为跟随局部结构。":tips[look],36,216,671,32,14,Accent);
        Row("Style",254,new[]{"标准","自然","电影"});
        Bar("Intensity",299);Bar("LocalTone",342);Bar("LocalStructure",385);Bar("SkinStructure",428);
        Label("整体强度控制模型编辑幅度。「光影与色彩」可以单独调整最终混合量。",36,464,670,36,14,Soft);
    }
    void SkinOptions(){
        Row("AutoMask",136,new[]{"关","开"});
        Row("SkinProtection",182,new[]{"关","开"});
        bool on=N["SkinProtection"]==1;
        if(on)Row("ShowSkinMask",228,new[]{"正常画面","预览肤色范围"});
        else Label("开启肤色保护后，可独立控制两类区域的混合强度。",36,228,675,34,14,Accent);
        Bar("SkinDetail",272,on);Bar("SkinColour",316,on);Bar("EnvironmentDetail",360,on);Bar("EnvironmentColour",404,on);
        Label("自动蒙版由模型处理。肤色保护按颜色选区，暖色物体也可能被选中。",36,449,673,45,14,Soft);
    }
    void ColourOptions(){
        Bar("TransferStrength",136);Bar("ColourStrength",180);Bar("WhitePointScale",224);Bar("MaxRatio",268);
        Bar("HaloSuppression",312);Bar("HaloBrightSuppression",356);
        Row("HaloRadius",406,new[]{"1 像素","2 像素","3 像素","4 像素"},1);
        Label("颜色混合降为 0 可保留原色。边缘抑制过高可能削弱真实阴影。",36,454,673,40,14,Soft);
    }
    Text workSize;
    void UpdateWorkSize(){
        if(!workSize)return;
        int q=N["RunBeforeSR"]==1&&srOn.Value?Quality:-1;
        float fraction=N["WorkingScale"]*.01f;
        workSize.text=Mathf.RoundToInt(WeaveCamera.RenderSize(Screen.width,q)*fraction)+" × "+Mathf.RoundToInt(WeaveCamera.RenderSize(Screen.height,q)*fraction);
    }
    void WorkOptions(){
        Surface("Work",241,194,808,298);
        for(int j=0;j<4;j++)Rule(261,255+j*60,768);
        NrLine("Preset",225,modelNames,25);NrLine("RunBeforeSR",285,null);NrLine("Passes",345,passes,1);
        TuneBar("WorkingScale",261,386,426,458,897,90);
        NrCaption("Transfer","重建方法",261,444);
        int[] codes={0,1,3,5};
        Strip("Transfer",new[]{"经典","残差匹配","光照与颜色","边缘感知"},Array.IndexOf(codes,N["Transfer"]),627,441,361,delegate(int i){N["Transfer"]=codes[i];});
        if(N["Transfer"]!=1)ResetKey("Transfer",1000,444,delegate{N["Transfer"]=1;},true);
        Surface("WorkSize",241,504,808,66);
        Label("预计工作尺寸   ·   宽高按计算比例缩放",260,512,452,24,13,Dim);
        workSize=Label("",260,535,415,26,16,Paper,true,literal:true);UpdateWorkSize();
        Key("Fast","流畅 40%",835,518,92,38,delegate{WorkPreset(40);},false,true,14);
        Key("Balanced","均衡 50%",937,518,92,38,delegate{WorkPreset(50);},false,true,14);
        if(N["RunBeforeSR"]==1)Label("超分前处理曾出现设备丢失，建议优先使用超分后处理。",241,580,776,42,14,Accent);
    }
    void WorkPreset(int percent){
        Change(delegate{N["RunBeforeSR"]=0;N["Passes"]=1;N["WorkingScale"]=percent;});
    }
    void Zoom(float d){scale.Value=Mathf.Clamp(scale.Value+d,.75f,2.5f);scaler.scaleFactor=scale.Value;Persist();Draw();}
}
