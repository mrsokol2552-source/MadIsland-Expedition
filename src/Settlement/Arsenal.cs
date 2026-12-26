using System;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using Job=NPCMove.WorkType;

namespace Settlement {
internal sealed partial class Session {
    internal int TargetIngots=>opt.Ingots;
    internal sealed class Order {
        internal int Level=1;
        internal bool Stock;
        internal string Report="";
    }
    sealed class Weapon {
        internal string Key,Station;
        internal int Level,Panel;
        internal Weapon(int level,int panel,string key){
            Key=key;Level=level;Panel=panel;
            Station=panel==2?"bench_wood":panel==3?"bench_iron":panel==9?"bench_wing":panel==26?"bench_chaos":"";
        }
    }
    // Pick a recipe the NPC can actually equip. Do not force unsupported skeletons or player-only blocks.
    static readonly Weapon[] kit={
        new Weapon(4,26,"wp_sword_chaos"),new Weapon(4,26,"wp_spear_chaos_01"),new Weapon(4,26,"wp_club_04"),
        new Weapon(3,3,"wp_sword_dia_02"),new Weapon(3,3,"wp_sword_dia"),new Weapon(3,3,"wp_club_03"),
        new Weapon(2,3,"wp_sword_iron"),new Weapon(2,3,"wp_club_02"),
        new Weapon(1,2,"wp_sword_stone"),new Weapon(1,2,"wp_spear_01"),new Weapon(1,2,"wp_sword_wood"),
        new Weapon(1,2,"wp_bat_01"),new Weapon(1,0,"wp_club_01")
    };
    readonly Dictionary<int,Order> orders=new Dictionary<int,Order>();
    readonly Dictionary<CommonStates,string> issued=new Dictionary<CommonStates,string>();
    internal Order Policy(Flag f){
        if(!orders.TryGetValue(f.Number,out var o))orders.Add(f.Number,o=new Order{Level=opt.Armament});
        return o;
    }
    internal void Manual(CommonStates c,ItemSlot slot){
        if(c && slot && !string.IsNullOrEmpty(slot.itemKey) && issued.ContainsKey(c)){
            var d=Item(slot.itemKey);
            if(d && M.randChar.ItemTypeToEquipID(d.itemType)==1)issued.Remove(c);
        }
    }
    internal static string RankName(int lv)=>new[]{"Выкл.","I  Базовое","II  Железо","III  Алмаз","IV  Хаос"}[lv];
    internal bool CanArm(CommonStates c){
        if(!Eligible(c) || G.IsPlayer(c) || c.employ!=CommonStates.Employ.Friend || opt.Locked.Contains(c.friendID) ||
            (!Managed(c.nMove.workType) && c.nMove.workType!=Job.Repair && c.nMove.workType!=Job.Training && c.nMove.orderType!=NPCMove.OrderType.Guards) ||
            c.equip==null || c.equip.Length<2 || !c.equip[1] || c.equip[1].common || M.randChar.NoEquipNPC(c.npcID))return false;
        return true;
    }
    bool AtRest(CommonStates c,bool partner=false){
        var n=c.nMove;
        return (partner || c.water>0 && c.food>0) && !occupied.Contains(c.friendID) && !bookings.Any(x=>x.Person==c) && !Cooling(c) &&
            n.tmpEnemy==null && n.patrolState==NPCMove.PatrolState.None && n.controlDeliveryRoutine==null &&
            c.sex==CommonStates.SexState.None && (c.maxFaint<=0 || c.faint>0) &&
            (n.actType==NPCMove.ActType.Idle || n.actType==NPCMove.ActType.Travel || n.actType==NPCMove.ActType.Interval || !c.gameObject.activeInHierarchy) &&
            c.anim!=null && c.anim.skeleton!=null;
    }
    sealed class Arsenal {
        internal List<ItemSlot> Boxes=new List<ItemSlot>(),HomeBoxes=new List<ItemSlot>(),Materials=new List<ItemSlot>();
        internal HashSet<string> Stations=new HashSet<string>();
        internal int Count(string k)=>Materials.Where(x=>Plain(x) && x.itemKey==k).Sum(x=>x.stack);
    }
    Arsenal Stockroom(Flag p,List<Flag> flags){
        var a=new Arsenal();
        foreach(var s in surfaceSites.Concat(depotSites)){
            if(!s.Valid || Closest(flags,s.Pos)!=p || !M.buildMN.OwnCheck(s.Item) || s.Item.lifeMax>0 && s.Item.life<=0)continue;
            if(s.Inv && s.Inv.type==InventorySlot.Type.Bench)a.Stations.Add(s.Key);
            if(!Usable(s) || !s.Store && !s.House && !Output(s))continue;
            foreach(var x in s.Inv.slots){
                if(!x || x.common)continue;
                if(s.Store)a.Boxes.Add(x);
                else if(s.House)a.HomeBoxes.Add(x);
                if(Product(x))a.Materials.Add(x);
            }
        }
        return a;
    }
    CraftInfo Recipe(int panel,string key){
        var arr=M.craftMN.craftData;
        if(panel<0 || panel>=arr.Length)return null;
        var r=arr[panel]?.craftInfo?.FirstOrDefault(t=>t && t.name==key);
        return r && r.required?.Length>0 && M.inventory.CraftListCheck(r.GetComponent<ItemData>())?r:null;
    }
    int ReserveFor(string key)=>key=="iron_01"?opt.IronMin:key=="wood_01"?opt.ArmWood:key=="stone_01"?opt.ArmStone:0;
    // Build the entire bill before changing any inventory. Only these intermediates may be synthesized.
    bool Plan(Arsenal a,CraftInfo r,int times,Dictionary<string,int> bill,int depth=0){
        if(!r || times<=0 || depth>3)return false;
        foreach(var m in r.required){
            if(m==null || !m.itemData || m.count!=Mathf.Floor(m.count) || m.count<1 || m.count>1000)return false;
            string key=m.itemData.name;
            int amount=checked((int)m.count*times);
            bill.TryGetValue(key,out int used);
            int take=Math.Min(amount,Math.Max(0,a.Count(key)-ReserveFor(key)-used));
            if(take>0)bill[key]=used+take;
            if(take==amount)continue;
            int panel;
            if(key=="fabric_01" || key=="rope_01")panel=0;
            else if(key=="ironingot_01" && a.Stations.Contains("furnace_01"))panel=4;
            else if(key=="shield_02" && a.Stations.Contains("bench_iron"))panel=3;
            else if(key=="wp_club_03" && a.Stations.Contains("bench_iron"))panel=3;
            else return false;
            if(!Plan(a,Recipe(panel,key),amount-take,bill,depth+1))return false;
        }
        return true;
    }
    static void Debit(Arsenal a,Dictionary<string,int> bill){
        foreach(var m in bill){
            int left=m.Value;
            foreach(var x in a.Materials){
                if(x.itemKey!=m.Key || !Plain(x))continue;
                int n=Math.Min(x.stack,left);Spend(x,n);left-=n;
                if(left==0)break;
            }
        }
    }
    bool Smelt(Arsenal a){
        const string ingot="ironingot_01";
        if(!a.Stations.Contains("furnace_01") || a.Count(ingot)>=opt.Ingots)return false;
        var d=Item(ingot);
        if(!d)return false;
        var target=a.Boxes.FirstOrDefault(x=>Plain(x) && x.itemKey==ingot && x.stack<d.maxStack)??a.Boxes.FirstOrDefault(Empty);
        if(!target)return false;
        var bill=new Dictionary<string,int>();
        if(!Plan(a,Recipe(4,ingot),1,bill))return false;
        if(Empty(target))M.itemMN.ItemToSlot(d,target,1);else target.stack++;
        Debit(a,bill);
        actions.Add("smelt "+ingot);
        return true;
    }
    static void CopyGear(ItemSlot src,ItemSlot dest){
        dest.itemKey=src.itemKey;dest.itemImage=src.itemImage;dest.itemColor=src.itemColor;
        dest.hsb=src.hsb==null?null:(float[])src.hsb.Clone();
        dest.toolType=src.toolType;dest.attack=src.attack;dest.itemLife=src.itemLife;dest.stack=src.stack;
    }
    bool Issue(CommonStates c,Weapon w,ItemSlot ready,ItemSlot back,Arsenal a,Dictionary<string,int> bill){
        var inv=M.inventory;
        var hand=c.equip[1];
        var d=Item(w.Key);
        if(!d || M.randChar.ItemTypeToEquipID(d.itemType)!=1 || !Empty(inv.equipSlot))return false;
        bool swap=!Empty(hand);
        var temp=inv.CreateItemSlot();
        var before=inv.CreateItemSlot();
        try{
            if(swap)CopyGear(hand,before);
            if(ready)CopyGear(ready,temp);else M.itemMN.ItemToSlot(d,temp,1);
            bool done=false;
            try{
                M.randChar.EquipItem(c,temp);
                done=hand.itemKey==w.Key && hand.stack==1 && (!swap || temp.itemKey==before.itemKey);
            }finally{
                if(!done){
                    if(swap)CopyGear(before,hand);else inv.SlotClear(hand);
                    inv.SlotClear(inv.equipSlot);
                    if(swap)M.randChar.Equip(c,hand);
                    M.randChar.EquipEffectCheck(c,1);
                }
            }
            if(!done)return false;
            if(ready)Spend(ready,1);else Debit(a,bill);
            if(swap)CopyGear(before,back);
            if(!G.IsPlayer(c))issued[c]=w.Key;
            actions.Add((ready?"issue ":"craft ")+w.Key+" #"+c.friendID);
            return true;
        }finally{inv.DestroyCreatedItemSlot(before);inv.DestroyCreatedItemSlot(temp);}
    }
    static ItemSlot StockItem(Arsenal a,ItemData d)=>a.Boxes.FirstOrDefault(x=>x.itemKey==d.name && x.stack==1 && x.itemLife==d.itemLife && x.attack==d.attack &&
                    x.toolType==d.toolType && x.itemColor==Color.white && (x.hsb==null || x.hsb.SequenceEqual(new float[]{0,1,1})));
    bool EquipOne(CommonStates c,Order o,Arsenal a){
        var hand=c.equip[1];
        int old=0;
        if(!Empty(hand)){
            if(!issued.TryGetValue(c,out var known) || known!=hand.itemKey || hand.stack!=1)return false;
            old=kit.FirstOrDefault(x=>x.Key==known)?.Level??4;
        }
        if(old>=o.Level)return false;
        for(int rank=o.Level;rank>old;rank--){
            foreach(bool existing in new[]{true,false})foreach(var w in kit){
                if(w.Level!=rank)continue;
                var d=Item(w.Key);
                if(!d || d.attack<=hand.attack)continue;
                var stock=existing?StockItem(a,d):null;
                if(existing && !stock || !existing && w.Station!="" && !a.Stations.Contains(w.Station))continue;
                var back=old>0?(stock??a.Boxes.FirstOrDefault(Empty)):null;
                if(old>0 && !back)continue;
                var bill=new Dictionary<string,int>();
                if(!stock && !Plan(a,Recipe(w.Panel,w.Key),1,bill))continue;
                if(M.randChar.EquipableNPCCache(w.Key)?.Contains(c.npcID)!=true)continue;
                if(!Issue(c,w,stock,back,a,bill))continue;
                o.Report=(existing?"Выдано":"Создано")+" · "+d.GetItemName();
                return true;
            }
        }
        return false;
    }
    // The other protagonist lives in playerCommons, not friendList. Their food and water
    // may both read zero while the player is away. Location and control still matter.
    CommonStates WaitingPartner(List<Flag> flags,out Flag camp){
        camp=null;
        if(!opt.PartnerWeapons || G.playerCommons==null || !G.CurrentPlayer ||
           G.player!=G.CurrentPlayer.gameObject || G.menuNPC || GameManager.nowEvent || GameManager.eventBattle ||
           !Empty(M.inventory.equipSlot) || !Empty(M.inventory.hoverSlot) || !Empty(M.inventory.stockSlot))return null;
        foreach(var c in G.playerCommons){
            if(!c || c==G.CurrentPlayer || c.gameObject==G.player || (c.npcID!=0 && c.npcID!=1) ||
               !Eligible(c) || opt.Locked.Contains(c.friendID) || M.npcMN.follower?.Contains(c)==true ||
               !c.nMove.enabled || !AtRest(c,true) || c.equip==null || c.equip.Length<=1)continue;
            var hand=c.equip[1];
            if(!hand || hand.common)continue;
            // Native breakage clears the hand. Preserve a depleted entry left by another mod
            // in the chest on exchange. Never displace a working item chosen by the player.
            if(!Empty(hand) && !(hand.stack==1 && hand.itemLife<=0 && kit.Any(w=>w.Key==hand.itemKey)))continue;
            var here=Closest(flags,c.transform.position);
            if(here==null || Closest(flags,Home(c))!=here)continue;
            camp=here;
            return c;
        }
        return null;
    }

