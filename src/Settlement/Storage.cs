using System;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using Job=NPCMove.WorkType;
namespace Settlement {
internal sealed partial class Session {
    ItemData Item(string key){
        if(string.IsNullOrEmpty(key))return null;
        if(!data.TryGetValue(key,out var d) || d==null)data[key]=d=M.itemMN.FindItem(key);
        return d;
    }
    static bool Empty(ItemSlot s)=>s!=null && s.common==null && s.stack==0 && string.IsNullOrEmpty(s.itemKey);
    static bool Plain(ItemSlot s)=>s!=null && s.common==null && s.stack>0 && !string.IsNullOrEmpty(s.itemKey) && s.itemLife==0 &&
        (s.toolType==ItemData.ToolType.None || s.toolType==ItemData.ToolType.Plant || s.toolType==ItemData.ToolType.Fish);
    static bool Compatible(ItemSlot a,ItemSlot b)=>a.itemKey==b.itemKey && a.itemLife==b.itemLife && a.attack==b.attack &&
        a.toolType==b.toolType && a.itemColor.Equals(b.itemColor) && (a.hsb==b.hsb || a.hsb!=null && b.hsb!=null && a.hsb.SequenceEqual(b.hsb));
    static int Units(Site site,string key)=>site.Inv.slots.Where(s=>s!=null && s.common==null && s.itemKey==key).Sum(s=>s.stack);
    static float Capacity(Site s)=>s.Key=="foodstorage_02"?2000f:1000f;
    static bool Band(bool prior,int now,int low,int high)=>now<high && (prior || now<low);
    static bool Output(Site s)=>s.Key=="factory_harvest_01" || s.Key=="factory_breed_01" ||
        s.Work!=null && (s.Work.workType==Job.Wood || s.Work.workType==Job.Stone || s.Work.workType==Job.Dig || s.Work.workType==Job.Fishing);
    void CountStock(Village v){
        int wood=0,stone=0,iron=0;
        float food=0,max=0;
        foreach(var s in v.Sites.Concat(v.Overflow)){
            if(!s.Available || Blocked(s))continue;
            if(s.Inv.type==InventorySlot.Type.FoodStorage && s.Inv.slots[0]!=null){food+=s.Inv.slots[0].itemLife;max+=Capacity(s);}
            if(!s.Store && !s.House && !Output(s))continue;
            foreach(var x in s.Inv.slots){
                if(x==null || x.common!=null)continue;
                switch(x.itemKey){
                    case "wood_01":wood+=x.stack;break;
                    case "stone_01":stone+=x.stack;break;
                    case "iron_01":iron+=x.stack;break;
                }
            }
        }
        v.WoodStock=wood; v.StoneStock=stone; v.IronStock=iron;
        v.Wood=Band(v.Wood,wood,opt.WoodMin,opt.WoodMax);
        v.Stone=Band(v.Stone,stone,opt.StoneMin,opt.StoneMax);
        v.Iron=Band(v.Iron,iron,opt.IronMin,opt.IronMax);
        v.Food=max>0 && Band(v.Food,(int)(100*food/max),opt.FoodMin,opt.FoodMax);
    }
    static string Group(string k){
        if(string.IsNullOrEmpty(k))return "";
        if(k.StartsWith("food_") || k.StartsWith("fish_") || k.StartsWith("herb_") || k.StartsWith("mushroom_"))return "food";
        if(k.StartsWith("seed_"))return "seed";
        if(k=="wood_01" || k=="sap_01" || k=="fiber_01" || k=="leaf_01" || k=="branch_01")return "wood";
        if(k=="stone_01" || k=="iron_01" || k=="soil_01" || k.StartsWith("ore_"))return "rock";
        return "";
    }
    // Use closed inventories only. Commit the whole transfer synchronously on the Unity thread.
    int Transfer(Site from,ItemSlot src,Site dest,int limit){
        var points=Points();
        return MoveStack(from,src,dest,limit,points,Closest(points,from.Pos));
    }
    int MoveStack(Site from,ItemSlot src,Site dest,int limit,List<Flag> points,Flag owner){
        if(Open || from==dest || !from.Available || !dest.Available || !Plain(src) || limit<=0 ||
            !from.Inv.slots.Contains(src) || !Usable(dest) || !Usable(from))return 0;
        if(owner!=Closest(points,dest.Pos) || owner==null && (dest.House || !Near(from.Pos,dest.Pos,opt.Radius)))return 0;
        var item=Item(src.itemKey);
        if(item==null || item.maxStack<1 || item.itemLife!=0 || item.toolType!=src.toolType || item.attack!=src.attack)return 0;
        var target=dest.Inv.slots.FirstOrDefault(x=>Plain(x) && Compatible(x,src) && x.stack<item.maxStack)
            ??dest.Inv.slots.FirstOrDefault(Empty);
        if(target==null || target==src)return 0;
        int count=Math.Min(Math.Min(limit,src.stack),item.maxStack-target.stack);
        if(count<1)return 0;
        // No inventory callbacks between the two writes. Never move characters, equipment or durability.
        if(Empty(target)){
            var hsb=src.hsb==null?null:(float[])src.hsb.Clone();
            target.itemImage=src.itemImage??item.itemSprite;
            target.itemKey=src.itemKey;target.itemColor=src.itemColor;target.itemLife=src.itemLife;
            target.hsb=hsb;target.attack=src.attack;target.toolType=src.toolType;
        }
        target.stack+=count;
        Spend(src,count);
        return count;
    }
    static void Spend(ItemSlot src,int count){
        src.stack-=count;
        if(src.stack==0){
            src.itemKey="";src.itemImage=null;src.attack=0;src.itemLife=0;src.toolType=ItemData.ToolType.None;
            src.itemColor=Color.white;src.hsb=new float[]{0,1,1};
        }
    }
    int Affinity(Site dest,string key){
        bool empty=true,same=false;
        string group=Group(key);
        foreach(var slot in dest.Inv.slots){
            if(slot==null || Empty(slot))continue;
            empty=false;
            if(slot.itemKey==key && Plain(slot))return 0;
            if(group!="" && Group(slot.itemKey)==group)same=true;
        }
        return empty?1:same?2:3;
    }
    int Store(Village v,Site from,ItemSlot src,int limit){
        if(!Plain(src))return 0;
        string key=src.itemKey;
        int moved=0;
        // Use outdoor storage first. An opted-in depot is overflow space, even without samples.
        var points=Points();
        var owner=Closest(points,from.Pos);
        var stores=owner==null?v.Stores.AsEnumerable():surfaceSites.Where(s=>s.Store);
        if(owner!=null && Output(from))stores=stores.Concat(depotSites);
        var targets=stores.Where(s=>s!=from && s.Available && Closest(points,s.Pos)==owner &&
                (owner!=null || Near(from.Pos,s.Pos,opt.Radius)))
            .Select(s=>(site:s,rank:Affinity(s,key))).Where(p=>p.rank<3 || p.site.House)
            .OrderBy(p=>p.site.House?1:0).ThenBy(p=>p.rank)
            .ThenBy(p=>D(from.Pos,p.site.Pos)).ThenBy(p=>p.site.ID);
        foreach(var dest in targets){
            int n=MoveStack(from,src,dest.site,limit-moved,points,owner);
            if(n>0){moved+=n;actions.Add("move "+key+" x"+n+" "+from.ID+">"+dest.site.ID);}
            if(moved>=limit || src.stack<=0)break;
        }
        return moved;
    }
    bool Haul(Village v,Site source){
        if(!opt.Haul || !source.Available || !Output(source) || source.Work!=null && source.Work.users.Any(u=>u!=null && u.activeInHierarchy))return false;
        foreach(var x in source.Inv.slots)if(Product(x) && Store(v,source,x,30)>0)return true;
        return false;
    }
    void Supply(Village v){
        if(!opt.Supply)return;
        foreach(var s in v.Sites){
            if(!s.Available || Blocked(s))continue;
            bool water=s.Key=="well_01" || s.Key=="well_02";
            if(!water && s.Inv.type!=InventorySlot.Type.FoodStorage)continue;
            var tank=s.Inv.slots[0]; if(tank==null || tank.itemLife<=0)continue;
            int range=s.Key.EndsWith("_02")?opt.Large:opt.Small;
            foreach(var c in v.People.OrderBy(x=>water?x.water:x.food)){
                if(tank.itemLife<=0)break;
                if(!Near(c.transform.position,s.Pos,range))continue;
                float amount=Math.Min(100-(water?c.water:c.food),tank.itemLife);
                if(amount<=0)continue;
                tank.itemLife-=amount;
                if(water)c.water+=amount;else c.food+=amount;
                if(opt.Log)actions.Add((water?"water ":"food ")+c.friendID+"+"+amount.ToString("0.#"));
            }
        }
    }
}
}
