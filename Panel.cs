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

// MiddleCenter uses the font's line box. Centre the visible glyphs instead,
// only when Unity rebuilds a single-line control, leaving its hit area intact.
public sealed class WeaveControlText : Text
{
    protected override void OnPopulateMesh(VertexHelper mesh){
        base.OnPopulateMesh(mesh);
        if(mesh.currentVertCount==0||cachedTextGenerator.lineCount!=1)return;
        UIVertex a=new UIVertex(),b=new UIVertex();
        Vector2 min=Vector2.positiveInfinity,max=Vector2.negativeInfinity;
        for(int i=0;i+3<mesh.currentVertCount;i+=4){
            mesh.PopulateUIVertex(ref a,i);
            mesh.PopulateUIVertex(ref b,i+2);
            if(a.position.x==b.position.x||a.position.y==b.position.y)continue;
            min=Vector2.Min(min,Vector2.Min(a.position,b.position));
            max=Vector2.Max(max,Vector2.Max(a.position,b.position));
        }
        if(min.x>max.x)return;
        Vector2 delta=rectTransform.rect.center-(min+max)*.5f;
        // Snap the glyph edge to the overlay's pixel grid to avoid half-pixel blur.
        Vector3 edge=rectTransform.TransformPoint(min+delta);
        delta+=(Vector2)rectTransform.InverseTransformVector(new Vector3(
            Mathf.Round(edge.x)-edge.x,Mathf.Round(edge.y)-edge.y,0));
        if(alignment!=TextAnchor.MiddleCenter)delta.x=0;
        for(int i=0;i<mesh.currentVertCount;i++){
            mesh.PopulateUIVertex(ref a,i);
            a.position+=(Vector3)delta;
            mesh.SetUIVertex(a,i);
        }
    }
}

