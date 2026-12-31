using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using TMPro;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using HarmonyLib;
using MadIsland.FreeMode;
namespace FieldKit {
internal sealed class Options {
    internal bool Pack,Show,Route,NpcRoute,Markers,Tint,Homes,Shortcuts,Menu,Badges,Settlement,Rotation,RopeAssist;
    internal readonly HashSet<int> Private=new HashSet<int>();
    internal Options(ConfigFile config){
        bool B(string key,string desc)=>config.Bind("FieldKit",key,true,desc).Value;
        Pack=B("Backpack","Материалы из своего рюкзака при ручном крафте, с панели и из рюкзака на верстаках.");
        Show=B("Hints","Подсказки управления. В игре F2 переключает их до перезапуска.");
        Badges=B("Badges","Показывать клавиши, проценты запасов и часы.");
        Menu=B("Menu","Увеличить ширину меню и выделить пункты.");
        Shortcuts=B("Shortcuts","Дополнительные клавиши B, J, K, C, N и V.");
        RopeAssist=B("RopeAssist","Подсветить верёвку у вождя и расширить область ЛКМ при игре мужчиной с ножом.");
        Rotation=B("RotateBuildings","Поворот при установке и переносе. R на 90°, Shift + R на 15°.");
        NpcRoute=B("NpcDetour","Жители обходят препятствия по дороге к постройкам, рабочим точкам и кроватям на поверхности.");
        Route=B("MouseDetour","Локальный обход препятствий на поверхности при движении мышью.");
        Markers=B("Forage","Левый Alt показывает ресурсы вокруг героя.");
        Tint=B("Variation","Небольшие различия оттенков кустов и камней.");
        Homes=B("Houses","Показывать назначения домов и подсказки F7.");
        if(Chainloader.PluginInfos.TryGetValue("local.madisland.settlement",out var plug) && plug.Instance!=null){
            var f=plug.Instance.Config;
            Settlement=plug.Metadata.Version>=new Version(1,4,0) && f.TryGetEntry<bool>("Main","Enabled",out var enabled) && enabled.Value;
            if(f.TryGetEntry<string>("Rules","PrivateBuildings",out var val))
                foreach(var x in val.Value.Split(',',';',' '))if(int.TryParse(x,out var id))Private.Add(id);
        }
    }
}
[BepInPlugin(ModInfo.Id,"Mad Island FieldKit","1.7.0")]
[BepInDependency("local.madisland.settlement",BepInDependency.DependencyFlags.SoftDependency)]
public sealed class Plugin:BaseUnityPlugin {
    const string Hash="BEC736197EB114DC62F3C6C4DF5425C58DF9F5456546A05A2112ADAFB2B743DB";
    internal static Play Active;
    internal static Play Live=>Active!=null && Active.Ready()?Active:null;
    static Plugin self;
    Options options; Harmony hooks;
    float seek;
    internal static void Warn(string message,Exception ex){if(self)self.Logger.LogWarning(message+" "+ex);}
    void Awake(){
        if(!Config.Bind("Main","Enabled",true,"Включить дополнение для приключения.").Value)return;
        using(var sha=SHA256.Create())
        using(var fs=File.OpenRead(typeof(GameManager).Assembly.Location)){
            if(BitConverter.ToString(sha.ComputeHash(fs)).Replace("-","")!=Hash){Logger.LogWarning("Unknown game build");return;}
        }
        self=this;
        options=new Options(Config);
        hooks=new Harmony(ModInfo.Id);hooks.PatchAll(typeof(Plugin).Assembly);
        Logger.LogInfo("FieldKit ready; settlement flags="+options.Settlement);
    }
    void OnDestroy(){if(self==this){Active?.Rope.Hide();self=null;Active=null;hooks?.UnpatchSelf();}}
    void LateUpdate(){
        if(self!=this)return;
        try{
            if(Active!=null && (!Active.M || !Active.M.gameMN || !Active.M.gameObject.scene.isLoaded)){Active=null;}
            if(Active==null){
                if(Time.unscaledTime<seek)return;seek=Time.unscaledTime+.55f;
                if(SaveManager.GameModeStatic.gameMode!=SaveManager.GameMode.Adventure || FreeCoopSession.Active!=null ||
                    !SceneManager.GetActiveScene().name.Equals("scene_01",StringComparison.OrdinalIgnoreCase) || SaveManager.SaveStatic.loaded)return;
                var o=GameObject.Find("Managers");var m=o?o.GetComponent<ManagersScript>():null;
                if(!m || !m.gameMN || !m.uiMN || !m.npcMN || !m.itemMN || !m.inventory || !m.buildMN || !m.gameMN.pMove ||
                   !m.uiMN.stageNameText || !m.gameMN.pMove.controllable)return;
                Active=new Play(m,options);Logger.LogInfo("Adventure controls initialized");
            }
            if(Active.Ready())Active.Update();else Active.Hide();
        }catch(Exception e){
            Warn("Interface suspended",e);Active?.Hide();Active=null;enabled=false;
        }
    }
}
internal sealed partial class Play {
    internal readonly ManagersScript M;internal readonly Options Config;
    internal readonly RopeFocus Rope=new RopeFocus();
    internal readonly Placement Placement=new Placement();
    internal readonly Detour Path=new Detour();
    internal readonly Homes Buildings;
    internal readonly Pack Backpack;
    internal readonly Hud View;
    internal readonly Forage Nature;
    internal GameManager G=>M.gameMN;
    internal UIManager U=>M.uiMN;
    internal InventoryManager I=>M.inventory;
    internal bool Hints,Help;
    static readonly AccessTools.FieldRef<SaveManager,bool> Loading=AccessTools.FieldRefAccess<SaveManager,bool>("nativeLoading");
    static readonly AccessTools.FieldRef<SaveManager,bool> Failure=AccessTools.FieldRefAccess<SaveManager,bool>("nativeLoadAborted");
    internal Play(ManagersScript m,Options opt){
        M=m;Config=opt;Hints=opt.Show;Buildings=new Homes(this);View=new Hud(this);Nature=new Forage(this);Backpack=new Pack(this);
    }
    internal bool Ready()=>M && G && G.pMove && G.CurrentPlayer && U && I && M.save && M.buildMN && M.npcMN &&
        SaveManager.GameModeStatic.gameMode==SaveManager.GameMode.Adventure && FreeCoopSession.Active==null &&
        !SaveManager.SaveStatic.loaded && !SaveManager.nowSaving && !Loading(M.save) && !Failure(M.save);
    internal static bool On(GameObject go)=>go && go.activeInHierarchy;
    internal bool Typing(){
        if(On(G.debugCanvas) || On(U.talkEditPanel) || U.nameInput && U.nameInput.isActiveAndEnabled ||
           U.mainInputField && On(U.mainInputField.gameObject) || U.nameEditInput && On(U.nameEditInput.gameObject))return true;
        var es=EventSystem.current;
        var selected=es?es.currentSelectedGameObject:null;
        return selected && selected.activeInHierarchy && (selected.GetComponent<TMP_InputField>() || selected.GetComponent<InputField>());
    }
    internal bool Modal=>On(U.savePanel)||On(U.settingPanel)||On(U.yesNoPanel)||On(U.controlGuidePanel)||On(U.choicesPanel)||On(U.shopPanel)||On(U.editPanel)||On(U.apparelPanel)||On(U.talkPanel);
    internal void Hide(){Rope.Hide();HideHud();}
    void HideHud(){if(View.Root)View.Root.SetActive(false);Help=false;Path.Reset();}
    internal bool CanShow=>!GameManager.nowEvent && !GameManager.eventBattle && !Typing() && !Modal && U.mainCanvasGrp &&
        U.mainCanvasGrp.alpha>.1f && G.CurrentPlayer.dead==0;
    internal void Update(){
        Placement.Tick(this);
        Rope.Tick(this);
        if(!CanShow){HideHud();return;}
        if(!View.Root.activeSelf)View.Root.SetActive(true);
        if(Input.GetKeyDown(KeyCode.F1))Help=!Help;
        if(Input.GetKeyDown(KeyCode.F2)){Hints=!Hints;Help=false;}
        if(Input.GetKeyDown(KeyCode.Escape))Help=false;
        if(Config.Shortcuts && Input.anyKeyDown && !Help && !Input.GetKey(KeyCode.LeftControl) &&
           !Input.GetKey(KeyCode.LeftAlt) && !Input.GetKey(KeyCode.LeftShift))View.Shortcut();
        View.Draw();
    }
}
}
