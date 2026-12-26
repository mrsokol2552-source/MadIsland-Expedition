using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace Settlement {
internal sealed partial class Session {
    readonly HashSet<CommonStates> cadets=new HashSet<CommonStates>();
    readonly Dictionary<CommonStates,string> armor=new Dictionary<CommonStates,string>();
    static readonly Weapon[] shields={
        new Weapon(4,26,"shield_40"),new Weapon(3,9,"shield_06"),
        new Weapon(2,3,"shield_02"),new Weapon(1,2,"shield_01")
    };
    internal bool Learned(CommonStates c)=>cadets.Contains(c);
    internal string Teach(int id){
        var f=Inspect(id);
        if(f==null || BlockedReason()!="" || !Near(f.Pos,G.player.transform.position,opt.Radius))return "Нужно лично прийти на базу в мирное время.";
        if(!HasSchool(f))return "Выберите дом внизу и нажмите «Школа».";
        int n=0;
        foreach(var c in f.People.Where(CanArm)){
            if(!c.bag || c.bag.slots==null || c.bag.size<1 || c.nMove.tmpEnemy || !Near(f.Pos,c.transform.position,opt.Radius) ||
               c.nMove.patrolState!=NPCMove.PatrolState.None || c.maxFaint>0 && c.faint<=0 || bookings.Any(x=>x.Person==c))continue;
            if(cadets.Add(c))n++;
        }
        return n==0?"Нет новых учеников рядом с флагом.":"Обучено жителей — "+n+". Меч и щит действуют из личного рюкзака.";
    }
    // Real, removable equipment in the NPC's native bag. Never give a skeleton a missing attachment.
    ItemSlot Carried(CommonStates c,IEnumerable<Weapon> kinds){
        if(!c || !Learned(c) || !c.bag || c.bag.slots==null)return null;
        var inv=M.inventory;
        bool opened=Open && inv.tmpSubInventory==c.bag;
        ItemSlot best=null;
        int rank=0;
        for(int i=0;i<c.bag.slots.Length;i++){
            ItemSlot x=opened && i<inv.subCount?inv.itemSlot[50+i]:c.bag.slots[i];
            if(!x || x.stack!=1 || x.common || x.itemLife<=0 || string.IsNullOrEmpty(x.itemKey))continue;
            foreach(var w in kinds)if(w.Key==x.itemKey && (w.Level>rank || w.Level==rank && best && x.attack>best.attack)){rank=w.Level;best=x;}
        }
        return best;
    }
    internal ItemSlot WeaponInUse(CommonStates c)=>!Empty(c.equip[1])?c.equip[1]:Carried(c,kit);
    internal int Guard(CommonStates c){
        var shield=Carried(c,shields);
        return shield?shields.First(x=>x.Key==shield.itemKey).Level*6:0;
    }
    internal float CombatRate(CommonStates target,CommonStates source,float rate){
        if(rate<=0 || rate>=10000 || !source || !target || target==source)return rate;
        if(Learned(source) && Eligible(source) && source.attack>0 && Empty(source.equip[1])){
            var w=Carried(source,kit);
            if(w)rate*=1f+Mathf.Max(0,w.attack)/source.attack;
        }
        if(Learned(target) && Eligible(target))rate*=1f-Guard(target)*.01f;
        return rate;
    }
    bool Outfit(CommonStates c,Order order,Arsenal a,bool defense){
        if(!c.bag || c.bag.slots==null || c.bag.slots.Length!=c.bag.size || c.bag.size<=0)return false;
        if(defense && (c.equip.Length<=6 || !Empty(c.equip[6])))return false;
        var list=defense?shields:kit;
        var managed=defense?armor:issued;
        var worn=Carried(c,list);
        bool held=!defense && !Empty(c.equip[1]);
        if(held && worn)return false;
        if(held)worn=c.equip[1];
        int was=0;
        if(worn){
            if(!managed.TryGetValue(c,out string key) || key!=worn.itemKey || worn.stack!=1)return false;
            was=list.FirstOrDefault(t=>t.Key==key)?.Level??4;
        }
        // Graduates can turn in a lower-powered automatic club even within the same rank.
        if(held && was==order.Level)was--;
        if(was>=order.Level)return false;
        var target=worn && !held?worn:c.bag.slots.FirstOrDefault(Empty);
        if(!target)return false;
        for(int rank=order.Level;rank>was;rank--){
            foreach(bool existing in new[]{true,false})foreach(var w in list){
                if(w.Level!=rank)continue;
                var d=Item(w.Key);
                if(!d || worn && !defense && d.attack<=worn.attack)continue;
                var stock=existing?StockItem(a,d):null;
                if(existing && !stock || !existing && w.Station!="" && !a.Stations.Contains(w.Station))continue;
                var back=worn?(stock??a.Boxes.FirstOrDefault(Empty)):null;
                if(worn && !back)continue;
                var bill=new Dictionary<string,int>();
                if(!stock && !Plan(a,Recipe(w.Panel,w.Key),1,bill))continue;
                var newSlot=M.inventory.CreateItemSlot();
                try{
                    if(stock)CopyGear(stock,newSlot);else M.itemMN.ItemToSlot(d,newSlot,1);
                    if(held)M.randChar.UnEquip(c,worn);
                    if(worn)CopyGear(worn,back);
                    if(held)Spend(worn,1);
                    CopyGear(newSlot,target);
                    if(!stock)Debit(a,bill);else if(!worn)Spend(stock,1);
                    managed[c]=w.Key;
                    order.Report="В рюкзаке · "+d.GetItemName();
                    actions.Add("kit "+w.Key+" #"+c.friendID);
                    if(held)M.randChar.EquipEffectCheck(c,1);
                    return true;
                }finally{M.inventory.DestroyCreatedItemSlot(newSlot);}
            }
        }
        return false;
    }
}
[HarmonyPatch(typeof(CommonStates),nameof(CommonStates.DamageCheck),new Type[]{typeof(CommonStates),typeof(float),typeof(bool),typeof(bool)},
    new ArgumentType[]{ArgumentType.Normal,ArgumentType.Normal,ArgumentType.Out,ArgumentType.Out})]
internal static class TrainingDamage {
    static void Prefix(CommonStates __instance,CommonStates attacker,ref float rate){
        try{var s=Plugin.Current;if(s!=null)rate=s.CombatRate(__instance,attacker,rate);}
        catch(Exception e){Debug.LogWarning("Settlement attack: "+e.Message);}
    }
}
}
