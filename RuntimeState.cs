using System;
using System.IO;
using System.Text;
using BepInEx;
using UnityEngine.UI;

public sealed partial class FrameWeave {
    Text runtimeLabel;
    bool amdLoaded;
    long logPosition;
    string nrState="等待日志",fgState="待确认",partialLine="";
    string RuntimeText(){
        if(session.Adapter==0)return "启动配置    神经渲染已关";
        if(session.Adapter==2)return amdLoaded?"AMD 组件已载入 · 效果未验证":"AMD 组件未载入";
        return "神经渲染    "+nrState+"    /    "+session.Nr["WorkingScale"]+"%";
    }
    // Only poll while the panel is visible. A model creation record alone
    // is not evidence that it reached the composition stage.
    void PollRuntime(){
        if(!NvidiaNr && (!session.EnableFg||Dlssg))return;
        try{
            using(var f=new FileStream(Path.Combine(Paths.GameRootPath,"OptiScaler.log"),FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
                if(f.Length<logPosition){logPosition=0;partialLine="";nrState="等待日志";fgState="待确认";}
                if(f.Length==logPosition)return;
                if(f.Length-logPosition>524288){logPosition=f.Length-524288;partialLine="";}
                f.Position=logPosition;
                byte[] buffer=new byte[(int)(f.Length-logPosition)];
                int count=f.Read(buffer,0,buffer.Length);logPosition=f.Position;
                string[] lines=(partialLine+Encoding.UTF8.GetString(buffer,0,count)).Split('\n');
                partialLine=lines[lines.Length-1];
                for(int i=0;i<lines.Length-1;i++){
                    string line=lines[i];
                    if(line.Contains("DLSS-NR composition:"))nrState="已合成";
                    if(line.Contains("OpenSharedHandle error")||line.Contains("changing backend to FSR 2.2"))nrState="异常回退";
                    if(line.Contains("XeFG_Dx12::Activate SetEnabled: true, result: XEFG_SWAPCHAIN_RESULT_SUCCESS"))fgState="已启用";
                    if(line.Contains("FSRFG_Dx12::CreateContext D3D12_CreateContext result: 0"))fgState="已初始化";
                    if(line.Contains("XeFG_Dx12::Deactivate")||line.Contains("FSRFG_Dx12::Deactivate"))fgState="已暂停";
                }
            }
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
}