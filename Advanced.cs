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
    static readonly string[] tabs={"图像设置","DLSS 5 风格","皮肤与环境","光影与色彩","性能与模型","渲染相机","快捷键"};
    static readonly string[] styles={"写实","动漫","电影","原版"};
    static readonly string[] tips={
        "写实   自然光照，保留皮肤纹理，减少肤色偏移。",
        "动漫   减弱细碎纹理和面部起伏，保留色块与线条。属于风格调校。",
        "电影   加强局部明暗与色彩变化，适当压低高光边缘。",
        "原版   参考 VamDlssNr，标准风格、画面混合 60%。保留当前模型和计算比例。"
    };
    Neural N {get{return draft.Nr;}}
    void DrawAdvanced(){
        for(int i=0;i<tabs.Length;i++){
            int k=i;
            int left=714*i/tabs.Length,right=714*(i+1)/tabs.Length;
            Key("Tab"+i,tabs[i],18+left,75,right-left-4,36,delegate{Change(delegate{ClearShortcutEdit();LeaveNrPage();tab=k;});},tab==i,true,14);
        }
        Fill(body,"Page",18,121,710,389,Card);
        if(tab<=4)HelpKey();
        if(nrHelp){DrawNrHelp();return;}
        if(tab==0)ImageOptions();
        if(tab==1)StyleOptions();
        if(tab==2)SkinOptions();
        if(tab==3)ColourOptions();
        if(tab==4)WorkOptions();
        if(tab==5)CameraOptions();
        if(tab==ShortcutTab)ShortcutOptions();
        bool dirty=!draft.Same(saved),pending=!saved.Same(session);
        runtimeLabel=Label(RuntimeText(),24,515,280,30,14,Paper,true);
        metrics=Label(Status(),306,515,412,30,14,Green);
        string hint=tab==ShortcutTab?"下方按钮仅管理图形设置，快捷键在本页单独保存":tab==5?"相机选择立即生效，失效后自动跟随桌面画面":tab==0?"锐化、抖动、曝光和缩放即时生效":draft.Adapter==0?"可先保存调校，启用请到「图像设置」":
            liveNr&&draft.Adapter==1?(tab==4?"本页参数保存后重启生效":"风格、皮肤和光影参数实时预览，重新读取可还原"):"神经渲染参数需保存后重启 VaM";
        Label(ApplyHint(dirty,hint),24,550,435,43,14,dirty||pending||notice!=null?Accent:Soft);
        Key("Reload","重新读取",465,552,106,39,delegate{Change(Reload);});
        Key("Save","应用并保存",581,552,144,39,delegate{Change(Save);},true,CanApply());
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
    void CameraOptions(){
        Label("桌面输出相机",36,139,260,32,19,Paper,true);
        camMode=Label("",312,139,396,32,15,Green,true);
        Fill(body,"CameraInfo",36,186,673,140,Track);
        camName=Label("",52,195,637,36,18,Paper,true);
        camStats=Label("",52,240,637,30,15,Soft);
        camInputs=Label("",52,282,637,30,15,Soft);
        camChoices=Label("",36,337,672,32,15,Paper);
        Key("CameraPrev","上一台",36,381,130,38,delegate{PickView(-1);},false,!dx12);
        Key("CameraNext","下一台",174,381,130,38,delegate{PickView(1);},false,!dx12);
        Key("CameraScan","重新检测",338,381,166,38,delegate{cameraRefresh=true;});
        Key("CameraAuto","恢复自动选择",512,381,197,38,delegate{PickView(0);},false,!dx12);
        Label(dx12?"运镜跟随仅支持桌面 DX11。":"自动跟随 VaM 桌面和 MMD 运镜。手动选择仅在当前相机有效时保留。\n预览纹理、镜面和界面相机不参与自动选择。",36,437,673,58,14,Soft);
        RefreshCameraPage();
    }
    void RefreshCameraPage(){
        if(!camMode)return;
        camMode.text=dx12?"DX12 · 默认相机":manualCamera?"手动选择":"自动跟随";
        bool valid=capture&&capture.CameraActive;
        camName.text=valid?"取景   "+capture.Source.name:"等待桌面输出相机";
        camStats.text=valid?"输出   "+outputCamera.name+"     "+Screen.width+" × "+Screen.height+
            "     视野 "+capture.Source.fieldOfView.ToString("F1")+"°":"等待画面";
        camInputs.text=valid&&Active?capture.InputInfo:"未采样";
        camChoices.text=dx12?"仅使用 MonitorRig":"可用相机   "+views.Count+" 台"+(outputCamera?"       当前   "+outputCamera.name:"");
    }
    void ImageOptions(){
        Label("RCAS 锐化",36,135,200,34,19,Paper,true);
        Label(NativeDetail?"原生细节模式下暂停锐化和采样抖动":(srOn.Value?"超分后处理":"原生画面")+"    /    当前强度 "+power.Value*10+"%",230,135,375,34,14,Soft);
        Switch("RCAS",134,rcas.Value,delegate{rcas.Value=!rcas.Value;Persist();});
        Label("强度",36,182,90,34,15,Soft);
        Select("Gain",new[]{"10","20","30","40","50","60","70","80","90","100"},power.Value-1,170,182,539,delegate(int i){power.Value=i+1;Persist();},true,2);
        Label("采样抖动",36,233,115,34,15,Soft);
        Select("Jitter",new[]{"关","开"},jitter.Value?1:0,170,233,103,delegate(int i){jitter.Value=i==1;Persist();},true,1);
        Label("自动曝光",285,233,83,34,15,Soft);
        Select("AutoExp",new[]{"关","开"},exposure.Value?1:0,386,233,95,delegate(int i){exposure.Value=i==1;Persist();},true,1);
        Label("缩放",495,233,61,34,15,Soft);
        Key("Minus","−",570,233,40,34,delegate{Zoom(-.125f);});
        Label(Mathf.RoundToInt(scale.Value*100)+"%",612,233,55,34,13,Paper,false,true);
        Key("Plus","+",669,233,40,34,delegate{Zoom(.125f);});
        Fill(body,"Line",36,286,673,1,FieldBg,false);
        Label("DLSS 5 神经渲染",36,300,270,35,19,Paper,true);
        Label(liveNr&&draft.Adapter!=2?"NVIDIA 开关实时生效":"第三方适配    /    需重启",442,300,267,35,14,Soft,false,true);
        Select("Adapter",new[]{"关闭","NVIDIA · 实验性","AMD · 实验性"},draft.Adapter,70,350,639,delegate(int i){draft.Adapter=i;});
        Label(draft.Adapter==2?"Radeon 未实测。仅映射基础风格、整体强度、局部结构与颜色混合。":
            Independent&&(!srOn.Value||NativeDetail)?"可在原生画面上单独运行 NVIDIA 神经渲染。建议采用 40% 或 50% 单次处理。":"建议超分后 40% 或 50% 单次处理。超分前曾出现设备丢失。",36,397,670,40,14,Accent);
        Key("GoStyle","调整风格    ›",36,448,202,38,delegate{Change(delegate{tab=1;});});
        Label("风格预设不会自动开启神经渲染或改动锐化。",263,448,441,38,14,Soft);
    }
    void Row(string id,int y,string[] labels,int first=0){
        var f=Array.Find(Neural.Fields,delegate(Neural.Spec s){return s.Id==id;});
        Label(f.Title,36,y,102,34,15,Soft);
        Select(id,labels,N[id]-first,170,y,539,delegate(int i){N[id]=first+i;if(id=="SkinProtection"&&i==0)N["ShowSkinMask"]=0;},true,f.Default-first);
    }
    void Bar(string id,int y,bool enabled=true){
        var f=Array.Find(Neural.Fields,delegate(Neural.Spec s){return s.Id==id;});
        int lower=Math.Max(0,f.Min);
        Label(f.Title,36,y,96,34,15,enabled?Paper:Dim);
        Key(id+"Reset","↶",137,y,32,33,delegate{Change(delegate{N[id]=f.Default;});},false,enabled,18);
        Key(id+"Less","−",180,y,33,33,delegate{Change(delegate{N[id]=Math.Max(f.Min,N[id]-1);});},false,enabled,18);
        var hit=Fill(body,id,220,y,377,34,Card,false);
        Fill(hit.transform,"Track",7,14,363,6,Track,false).raycastTarget=false;
        var fill=Fill(hit.transform,"Amount",7,14,1,6,enabled?Accent:Dim,false);
        var knob=Fill(hit.transform,"Handle",0,6,14,22,enabled?Paper:Dim);
        fill.raycastTarget=knob.raycastTarget=false;
        var value=Label("",644,y,65,34,15,enabled?Accent:Dim,true,true);
        Action refresh=delegate{
            float x=363f*Mathf.Max(N[id]-lower,0)/(f.Max-lower);
            fill.rectTransform.sizeDelta=new Vector2(x,6);
            knob.rectTransform.anchoredPosition=new Vector2(x,-6);
            value.text=N[id]<0?"跟随":N[id]+"%";
        };
        refresh();
        Key(id+"More","+",604,y,33,33,delegate{Change(delegate{N[id]=Math.Min(f.Max,N[id]+1);});},false,enabled,18);
        if(enabled){
            var slider=hit.gameObject.AddComponent<WeaveSlider>();
            slider.updateValue=delegate(float t){N[id]=lower+Mathf.RoundToInt(t*(f.Max-lower));refresh();PreviewNr();};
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
        Label("推荐预设",36,179,110,34,17,Paper,true);
        for(int i=0;i<styles.Length;i++){
            int k=i;
            Key("Look"+i,styles[i],155+104*i,179,98,34,delegate{Change(delegate{N.Apply(k);});},look==i);
        }
        Key("DefaultLook","重置全部 NR",576,179,133,34,delegate{Change(delegate{draft.Nr=new Neural();notice="已重置全部神经渲染参数";});});
        Label(look<0?"自定义    拖动滑块，或用 + / − 微调 1%。皮肤结构可复位为跟随局部结构。":tips[look],36,216,671,32,14,Accent);
        Row("Style",254,new[]{"标准","自然","电影"});
        Bar("Intensity",300);Bar("LocalTone",341);Bar("LocalStructure",382);Bar("SkinStructure",423);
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
        Label("重建方法",36,345,115,34,15,Soft);
        int[] codes={0,1,3,5};
        Select("Transfer",new[]{"经典","残差匹配","光照与颜色","边缘感知"},Array.IndexOf(codes,N["Transfer"]),170,345,539,delegate(int i){N["Transfer"]=codes[i];},true,1);
        Label("快速设置",36,399,118,34,15,Soft);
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
