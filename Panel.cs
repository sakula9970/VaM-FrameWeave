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
    const int W=1080,H=720,Rail=210,Right=W-24,End=W-44;
    const int Ink=0x1A1A1C,Paper=0xF7F6F4,Soft=0xB2B5BB,Dim=0xA1A4AB,Accent=0xFF9651,
              Card=0x212326,FieldBg=0x303236,Track=0x19191D,Green=0x75D5B1,
              Side=0x131416,Line=0x343639,Tint=0x39291F,Ice=0x6AD8FF;
    RectTransform sheet,body;
    Text metrics,apiLabel,uiLabel;
    bool menu;
    static readonly int[] QualityCodes={3,0,1,2,4,5};
    int drawnQuality,drawnRate,drawnWidth,drawnHeight;
    bool drawnSr,drawnFg;
    Sprite resetIcon,closeIcon;
    static Color ColorOf(int n){return new Color32((byte)(n>>16),(byte)(n>>8),(byte)n,255);}
    readonly Sprite[] roundedTiles=new Sprite[22];
    // Generate constant-radius corners once at 3x. The rail has square inner corners.
    Sprite Rounded(int radius=8){
        if(roundedTiles[radius])return roundedTiles[radius];
        bool rail=radius==21;
        int r=(rail?18:radius)*3, d=r*2+6;
        var tex=new Texture2D(d,d,TextureFormat.RGBA32,false);
        tex.wrapMode=TextureWrapMode.Clamp;
        for(int y=0;y<d;y++)for(int x=0;x<d;x++){
            float dx=rail?Mathf.Max(0,r-x-.5f):Mathf.Max(0,Mathf.Abs(x+.5f-d*.5f)-3);
            float dy=Mathf.Max(0,Mathf.Abs(y+.5f-d*.5f)-3);
            tex.SetPixel(x,y,new Color(1,1,1,Mathf.Clamp01(.5f+(r-Mathf.Sqrt(dx*dx+dy*dy))/2)));
        }
        tex.Apply(false,true);
        return roundedTiles[radius]=Sprite.Create(tex,new Rect(0,0,d,d),new Vector2(.5f,.5f),300,0,SpriteMeshType.FullRect,new Vector4(r,r,r,r));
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
    Image Surface(string name,int x,int y,int w,int h,int color=Card,int radius=14,int edge=Line){
        var border=Fill(body,name+"Edge",x,y,w,h,edge);
        border.sprite=Rounded(radius);border.raycastTarget=false;
        var face=Fill(body,name,x+1,y+1,w-2,h-2,color);
        face.sprite=Rounded(radius-1);
        return face;
    }
    void Rule(int x,int y,int w){Fill(body,"Line",x,y,w,1,Line,false).raycastTarget=false;}
    void Disc(Transform root,string name,int x,int y,int d,int color){
        var dot=Fill(root,name,x,y,d,d,color,false);
        dot.sprite=Pill();dot.raycastTarget=false;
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
            colors.pressedColor=new Color(.8f,.8f,.8f,1); colors.fadeDuration=motion.Value?.12f:0; b.colors=colors;
            b.onClick.AddListener(delegate {click();});
        }
        return bg;
    }
    Text Key(string id,string label,int x,int y,int w,int h,Action click,bool selected=false,bool enabled=true,int size=15,bool flat=false){
        bool primary=id=="Save"||id=="ConfirmNumber"||id=="Trace";
        var b=ButtonBase(id,x,y,w,h,click,selected,enabled,flat);
        if(selected&&!primary&&enabled)b.color=ColorOf(Tint);
        if(!enabled)b.color=ColorOf(primary?0x794C30:0x1E1F21);
        return Label(label,x+4,y,w-8,h,size,primary?Side:!enabled?Dim:selected?Accent:Soft,selected,true,true);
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
        var bg=ButtonBase("Close",1018,24,37,37,Close,false,true,true);bg.color=ColorOf(Ink);
        if(closeIcon==null){
            // Mirror a round-ended diagonal about both axes, independent of font metrics.
            var tex=new Texture2D(64,64,TextureFormat.RGBA32,true);
            tex.wrapMode=TextureWrapMode.Clamp;
            tex.filterMode=FilterMode.Trilinear;
            for(int y=0;y<64;y++)for(int x=0;x<64;x++){
                float u=Mathf.Abs(x-31.5f),v=Mathf.Abs(y-31.5f);
                float t=Mathf.Min(22f,(u+v)*.5f);
                float d=Mathf.Sqrt((u-t)*(u-t)+(v-t)*(v-t));
                tex.SetPixel(x,y,new Color(1,1,1,Mathf.Clamp01(3.1f-d)));
            }
            tex.Apply(true,true);
            closeIcon=Sprite.Create(tex,new Rect(0,0,64,64),new Vector2(.5f,.5f),100,0,SpriteMeshType.FullRect);
        }
        CenterMark(bg.transform,"Cross",17,17,Soft).sprite=closeIcon;
    }
    void Switch(string id,int y,bool on,Action change,int right=709){
        // The interactive area is larger than the visible 43 x 24 switch.
        var bg=ButtonBase(id,right-47,y,51,36,delegate{
            slideId=id;slideStart=Time.unscaledTime;slideFrom=on;
            Change(change);
        },false,true,true);
        bg.color=Color.clear;
        var track=Fill(bg.transform,"SwitchTrack",4,6,43,24,on?Accent:0x535760);
        track.sprite=Rounded(12);track.raycastTarget=false;
        bg.GetComponent<Button>().targetGraphic=track;
        var thumb=Fill(track.transform,"Thumb",on?22:3,3,18,18,on?0x171719:0xFAFAFA,false);
        thumb.sprite=Pill();thumb.raycastTarget=false;
        if(slideId==id&&motion.Value&&on!=slideFrom&&Time.unscaledTime-slideStart<.16f){
            slideThumb=thumb.rectTransform;
            AnimateControls();
        }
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
        var hit=Fill(body,id+"Reset",x,y,30,34,Card,false);hit.color=Color.clear;
        var icon=CenterMark(hit.transform,"Arrow",15,15,enabled?Accent:Dim);
        icon.sprite=ResetIcon();
        if(!enabled)return;
        var b=hit.gameObject.AddComponent<Button>();b.targetGraphic=icon;
        b.navigation=new Navigation{mode=Navigation.Mode.None};
        b.onClick.AddListener(delegate{Change(reset);});
    }
    void Select(string id,string[] choices,int value,int x,int y,int width,Action<int> change,bool enabled=true,int reset=0){
        Surface(id+"Bar",x,y-3,width,40,Track,9);
        if(value!=reset&&enabled)ResetKey(id,x-36,y,delegate{change(reset);},true);
        int n=choices.Length;
        for(int i=0;i<n;i++){
            int k=i,left=(width-6)*i/n,right=(width-6)*(i+1)/n;
            bool available=enabled && !(id=="FsrVersion"&&i==1&&radeon==null) && !(id=="Rate" && i>0 && draft.Fg==1);
            var tile=Fill(body,id+k,x+3+left,y,right-left,34,!available?(value==k?FieldBg:Track):value==k?Tint:Track);
            if(available){
                var button=tile.gameObject.AddComponent<Button>();button.targetGraphic=tile;
                button.navigation=new Navigation{mode=Navigation.Mode.None};
                button.onClick.AddListener(delegate{Change(delegate{change(k);});});
                ColorBlock c=button.colors;c.highlightedColor=value==k?Color.white:new Color(2.1f,2.1f,2.1f,1);button.colors=c;
            }
            Label(choices[k],x+left+5,y,right-left-4,34,15,!available?(value==k?Soft:Dim):value==k?Accent:Soft,value==k,true,true);
        }
    }
    void Footer(string hint){
        Rule(Rail,646,W-Rail-1);
        bool dirty=!draft.Same(saved),pending=session.RestartItems(draft).Length!=0;
        bool warn=dirty||pending||notice!=null||waitingFg;
        var state=ButtonBase("Changes",241,653,572,61,ShowChanges,false,true,true);state.color=ColorOf(Ink);
        Glyph(warn?14:13,241,674,18,warn?Accent:Green);
        Label(ApplyHint(dirty,hint),268,654,516,57,14,warn?Accent:Soft,literal:true,control:true);
        Glyph(9,785,675,16,warn?Accent:Dim);
        var reload=ButtonBase("Reload",825,663,113,40,delegate{Change(Reload);},false,!waitingFg,true);
        reload.color=ColorOf(Card);
        CenterMark(reload.transform,"Undo",16,16,dirty?Soft:Dim).sprite=ResetIcon();
        reload.transform.GetChild(0).GetComponent<RectTransform>().anchoredPosition=new Vector2(-34,0);
        Label(dirty?"撤销更改":"重新读取",857,663,76,40,14,dirty?Paper:Dim,false,true);
        Key("Save","应用并保存",947,663,102,40,delegate{Change(Save);},true,CanApply(),14);
        sampleAt=0;
    }
    string Int8Label(int i){
        return gpu.Contains("RTX 20")?Routes.Labels[i].Replace("INT8 2:4","INT8 稠密"):Routes.Labels[i];
    }
}
