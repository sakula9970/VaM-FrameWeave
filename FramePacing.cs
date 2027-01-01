// SPDX-License-Identifier: GPL-3.0-only
using System;
using BepInEx.Configuration;
using UnityEngine;
using UnityEngine.UI;

public sealed partial class FrameWeave {
    ConfigEntry<bool> paceEnabled;
    ConfigEntry<int> paceTarget;
    readonly PacingPlan pacing=new PacingPlan();
    readonly OutputProof paceProof=new OutputProof();
    AssetWatch paceAssets;
    float paceNext;
    bool paceWatching,paceBridge;
    int paceGoal;
    string paceState;
    Text paceLabel;

    void BindPacing(){
        paceEnabled=Config.Bind<bool>("FramePacing","Enabled",false,"Limit Unity base FPS during confirmed fixed-rate desktop frame generation");
        paceTarget=Config.Bind<int>("FramePacing","OutputFPS",0,"0 follows the current refresh rate, or 60..480 FPS including generated presents");
        if(paceTarget.Value<PacingPlan.MinTarget||paceTarget.Value>PacingPlan.MaxTarget)paceTarget.Value=0;
    }
    void SetPacing(bool enabled,int target){
        if(target!=0&&(target<PacingPlan.MinTarget||target>PacingPlan.MaxTarget))return;
        if(!enabled||!paceEnabled.Value)pacing.Rearm();
        paceEnabled.Value=enabled;
        paceTarget.Value=target;
        paceNext=0;
        if(ready)TickPacing();
        if(profiling)InvalidateSample("限帧设置变化");
        Persist();
    }
    void ApplyLimit(int limit){
        if(limit==0&&pacing.Limit==0)return;
        int current=Application.targetFrameRate;
        int next=pacing.Update(current,limit);
        if(next!=current)Application.targetFrameRate=next;
    }
    void ReleasePacing(string reason){
        ApplyLimit(0);
        if(paceBridge){paceBridge=false;RefreshBridgeSampling();}
        paceWatching=false;
        paceState=reason;
        paceGoal=0;
    }
    string PacingPause(){
        if(dx12||UnityEngine.XR.XRSettings.enabled)return "仅限桌面 DX11";
        if(waitingFg||fgUnknown)return "等待确认插帧倍率";
        if(!session.EnableFg)return "帧生成未运行";
        if(session.XeTarget>0)return "XeSS 自动倍率运行中，切回固定倍率后限帧";
        if(session.Enhanced&&!xeLoaded)return "XeSS 增强未加载";
        if(!Dlssg&&DX.outputSample==null)return "需要支持输出计数的新版后端";
        if(QualitySettings.vSyncCount!=0)return "垂直同步已开启，保留游戏设置";
        if(!Application.isFocused||!Foreground())return "游戏窗口失焦";
        if(!Active||!capture||!capture.CameraActive||!capture.Recent||DX.fw_count(3)!=0)return "等待渲染恢复";
        var sc=SuperController.singleton;
        if(!sc||!sc.assetManagerReady||sc.isLoading||(sc.loadingIcon&&sc.loadingIcon.gameObject.activeSelf))return "场景加载中";
        if(paceAssets==null)paceAssets=new AssetWatch();
        if(paceAssets.Busy())return "素材加载中";
        return null;
    }
    bool ConfirmOutput(){
        if(!paceWatching){
            paceProof.Reset(DX.fw_count(9));
            // Stock XeSS/FSR need the DXGI counter even with the HUD closed.
            // The native bridge samples that counter only while enabled.
            if(!Dlssg){paceBridge=true;RefreshBridgeSampling();}
            paceWatching=true;
        }
        if(Dlssg)return paceProof.Streamline(DX.fw_count(9),DX.fw_count(5),RunningRate,
            DX.fw_count(6)==0,Time.frameCount,FrameStats.Now,FrameStats.Hz);
        if(DX.outputSample==null)return false;
        long time;uint count,epoch;
        DX.outputSample(out time,out count,out epoch);
        return paceProof.Dxgi(RunningRate,Time.frameCount,FrameStats.Now,FrameStats.Hz,time,count,epoch);
    }
    void TickPacing(){
        if(!paceEnabled.Value){
            if(paceWatching||pacing.Limit!=0)ReleasePacing(null);
            return;
        }
        float now=Time.realtimeSinceStartup;
        if(now<paceNext)return;
        paceNext=now+.125f;
        string pause=PacingPause();
        if(pause!=null){ReleasePacing(pause);return;}
        if(pacing.Conflict){if(paceWatching)ReleasePacing(null);return;}
        paceGoal=paceTarget.Value==0?Screen.currentResolution.refreshRate:paceTarget.Value;
        int limit=PacingPlan.BaseLimit(paceGoal,RunningRate);
        if(limit==0){ReleasePacing("刷新率不可用，请手动设置目标");return;}
        bool verified=ConfirmOutput();
        ApplyLimit(verified?limit:0);
        paceState=verified?null:"等待多帧输出确认";
    }
    string PacingStatus(){
        if(!paceEnabled.Value)return "开启后，基础帧上限随实际插帧倍率调整。";
        if(pacing.Conflict)return "外部限帧已更改，重新开启此开关可恢复";
        if(pacing.Limit==0)return "暂不限帧  ·  "+(paceState??"等待多帧输出确认");
        bool lower=pacing.Limit<PacingPlan.BaseLimit(paceGoal,RunningRate);
        return "目标 "+paceGoal+"  ·  "+RunningRate+"×  ·  基础上限 "+pacing.Limit+" FPS"+
            (lower?"  ·  沿用更低上限":pacing.Limit<30?"  ·  操作延迟可能增加":"");
    }

