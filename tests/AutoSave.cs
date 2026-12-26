using System;
using System.IO;
using Expedition.AutoSave;

internal static class AutoSaveRules {
    internal static void Run(Action<bool,string> check){
        var clock=new Clock();
        check(!clock.Advance(299.75),"no early autosave");
        check(clock.Advance(.25),"300 seconds");
        check(clock.Advance(60),"remain due during blocked saves");
        clock.Reset();
        check(!clock.Advance(1),"no catch-up after retry");
        var temp=Path.GetTempPath();
        string dir=Path.Combine(temp,"Expedition-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try{
            string body(int n)=>Path.Combine(dir,"SaveData"+n.ToString("00")+".xml");
            var store=new Rotation(dir,dir);
            for(int id=0;id<20;id++){
                File.WriteAllText(body(id),"user "+id);
                check(!Rotation.Reserved(id),"not reserved "+id);
            }
            for(int i=0;i<9;i++){
                var plan=store.Next(null);
                check(plan.Id==20+i%4 && plan.Sequence==i+1,"rotation "+i);
                check(!store.Allowed(plan,body(19),null),"reject manual "+i);
                check(!store.Allowed(plan,body(plan.Id),body(0)),"reject backup "+i);
                check(store.Allowed(plan,body(plan.Id),null),"verify before commit "+i);
                File.WriteAllText(body(plan.Id),"world "+i);
                store.Committed(plan);
                store=new Rotation(dir,dir);
            }
            var pending=store.Next(null);
            check(pending.Id==21,"restart order");
            var previous=File.GetLastWriteTimeUtc(body(21));
            File.WriteAllText(body(21),"other save");
            File.SetLastWriteTimeUtc(body(21),previous);
            check(!store.Allowed(pending,body(21),null),"recheck foreign file even with old timestamp");
            check(store.Next(null).Id==22,"skip external change");
            string markers=Path.Combine(dir,"ExpeditionAutoSave");
            File.Delete(Path.Combine(markers,"SaveData22.xml.owner"));
            check(store.Next(null).Id==23,"lost ownership remains protected");
            File.WriteAllText(Path.Combine(markers,"SaveData23.xml.owner"),"bad");
            check(store.Next(null).Id==20,"corrupt marker");
            File.Delete(body(20));
            File.Delete(Path.Combine(markers,"SaveData20.xml.owner"));
            File.WriteAllText(Path.Combine(dir,"SaveMap20.png"),"orphan");
            check(store.Next(null)==null,"orphan image and no fallback");
            File.Delete(Path.Combine(dir,"SaveMap20.png"));
            var empty=store.Next(null);
            check(empty.Id==20,"use empty slot");
            File.WriteAllText(body(20),"import");
            check(!store.Allowed(empty,body(20),null),"race before first commit");
            for(int id=0;id<20;id++)check(File.ReadAllText(body(id))=="user "+id,"preserve "+id);
        }finally{
            var sub=Path.Combine(dir,"ExpeditionAutoSave");
            if(Directory.Exists(sub)){
                foreach(var file in Directory.GetFiles(sub))File.Delete(file);
                Directory.Delete(sub);
            }
            foreach(var file in Directory.GetFiles(dir))File.Delete(file);
            Directory.Delete(dir);
        }
    }
}
