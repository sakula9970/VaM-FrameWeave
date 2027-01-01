using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public sealed partial class FrameWeave {
    const int ShortcutTab=6;
    const int Ctrl=1,Shift=2,Alt=4;
    static readonly Func<KeyCode,bool> KeyDown=Input.GetKeyDown,KeyHeld=Input.GetKey;
    static readonly KeyCode[] primaryKeys=MakePrimaryKeys();
    static KeyCode[] MakePrimaryKeys(){
        var keys=new List<KeyCode>();
        for(int i=0;i<12;i++)keys.Add(KeyCode.F1+i);
        for(int i=0;i<26;i++)keys.Add(KeyCode.A+i);
        for(int i=0;i<10;i++)keys.Add(KeyCode.Alpha0+i);
        keys.AddRange(new[]{KeyCode.Insert,KeyCode.Home,KeyCode.End,KeyCode.PageUp,KeyCode.PageDown});
        return keys.ToArray();
    }
    static int ModifiersHeld(Func<KeyCode,bool> held){
        return ((held(KeyCode.LeftControl)||held(KeyCode.RightControl))?Ctrl:0)|
               ((held(KeyCode.LeftShift)||held(KeyCode.RightShift))?Shift:0)|
               ((held(KeyCode.LeftAlt)||held(KeyCode.RightAlt))?Alt:0);
    }
    static int ModifiersOf(KeyboardShortcut shortcut){
        int result=0;
        foreach(var key in shortcut.Modifiers){
            switch(key){
                case KeyCode.LeftControl:case KeyCode.RightControl:result|=Ctrl;break;
                case KeyCode.LeftShift:case KeyCode.RightShift:result|=Shift;break;
                case KeyCode.LeftAlt:case KeyCode.RightAlt:result|=Alt;break;
                default:return -1;
            }
        }
        return result;
    }
    static KeyboardShortcut Binding(KeyCode key,int modifiers){
        var keys=new List<KeyCode>();
        if((modifiers&Ctrl)!=0)keys.Add(KeyCode.LeftControl);
        if((modifiers&Shift)!=0)keys.Add(KeyCode.LeftShift);
        if((modifiers&Alt)!=0)keys.Add(KeyCode.LeftAlt);
        return new KeyboardShortcut(key,keys.ToArray());
    }
    static string KeyName(KeyboardShortcut shortcut){
        int m=ModifiersOf(shortcut);
        if(m<0)return shortcut.Serialize();
        var k=shortcut.MainKey;
        string key=k>=KeyCode.Alpha0&&k<=KeyCode.Alpha9?((int)k-(int)KeyCode.Alpha0).ToString():k.ToString();
        return ((m&Ctrl)!=0?"Ctrl + ":"")+((m&Shift)!=0?"Shift + ":"")+((m&Alt)!=0?"Alt + ":"")+key;
    }

    bool recording;
    KeyboardShortcut? candidate;
    string keyNotice;
    void ClearShortcutEdit(){recording=false;candidate=null;keyNotice=null;}
    void CancelShortcut(){
        ClearShortcutEdit();keyNotice="已取消，原快捷键保持不变";Draw();
    }
    void SaveShortcut(KeyboardShortcut next){
        var previous=hotkey.Value;
        try{
            hotkey.Value=next;
            Persist();
            ClearShortcutEdit();
            keyNotice="已保存，按 "+KeyName(next)+" 打开或关闭面板";
        }catch(Exception e){
            hotkey.Value=previous;
            keyNotice="快捷键保存失败，已保留原设置。请检查配置文件权限。";
            Logger.LogWarning(e);
        }
        Draw();
    }
    static bool Typing(){
        var system=EventSystem.current;
        var go=system?system.currentSelectedGameObject:null;
        if(!go)return false;
        var field=go.GetComponent<InputField>();
        return field&&field.isFocused;
    }
    // Poll only the assigned key during ordinary gameplay. Scan candidates only while recording.
    void HandleShortcuts(Func<KeyCode,bool> down,Func<KeyCode,bool> held){
        if(recording||candidate.HasValue){
            if(down(KeyCode.Escape)){CancelShortcut();return;}
            if(!recording)return;
            foreach(var key in primaryKeys){
                if(!down(key))continue;
                int mods=ModifiersHeld(held);
                if((mods&Alt)!=0&&key==KeyCode.F4){
                    keyNotice="Alt + F4 是系统关闭命令，请换一个组合";Draw();return;
                }
                recording=false;candidate=Binding(key,mods);Draw();return;
            }
            return;
        }
        var shortcut=hotkey.Value;
        var main=shortcut.MainKey;
        bool toggle=main!=KeyCode.None&&down(main);
        bool access=(main==KeyCode.F10||main==KeyCode.None)&&down(KeyCode.F8);
        if((toggle||access)&&!Typing()){
            int mods=ModifiersHeld(held),expected=ModifiersOf(shortcut);
            if(access&&mods==(Ctrl|Shift)&&(main==KeyCode.None||expected==0)){
                showRecovery=false;opened=true;advanced=true;menu=false;compact=false;popup=null;
                ResetNrPage();tab=ShortcutTab;
                canvas.gameObject.SetActive(true);Draw();return;
            }
            // Preserve hand-written BepInEx bindings with special keys or additional modifiers.
            if(toggle&&(expected<0||Array.IndexOf(primaryKeys,main)<0?shortcut.IsDown():mods==expected)){
                showRecovery=false;
                if(opened)Close();else {opened=true;canvas.gameObject.SetActive(true);Draw();}
                return;
            }
        }
        if(ready&&UnityEngine.XR.XRSettings.enabled&&down(KeyCode.F9)&&ModifiersHeld(held)==Ctrl&&!Typing()){
            try{ToggleLegacyVr();}catch(Exception ex){Logger.LogWarning(ex);notice=ex.Message;}
            if(opened)Draw();
            return;
        }
        if(opened&&down(KeyCode.Escape)&&!Typing()){
            if(popup!=null){popup=null;menu=false;Draw();return;}
            if(nrHelp){nrHelp=false;Draw();}
            else if(compact){compact=false;Draw();}
            else if(menu)Change(delegate{});
            else if(advanced)Advanced();
            else Close();
        }
    }
    void ShortcutOptions(){
        var current=hotkey.Value;
        Label("面板快捷键",36,139,225,32,17,Paper,true);
        Label("单独保存，即时生效",383,139,326,32,14,Green).alignment=TextAnchor.MiddleRight;
        Fill(body,"ShortcutBox",36,184,673,83,Track);
        Label(recording?"等待按键":candidate.HasValue?"准备改为":"当前按键",52,200,109,49,15,Soft,control:true);
        Label(recording?"请按下新快捷键":KeyName(candidate??current),162,200,344,49,22,recording||candidate.HasValue?Accent:Paper,true,true);
        if(recording||candidate.HasValue){
            Key("CancelKey","取消",544,205,144,39,CancelShortcut);
            Label("原快捷键    "+KeyName(current),36,282,365,40,16,Soft,control:true);
            Key("ConfirmKey","确认使用",500,282,209,39,delegate{SaveShortcut(candidate.Value);},true,candidate.HasValue);
        }else{
            Key("RecordKey","录制新按键",544,205,144,39,delegate{ClearShortcutEdit();recording=true;Draw();},true);
            Label("快速设置",36,282,113,39,15,Soft,control:true);
            Key("CtrlF8","Ctrl + F8",170,282,174,39,delegate{SaveShortcut(Binding(KeyCode.F8,Ctrl));});
            Key("ShiftF9","Shift + F9",352,282,174,39,delegate{SaveShortcut(Binding(KeyCode.F9,Shift));});
            Key("RestoreKey","恢复默认 F10",534,282,175,39,delegate{SaveShortcut(Binding(KeyCode.F10,0));});
        }
        bool usesF10=!recording&&(candidate??current).MainKey==KeyCode.F10;
        Label(keyNotice??(usesF10?"若 OFXR 也使用 F10，建议改用 Ctrl + F8，避开 F10 键。":
            recording?"先按住组合键，再按主键。按 Esc 可取消录制。":
            candidate.HasValue?"请检查与 VaM 或其他插件是否冲突，按 Esc 可取消。":"改键只影响 FrameWeave，其他插件的快捷键保持不变。"),
            36,335,673,40,15,Accent);
        Fill(body,"KeyLine",36,385,673,1,FieldBg,false);
        Label("主键支持 F1–F12、字母、数字、Insert、Home、End、Page Up 和 Page Down。\n可搭配 Ctrl、Shift、Alt，左右键通用。录制期间其他插件仍能响应按键。\n默认 F10 被占用时，可按 Ctrl + Shift + F8 直接打开此页。",36,396,673,99,14,Soft);
    }
}
