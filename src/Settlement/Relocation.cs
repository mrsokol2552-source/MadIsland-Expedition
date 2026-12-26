using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Settlement {
internal sealed class Flag {
    internal int Id,Number;
    internal string Name;
    internal Vector3 Pos;
    internal bool Food,Water;
    internal readonly List<CommonStates> People=new List<CommonStates>();
    internal readonly List<CommonStates> Available=new List<CommonStates>();
    internal int Leaving,InReserve,Incoming;
    internal int Remaining=>People.Count-Leaving;
}
internal sealed partial class Session {
    internal const int Start=int.MinValue;
    // Reservation changes no game state. Never detach a person from the save or a scene.
    sealed class Booking {
        internal CommonStates Person;
        internal int Source,FriendId;
    }
    readonly List<Booking> bookings=new List<Booking>();
    internal void CancelBookings()=>bookings.Clear();
    internal int BaseId=>M.uiMN.travelPointBase==null?Start:M.uiMN.travelPointBase.GetInstanceID();
    internal string BlockedReason(){
        if(!Ready() || M.uiMN==null || G.CurrentPlayer==null || G.CurrentPlayer.dead!=0)return "Дождитесь окончания загрузки.";
        if(G.tmpStage!=0 || G.tmpHouse!=0)return "Переселение доступно на поверхности.";
        if(GameManager.nowEvent || GameManager.eventBattle || M.npcMN.enemyComming==NPCManager.EnemyComming.Assault)
            return "Дождитесь конца события или нападения.";
        if(M.buildMN.nowBuild || Open)return "Завершите строительство и закройте инвентарь.";
        return "";
    }
    List<Flag> Points(){
        var points=new List<Flag>();
        void Add(NPCSpawner sp,bool main){
            if(sp==null || sp.stageID>0 || sp.gameObject.scene!=G.gameObject.scene)return;
            var i=sp.GetComponent<ItemInfo>();
            if(i==null || i.houseID!=0 || i.buildID<0 || (i.itemKey!="flag_01" && i.itemKey!="flag_02") ||
               !M.buildMN.build.Contains(i) || !Surface(i,null) || points.Any(p=>p.Id==sp.GetInstanceID()))return;
            string name=main?"Главная база":string.IsNullOrWhiteSpace(sp.flagName)?"Флаг № "+i.buildID:sp.flagName.Trim();
            points.Add(new Flag{Id=sp.GetInstanceID(),Number=main?Start:i.buildID,Pos=sp.transform.position,Name=name});
        }
        var ui=M.uiMN;
        Add(ui.travelPointBase,true);
        if(ui.travelPoint!=null)foreach(var sp in ui.travelPoint)Add(sp,false);
        var pos=G.BasePosition(true);
        if(points.All(x=>!Near(x.Pos,pos,2)))points.Add(new Flag{Id=Start,Number=Start,Name="Стартовая база",Pos=pos});
        return points;
    }
    Flag Closest(List<Flag> points,Vector3 pos){
        float best=opt.Radius*opt.Radius;
        Flag match=null;
        foreach(var p in points){
            float d=D(pos,p.Pos);
            if(d<=best){best=d;match=p;}
        }
        return match;
    }
    internal int? LocalFlag()=>Closest(Points(),G.player.transform.position)?.Id;
    bool FreeToGo(CommonStates c,HashSet<GameObject> busy){
        var n=c.nMove;
        if(c.employ==CommonStates.Employ.Favorite || opt.Locked.Contains(c.friendID) || n.fixedHouseID!=0 ||
           n.house!=null || n.tmpEnemy!=null || n.patrolState!=NPCMove.PatrolState.None || c.sex!=CommonStates.SexState.None ||
           (c.maxFaint>0 && c.faint<=0) || busy.Contains(c.gameObject) || n.controlDeliveryRoutine!=null)return false;
        return n.actType==NPCMove.ActType.Idle || n.actType==NPCMove.ActType.Travel || n.actType==NPCMove.ActType.Interval;
    }
    internal Flag Inspect(int id){
        if(!Ready() || M.uiMN==null)return null;
        var points=Points();
        var dest=points.Find(x=>x.Id==id);
        if(dest==null)return null;
        var busy=new HashSet<GameObject>();
        foreach(var i in M.buildMN.build){
            if(i==null)continue;
            var wp=i.GetComponent<WorkPlace>();
            if(wp!=null && wp.users!=null)foreach(var actor in wp.users)if(actor!=null && actor.activeInHierarchy)busy.Add(actor);
            if(i.houseID!=0 || !Near(dest.Pos,i.transform.position,opt.Radius) || opt.Excluded.Contains(i.buildID))continue;
            if((i.itemKey=="well_01" || i.itemKey=="well_02") && Surface(i,wp))dest.Water=true;
            if((i.itemKey=="foodstorage_01" || i.itemKey=="foodstorage_02") && Surface(i,wp))dest.Food=true;
        }
        foreach(var group in M.npcMN.friendList.Where(x=>x!=null).GroupBy(c=>c.friendID)){
            var c=group.First();
            if(group.Count()!=1 || !Eligible(c))continue;
            var p=Closest(points,Home(c));
            if(p==null)continue;
            p.People.Add(c);
            if(FreeToGo(c,busy))p.Available.Add(c);
        }
        bookings.RemoveAll(b=>b.Person==null || b.Person.friendID!=b.FriendId ||
            !points.Any(p=>p.Id==b.Source && p.People.Contains(b.Person)));
        foreach(var b in bookings){
            if(b.Source==id){dest.Leaving++;dest.Available.Remove(b.Person);}
            else if(points.Any(p=>p.Id==b.Source && p.Available.Contains(b.Person)))dest.Incoming++;
        }
        dest.InReserve=bookings.Count;
        return dest;
    }
    internal string Reserve(int id,int count){
        var reason=BlockedReason();if(reason!="")return reason;
        var p=Inspect(id);
        if(p==null || count<1 || count>p.Available.Count)return "Недостаточно свободных жителей.";
        var ranks=p.People.Where(c=>!bookings.Any(b=>b.Person==c)).GroupBy(c=>c.nMove.workType)
            .ToDictionary(g=>g.Key,g=>g.Count());
        for(int k=0;k<count;k++){
            // Move spare trained workers first, preserve a mix of professions at both ends.
            var c=p.Available.OrderByDescending(x=>ranks[x.nMove.workType])
                .ThenBy(x=>x.nMove.workType==NPCMove.WorkType.None).ThenBy(x=>x.friendID).First();
            p.Available.Remove(c);ranks[c.nMove.workType]--;
            bookings.Add(new Booking{Person=c,Source=id,FriendId=c.friendID});
        }
        return "В резерв добавлено "+count+". До переезда они работают дома.";
    }
    // Native NPCTeleport performs both the map lookup and reparenting into the npc group.
    void Place(CommonStates c,Vector3 pos,Vector3 home,Vector3 pre){
        var n=c.nMove;
        if(n.controlActionRoutine!=null){n.StopCoroutine(n.controlActionRoutine);n.controlActionRoutine=null;}
        n.actType=NPCMove.ActType.Idle;n.nowAction=false;
        n.territory=home;n.preTerritory=pre;
        M.npcMN.NPCTeleport(c,pos);
        var rb=c.GetComponent<Rigidbody>();
        if(rb!=null){
            rb.position=pos;
            if(!rb.isKinematic){rb.velocity=Vector3.zero;rb.angularVelocity=Vector3.zero;}
        }
        if(c.mapID<0 || c.transform.parent!=G.mapGen.bgGrp[c.mapID].transform.Find("npc"))
            throw new InvalidOperationException("Unexpected map group for "+c.friendID);
    }
    List<Vector3> Landing(Flag dest,int count){
        var result=new List<Vector3>();
        var map=G.mapGen;
        if(map==null || map.terrainMN==null || map.terrainMN.terrains==null || map.terrainMN.terrains.Length==0)return result;
        var ground=map.terrainMN.terrains[0];
        if(ground==null || ground.terrainData==null)return result;
        var points=Points();
        var occupied=dest.People.Select(Home).ToList();
        var buildings=M.buildMN.build.Where(i=>i!=null && i.houseID==0 && Near(i.transform.position,dest.Pos,8))
            .Select(i=>i.transform.position).ToList();
        int walls=LayerMask.GetMask("BG","PhysicBG","BGNPC","Water");
        for(int i=0;i<96 && result.Count<count;i++){
            float angle=i*2.399963f,r=1.45f+i*.042f;
            var spot=dest.Pos+new Vector3(Mathf.Cos(angle)*r,0,Mathf.Sin(angle)*r);
            var local=ground.transform.InverseTransformPoint(spot);
            var size=ground.terrainData.size;
            if(local.x<0 || local.x>=size.x || local.z<0 || local.z>=size.z)continue;
            spot.y=ground.transform.position.y+ground.terrainData.GetInterpolatedHeight(local.x/size.x,local.z/size.z);
            if(Mathf.Abs(spot.y-dest.Pos.y)>1.15f || spot.y<-.25f || Closest(points,spot)?.Id!=dest.Id ||
               occupied.Any(x=>Near(spot,x,1.05f)) || buildings.Any(x=>Near(spot,x,1.1f)) ||
               Physics.CheckCapsule(spot+Vector3.up*.44f,spot+Vector3.up*1.37f,.31f,walls,QueryTriggerInteraction.Ignore))continue;
            spot.y+=.04f;
            result.Add(spot);occupied.Add(spot);
        }
        return result;
    }
    internal string Settle(int id,int count){
        var reason=BlockedReason();if(reason!="")return reason;
        var dest=Inspect(id);
        if(dest==null || count<1 || count>dest.Incoming)return "В резерве мало свободных жителей с других баз.";
        // Inspect refreshed membership. Recheck every actual job immediately before committing.
        var busy=new HashSet<GameObject>();
        foreach(var i in M.buildMN.build){
            var wp=i==null?null:i.GetComponent<WorkPlace>();
            if(wp!=null && wp.users!=null)foreach(var actor in wp.users)if(actor!=null && actor.activeInHierarchy)busy.Add(actor);
        }
        var group=bookings.Where(b=>b.Source!=id && FreeToGo(b.Person,busy)).Take(count).ToArray();
        var spots=Landing(dest,count);
        if(group.Length!=count || spots.Count!=count)return "У флага мало свободного места. Уменьшите группу.";
        var old=group.Select(b=>(pos:b.Person.transform.position,home:Home(b.Person),pre:b.Person.nMove.preTerritory)).ToArray();
        int index=0;
        try{
            for(;index<count;index++)Place(group[index].Person,spots[index],spots[index],spots[index]);
        }catch(Exception ex){
            log("Relocation failed. Restoring original positions. "+ex);
            for(int k=index;k>=0;k--){
                try{Place(group[k].Person,old[k].pos,old[k].home,old[k].pre);}
                catch(Exception rollback){log("Failed restoring "+group[k].FriendId+" "+rollback);}
            }
            return "Переезд прерван. Проверьте журнал мода.";
        }
        foreach(var b in group)bookings.Remove(b);
        log("Relocated "+string.Join(",",group.Select(b=>b.FriendId))+" to "+dest.Pos);
        return "Переселено "+count+". Сохраните игру, чтобы закрепить переезд.";
    }
}
}