    static readonly int[] paceChoices={0,60,90,120,135,144,150,165,180,240,360};
    void DrawPacing(){
        Surface("FramePacing",241,475,808,94);
        Label("动态基础帧限制",261,486,143,29,15,Paper,true,control:true);
        Badge("实时保存",385,490,66,Green,0x263330,21);
        paceLabel=Label(PacingStatus(),261,519,461,33,13,Soft,literal:true);
        Label("目标输出帧率",733,484,203,28,13,Soft);
        int target=paceTarget.Value;
        Key("OutputTarget",target==0?"跟随屏幕刷新率":target+" FPS",733,514,202,37,delegate{popup=DrawPaceTarget;Draw();});
        Switch("LimitBase",504,paceEnabled.Value,delegate{SetPacing(!paceEnabled.Value,paceTarget.Value);},1026);
    }
    void DrawPaceTarget(){
        Modal(329,146,566,415,"目标输出帧率");
        Label("目标包含生成帧。按当前倍率向下取整，场景负载过高时可能达不到。",354,220,520,36,14,Soft);
        int target=paceTarget.Value;
        for(int i=0;i<paceChoices.Length;i++){
            int n=paceChoices[i],j=i-1;
            int x=i==0?354:354+(j%5)*105,y=i==0?265:318+(j/5)*49;
            string name=n==0?"跟随屏幕刷新率  ·  "+Screen.currentResolution.refreshRate+" Hz":n+" FPS";
            Key("Pace"+n,name,x,y,i==0?516:96,41,delegate{
                popup=null;Change(delegate{SetPacing(paceEnabled.Value,n);});
            },target==n);
        }
        Key("PaceCustom","自定义  ·  60 – 480 FPS",354,421,516,42,delegate{
            popup=delegate{
                int initial=target!=0?target:Mathf.Clamp(Screen.currentResolution.refreshRate,60,480);
                NumberEditor("目标输出帧率","60 – 480 FPS",initial,PacingPlan.MinTarget,PacingPlan.MaxTarget,
                    delegate(int n){SetPacing(paceEnabled.Value,n);});
            };Draw();
        },Array.IndexOf(paceChoices,target)<0);
        Label("例如目标 120 FPS，2×、3×、4× 对应基础上限 60、40、30 FPS。\n暂停插帧、窗口失焦或使用 XeSS 自动倍率时，恢复游戏原有上限。",354,473,516,66,14,Soft);
    }
}
