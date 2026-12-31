using System;
using System.Globalization;
using System.IO;
using System.Xml;

namespace Expedition.AutoSave {
internal static class SaveLabel {
    // Match the three lines of the native save button. Round once, carrying 60s into minutes.
    internal static string Duration(double seconds){
        if(!(seconds>=0 && seconds<TimeSpan.MaxValue.TotalSeconds))return "—";
        long total=(long)Math.Round(seconds,MidpointRounding.AwayFromZero);
        return string.Format(CultureInfo.InvariantCulture,"{0:00}h{1:00}m{2:00}s",total/3600,total/60%60,total%60);
    }

    internal static string Text(string dir,int id){
        string head="Авто "+id;
        string data=Path.Combine(dir,"SaveData"+id+".xml");
        if(!File.Exists(data))return head+"\nСвободно";
        string date=File.GetLastWriteTime(data).ToString("dd.MM.yyyy HH:mm:ss",CultureInfo.InvariantCulture);
        int day=-1;
        string time="—";
        Read(Path.Combine(dir,"SaveView"+id+".xml"),"SaveView",ref day,ref time);
        if(time=="—" || day<0)Read(data,"baseSave",ref day,ref time);
        if(day>=0)head+=" · День "+day;
        return head+"\n"+date+"\nPlayTime:"+time;
    }

    // Both files use XML numbers. A missing preview only requires the start of the world file.
    static void Read(string path,string section,ref int day,ref string time){
        try{
            var settings=new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=16384};
            using(var reader=XmlReader.Create(path,settings)){
                if(!reader.ReadToFollowing(section))return;
                int depth=reader.Depth;
                while(reader.Read() && reader.Depth>depth){
                    if(reader.Depth!=depth+1 || reader.NodeType!=XmlNodeType.Element)continue;
                    if(reader.Name=="playTime" && double.TryParse(reader.ReadString(),NumberStyles.Float,CultureInfo.InvariantCulture,out double seconds))
                        time=Duration(seconds);
                    else if(reader.Name=="dayCount" && int.TryParse(reader.ReadString(),out int count))day=count;
                    if(day>=0 && time!="—")return;
                }
            }
        }catch(Exception ex) when(ex is IOException || ex is UnauthorizedAccessException || ex is XmlException){
            // Metadata is optional. Keep the slot available even when its preview cannot be read.
        }
    }
}
}