    // Consume an existing weapon of ANY allowed rank before considering a recipe.
    // The kit is ordered by decreasing tier, with preferred weapons first within each tier.
    bool RearmPartner(CommonStates c,Order o,Arsenal a,CommonStates smith,bool allowCraft){
        bool swap=!Empty(c.equip[1]);
        var boxes=a.Boxes.Concat(a.HomeBoxes);
        foreach(bool existing in new[]{true,false}){
            if(!existing && !allowCraft)break;
            foreach(var w in kit){
                if(w.Level>o.Level)continue;
                var d=Item(w.Key);
                if(!d || d.attack<=0 || M.randChar.EquipableNPCCache(w.Key)?.Contains(c.npcID)!=true)continue;
                ItemSlot stock=null;
                Dictionary<string,int> bill=null;
                if(existing){
                    stock=boxes.Where(x=>x.itemKey==w.Key && x.stack==1 && x.itemLife>0 &&
                        x.itemLife<=d.itemLife && x.attack==d.attack && x.toolType==d.toolType)
                        .OrderByDescending(x=>x.itemLife).FirstOrDefault();
                    if(!stock)continue;
                }else{
                    if(w.Station!="" && !a.Stations.Contains(w.Station))continue;
                    bill=new Dictionary<string,int>();
                    if(!Plan(a,Recipe(w.Panel,w.Key),1,bill))continue;
                }
                var back=swap?(stock??boxes.FirstOrDefault(Empty)):null;
                if(swap && !back)continue;
                if(!Issue(c,w,stock,back,a,bill))return false;
                if(!existing && smith){
                    RecordNative(smith);simulated[smith.friendID]=Now;
                }
                o.Report="Напарник · "+(existing?"со склада":"изготовлено")+" · "+d.GetItemName();
                return true;
            }
        }
        o.Report=allowCraft?"Напарник · нет оружия или материалов":"Напарник · ждёт мастера";
        return false;
    }

