using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Settlement {
internal sealed partial class Session {
    readonly List<Site> surfaceSites=new List<Site>(),depotSites=new List<Site>();
    InventorySlot outputView;
    internal string SupplyHint {get;private set;}="";

    // Only explicitly shared houses. Use the entrance, never the interior's world coordinates.
    IEnumerable<Site> DepotChests(){
        if(roles.Count==0)yield break;
        var homes=new Dictionary<int,ItemInfo>();
        foreach(var role in roles)if(role.Value==1 && Assignable(role.Key))homes[role.Key.houseID]=role.Key;
        if(homes.Count==0)yield break;
        foreach(var item in M.buildMN.build){
            if(!item || item.buildID<0 || !homes.TryGetValue(item.houseID,out var h) || opt.Excluded.Contains(item.buildID) ||
                item.gameObject.scene!=G.gameObject.scene || string.IsNullOrEmpty(item.itemKey) ||
                !item.itemKey.StartsWith("chest_",StringComparison.Ordinal) || !item.TryGetComponent<InventorySlot>(out var inv) ||
                inv.type!=InventorySlot.Type.None || item.lifeMax>0 && item.life<=0)continue;
            var box=new Site{Item=item,House=h,Inv=inv};
            if(box.Available && inv.slots.All(x=>x && !x.common))yield return box;
        }
    }
    bool Usable(Site s)=>s.Available && !Blocked(s) && !opt.Excluded.Contains(s.ID) &&
        (!s.House || HouseUse(s.House)==1) && (s.Item.lifeMax<=0 || s.Item.life>0) && M.buildMN.OwnCheck(s.Item);
    static bool Product(ItemSlot x)=>Plain(x) && x.attack==0 &&
        !x.itemKey.StartsWith("animal_",StringComparison.Ordinal);

    // A furnace is a bench with mixed storage, not a producer for hauling
    // or NPC orders. Only expose its four finished materials to manual recipes.
    static bool SharedStation(Site s)=>s.Inv.type==InventorySlot.Type.Bench &&
        (s.Key=="furnace_01" || s.Key.StartsWith("bench_",StringComparison.Ordinal));
    static bool Smelted(string key)=>key is "ironingot_01" or "goldingot_01" or "glass_01" or "charcoal_01";

    // This is a list of live slots, not another inventory. Native recipe checks and consumption
    // must address exactly the same stacks, including each iteration of a batch.
    void AddOutput(InventoryManager inv,List<ItemSlot> slots){
        if(!outputView){
            var obj=new GameObject("Settlement_Production");
            obj.SetActive(false);
            obj.transform.SetParent(M.transform,false);
            outputView=obj.AddComponent<InventorySlot>();
            outputView.enabled=false;
        }
        outputView.slots=slots.ToArray();
        outputView.size=slots.Count;
        inv.refInventory.Add(outputView);
    }

    internal void Link(InventoryManager inv){
        SupplyHint="";
        if(!opt.Craft || inv!=M.inventory || inv.refInventory==null || !inv.tmpSubInventory ||
            inv.tmpSubInventory.type!=InventorySlot.Type.Bench || inv.craftPanelID==int.MaxValue ||
            inv.craftPanelID==0 || G.tmpHouse!=0 || G.tmpStage!=0)return;
        var bench=inv.tmpSubInventory.GetComponent<ItemInfo>();
        if(!bench || bench.houseID!=0 || !M.buildMN.OwnCheck(bench) || !Surface(bench,null))return;
        inv.refInventory.Clear();
        if(opt.Excluded.Contains(bench.buildID))return;
        if(knownCount!=M.buildMN.build.Count || Time.unscaledTime>=refresh)Rebuild();
        var p=bench.transform.position;
        var flags=Points();
        var flag=Closest(flags,p);
        var region=Region(p,opt.Radius);
        bool Local(Site s){
            var owner=Closest(flags,s.Pos);
            if(flag!=null || owner!=null)return flag!=null && flag==owner;
            return !s.House && region!=null && Region(s.Pos,opt.Radius)==region && Near(s.Pos,p,opt.CraftRadius);
        }
        var sources=surfaceSites.Concat(DepotChests())
            .Where(s=>s.Inv!=inv.tmpSubInventory && s.Available && (s.Store || s.House || Output(s) || SharedStation(s)) &&
                Usable(s) && Local(s))
            .OrderBy(s=>D(p,s.Pos)).ThenBy(s=>s.ID);
        var seen=new HashSet<InventorySlot>();
        var products=new List<ItemSlot>();
        var boxes=new List<InventorySlot>();
        int producers=0;
        foreach(var s in sources){
            if(!seen.Add(s.Inv))continue;
            if(s.Store || s.House){
                if(s.Inv.slots.All(x=>x!=null))boxes.Add(s.Inv);
                continue;
            }
            int before=products.Count;
            bool furnace=s.Key=="furnace_01";
            foreach(var slot in s.Inv.slots)
                if(Product(slot) && (!furnace || Smelted(slot.itemKey)))products.Add(slot);
            if(products.Count>before)producers++;
        }
        // Drain finished production first to make room for the next shift.
        if(products.Count>0)AddOutput(inv,products);
        foreach(var box in boxes)inv.refInventory.Add(box);
        SupplyHint="Станции "+producers+"  ·  Сундуки "+boxes.Count;
    }
}
}
