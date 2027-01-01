using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

// OptiScaler reads both routes before BepInEx starts. Select the input API
// at runtime and always write both routes together for the next launch.
public sealed class Routes
{
    public static readonly string[] Engines = {"DLSS","FSR","XeSS"};
    public static readonly string[] Models = {"自动","K","L","M"};
    public static readonly string[] Frames = {"A","B","C"};
    public static readonly string[] Modes = {"Off","Auto-INT8","Auto-PERF","M-INT8","M-PERF","L-INT8","L-PERF"};
    public static readonly string[] Labels = {"关闭（原版 FP16）","自动 · 精度（INT8）","自动 · 性能（INT8 2:4）",
        "预设 M · 精度（INT8）","预设 M · 性能（INT8 2:4）","预设 L · 精度（INT8）","预设 L · 性能（INT8 2:4）"};
    static readonly string[] Upscalers = {"dlss","fsr31","xess"};
    public bool Fsr4;
    public static string RadeonModel(int vendor,string name){
        if(vendor!=0x1002)return null;
        var m=Regex.Match(name??"", @"\bRX\s*([6-9])\d{3}(?:[A-Z]{0,3})\b",RegexOptions.IgnoreCase);
        if(!m.Success)return null;
        switch(m.Groups[1].Value){
            case "6":return "RDNA 2 · INT8";
            case "7":return "RDNA 3 · INT8";
            case "9":return "RDNA 4 · FP8";
            default:return "驱动自动选择";
        }
    }
    public string Upscaler(bool dx12){
        if(Sr==1&&Fsr4)return dx12?"ffx":"ffx_12";
        return Upscalers[Sr]+(!dx12&&(Adapter==1||Sr==2)?"_12":"");
    }
    public bool Bridge(bool dx12){
        return !dx12 && (EnableFg || LiveFgRoute || Adapter==1 || bridgeInput || Fsr4 || Sr==2);
    }
    bool bridgeInput;
    public bool NeedsNativeInput(bool srEnabled,bool nativeDetail,bool fgTransition){
        return (!srEnabled||nativeDetail)&&(EnableFg||Adapter==1||Adapter==3||fgTransition);
    }
    public void SetLiveNr(int adapter,Neural values){
        Adapter=adapter;Nr=values;
        bridgeInput=Upscaler(false).EndsWith("_12",StringComparison.Ordinal);
    }
    // With override off OptiScaler may replace all six NGX hints with a
    // driver preset. Override on + unset presets passes our hints through.
    public bool StartupOverride {get;private set;}
    public bool LiveFgRoute {get;private set;}
    bool dlssgInput,stockInput,shortcut;
    public bool LiveXe {get;private set;}
    public bool StockXe {get{return Fg==2&&!Enhanced;}}
    public bool LiveRate {get;private set;}
    public void DisableFgRoute(){
        EnableFg=LiveRate=LiveFgRoute=LiveXe=dlssgInput=stockInput=shortcut=false;
    }
    public void DetectLiveRate(bool available){
        DetectLiveRate(available,false,false);
    }
    public void DetectLiveRate(bool available,bool extended,bool stock){
        LiveRate=(available&&dlssgInput)||(stock&&stockInput);
        LiveXe=LiveRate&&(Enhanced&&extended||StockXe);
        LiveFgRoute=LiveRate||shortcut;
    }
    public bool CanSwitchFg(Routes next){
        return LiveFgRoute&&Fg==next.Fg&&Enhanced==next.Enhanced&&(Fg==0||LiveXe);
    }
    public bool CanChangeRate(Routes next){
        return CanSetRate(next)&&(Rate!=next.Rate||XeTarget!=next.XeTarget);
    }
    public bool CanSetRate(Routes next){
        if(!LiveRate||Fg!=next.Fg||Enhanced!=next.Enhanced)return false;
        int max=Enhanced&&LiveXe?6:4;
        return Rate>=2&&Rate<=max&&next.Rate>=2&&next.Rate<=max&&
            (Enhanced&&LiveXe||XeTarget==0&&next.XeTarget==0);
    }
    public bool CanToggleFg(Routes next){
        return CanSwitchFg(next)&&EnableFg!=next.EnableFg;
    }
    static readonly string[] Ids = {"0","11","12","13"};
    public int Sr,Fg,Model,Preset,Int8;
    public const string XeProvider="dlssg-to-xefg";
    public static readonly int[] XeTargets={90,120,144,165,240};
    public bool XeEnhanced;
    public int XeTarget;
    public bool Enhanced {get{return Fg==2&&XeEnhanced;}}
    public string FgName {get{return Enhanced?"XeSS 增强":Engines[Fg];}}
    public string RateLabel {get{return XeTarget>0?"自动 "+XeTarget+" FPS":Rate+"×";}}
    public static bool IsXeProvider(string name){return String.Equals(name,XeProvider,StringComparison.OrdinalIgnoreCase);}
    public void ChooseXe(bool enhanced){
        XeEnhanced=enhanced;
        if(!enhanced){XeTarget=0;Rate=Math.Min(Rate,4);}
        else Int8=0;
    }
    // DLSS-G B requires both HUDLess and UI, even with no visible HUD.
    public bool RequiresUiLayers(bool dx12){return !dx12 && Fg==0 && Preset==1;}
    public bool AutoSr,AutoFg,EnableFg;
    public int Rate=2,Adapter;
    public Neural Nr=new Neural();
    // Region order is part of the 1.0.3 mask renderer ABI.
    internal static readonly string[] Regions={"Scene","Head","Torso","Limbs","Genitals","Clothing"};
    internal static readonly string[] Channels={"Intensity","Tone","Structure"};
    static readonly Neural.Spec[] legacyFields=LegacySchema();
    static Neural.Spec[] LegacySchema(){
        var fields=new System.Collections.Generic.List<Neural.Spec>{
            new Neural.Spec("Style","基础风格",0,0,2,false),
            new Neural.Spec("Intensity","画面混合",100),
            new Neural.Spec("LocalTone","局部色调",100,0,200),
            new Neural.Spec("LocalStructure","局部结构",100,0,200),
            new Neural.Spec("Passes","处理次数",1,1,3,false),
            new Neural.Spec("NRBeforeDLSS","处理顺序",1,0,1,false),
            new Neural.Spec("ControlMask","分区控制",0,0,1,false),
            new Neural.Spec("Softness","边缘柔化",12,0,64,false)
        };
        foreach(string region in Regions){
            fields.Add(new Neural.Spec(region+"Intensity","强度乘数",100));
            fields.Add(new Neural.Spec(region+"Tone","色调乘数",100,0,200));
            fields.Add(new Neural.Spec(region+"Structure","结构乘数",100,0,200));
        }
        return fields.ToArray();
    }
    public static Neural LegacyDefaults(){return new Neural(legacyFields);}
    public static Neural ImportLegacy(Ini cfg){
        var n=LegacyDefaults();
        foreach(var spec in legacyFields){
            string key=spec.Id;
            string section=key.StartsWith("Local",StringComparison.Ordinal)?"Strength":
                key=="Intensity"||key=="Passes"||key=="Style"||key=="NRBeforeDLSS"?"General":"Mask";
            n[key]=spec.Decode(cfg.Optional(section,key));
        }
        return n;
    }
    public Neural Legacy=LegacyDefaults();
    public Routes Copy() {var copy=(Routes)MemberwiseClone();copy.Nr=Nr.Copy();copy.Legacy=Legacy.Copy();return copy;}
    public bool CanChangeModel(Routes next){
        return Sr==0 && next.Sr==0 && !StartupOverride && Int8==0 && next.Int8==0;
    }
    public void ApplyLive(Routes next){
        if(CanChangeModel(next))Model=next.Model;
        if(Sr==next.Sr)AutoSr=next.AutoSr;
        if(Fg==next.Fg)AutoFg=next.AutoFg;
    }
    public string RestartItems(Routes next){
        var items=new System.Collections.Generic.List<string>();
        if(Sr!=next.Sr)items.Add("超分引擎");
        else if(Fsr4!=next.Fsr4)items.Add("FSR 版本");
        else if(Model!=next.Model&&!CanChangeModel(next))items.Add("超分模型");
        if(Int8!=next.Int8)items.Add("INT8");
        if(Fg!=next.Fg||(EnableFg!=next.EnableFg&&!CanToggleFg(next)))items.Add("帧生成");
        else if(Enhanced!=next.Enhanced)items.Add("XeSS 后端");
        if(XeTarget!=next.XeTarget&&!CanSetRate(next))items.Add("自动倍率");
        if(Preset!=next.Preset)items.Add("插帧预设");
        if(Rate!=next.Rate&&!CanChangeRate(next))items.Add("倍率");
        if(Adapter!=next.Adapter||!Nr.Same(next.Nr))items.Add("神经渲染");
        return String.Join("、",items.ToArray());
    }
    public bool Same(Routes b) {return Sr==b.Sr && Fsr4==b.Fsr4 && Fg==b.Fg && XeEnhanced==b.XeEnhanced && XeTarget==b.XeTarget && Model==b.Model && Preset==b.Preset && Int8==b.Int8 && AutoSr==b.AutoSr && AutoFg==b.AutoFg && EnableFg==b.EnableFg && Rate==b.Rate && Adapter==b.Adapter && Nr.Same(b.Nr) && Legacy.Same(b.Legacy);}
    public static bool SupportsInt8(int vendor,string name) {
        return vendor==0x10de && Regex.IsMatch(name??"", @"\bGeForce\s+RTX\s+(20|30)\d\d\b", RegexOptions.IgnoreCase);
    }
    public void ChooseSr(int i) { AutoSr=false; Sr=i; Fsr4=false; if(i!=0) {Int8=0; Model=0;} }
    public void ChooseFg(int i) { AutoFg=false; Fg=i; if(i!=2)ChooseXe(false); if(i==1){Int8=0;Rate=2;} }
    public void SelectEngine(bool sr,int choice,int vendor,string name) {
        int recommended=vendor==0x10de && (name??"").IndexOf("RTX",StringComparison.OrdinalIgnoreCase)>=0 ? 0 :
            sr && vendor==0x8086 ? 2 : 1;
        int engine=choice==0?recommended:choice-1;
        if(sr){ ChooseSr(engine);AutoSr=choice==0;Fsr4=engine==1&&RadeonModel(vendor,name)!=null; }
        else { ChooseFg(engine);AutoFg=choice==0; }
    }
    public void ChooseInt8(int i) {
        Int8=i;
        if(i>0) Model=i<3 ? 0 : i<5 ? 3 : 2;
    }
    public void Validate(bool supported) {
        Nr.Validate();Legacy.Validate();
        if(Rate<2||Rate>(Enhanced?6:4)||Adapter<0||Adapter>3)
            throw new InvalidDataException("无效的倍率或神经渲染配置");
        if((XeEnhanced&&Fg!=2)||(XeTarget!=0&&(!Enhanced||Rate!=2||Array.IndexOf(XeTargets,XeTarget)<0)))
            throw new InvalidDataException("无效的 XeSS 增强配置");
        if(Sr<0||Sr>2||Fg<0||Fg>2||Preset<0||Preset>2||Model<0||Model>3||Int8<0||Int8>6)
            throw new InvalidDataException("未知的引擎或预设");
        if(Fsr4&&Sr!=1)throw new InvalidDataException("FSR 4 仅用于 FSR 超分");
        if(Sr!=0 && Model!=0) throw new InvalidDataException("超分模型只能用于 DLSS");
        if(Int8!=0 && (!supported || Sr!=0 || Fg==1 || Enhanced || Model!=(Int8<3?0:Int8<5?3:2)))
            throw new InvalidDataException("INT8 需要 RTX 20/30、DLSS 超分及兼容的帧生成引擎");
    }
    public static Routes Read(Ini o,Ini s) {return Read(o,s,false);}
    public static Routes Read(Ini o,Ini s,bool dx12) {
        var r=new Routes();
        string input=o.Get("Upscalers",dx12?"Dx12Upscaler":"Dx11Upscaler").ToLowerInvariant();
        r.bridgeInput=!dx12&&input.EndsWith("_12",StringComparison.Ordinal);
        r.Sr=Array.IndexOf(Upscalers,r.bridgeInput?input.Substring(0,input.Length-3):input);
        if(input=="ffx"||input=="ffx_12"){
            r.Sr=1;r.Fsr4=o.Optional("FrameWeave","FsrVersion")!="3";
        }
        r.AutoSr=Boolean.Parse(o.Get("FrameWeave","AutoSr"));
        r.AutoFg=Boolean.Parse(o.Get("FrameWeave","AutoFg"));
        r.Fg=Array.IndexOf(Engines,o.Get("FrameWeave","Generator"));
        r.XeEnhanced=r.Fg==2&&String.Equals(o.Optional("FrameWeave","XeEnhanced"),"true",StringComparison.OrdinalIgnoreCase);
        if(r.Enhanced)r.XeTarget=int.Parse(o.Optional("FrameWeave","XeTarget")??"0");
        r.EnableFg=o.Get("FrameGen","Enabled")=="true";
        string key=o.Optional("Menu","FGShortcutKey");
        bool custom=IsXeProvider(o.Optional("FrameGen","FGNvngxReplacement"));
        r.dlssgInput=!dx12&&r.EnableFg&&(r.Fg==0&&!custom||r.Enhanced&&custom)&&o.Get("FrameGen","FGInput")=="upscaler"&&
            o.Get("FrameGen","FGOutput")=="dlssg"&&
            !String.Equals(o.Optional("DLSSG","ForceDMFG"),"true",StringComparison.OrdinalIgnoreCase);
        r.stockInput=!dx12&&r.EnableFg&&r.StockXe&&o.Get("FrameGen","FGInput")=="upscaler"&&
            o.Get("FrameGen","FGOutput")=="xefg"&&
            !String.Equals(o.Optional("XeFG","DynamicMFG"),"true",StringComparison.OrdinalIgnoreCase);
        r.LiveFgRoute=r.shortcut=r.dlssgInput&&r.Fg==0&&(key=="0x87"||key=="135");
        r.Rate=1+int.Parse(o.Get("DLSSG","InterpolationCount"));
        r.Adapter=int.Parse(o.Get("FrameWeave","Adapter"));
        r.Nr.Read(o);
        foreach(var field in legacyFields){
            string keyName=field.Id;
            string v=o.Optional("FrameWeave","Legacy"+keyName);
            if(v!=null)r.Legacy[keyName]=int.Parse(v,System.Globalization.CultureInfo.InvariantCulture);
        }
        bool useOverride=Boolean.Parse(o.Get("DLSS","RenderPresetOverride"));
        string all=o.Get("DLSS","RenderPresetForAll");
        bool fixedPreset=useOverride&&!all.Equals("auto",StringComparison.OrdinalIgnoreCase);
        r.StartupOverride=!useOverride||fixedPreset;
        foreach(string suffix in PresetSlots){
            string preset=o.Optional("DLSS","RenderPreset"+suffix);
            if(preset!=null&&!preset.Equals("auto",StringComparison.OrdinalIgnoreCase))r.StartupOverride=true;
        }
        r.Model=Array.IndexOf(Ids,fixedPreset?all:
            (o.Optional("FrameWeave","SrPreset")??"0"));
        r.Preset=Array.IndexOf(Frames,s.Get("DLSSG","Preset"));
        r.Int8=Array.IndexOf(Modes,s.Get("SuperResolution","Mode"));
        r.Validate(true);
        return r;
    }
    static readonly string[] PresetSlots={"DLAA","UltraQuality","Quality","Balanced","Performance","UltraPerformance"};
    public void Render(Ini o,Ini s,bool supported) {
        Validate(supported);
        bool fsr=Fg==1;
        o.Set("Upscalers","Dx11Upscaler",Upscaler(false));
        o.Put("Upscalers","Dx12Upscaler",Upscaler(true));
        o.Put("FrameWeave","FsrVersion",Fsr4?"4":"3");
        o.Set("FrameWeave","Adapter",Adapter.ToString());
        o.Set("DlssNr","Enabled",Adapter==1?"true":"false");
        Nr.Write(o);
        if(Adapter==3||!Legacy.Same(LegacyDefaults())||o.Optional("FrameWeave","LegacyStyle")!=null)
            foreach(var field in legacyFields)o.Put("FrameWeave","Legacy"+field.Id,Legacy[field.Id].ToString(System.Globalization.CultureInfo.InvariantCulture));
        o.Set("FrameGen","Enabled",EnableFg?"true":"false");
        o.Set("FrameGen","FGInput",EnableFg?"upscaler":"nofg");
        o.Set("FrameGen","FGOutput",EnableFg?(Enhanced?"dlssg":new string[]{"dlssg","fsrfg","xefg"}[Fg]):"nofg");
        string provider=o.Optional("FrameGen","FGNvngxReplacement");
        if(Enhanced&&EnableFg){
            if(!IsXeProvider(provider)&&provider!=null&&!String.Equals(provider,"none",StringComparison.OrdinalIgnoreCase)
                &&!String.Equals(provider,"auto",StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("已有其他 FG 替换组件，请先在 OptiScaler 中停用");
            if(String.Equals(o.Optional("DLSSG","ForceDMFG"),"true",StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("请先关闭 OptiScaler 的 ForceDMFG");
            o.Put("FrameGen","FGNvngxReplacement",XeProvider);
        }else if(IsXeProvider(provider))o.Set("FrameGen","FGNvngxReplacement","None");
        if(Enhanced||o.Optional("FrameWeave","XeEnhanced")!=null){
            o.Put("FrameWeave","XeEnhanced",Enhanced?"true":"false");
            o.Put("FrameWeave","XeTarget",XeTarget.ToString());
        }
        string key=o.Optional("Menu","FGShortcutKey");
        if(Fg==0&&(key==null||key=="auto"))o.Put("Menu","FGShortcutKey","0x87");
        o.Set("DLSSG","InterpolationCount",(Rate-1).ToString());
        o.Set("XeFG","InterpolationCount",(Math.Min(Rate,4)-1).ToString());
        o.Set("FrameWeave","AutoSr",AutoSr?"true":"false");
        o.Set("FrameWeave","AutoFg",AutoFg?"true":"false");
        // WeaveDX passes the preset on each feature creation, including after
        // startup. Preserve the old static override for the SM86 INT8 modes.
        bool pinned=Int8!=0 && Model>0;
        o.Put("FrameWeave","SrPreset",Ids[Model]);
        o.Set("DLSS","RenderPresetOverride",Sr==0?"true":"false");
        o.Set("DLSS","RenderPresetForAll",pinned?Ids[Model]:"auto");
        if(Sr==0)foreach(string suffix in PresetSlots)
            if(o.Optional("DLSS","RenderPreset"+suffix)!=null)o.Set("DLSS","RenderPreset"+suffix,"auto");
        o.Set("DLSS","UseGenericAppIdWithDlss",Sr==0?"true":"false");
        o.Set("FrameWeave","Generator",Engines[Fg]);
        s.Set("General","Enabled",fsr||Fg==2?"0":"1");
        s.Set("FrameGeneration","Engine","DLSS");
        s.Set("DLSSG","Preset",Frames[Preset]);
        s.Set("SuperResolution","Mode",Modes[Int8]);
        if(!Same(Read(o,s))||!Same(Read(o,s,true))) throw new InvalidDataException("配置回读失败");
    }
}
// Only use stable foreground base-frame samples. Changing the multiplier
// recreates the provider's context, so do not chase brief dips or jitter.
public sealed class XeRatePlan {
    int last,streak;
    public void Reset(){last=streak=0;}
    public int Observe(int target,int current,double fps){
        if(target<=0||current<2||current>4||!(fps>=15&&fps<=1000)){Reset();return 0;}
        double ratio=target/fps;
        int choice=ratio>current+.65&&current<4?current+1:
                   ratio<current-.65&&current>2?current-1:current;
        if(choice==current){Reset();return 0;}
        if(choice!=last){last=choice;streak=0;}
        if(++streak<3)return 0;
        Reset();return choice;
    }
}
public sealed class Ini
{
    public string Data;
    public Ini(string text){Data=text;}
    Group Value(string group,string key,out int index) {
        bool inside=false,seen=false;
        Group found=null;
        index=-1;
        foreach(Match m in Regex.Matches(Data,@"(?m)^[^\r\n]+")){
            string line=m.Value.TrimStart('\ufeff',' ','\t').Split(';','#')[0].Trim();
            if(line.StartsWith("[")){
                inside=String.Equals(line,"["+group+"]",StringComparison.OrdinalIgnoreCase);
                if(inside && seen) throw new InvalidDataException("重复配置段 "+group);
                if(inside)seen=true;
            }else if(inside){
                Match v=Regex.Match(m.Value,@"^[ \t]*"+Regex.Escape(key)+@"[ \t]*=[ \t]*([^#;\s]+)[ \t]*(?:[;#].*)?$",RegexOptions.IgnoreCase);
                if(!v.Success)continue;
                if(found!=null)throw new InvalidDataException("重复配置 "+key);
                found=v.Groups[1];
                index=m.Index+found.Index;
            }
        }
        return found;
    }
    public string Optional(string group,string key){int index;var g=Value(group,key,out index);return g==null?null:g.Value;}
    public string Get(string group,string key){
        var value=Optional(group,key);
        if(value==null)throw new InvalidDataException("找不到配置 "+group+" / "+key);
        return value;
    }
    public void Put(string group,string key,string v){
        if(Optional(group,key)!=null){Set(group,key,v);return;}
        var header=Regex.Match(Data,@"(?im)^[\uFEFF \t]*\["+Regex.Escape(group)+@"\][ \t]*(?:[;#][^\r\n]*)?",RegexOptions.IgnoreCase);
        if(!header.Success)throw new InvalidDataException("找不到配置段 "+group);
        Data=Data.Insert(header.Index+header.Length,(Data.Contains("\r\n")?"\r\n":"\n")+key+"="+v);
    }
    public void Set(string group,string key,string v){
        int index;
        Group g=Value(group,key,out index);
        if(g==null)throw new InvalidDataException("找不到配置 "+group+" / "+key);
        Data=Data.Remove(index,g.Length).Insert(index,v);
    }
}
public sealed class RouteStore
{
    readonly string root,op,sm;
    readonly bool dx12;
    string first,second,autoImage;
    long checkedAt;
    // SaveXeFG rewrites its startup snapshot during feature recreation. Only
    // replace an exact known snapshot, never merge arbitrary changes on a timer.
    public bool RepairRewrite(){
        if(autoImage==null || autoImage==first)return false;
        long time=File.GetLastWriteTimeUtc(op).Ticks;
        if(time==checkedAt)return false;
        string live=Load(op);checkedAt=time;
        if(live!=autoImage || Load(sm)!=second)return false;
        Replace(op,live,first);return true;
    }
    static readonly Encoding Utf8=new UTF8Encoding(false,true);
    public RouteStore(string folder,bool useDx12=false){
        dx12=useDx12;
        root=folder; op=Path.Combine(root,"OptiScaler.ini"); sm=Path.Combine(root,"dlssg_sm86.ini");
    }
    static string Load(string path){
        FileInfo f=new FileInfo(path);
        if(!f.Exists || f.Length>131072 || (f.Attributes & FileAttributes.ReparsePoint)!=0)
            throw new IOException("请检查 "+f.Name);
        return Utf8.GetString(File.ReadAllBytes(path));
    }
    public Routes Read(){
        string a=Load(op), b=Load(sm);
        Routes r=Routes.Read(new Ini(a),new Ini(b),dx12);
        if(autoImage==null && a.Contains("JitteredMV") && a.Contains("HighResMV"))autoImage=a;
        first=a; second=b;
        return r;
    }
    // Recovery must not run the regular settings migration or touch the model INI.
    public Routes RecoverFg(){
        string raw=Load(op);
        var ini=new Ini(raw);
        ini.Set("FrameGen","Enabled","false");
        ini.Set("FrameGen","FGInput","nofg");
        ini.Set("FrameGen","FGOutput","nofg");
        if(Routes.IsXeProvider(ini.Optional("FrameGen","FGNvngxReplacement")))ini.Set("FrameGen","FGNvngxReplacement","None");
        Routes.Read(ini,new Ini(Load(sm)),dx12);
        Replace(op,raw,ini.Data);
        return Read();
    }
    static void Replace(string path,string expected,string text){
        if(expected==text)return;
        string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            File.WriteAllBytes(temp,Utf8.GetBytes(text));
            if(Load(path)!=expected) throw new IOException("外部配置已变化，请重新读取");
            File.Replace(temp,path,null);
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }
    public void Save(Routes next,bool supported){
        RepairRewrite();
        // OptiScaler rewrites whitespace and adds XeFG defaults on feature creation.
        // Rebase only if no setting owned by this panel has changed.
        string live=Load(op);
        if(first!=live){
            var disk=new Ini(live);var original=new Ini(first);
            if(!Routes.Read(disk,new Ini(second)).Same(Routes.Read(original,new Ini(second))) ||
                disk.Optional("FrameWeave","FsrVersion")!=original.Optional("FrameWeave","FsrVersion") ||
                disk.Get("DlssNr","Enabled")!=original.Get("DlssNr","Enabled") ||
                disk.Get("DLSS","RenderPresetOverride")!=original.Get("DLSS","RenderPresetOverride") ||
                disk.Get("Upscalers","Dx11Upscaler")!=original.Get("Upscalers","Dx11Upscaler") ||
                disk.Optional("Upscalers","Dx12Upscaler")!=original.Optional("Upscalers","Dx12Upscaler") ||
                disk.Get("FrameGen","FGOutput")!=original.Get("FrameGen","FGOutput") ||
                disk.Optional("FrameGen","FGNvngxReplacement")!=original.Optional("FrameGen","FGNvngxReplacement") ||
                disk.Get("FrameGen","FGInput")!=original.Get("FrameGen","FGInput"))
                throw new IOException("外部配置已变化，请重新读取");
            if(live.Contains("JitteredMV") && live.Contains("HighResMV"))autoImage=live;
            first=live;
        }
        var a=new Ini(first); var b=new Ini(second);
        next.Render(a,b,supported);
        if(Load(op)!=first || Load(sm)!=second) throw new IOException("外部配置已变化，请重新读取");
        string backup=Path.Combine(root,Array.IndexOf(Environment.GetCommandLineArgs(),"-weaveCheck")>=0?@"PluginBackups\FrameWeave\test":@"PluginBackups\FrameWeave\last");
        Directory.CreateDirectory(backup);
        File.WriteAllBytes(Path.Combine(backup,"OptiScaler.ini"),Utf8.GetBytes(first));
        File.WriteAllBytes(Path.Combine(backup,"dlssg_sm86.ini"),Utf8.GetBytes(second));
        bool wroteA=false,wroteB=false;
        try{
            Replace(op,first,a.Data); wroteA=true;
            Replace(sm,second,b.Data); wroteB=true;
            if(Load(op)!=a.Data || Load(sm)!=b.Data)throw new IOException("保存后内容不符");
            first=a.Data; second=b.Data;
        }catch{
            try{if(wroteB)Replace(sm,b.Data,second);}
            finally{if(wroteA)Replace(op,a.Data,first);}
            throw;
        }
    }
}
