using System;
using HarmonyLib;
using UnityEngine;
namespace FieldKit {
internal sealed class Homes {
    readonly Play s;
    readonly Func<string> sources;
    readonly Func<ItemInfo,int> query;
    internal Homes(Play play){
        s=play;
        if(play.Config.Settlement && BepInEx.Bootstrap.Chainloader.PluginInfos.TryGetValue("local.madisland.settlement",out var info)){
            var method=info.Instance?.GetType().GetMethod("HouseRole",new[]{typeof(ItemInfo)});
            if(method!=null)query=(Func<ItemInfo,int>)Delegate.CreateDelegate(typeof(Func<ItemInfo,int>),method);
            var stats=info.Instance?.GetType().GetMethod("CraftSources",Type.EmptyTypes);
            if(stats!=null)sources=(Func<string>)Delegate.CreateDelegate(typeof(Func<string>),stats);
        }
    }
    internal const string Store="Склад",School="Школа";
    internal string Sources=>sources?.Invoke()??"";
    internal string Role(ItemInfo house){
        var b=s.M.buildMN;
        if(!s.Config.Homes || !house || house.houseID<=0 || !b.houses.Contains(house) ||
           !b.OwnCheck(house) || house.itemKey=="house_hatch_01" || s.Config.Private.Contains(house.buildID))return "";
        return query?.Invoke(house) switch{1=>Store,3=>School,_=>""};
    }
}
[HarmonyPatch(typeof(InventoryManager),nameof(InventoryManager.FindCraftReference))]
internal static class BenchList {
    [HarmonyAfter("local.madisland.settlement")]
    static void Postfix(InventoryManager __instance){
        try{var s=Plugin.Live;s?.Backpack.Bind(__instance);}catch(Exception ex){Plugin.Warn("Backpack link",ex);}
    }
}
[HarmonyPatch(typeof(InventoryManager),nameof(InventoryManager.CraftItem))]
internal static class BeforeCraft {
    [HarmonyAfter("local.madisland.settlement")]
    static bool Prefix(InventoryManager __instance){
        try{var s=Plugin.Live;s?.Backpack.Bind(__instance);return true;}
        catch(Exception ex){Plugin.Warn("Backpack link",ex);return false;}
    }
}
}
