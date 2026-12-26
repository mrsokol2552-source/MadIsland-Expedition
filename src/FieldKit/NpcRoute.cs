using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;
namespace FieldKit {
internal sealed class NpcRoute {
    static readonly Approach finder=new Approach();
    readonly NPCMove actor;
    readonly NPCMove.ActType action;
    readonly Vector3[] path=new Vector3[8];
    readonly float stop;
    Vector3 goal,progress;
    int left;
    float inspect,checkProgress;
    bool turning;
    internal NpcRoute(NPCMove actor,NPCMove.ActType action,float stop){
        this.actor=actor;this.action=action;this.stop=stop;
    }
    internal static bool Enabled(NPCMove n){
        if(!n || n.npcType!=NPCMove.NPCType.Friend || !n.isActiveAndEnabled || n.isStage || n.house ||
           n.inWater!=0 || n.patrolState!=NPCMove.PatrolState.None || !n.capColl ||
           !n.capColl.enabled || GameManager.nowEvent || GameManager.eventBattle || Time.timeScale<=0)return false;
        var c=n.common;
        if(!c || c.friendID<0 || c.dead!=0 || c.life<=0 || c.houseID!=0)return false;
        var p=Plugin.Live;
        return p!=null && p.Config.NpcRoute && p.G.tmpStage==0 && p.G.tmpHouse==0 &&
            c.gameObject.scene==p.G.gameObject.scene && !p.G.IsCurrentPlayer(c) &&
            !p.G.IsControlledNpc(c) && !p.G.IsPreparingControlledCharacter(c);
    }
    internal static void Fail(Exception e){
        if(Plugin.Active!=null)Plugin.Active.Config.NpcRoute=false;
        Plugin.Warn("NPC detours disabled",e);
    }
    internal Vector3 Aim(Vector3 here,Vector3 destination){
        // tmpEnemy can retain a nearby animal during sleep or work. Check
        // the actual action so switching to combat stops steering immediately.
        if(!Enabled(actor) || actor.actType!=action){left=0;turning=false;return destination;}
        float now=Time.time;
        var delta=destination-here;delta.y=0;
        if(delta.sqrMagnitude<=stop*stop){left=0;return destination;}
        if((goal-destination).sqrMagnitude>.01f){left=0;inspect=0;}
        if(left>0){
            var offset=path[left-1]-here;offset.y=0;
            if(offset.sqrMagnitude<.011f){left--;inspect=0;}
            else if(now>=checkProgress){
                if((progress-here).sqrMagnitude<.0064f){left=0;inspect=0;}
                progress=here;checkProgress=now+.4f;
            }
        }
        if(now>=inspect){
            if(left>0 && !finder.Usable(here,path[left-1],actor.capColl))left=0;
            if(left==0){
                goal=destination;
                left=finder.Plan(here,destination,stop,actor.capColl,path);
                progress=here;checkProgress=now+.4f;
            }
            inspect=now+(left>0?.24f:.31f);
        }
        var aim=left>0?path[left-1]:destination;
        if(left>0 || turning)actor.Rot(aim,false);
        turning=left>0;
        return aim;
    }
    // Only yaw changes. The game owns reservations, speed, gravity, arrival,
    // interruptions and the final transition to a sleeping pose.
    void Steer(Transform target){
        if(!target || !actor || !actor.rb || actor.rb.isKinematic ||
           (action==NPCMove.ActType.GoPoint && actor.target!=target.gameObject))return;
        var velocity=actor.rb.velocity;
        var horizontal=velocity;horizontal.y=0;
        if(horizontal.sqrMagnitude<.0001f)return;
        var here=actor.transform.position;
        var goalNow=target.position;
        var next=Aim(here,goalNow);
        if(next==goalNow)return;
        var dir=next-here;dir.y=0;
        if(dir.sqrMagnitude<.0001f)return;
        actor.rb.velocity=dir.normalized*horizontal.magnitude+Vector3.up*velocity.y;
    }
    internal IEnumerator Walk(IEnumerator original,Transform destination){
        try{
            while(original.MoveNext()){
                try{Steer(destination);}catch(Exception e){Fail(e);}
                yield return original.Current;
            }
        }finally{(original as IDisposable)?.Dispose();}
    }
}
[HarmonyPatch(typeof(NPCMove),nameof(NPCMove.GoPoint))]
internal static class Visiting {
    static void Postfix(NPCMove __instance,ref IEnumerator __result){
        try{
            var t=__instance.target;
            if(__result==null || !t || !NpcRoute.Enabled(__instance))return;
            var site=t.GetComponentInParent<ItemInfo>();
            if(!site || !Plugin.Active.M.buildMN.build.Contains(site))return;
            __result=new NpcRoute(__instance,NPCMove.ActType.GoPoint,1f).Walk(__result,t.transform);
        }catch(Exception e){NpcRoute.Fail(e);}
    }
}
[HarmonyPatch(typeof(NPCMove),nameof(NPCMove.WalkToBed))]
internal static class Bedtime {
    static void Postfix(NPCMove __instance,SexPlace tmpPlace,ref IEnumerator __result){
        try{
            if(__result==null || !tmpPlace || !NpcRoute.Enabled(__instance))return;
            __result=new NpcRoute(__instance,NPCMove.ActType.Sleep,.5f).Walk(__result,tmpPlace.transform);
        }catch(Exception e){NpcRoute.Fail(e);}
    }
}
// Work and repair share a general scripted movement routine with cutscenes.
// Tag only the native iterators created at the two job call sites. Never
// substitute the final destination used by work checks or timeouts.
[HarmonyPatch]
internal static class JobWalk {
    internal static readonly ConditionalWeakTable<object,NpcRoute> Jobs=new ConditionalWeakTable<object,NpcRoute>();
    internal static readonly MethodInfo Move=AccessTools.Method(typeof(StoryManager),"MovePosition");
    static readonly Type state=AccessTools.EnumeratorMoveNext(Move).DeclaringType;
    static readonly FieldInfo mover=AccessTools.Field(state,"mover"),distance=AccessTools.Field(state,"stopDist");
    static IEnumerable<MethodBase> TargetMethods(){
        foreach(string method in new[]{"NPCWork","NPCRepair"})
            yield return AccessTools.EnumeratorMoveNext(AccessTools.Method(typeof(NPCManager),method));
    }
    static IEnumerator Tag(IEnumerator routine){
        try{
            if(state.IsInstanceOfType(routine) && mover.GetValue(routine) is GameObject who && who){
                var n=who.GetComponent<NPCMove>();
                if(NpcRoute.Enabled(n) && n.actType==NPCMove.ActType.Wait)
                    Jobs.Add(routine,new NpcRoute(n,n.actType,(float)distance.GetValue(routine)));
            }
        }catch(Exception e){NpcRoute.Fail(e);}
        return routine;
    }
    static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions){
        var tag=AccessTools.Method(typeof(JobWalk),nameof(Tag));
        foreach(var c in instructions){
            yield return c;
            if(c.Calls(Move))yield return new CodeInstruction(OpCodes.Call,tag);
        }
    }
}
[HarmonyPatch]
internal static class JobStep {
    static MethodBase TargetMethod()=>AccessTools.EnumeratorMoveNext(JobWalk.Move);
    static Vector3 Step(Vector3 here,Vector3 destination,float step,object routine){
        try{
            if(JobWalk.Jobs.TryGetValue(routine,out var route)){
                var aim=route.Aim(here,destination);
                return Vector3.MoveTowards(here,aim,step);
            }
        }catch(Exception e){NpcRoute.Fail(e);}
        return Vector3.MoveTowards(here,destination,step);
    }
    static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions){
        var move=AccessTools.Method(typeof(Vector3),nameof(Vector3.MoveTowards));
        var step=AccessTools.Method(typeof(JobStep),nameof(Step));
        foreach(var c in instructions){
            if(c.Calls(move)){
                yield return new CodeInstruction(OpCodes.Ldarg_0);
                c.operand=step;
            }
            yield return c;
        }
    }
}
}
