using System;
using System.Collections;
using System.IO;
using System.Security.Cryptography;
using BepInEx;
using HarmonyLib;
using MadIsland.FreeMode;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Expedition.AutoSave {
[HarmonyPatch]
[BepInPlugin(Id,"Expedition AutoSave","1.0.1")]
public sealed class Plugin : BaseUnityPlugin {
    const string Id="local.madisland.autosave";
    const string Build="BEC736197EB114DC62F3C6C4DF5425C58DF9F5456546A05A2112ADAFB2B743DB";
    Harmony hooks;
    Rotation store;
    readonly Clock clock=new Clock();
    ManagersScript world;
    float retry, find;
    bool enabledTimer, busy;
    AccessTools.FieldRef<SaveManager,bool> loading, failed;

    void Awake(){
        try{
            using(var sha=SHA256.Create())
            using(var file=File.OpenRead(typeof(SaveManager).Assembly.Location)){
                if(BitConverter.ToString(sha.ComputeHash(file)).Replace("-","")!=Build){
                    Logger.LogWarning("AutoSave disabled: unknown Mad Island build.");return;
                }
            }
            store=new Rotation(Path.Combine(Application.streamingAssetsPath,"XML"),Paths.ConfigPath);
            loading=AccessTools.FieldRefAccess<SaveManager,bool>("nativeLoading");
            failed=AccessTools.FieldRefAccess<SaveManager,bool>("nativeLoadAborted");
            hooks=new Harmony(Id);
            hooks.PatchAll(typeof(Plugin).Assembly);
            enabledTimer=Config.Bind("General","Enabled",true,"Автосохранение каждые 5 минут. При отключении слоты 20–23 доступны для загрузки.").Value;
            Logger.LogInfo("AutoSave ready. Slots 20-23, 300 seconds, timer="+enabledTimer);
        }catch(Exception e){enabledTimer=false; hooks?.UnpatchSelf(); Logger.LogError("AutoSave unavailable: "+e);}
    }
    void OnDestroy(){enabledTimer=false;hooks?.UnpatchSelf();}

    static bool On(GameObject go)=>go && go.activeInHierarchy;
    static bool Safe(ManagersScript m){
        var g=m.gameMN;var ui=m.uiMN;
        return ui.savable && !GameManager.nowEvent && !GameManager.eventBattle && !g.nowAction && !g.menuNPC &&
            g.pMove && g.pMove.controllable && g.CurrentPlayer && g.CurrentPlayer.dead==0 &&
            !m.buildMN.nowBuild && !On(ui.savePanel) && !On(ui.yesNoPanel) && !On(ui.settingPanel) &&
            !On(ui.mapCanvas) && !On(ui.choicesPanel) && !On(ui.shopPanel) && !On(ui.talkPanel) &&
            !On(ui.editPanel) && !On(ui.apparelPanel) && !On(m.inventory.subInventory) &&
            (!m.inventory.hoverSlot || string.IsNullOrEmpty(m.inventory.hoverSlot.itemKey)) &&
            m.save.saveButtons?.Length==Rotation.Limit;
    }
    void Update(){
        if(!enabledTimer || busy)return;
        try{
            var scene=SceneManager.GetActiveScene();
            if(SaveManager.GameModeStatic.gameMode!=SaveManager.GameMode.Adventure || FreeCoopSession.Active!=null ||
                !scene.name.Equals("scene_01",StringComparison.OrdinalIgnoreCase) || SaveManager.SaveStatic.loaded){
                if(world!=null || retry!=0){world=null;retry=0;}
                clock.Reset();return;
            }
            if(!world || world.gameObject.scene!=scene){
                if(Time.unscaledTime<find)return;
                find=Time.unscaledTime+1;
                world=GameObject.Find("Managers")?.GetComponent<ManagersScript>();
                clock.Reset();retry=0;
            }
            if(!world || !world.save || !world.uiMN || !world.gameMN || !world.inventory || !world.buildMN ||
                loading(world.save) || failed(world.save) || SaveManager.nowSaving || UIManager.paused ||
                Time.timeScale<=0 || (!Application.isFocused && !Application.isBatchMode))return;
            if(!clock.Advance(Time.unscaledDeltaTime) || Time.unscaledTime<retry || !Safe(world))return;
            retry=Time.unscaledTime+15;
            var target=store.Next(n=>Logger.LogWarning("AutoSave skipped unrecognised slot "+n));
            if(target==null){
                world.uiMN.GoLogText("Автосохранение пропущено. Слоты 20–23 заняты другими файлами.");
                retry=Time.unscaledTime+60;return;
            }
            busy=true;
            StartCoroutine(Write(world.save,target));
        }catch(Exception e){
            retry=Time.unscaledTime+60;
            Logger.LogError("AutoSave scheduling error: "+e.Message);
        }
    }

    // SaveCoroutine yields the native guard, which advances the native serializer on the main thread.
    // Scope only those individual steps. Never leave automatic privileges set across a frame.
    [ThreadStatic] static Request active;
    sealed class Request {
        internal SaveManager Save;
        internal Rotation.Target Target;
        internal Rotation Store;
        internal bool Done;
        internal bool Move(IEnumerator guard){
            active=this;
            try{return guard.MoveNext();}
            finally{active=null;}
        }
    }
    IEnumerator Write(SaveManager save,Rotation.Target target){
        var request=new Request{Save=save,Store=store,Target=target};
        IEnumerator outer=null, guard=null;
        try{
            outer=save.SaveCoroutine(target.Id);
            if(!outer.MoveNext() || (guard=outer.Current as IEnumerator)==null)yield break;
            while(save && request.Move(guard))yield return guard.Current;
            outer.MoveNext();
        }finally{
            busy=false;
            (guard as IDisposable)?.Dispose();
            (outer as IDisposable)?.Dispose();
            if(request.Done){retry=0;
                clock.Reset();
                Logger.LogInfo("AutoSave committed slot "+target.Id+" sequence "+target.Sequence);
            }else{
                retry=Time.unscaledTime+15;
                Logger.LogWarning("AutoSave deferred, slot "+target.Id+". Retrying in 15 s.");
            }
        }
    }

    [HarmonyPatch(typeof(SaveManager),"IsProtectedNativeSaveSlot"),HarmonyPostfix]
    static void Protect(SaveManager __instance,int __0,ref bool __result){
        // Native saves normally back up the previous body and all auxiliary files to 00.
        // Treat 00 as protected only inside our automatic write. Retain every native veto.
        if(__0==0 && active!=null && active.Save==__instance)__result=true;
        if(Rotation.Reserved(__0) && (active==null || active.Save!=__instance || active.Target.Id!=__0))__result=true;
    }
    [HarmonyPatch(typeof(SaveManager),"CommitNativeSaveFile"),HarmonyPrefix]
    static void Verify(string destination,string backup){
        var r=active;
        if(r==null)return;
        string file=Path.GetFileName(destination);
        if(file.StartsWith("SaveData",StringComparison.OrdinalIgnoreCase)){
            if(r.Done || !r.Store.Allowed(r.Target,destination,backup))throw new IOException("AutoSave destination changed or protected.");
        }else if(backup!=null || (file!="SaveView"+r.Target.Id+".xml" && file!="SaveMap"+r.Target.Id+".png" && file!="SaveImage"+r.Target.Id+".png")){
            throw new IOException("Unexpected AutoSave auxiliary path.");
        }
    }
    [HarmonyPatch(typeof(SaveManager),"CommitNativeSaveFile"),HarmonyPostfix]
    static void Record(string destination){
        var r=active;
        if(r==null || !Path.GetFileName(destination).StartsWith("SaveData",StringComparison.OrdinalIgnoreCase))return;
        try{r.Store.Committed(r.Target);r.Done=true;}
        catch(Exception e){Debug.LogError("AutoSave ownership marker failed. File preserved: "+e);}
    }
}
}
