using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using MadIsland.FreeMode;
using UnityEngine;
using Job=NPCMove.WorkType;

namespace Settlement {
internal sealed class Site {
    internal ItemInfo Item,House;
    internal WorkPlace Work;
    internal DefenceInfo Defense;
    internal InventorySlot Inv;
    internal bool Store;
    internal int Used;
    internal readonly HashSet<int> Tended=new HashSet<int>();
    internal string Key=>Item.itemKey;
    internal int ID=>Item.buildID;
    internal Vector3 Pos=>House?House.transform.position:Item.transform.position;
    internal int Slots=>Work?.users?.Count(x=>x==null || !x.activeInHierarchy)??0;
    internal bool Free=>Work==null || Slots>Used;
    internal bool Valid=>Item!=null && Item.buildID>=0 &&
        (House?House.houseID>0 && Item.houseID==House.houseID:Item.houseID==0);
    internal bool Available=>Valid && Inv!=null && Inv.slots!=null && Inv.size>0 && Inv.slots.Length==Inv.size;
}
internal sealed class Village {
    internal readonly Site Hub;
    internal readonly List<Site> Sites=new List<Site>();
    internal readonly List<Site> Stores=new List<Site>();
    internal readonly List<Site> Overflow=new List<Site>();
    internal readonly List<CommonStates> People=new List<CommonStates>();
    internal bool Wood,Stone,Iron,Food;
    internal int WoodStock,StoneStock,IronStock;
    internal Village(Site hub){Hub=hub;}
}
internal sealed partial class Session {
    internal readonly ManagersScript M;
    internal readonly GameManager G;
    readonly Options opt;
    readonly Action<string> log;
    readonly List<Village> villages=new List<Village>();
    readonly Dictionary<int,double> lastJob=new Dictionary<int,double>();
    readonly Dictionary<int,double> simulated=new Dictionary<int,double>();
    readonly HashSet<int> occupied=new HashSet<int>();
    readonly Dictionary<int,bool> map=new Dictionary<int,bool>();
    readonly Dictionary<string,ItemData> data=new Dictionary<string,ItemData>();
    delegate bool StageCheck(Component target,out int stage);
    readonly StageCheck stage;
    static readonly AccessTools.FieldRef<SaveManager,bool> Loading=AccessTools.FieldRefAccess<SaveManager,bool>("nativeLoading");
    static readonly AccessTools.FieldRef<SaveManager,bool> Failed=AccessTools.FieldRefAccess<SaveManager,bool>("nativeLoadAborted");
    internal int Rounds;
    internal string LastReport="";
    double due=-1,previous=-1;
    int knownCount=-1;
    float refresh;
    readonly List<string> actions=new List<string>();
    double Now=>G.dayCount*(double)G.dayTime+G.tmpDayTime;
    bool Open=>M.inventory.subInventory!=null && M.inventory.subInventory.activeSelf;
    bool Blocked(Site s)=>Open && M.inventory.tmpSubInventory==s.Inv;
    internal Session(ManagersScript m,Options o,Action<string> write){
        M=m;G=m.gameMN;opt=o;log=write;
        stage=(StageCheck)Delegate.CreateDelegate(typeof(StageCheck),m.npcMN,AccessTools.Method(typeof(NPCManager),"TryGetCleaningStage"));
    }
    internal bool Ready()=>M!=null && G!=null && M.save!=null && G.player!=null && M.inventory!=null &&
        M.buildMN!=null && M.npcMN!=null && M.itemMN!=null && G.gameObject.scene.isLoaded &&
        SaveManager.GameModeStatic.gameMode==SaveManager.GameMode.Adventure && FreeCoopSession.Active==null &&
        !SaveManager.SaveStatic.loaded && !SaveManager.nowSaving && !Loading(M.save) && !Failed(M.save) &&
        M.buildMN.build!=null && M.npcMN.friendList!=null;
    internal void Advance(){
        var now=Now;
        if(due<0 || now<previous){
            lastJob.Clear();simulated.Clear();waiting.Clear(); Rebuild(); due=now+opt.Period;
        }
        previous=now;
        if(now<due || Time.timeScale<=0 || GameManager.nowEvent || GameManager.eventBattle ||
           M.npcMN.enemyComming==NPCManager.EnemyComming.Assault || M.buildMN.nowBuild || Open)return;
        due=now+opt.Period;
        Tick();
    }
    static float D(Vector3 a,Vector3 b)=>(a-b).sqrMagnitude;
    static bool Near(Vector3 a,Vector3 b,float radius)=>D(a,b)<=radius*radius;
    bool Surface(ItemInfo info,WorkPlace wp){
        if(wp!=null && wp.stageID>=0)return wp.stageID==0;
        int id=info.GetInstanceID();
        if(!map.TryGetValue(id,out bool outdoor)){
            outdoor=stage(info,out int n) && n==0;
            map[id]=outdoor;
        }
        return outdoor;
    }
    internal void Rebuild(){
        var all=surfaceSites;all.Clear();
        var seen=new HashSet<int>();
        foreach(var i in M.buildMN.build){
            if(i==null || i.houseID!=0 || i.buildID<0 || i.gameObject.scene!=G.gameObject.scene ||
              string.IsNullOrEmpty(i.itemKey) || opt.Excluded.Contains(i.buildID)||!seen.Add(i.buildID))continue;
            var inv=i.GetComponent<InventorySlot>();
            var def=i.GetComponent<DefenceInfo>();
            if(inv==null && def==null)continue;
            var wp=i.GetComponent<WorkPlace>();
            if(!Surface(i,wp))continue;
            var s=new Site{Item=i,Inv=inv,Defense=def,Work=wp,Store=inv!=null &&
                (inv.type==InventorySlot.Type.Material || (inv.type==InventorySlot.Type.None && i.itemKey.StartsWith("chest_",StringComparison.Ordinal)))};
            all.Add(s);
        }
        var old=villages.ToArray(); villages.Clear();
        // A cluster has a fixed centre. A line of chests cannot bridge two settlements.
        foreach(var h in all.Where(x=>Priority(x)<4).OrderBy(Priority).ThenBy(x=>x.ID)){
            if(villages.Any(v=>Near(h.Pos,v.Hub.Pos,opt.Radius)))continue;
            var previous=old.FirstOrDefault(v=>v.Hub.Valid && v.Hub.Item==h.Item);
            var next=new Village(h);
            if(previous!=null){next.Wood=previous.Wood;next.Stone=previous.Stone;next.Iron=previous.Iron;next.Food=previous.Food;}
            villages.Add(next);
        }
        foreach(var s in all){
            var v=Region(s.Pos,opt.Radius);
            if(v==null)continue;
            v.Sites.Add(s); if(s.Store)v.Stores.Add(s);
        }
        depotSites.Clear();depotSites.AddRange(DepotChests());
        foreach(var box in depotSites)Region(box.Pos,opt.Radius)?.Overflow.Add(box);
        foreach(var v in villages) CountStock(v);
        knownCount=M.buildMN.build.Count; refresh=Time.unscaledTime+8f;
        if(opt.Log && Rounds==0 && previous<0)foreach(var v in villages)log("Hub "+v.Hub.ID+" buildings "+string.Join(" ",v.Sites.Select(x=>x.ID+"="+x.Key)));
    }
    static int Priority(Site s){
        if(s.Key=="foodstorage_01" || s.Key=="foodstorage_02")return 0;
        if(s.Key=="well_01" || s.Key=="well_02")return 1;
        if(s.Key=="factory_harvest_01")return 2;
        if(s.Work!=null && Managed(s.Work.workType) || s.Inv!=null && s.Inv.type==InventorySlot.Type.Bench)return 3;
        return 4;
    }
    Village Region(Vector3 p,float radius){
        float best=radius*radius;
        Village match=null;
        foreach(var v in villages){
            if(!v.Hub.Valid)continue;
            float d=D(p,v.Hub.Pos);
            if(d<=best){match=v;best=d;}
        }
        return match;
    }
    static bool Managed(Job j)=>j==Job.Wood || j==Job.Stone || j==Job.Food || j==Job.Dig || j==Job.Harvest || j==Job.Planter || j==Job.Breed || j==Job.Fishing;
    bool Eligible(CommonStates c){
        if(c==null || c.nMove==null || c.dead!=0 || c.life<=0 || c.houseID!=0 || c.nMove.isStage ||
           c.nMove.npcType!=NPCMove.NPCType.Friend || c.friendID<0 || c.gameObject.scene!=G.gameObject.scene ||
           (c.employ!=CommonStates.Employ.Friend && c.employ!=CommonStates.Employ.Favorite) ||
           G.IsCurrentPlayer(c) || G.IsPreparingControlledCharacter(c))return false;
        return true;
    }
    Vector3 Home(CommonStates c)=>c.nMove.territory==Vector3.zero?c.transform.position:c.nMove.territory;
    bool InReach(CommonStates c,Site s)=>s.Valid && Near(Home(c),s.Pos,opt.Radius) &&
        (!c.gameObject.activeInHierarchy || Near(c.transform.position,s.Pos,opt.Radius));
    bool CanWork(CommonStates c){
        if(!Eligible(c) || c.water<=0 || c.sex!=CommonStates.SexState.None ||
           occupied.Contains(c.friendID) || c.nMove.tmpEnemy!=null || c.nMove.patrolState!=NPCMove.PatrolState.None ||
           c.maxFaint>0 && c.faint<=0 || Cooling(c))return false;
        var a=c.nMove.actType;
        if(c.gameObject.activeInHierarchy && a!=NPCMove.ActType.Idle && a!=NPCMove.ActType.Travel && a!=NPCMove.ActType.Interval)return false;
        return Managed(c.nMove.workType) || c.nMove.workType==Job.Repair ||
            (opt.Idle && c.nMove.workType==Job.None && c.employ==CommonStates.Employ.Friend);
    }
    bool Cooling(CommonStates c)=>lastJob.TryGetValue(c.friendID,out double t) && Now-t<opt.Period-0.01;
    internal void RecordNative(CommonStates c){if(c!=null && c.friendID>=0)lastJob[c.friendID]=Now;}
    bool Room(Site s)=>s.Available && !Blocked(s) && s.Inv.slots.Any(x=>Empty(x));
    bool Want(Village v,Job j){
        if(!opt.Auto)return true;
        return j switch{
            Job.Wood=>v.WoodStock<opt.WoodMax,
            Job.Stone=>v.StoneStock<opt.StoneMax || v.IronStock<opt.IronMax,
            _=>true
        };
    }
    internal float SearchRange(CommonStates worker){
        if(!Eligible(worker) || opt.Excluded.Count>0)return 10;
        var region=Region(Home(worker),opt.Radius);
        if(region==null)return 10;
        var pos=worker.transform.position;
        float radius=opt.Radius;
        foreach(var other in villages)if(other!=region && other.Hub.Valid)
            radius=Math.Min(radius,(Vector3.Distance(pos,other.Hub.Pos)-Vector3.Distance(pos,region.Hub.Pos))/2f);
        return Math.Max(10,radius);
    }
    internal bool SelectWork(CommonStates c,Job type,string name,out WorkPlace place){
        place=null;
        if(!Managed(type) || !Eligible(c) || due<0)return false;
        if(knownCount!=M.buildMN.build.Count || Time.unscaledTime>=refresh)Rebuild();
        var v=Region(Home(c),opt.Radius); if(v==null)return false;
        bool primary=type==c.nMove.workType && string.IsNullOrEmpty(name);
        // The native off-screen WorkCheck must not produce again on a managed shift.
        if(primary && !c.gameObject.activeInHierarchy && Handles(type))return true;
        if((primary || type==Job.Harvest && c.nMove.workType==Job.Harvest) && ((simulated.TryGetValue(c.friendID,out double last) && Now-last<20) || !Want(v,type)))return true;
        float best=float.PositiveInfinity;
        foreach(var s in v.Sites){
            var wp=s.Work;
            if(!s.Available || wp==null || wp.workType!=type || wp.users==null || !(c.gameObject.activeInHierarchy ? wp.users.Any(x=>x==null) : s.Slots>0) ||
               Blocked(s) || !InReach(c,s) || (!string.IsNullOrEmpty(name) && name!=s.Key) ||
               c.gameObject.activeInHierarchy && !wp.gameObject.activeInHierarchy)continue;
            if(type==Job.Harvest && s.Key!="factory_harvest_01")continue;
            if(type==Job.Breed && s.Key=="factory_breed_01" && !BreedSpace(s))continue;
            if(type==Job.Food && s.Inv.slots[0].itemLife>=Capacity(s))continue;
            if(type==Job.Planter && !s.Inv.slots.Any(x=>x!=null && !string.IsNullOrEmpty(x.itemKey)))continue;
            if((type==Job.Stone || type==Job.Wood || type==Job.Dig || type==Job.Harvest || type==Job.Fishing) && !Room(s))continue;
            if(!M.npcMN.WorkPlaceAvailable(type,wp,s.Item))continue;
            float d=D(c.transform.position,s.Pos);
            if(d<best){place=wp;best=d;}
        }
        return true;
    }
    bool Handles(Job j)=>j==Job.Wood || j==Job.Stone || j==Job.Food || j==Job.Dig || j==Job.Fishing ||
        (j==Job.Harvest || j==Job.Breed) && opt.Livestock || j==Job.Planter && opt.Fields;
    internal bool SelectHarvest(CommonStates c,out WorkPlace place){
        place=null;
        if(!Eligible(c) || !opt.Livestock || due<0)return false;
        var v=Region(Home(c),opt.Radius); if(v==null)return false;
        float best=float.PositiveInfinity;
        foreach(var s in v.Sites){
            if(!s.Available || s.Work==null || s.Work.workType!=Job.Harvest || s.Key=="factory_harvest_01" ||
               !s.Work.gameObject.activeInHierarchy || !InReach(c,s) || Blocked(s) ||
               s.Work.users==null || s.Work.users.Length==0 || s.Work.users[0]!=null || M.npcMN.HarvestableCheck(s.Inv)<0)continue;
            float d=D(c.transform.position,s.Pos);
            if(d<best){best=d;place=s.Work;}
        }
        return true;
    }
}
}
