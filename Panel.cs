using System;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

public sealed class WeaveDrag : MonoBehaviour, IDragHandler, IEndDragHandler
{
    internal Action<Vector2> move;
    internal Action save;
    public void OnDrag(PointerEventData e){move(e.delta);}
    public void OnEndDrag(PointerEventData e){save();}
}

public sealed partial class FrameWeave
{
    const int W=746,H=611;
    const int Ink=0x151311,Paper=0xF5F1EB,Soft=0xBEB4A9,Dim=0x817A73,Accent=0xFF7612,
              Card=0x1E1B19,FieldBg=0x302B27,Track=0x0C0B0A,Green=0x86DFBB;
    RectTransform sheet,body;
    Text metrics,apiLabel,uiLabel;
    bool menu;
    static readonly int[] QualityCodes={3,0,1,2,4,5};
    int drawnQuality,drawnRate;
    bool drawnSr,drawnFg;
    Sprite round;
    Sprite offSwitch,onSwitch,resetIcon;
    static Color ColorOf(int n){return new Color32((byte)(n>>16),(byte)(n>>8),(byte)n,255);}
    Sprite Rounded(){
        if(round!=null)return round;
        Texture2D tex=new Texture2D(32,32,TextureFormat.RGBA32,false);
        tex.wrapMode=TextureWrapMode.Clamp;
        for(int y=0;y<32;y++)for(int x=0;x<32;x++){
            float dx=Mathf.Max(0,Mathf.Abs(x-15.5f)-5),dy=Mathf.Max(0,Mathf.Abs(y-15.5f)-5);
            tex.SetPixel(x,y,new Color(1,1,1,Mathf.Clamp01(11-Mathf.Sqrt(dx*dx+dy*dy))));
        }
        tex.Apply(false,true);
        round=Sprite.Create(tex,new Rect(0,0,32,32),new Vector2(.5f,.5f),100,0,SpriteMeshType.FullRect,new Vector4(12,12,12,12));
        return round;
    }
    static RectTransform Box(Transform parent,string name,float x,float y,float w,float h){
        GameObject go=new GameObject(name,typeof(RectTransform));
        go.layer=parent.gameObject.layer;
        RectTransform r=(RectTransform)go.transform;
        r.SetParent(parent,false);r.anchorMin=r.anchorMax=r.pivot=new Vector2(0,1);
        r.anchoredPosition=new Vector2(x,-y); r.sizeDelta=new Vector2(w,h);
        return r;
    }
    Image Fill(Transform parent,string name,int x,int y,int w,int h,int color,bool rounded=true){
        Image img=Box(parent,name,x,y,w,h).gameObject.AddComponent<Image>();
        if(rounded){img.sprite=Rounded();img.type=Image.Type.Sliced;}
        img.color=ColorOf(color);return img;
    }
    Text Label(string s,int x,int y,int w,int h,int size,int color,bool bold=false,bool center=false){
        Text t=Box(body,"Label",x,y,w,h).gameObject.AddComponent<Text>();
        t.raycastTarget=false; t.font=font; t.fontSize=size;
        t.fontStyle=bold?FontStyle.Bold:FontStyle.Normal;
        t.alignment=center?TextAnchor.MiddleCenter:TextAnchor.MiddleLeft;
        t.supportRichText=false;t.resizeTextForBestFit=true;t.resizeTextMinSize=11;t.resizeTextMaxSize=size;
        t.horizontalOverflow=HorizontalWrapMode.Wrap;t.verticalOverflow=VerticalWrapMode.Truncate;
        t.color=ColorOf(color); t.text=s;return t;
    }
    Text Key(string id,string label,int x,int y,int w,int h,Action click,bool selected=false,bool enabled=true,int size=15){
        Image bg=Fill(body,id,x,y,w,h,!enabled?0x2D2D30:selected?Accent:FieldBg);
        if(enabled){
            Button b=bg.gameObject.AddComponent<Button>(); b.targetGraphic=bg;
            b.navigation=new Navigation{mode=Navigation.Mode.None};
            ColorBlock colors=b.colors; colors.highlightedColor=new Color(1.16f,1.16f,1.16f,1);
            colors.pressedColor=new Color(.8f,.8f,.8f,1); colors.fadeDuration=.07f; b.colors=colors;
            b.onClick.AddListener(delegate {click();});
        }
        return Label(label,x+3,y,w-6,h,size,!enabled?Dim:selected?Ink:Paper,selected,true);
    }
    // Generate the two switch states at double resolution for high-DPI canvases.
    Sprite SwitchSprite(bool on){
        Sprite cached=on?onSwitch:offSwitch;
        if(cached!=null)return cached;
        var tex=new Texture2D(126,72,TextureFormat.RGBA32,false);
        tex.wrapMode=TextureWrapMode.Clamp;
        for(int x=0;x<126;x++)for(int y=0;y<72;y++){
            float dx=x-62.5f,dy=y-35.5f,edge=Mathf.Max(0,Mathf.Abs(dx)-27);
            float dist=Mathf.Sqrt(edge*edge+dy*dy);
            float k=dx+(on?-27:27);
            Color c=on?ColorOf(Accent):Color.Lerp(ColorOf(0x4D4844),ColorOf(0x272320),Mathf.Clamp01(33.5f-dist));
            c=Color.Lerp(c,ColorOf(on?0x160A01:0xAAA198),Mathf.Clamp01(27.5f-Mathf.Sqrt(k*k+dy*dy)));
            c.a=Mathf.Clamp01(36.5f-dist);tex.SetPixel(x,y,c);
        }
        tex.Apply(false,true);
        var s=Sprite.Create(tex,new Rect(0,0,126,72),new Vector2(.5f,.5f));
        if(on)onSwitch=s;else offSwitch=s;
        return s;
    }
    void Switch(string id,int y,bool on,Action change){
        var img=Fill(body,id,646,y,63,36,0xFFFFFF,false);
        img.sprite=SwitchSprite(on);
        var b=img.gameObject.AddComponent<Button>();b.targetGraphic=img;
        b.navigation=new Navigation{mode=Navigation.Mode.None};
        b.onClick.AddListener(delegate{Change(change);});
    }
    Sprite ResetIcon(){
        if(resetIcon!=null)return resetIcon;
        var tex=new Texture2D(64,64,TextureFormat.RGBA32,false);
        for(int x=0;x<64;x++)for(int y=0;y<64;y++){
            float dx=x-36,dy=y-28;
            bool arc=dx>=0 && Mathf.Abs(Mathf.Sqrt(dx*dx+dy*dy)-15)<2.6f;
            bool bars=x>=11&&x<=36&&Mathf.Abs(y-43)<=2 || x>=21&&x<=36&&Mathf.Abs(y-13)<=2;
            bool arrow=x>=6 && x<=23 && Mathf.Abs(Mathf.Abs(y-43)-(x-9))<=3;
            tex.SetPixel(x,y,arc||bars||arrow?Color.white:Color.clear);
        }
        tex.Apply(false,true);
        return resetIcon=Sprite.Create(tex,new Rect(0,0,64,64),new Vector2(.5f,.5f));
    }
    void Select(string id,string[] choices,int value,int x,int y,int width,Action<int> change,bool enabled=true,int reset=0){
        Fill(body,id+"Bar",x,y-3,width,40,Track);
        if(enabled){
            var hit=Fill(body,id+"Reset",x-33,y,32,34,Card,false);
            var icon=Fill(hit.transform,"Arrow",6,7,20,20,Soft,false);
            icon.sprite=ResetIcon(); icon.raycastTarget=false;
            var b=hit.gameObject.AddComponent<Button>();b.targetGraphic=icon;
            b.navigation=new Navigation{mode=Navigation.Mode.None};
            b.onClick.AddListener(delegate{Change(delegate{change(reset);});});
        }
        int n=choices.Length;
        for(int i=0;i<n;i++){
            int k=i,left=(width-6)*i/n,right=(width-6)*(i+1)/n;
            bool available=enabled && !(id=="FsrVersion"&&i==1&&radeon==null) && !(id=="Rate" && i>0 && draft.Fg==1);
            var tile=Fill(body,id+k,x+3+left,y,right-left,34,!available?Track:value==k?Accent:Track);
            if(available){
                var button=tile.gameObject.AddComponent<Button>();button.targetGraphic=tile;
                button.navigation=new Navigation{mode=Navigation.Mode.None};
                button.onClick.AddListener(delegate{Change(delegate{change(k);});});
                ColorBlock c=button.colors;c.highlightedColor=value==k?Color.white:new Color(2.1f,2.1f,2.1f,1);button.colors=c;
            }
            Label(choices[k],x+left+4,y,right-left-2,34,15,!available?Dim:value==k?Track:Soft,true,true);
        }
    }
    void EngineRow(bool sr,int y){
        bool auto=sr?draft.AutoSr:draft.AutoFg;
        int engine=sr?draft.Sr:draft.Fg;
        Select(sr?"SR":"FG",new string[]{"自动","DLSS","FSR","XeSS"},auto?0:engine+1,170,y,396,
            delegate(int i){draft.SelectEngine(sr,i,SystemInfo.graphicsDeviceVendorID,gpu);});
        if(auto)Label(Routes.Engines[engine],568,y,76,34,13,Soft,false,true);
    }
    void Fit(){
        float z=Mathf.Clamp(scale.Value,.75f,2.5f);
        float w=Screen.width/z,h=Screen.height/z;
        float f=Mathf.Min(1f,(w-8)/W,(h-8)/H);
        sheet.localScale=new Vector3(f,f,1);
        sheet.anchoredPosition=new Vector2(Mathf.Clamp(px.Value,0,Mathf.Max(0,w-W*f)),-Mathf.Clamp(py.Value,0,Mathf.Max(0,h-H*f)));
    }
    void Draw(){
        var root=canvas;
        if(sheet==null||sheet.parent!=root){
            sheet=Fill(root,"FrameWeave",0,0,W,H,Ink).rectTransform;
            var drag=Fill(sheet,"Drag",6,4,557,66,Ink).gameObject.AddComponent<WeaveDrag>();
            drag.move=delegate(Vector2 d){
                px.Value=sheet.anchoredPosition.x+d.x/scale.Value;
                py.Value=-sheet.anchoredPosition.y-d.y/scale.Value;Fit();
            };
            drag.save=delegate{Config.Save();};
            menu=false;
        }
        if(body!=null){body.gameObject.SetActive(false);Destroy(body.gameObject);}
        uiLabel=null;
        body=Box(sheet,"Controls",0,0,W,H);
        sheet.gameObject.SetActive(true);Fit();

        drawnQuality=quality.Value;drawnRate=draft.Rate;
        drawnSr=srOn.Value;drawnFg=draft.EnableFg;
        for(int j=0;j<3;j++){
            var bar=Fill(body,"Mark",28+j*10,26-j*4,7,23,j==2?Paper:Accent,false);
            bar.raycastTarget=false;bar.rectTransform.localRotation=Quaternion.Euler(0,0,-18);
        }
        Label("FrameWeave",71,10,170,33,23,Paper,true);
        Label("帧织",239,12,63,31,17,Accent,true);
        Fill(body,"GraphicsAPI",310,13,213,27,FieldBg).raycastTarget=false;
        apiLabel=Label(ApiLabel(),310,13,213,27,14,Green,true,true);
        Label(gpu+"     /     "+Screen.width+" × "+Screen.height,72,41,474,21,13,Soft);
        Key("Advanced",advanced?"返回主页":"高级设置",568,18,106,36,Advanced);
        Key("Close","×",683,18,42,36,Close,false,true,21);
        if(advanced){DrawAdvanced();return;}
        Fill(body,"SR",18,75,710,190,Card);
        Label("超分辨率",35,88,128,34,19,Paper,true);
        EngineRow(true,88);
        Switch("ToggleSR",87,srOn.Value,ToggleSr);
        Label("画质模式",36,135,125,34,15,Soft);
        string[] levels={"超级性能","性能","均衡","质量","超高质量",draft.Sr==0?"DLAA":"原生 AA"};
        bool allowDetail=DetailAvailable&&draft.Sr==0&&(Independent||(draft.Adapter==0&&draft.Fg==0));
        if(allowDetail)levels=new[]{"超级性能","性能","均衡","质量","超高质量","DLAA","原生细节"};
        Select("Quality",levels,allowDetail&&quality.Value==5&&nativeDetail.Value?6:Array.IndexOf(QualityCodes,quality.Value),170,135,539,
            delegate(int i){nativeDetail.Value=i==6;quality.Value=i==6?5:QualityCodes[i];Persist();},true,1);
        if(draft.Sr==1){
            Label("FSR 版本",36,182,130,34,15,Soft);
            Select("FsrVersion",new string[]{"FSR 3.1","FSR 4 · 实验"},draft.Fsr4?1:0,170,182,322,
                delegate(int i){draft.Fsr4=i==1;});
            Label(radeon??"FSR 4 需要 RX 6000 或更新",495,182,215,34,14,radeon==null?Dim:Accent,false,true);
        }else{
        Label("DLSS 模型",36,182,130,34,15,Soft);
        Select("Model",new string[]{"自动","预设 K","预设 L","预设 M"},draft.Model,170,182,377,delegate(int i){draft.Model=i;draft.Int8=0;},draft.Sr==0);
        Label(draft.Sr!=0?"仅 DLSS 可用":draft.Int8!=0?"由 INT8 档位指定":draft.Model==0?"按画质自动选择":"指定模型 "+Routes.Models[draft.Model],550,182,159,34,14,draft.Sr==0?Accent:Dim,false,true);
        }
        string srHelp=draft.Fsr4?(dx12?"DX12 原生":"DX11 桥接至 DX12")+"，重启后由运行库选择模型。设备不支持时优先回退 FSR 3。":
            draft.Sr==1?"FSR 3.1 使用当前图形接口。画质模式调整内部渲染分辨率。":
            draft.Sr==2&&dx12?"XeSS 直接使用 DX12，首次启动需要构建着色器。":
            draft.Sr==2?"XeSS 通过 DX11 / DX12 共享纹理，首次启动需要构建着色器。":
            draft.Model==0?"自动模式下，超级性能用 L，性能用 M，其余用 K。":"手动模式保持所选画质的渲染比例，向 DLSS 请求指定模型。";
        if(!srOn.Value&&Independent)
            srHelp="超分已关。帧生成和 NVIDIA 神经渲染可单独开启，使用原生分辨率，不启用采样抖动。";
        else if(allowDetail&&quality.Value==5&&nativeDetail.Value)
            srHelp="原生分辨率保留发丝，沿用游戏 MSAA，暂停抖动和锐化。";
        Label(srHelp,36,224,675,28,14,Soft);
        Fill(body,"FG",18,276,710,146,Card);
        Label("帧生成",35,289,125,34,19,Paper,true);
        EngineRow(false,289);
        Switch("ToggleFG",288,draft.EnableFg,ToggleFg);
        Label("DLSS 预设",36,335,130,34,15,Soft);
        Select("Preset",Routes.Frames,draft.Preset,170,335,194,delegate(int i){draft.Preset=i;},draft.Fg==0,2);
        Label("倍率",390,335,52,34,15,Soft);
        bool limit=draft.Fg==1;
        Select("Rate",new string[]{"2×","3×","4×"},limit?0:draft.Rate-2,469,335,240,Rate);
        Label(draft.Fg==1?"FSR 3 采用 2 倍插帧，生效后暂停 dlssg_sm86 和 INT8。":
            draft.Fg==2?"XeSS 插帧使用 Intel 后端，实际倍率取决于显卡与刷新率。":
            "A  标准       B  画质优先       C  性能优先",36,376,draft.Fg==0?416:674,32,14,Soft);
        if(draft.Fg==0&&!dx12){
            Label("实验",459,376,62,32,13,Soft,false,true);
            uiLabel=Key("ToggleUI",UiSplitLabel(),523,376,186,32,delegate{Change(delegate{
                uiSplit.Value=!uiSplit.Value;Persist();
                notice=uiSplit.Value?"仅分离加载框和左下角菜单。使用 ReShade 时自动回退。":"已关闭 UI 分离。";
            });},uiSplit.Value,DX.uiStatus!=null,14);
        }
        Fill(body,"INT8",18,433,710,76,Card);
        bool allow=supported && draft.Sr==0 && draft.Fg!=1;
        Label("DLSS INT8 加速",36,441,180,28,17,Paper,true);
        Label("RTX 20 / 30",205,441,130,28,14,Accent,true);
        string why=!supported?"当前显卡不支持，保留原生精度":draft.Sr!=0?"请先选择 DLSS 超分":draft.Fg==1?"FSR 插帧会停用 INT8 补丁":"实验选项，DX11 下效果需验证";
        Label(why,36,469,343,29,14,Soft);
        Key("INT8Menu",Int8Label(draft.Int8)+"    ▾",385,451,324,40,delegate{Change(delegate{menu=true;});},menu,allow||draft.Int8!=0);
        string active="当前设置    "+(!srOn.Value?"超分已关":NativeDetail?"原生细节":SrLabel())+(srOn.Value&&session.Sr==0&&!NativeDetail?" "+Routes.Models[session.Model]:"")+"   /   "+(session.EnableFg?Routes.Engines[session.Fg]+(session.Fg==0?" "+Routes.Frames[session.Preset]:"")+" "+session.Rate+"×":"插帧已关");
        runtimeLabel=Label(session.Adapter!=0?RuntimeText():active,24,515,318,30,14,Paper,true);
        metrics=Label("读取渲染计数…",335,515,390,30,13,Green);
        sampleAt=0;
        bool dirty=!draft.Same(saved),pending=!saved.Same(session);
        Label(ApplyHint(dirty,session.LiveRate?"DLSS 插帧开关与倍率可实时切换，A/B/C 需重启。":session.Sr==0&&session.StartupOverride?"当前超分预设受启动配置限制，改动后需重启":session.LiveFgRoute?"当前后端只支持暂停和恢复，倍率与预设需重启。":"启动游戏时未加载帧生成，开启后需保存并重启。"),
            24,550,435,43,14,dirty||pending||notice!=null?Accent:Soft);
        Key("Reload","重新读取",465,552,106,39,delegate{Change(Reload);});
        Key("Save","应用并保存",581,552,144,39,delegate{Change(Save);},true,CanApply());
        if(menu){
            Key("Dismiss","",0,0,W,H,delegate{Change(delegate{});});
            body.Find("Dismiss").GetComponent<Image>().color=new Color(0,0,0,.4f);
            Fill(body,"Options",377,173,340,324,Ink);
            for(int i=0;i<Routes.Labels.Length;i++){
                int k=i;
                Key("INT8"+i,Int8Label(i),385,181+i*44,324,41,delegate{Change(delegate{draft.ChooseInt8(k);});},i==draft.Int8,allow||i==0);
            }
        }
    }
    string Int8Label(int i){
        return gpu.Contains("RTX 20")?Routes.Labels[i].Replace("INT8 2:4","INT8 稠密"):Routes.Labels[i];
    }
}
