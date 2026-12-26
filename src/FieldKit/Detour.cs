using System;
using HarmonyLib;
using UnityEngine;
namespace FieldKit {
// A local visibility graph in the plane of the player's feet. Only the direction
// of an existing mouse movement changes. Physics, speed and arrival stay native.
internal sealed class Detour {
    static readonly int solids=LayerMask.GetMask("BG","PhysicBG","Border","Wall","Platform","Default");
    static readonly int ground=LayerMask.GetMask("Ground");
    static readonly AccessTools.FieldRef<PlayerMove,RaycastHit> cursor=AccessTools.FieldRefAccess<PlayerMove,RaycastHit>("hit");
    readonly RaycastHit[] hits=new RaycastHit[24];
    readonly Vector3[] via=new Vector3[8];
    readonly bool[] from=new bool[8],to=new bool[8];
    Vector3 corner,goal,origin;
    GameObject owner;
    float recheck,radius,height;
    bool blocked,bypass;
    internal string Status=>Time.unscaledTime<recheck+.20f?(blocked?"Проход закрыт":bypass?"Обход":""):"";
    internal enum Choice { Straight, Turn, Wait }
    static Vector3 Flat(Vector3 d){d.y=0;return d;}
    internal void Reset(){owner=null;blocked=bypass=false;recheck=0;}
    bool Clear(Vector3 a,Vector3 b,GameObject target,out Collider first,bool direct=false){
        first=null;
        var d=Flat(b-a);
        float dist=d.magnitude;
        if(dist<.04f)return true;
        float scan=direct?Mathf.Min(3.6f,dist):dist;
        int n=Physics.CapsuleCastNonAlloc(a+Vector3.up*(radius+.045f),a+Vector3.up*height,radius,d/dist,hits,scan,solids,QueryTriggerInteraction.Ignore);
        if(n>=hits.Length)return false;
        float near=float.MaxValue;
        for(int i=0;i<n;i++){
            var h=hits[i];var c=h.collider;
            if(!c || (target && (c.gameObject==target || c.transform.IsChildOf(target.transform) || target.transform.IsChildOf(c.transform))))continue;
            if(c.bounds.max.y<=a.y+.065f || h.normal.y>.72f)continue;
            if(h.distance<=.001f && Vector3.Dot(Flat(c.bounds.center-a),d)<=0)continue;
            if(h.distance<near){near=h.distance;first=c;}
        }
        return first==null;
    }
    internal static bool Footing(Vector3 a,Vector3 b){
        var delta=Flat(b-a);
        int steps=Mathf.Clamp(Mathf.CeilToInt(delta.magnitude/.65f),1,22);
        float y=a.y;
        for(int j=1;j<=steps;j++){
            var p=a+delta*(j/(float)steps);p.y=y+.72f;
            if(!Physics.Raycast(p,Vector3.down,out var land,1.4f,ground,QueryTriggerInteraction.Ignore) ||
               land.normal.y<.73f || Mathf.Abs(land.point.y-y)>.45f)return false;
            y=land.point.y;
        }
        return true;
    }
    internal Choice Plan(Vector3 here,Vector3 end,GameObject target,float playerRadius,float bodyHeight,out Vector3 next){
        next=end;
        radius=Mathf.Clamp(playerRadius+.035f,.13f,.45f);
        height=Mathf.Clamp(bodyHeight-radius-.06f,radius+.05f,1.5f);
        if(Clear(here,end,target,out var wall,true))return Choice.Straight;
        if(wall==null)return Choice.Wait;
        var box=wall.bounds;var center=box.center;var e=box.extents;
        center.y=here.y;
        var fwd=Flat(end-here).normalized;
        var localEnd=here+fwd*Mathf.Min(Flat(end-here).magnitude,Mathf.Max(5.5f,Flat(center-here).magnitude+e.magnitude+1));
        float pad=radius+.20f;
        int used=0;
        for(int i=0;i<8;i++){
            int x=i<4?(i%2==0?-1:1):i==4?-1:i==5?1:0;
            int z=i<4?(i<2?-1:1):i==6?-1:i==7?1:0;
            var p=center+new Vector3(x*(e.x+pad),0,z*(e.z+pad));
            float d=Flat(p-here).magnitude;
            if(d<.12f || d>9f || Physics.CheckCapsule(p+Vector3.up*(radius+.055f),p+Vector3.up*height,radius,solids,QueryTriggerInteraction.Ignore))continue;
            from[used]=Clear(here,p,null,out _) && Footing(here,p);
            to[used]=Clear(p,localEnd,target,out _) && Footing(p,localEnd);
            via[used++]=p;
        }
        float best=float.PositiveInfinity;
        for(int i=0;i<used;i++)if(from[i]){
            for(int j=0;j<used;j++)if(to[j]){
                float len=Flat(here-via[i]).magnitude+Flat(via[i]-via[j]).magnitude+Flat(via[j]-localEnd).magnitude;
                if(len>=best || len>Flat(localEnd-here).magnitude+9)continue;
                if(i!=j && (!Clear(via[i],via[j],null,out _) || !Footing(via[i],via[j])))continue;
                next=via[i];best=len;
            }
        }
        return float.IsPositiveInfinity(best)?Choice.Wait:Choice.Turn;
    }
    internal void Apply(PlayerMove p,ManagersScript m){
        var g=m.gameMN;
        if(!p || p!=g.pMove || !p.controllable || p.wasd || p.xInput!=0 || p.yInput!=0 || p.toolAction ||
           p.inWater!=0 || p.attackMode || g.nowAction || g.OnUI || GameManager.nowEvent || GameManager.eventBattle ||
           m.buildMN.nowBuild || g.tmpStage!=0 || g.tmpHouse!=0 || !p.rb || p.rb.isKinematic || p.NowInput() ||
           p.common==null || p.common.dead!=0 || Time.timeScale<=0 || p.AttackCheck() || p.moveDir.sqrMagnitude<.5f){
            Reset();return;
        }
        var v=p.rb.velocity;var speed=Flat(v).magnitude;
        if(speed<.02f || Mathf.Abs(v.y)>2 || Vector3.Dot(Flat(v).normalized,Flat(p.moveDir).normalized)<.96f){Reset();return;}
        Vector3 here=p.transform.position,end;
        var t=p.target;
        if(t){
            if(t.layer==14 || !p.InteractLayer(t) || p.collTarget?.Contains(t)==true || p.collTrigger?.Contains(t)==true){Reset();return;}
            end=t.transform.position;
        }else{
            if(!Input.GetMouseButton(0) || !Application.isFocused || !cursor(p).collider){Reset();return;}
            var hit=cursor(p);
            if(hit.collider.gameObject.layer!=9 && hit.collider.gameObject.layer!=25){Reset();return;}
            end=hit.point;
        }
        if(Flat(end-here).sqrMagnitude<.24f){Reset();return;}
        float now=Time.unscaledTime;
        if(owner!=t || now>=recheck || Flat(goal-end).sqrMagnitude>.25f || Flat(origin-here).sqrMagnitude>.36f ||
            (bypass && Flat(corner-here).sqrMagnitude<.0225f)){
            var cap=p.GetComponent<CapsuleCollider>();
            if(!cap || cap.direction!=1){Reset();return;}
            var size=cap.bounds.extents;
            var decision=Plan(here,end,t,Mathf.Max(size.x,size.z),2*size.y,out corner);
            origin=here;goal=end;owner=t;
            bypass=decision==Choice.Turn;blocked=decision==Choice.Wait;
            recheck=now+(blocked?.34f:bypass?.13f:.10f);
        }
        if(!bypass && !blocked)return;
        var dir=blocked?Vector3.zero:Flat(corner-here).normalized;
        p.rb.velocity=new Vector3(dir.x*speed,v.y,dir.z*speed);
        p.moveDir=dir;
        if(bypass)p.Rot(here+dir);
        else if(t)p.target=null;
    }
}
[HarmonyPatch(typeof(PlayerMove),"Update")]
internal static class MovePatch {
    static void Postfix(PlayerMove __instance){
        var play=Plugin.Live;
        if(play==null || !play.Config.Route || __instance!=play.M.gameMN.pMove)return;
        try{play.Path.Apply(__instance,play.M);}
        catch(Exception e){play.Config.Route=false;play.Path.Reset();Plugin.Warn("Mouse navigation disabled",e);}
    }
}
}
