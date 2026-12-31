using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Reflection;
partial class Setup {
    static int Verify(string path,string backend) {
        string name=Path.GetFileName(path);
        long size=new FileInfo(path).Length;
        string hash=Hash(path);
        string release="{\"tag_name\":\""+LocalTag+"\",\"draft\":false,\"assets\":[{\"name\":\""+name+"\",\"digest\":\"sha256:"+hash+"\",\"size\":"+size+"}]}";
        string json="["+release.Replace("0.3.0","0.3.2").Replace("false","true")+","+release.Replace("0.3.0","0.2.9")+","+release.Replace("0.3.0","0.3.1").Replace("sha256","none")+","+release+"]";
        var picked=Latest(json);
        if(picked==null||picked.tag_name!=LocalTag||Rank(LocalTag)<=Rank("v0.2.9-preview")||Rank("v0.2.10-beta")<=Rank("v0.2.9")||Rank("v0.2.4")<=Rank("v0.2.4-preview"))throw new Exception("ranking");
        string folder=Path.Combine(Path.GetFullPath(".build"),"verify-"+Guid.NewGuid().ToString("N"));
        bool rejected=false;
        try{ExtractUpdate(path,Latest("["+release.Replace(hash,new string('0',64))+"]"),folder);}catch(IOException){rejected=true;}
        if(!rejected||Directory.Exists(folder))throw new Exception("bad hash accepted");
        ExtractUpdate(path,picked,folder);
        string[] originals={".build/FrameWeave.dll",".build/WeaveDX.dll",".build/WeaveDX.dll",backend};
        for(int i=0;i<RequiredCore.Length;i++)if(Hash(originals[i])!=Hash(Join(folder,Core[i])))throw new Exception(Core[i]);
        if(Hash(Join(folder,Monitor))!=MonitorHash||Hash(Join(folder,MonitorLicense))!=Hash("release/PresentMon-LICENSE.txt"))throw new Exception("monitor mismatch");
        Console.WriteLine("PASS releases, draft exclusion, version order, invalid hash rejection, six matching updates");
        return 0;
    }
    public class UpdateTest { public static int Main(string[] args){try{return Verify(args[0],args.Length>1?args[1]:".build/LiveBackend/OptiScaler.dll");}catch(Exception ex){Console.WriteLine(ex.GetType().Name+" "+ex.Message);return 1;}} }
}
