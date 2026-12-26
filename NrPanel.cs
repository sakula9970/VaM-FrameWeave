using System;
using System.IO;
using UnityEngine;
using UnityEngine.UI;

public sealed partial class FrameWeave {
    static readonly string[] modelNames={"INT8 原版","双次合一","INT8 变体","双次合一 B"};
    int nrPage,slot,confirm,fileIndex;
    string slotTitle,importName;
    string[] importFiles;
    Neural imported;
    static string PresetDir {get{return Path.Combine(Path.Combine(BepInEx.Paths.ConfigPath,"FrameWeave"),"NRPresets");}}
    static string ShareDir {get{return Path.Combine(PresetDir,"Share");}}
    void LeaveNrPage(){
        nrHelp=false;nrPage=0;confirm=0;importFiles=null;imported=null;notice=null;
    }
    void ResetNrPage(){LeaveNrPage();StopCompare();}
    void OpenShare(){
        Directory.CreateDirectory(ShareDir);
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe","\""+ShareDir+"\""){UseShellExecute=false});
    }
    void ExportSlot(){
        string name;
        var look=N.LoadLook(PresetDir,slot,out name);
        Directory.CreateDirectory(ShareDir);
        string file="FrameWeave-NR-"+(slot+1)+"-"+DateTime.Now.ToString("yyyyMMdd-HHmmss-fff")+".txt";
        // Export a validated snapshot to a fresh filename, never overwrite a received preset.
        look.WriteLook(Path.Combine(ShareDir,file),slot,name,false);
        notice="已导出   "+file;
    }
    void ReadImport(int delta){
        imported=null;confirm=0;importName=null;
        if(importFiles==null){
            Directory.CreateDirectory(ShareDir);
            importFiles=Directory.GetFiles(ShareDir,"*.txt");
            Array.Sort(importFiles,StringComparer.OrdinalIgnoreCase);
            Array.Reverse(importFiles);
            fileIndex=0;
            if(importFiles.Length==0){importFiles=null;notice="请先把预设 TXT 放进「分享目录」，再点导入";return;}
        }
        fileIndex=(fileIndex+delta+importFiles.Length)%importFiles.Length;
        string path=importFiles[fileIndex];
        if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new IOException("不支持文件链接");
        imported=N.ReadLook(path,slot,out importName);
    }
    void CommitSlot(int action){
        string file=Neural.SlotFile(PresetDir,slot);
        bool exists=File.Exists(file);
        if(action!=3&&exists&&confirm!=action){confirm=action;return;}
        confirm=0;
        if(action==2){
            File.Delete(file);slotTitle=null;notice="已删除槽位，画面保持不变";return;
        }
        bool incoming=action==3;
        string name=Neural.SlotName(incoming?importName:slotTitle,slot);
        (incoming?imported:N).StoreLook(PresetDir,slot,name,exists);
        slotTitle=name;importFiles=null;imported=null;
        notice=incoming?"导入成功，点「载入」预览效果":"当前风格已存入槽位 "+(slot+1);
    }
    void DrawSlots(){
        bool exists=false,valid=false;
        for(int i=0;i<Neural.SlotCount;i++){
            int k=i;
            string name="",title="空位";
            bool used=File.Exists(Neural.SlotFile(PresetDir,k)),good=false;
            if(used){
                try{N.LoadLook(PresetDir,k,out name);title=name;good=true;}
                catch(Exception){title="无法读取";name="";}
            }
            if(k==slot){exists=used;valid=good;if(slotTitle==null)slotTitle=name;}
            Key("Slot"+i,(k+1)+"   "+title,36+(k%3)*227,179+(k/3)*44,219,37,delegate{Change(delegate{
                slot=k;slotTitle=null;confirm=0;importFiles=null;imported=null;
            });},slot==k,true,title.Length>13?12:14);
        }
        if(importFiles!=null){
            Fill(body,"ImportSummary",36,314,673,86,Track);
            Key("PrevImport","上一份",36,276,90,34,delegate{Change(delegate{ReadImport(-1);});});
            Key("NextImport","下一份",619,276,90,34,delegate{Change(delegate{ReadImport(1);});});
            Label((fileIndex+1)+" / "+importFiles.Length+"   "+ShortName(Path.GetFileName(importFiles[fileIndex]),30),132,276,481,34,14,Soft,false,true);
            Label(imported==null?"文件无效，请选择其他 FrameWeave 风格 TXT":importName+"    ·    "+new[]{"标准","自然","电影"}[imported["Style"]]+"    ·    强度 "+imported["Intensity"]+"%    ·    画面混合 "+imported["TransferStrength"]+"%",44,321,657,34,15,Paper,true,true);
            Label("导入到槽位 "+(slot+1)+(exists?"，确认后将覆盖原有预设。":"，导入后可手动载入。"),44,358,657,33,14,Accent,false,true);
            Key("ImportYes","确认导入",168,415,194,39,delegate{Change(delegate{CommitSlot(3);});},true,imported!=null);
            Key("ImportNo","取消",382,415,194,39,delegate{Change(delegate{importFiles=null;imported=null;confirm=0;});});
            return;
        }
        if(confirm!=0){
            Fill(body,"ConfirmSummary",36,275,673,150,Track);
            Label("确认"+(confirm==1?"覆盖":"删除")+"槽位 "+(slot+1)+" 的预设？原内容将被替换或移除。",36,293,673,43,17,Accent,true,true);
            Key("SlotYes","确认"+(confirm==1?"覆盖":"删除"),168,358,194,39,delegate{Change(delegate{CommitSlot(confirm);});},true);
            Key("SlotNo","取消",382,358,194,39,delegate{Change(delegate{confirm=0;});});
            return;
        }
        Label("预设名称",36,276,102,36,15,Soft,control:true);
        var bg=Fill(body,"SlotInput",170,276,355,36,Track);
        var field=bg.gameObject.AddComponent<InputField>();
        var txt=Label("",181,276,333,36,16,Paper);
        txt.rectTransform.SetParent(bg.transform,false);txt.rectTransform.anchoredPosition=new Vector2(11,0);
        txt.resizeTextForBestFit=false;txt.horizontalOverflow=HorizontalWrapMode.Overflow;
        field.targetGraphic=bg;field.textComponent=txt;field.characterLimit=16;field.text=slotTitle;
        field.onValueChanged.AddListener(delegate(string s){slotTitle=s;});
        Label("最多 16 字，可留空",533,276,176,36,14,Soft,false,true);
        Key("SlotSave","保存当前风格",36,328,219,38,delegate{Change(delegate{CommitSlot(1);});},true);
        Key("SlotLoad","载入",263,328,219,38,delegate{Change(delegate{
            draft.Nr=N.LoadLook(PresetDir,slot,out slotTitle);notice="已载入 "+slotTitle+"，应用并保存可保留到下次启动";
        });},false,valid);
        Key("SlotDelete","删除",490,328,219,38,delegate{Change(delegate{CommitSlot(2);});},false,exists);
        Key("SlotExport","导出选中预设",36,379,219,36,delegate{Change(ExportSlot);},false,valid);
        Key("ShareFolder","打开分享目录",263,379,219,36,delegate{Change(OpenShare);});
        Key("SlotImport","从目录导入",490,379,219,36,delegate{Change(delegate{ReadImport(0);});});
        Label("分享时发送导出的 TXT。收到后放入分享目录，选一个槽位再导入。\n只保存风格、皮肤与光影参数。设备、模型、计算比例和预览状态都不会随预设传递。",36,428,673,68,14,Soft);
    }

    int compareMode,divider=50;
    bool swapped,held;
    Text nrInfo;
    bool CanCompare {get{return liveNr&&NvidiaNr&&draft.Adapter==1&&Active&&DX.nrCompare!=IntPtr.Zero;}}
    void SendCompare(){
        int bits=compareMode|(swapped?4:0)|(held?8:0)|(divider<<4);
        GL.IssuePluginEvent(DX.nrCompare,bits);
    }
    void StopCompare(){
        if(compareMode==0)return;
        compareMode=0;swapped=held=false;SendCompare();
    }
    void RefreshNrInfo(){
        if(!nrInfo)return;
        if(!CanCompare){nrInfo.text=DX.nrCompare==IntPtr.Zero?"需使用配套新版后端和桌面 DX11":"请先到「图像设置」开启 NVIDIA 神经渲染";return;}
        int dims=DX.nrSize==null||DX.nrStatus(0)<=0?0:DX.nrSize(0);
        var n=session.Nr;
        nrInfo.text=(dims==0?"请求   ":"当前   ")+modelNames[n["Preset"]-25]+"   ·   "+n["Passes"]+" 次   ·   计算 "+n["WorkingScale"]+"%   ·   强度 "+n["Intensity"]+"%\nNR 工作尺寸   "+
            (dims==0?"等待采样":(dims&65535)+" × "+((uint)dims>>16))+"      屏幕   "+Screen.width+" × "+Screen.height;
    }
    void DrawCompare(){
        Fill(body,"CompareInfo",36,175,673,65,Track);
        nrInfo=Label("",49,176,647,63,15,Green,true);
        RefreshNrInfo();
        Label("对比方式",36,253,102,34,15,Soft,control:true);
        Select("Compare",new[]{"关闭","左右并排","滑动分割"},compareMode,170,253,539,delegate(int i){
            if(i==0){StopCompare();return;}
            if(!CanCompare)return;
            N["ShowSkinMask"]=0;compareMode=i;SendCompare();
        },CanCompare);
        bool on=CanCompare&&compareMode!=0,slide=on&&compareMode==2;
        Label("分割位置",36,305,102,34,15,slide?Paper:Dim,control:true);
        Key("Center","居中",138,305,64,34,delegate{Change(delegate{divider=50;SendCompare();});},false,slide);
        var hit=Fill(body,"Wipe",212,305,420,34,Card,false);
        Fill(hit.transform,"Track",7,14,406,6,Track,false).raycastTarget=false;
        var knob=Fill(hit.transform,"Knob",0,6,14,22,slide?Accent:Dim);
        knob.raycastTarget=false;
        var value=Label("",638,305,71,34,15,slide?Accent:Dim,true,control:true);
        value.alignment=TextAnchor.MiddleRight;
        Action refresh=delegate{value.text=divider+"%";knob.rectTransform.anchoredPosition=new Vector2(divider*4.06f,-6);};
        refresh();
        if(slide){
            var drag=hit.gameObject.AddComponent<WeaveSlider>();
            drag.updateValue=delegate(float t){divider=Mathf.RoundToInt(t*100);refresh();SendCompare();};
            drag.finish=delegate{};
        }
        Key("Swap","交换左右",36,358,160,36,delegate{Change(delegate{swapped=!swapped;SendCompare();});},swapped,on);
        Key("Hold",held?"恢复实时":"冻结输入",207,358,160,36,delegate{Change(delegate{held=!held;SendCompare();});},held,on);
        Label(on?(swapped?"左侧 NR    /    右侧原图":"左侧原图    /    右侧 NR"):"未开启对比",379,358,330,36,15,Soft,false,true);
        Label("可以切回风格页边调边看。冻结只固定 NR 输入，游戏仍在运行。\n回到主页、关闭面板、重新读取或预览肤色时退出对比。对比状态不会保存。",36,410,673,76,14,Soft);
    }
}
