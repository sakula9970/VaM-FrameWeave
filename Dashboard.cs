// SPDX-License-Identifier: GPL-3.0-only
using System;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using BepInEx.Configuration;

// Keep the press temporary, even when Unity displaces the selected object.
public sealed class WeaveMomentary : MonoBehaviour, IPointerDownHandler, IPointerUpHandler {
    internal Action<bool> set;
    public void OnPointerDown(PointerEventData e){if(e.button==PointerEventData.InputButton.Left)set(true);}
    public void OnPointerUp(PointerEventData e){set(false);}
    void OnDisable(){if(set!=null)set(false);}
}

// Line marks use one graphic per icon and never intercept pointer events.
public sealed class WeaveGlyph : MaskableGraphic {
    internal int kind;
    static readonly int[][] paths={
        new[]{3,3,10,3,10,11,3,11,3,3,-1,14,3,21,3,21,8,14,8,14,3,-1,3,15,10,15,10,21,3,21,3,15,-1,14,12,21,12,21,21,14,21,14,12},
        new[]{4,9,4,4,9,4,-1,15,4,20,4,20,9,-1,4,15,4,20,9,20,-1,15,20,20,20,20,15,-1,8,16,16,8,10,8,-1,16,8,16,14},
        new[]{2,8,12,3,22,8,12,13,2,8,-1,2,12,12,17,22,12,-1,2,16,12,21,22,16},
        new[]{10,3,12,10,19,13,12,15,10,22,8,15,1,13,8,10,10,3,-1,19,2,19,8,-1,16,5,22,5},
        new[]{3,4,21,4,21,20,3,20,3,4,-1,3,16,9,10,15,16,18,13,21,16,-1,16,8,17,8},
        new[]{3,4,21,4,21,16,3,16,3,4,-1,12,16,12,21,-1,7,21,17,21,-1,7,12,10,9,13,12,17,8},
        new[]{1,12,6,12,10,4,14,20,18,12,23,12},
        new[]{3,6,7,6,7,4,11,4,11,8,7,8,7,6,-1,11,6,21,6,-1,3,12,14,12,14,10,18,10,18,14,14,14,14,12,-1,18,12,21,12,-1,3,18,6,18,6,16,10,16,10,20,6,20,6,18,-1,10,18,21,18},
        new[]{6,9,12,15,18,9},new[]{9,6,15,12,9,18},
        new[]{5,5,19,5,19,19,5,19,5,5,-1,9,9,15,9,15,15,9,15,9,9,-1,9,2,9,5,-1,15,2,15,5,-1,9,19,9,22,-1,15,19,15,22,-1,2,9,5,9,-1,2,15,5,15,-1,19,9,22,9,-1,19,15,22,15},
        new[]{15,15,22,22,-1,7,10,13,10,-1,10,7,10,13},
        new[]{3,5,21,5,21,19,3,19,3,5,-1,14,5,14,19,-1,7,9,10,12,7,15},
        new[]{6,12,10,16,18,8},new[]{12,10,12,17,-1,12,6,12,7},
        new[]{12,6,12,12,16,14},new[]{3,12,21,12,-1,14,5,21,12,14,19},
        new[]{2,12,6,7,9,5,15,5,18,7,22,12,18,17,15,19,9,19,6,17,2,12},
        new[]{3,9,3,3,9,3,-1,15,3,21,3,21,9,-1,3,15,3,21,9,21,-1,15,21,21,21,21,15}
    };
    protected override void OnPopulateMesh(VertexHelper vh){
        vh.Clear();
        var r=rectTransform.rect;
        float step=r.width/24f;
        if(kind==19){
            for(int k=0;k<3;k++){
                int i=vh.currentVertCount;
                float x=r.xMin+9*k;
                vh.AddVert(new Vector2(x,r.yMin),color,Vector2.zero);
                vh.AddVert(new Vector2(x+9,r.yMax),color,Vector2.zero);
                vh.AddVert(new Vector2(x+16,r.yMax),color,Vector2.zero);
                vh.AddVert(new Vector2(x+7,r.yMin),color,Vector2.zero);
                vh.AddTriangle(i,i+1,i+2);vh.AddTriangle(i,i+2,i+3);
            }
            return;
        }
        if(kind==11||kind==13||kind==14||kind==15||kind==17){
            float c=kind==11?10:12,radius=kind==11?7:kind==17?3:9.5f;
            var center=new Vector2(r.xMin+c*step,r.yMax-c*step);
            var a=center+Vector2.right*radius*step;
            for(int i=1;i<=32;i++){
                float angle=i*Mathf.PI/16;
                var b=center+new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*radius*step;
                Stroke(vh,a,b,.83f*step);a=b;
            }
        }
        int[] path=paths[kind];bool first=true;Vector2 last=Vector2.zero;
        for(int i=0;i<path.Length;){
            int x=path[i++];if(x<0){first=true;continue;}
            var p=new Vector2(r.xMin+x*step,r.yMax-path[i++]*step);
            if(!first)Stroke(vh,last,p,.86f*step);
            first=false;last=p;
        }
    }
    void Stroke(VertexHelper vh,Vector2 a,Vector2 b,float d){
        Vector2 p=(b-a).normalized*d,n=new Vector2(p.y,-p.x);
        a-=p*.5f;b+=p*.5f;
        int i=vh.currentVertCount;
        vh.AddVert(a+n,color,Vector2.zero);vh.AddVert(a-n,color,Vector2.zero);
        vh.AddVert(b-n,color,Vector2.zero);vh.AddVert(b+n,color,Vector2.zero);
        vh.AddTriangle(i,i+1,i+2);vh.AddTriangle(i,i+2,i+3);
    }
}

