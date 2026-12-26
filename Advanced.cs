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
    static readonly string[] styles={"写实","动漫","电影","原版"};
    static readonly string[] tips={
        "写实   自然光照，保留皮肤纹理，减少肤色偏移。",
        "动漫   减弱细碎纹理和面部起伏，保留色块与线条。属于风格调校。",
        "电影   加强局部明暗与色彩变化，适当压低高光边缘。",
        "原版   参考 VamDlssNr，标准风格、画面混合 60%。保留当前模型和计算比例。"
    };
    Neural N {get{return draft.Nr;}}
    void DrawAdvanced(){
        Fill(body,"Navigation",Left,75,Rail-10,435,Card);
        Label("画面与风格",36,79,109,24,13,Accent,true);
        Fill(body,"NavRule",32,305,106,1,FieldBg,false);
        Label("工具与显示",36,309,109,24,13,Accent,true);
        for(int i=0;i<tabs.Length;i++){
            int k=i;
            int y=i<5?108+i*40:337+(i-5)*42;
            var item=Key("Tab"+i,tabs[i],25,y,Rail-24,35,
                delegate{Change(delegate{ClearShortcutEdit();LeaveNrPage();tab=k;});},tab==i,true,15,flat:true);
            item.alignment=TextAnchor.MiddleLeft;
            item.rectTransform.anchoredPosition=new Vector2(37,-y);
            item.rectTransform.sizeDelta=new Vector2(103,35);
        }
        Fill(body,"Page",Left+Rail,75,710,435,Card);
        Label(nrHelp?"选项说明":tabs[tab],Inner+Rail,79,370,37,18,Paper,true,control:true);
        if(tab<=4)HelpKey();
        Fill(body,"TitleRule",Inner+Rail,119,674,1,FieldBg,false).raycastTarget=false;
        // All page controls use the same local grid. Keep navigation and the footer fixed.
        var root=body;
        body=Box(root,"PageContent",Rail,0,W-Rail,H);
        try{ DrawPage(); }finally{body=root;}
        if(nrHelp){
            Label("按 Esc 返回当前页，查看说明不会修改设置。",24,532,650,48,15,Soft,control:true);
            Key("HelpBack","返回设置",720,536,152,40,delegate{nrHelp=false;Draw();},true);
            return;
        }
        string hint=tab==PresentationTab?"呈现选项即时保存，仅作用于桌面 DX11。":tab==7?"仅本次运行有效。关闭面板后继续采样，停止监控后清空。":tab==ShortcutTab?"快捷键在本页单独保存，下方按钮管理图形设置。":tab==5?"相机选择立即生效，失效后自动跟随。":tab==0?"锐化、抖动、曝光和缩放即时生效。":draft.Adapter==0?"可先保存调校，启用请到「图像设置」。":
            liveNr&&draft.Adapter==1?(tab==4?(DX.nrV2?"模型、次数和比例实时预览，处理顺序和重建方法需重启。":"本页参数保存后重启生效。"):"风格、皮肤和光影参数实时预览，重新读取可还原。"):"神经渲染参数需保存后重启 VaM。";
        Footer(RuntimeText(),hint);
    }
    void DrawPage(){
        if(nrHelp){DrawNrHelp();return;}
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
        if(!profiling||monitorView==0){RefreshSummary();return;}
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
        bool valid=capture&&capture.CameraActive;
        camName.text=valid?"取景   "+ShortName(capture.Source.name,28):"等待桌面输出相机";
        camStats.text=valid?"输出   "+ShortName(outputCamera.name,22)+"     "+Screen.width+" × "+Screen.height+
            "     视野 "+capture.Source.fieldOfView.ToString("F1")+"°":"等待画面";
        camInputs.text=valid&&Active?capture.InputInfo:"未采样";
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
        Select("Gain",new[]{"10","20","30","40","50","60","70","80","90","100"},power.Value-1,170,182,539,delegate(int i){power.Value=i+1;Persist();},true,2);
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
        Select("Adapter",new[]{"关闭","NVIDIA · 实验性","AMD · 实验性"},draft.Adapter,170,350,539,delegate(int i){draft.Adapter=i;});
        Label(draft.Adapter==2?"Radeon 未实测。仅映射基础风格、整体强度、局部结构与颜色混合。":
            Independent&&(!srOn.Value||NativeDetail)?"可在原生画面上单独运行 NVIDIA 神经渲染。建议采用 40% 或 50% 单次处理。":"建议超分后 40% 或 50% 单次处理。超分前曾出现设备丢失。",36,397,670,40,14,Accent);
        Key("GoStyle","调整风格",36,448,202,38,delegate{Change(delegate{tab=1;});});
        Label("›",207,448,24,38,21,Soft,false,true,true);
        Label("风格预设不会自动开启神经渲染或改动锐化。",263,448,441,38,14,Soft,control:true);
    }
    void Row(string id,int y,string[] labels,int first=0){
        var f=Array.Find(Neural.Fields,delegate(Neural.Spec s){return s.Id==id;});
        Label(f.Title,36,y,96,34,15,Paper,control:true);
        Select(id,labels,N[id]-first,170,y,539,delegate(int i){N[id]=first+i;if(id=="SkinProtection"&&i==0)N["ShowSkinMask"]=0;},true,f.Default-first);
    }
    void Bar(string id,int y,bool enabled=true){
        var f=Array.Find(Neural.Fields,delegate(Neural.Spec s){return s.Id==id;});
        int lower=Math.Max(0,f.Min);
        Label(f.Title,36,y,96,34,15,enabled?Paper:Dim,control:true);
        ResetKey(id,134,y,delegate{N[id]=f.Default;},enabled);
        StepKey(id+"Less",false,170,y,34,delegate{Change(delegate{N[id]=Math.Max(f.Min,N[id]-1);});},enabled);
        var hit=Fill(body,id,212,y,385,34,Card,false);
        Fill(hit.transform,"Track",7,14,371,6,Track,false).raycastTarget=false;
        var fill=Fill(hit.transform,"Amount",7,14,1,6,enabled?Accent:Dim,false);
        var knob=Fill(hit.transform,"Handle",0,6,14,22,enabled?Paper:Dim);
        fill.raycastTarget=knob.raycastTarget=false;
        var value=Label("",645,y,64,34,15,enabled?Accent:Dim,true,literal:true,control:true);
        value.alignment=TextAnchor.MiddleRight;
        Action refresh=delegate{
            float x=371f*Mathf.Max(N[id]-lower,0)/(f.Max-lower);
            fill.rectTransform.sizeDelta=new Vector2(x,6);
            knob.rectTransform.anchoredPosition=new Vector2(x,-6);
            value.text=N[id]<0?"跟随":N[id]+"%";
        };
        refresh();
        StepKey(id+"More",true,605,y,34,delegate{Change(delegate{N[id]=Math.Min(f.Max,N[id]+1);});},enabled);
        if(enabled){
            var slider=hit.gameObject.AddComponent<WeaveSlider>();
            slider.updateValue=delegate(float t){N[id]=lower+Mathf.RoundToInt(t*(f.Max-lower));refresh();if(id!="WorkingScale")PreviewNr();};
            slider.finish=delegate{Change(delegate{});};
        }
    }
    void StyleOptions(){
        string[] pages={"风格调节","我的预设","画面对比"};
        for(int i=0;i<3;i++){
            int k=i;
            Key("NrPage"+k,pages[i],36+i*227,132,219,32,delegate{LeaveNrPage();nrPage=k;Draw();},nrPage==i);
        }
        if(nrPage==1){DrawSlots();return;}
        if(nrPage==2){DrawCompare();return;}
        int look=N.Look();
        Label("推荐预设",36,179,110,34,15,Paper,true,control:true);
        for(int i=0;i<styles.Length;i++){
            int k=i;
            Key("Look"+i,styles[i],170+100*i,179,94,34,delegate{Change(delegate{N.Apply(k);});},look==i);
        }
        Key("DefaultLook","重置全部 NR",576,179,133,34,delegate{Change(delegate{draft.Nr=new Neural();notice="已重置全部神经渲染参数";});});
        Label(look<0?"自定义    拖动滑块，或用 + / − 微调 1%。皮肤结构可复位为跟随局部结构。":tips[look],36,216,671,32,14,Accent);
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
    void WorkOptions(){
        Row("Preset",137,modelNames,25);
        Row("RunBeforeSR",189,new[]{"超分后","超分前"});
        Row("Passes",241,new[]{"1 次","2 次","3 次"},1);
        Bar("WorkingScale",293);
        Label("重建方法",36,345,96,34,15,Paper,control:true);
        int[] codes={0,1,3,5};
        Select("Transfer",new[]{"经典","残差匹配","光照与颜色","边缘感知"},Array.IndexOf(codes,N["Transfer"]),170,345,539,delegate(int i){N["Transfer"]=codes[i];},true,1);
        Label("快速设置",36,399,96,34,15,Paper,control:true);
        Key("Fast","流畅  40%",170,399,159,34,delegate{WorkPreset(40);});
        Key("Balanced","均衡  50%",338,399,159,34,delegate{WorkPreset(50);});
        Label("超分后处理  /  1 次",511,399,197,34,14,Accent,false,true);
        Label(N["RunBeforeSR"]==1?"警告  超分前处理曾出现显卡设备丢失，建议使用超分后处理。":"重建用于低于 100% 的比例。以上参数适用于 NVIDIA 第三方模型。",36,442,677,42,14,N["RunBeforeSR"]==1?Accent:Soft);
    }
    void WorkPreset(int percent){
        Change(delegate{N["RunBeforeSR"]=0;N["Passes"]=1;N["WorkingScale"]=percent;});
    }
    void Zoom(float d){scale.Value=Mathf.Clamp(scale.Value+d,.75f,2.5f);scaler.scaleFactor=scale.Value;Persist();Draw();}
}
