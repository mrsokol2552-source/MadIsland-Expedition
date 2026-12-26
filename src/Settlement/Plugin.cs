using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using BepInEx;
using HarmonyLib;
using MadIsland.FreeMode;
using UnityEngine;
using UnityEngine.SceneManagement;
using Job=NPCMove.WorkType;

namespace Settlement {
[BepInPlugin(Id,"Mad Island Settlement","1.9.0")]
public sealed class Plugin : BaseUnityPlugin {
    const string Id="local.madisland.settlement";
    const string GameHash="BEC736197EB114DC62F3C6C4DF5425C58DF9F5456546A05A2112ADAFB2B743DB";
    static Plugin self;
    Harmony harmony;
    Session session;
    bool stopped;
    float next;
    internal Options settings;
    void Awake(){
        try {
            using(var sha=SHA256.Create())
            using(var file=File.OpenRead(typeof(GameManager).Assembly.Location)){
                if(BitConverter.ToString(sha.ComputeHash(file)).Replace("-","")!=GameHash){
                    Logger.LogWarning("Неизвестная версия игры. Управление поселением отключено.");return;
                }
            }
            settings=new Options(Config);
            if(!settings.Enabled)return;
            self=this;
            harmony=new Harmony(Id);
            harmony.PatchAll(typeof(Plugin).Assembly);
            Logger.LogInfo("Settlement 1.9.0 ready. Adventure only. Interval="+settings.Period);
        } catch(Exception ex){Stop(ex);}
    }
    void OnDestroy(){
        session?.DropNavigation();session?.DropGuide();session?.DropMap();session?.DropZone();
        if(self==this)self=null;
        harmony?.UnpatchSelf();
    }
    void Stop(Exception ex){
        session?.DropNavigation();session?.DropGuide();session?.DropMap();session?.DropZone();stopped=true; session=null; Logger.LogError("Settlement disabled until restart: "+ex);
    }
    public static string CraftSources()=>Current?.SupplyHint??"";
    public static int HouseRole(ItemInfo house)=>Current?.HouseUse(house)??0;
    internal static Session Saving=>self?.session;
    internal static Session Current {
        get {
            var s=self?.session;
            return s!=null && !self.stopped && s.Ready() ? s:null;
        }
    }
    internal static void Error(Exception e){ self?.Stop(e); }
    void LateUpdate(){
        if(self!=this || stopped || session==null)return;
        if(session.DrawGuide())return;
        if(Input.GetKeyDown(KeyCode.Escape)){
            if(session.Window?.Root!=null)session.Window.Root.SetActive(false);
            session.Peek=false;
        }
        if(Input.GetKeyDown(KeyCode.F7) && session.Ready() && session.M.uiMN!=null &&
           !session.M.uiMN.mapCanvas.activeInHierarchy && session.G.tmpStage==0 && session.G.tmpHouse==0 &&
           !session.M.buildMN.nowBuild){
            try{session.ToggleFlag();}catch(Exception ex){session.MenuError(ex);}
        }
        session.DrawZone();
        session.DrawMap();
        session.DrawNavigation();
    }
    void Update(){
        if(stopped || self!=this || Time.unscaledTime<next)return;
        next=Time.unscaledTime+0.5f;
        try {
            if(SaveManager.GameModeStatic.gameMode!=SaveManager.GameMode.Adventure || FreeCoopSession.Active!=null ||
               !SceneManager.GetActiveScene().name.Equals("scene_01",StringComparison.OrdinalIgnoreCase)){
                session?.DropNavigation();session?.DropGuide();session?.DropMap();session?.DropZone();session=null;return;
            }
            if(session==null || session.M==null || session.G==null) {
                session?.DropNavigation();session?.DropGuide();session?.DropMap();session?.DropZone();
                var obj=GameObject.Find("Managers");
                var m=obj==null?null:obj.GetComponent<ManagersScript>();
                if(m==null || m.gameMN==null || m.npcMN==null || m.buildMN==null || m.save==null || SaveManager.SaveStatic.loaded)return;
                session=new Session(m,settings,text=>Logger.LogInfo(text));
            }
            if(session.Ready()){session.ReadOrders();session.Advance();session.BindFlags();}
        } catch(Exception ex){Stop(ex);}
    }
}

[HarmonyPatch(typeof(NPCManager),nameof(NPCManager.FindWorkPlace))]
internal static class WorkSelection {
    static bool Prefix(CommonStates common,Job searchType,string placeName,ref WorkPlace __result){
        try {
            var s=Plugin.Current;
            if(s!=null && s.SelectWork(common,searchType,placeName,out var place)){
                __result=place; return false;
            }
        }catch(Exception ex){Plugin.Error(ex);}
        return true;
    }
}
[HarmonyPatch(typeof(NPCManager),nameof(NPCManager.FindHarvestPlace))]
internal static class HarvestSelection {
    static bool Prefix(CommonStates common,ref WorkPlace __result){
        try{
            var s=Plugin.Current;
            if(s!=null && s.SelectHarvest(common,out var place)){
                __result=place;return false;
            }
        }catch(Exception ex){Plugin.Error(ex);}
        return true;
    }
}
[HarmonyPatch(typeof(NPCManager),nameof(NPCManager.WorkResult))]
internal static class Completed {
    static void Postfix(CommonStates common){
        try{ Plugin.Current?.RecordNative(common); }catch(Exception ex){Plugin.Error(ex);}
    }
}
[HarmonyPatch(typeof(InventoryManager),nameof(InventoryManager.FindCraftReference))]
internal static class Bench {
    static void Postfix(InventoryManager __instance){
        try{Plugin.Current?.Link(__instance);}catch(Exception ex){Plugin.Error(ex);}
    }
}
[HarmonyPatch(typeof(InventoryManager),nameof(InventoryManager.CraftItem))]
internal static class BeforeCraft {
    static bool Prefix(InventoryManager __instance){
        try {Plugin.Current?.Link(__instance); return true;}catch(Exception ex){Plugin.Error(ex);return false;}
    }
}
}
namespace Settlement {
[HarmonyPatch(typeof(NPCManager),"SelectCleaningWork")]
internal static class CleaningRange {
    static void Prefix(CommonStates worker,CommonStates onlyTarget,ref float radius){
        if(onlyTarget!=null || radius!=10f)return; // retain the actual pickup distance
        try {var s=Plugin.Current;if(s!=null)radius=s.SearchRange(worker);}
        catch(Exception ex){Plugin.Error(ex);}
    }
}
}