public sealed partial class FrameWeave
{
    const int Rail=144,W=746+Rail,H=611;
    const int Left=18,Right=W-Left,Inner=36,End=W-Inner;
    const int Ink=0x141311,Paper=0xFAF6F0,Soft=0xCEC5BA,Dim=0x958D84,Accent=0xFF801F,
              Card=0x211F1C,FieldBg=0x37332F,Track=0x100F0E,Green=0x86DFBB;
    RectTransform sheet,body;
    Text metrics,apiLabel,uiLabel;
    bool menu;
    static readonly int[] QualityCodes={3,0,1,2,4,5};
    int drawnQuality,drawnRate;
    bool drawnSr,drawnFg;
    Sprite round;
    Sprite offSwitch,onSwitch,resetIcon,closeIcon;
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
    Text Label(string s,int x,int y,int w,int h,int size,int color,bool bold=false,bool center=false,bool literal=false,bool control=false){
        // XUnity can normalize whitespace or resize text. Mark formatted UI before assigning text.
        var go=Box(body,literal||String.IsNullOrEmpty(s)||s.IndexOf('\n')>=0?"Label_XUAIGNORE":"Label",x,y,w,h).gameObject;
        Text t=control||center?go.AddComponent<WeaveControlText>():go.AddComponent<Text>();
        t.raycastTarget=false; t.font=font; t.fontSize=size;
        t.fontStyle=bold?FontStyle.Bold:FontStyle.Normal;
        t.alignment=center?TextAnchor.MiddleCenter:TextAnchor.MiddleLeft;
        t.supportRichText=false;t.resizeTextForBestFit=true;t.resizeTextMinSize=11;t.resizeTextMaxSize=size;
        t.horizontalOverflow=HorizontalWrapMode.Wrap;t.verticalOverflow=VerticalWrapMode.Truncate;
        t.color=ColorOf(color); t.text=s;return t;
    }
    // Keep file and camera identifiers on one line without losing their suffix.
    static string ShortName(string value,int limit){
        if(String.IsNullOrEmpty(value))return "";
        value=value.Replace('\n',' ').Replace('\r',' ').Replace('\t',' ');
        if(value.Length<=limit)return value;
        int end=limit/3,start=limit-1-end;
        if(char.IsHighSurrogate(value[start-1]))start--;
        if(char.IsLowSurrogate(value[value.Length-end]))end--;
        return value.Substring(0,start)+"…"+value.Substring(value.Length-end);
    }
    Image ButtonBase(string id,int x,int y,int w,int h,Action click,bool selected,bool enabled,bool flat){
        Image bg=Fill(body,id,x,y,w,h,!enabled?0x2D2D30:selected?Accent:flat?Card:FieldBg);
        if(enabled){
            Button b=bg.gameObject.AddComponent<Button>(); b.targetGraphic=bg;
            b.navigation=new Navigation{mode=Navigation.Mode.None};
            ColorBlock colors=b.colors; colors.highlightedColor=new Color(1.16f,1.16f,1.16f,1);
            colors.pressedColor=new Color(.8f,.8f,.8f,1); colors.fadeDuration=.07f; b.colors=colors;
            b.onClick.AddListener(delegate {click();});
        }
        return bg;
    }
    Text Key(string id,string label,int x,int y,int w,int h,Action click,bool selected=false,bool enabled=true,int size=15,bool flat=false){
        ButtonBase(id,x,y,w,h,click,selected,enabled,flat);
        return Label(label,x+4,y,w-8,h,size,!enabled?Dim:selected?Ink:Paper,selected,true,true);
    }
    Image CenterMark(Transform parent,string id,int w,int h,int color){
        var mark=Fill(parent,id,0,0,w,h,color,false);
        var r=mark.rectTransform;
        r.anchorMin=r.anchorMax=r.pivot=new Vector2(.5f,.5f);
        r.anchoredPosition=Vector2.zero;
        mark.raycastTarget=false;
        return mark;
    }
    void StepKey(string id,bool plus,int x,int y,int width,Action click,bool enabled=true){
        var hit=ButtonBase(id,x,y,width,34,click,false,enabled,false);
        int color=enabled?Paper:Dim;
        CenterMark(hit.transform,"Horizontal",12,2,color);
        if(plus)CenterMark(hit.transform,"Vertical",2,12,color);
    }
    void CloseKey(){
        var bg=ButtonBase("Close",Right-42,18,42,36,Close,false,true,false);
        if(closeIcon==null){
            // Mirror a round-ended diagonal about both axes, independent of font metrics.
            var tex=new Texture2D(64,64,TextureFormat.RGBA32,true);
            tex.wrapMode=TextureWrapMode.Clamp;
            tex.filterMode=FilterMode.Trilinear;
            for(int y=0;y<64;y++)for(int x=0;x<64;x++){
                float u=Mathf.Abs(x-31.5f),v=Mathf.Abs(y-31.5f);
                float t=Mathf.Min(20f,(u+v)*.5f);
                float d=Mathf.Sqrt((u-t)*(u-t)+(v-t)*(v-t));
                tex.SetPixel(x,y,new Color(1,1,1,Mathf.Clamp01(4.5f-d)));
            }
            tex.Apply(true,true);
            closeIcon=Sprite.Create(tex,new Rect(0,0,64,64),new Vector2(.5f,.5f),100,0,SpriteMeshType.FullRect);
        }
        CenterMark(bg.transform,"Cross",16,16,Paper).sprite=closeIcon;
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
    void Switch(string id,int y,bool on,Action change,int right=709){
        var img=Fill(body,id,right-63,y,63,36,0xFFFFFF,false);
        img.sprite=SwitchSprite(on);
        var b=img.gameObject.AddComponent<Button>();b.targetGraphic=img;
        b.navigation=new Navigation{mode=Navigation.Mode.None};
        b.onClick.AddListener(delegate{Change(change);});
    }
    Sprite ResetIcon(){
        if(resetIcon!=null)return resetIcon;
        var tex=new Texture2D(64,64,TextureFormat.RGBA32,true);
        tex.wrapMode=TextureWrapMode.Clamp;
        tex.filterMode=FilterMode.Trilinear;
        for(int x=0;x<64;x++)for(int y=0;y<64;y++){
            // Visible outline spans [-22,22] x [-20,20] before stroke.
            float u=x-31.5f,v=y-31.5f;
            float dx=u-8,dy=v+6;
            float bend=dx>=0?Mathf.Abs(Mathf.Sqrt(dx*dx+dy*dy)-14):
                Vector2.Distance(new Vector2(u,v),new Vector2(Mathf.Max(u,dy>=0?-22:-11),dy>=0?8:-20));
            float t=Mathf.Clamp((u+22+Mathf.Abs(v-8))*.5f,0,12);
            float head=Vector2.Distance(new Vector2(u+22,Mathf.Abs(v-8)),new Vector2(t,t));
            tex.SetPixel(x,y,new Color(1,1,1,Mathf.Clamp01(3.1f-Mathf.Min(bend,head))));
        }
        tex.Apply(true,true);
        return resetIcon=Sprite.Create(tex,new Rect(0,0,64,64),new Vector2(.5f,.5f),100,0,SpriteMeshType.FullRect);
    }
    void ResetKey(string id,int x,int y,Action reset,bool enabled){
        var hit=Fill(body,id+"Reset",x,y,30,34,Card,false);
        var icon=CenterMark(hit.transform,"Arrow",20,20,enabled?Soft:Dim);
        icon.sprite=ResetIcon();
        if(!enabled)return;
        var b=hit.gameObject.AddComponent<Button>();b.targetGraphic=icon;
        b.navigation=new Navigation{mode=Navigation.Mode.None};
        b.onClick.AddListener(delegate{Change(reset);});
    }
    void Select(string id,string[] choices,int value,int x,int y,int width,Action<int> change,bool enabled=true,int reset=0){
        Fill(body,id+"Bar",x,y-3,width,40,Track);
        ResetKey(id,x-36,y,delegate{change(reset);},enabled);
        int n=choices.Length;
        for(int i=0;i<n;i++){
            int k=i,left=(width-6)*i/n,right=(width-6)*(i+1)/n;
            bool available=enabled && !(id=="FsrVersion"&&i==1&&radeon==null) && !(id=="Rate" && i>0 && draft.Fg==1);
            var tile=Fill(body,id+k,x+3+left,y,right-left,34,!available?(value==k?FieldBg:Track):value==k?Accent:Track);
            if(available){
                var button=tile.gameObject.AddComponent<Button>();button.targetGraphic=tile;
                button.navigation=new Navigation{mode=Navigation.Mode.None};
                button.onClick.AddListener(delegate{Change(delegate{change(k);});});
                ColorBlock c=button.colors;c.highlightedColor=value==k?Color.white:new Color(2.1f,2.1f,2.1f,1);button.colors=c;
            }
            Label(choices[k],x+left+5,y,right-left-4,34,15,!available?(value==k?Soft:Dim):value==k?Track:Soft,value==k,true,true);
        }
    }
    void EngineRow(bool sr,int y){
        bool auto=sr?draft.AutoSr:draft.AutoFg;
        int engine=sr?draft.Sr:draft.Fg;
        Select(sr?"SR":"FG",new string[]{"自动","DLSS","FSR","XeSS"},auto?0:engine+1,180,y,492,
            delegate(int i){draft.SelectEngine(sr,i,SystemInfo.graphicsDeviceVendorID,gpu);});
        Label(auto?"自动 · "+Routes.Engines[engine]:(sr?srOn.Value:draft.EnableFg)?"已开启":"已关闭",678,y,106,34,14,Soft,false,true,true);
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
            var drag=Fill(sheet,"Drag",6,4,700,66,Ink).gameObject.AddComponent<WeaveDrag>();
            drag.move=delegate(Vector2 d){
                px.Value=sheet.anchoredPosition.x+d.x/scale.Value;
                py.Value=-sheet.anchoredPosition.y-d.y/scale.Value;Fit();
            };
            drag.save=delegate{Config.Save();};
            menu=false;
        }
        if(body!=null){body.gameObject.SetActive(false);Destroy(body.gameObject);}
        uiLabel=runtimeLabel=metrics=null;
        body=Box(sheet,"Controls",0,0,W,H);
        sheet.gameObject.SetActive(true);Fit();

        drawnQuality=quality.Value;drawnRate=draft.Rate;
        drawnSr=srOn.Value;drawnFg=draft.EnableFg;
        for(int j=0;j<3;j++){
            var bar=Fill(body,"Mark",28+j*10,26-j*4,7,23,j==2?Paper:Accent,false);
            bar.raycastTarget=false;bar.rectTransform.localRotation=Quaternion.Euler(0,0,-18);
        }
        Label("FrameWeave",71,10,166,33,23,Paper,true);
        Label("帧织",238,12,58,31,17,Accent,true);
        Fill(body,"GraphicsAPI",477,19,216,34,FieldBg).raycastTarget=false;
        apiLabel=Label(ApiLabel(),477,19,216,34,14,Green,true,true);
        Label(ShortName(gpu,34)+"     /     "+Screen.width+" × "+Screen.height,72,41,397,22,13,Soft);
        Key("Advanced",advanced?"返回主页":"高级设置",709,18,111,36,Advanced);
        CloseKey();
        if(advanced){DrawAdvanced();return;}
        Fill(body,"SR",Left,75,W-2*Left,190,Card);
        Label("超分辨率",36,88,108,34,19,Paper,true,control:true);
        EngineRow(true,88);
        Switch("ToggleSR",87,srOn.Value,ToggleSr,End);
        Label("画质模式",36,135,106,34,15,Soft,control:true);
        string[] levels={"超级性能","性能","均衡","质量","超高质量",draft.Sr==0?"DLAA":"原生 AA"};
        bool allowDetail=DetailAvailable&&draft.Sr==0&&(Independent||(draft.Adapter==0&&draft.Fg==0));
        if(allowDetail)levels=new[]{"超级性能","性能","均衡","质量","超高质量","DLAA","原生细节"};
        Select("Quality",levels,allowDetail&&quality.Value==5&&nativeDetail.Value?6:Array.IndexOf(QualityCodes,quality.Value),180,135,End-180,
            delegate(int i){nativeDetail.Value=i==6;quality.Value=i==6?5:QualityCodes[i];Persist();},true,1);
        if(draft.Sr==1){
            Label("FSR 版本",36,182,106,34,15,Soft,control:true);
            Select("FsrVersion",new string[]{"FSR 3.1","FSR 4 · 实验"},draft.Fsr4?1:0,180,182,492,
                delegate(int i){draft.Fsr4=i==1;});
            Label(radeon??"需 RX 6000 或更新显卡",680,182,174,34,13,radeon==null?Dim:Accent,false,true);
        }else{
        Label("DLSS 模型",36,182,106,34,15,Soft,control:true);
        Select("Model",new string[]{"自动","预设 K","预设 L","预设 M"},draft.Model,180,182,492,delegate(int i){draft.Model=i;draft.Int8=0;},draft.Sr==0);
        Label(draft.Sr!=0?"仅 DLSS 可用":draft.Int8!=0?"由 INT8 档位指定":draft.Model==0?"按画质自动选择":"指定模型 "+Routes.Models[draft.Model],680,182,174,34,14,draft.Sr==0?Accent:Dim,false,true);
        }
        string srHelp=draft.Fsr4?(dx12?"DX12 原生":"DX11 桥接至 DX12")+"，重启后由运行库选择模型。设备不支持时优先回退 FSR 3。":
            draft.Sr==1?"FSR 3.1 使用当前图形接口。画质模式调整内部渲染分辨率。":
            draft.Sr==2&&dx12?"XeSS 直接使用 DX12，首次启动需要构建着色器。":
            draft.Sr==2?"XeSS 通过 DX11 / DX12 共享纹理，首次启动需要构建着色器。":
            draft.Model==0?"自动模式下，超级性能用 L，性能用 M，其余用 K。":"手动模式保持所选画质的渲染比例，向 DLSS 请求指定模型。";
        if(!srOn.Value&&Independent)
            srHelp=Strength>0?"超分已关，独立 RCAS 锐化仍在运行。可在高级设置中关闭。":"超分已关。帧生成和 NVIDIA 神经渲染可单独开启，使用原生分辨率。";
        else if(allowDetail&&quality.Value==5&&nativeDetail.Value)
            srHelp="原生分辨率保留发丝，沿用游戏 MSAA，暂停抖动和锐化。";
        Label(srHelp,180,224,End-180,31,14,Soft,literal:true);
        Fill(body,"FG",Left,276,W-2*Left,146,Card);
        Label("帧生成",36,289,108,34,19,Paper,true,control:true);
        EngineRow(false,289);
        Switch("ToggleFG",288,draft.EnableFg,ToggleFg,End);
        Label("DLSS 预设",36,335,106,34,15,Soft,control:true);
        Select("Preset",Routes.Frames,draft.Preset,180,335,261,delegate(int i){draft.Preset=i;},draft.Fg==0,2);
        Label("倍率",478,335,56,34,15,Soft,control:true);
        bool limit=draft.Fg==1;
        Select("Rate",new string[]{"2×","3×","4×"},limit?0:draft.Rate-2,573,335,End-573,Rate);
        Label(draft.Fg==1?"FSR 3 采用 2 倍插帧，生效后暂停 dlssg_sm86 和 INT8。":
            draft.Fg==2?"XeSS 插帧使用 Intel 后端，实际倍率取决于显卡与刷新率。":
            "A  标准      B  画质优先      C  性能优先",180,376,draft.Fg==0?359:End-180,32,14,Soft,literal:true,control:true);
        if(draft.Fg==0&&!dx12){
            Label(AutoB?"B 预设必需":"实验性",549,376,104,32,13,Soft,false,true);
            uiLabel=Key("ToggleUI",UiSplitLabel(),662,376,192,32,delegate{Change(delegate{
                if(AutoB){
                    notice="B 需要无界面画面和 UI 图层。使用 ReShade 时建议改用 A 或 C。";
                    return;
                }
                uiSplit.Value=!uiSplit.Value;
                Persist();
                notice=WantsUi?"仅分离加载框和左下角菜单。使用 ReShade 时自动回退。":"已关闭手动 UI 分离。B 预设生效时会自动补层。";
            });},WantsUi,DX.uiStatus!=null,14);
        }
        Fill(body,"INT8",Left,433,W-2*Left,76,Card);
        bool allow=supported && draft.Sr==0 && draft.Fg!=1;
        Label("DLSS INT8 加速",36,441,150,28,17,Paper,true);
        Label("RTX 20 / 30",194,441,130,28,14,Accent,true);
        string why=!supported?"当前显卡不支持，保留原生精度":draft.Sr!=0?"请先选择 DLSS 超分":draft.Fg==1?"FSR 插帧会停用 INT8 补丁":"实验选项，DX11 下效果需验证";
        Label(why,36,469,420,29,14,Soft);
        Key("INT8Menu",Int8Label(draft.Int8),478,451,376,40,delegate{Change(delegate{menu=true;});},menu,allow||draft.Int8!=0);
        Label("▾",816,451,28,40,17,allow||draft.Int8!=0?Paper:Dim,false,true,true);
        string active="当前设置    "+(!srOn.Value?"超分已关":NativeDetail?"原生细节":SrLabel())+(srOn.Value&&session.Sr==0&&!NativeDetail?" "+Routes.Models[session.Model]:"")+"   /   "+(session.EnableFg?Routes.Engines[session.Fg]+(session.Fg==0?" "+Routes.Frames[session.Preset]:"")+" "+session.Rate+"×":"插帧已关");
        Footer(session.Adapter!=0?RuntimeText():active,session.LiveRate?"DLSS 插帧开关与倍率可实时切换，A/B/C 需重启。":
            session.Sr==0&&session.StartupOverride?"当前超分预设受启动配置限制，改动后需重启":
            session.LiveFgRoute?"当前后端只支持暂停和恢复，倍率与预设需重启。":"启动游戏时未加载帧生成，开启后需保存并重启。");
        if(menu){
            var shade=Fill(body,"Dismiss",0,0,W,H,Ink);
            shade.color=new Color(0,0,0,.64f);
            var dismiss=shade.gameObject.AddComponent<Button>();
            dismiss.navigation=new Navigation{mode=Navigation.Mode.None};
            dismiss.transition=Selectable.Transition.None;
            dismiss.onClick.AddListener(delegate{Change(delegate{});});
            Fill(body,"Options",470,173,392,324,Ink);
            for(int i=0;i<Routes.Labels.Length;i++){
                int k=i;
                Key("INT8"+i,Int8Label(i),478,181+i*44,376,41,delegate{Change(delegate{draft.ChooseInt8(k);});},i==draft.Int8,allow||i==0);
            }
        }
    }
    void Footer(string runtime,string hint){
        runtimeLabel=Label(runtime,24,513,355,34,14,Paper,true,literal:true);
        metrics=Label(Status(),386,513,480,34,13,Green,literal:true);
        metrics.alignment=TextAnchor.MiddleRight;
        sampleAt=0;
        bool dirty=!draft.Same(saved),pending=!saved.Same(session);
        Label(ApplyHint(dirty,hint),24,548,554,47,14,dirty||pending||notice!=null?Accent:Soft,literal:true,control:true);
        Key("Reload","重新读取",593,552,117,40,delegate{Change(Reload);});
        Key("Save","应用并保存",720,552,152,40,delegate{Change(Save);},true,CanApply());
    }
    string Int8Label(int i){
        return gpu.Contains("RTX 20")?Routes.Labels[i].Replace("INT8 2:4","INT8 稠密"):Routes.Labels[i];
    }
}
