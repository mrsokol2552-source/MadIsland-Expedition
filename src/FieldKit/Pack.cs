using System;
using System.Linq;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace FieldKit {
// No material is moved or copied. The game moves the open bag to visible slots 50+.
internal sealed class Pack {
    readonly Play s;
    readonly InventorySlot view;
    readonly List<ItemSlot> carried=new List<ItemSlot>(72);
    internal Pack(Play s){
        this.s=s;
        var o=new GameObject("FieldKit_Ingredients");
        o.SetActive(false);o.transform.SetParent(s.View.Root.transform,false);
        view=o.AddComponent<InventorySlot>();view.enabled=false;
        view.slots=Array.Empty<ItemSlot>();
    }
    internal static bool Material(ItemSlot x)=>x && x.common==null && x.stack>0 && !string.IsNullOrEmpty(x.itemKey) &&
        x.itemLife==0 && x.attack==0 && x.toolType!=ItemData.ToolType.Weapon && x.toolType!=ItemData.ToolType.Shield;
    IEnumerable<ItemSlot> InBag(){
        var inv=s.I;
        var bag=s.G.CurrentPlayer.bag;
        if(!bag || bag.slots==null || bag.slots.Length!=bag.size || bag.size>inv.subCount)yield break;
        bool opened=inv.tmpSubInventory==bag && Play.On(inv.subInventory);
        for(int i=0;i<bag.size;i++){
            var x=opened?inv.itemSlot[i+50]:bag.slots[i];
            if(Material(x))yield return x;
        }
    }
    internal void Bind(InventoryManager inv){
        if(inv!=s.I || inv.refInventory==null || !view)return;
        inv.refInventory.Remove(view);
        if(!s.Config.Pack || inv.craftPanelID==0 || inv.craftPanelID==int.MaxValue ||
            !inv.tmpSubInventory || inv.tmpSubInventory.type!=InventorySlot.Type.Bench)return;
        carried.Clear();
        for(int i=0;i<inv.baseCount;i++)if(Material(inv.itemSlot[i]))carried.Add(inv.itemSlot[i]);
        if(!inv.refInventory.Contains(s.G.CurrentPlayer.bag))carried.AddRange(InBag());
        view.slots=carried.ToArray();view.size=view.slots.Length;
        if(view.size>0)inv.refInventory.Add(view);
    }
    internal bool Active(InventoryManager inv)=>inv==s.I && inv.craftPanelID==0 && s.Config.Pack;
    internal bool Enough(InventoryManager inv,string key,float need){
        for(int i=0;i<inv.baseCount;i++)if(inv.itemSlot[i].itemKey==key)need-=inv.itemSlot[i].stack;
        if(need>0)foreach(var x in InBag())if(x.itemKey==key)need-=x.stack;
        return need<=0;
    }
    internal bool Check(InventoryManager inv,int row){
        if(!inv.TryGetDisplayedRecipe(row,out _,out _,out var r) || !r || r.required==null)return false;
        return r.required.All(x=>x!=null && x.itemData && Enough(inv,x.itemData.name,x.count));
    }
    internal void Consume(InventoryManager inv,string key,ItemData result,ref float count,ref int products){
        foreach(var x in InBag()){
            if(x.itemKey!=key)continue;
            inv.CraftConsume(key,result,x,ref count,ref products);
            if(count<=0)break;
        }
    }
    internal void Refresh(InventoryManager inv){
        if(inv!=s.I || !s.Config.Pack || inv.craftPanelID==int.MaxValue)return;
        if(inv.craftPanelID!=0){
            if(!inv.tmpSubInventory || inv.tmpSubInventory.type!=InventorySlot.Type.Bench)return;
            for(int i=0;i<inv.baseCount;i++)inv.StackTextChange(i,false);
        } else if(Play.On(inv.subInventory) && inv.tmpSubInventory==s.G.CurrentPlayer.bag)
            for(int i=0;i<inv.tmpSubInventory.size;i++)inv.StackTextChange(i+50,false);
    }
}
[HarmonyPatch(typeof(InventoryManager),nameof(InventoryManager.HasCraftMaterial))]
internal static class BagMaterials {
    static void Postfix(InventoryManager __instance,CraftInfo.Required material,ref bool __result){
        if(__result || __instance.craftPanelID!=0 || material?.itemData==null)return;
        var p=Plugin.Live?.Backpack;
        if(p?.Active(__instance)==true)__result=p.Enough(__instance,material.itemData.name,material.count);
    }
}
[HarmonyPatch(typeof(InventoryManager),nameof(InventoryManager.CraftableCheckSlot))]
internal static class BagRecipe {
    static void Postfix(InventoryManager __instance,int slotID,ref bool __result){
        if(__result || __instance.craftPanelID!=0)return;
        var p=Plugin.Live?.Backpack;
        if(p?.Active(__instance)!=true || !p.Check(__instance,slotID))return;
        var row=__instance.itemSlot[100+slotID];
        row.GetComponent<Button>().interactable=true;row.GetComponent<Image>().color=Color.white;
        __result=true;
    }
}
// Native hand crafting traverses slots 0..baseCount-1 for each ingredient. Only extend a nonzero remainder.
[HarmonyPatch(typeof(InventoryManager),nameof(InventoryManager.CraftConsume))]
internal static class BagConsume {
    static void Postfix(InventoryManager __instance,string reqItemName,ItemData tmpItem,ItemSlot consumeSlot,ref float count,ref int getCount){
        if(count<=0 || __instance.craftPanelID!=0 || __instance.baseCount<1 ||
            consumeSlot!=__instance.itemSlot[__instance.baseCount-1])return;
        var p=Plugin.Live?.Backpack;
        if(p?.Active(__instance)==true)p.Consume(__instance,reqItemName,tmpItem,ref count,ref getCount);
    }
}
[HarmonyPatch(typeof(InventoryManager),nameof(InventoryManager.CraftItem))]
internal static class PackCounts {
    static void Postfix(InventoryManager __instance){Plugin.Live?.Backpack.Refresh(__instance);}
}
}
