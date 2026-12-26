using System;
using System.Collections;
using System.IO;
using System.Security.Cryptography;
using BepInEx;
using HarmonyLib;
using MadIsland.FreeMode;

namespace Expedition.Tools {
// Independent implementation targeting only the public pack's supported Adventure build.
[BepInPlugin(Id,"Expedition AutoTools","0.2.0")]
public sealed class Plugin : BaseUnityPlugin {
    const string Id="local.madisland.autotools";
    const string Build="BEC736197EB114DC62F3C6C4DF5425C58DF9F5456546A05A2112ADAFB2B743DB";
    static Plugin active;
    Harmony hooks;
    AccessTools.FieldRef<PlayerMove,ManagersScript> managers;

    void Awake(){
        if(!Config.Bind("General","Enabled",true,"Подбирать инструмент в начале добычи.").Value)return;
        using(var hash=SHA256.Create())
        using(var stream=File.OpenRead(typeof(PlayerMove).Assembly.Location)){
            if(BitConverter.ToString(hash.ComputeHash(stream)).Replace("-","")!=Build){
                Logger.LogWarning("Unknown game build. AutoTools will stay off.");return;
            }
        }
        var harvest=AccessTools.Method(typeof(PlayerMove),"Harvest",new[]{typeof(ItemInfo)});
        if(harvest==null || harvest.ReturnType!=typeof(IEnumerator) || Harmony.GetPatchInfo(harvest)?.Owners.Count>0){
            Logger.LogWarning("Cannot exclusively hook Harvest. AutoTools will stay off.");return;
        }
        managers=AccessTools.FieldRefAccess<PlayerMove,ManagersScript>("_mn");
        hooks=new Harmony(Id);
        hooks.Patch(harvest,postfix:new HarmonyMethod(typeof(Plugin),nameof(Wrap)));
        active=this;Logger.LogInfo("Expedition AutoTools ready");
    }
    void OnDestroy(){
        if(active==this)active=null;
        hooks?.UnpatchSelf();
    }
    static void Wrap(PlayerMove __instance,ItemInfo __0,ref IEnumerator __result){
        if(active && __result!=null && __0 && ToolRules.Classify(__0.itemKey)!=Job.Skip)
            __result=StartWithTool(__instance,__0,__result);
    }
    // Delayed selection: the game can create an iterator and cancel the action before it runs.
    static IEnumerator StartWithTool(PlayerMove actor,ItemInfo resource,IEnumerator original){
        try{
            if(active){
                try{active.Equip(actor,resource);}
                catch(Exception e){active.Logger.LogError("AutoTools suspended: "+e);active=null;}
            }
            while(original.MoveNext())yield return original.Current;
        }finally{(original as IDisposable)?.Dispose();}
    }

    static bool Busy(ItemSlot s)=>s && (s.common || !string.IsNullOrEmpty(s.itemKey));
    void Equip(PlayerMove actor,ItemInfo resource){
        if(!actor || !resource || actor.target!=resource.gameObject || resource.life<=0 ||
           !actor.controllable || actor.wasd || actor.guard || actor.toolAction ||
           SaveManager.GameModeStatic.gameMode!=SaveManager.GameMode.Adventure || FreeCoopSession.Active!=null ||
           GameManager.nowEvent || SaveManager.nowSaving || SaveManager.SaveStatic.loaded)return;
        var scene=managers(actor);
        var hero=actor.common;
        if(!scene || !scene.gameMN || !scene.randChar || !scene.itemMN || !scene.inventory ||
           !scene.uiMN || !scene.npcMN || !hero || hero.dead!=0 || !hero.anim ||
           scene.gameMN.CurrentPlayer!=hero || !scene.gameMN.IsPlayer(hero) ||
           scene.gameMN.nowAction || scene.gameMN.menuNPC!=null)return;
        var bag=scene.inventory;
        if(bag.GetEquipmentOwner()!=hero || hero.equip==null || hero.equip.Length<2 || !hero.equip[1] ||
           bag.itemSlot==null || bag.itemSlot.Length<42 || !bag.itemSlot[41] || !bag.equipSlot ||
           Busy(bag.equipSlot) || Busy(bag.hoverSlot) || Busy(bag.stockSlot))return;
        var job=ToolRules.Classify(resource.itemKey);
        bool Fits(ItemSlot s){
            if(!s || string.IsNullOrEmpty(s.itemKey) || s.itemLife<=0)return false;
            if(job==Job.Chop)return scene.itemMN.CanChop(s,resource.itemKey,out _);
            return ToolRules.CanMine(job,s.toolType.ToString());
        }
        if(Fits(hero.equip[1]))return;
        int end=Math.Min(40,bag.baseCount);
        for(int i=0;i<end;i++){
            var tool=bag.itemSlot[i];
            if(!tool || tool.common || tool.slotID!=i || tool.stack!=1 || bag.IsEquipSlot(i) || !Fits(tool))continue;
            string key=tool.itemKey;
            var item=scene.itemMN.FindItem(key);
            if(!item || item.maxStack!=1 || item.itemType!=ItemData.ItemType.Tool || item.toolType!=tool.toolType ||
               scene.randChar.ItemTypeToEquipID(item.itemType)!=1 ||
               scene.randChar.EquipableNPCCache(key)?.Contains(hero.npcID)!=true)continue;
            scene.randChar.EquipItem(hero,tool);
            if(hero.equip[1].itemKey!=key)throw new InvalidOperationException("EquipItem did not equip "+key);
            return;
        }
    }
}
}
