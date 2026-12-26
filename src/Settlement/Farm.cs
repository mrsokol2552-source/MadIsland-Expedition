using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Job=NPCMove.WorkType;

namespace Settlement {
internal sealed partial class Session {
    Site Collector(Village v,Site source){
        return v.Sites.Where(x=>x.Available && x.Key=="factory_harvest_01" && !Blocked(x) && Near(x.Pos,source.Pos,opt.Radius))
            .OrderBy(x=>D(x.Pos,source.Pos)).FirstOrDefault(x=>Room(x));
    }
    // Permit only crop pairs supported by this game's PlanterCheck and prefab.
    bool CanPlant(Site field,int index,string seed){
        if(!seed.StartsWith("seed_",StringComparison.Ordinal) || M.buildMN.plants==null)return false;
        var d=Item(seed);
        var crop="food_"+seed.Substring(5);
        var p=field.Item.transform.Find("pos_"+index.ToString("00"));
        return p!=null && d!=null && d.toolType==ItemData.ToolType.Plant &&
            (p.Find(crop)!=null || M.buildMN.plants.Any(x=>x!=null && x.name==crop)) && Item(crop)!=null;
    }
    void Tend(InventorySlot inv,int index,bool work){
        // Native PlanterObjectActive tries Find(key) and otherwise instantiates key(Clone).
        // Normalize only the new plant children this pass created so they can be reused.
        var point=inv.transform.Find("pos_"+index.ToString("00"));
        int before=point.childCount;
        G.PlanterCheck(inv,index,work,work);
        for(int n=before;n<point.childCount;n++){
            var t=point.GetChild(n);
            if(!t.name.EndsWith("(Clone)",StringComparison.Ordinal))continue;
            string key=t.name.Substring(0,t.name.Length-7);
            if(point.Find(key)==null && M.buildMN.plants.Any(p=>p!=null && p.name==key))t.name=key;
        }
    }
    bool Plant(Village v,Site field,int index,string preferred=null){
        var dst=field.Inv.slots[index];
        if(!Empty(dst))return false;
        var stock=new Dictionary<string,int>();
        var candidates=new List<ItemSlot>();
        foreach(var s in v.Stores){
            if(!s.Available || !Near(s.Pos,field.Pos,opt.Radius))continue;
            foreach(var seed in s.Inv.slots){
                if(!Plain(seed) || !seed.itemKey.StartsWith("seed_"))continue;
                stock.TryGetValue(seed.itemKey,out int n);
                stock[seed.itemKey]=n+seed.stack;
                candidates.Add(seed);
            }
        }
        foreach(var seed in candidates.OrderByDescending(x=>x.itemKey==preferred).ThenByDescending(x=>stock[x.itemKey])){
            var k=seed.itemKey;
            if(stock[k]<=opt.Seeds || !CanPlant(field,index,k))continue;
            M.itemMN.ItemToSlot(Item(k),dst,1);
            if(dst.itemKey!=k || dst.stack!=1)return false;
            Spend(seed,1);
            dst.itemLife=0;
            field.Tended.Add(index);
            actions.Add("plant "+k+" @"+field.ID+"/"+index);
            Tend(field.Inv,index,false);
            return true;
        }
        return false;
    }
    // In 0.6.1 most ripe vegetables produce four seeds at age four.
    // Wheat and potatoes have a different vanilla life cycle.
    bool KeepForSeed(Village v,Site field,int index,string crop){
        if(crop=="food_wheat_01" || crop=="food_potato_01")return false;
        var seed="seed_"+crop.Substring(5);
        int count=0;
        bool compatible=false;
        foreach(var s in v.Stores){
            if(!s.Available || !Near(s.Pos,field.Pos,opt.Radius))continue;
            foreach(var x in s.Inv.slots){
                if(!Plain(x) || x.itemKey!=seed)continue;
                count+=x.stack;
                compatible=true;
            }
            if(count>opt.Seeds+4)return false;
        }
        return (compatible || v.Stores.Any(s=>s.Available && Near(s.Pos,field.Pos,opt.Radius) && Affinity(s,seed)<3 && Room(s)))
            && CanPlant(field,index,seed);
    }
    bool Field(Village v,Site field){
        if(!opt.Fields || !field.Available || !field.Key.StartsWith("planter_"))return false;
        var inv=field.Inv;
        var box=Collector(v,field);
        for(int i=0;i<inv.size;i++){
            var slot=inv.slots[i];
            if(field.Tended.Contains(i) || slot==null || slot.common!=null || slot.stack<=0 || slot.toolType!=ItemData.ToolType.Plant)continue;
            string key=slot.itemKey;
            // A missed vanilla crop can turn into a stack of seeds. Leave one planted.
            if(key.StartsWith("seed_") && slot.stack>1 && Store(v,field,slot,slot.stack-1)>0){
                Tend(inv,i,false);return true;
            }
            if(box==null || !key.StartsWith("food_") || slot.stack!=1 || slot.itemLife<2)continue;
            if(KeepForSeed(v,field,i,key)){
                field.Tended.Add(i);
                Tend(inv,i,true);
                actions.Add("ripen "+key+" @"+field.ID+"/"+i);
                return true;
            }
            var crop=Item(key);
            if(crop==null || !M.itemMN.ItemToChestAndCheck(crop,box.Inv,1))continue;
            Spend(slot,1);
            field.Tended.Add(i);
            actions.Add("crop "+key+" @"+field.ID+"/"+i);
            if(!Plant(v,field,i,"seed_"+key.Substring(5)))Tend(inv,i,false);
            return true;
        }
        // Start empty soil before accelerating the next crop. One action per worker.
        for(int i=0;i<inv.size;i++)if(Empty(inv.slots[i]) && Plant(v,field,i))return true;
        if(box==null)return false;
        int choice=-1;
        float best=-1;
        for(int k=0;k<inv.size;k++){
            int i=(k+Rounds)%inv.size;
            var x=inv.slots[i];
            if(x==null || x.common!=null || x.stack!=1 || x.toolType!=ItemData.ToolType.Plant ||
                x.itemLife>=2 || string.IsNullOrEmpty(x.itemKey))continue;
            bool seed=x.itemKey.StartsWith("seed_");
            if(!seed && !x.itemKey.StartsWith("food_"))continue;
            float age=(seed?0:2)+x.itemLife;
            if(age>best && !field.Tended.Contains(i)){best=age;choice=i;}
        }
        if(choice<0)return false;
        field.Tended.Add(choice);
        Tend(inv,choice,true);
        actions.Add("grow @"+field.ID+"/"+choice);
        return true;
    }
    bool Harvest(Village v,Site s){
        if(!opt.Livestock || !s.Available || s.Work==null || s.Work.workType!=Job.Harvest || s.Key=="factory_harvest_01")return false;
        int id=M.npcMN.HarvestableCheck(s.Inv);
        if(id<0 || id>=s.Inv.size)return false;
        var src=s.Inv.slots[id];
        if(src==null || src.common!=null || src.stack<=0)return false;
        string key=src.itemKey;
        // Check the destination before decrementing. No random reward on failure.
        var d=Item(key);
        if(d==null)return false;
        foreach(var box in v.Sites.Where(x=>x.Available && x.Key=="factory_harvest_01" && Near(x.Pos,s.Pos,opt.Radius)).OrderBy(x=>D(x.Pos,s.Pos))){
            int count=Math.Min(src.stack,Math.Min(8,d.maxStack));
            while(count>0 && !M.itemMN.ItemToChestAndCheck(d,box.Inv,count))count--;
            if(count<1)continue;
            Spend(src,count);
            actions.Add("collect "+key+" x"+count+" "+s.ID+">"+box.ID);
            if(s.Key=="trap_fish_01")G.TrapLoad(s.Inv);
            else if(s.Key.StartsWith("farm_herb_") || s.Key=="farm_mushroom_01")G.FarmCheck(s.Inv,s.Item.GetComponent<BreedInfo>(),id,false);
            return true;
        }
        return false;
    }
    bool Repairable(Site s)=>opt.Repair && s.Valid && s.Defense!=null && s.Defense.friendly &&
        s.Defense.defenceType==DefenceInfo.DefenceType.Defence && s.Defense.itemInfo==s.Item &&
        s.Item.lifeMax>0 && s.Item.life>=0 && s.Item.life<s.Item.lifeMax && !Blocked(s);
    bool Repair(Village v,Site target){
        if(!Repairable(target) || M.npcMN.enemyComming==NPCManager.EnemyComming.Assault)return false;
        int cost=Math.Max(1,Mathf.CeilToInt((target.Item.lifeMax-target.Item.life)/25f));
        var stock=v.Sites.Where(x=>x.Available && (x.Store || x.Key=="factory_wood_01") &&
            Near(x.Pos,target.Pos,opt.Radius)).SelectMany(x=>x.Inv.slots)
            .Where(x=>Plain(x) && x.itemKey=="wood_01").ToList();
        if(stock.Sum(x=>x.stack)<cost)return false;
        target.Defense.Repair();
        if(target.Item.life<target.Item.lifeMax)return false;
        actions.Add("repair "+target.ID+" wood="+cost);
        foreach(var x in stock){
            int n=Math.Min(x.stack,cost); Spend(x,n);cost-=n;if(cost<=0)break;
        }
        return true;
    }
    // A single native action can deliver both fertiliser and a pig.
    // Keep a spare cell instead of overfilling the pen or disposing of livestock.
    static bool BreedSpace(Site s)=>s.Available && s.Inv.slots.Count(Empty)>=3;
    bool Produce(Village v,Site s,CommonStates c,Job job){
        if(!s.Available || s.Work==null || s.Work.workType!=job || !s.Free || !Want(v,job))return false;
        if(job==Job.Food){
            if(s.Inv.slots[0].itemLife>=Capacity(s)*opt.FoodMax/100f)return false;
        }else if(job==Job.Breed){
            if(!opt.Livestock)return false;
            if(s.Key=="farm_breed_01"){
                if(!s.Inv.slots.Any(x=>x!=null && !string.IsNullOrEmpty(x.itemKey) && M.npcMN.BreedableNPCCheck((int)x.attack)))return false;
                if(Collector(v,s)==null || !SelectWork(c,Job.Harvest,"factory_harvest_01",out var b) || b==null)return false;
            }else if(s.Key!="factory_breed_01" || !BreedSpace(s))return false;
        }else if(!Room(s))return false;
        // WorkResult is synchronous. No yields, saving or persistent profession changes.
        var old=c.nMove.workType;
        try{
            c.nMove.workType=job;
            M.npcMN.WorkResult(c,s.Work,s.Inv,0);
        }finally{c.nMove.workType=old;}
        actions.Add("produce "+job+" @"+s.ID);
        return true;
    }
}
}