    bool forgeFailed;
    internal void Armories(){
        if(forgeFailed || Open || G.creative || M.inventory.equipPanel.activeSelf || M.inventory.hoverSlot.gameObject.activeSelf ||
            M.inventory.craftPanel.activeInHierarchy || M.uiMN.mapCanvas.activeInHierarchy ||
            M.npcMN.enemyComming==NPCManager.EnemyComming.Assault || !M.craftMN || !M.randChar)return;
        try{
            var flags=Points();
            var partner=WaitingPartner(flags,out var camp);
            var roster=M.npcMN.friendList.Where(CanArm).GroupBy(c=>c.friendID).Where(g=>g.Count()==1).Select(g=>g.First()).ToList();
            foreach(var f in flags){
                var o=Policy(f);
                if(o.Level==0 && !o.Stock)continue;
                var residents=roster.Where(c=>Closest(flags,Home(c))==f).ToList();
                var team=residents.Where(c=>AtRest(c) &&
                    (!c.gameObject.activeInHierarchy || Closest(flags,c.transform.position)==f))
                    .OrderBy(c=>Empty(c.equip[1])?0:1).ThenBy(c=>c.friendID).ToList();
                bool waiting=partner && f==camp && o.Level>0;
                if(team.Count==0 && !waiting)continue;
                var a=Stockroom(f,flags);
                if(waiting && RearmPartner(partner,o,a,team.FirstOrDefault(),team.Count>0 || residents.Count==0))continue;
                if(team.Count==0)continue;
                if(a.Boxes.Count==0 && a.Materials.Count==0){o.Report="Нет доступных материалов";continue;}
                bool done=false;
                if(o.Level>0)foreach(var c in team)if(Learned(c)?Outfit(c,o,a,false):EquipOne(c,o,a)){
                    RecordNative(c);simulated[c.friendID]=Now;done=true;break;
                }
                if(!done && o.Level>0)foreach(var c in team)if(Learned(c) && Outfit(c,o,a,true)){
                    RecordNative(c);simulated[c.friendID]=Now;done=true;break;
                }
                if(!done && o.Stock && Smelt(a)){
                    RecordNative(team[0]);simulated[team[0].friendID]=Now;
                    o.Report="Выплавлен железный слиток";
                }
            }
        }catch(Exception ex){forgeFailed=true;log("Armory stopped. "+ex);}
    }
}
}
