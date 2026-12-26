using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Job=NPCMove.WorkType;

namespace Settlement {
internal sealed partial class Session {
    enum ActionType { Produce,Field,Collect,Move,Repair }
    sealed class Offer {
        internal Site Target;
        internal ActionType Kind;
        internal Job Role;
        internal int Priority;
        internal int Left;
        internal bool Urgent;
    }
    readonly Dictionary<(int,ActionType),int> waiting=new Dictionary<(int,ActionType),int>();
    List<Offer> Offers(Village v){
        var offers=new List<Offer>();
        void Add(Site s,ActionType action,Job job,int priority,int left=1,bool urgent=false){
            if(left<=0)return;
            var key=(s.ID,action);
            waiting.TryGetValue(key,out int delay);
            waiting[key]=Math.Min(84,delay+12);
            offers.Add(new Offer{Target=s,Kind=action,Role=job,Priority=priority+delay,Left=left,Urgent=urgent});
        }
        foreach(var s in v.Sites){
            if(!s.Valid || Blocked(s))continue;
            if(Repairable(s))Add(s,ActionType.Repair,Job.Repair,s.Item.life<s.Item.lifeMax*0.5f?105:70);
            if(!s.Available || s.Work==null || s.Work.users==null)continue;
            int slots=s.Slots;
            if(opt.Haul && Output(s) && s.Inv.slots.Any(Plain) && slots==s.Work.users.Length)
                Add(s,ActionType.Move,Job.Harvest,Room(s)?62:110);
            if(slots<=0)continue;
            var j=s.Work.workType;
            if(!Handles(j))continue;
            switch(j){
                case Job.Harvest:
                    if(s.Key!="factory_harvest_01" && M.npcMN.HarvestableCheck(s.Inv)>=0)
                        Add(s,ActionType.Collect,j,83);
                    break;
                case Job.Planter:
                    Add(s,ActionType.Field,j,s.Inv.slots.Any(x=>x!=null && x.stack>0 && x.itemLife>=2)?94:67,slots);
                    break;
                case Job.Breed:
                    if(s.Key=="farm_breed_01" || s.Key=="factory_breed_01")Add(s,ActionType.Produce,j,52,slots);
                    break;
                case Job.Food:
                    if(s.Inv.slots[0].itemLife<Capacity(s)*opt.FoodMax/100f)
                        Add(s,ActionType.Produce,j,v.Food?150:36,slots,v.Food);
                    break;
                case Job.Stone:case Job.Wood:
                    bool low=j==Job.Wood?v.Wood:v.Stone||v.Iron;
                    if(Want(v,j) && Room(s))Add(s,ActionType.Produce,j,low?81:34,slots,low);
                    break;
                case Job.Dig: case Job.Fishing:
                    Add(s,ActionType.Produce,j,24,slots);
                    break;
            }
        }
        return offers;
    }
    bool Execute(Village v,CommonStates c,Offer o){
        switch(o.Kind){
            case ActionType.Repair:return Repair(v,o.Target);
            case ActionType.Field:return Field(v,o.Target);
            case ActionType.Move:return Haul(v,o.Target);
            case ActionType.Collect:return Harvest(v,o.Target);
            default:return Produce(v,o.Target,c,o.Role);
        }
    }
    int Rank(Offer o,CommonStates c){
        int score=o.Priority;
        if(c.nMove.workType==o.Role)score+=28;
        if(o.Urgent && o.Role==Job.Food)score+=20;
        return score;
    }
    void RunVillage(Village v){
        Supply(v);
        CountStock(v);
        var workers=v.People.Where(CanWork).OrderBy(c=>c.friendID).ToList();
        if(workers.Count==0)return;
        var offers=Offers(v);
        if(offers.Count==0)return;
        // Reserve some labour for domestic tasks even if every profession is extraction.
        int helpers=opt.Auto?Math.Max(1,(workers.Count+2)/3):0;
        int rotate=Rounds%workers.Count;
        for(int i=0;i<workers.Count;i++){
            var c=workers[(rotate+i)%workers.Count];
            Job original=c.nMove.workType;
            bool locked=!opt.Auto || opt.Locked.Contains(c.friendID);
            bool helper=!locked && helpers>0;
            var choices=offers.Where(o=>o.Left>0 && (o.Role==original || !locked) && InReach(c,o.Target))
                .OrderByDescending(o=>Rank(o,c)+(helper && o.Kind!=ActionType.Produce?44:0))
                .ThenBy(o=>D(Home(c),o.Target.Pos)).ThenBy(o=>o.Target.ID);
            foreach(var o in choices){
                if(o.Kind!=ActionType.Move && o.Kind!=ActionType.Repair && !o.Target.Free)continue;
                if(!Execute(v,c,o))continue;
                if(o.Kind!=ActionType.Produce){c.water=Mathf.Max(0,c.water-1);helpers--;}
                if(o.Kind==ActionType.Produce || o.Kind==ActionType.Field || o.Kind==ActionType.Collect)o.Target.Used++;
                waiting[(o.Target.ID,o.Kind)]=0;
                o.Priority=Math.Max(0,o.Priority-10);
                o.Left--;
                RecordNative(c);
                simulated[c.friendID]=Now;
                if(opt.Log)actions.Add("worker #"+c.friendID+" "+original+">"+o.Role+(c.gameObject.activeInHierarchy?" near":" remote"));
                CountStock(v);
                break;
            }
        }
    }
    internal void Tick(){
        if(!Ready() || Open || M.buildMN.nowBuild || M.npcMN.enemyComming==NPCManager.EnemyComming.Assault)return;
        actions.Clear();occupied.Clear();
        Rebuild();
        foreach(var v in villages)foreach(var s in v.Sites){
            if(s.Work==null || s.Work.users==null)continue;
            foreach(var u in s.Work.users){
                if(u!=null && u.activeInHierarchy && u.TryGetComponent<CommonStates>(out var worker))occupied.Add(worker.friendID);
            }
        }
        int people=0,remote=0;
        foreach(var c in M.npcMN.friendList){
            if(!Eligible(c))continue;
            var v=Region(Home(c),opt.Supply?Math.Max(opt.Radius,opt.Large):opt.Radius);
            if(v==null)continue;
            v.People.Add(c); people++;
            if(!c.gameObject.activeInHierarchy)remote++;
        }
        Rounds++;
        Armories();
        foreach(var v in villages)RunVillage(v);
        LastReport="Round "+Rounds+" hubs="+villages.Count+" people="+people+" inactive="+remote+" "+string.Join(" | ",actions);
        if(opt.Log)log(LastReport);
    }
}
}
