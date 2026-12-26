using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace FieldKit {
// Observe the same native iterator as Settlement. No proxy object, alternate placement
// action or replacement collision test. BuildMove edits the live object in place.
internal sealed class Placement {
    IEnumerator routine;
    FieldInfo current,preview,ended,item;
    GameObject target;
    Quaternion original;
    bool aligned,changed;
    internal bool Moving {get;private set;}
    internal bool Removing {get;private set;}
    internal bool Active=>routine!=null;
    internal int Degrees {get;private set;}
    internal void Begin(IEnumerator action,bool move,bool remove){
        Clear();
        Removing=remove;
        if(remove || action==null)return;
        var type=action.GetType();
        FieldInfo Find(string name)=>AccessTools.Field(type,name);
        // Pinned to Assembly-CSharp BEC73619. States 2/3 are setup / interactive preview.
        current=Find("<>1__state");
        preview=Find(move?"<tmpBuild>5__2":"<tmpBuild>5__4");
        ended=Find(move?"<buildEnd>5__14":"<buildEnd>5__15");
        item=Find(move?"<tmpItem>5__10":"<tmpItem>5__3");
        if(current==null || preview==null || ended==null || item==null)return;
        Moving=move;routine=action;
    }
    void Clear(){
        target=null;routine=null;changed=Moving=Removing=aligned=false;Degrees=0;
    }
    void Restore(){
        if(Moving && changed && target)target.transform.rotation=original;
        changed=false;
    }
    internal void Tick(Play play){
        var manager=play.M.buildMN;
        if(!manager.nowBuild){
            if(!manager.buildable)Restore();
            Clear();return;
        }
        if(!Active)return;
        int step=(int)current.GetValue(routine);
        if(step!=2 && step!=3){
            if(step>3 || step<0){
                if(!manager.buildable)Restore();
                Clear();
            }
            return;
        }
        if(!target){
            target=preview.GetValue(routine) as GameObject;
            if(!target)return;
            original=target.transform.rotation;
            var data=item.GetValue(routine) as ItemData;
            aligned=data && data.horizonFit;
        }
        if((bool)ended.GetValue(routine)){
            if(!manager.buildable)Restore();
            return;
        }
        if(!play.Config.Rotation || !Requested() || !play.CanShow || play.Help || Play.On(play.U.mapCanvas) ||
            UIManager.paused || Time.timeScale<=0 || Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl) ||
            Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt))return;
        Rotate(Fine());
    }
    static bool Requested()=>Input.GetKeyDown(KeyCode.R);
    static bool Fine()=>Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
    internal void Rotate(bool fine){
        if(!target || !target.activeInHierarchy)return;
        int delta=fine?15:90;
        var tr=target.transform;
        // The game aligns some props to the local ground normal on every frame.
        // Keep that tilt by turning around their local up axis.
        tr.rotation=Quaternion.AngleAxis(delta,aligned?tr.up:Vector3.up)*tr.rotation;
        changed=true;
        Degrees=(Degrees+delta)%360;
    }
}
[HarmonyPatch]
internal static class WatchPlacement {
    static IEnumerable<MethodBase> TargetMethods(){
        yield return AccessTools.Method(typeof(BuildManager),"BuildStart");
        yield return AccessTools.Method(typeof(BuildManager),"BuildMove");
        yield return AccessTools.Method(typeof(BuildManager),"BuildRemoveMode");
    }
    static void Postfix(BuildManager __instance,MethodBase __originalMethod,IEnumerator __result){
        var play=Plugin.Live;
        if(play==null || play.M.buildMN!=__instance)return;
        play.Placement.Begin(__result,__originalMethod.Name=="BuildMove",__originalMethod.Name=="BuildRemoveMode");
    }
}
// R normally resets the camera or starts a grapple. Only filter those two specific
// key reads while our placement is active. Other controls and calls are left intact.
[HarmonyPatch]
internal static class PlacementInput {
    static IEnumerable<MethodBase> TargetMethods(){
        yield return AccessTools.Method(typeof(PlayerMove),"Update");
        yield return AccessTools.Method(typeof(FollowTarget),"Update");
    }
    internal static bool NativeKey(KeyCode key){
        if(!Input.GetKeyDown(key))return false;
        var play=Plugin.Live;
        return key!=KeyCode.R || play==null || !play.Config.Rotation || !play.Placement.Active || !play.M.buildMN.nowBuild;
    }
    static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions){
        var read=AccessTools.Method(typeof(Input),nameof(Input.GetKeyDown),new[]{typeof(KeyCode)});
        var scoped=AccessTools.Method(typeof(PlacementInput),nameof(NativeKey));
        bool r=false;
        foreach(var c in instructions){
            if(r && c.opcode==OpCodes.Call && Equals(c.operand,read))c.operand=scoped;
            r=(c.opcode==OpCodes.Ldc_I4_S || c.opcode==OpCodes.Ldc_I4) && Convert.ToInt32(c.operand)==(int)KeyCode.R;
            yield return c;
        }
    }
}
}