public sealed partial class FrameWeave {
    const int HomeTab=-1,SrTab=9,FgTab=10,SystemTab=11,Slender=384;
    static readonly string[] sections={"控制中心","超分辨率","帧生成","神经渲染","画面增强","呈现优化","性能监控","系统设置"};
    static readonly int[] targets={HomeTab,SrTab,FgTab,1,0,PresentationTab,7,SystemTab};
    static readonly string[] looks={"标准","自然","电影"},namesNR={"关闭","NVIDIA","AMD · 实验","旧版 NR"};
    static readonly string[] fgNames={"A · 标准","B · 画质优先","C · 性能优先"},rates={"2×","3×","4×"};
    static readonly string[] passes={"1 次","2 次","3 次"};
    int lastAdapterChoice=1,savedChoice=1,systemPage=SystemTab,navBefore=-99,viewBefore=-1;
    readonly int[] nrTabs={1,1,1,1},styleTabs=new int[4];
    bool compact,originalHeld,modernPressed;
    internal bool OriginalHeld {get{return originalHeld;}}
    ConfigEntry<bool> motion;
    Sprite capsule;
    Action popup;
    RectTransform slideThumb;
    string slideId;
    bool slideFrom;
    float slideStart,fadeStart;
    CanvasGroup fade;
    Text mixReadout;
    int Section {
        get{
            if(!advanced)return 0;
            if(tab>=1&&tab<=4)return 3;
            if(tab==5||tab==ShortcutTab)return 7;
            return Math.Max(0,Array.IndexOf(targets,tab));
        }
    }
    int NrChoice {get{return draft.Adapter!=0?draft.Adapter:lastAdapterChoice;}}
    bool IsLegacyPage {get{return NrChoice==3;}}
    bool SlenderMode {get{return compact&&Section==3&&!nrHelp;}}
    int PanelWidth {get{return SlenderMode?Slender:W;}}
    Sprite Pill(){
        if(capsule)return capsule;
        var t=new Texture2D(64,64,TextureFormat.RGBA32,false);
        t.wrapMode=TextureWrapMode.Clamp;
        for(int y=0;y<64;y++)for(int x=0;x<64;x++)
            t.SetPixel(x,y,new Color(1,1,1,Mathf.Clamp01(32-Mathf.Sqrt((x-31.5f)*(x-31.5f)+(y-31.5f)*(y-31.5f)))));
        t.Apply(false,true);
        return capsule=Sprite.Create(t,new Rect(0,0,64,64),new Vector2(.5f,.5f),100,0,SpriteMeshType.FullRect,new Vector4(31,31,31,31));
    }
    void Glyph(int kind,int x,int y,int size,int color){
        var g=Box(body,"Glyph",x,y,size,size).gameObject.AddComponent<WeaveGlyph>();
        g.kind=kind;g.raycastTarget=false;g.color=ColorOf(color);
    }
    void AnimateControls(){
        if(fade){
            float a=motion.Value?Mathf.Clamp01((Time.unscaledTime-fadeStart)/.14f):1;
            fade.alpha=.58f+.42f*a;if(a>=1)fade=null;
        }
        if(slideThumb){
            float t=motion.Value?Mathf.SmoothStep(0,1,(Time.unscaledTime-slideStart)/.16f):1;
            slideThumb.anchoredPosition=new Vector2(3+19*(slideFrom?1-t:t),-3);
            if(t>=1)slideThumb=null;
        }
    }
    void RememberPage(){
        if(Section==3){nrTabs[NrChoice]=tab;styleTabs[NrChoice]=nrPage;}
        if(Section==7)systemPage=tab;
    }
    void RestoreSubpage(){if(Section==3)nrPage=styleTabs[NrChoice];}
    void Navigate(int next){
        RememberPage();ClearShortcutEdit();popup=null;menu=false;
        if(next<1||next>4)ResetNrPage();else LeaveNrPage();
        advanced=next!=HomeTab;tab=next;
        if(Section!=3)compact=false;
        RestoreSubpage();Draw();
    }
    void GoSection(int index){
        int next=index==3?nrTabs[NrChoice]:index==7?systemPage:targets[index];
        Navigate(next);
    }
    void ChooseAdapter(int v){
        if(v==3)CheckLegacy(false);
        RememberPage();ResetNrPage();
        if(v==0&&draft.Adapter!=0)lastAdapterChoice=draft.Adapter;
        if(v!=0)lastAdapterChoice=v;
        draft.Adapter=v;
        if(Section==3){tab=nrTabs[NrChoice];RestoreSubpage();}
    }
    void ToggleNr(){ChooseAdapter(draft.Adapter==0?lastAdapterChoice:0);}
    void Fit(){
        float z=Mathf.Clamp(scale.Value,.75f,2.5f);
        float w=Screen.width/z,h=Screen.height/z;
        int width=PanelWidth;
        float f=Mathf.Min(1f,(w-8)/width,(h-8)/H);
        sheet.localScale=new Vector3(f,f,1);
        var position=new Vector2(SlenderMode?Mathf.Max(0,w-width*f-16):Mathf.Clamp(px.Value,0,Mathf.Max(0,w-width*f)),
            -Mathf.Clamp(py.Value,0,Mathf.Max(0,h-H*f)));
        if(sheet.anchoredPosition!=position)sheet.anchoredPosition=position;
    }
    void Draw(){
        ShowOriginal(false);
        if(sheet==null||sheet.parent!=canvas)sheet=Fill(canvas,"FrameWeave",0,0,W,H,Ink).rectTransform;
        if(body!=null){body.gameObject.SetActive(false);Destroy(body.gameObject);}
        vrInfo=uiLabel=runtimeLabel=metrics=apiLabel=mixReadout=workSize=paceLabel=null;
        Array.Clear(tinyCharts,0,3);
        homeFps=homeFpsNote=homeLow=homeLoad=homeState=homeUnit=null;
        slideThumb=null;fade=null;
        if(draft.Adapter!=0)lastAdapterChoice=draft.Adapter;
        int section=Section,width=PanelWidth;
        sheet.sizeDelta=new Vector2(width,H);
        body=Box(sheet,"Controls",0,0,width,H);
        sheet.gameObject.SetActive(true);Fit();
        drawnWidth=Screen.width;drawnHeight=Screen.height;
        drawnQuality=quality.Value;drawnRate=draft.Rate;drawnSr=srOn.Value;drawnFg=draft.EnableFg;
        int page=advanced?tab:HomeTab,view=nrHelp?99:SlenderMode?55:tab==1?nrPage:0;
        if(motion.Value&&(navBefore!=page||viewBefore!=view)){
            fade=body.gameObject.AddComponent<CanvasGroup>();fadeStart=Time.unscaledTime;AnimateControls();
        }
        navBefore=page;viewBefore=view;
        if(SlenderMode){sheet.GetComponent<Image>().color=ColorOf(Ink);DrawSlender();}
        else{
            DrawFrame(section);
            if(!advanced)DrawHome();
            else if(tab==SrTab||tab==FgTab)DrawEngineDetail(tab==SrTab);
            else DrawAdvanced();
        }
        if(popup!=null)popup();
        slideId=null;
    }
    void Badge(string value,int x,int y,int w,int ink=Accent,int bg=Tint,int h=25){
        Fill(body,"Badge",x,y,w,h,bg).sprite=Rounded(5);
        Label(value,x+1,y,w-2,h,13,ink,false,true,true);
    }
    void Tag(string text,int x,int w,int dot){
        Surface("Tag",x,27,w,31,Ink,7);
        Disc(body,"Dot",x+11,39,7,dot);
        Label(text,x+24,27,w-27,31,13,Soft,control:true);
    }
    void SubTab(string id,string text,int x,int y,int w,bool current,Action choose,bool enabled=true){
        var b=ButtonBase(id,x,y,w,44,choose,false,enabled,true);b.color=ColorOf(Ink);
        Label(text,x,y,w,44,15,!enabled?Dim:current?Accent:Soft,current,true,true);
        if(current)Fill(body,"Selected",x,y+42,w,2,Accent,false).raycastTarget=false;
    }
    void DrawFrame(int section){
        var bg=sheet.GetComponent<Image>();bg.sprite=Rounded(19);bg.color=ColorOf(Line);
        Fill(body,"Shell",1,1,W-2,H-2,Ink).sprite=Rounded(18);
        Fill(body,"Navigation",1,1,Rail-1,H-2,Side).sprite=Rounded(21);
        Fill(body,"NavRule",Rail,1,1,H-2,Line,false);
        var drag=Fill(body,"Drag",Rail+1,3,515,70,Ink).gameObject.AddComponent<WeaveDrag>();
        drag.move=delegate(Vector2 d){
            px.Value=sheet.anchoredPosition.x+d.x/scale.Value;
            py.Value=-sheet.anchoredPosition.y-d.y/scale.Value;Fit();
        };
        drag.save=Persist;
        var mark=Box(body,"Brand",25,31,35,26).gameObject.AddComponent<WeaveGlyph>();
        mark.kind=19;mark.raycastTarget=false;mark.color=ColorOf(Accent);
        Label("FrameWeave",70,20,134,33,19,Paper,true,literal:true,control:true);
        Label("v"+Info.Metadata.Version.ToString(3),70,49,123,21,12,Accent,true,literal:true,control:true);
        Label("图像与渲染",31,147,154,27,13,Dim);
        Label("性能与系统",31,381,154,27,13,Dim);
        for(int i=0;i<sections.Length;i++){
            int k=i,y=i==0?88:i<=4?180+(i-1)*47:413+(i-5)*47;
            bool active=section==k;
            var hit=ButtonBase("Nav"+i,16,y,179,45,delegate{GoSection(k);},false,true,true);
            hit.color=ColorOf(active?Tint:Side);hit.sprite=Rounded(9);
            if(active)Fill(body,"Current",16,y+14,3,18,Accent,false).raycastTarget=false;
            Glyph(k,31,y+13,20,active?Accent:Soft);
            Label(sections[i],65,y,123,45,16,active?Accent:Soft,active,control:true);
        }
        Rule(16,609,179);
        Glyph(10,24,629,18,Paper);
        Label(ShortName(gpu.Replace("NVIDIA GeForce ","").Replace("AMD Radeon ","Radeon "),21),50,623,151,30,14,Paper,true,literal:true,control:true);
        Label(Screen.width+" × "+Screen.height+(Screen.height==2160?"    ·    4K":""),24,653,176,24,13,Soft,literal:true);
        var hardware=ButtonBase("Hardware",19,678,180,28,delegate{GoSection(5);},false,true,true);hardware.color=ColorOf(Side);
        apiLabel=Label(ApiLabel(),24,678,152,28,13,Soft,literal:true);
        Glyph(9,178,685,14,Dim);
        Label(sections[section],241,17,275,52,25,Paper,true,control:true);
        if(section==3)Badge("DLSS NR",351,29,68,Accent,Tint,27);
        int adjust=section==3||section==4?43:0;
        Tag(apiName,743+adjust,66,Accent);
        bool vr=UnityEngine.XR.XRSettings.enabled;
        Tag(vr?"VR 模式":"桌面模式",818+adjust,88,vr?Accent:Green);
        Fill(body,"Divider",919+adjust,34,1,17,Line,false);
        var zoom=ButtonBase("Zoom",932+adjust,25,34,34,delegate{popup=DrawZoom;Draw();},false,true,true);zoom.color=ColorOf(Ink);
        Glyph(11,940+adjust,33,19,Soft);
        if(adjust==0)Question("OverviewHelp",976,25,delegate{popup=DrawQuickHelp;Draw();});
        CloseKey();
    }
    void DrawPageHeader(){
        if(tab==7)return;
        if(Section==3){
            Switch("ToggleNR",86,draft.Adapter!=0,ToggleNr,284);
            Strip("NrSource",new[]{"旧版 NR","NVIDIA","AMD 实验"},NrChoice==3?0:NrChoice,300,85,496,
                delegate(int i){ChooseAdapter(i==0?3:i);});
            HoldButton(808,85,129);
            Surface("CompactBorder",949,84,100,40,Card,8);
            ButtonBase("Compact",950,85,98,38,delegate{compact=true;nrHelp=false;Draw();},false,!nrHelp,true);
            Glyph(12,965,95,18,Soft);Label("窄侧栏",986,85,53,38,14,Soft,false,true);
            Rule(241,178,808);
            string[] names=IsLegacyPage?new[]{"风格调节","人物分区","","性能与模型"}:new[]{"风格调节","皮肤与环境","光影与色彩","性能与模型"};
            int left=241;
            for(int i=0;i<4;i++){
                if(names[i]=="")continue;
                int k=i+1,width=i==3?80:66;
                SubTab("Tab"+k,names[i],left,134,width,tab==k&&(k!=1||nrPage==0),delegate{if(k==1)NavigateStyle(0);else Navigate(k);});
                left+=width+20;
            }
            if(!IsLegacyPage){
                SubTab("Slots","我的预设",left,134,66,tab==1&&nrPage==1,delegate{NavigateStyle(1);});
                SubTab("ComparePage","画面对比",left+86,134,66,tab==1&&nrPage==2,delegate{NavigateStyle(2);});
            }
            if(nrHelp||!IsLegacyPage&&tab!=4)Surface("Page",241,194,808,430);
            HelpKey();
        }else{
            Surface("Page",241,141,808,448);
            if(Section==7){
                int[] pages={SystemTab,5,ShortcutTab};
                Rule(241,125,808);
                for(int i=0;i<pages.Length;i++){
                    int k=pages[i];
                    SubTab("Tab"+k,i==0?"界面":tabs[k],241+i*108,81,90,tab==k,delegate{Navigate(k);});
                }
            }else{
                Label(tab==0?"锐化、采样和曝光":"桌面窗口与独立翻转",241,85,565,38,15,Soft);
                if(tab==0)HelpKey();
            }
        }
    }
    void NavigateStyle(int page){
        RememberPage();LeaveNrPage();tab=1;nrPage=page;Draw();
    }
    void SystemOptions(){
        Label("轻动效",36,145,250,36,17,Paper,true);
        Switch("Motion",145,motion.Value,delegate{motion.Value=!motion.Value;Persist();});
        Label("页面淡入 140 毫秒，开关滑动 160 毫秒。关闭后立即切换。",36,185,668,33,15,Soft);
        Fill(body,"Rule",36,237,673,1,Line,false);
        Label("界面缩放",36,258,220,36,17,Paper,true);
        StepKey("Minus",false,482,258,42,delegate{Zoom(-.125f);});
        Label(Mathf.RoundToInt(scale.Value*100)+"%",531,258,125,34,16,Accent,true,true);
        StepKey("Plus",true,667,258,42,delegate{Zoom(.125f);});
        Label("基准 1080 × 720，窗口不足时自动缩小。拖动顶部标题可改变位置。",36,301,673,36,15,Soft);
        Label("按 "+hotkey.Value+" 收起或打开面板。本次运行会保留上次浏览的页面。",36,362,673,44,15,Paper);
        Key("Home","返回控制中心",36,431,200,40,delegate{Navigate(HomeTab);},true);
        VrRow(266,431,443);
    }

