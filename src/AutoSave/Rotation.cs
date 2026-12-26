using System;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;

namespace Expedition.AutoSave {
internal sealed class Clock {
    internal const int Interval=300;
    double elapsed;
    internal bool Advance(double seconds){
        if(seconds>0)elapsed=Math.Min(Interval,elapsed+seconds);
        return elapsed>=Interval;
    }
    internal void Reset(){elapsed=0;}
}

// Only these four IDs are writable. An unrecognised file is never adopted by the timer.
internal sealed class Rotation {
    internal const int First=20, Limit=24;
    internal static bool Reserved(int id)=>id>=First && id<Limit;
    readonly string xml, orders, owners;
    internal Rotation(string xml,string config){
        this.xml=Path.GetFullPath(xml);
        orders=Path.Combine(config,"SettlementOrders");
        owners=Path.Combine(config,"ExpeditionAutoSave");
    }
    internal string Body(int id){
        if(!Reserved(id))throw new ArgumentOutOfRangeException(nameof(id));
        return Path.Combine(xml,"SaveData"+id+".xml");
    }
    string Marker(int id)=>Path.Combine(owners,Path.GetFileName(Body(id))+".owner");
    static bool Present(string file){
        try{
            var attr=File.GetAttributes(file);
            if((attr & (FileAttributes.ReparsePoint|FileAttributes.Directory))!=0)
                throw new IOException("Unexpected directory or link: "+file);
            return true;
        }catch(FileNotFoundException){return false;}
        catch(DirectoryNotFoundException){return false;}
    }
    static string Stamp(string path){
        using(var input=File.OpenRead(path))
        using(var sha=SHA256.Create())
            return File.GetLastWriteTimeUtc(path).Ticks.ToString(CultureInfo.InvariantCulture)+" "+BitConverter.ToString(sha.ComputeHash(input));
    }
    // Empty string means unused, null means foreign, orphaned or changed outside AutoSave.
    string Inspect(int id,out long number){
        number=0;
        string data=Body(id), marker=Marker(id);
        string side=Path.Combine(orders,Path.GetFileName(data)+".orders");
        bool extras=Present(Path.Combine(xml,"SaveView"+id+".xml")) |
                    Present(Path.Combine(xml,"SaveImage"+id+".png")) |
                    Present(Path.Combine(xml,"SaveMap"+id+".png")) | Present(side) | Present(side+".tmp");
        if(!Present(data))return extras || Present(marker) ? null : "";
        if(!Present(marker) || new FileInfo(marker).Length>256)return null;
        var fields=File.ReadAllText(marker).Split('|');
        if(fields.Length!=3 || fields[0]!="Expedition-"+id ||
            !long.TryParse(fields[1],NumberStyles.None,CultureInfo.InvariantCulture,out long n) ||
            n<1 || fields[2]!=Stamp(data))return null;
        number=n;
        return fields[2];
    }
    internal sealed class Target {
        internal readonly int Id;
        internal readonly string Previous;
        internal readonly long Sequence;
        internal Target(int id,string stamp,long sequence){Id=id;Previous=stamp;Sequence=sequence;}
    }
    internal Target Next(Action<int> blocked){
        int pick=-1;
        long first=long.MaxValue, latest=0;
        string prior=null;
        for(int id=First;id<Limit;id++){
            string stamp=Inspect(id,out long seq);
            if(stamp==null){blocked?.Invoke(id);continue;}
            if(seq<first){pick=id;first=seq;prior=stamp;}
            latest=Math.Max(seq,latest);
        }
        if(pick<0)return null;
        Directory.CreateDirectory(owners);
        return new Target(pick,prior,checked(latest+1));
    }
    internal bool Allowed(Target plan,string destination,string backup){
        return plan!=null && Reserved(plan.Id) && backup==null &&
            string.Equals(Body(plan.Id),Path.GetFullPath(destination),StringComparison.OrdinalIgnoreCase) &&
            Inspect(plan.Id,out _)==plan.Previous;
    }
    // Only called after the game's validated native commit has completed.
    internal void Committed(Target plan){
        string marker=Marker(plan.Id);
        string temp=marker+"."+Guid.NewGuid().ToString("N")+".tmp";
        string content="Expedition-"+plan.Id+"|"+plan.Sequence.ToString(CultureInfo.InvariantCulture)+"|"+Stamp(Body(plan.Id));
        try{
            File.WriteAllText(temp,content);
            if(Present(marker))File.Replace(temp,marker,null);
            else File.Move(temp,marker);
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }
}
}
