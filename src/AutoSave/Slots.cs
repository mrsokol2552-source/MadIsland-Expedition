using System;
using System.Collections;
using System.IO;
using System.Xml;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace Expedition.AutoSave {
[HarmonyPatch]
internal static class Slots {
    static readonly AccessTools.FieldRef<SaveManager,bool[]> Pending=AccessTools.FieldRefAccess<SaveManager,bool[]>("pendingSavePreviews");
    static readonly AccessTools.FieldRef<SaveManager,Sprite[]> Owned=AccessTools.FieldRefAccess<SaveManager,Sprite[]>("ownedSavePreviews");

    [HarmonyPatch(typeof(SaveManager),"Start"),HarmonyPostfix]
    static void Extend(SaveManager __instance,ref IEnumerator __result){
        __result=Initialize(__instance,__result);
    }
    static IEnumerator Initialize(SaveManager save,IEnumerator original){
        try{while(original.MoveNext())yield return original.Current;}
        finally{(original as IDisposable)?.Dispose();}
        if(!save || save.saveButtons==null || save.saveButtons.Length!=Rotation.First ||
           !save.saveVirtPanel || !save.saveButton || Pending(save).Length!=Rotation.First || Owned(save).Length!=Rotation.First)yield break;
        try{
            var buttons=save.saveButtons;
            Array.Resize(ref buttons,Rotation.Limit);
            Array.Resize(ref Pending(save),Rotation.Limit);
            Array.Resize(ref Owned(save),Rotation.Limit);
            for(int id=Rotation.First;id<Rotation.Limit;id++){
                var go=UnityEngine.Object.Instantiate(save.saveButton,save.saveVirtPanel.transform,false);
                go.name="ExpeditionAutoSave"+id;
                go.GetComponent<SaveButton>().saveButtonID=id;
                go.GetComponent<Image>().color=save.autoSaveColor;
                go.SetActive(true);
                buttons[id]=go;
                Label(go,id);
                Pending(save)[id]=File.Exists(Path.Combine(Application.streamingAssetsPath,"XML","SaveImage"+id+".png"));
            }
            save.saveButtons=buttons;
            save.LoadVisibleSavePreviews();
        }catch(Exception e){Debug.LogError("AutoSave slots unavailable: "+e);}
    }
    static void Label(GameObject go,int id){
        var label=go.GetComponentInChildren<Text>(true);
        if(!label)return;
        string head="Авто "+id;
        string dir=Path.Combine(Application.streamingAssetsPath,"XML");
        string data=Path.Combine(dir,"SaveData"+id+".xml");
        if(!File.Exists(data)){label.text=head+"\nСвободно";return;}
        string date=File.GetLastWriteTime(data).ToString("dd.MM.yyyy HH:mm:ss");
        string day="";
        try{
            using(var view=XmlReader.Create(Path.Combine(dir,"SaveView"+id+".xml"),new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,MaxCharactersInDocument=16384})){
                if(view.ReadToFollowing("dayCount"))day="\nДень "+view.ReadElementContentAsInt();
            }
        }catch(Exception){/* A missing preview must not prevent loading the world. */}
        label.text=head+"\n"+date+day;
    }

    [HarmonyPatch(typeof(SaveManager),nameof(SaveManager.SaveTextChange)),HarmonyPostfix]
    static void Refresh(SaveManager __instance,int __0){
        if(Rotation.Reserved(__0) && __instance.saveButtons.Length>__0)Label(__instance.saveButtons[__0],__0);
    }
    [HarmonyPatch(typeof(UIManager),nameof(UIManager.SaveOpen)),HarmonyPostfix]
    static void Toggle(UIManager __instance,string __0){
        if(!__instance.savePanel || !__instance.savePanel.activeSelf)return;
        var list=__instance.savePanel.transform.Find("SaveVertPanel");
        if(!list)return;
        for(int i=Rotation.First;i<Rotation.Limit;i++){
            var row=list.Find("ExpeditionAutoSave"+i);
            if(row)row.gameObject.SetActive(__0!="Save");
        }
    }
    [HarmonyPatch(typeof(SaveButton),nameof(SaveButton.PushSaveSlot)),HarmonyPrefix]
    static bool CanClick(SaveButton __instance){
        if(!Rotation.Reserved(__instance.saveButtonID))return true;
        var save=GameObject.Find("SaveManager")?.GetComponent<SaveManager>();
        return save && save.saveButton && save.saveButton.GetComponent<SaveButton>().state!="Save";
    }
}
}