    // Popovers are built on the root panel so that their dismissal target covers the entire panel.
    void Drop(string id,string[] items,int index,int x,int y,int w,Action<int> choose,bool enabled=true,Func<int,bool> available=null){
        Surface(id+"Border",x,y,w,39,Track,8);
        var bg=ButtonBase(id,x+1,y+1,w-2,37,delegate{
            popup=delegate{
                int width=Math.Min(PanelWidth-32,Math.Max(w,194));
                int height=items.Length*41+12;
                int left=Mathf.Clamp(x,16,PanelWidth-width-16),top=y+43+height<=H-12?y+43:Math.Max(10,y-5-height);
                var shield=ButtonBase("Dismiss",0,0,PanelWidth,H,delegate{popup=null;Draw();},false,true,true);
                shield.color=new Color(0,0,0,.43f);
                Fill(body,"Choices",left,top,width,height,FieldBg);
                for(int i=0;i<items.Length;i++){
                    int k=i;
                    Key(id+"Item"+i,items[i],left+6,top+6+41*i,width-12,38,delegate{
                        popup=null;Change(delegate{choose(k);});
                    },k==index,available==null||available(k),15,true);
                }
            };Draw();
        },false,enabled,true);
        bg.color=ColorOf(Track);
        Label(items[index],x+12,y,w-39,38,15,enabled?Paper:Dim,control:true,literal:true);
        Glyph(8,x+w-27,y+10,18,Soft);
    }
    void Strip(string id,string[] choices,int value,int x,int y,int w,Action<int> change,bool enabled=true,int availableCount=int.MaxValue){
        Surface(id+"Strip",x,y,w,39,Track,9);
        for(int i=0;i<choices.Length;i++){
            int k=i,left=(w-4)*i/choices.Length,right=(w-4)*(i+1)/choices.Length;
            if(id=="Model"){int[] cuts={0,58,90,122,w-4};if(w<190){left=cuts[i];right=cuts[i+1];}}
            bool active=k==value;
            bool outline=active&&w>300;
            if(outline)Fill(body,"ActiveBorder",x+4+left,y+4,right-left-4,31,0x765338).sprite=Rounded(6);
            int pad=outline?1:0;
            bool selectable=enabled&&k<availableCount;
            var b=ButtonBase(id+i,x+4+left+pad,y+4+pad,right-left-4-pad*2,31-pad*2,delegate{Change(delegate{change(k);});},false,selectable,true);
            b.color=ColorOf(active?Tint:Track);b.sprite=Rounded(6);
            Label(choices[k],x+left+2,y,right-left,39,14,!selectable?Dim:active?Accent:Soft,active,true,true);
        }
    }
    void AdapterMenu(int x,int y,int w){
        Drop("NrSource",new[]{namesNR[1],namesNR[2],namesNR[3]},NrChoice-1,x,y,w,delegate(int k){ChooseAdapter(k+1);});
    }
    void PickQuality(int x,int y,int w){
        bool extra=DetailAvailable&&draft.Sr==0&&(Independent||(draft.Adapter==0&&draft.Fg==0));
        string[] modes=extra?new[]{"超级性能","性能","均衡","质量","超高质量","DLAA","原生细节"}:
            new[]{"超级性能","性能","均衡","质量","超高质量",draft.Sr==0?"DLAA":"原生 AA"};
        Drop("Quality",modes,extra&&quality.Value==5&&nativeDetail.Value?6:Array.IndexOf(QualityCodes,quality.Value),x,y,w,
            delegate(int k){nativeDetail.Value=k==6;quality.Value=k==6?5:QualityCodes[k];Persist();});
    }
    void Engine(bool sr,int x,int y,int w,bool detail){
        bool auto=sr?draft.AutoSr:draft.AutoFg;
        int index=sr?draft.Sr:draft.Fg;
        Strip(sr?"SR":"FG",detail?new[]{"自动","DLSS","FSR","XeSS"}:Routes.Engines,
            detail?(auto?0:index+1):index,x,y,w,delegate(int i){draft.SelectEngine(sr,detail?i:i+1,SystemInfo.graphicsDeviceVendorID,gpu);});
    }
    void Model(int x,int y,int w){
        if(draft.Sr==1){
            Drop("FsrVersion",new[]{"FSR 3.1","FSR 4 · 实验"},draft.Fsr4?1:0,x,y,w,delegate(int i){draft.Fsr4=i==1;},
                true,delegate(int i){return i==0||radeon!=null;});
        }else if(draft.Sr==2)Label("由 XeSS 管理",x,y,w,38,15,Dim);
        else Strip("Model",Routes.Models,draft.Model,x,y,w,delegate(int i){draft.ChooseInt8(0);draft.Model=i;});
    }
    void RateControl(int x,int y,int w){
        if(draft.Fg==1)Label("固定 2×",x,y,w,38,15,Soft);
        else if(draft.Enhanced){
            Drop("XeRate",new[]{"2×","3×","4×","5×","6×","自动 · 2–4×"},draft.XeTarget>0?5:draft.Rate-2,x,y,w,
                delegate(int k){draft.Rate=k==5?2:k+2;draft.XeTarget=k==5?(draft.XeTarget>0?draft.XeTarget:120):0;},
                true,delegate(int k){return k==5||k+2<=RateLimit(draft);});
        }
        else Strip("Rate",rates,draft.Rate-2,x,y,w,Rate,true,RateLimit(draft)-1);
    }
    void FramePreset(int x,int y,int w){
        if(draft.Fg==0)Drop("Preset",fgNames,draft.Preset,x,y,w,delegate(int i){draft.Preset=i;});
        else if(draft.Fg==2)Drop("XeBackend",new[]{"原版","增强 · 实验"},draft.Enhanced?1:0,x,y,w,
            delegate(int k){draft.ChooseXe(k==1);},true,delegate(int k){return k==0||!dx12&&DX.dlssgCommand!=null;});
        else Label("由引擎管理",x,y,w,38,15,Dim);
    }
    void ModuleSwitch(int i,int y){
        if(i==1)Switch("ToggleSR",y,srOn.Value,ToggleSr,1031);
        if(i==2)Switch("ToggleFG",y,draft.EnableFg,ToggleFg,1031);
        if(i==3)Switch("ToggleNR",y,draft.Adapter!=0,ToggleNr,1031);
    }
    Text homeFps,homeFpsNote,homeLow,homeLoad,homeState,homeUnit;
    readonly WeaveFrameGraph[] tinyCharts=new WeaveFrameGraph[3];
    readonly float[][] trends={new float[32],new float[32],new float[32],new float[32],new float[32]};
    void ClearTrends(){
        foreach(var t in trends)for(int i=0;i<t.Length;i++)t[i]=-1;
    }
    // The game has no FG swap chain if it started with generation off.
    // A live pause, on the other hand, keeps the existing output chain.
    bool HasFgChain {get{return session.EnableFg||session.LiveFgRoute;}}
    double HomeRate {get{return HasFgChain?stats.Output:stats.Live;}}
    static void AppendTrend(float[] t,double value){
        Array.Copy(t,1,t,0,t.Length-1);
        t[t.Length-1]=(float)value;
    }
    void RecordTrends(){
        var v=board.Vram;
        AppendTrend(trends[0],stats.Live>0?stats.Live:-1);
        AppendTrend(trends[1],stats.Low>0?stats.Low:-1);
        AppendTrend(trends[2],v!=null?v.Used:-1);
        AppendTrend(trends[3],board.Load);
        AppendTrend(trends[4],HomeRate>0?HomeRate:-1);
    }
    Text Reading(int i,int y,string title,string note,int kind){
        int x=263+i*269;
        if(i!=0)Fill(body,"Divider",x-21,y+20,1,94,Line,false).raycastTarget=false;
        Label(title,x,y+17,164,26,14,Soft,control:true);
        Glyph(kind,x+209,y+22,17,Dim);
        var value=Label("—",x,y+47,92,43,32,Paper,true,literal:true,control:true);
        value.horizontalOverflow=HorizontalWrapMode.Overflow;
        value.verticalOverflow=VerticalWrapMode.Overflow;
        var unit=Label(i==2?"%":"FPS",x+(i==2?78:97),y+64,i==2?66:34,26,12,Dim,literal:true);
        if(i==2)homeUnit=unit;
        var caption=Label(note,x,y+91,132,25,13,Dim,literal:true);
        if(i==0&&!advanced)homeFpsNote=caption;
        if(profiling){
            var chart=Box(body,"Trend",x+(i==2?147:135),y+77,i==2?81:93,35).gameObject.AddComponent<WeaveFrameGraph>();
            chart.raycastTarget=false;chart.miniature=true;
            chart.samples=trends[i==0&&!advanced?4:i==2&&advanced?3:i];
            chart.stroke=ColorOf(i==0?Accent:i==1?0x71CDB6:Green);
            tinyCharts[i]=chart;
        }
        return value;
    }
    void DrawReadings(int y){
        Surface("Overview",241,y,808,133);
        homeFps=Reading(0,y,advanced?"基础帧率":"输出帧率",advanced?"Unity · 最近 2 秒":"",6);
        homeLow=Reading(1,y,advanced?"1% Low":"基础帧 1% Low","最近 30 秒",15);
        homeLoad=Reading(2,y,advanced?"GPU 占用":"显存占用","NVML · 整卡",10);
        RefreshHome();
    }
    void RefreshHome(){
        if(!homeFps)return;
        double fps=profiling?(advanced?stats.Live:HomeRate):0;
        SetReadout(homeFps,Num(fps));
        homeFps.fontSize=fps>=999.95?26:32;
        if(homeFpsNote){
            string note=!HasFgChain?"Unity · 未插帧":DX.outputSample==null?"需更新后端":
                collecting&&fps<=0?"等待输出计数":"DXGI · 最近 2 秒";
            SetReadout(homeFpsNote,note);
        }
        SetReadout(homeLow,profiling?Num(stats.Low):"—");
        var memory=profiling?board.Vram:null;
        SetReadout(homeLoad,advanced?(profiling&&board.Load>=0?board.Load.ToString():"—"):memory==null?"—":Num(memory.Used));
        SetReadout(homeUnit,advanced?"%":memory==null?"GiB":"/ "+memory.Total.ToString("0.#")+" GiB");
        SetReadout(homeState,profiling?sampleState:"");
        if(homeState)homeState.color=ColorOf(collecting?Green:Soft);
        foreach(var c in tinyCharts)if(c)c.SetVerticesDirty();
    }
    void DrawHome(){
        DrawReadings(84);
        Label("常用设置",241,226,195,46,18,Paper,true,control:true);
        if(!profiling){
            var run=ButtonBase("StartHome",737,230,162,38,delegate{StartMonitor();Draw();},false,ready&&!dx12,true);
            run.color=ColorOf(Ink);
            Label(ready&&!dx12?"开始监控":"监控不可用",742,230,150,38,14,ready&&!dx12?Accent:Dim,false,true);
        }else {
            homeState=Label(sampleState,746,230,156,38,14,collecting?Green:Soft,false,true,true);
        }
        ButtonBase("PerfDetail",912,230,137,38,delegate{GoSection(6);},false,true,true).color=ColorOf(Ink);
        Label("查看性能监控",935,230,94,38,14,Soft,false,true);Glyph(16,1030,240,16,Soft);
        for(int i=1;i<=3;i++){
            int k=i,y=280+(i-1)*119;
            bool on=i==1?srOn.Value:i==2?draft.EnableFg:draft.Adapter!=0;
            Surface("Module"+i,241,y,808,107);
            ButtonBase("Detail"+i,251,y+17,168,72,delegate{GoSection(k);},false,true,true);
            var tile=Fill(body,"Tile",259,y+33,41,41,on?Tint:Line);
            tile.raycastTarget=false;tile.sprite=Rounded(11);
            Glyph(i,268,y+42,23,on?Accent:Soft);
            Label(sections[i],311,y+27,83,30,17,Paper,true,control:true);
            Glyph(9,i==2?365:382,y+35,16,Dim);
            string sub=!on?"已关闭":i==1?(NativeDetail?"原生细节":WeaveCamera.RenderSize(Screen.height,Quality)+"p → "+Screen.height+"p"):
                i==2?draft.XeTarget>0?"自动 · "+draft.XeTarget+" FPS":(draft.Fg==0?"DLSS-G":draft.FgName)+" · "+draft.Rate+"×":IsLegacyPage?"VamDlssNr 1.0.3":namesNR[draft.Adapter];
            Label(sub,311,y+55,117,25,13,Dim,literal:true);
            Label(i==1?"渲染引擎":i==2?"插帧引擎":"适配器",431,y+18,150,26,13,Soft);
            Label(i==1?"画质档位":i==2?"生成倍率":"基础风格",600,y+18,158,26,13,Soft);
            Label(i==3?"处理顺序":i==2&&draft.Fg==2?"XeSS 后端":i==1&&draft.Sr==1?"FSR 版本":"模型预设",809,y+18,154,26,13,Soft);
            int row=y+46;
            if(i<3)Engine(i==1,431,row,157,false);
            if(i==1){PickQuality(600,row,197);Model(809,row,157);}
            if(i==2){RateControl(600,row,197);FramePreset(809,row,157);}
            if(i==3){
                AdapterMenu(431,row,157);
                Strip("Style",looks,N["Style"],600,row,197,delegate(int v){N["Style"]=v;});
                if(NrChoice==2)Label("由适配器管理",809,row,157,38,14,Dim);
                else OrderPicker(809,row,157);
            }
            ModuleSwitch(i,y+36);
        }
        Footer("设置已保存");
    }
    void OrderPicker(int x,int y,int width){
        string key=IsLegacyPage?"NRBeforeDLSS":"RunBeforeSR";
        Strip(key,new[]{"超分前","超分后"},1-N[key],x,y,width,delegate(int v){N[key]=1-v;});
    }
    void DetailLabel(string name,string hint,int y,string action){
        Label(name,261,y-8,122,28,15,Paper,true,control:true);
        Timing(action,266+name.Length*15,y-5);
        Label(hint,261,y+19,352,26,13,Soft);
    }
    const string LiveText="实时预览",AfterText="应用后生效",RestartText="需重启";
    void Timing(string label,int x,int y){
        if(label.Length==0)return;
        bool hot=label==LiveText,later=label==AfterText;
        Badge(label,x,y,label.Length*12+12,hot?Green:later?Soft:Accent,hot?0x263330:later?Line:Tint,21);
    }
    void DrawEngineDetail(bool sr){
        Surface("Engine",241,84,808,75);
        Label(sr?"超分辨率":"帧生成",260,95,160,31,17,Paper,true,control:true);
        bool fgLive=session.CanSwitchFg(draft);
        Timing(sr?LiveText:fgLive?AfterText:RestartText,sr?336:319,102);
        string live=sr?(!srOn.Value?"已关闭":NativeDetail?"原生细节":SrLabel()+(session.Sr==0?"   ·   模型 "+Routes.Models[session.Model]:"")):
            (!session.EnableFg?"已关闭":session.Enhanced&&!xeLoaded?"XeSS 增强未加载":session.FgName+"   "+session.RateLabel+(session.Fg==0?"   ·   "+fgNames[session.Preset]:""));
        Label("当前运行    "+live,260,123,655,24,13,Dim,literal:true);
        ModuleSwitch(sr?1:2,100);
        Surface("Settings",241,174,808,289);
        for(int j=1;j<=3;j++)Rule(261,175+j*72,768);
        DetailLabel(sr?"渲染引擎":"插帧引擎",sr?"自动模式根据当前显卡选择引擎。":"FSR 固定为 2×。",191,RestartText);Engine(sr,627,191,361,true);
        string hint;
        if(sr){
            DetailLabel("画质档位","更改内部渲染分辨率。",263,LiveText);PickQuality(627,263,361);
            DetailLabel(draft.Sr==1?"FSR 版本":"模型预设",draft.Sr==1?radeon??"FSR 4 需要 RX 6000 或更新显卡":
                draft.Sr!=0?"仅 DLSS 可手动选择":"手动选择模型将关闭 INT8 加速。",335,draft.Sr==2?"":session.CanChangeModel(draft)?AfterText:RestartText);
            Model(627,335,361);
            bool allow=supported&&draft.Sr==0&&draft.Fg!=1&&!draft.Enhanced;
            DetailLabel("DLSS INT8 加速",!supported?"当前显卡不可用，限 RTX 20 / 30":draft.Enhanced?"XeSS 增强会停用 SM86 加速。":allow?"需要重新加载模型。":"需 DLSS 超分且未选择 FSR 插帧",407,RestartText);
            var options=new string[Routes.Labels.Length];
            for(int j=0;j<options.Length;j++)options[j]=Int8Label(j);
            Drop("INT8Menu",options,draft.Int8,627,407,361,draft.ChooseInt8,allow||draft.Int8!=0,delegate(int k){return allow||k==0;});
            hint=draft.Fsr4?"FSR 4 实验功能，重启后选择模型，不支持时优先回退 FSR 3。":draft.Sr==2?"首次加载 XeSS 需要构建着色器。":
                draft.Sr==1?"FSR 3.1 使用当前图形接口。":NativeDetail?"原生细节沿用游戏 MSAA，并暂停抖动和锐化。":"自动模型按档位请求。超级性能用 L，性能用 M，其他档位用 K。";
        }else{
            bool change=session.CanSetRate(draft);
            DetailLabel("生成倍率",draft.Fg==1?"FSR 只支持 2×":change?
                (session.LiveXe?"最高 "+RateLimit(draft)+"×，切换时请保持前台。":"切换期间请保持前台。"):
                "下次启动时使用所选倍率。",263,draft.Fg==1?"":change?AfterText:RestartText);
            RateControl(627,263,361);
            if(draft.Fg==2)DetailLabel("XeSS 后端","增强版通过 dlssg-to-xefg 运行。",335,RestartText);
            else DetailLabel("帧生成预设","切换预设需要重新初始化。",335,draft.Fg==0?RestartText:"");
            if(draft.Fg==0)Strip("Preset",fgNames,draft.Preset,627,335,361,delegate(int i){draft.Preset=i;});
            else FramePreset(627,335,361);
            if(draft.Enhanced){
                DetailLabel("自动倍率目标",draft.XeTarget>0?"按基础帧率选倍率，不限制帧率。":"生成倍率选「自动」后可设置。",407,draft.XeTarget>0?(change?AfterText:RestartText):"");
                if(draft.XeTarget==0)Label("固定倍率",627,407,361,38,15,Dim);
                else Strip("XeTarget",Array.ConvertAll(Routes.XeTargets,delegate(int n){return n.ToString();}),
                    Array.IndexOf(Routes.XeTargets,draft.XeTarget),627,407,361,delegate(int k){draft.XeTarget=Routes.XeTargets[k];});
                hint=draft.XeTarget>0?"自动在 2× 到 4× 间逐档调整。加载、失焦或 PresentMon 实测时暂缓切换。":
                    fgLive?"固定倍率、自动倍率、暂停和恢复均可应用后生效。增强版会停用 SM86 和 DLSS INT8。":
                    session.Enhanced&&session.LiveRate?"旧后端只支持固定 2× 到 4× 互切。请更新 winmm.dll。":
                    "首次加载增强版需要保存并重启。增强版会停用 SM86 和 DLSS INT8。";
            }else{
            DetailLabel("UI 分离",AutoB?"运行中的 B 预设要求自动补层":"实验功能，分离加载框和左下角菜单",407,"");
            uiLabel=Key("ToggleUI",UiSplitLabel(),790,407,238,38,delegate{Change(delegate{
                if(AutoB){notice="B 预设需要无界面画面与 UI 图层。使用 ReShade 时建议改用 A 或 C。";return;}
                uiSplit.Value=!uiSplit.Value;Persist();
                notice=WantsUi?"仅分离加载框和左下角菜单。使用 ReShade 时自动回退。":"已关闭手动分离，B 预设运行时仍会补层。";
            });},WantsUi,!dx12&&draft.Fg==0&&DX.uiStatus!=null,14);
            hint=draft.Fg==1?"FSR 插帧生效后会暂停 dlssg_sm86 和 INT8。":draft.Fg==2?
                (fgLive?"原版可暂停、恢复和切换支持的倍率。请保持前台，等待输出确认。":"首次加载原版或更换后端需要保存并重启。"):
                fgLive?"已加载 DLSS-G，暂停和恢复可在应用后生效。":"启动游戏时未加载帧生成，本次开启需要保存并重启。";
            }
        }
        if(!sr)DrawPacing();
        Glyph(14,241,sr?492:583,18,Accent);
        Label(hint,269,sr?474:573,779,sr?54:38,14,Soft,literal:true);
        metrics=Label(Status(),261,sr?549:607,758,37,14,Soft,literal:true);
        Footer("设置已保存");
    }
    void Modal(int x,int y,int w,int h,string title){
        var dark=ButtonBase("Dismiss",0,0,PanelWidth,H,delegate{popup=null;Draw();},false,true,true);
        dark.color=new Color(0,0,0,.64f);
        Surface("Dialog",x,y,w,h);
        Label(title,x+24,y+10,w-88,44,20,Paper,true,control:true);
        Key("DismissDialog","×",x+w-54,y+12,40,40,delegate{popup=null;Draw();},false,true,22,true);
        Rule(x+1,y+63,w-2);
    }
    void DrawZoom(){
        Modal(688,81,360,156,"界面缩放");
        StepKey("ZoomOut",false,710,168,42,delegate{Zoom(-.125f);});
        Key("ZoomReset",Mathf.RoundToInt(scale.Value*100)+"%   ·   恢复默认",762,168,210,34,delegate{Zoom(Mathf.Clamp(Screen.height/1080f,1,2)-scale.Value);});
        StepKey("ZoomIn",true,982,168,42,delegate{Zoom(.125f);});
    }
    void DrawQuickHelp(){
        Modal(255,198,570,326,"操作说明");
        string[] info={
            "点功能名称进入详细设置。超分、插帧和 NR 可独立开关。",
            "实时预览会立即改变画面，NR 设置需应用并保存才会保留。",
            "点击底部状态查看本次更改和需重启的项目。",
            "输出帧率含生成帧。基础帧率见性能监控，1% Low 至少需要 100 帧。",
            "按 Esc 返回，按 "+hotkey.Value+" 收起。可拖动标题，点击放大镜调节缩放。"
        };
        for(int i=0;i<info.Length;i++)Label(info[i],280,276+i*46,520,42,15,i==2?Accent:Paper);
    }
    void ShowChanges(){popup=DrawChanges;Draw();}
    void DrawChanges(){
        var lines=new System.Collections.Generic.List<string[]>();
        Action<string,string,string,string> add=delegate(string name,string a,string b,string mode){
            if(a!=b)lines.Add(new[]{name,a+"   →   "+b,mode});
        };
        var p=saved;var d=draft;
        add("超分引擎",(p.AutoSr?"自动 · ":"")+Routes.Engines[p.Sr],(d.AutoSr?"自动 · ":"")+Routes.Engines[d.Sr],p.Sr==d.Sr?AfterText:RestartText);
        add("超分模型",Routes.Models[p.Model],Routes.Models[d.Model],session.CanChangeModel(d)?AfterText:RestartText);
        add("FSR 版本",p.Fsr4?"4":"3.1",d.Fsr4?"4":"3.1",RestartText);
        add("INT8",Routes.Modes[p.Int8],Routes.Modes[d.Int8],RestartText);
        add("帧生成",p.EnableFg?"开":"关",d.EnableFg?"开":"关",session.CanSwitchFg(d)?AfterText:RestartText);
        add("插帧引擎",(p.AutoFg?"自动 · ":"")+p.FgName,(d.AutoFg?"自动 · ":"")+d.FgName,p.FgName==d.FgName?AfterText:RestartText);
        add("生成倍率",p.RateLabel,d.RateLabel,session.CanSetRate(d)?AfterText:RestartText);
        add("帧生成预设",fgNames[p.Preset],fgNames[d.Preset],RestartText);
        add("NR 适配器",namesNR[p.Adapter],namesNR[d.Adapter],session.Adapter==d.Adapter?LiveText:RestartText);
        if(!p.Legacy.Same(d.Legacy))lines.Add(new[]{"旧版 NR","分区或风格参数已修改",d.Adapter==3&&session.Adapter==3?LiveText:AfterText});
        if(!p.Nr.Same(d.Nr))lines.Add(new[]{"新版 NR","渲染参数已修改",!session.Nr.Same(d.Nr)?RestartText:d.Adapter==1?LiveText:AfterText});
        int h=196+lines.Count*40,y=(H-h)/2;
        Modal(245,y,590,h,lines.Count==0?"运行状态":"更改明细   ·   尚未保存");
        for(int i=0;i<lines.Count;i++){
            int top=y+71+i*40;
            Label(lines[i][0],267,top,146,38,14,Paper,true);
            Label(lines[i][1],414,top,301,38,14,Soft,literal:true).alignment=TextAnchor.MiddleRight;
            Timing(lines[i][2],737,top+9);Rule(268,top+39,542);
        }
        string pending=session.RestartItems(d);
        Label(pending!=""?pending+"需重启":lines.Count>0?"应用并保存后保留设置。":"设置已保存",268,y+h-119,540,37,14,pending!=""?Accent:Green);
        runtimeLabel=Label(RuntimeText(),268,y+h-82,543,32,14,Soft,literal:true);
        metrics=Label(Status(),268,y+h-49,543,32,14,Soft,literal:true);
    }
    string ValueText(string id){return N[id]<0?"跟随":N[id]+(id=="Softness"?" px":"%");}
    Text Numeric(string id,int x,int y,int w,bool enabled){
        Surface(id+"Field",x,y,w,35,Track,7);
        var b=ButtonBase(id+"Numeric",x+1,y+1,w-2,33,delegate{
            popup=delegate{DrawNumber(id);};Draw();
        },false,enabled,true);
        b.color=ColorOf(Track);
        return Label(ValueText(id),x+1,y,w-2,35,15,enabled?Paper:Dim,false,true,true);
    }
    void DrawNumber(string id){
        var f=N.Find(id);var model=N;
        NumberEditor(f.Title,f.Min+" – "+f.Max+(id=="Softness"?" 像素":" %")+(f.Min<0?"    −1 为跟随":""),
            model[id],f.Min,f.Max,delegate(int n){model[id]=n;});
    }
    void NumberEditor(string title,string range,int current,int min,int max,Action<int> set){
        int x=(PanelWidth-332)/2;
        var shade=ButtonBase("Dismiss",0,0,PanelWidth,H,delegate{popup=null;Draw();},false,true,true);
        shade.color=new Color(0,0,0,.66f);
        Fill(body,"Editor",x,239,332,235,Card);
        Label(title,x+19,253,290,36,18,Paper,true);
        Label(range,x+19,290,290,24,14,Soft);
        var bg=Fill(body,"Number",x+19,325,294,52,Track);
        var field=bg.gameObject.AddComponent<InputField>();
        var txt=Label("",0,0,270,52,21,Paper,literal:true);
        txt.rectTransform.SetParent(bg.transform,false);txt.rectTransform.anchoredPosition=new Vector2(12,0);
        txt.resizeTextForBestFit=false;txt.horizontalOverflow=HorizontalWrapMode.Overflow;
        field.targetGraphic=bg;field.textComponent=txt;field.characterLimit=4;
        field.contentType=InputField.ContentType.IntegerNumber;field.text=current.ToString();
        var error=Label("",x+21,379,288,26,14,Accent);
        Action commit=delegate{
            int n;
            if(!int.TryParse(field.text,out n)||n<min||n>max){error.text="请输入范围内的整数";field.ActivateInputField();return;}
            popup=null;Change(delegate{set(n);});
        };
        Key("CancelNumber","取消",x+19,410,140,42,delegate{popup=null;Draw();});
        Key("ConfirmNumber","确认",x+173,410,140,42,commit,true);
        field.onEndEdit.AddListener(delegate(string text){
            if(popup!=null&&!field.wasCanceled&&(Input.GetKeyDown(KeyCode.Return)||Input.GetKeyDown(KeyCode.KeypadEnter)))commit();
        });
        field.Select();field.ActivateInputField();
    }
    void HoldButton(int x,int y,int w){
        bool enabled=draft.Adapter!=0&&Active&&((IsLegacyPage&&LegacyActive)||(!IsLegacyPage&&CanCompare&&N["ShowSkinMask"]==0));
        var bg=Surface("Original",x,y,w,40,Card,8,enabled?0x765338:Line);
        Glyph(17,x+16,y+11,19,enabled?Accent:Dim);
        Label("按住看原图",x+35,y,w-47,40,14,enabled?Accent:Dim,false,true);
        if(enabled)bg.gameObject.AddComponent<WeaveMomentary>().set=ShowOriginal;
    }
    void ShowOriginal(bool value){
        if(value==originalHeld)return;
        if(value){
            if(draft.Adapter==0||!LegacyActive&&!CanCompare)return;
            modernPressed=!LegacyActive;
            if(modernPressed)GL.IssuePluginEvent(DX.nrCompare,2|(100<<4));
        }else if(modernPressed){SendCompare();modernPressed=false;}
        originalHeld=value;
        if(profiling)InvalidateSample("原图对比");
    }
    void SlimRow(string id,int y,string[] options,int first=0){
        var f=N.Find(id);
        Label(f.Title,20,y,117,38,15,Soft);
        Action<int> choose=delegate(int i){N[id]=i+first;if(id=="SkinProtection"&&i==0)N["ShowSkinMask"]=0;};
        if(options.Length>3)Drop(id,options,N[id]-first,147,y,217,choose);
        else Strip(id,options,N[id]-first,147,y,217,choose);
    }
    void SlimBar(string id,int y,bool enabled=true){
        TuneBar(id,30,y,31,320,240,81,enabled,null,true);
    }
    void UpdateMix(){
        if(!mixReadout||!IsLegacyPage||tab<2||tab>3)return;
        int amount=N["Intensity"]*N[Routes.Regions[Region]+"Intensity"];
        mixReadout.text=N["ControlMask"]==0?"分区已关闭":"实际混合 "+(amount*.01f).ToString("0.##")+"%";
    }
    void DrawSlender(){
        Label("神经渲染",18,14,173,40,18,Paper,true,control:true);
        Switch("ToggleNR",16,draft.Adapter!=0,ToggleNr,279);
        Question("SlimHelp",288,17,delegate{nrHelp=true;Draw();});
        ButtonBase("Expand",330,16,37,36,delegate{compact=false;Draw();},false,true,true).color=ColorOf(Ink);
        Glyph(18,340,24,19,Soft);
        Rule(0,66,384);
        AdapterMenu(17,84,171);
        Drop("SlimPage",IsLegacyPage?new[]{"风格调节","人物分区","性能与模型"}:new[]{"风格调节","皮肤与环境","光影与色彩","性能与模型"},
            IsLegacyPage&&tab==4?2:tab-1,196,84,171,delegate(int k){RememberPage();LeaveNrPage();tab=IsLegacyPage&&k==2?4:k+1;});
        if(tab==1){
            SlimRow("Style",143,looks);
            SlimBar("Intensity",197);SlimBar("LocalTone",272);SlimBar("LocalStructure",347);
            if(IsLegacyPage)SlimRow("Passes",431,passes,1);
            else{
                SlimBar("SkinStructure",422);
                for(int j=0;j<4;j++){int k=j;Key("Look"+j,styles[j],20+j*87,507,82,35,delegate{Change(delegate{N.Apply(k);});},N.Look()==j);}
            }
        }else if(tab==4){
            int y=IsLegacyPage?153:216;
            if(!IsLegacyPage)SlimRow("Preset",150,modelNames,25);
            Label("处理顺序",20,y,117,38,15,Soft);OrderPicker(147,y,217);
            SlimRow("Passes",y+62,passes,1);
            if(!IsLegacyPage){
                SlimBar("WorkingScale",y+122);
                int[] codes={0,1,3,5};
                Label("重建方法",20,427,115,39,15,Soft);
                Drop("Transfer",new[]{"经典","残差匹配","光照与颜色","边缘感知"},Array.IndexOf(codes,N["Transfer"]),147,427,217,delegate(int i){N["Transfer"]=codes[i];});
                Label("处理顺序与重建方法需重启。",20,485,344,46,14,Accent);
            }else Label("旧版 NR 支持实时调整处理顺序与次数。",20,293,344,55,15,Soft);
        }else if(IsLegacyPage){
            bool on=N["ControlMask"]!=0;
            Surface("Top",17,133,350,54);
            NrCaption("ControlMask","分区控制",30,143);RegionToggle(278,160);
            int region=Region;
            Drop("Region",regionNames,region,17,197,350,delegate(int i){regionIndex=i;});
            Surface("RegionCard",17,246,350,330);
            Label(regionNames[region],30,253,196,34,15,Paper,true,control:true);
            Badge("",255,258,98);mixReadout=Label("",255,258,98,26,13,Accent,false,true,true);UpdateMix();
            for(int i=0;i<4;i++){
                Rule(30,295+i*70,323);
                TuneBar(i==3?"Softness":Routes.Regions[region]+Routes.Channels[i],30,301+i*70,31,320,240,81,on,
                    new[]{"强度","色调","结构","边缘柔化"}[i],true);
            }
        }else if(tab==2){
            SlimRow("AutoMask",141,new[]{"关","开"});
            SlimRow("SkinProtection",195,new[]{"关","开"});
            string[] fields={"SkinDetail","SkinColour","EnvironmentDetail","EnvironmentColour"};
            for(int i=0;i<fields.Length;i++)SlimBar(fields[i],248+i*74,N["SkinProtection"]==1);
        }else{
            string[] fields={"TransferStrength","ColourStrength","WhitePointScale","MaxRatio","HaloSuppression","HaloBrightSuppression"};
            for(int i=0;i<fields.Length;i++)SlimBar(fields[i],131+i*64);
            SlimRow("HaloRadius",518,new[]{"1 像素","2 像素","3 像素","4 像素"},1);
        }
        Rule(1,653,382);
        runtimeLabel=Label(RuntimeText(),20,578,344,29,14,Green,literal:true);
        Label(ApplyHint(!draft.Same(saved),draft.Adapter==0?"NR 已关闭，仍可调参。":liveNr&&draft.Adapter!=2?"实时预览，点应用并保存可保留设置。":"适配器需要保存并重启。"),20,608,344,51,14,Soft,literal:true);
        HoldButton(17,667,147);
        Key("Save","应用并保存",184,667,183,40,delegate{Change(Save);},true,CanApply());
    }
}
