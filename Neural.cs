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
        new Spec("HaloSuppression","暗边抑制",0),
        new Spec("HaloBrightSuppression","亮边抑制",0),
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
        new Spec("MaxRatio","提亮上限",200,100,400)
    };
    readonly Dictionary<string,int> values=new Dictionary<string,int>();
    public int this[string id] { get{return values[id];} set{values[id]=value;} }
    public Neural(){foreach(var f in Fields)this[f.Id]=f.Default;}
    public Neural Copy(){var n=new Neural();foreach(var f in Fields)n[f.Id]=this[f.Id];return n;}
    public bool Same(Neural b){foreach(var f in Fields)if(this[f.Id]!=b[f.Id])return false;return true;}
    public void Validate(){foreach(var f in Fields)f.Encode(this[f.Id]);}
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
        new[]{2,80,110,75,40,90,80,1,1,60,65,100,95,25,20,2}
    };
    public void Apply(int i){
        for(int k=0;k<lookKeys.Length;k++)this[lookKeys[k]]=looks[i][k];
    }
    public Neural WithLiveValues(Neural next){
        var n=Copy();
        foreach(string key in lookKeys)n[key]=next[key];
        n["ShowSkinMask"]=next["ShowSkinMask"];
        n["WhitePointScale"]=next["WhitePointScale"];
        n["MaxRatio"]=next["MaxRatio"];
        return n;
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
