using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Security.Cryptography;
using BepInEx;
using HarmonyLib;

namespace Settlement {
// Sidecar files are only read alongside an exact matching native save. Never modify native XML.
internal sealed partial class Session {
    static readonly AccessTools.FieldRef<SaveManager,string> LoadPath=AccessTools.FieldRefAccess<SaveManager,string>("nativeLoadedSavePath");
    static string Sidecar(string path){
        if(string.IsNullOrEmpty(path))return null;
        string dir=Path.GetFullPath(Path.Combine(UnityEngine.Application.streamingAssetsPath,"XML"));
        string file=Path.GetFileName(path);
        if(!string.Equals(Path.GetDirectoryName(Path.GetFullPath(path)),dir,StringComparison.OrdinalIgnoreCase) ||
            !System.Text.RegularExpressions.Regex.IsMatch(file,@"^SaveData[0-9]{2,3}\.xml$"))return null;
        return Path.Combine(Paths.ConfigPath,"SettlementOrders",file+".orders");
    }
    static string Stamp(string path){
        using(var file=File.OpenRead(path))
        using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(file));
    }
    bool loadedOrders;
    internal void ReadOrders(){
        if(loadedOrders)return;
        loadedOrders=true;
        try{
            var path=LoadPath(M.save);var side=Sidecar(path);
            if(side==null || !File.Exists(side))return;
            var lines=File.ReadAllLines(side);
            if(lines.Length==0 || lines[0]!=Stamp(path))return;
            var points=Points();
            foreach(var line in lines.Skip(1)){
                var p=line.Split(' ');
                if(p.Length!=4 || !int.TryParse(p[1],out int id) || !int.TryParse(p[2],out int num))continue;
                if(p[0]=="F" && num>=0 && num<=4 && points.Any(x=>x.Number==id))orders[id]=new Order{Level=num,Stock=p[3]=="1"};
                if(p[0]=="H"){
                    var house=M.buildMN.houses.FirstOrDefault(x=>x && x.buildID==id && x.houseID==num);
                    if(Assignable(house) && int.TryParse(p[3],out int role) && (role==1 || role==3))roles[house]=role;
                    continue;
                }
                var c=M.npcMN.friendList.FirstOrDefault(x=>x && x.friendID==id && x.npcID==num);
                if(!c)continue;
                if(p[0]=="T")cadets.Add(c);
                if(p[0]=="W" && kit.Any(x=>x.Key==p[3]) && c.equip?.Length>=2 && WeaponInUse(c)?.itemKey==p[3])issued[c]=p[3];
                if(p[0]=="A" && Carried(c,shields)?.itemKey==p[3])armor[c]=p[3];
            }
        }catch(Exception e){log("Could not read armory orders: "+e.Message);}
    }
    internal void WriteOrders(string path,string backup){
        var side=Sidecar(path);
        if(side==null || !loadedOrders)return;
        Directory.CreateDirectory(Path.GetDirectoryName(side));
        var prev=Sidecar(backup);
        if(prev!=null && File.Exists(side) && File.Exists(backup))File.Copy(side,prev,true);
        var lines=new List<string>{Stamp(path)};
        foreach(var f in Points())if(orders.TryGetValue(f.Number,out var o))lines.Add("F "+f.Number+" "+o.Level+" "+(o.Stock?1:0));
        foreach(var kv in roles)if(Assignable(kv.Key))lines.Add("H "+kv.Key.buildID+" "+kv.Key.houseID+" "+kv.Value);
        foreach(var c in cadets)if(c && M.npcMN.friendList.Contains(c)){
            lines.Add("T "+c.friendID+" "+c.npcID+" 1");
            if(armor.TryGetValue(c,out var key) && Carried(c,shields)?.itemKey==key)lines.Add("A "+c.friendID+" "+c.npcID+" "+key);
        }
        foreach(var e in issued){
            var c=e.Key;
            if(c && c.equip?.Length>=2 && WeaponInUse(c)?.itemKey==e.Value && M.npcMN.friendList.Contains(c))
                lines.Add("W "+c.friendID+" "+c.npcID+" "+e.Value);
        }
        File.WriteAllLines(side+".tmp",lines);
        if(File.Exists(side))File.Replace(side+".tmp",side,null);else File.Move(side+".tmp",side);
    }
}
[HarmonyPatch(typeof(SaveManager),"CommitNativeSaveFile")]
internal static class SaveOrders {
    static void Postfix(string destination,string backup){
        if(!SaveManager.nowSaving || string.IsNullOrEmpty(destination) || !destination.EndsWith(".xml",StringComparison.OrdinalIgnoreCase))return;
        try{Plugin.Saving?.WriteOrders(destination,backup);}
        catch(Exception e){UnityEngine.Debug.LogWarning("Armory settings could not be saved: "+e.Message);}
    }
}
[HarmonyPatch(typeof(RandomCharacter),nameof(RandomCharacter.EquipItem))]
internal static class NewWeapon {
    static void Prefix(CommonStates common,ItemSlot slot){
        try{Plugin.Current?.Manual(common,slot);}catch(Exception e){UnityEngine.Debug.LogWarning(e.Message);}
    }
}
[HarmonyPatch(typeof(RandomCharacter),nameof(RandomCharacter.UnEquip))]
internal static class RemoveWeapon {
    static void Prefix(CommonStates common,ItemSlot tmpSlot){
        try{Plugin.Current?.Manual(common,tmpSlot);}catch(Exception e){UnityEngine.Debug.LogWarning(e.Message);}
    }
}
}
