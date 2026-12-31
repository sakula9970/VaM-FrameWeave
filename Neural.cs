using System;
using System.IO;
using System.Globalization;
using System.Collections.Generic;

public sealed class Neural
{
    public sealed class Spec
    {
        public readonly string Id,Title;
        public readonly int Min,Max,Default;
        public readonly bool Fraction,Flag;
        public Spec(string key,string title,int value,int min=0,int max=100,bool fraction=true){
            Id=key;Title=title;Default=value;Min=min;Max=max;Fraction=fraction;Flag=!fraction&&min==0&&max==1;
        }
        public string Encode(int value){
            if(value<Min||value>Max)throw new InvalidDataException("参数超出范围 "+Title);
            if(Flag)return value==1?"true":"false";
            if(Id=="SkinStructure"&&value==-1)return "-1";
            return Fraction?(value/100m).ToString("0.0#",CultureInfo.InvariantCulture):value.ToString(CultureInfo.InvariantCulture);
        }
        public int Decode(string text){
            if(String.IsNullOrEmpty(text)||text=="auto")return Default;
            if(Flag)return Boolean.Parse(text)?1:0;
            decimal d=Decimal.Parse(text,NumberStyles.Float,CultureInfo.InvariantCulture);
            if(Id=="SkinStructure"&&d==-1)return -1;
            if(Fraction)d*=100;
            if(d<Min||d>Max||(Id=="SkinStructure"&&d<0))throw new InvalidDataException("无效参数 "+Title);
            return Decimal.ToInt32(Decimal.Round(d,0,MidpointRounding.AwayFromZero));
        }
    }
    public static readonly Spec[] Fields={
        new Spec("Intensity","整体强度",60,0,200),
        new Spec("LocalTone","局部色调",100,0,200),
        new Spec("LocalStructure","局部结构",100,0,200),
        new Spec("SkinStructure","皮肤结构",-1,-1,200),
        new Spec("TransferStrength","画面混合",100,0,200),
        new Spec("ColourStrength","颜色混合",100),
        new Spec("HaloSuppression","亮物暗圈",0),
        new Spec("HaloBrightSuppression","暗物暗圈",0),
        new Spec("SkinDetail","皮肤细节",100),
        new Spec("SkinColour","皮肤颜色",100),
        new Spec("EnvironmentDetail","环境细节",100),
        new Spec("EnvironmentColour","环境颜色",100),
        new Spec("AutoMask","自动蒙版",1,0,1,false),
        new Spec("SkinProtection","肤色保护",0,0,1,false),
        new Spec("HaloRadius","边缘半径",2,1,4,false),
        new Spec("Style","基础风格",0,0,2,false),
        new Spec("WorkingScale","计算比例",50,25,200),
        new Spec("Preset","模型",25,25,28,false),
        new Spec("Passes","处理次数",1,1,3,false),
        new Spec("RunBeforeSR","处理顺序",0,0,1,false),
        new Spec("ShowSkinMask","显示蒙版",0,0,1,false),
        new Spec("Transfer","重建方法",1,0,5,false),
        new Spec("WhitePointScale","白点倍率",100,25,200),
        new Spec("MaxRatio","明暗限幅",200,100,400)
    };
    readonly Dictionary<string,int> values=new Dictionary<string,int>();
    public int this[string id] { get{return values[id];} set{values[id]=value;} }
    readonly Spec[] schema;
    public Neural():this(Fields){}
    internal Neural(Spec[] specs){schema=specs;foreach(var f in schema)this[f.Id]=f.Default;}
    internal Spec Find(string id){return Array.Find(schema,delegate(Spec f){return f.Id==id;});}
    public Neural Copy(){var n=new Neural(schema);foreach(var f in schema)n[f.Id]=this[f.Id];return n;}
    public bool Same(Neural b){if(schema!=b.schema)return false;foreach(var f in schema)if(this[f.Id]!=b[f.Id])return false;return true;}
    public void Validate(){foreach(var f in schema)f.Encode(this[f.Id]);}
    public void Read(Ini ini){
        foreach(var f in Fields)this[f.Id]=f.Decode(ini.Optional("DlssNr",f.Id));
        Validate();
    }
    public void Write(Ini ini){
        foreach(var f in Fields)ini.Put("DlssNr",f.Id,f.Encode(this[f.Id]));
    }
    // Leave hardware, model, workload, reconstruction, preview and HDR calibration alone.
    static readonly string[] lookKeys={"Style","Intensity","LocalTone","LocalStructure","SkinStructure",
        "TransferStrength","ColourStrength","AutoMask","SkinProtection","SkinDetail","SkinColour",
        "EnvironmentDetail","EnvironmentColour","HaloSuppression","HaloBrightSuppression","HaloRadius"};
    static readonly int[][] looks={
        new[]{1,65,85,90,55,85,65,1,1,70,60,95,85,15,10,2},
        new[]{0,40,55,30,10,70,85,1,1,20,65,65,95,30,25,1},
        new[]{2,80,110,75,40,90,80,1,1,60,65,100,95,25,20,2},
        // VamDlssNr used a final lerp of 0.6010858. Leave model intensity at unity.
        new[]{0,100,100,100,-1,60,100,1,0,100,100,100,100,0,0,2}
    };
    public void Apply(int i){
        this["ShowSkinMask"]=0;
        for(int k=0;k<lookKeys.Length;k++)this[lookKeys[k]]=looks[i][k];
    }
    public Neural WithLiveValues(Neural next,bool work){
        var n=WithLiveValues(next);
        if(work){
            n["Preset"]=next["Preset"];n["WorkingScale"]=next["WorkingScale"];n["Passes"]=next["Passes"];
        }
        return n;
    }
    public Neural WithLiveValues(Neural next){
        var n=Copy();
        foreach(string key in lookKeys)n[key]=next[key];
        n["ShowSkinMask"]=next["ShowSkinMask"];
        n["WhitePointScale"]=next["WhitePointScale"];
        n["MaxRatio"]=next["MaxRatio"];
        return n;
    }
    // Slot names are data only, never used to construct a path.
    public const int SlotCount=6;
    public static string SlotFile(string dir,int slot){
        if(slot<0||slot>=SlotCount)throw new ArgumentOutOfRangeException("slot");
        return Path.Combine(dir,"NR-"+(slot+1)+".txt");
    }
    public static string SlotName(string name,int slot){
        name=(name??"").Trim();
        foreach(char c in name)if(Char.IsControl(c))throw new InvalidDataException("名称包含控制字符");
        if(name.Length>16)throw new InvalidDataException("名称最多 16 个字符");
        return name.Length>0?name:"预设 "+(slot+1);
    }
    static IEnumerable<Spec> StyleFields(){
        foreach(var f in Fields)
            if(Array.IndexOf(lookKeys,f.Id)>=0||f.Id=="WhitePointScale"||f.Id=="MaxRatio")yield return f;
    }
    public void StoreLook(string dir,int slot,string name,bool overwrite){
        Directory.CreateDirectory(dir);
        WriteLook(SlotFile(dir,slot),slot,name,overwrite);
    }
    internal void WriteLook(string file,int slot,string name,bool overwrite){
        var lines=new List<string>{"FrameWeave.NR.1",SlotName(name,slot)};
        foreach(var f in StyleFields())lines.Add(f.Id+"="+f.Encode(this[f.Id]));
        string tmp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            File.WriteAllLines(tmp,lines.ToArray(),new System.Text.UTF8Encoding(false,true));
            if(overwrite)File.Replace(tmp,file,null);
            else File.Move(tmp,file);
        }finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
    public Neural LoadLook(string dir,int slot,out string name){
        return ReadLook(SlotFile(dir,slot),slot,out name);
    }
    public Neural ReadLook(string file,int slot,out string name){
        if(new FileInfo(file).Length>4096)throw new InvalidDataException("预设过大");
        var lines=File.ReadAllLines(file,new System.Text.UTF8Encoding(false,true));
        if(lines.Length<2||lines[0]!="FrameWeave.NR.1")throw new InvalidDataException("无法读取此预设");
        name=SlotName(lines[1],slot);
        var result=Copy();
        int i=2;
        foreach(var f in StyleFields()){
            string prefix=f.Id+"=";
            if(i>=lines.Length||!lines[i].StartsWith(prefix,StringComparison.Ordinal))throw new InvalidDataException("预设字段不完整");
            string text=lines[i++].Substring(prefix.Length);
            if(text.Length==0||text=="auto")throw new InvalidDataException("预设缺少参数");
            result[f.Id]=f.Decode(text);
        }
        if(i!=lines.Length)throw new InvalidDataException("预设格式不符");
        result["ShowSkinMask"]=0;
        return result;
    }
    public int Look(){
        for(int i=0;i<looks.Length;i++){
            int k=0;
            while(k<lookKeys.Length && this[lookKeys[k]]==looks[i][k])k++;
            if(k==lookKeys.Length)return i;
        }
        return -1;
    }
}
