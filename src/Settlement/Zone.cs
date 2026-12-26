using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace Settlement {
// Observe the object Unity is already positioning, including snap offsets. Never wrap
// the enumerator, drive it early or change the game's placement validation.
[HarmonyPatch]
internal static class PlacementPreview {
    static IEnumerable<MethodBase> TargetMethods(){
        yield return AccessTools.Method(typeof(BuildManager),"BuildStart");
        yield return AccessTools.Method(typeof(BuildManager),"BuildMove");
    }
    static void Postfix(BuildManager __instance,IEnumerator __result){
        var s=Plugin.Saving;
        if(s!=null && s.M && __instance==s.M.buildMN)s.WatchPreview(__result);
    }
}
internal sealed partial class Session {
    internal ZoneOverlay Zone;
    internal bool Peek;
    bool zoneFailed;
    IEnumerator placing;
    GameObject ghost;
    bool placingFlag;
    float pendingUntil,pointsDue;
    List<Flag> zoneFlags;
    internal void WatchPreview(IEnumerator routine){
        ghost=null;placing=routine;placingFlag=false;
        pendingUntil=Time.unscaledTime+1;
        pointsDue=0;
    }
    void ReadPreview(){
        if(placing==null)return;
        var type=placing.GetType();
        var field=type.GetFields(BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.Instance)
            .FirstOrDefault(f=>f.Name.StartsWith("<tmpBuild>",StringComparison.Ordinal));
        ghost=field?.GetValue(placing) as GameObject;
        if(!ghost)return;
        var key=ghost.GetComponent<ItemInfo>()?.itemKey;
        var item=type.GetFields(BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.Instance)
            .FirstOrDefault(f=>f.Name.StartsWith("<tmpItem>",StringComparison.Ordinal))?.GetValue(placing) as ItemData;
        placingFlag=key=="flag_01" || key=="flag_02" || (item && (item.name=="flag_01" || item.name=="flag_02"));
        placing=null;
    }
    internal void ToggleFlag(){
        if(Window?.Root!=null && Window.Root.activeSelf){Window.Root.SetActive(false);Peek=false;return;}
        if(Peek){Peek=false;return;}
        var local=LocalFlag();
        if(local.HasValue)OpenFlag(local.Value,false);
        else Peek=true; // Outside the radius, show the nearest boundary without granting remote orders.
    }
    internal void DropZone(){
        if(Zone?.Root!=null)UnityEngine.Object.Destroy(Zone.Root);
        Zone=null;zoneFlags=null;placing=null;ghost=null;Peek=false;
    }
    void HideZone(){
        if(Zone?.Root!=null && Zone.Root.activeSelf)Zone.Root.SetActive(false);
        zoneFlags=null;
    }
    internal void DrawZone(){
        if(zoneFailed)return;
        try{
            if(!M || !M.buildMN){HideZone();return;}
            bool build=M.buildMN.nowBuild;
            if(!build){
                ghost=null;
                if(placing!=null && Time.unscaledTime>pendingUntil)placing=null;
            }
            int? selected=Window?.WorldId;
            if(!selected.HasValue && !Peek && !build){HideZone();return;}
            if(!Ready() || !M.uiMN || M.uiMN.mapCanvas.activeInHierarchy || M.uiMN.settingMenu.activeInHierarchy ||
                G.tmpStage!=0 || G.tmpHouse!=0 || GameManager.nowEvent){
                Peek=false;HideZone();return;
            }
            if(build)ReadPreview();
            bool preview=build && ghost && ghost.activeInHierarchy;
            if(!preview && !Peek && !selected.HasValue){HideZone();return;}
            var cam=Camera.main;
            if(!cam){HideZone();return;}
            if(zoneFlags==null || Time.unscaledTime>=pointsDue){
                zoneFlags=Points();pointsDue=Time.unscaledTime+.2f;
            }
            var hero=G.player.transform.position;
            var probe=preview?ghost.transform.position:hero;
            var owner=Closest(zoneFlags,probe);
            bool proposal=preview && placingFlag;
            Flag focus=null;
            if(proposal){
                focus=new Flag{Pos=probe,Id=ghost.GetInstanceID(),Name="Зона нового флага"};
            }else if(!preview && selected.HasValue)focus=zoneFlags.Find(f=>f.Id==selected.Value);
            if(focus==null)focus=owner;
            if(focus==null){
                float best=float.PositiveInfinity;
                foreach(var f in zoneFlags){
                    float d=D(f.Pos,probe);
                    if(d<=best){focus=f;best=d;}
                }
            }
            if(focus==null){HideZone();return;}
            if(Zone==null || !Zone.Root)Zone=new ZoneOverlay(M.uiMN);
            Zone.Show(cam,zoneFlags,focus,hero,probe,opt.Radius,preview,proposal,owner==focus,owner!=null);
        }catch(Exception e){
            DropZone();zoneFailed=true;log("Zone display disabled. "+e);
        }
    }
}

// Horizontal slice of the same 3D sphere used by Closest. Each neighboring flag
// cuts it with a perpendicular bisector. Compute relative to the center for precision.
internal sealed class ZoneShape {
    const int Steps=160;
    static readonly Vector2[] circle=Enumerable.Range(0,Steps).Select(i=>{
        float a=2*Mathf.PI*i/Steps;
        return new Vector2(Mathf.Cos(a),Mathf.Sin(a));
    }).ToArray();
    internal List<Vector2> Points=new List<Vector2>(Steps+16);
    List<Vector2> temp=new List<Vector2>(Steps+16);
    internal Vector3 Center;
    internal float Radius;
    internal bool Split;
    internal void Compute(List<Flag> flags,Flag focus,float y,float radius){
        Points.Clear();Split=false;
        Center=focus.Pos;Center.y=y;
        float dy=y-focus.Pos.y;
        Radius=Mathf.Sqrt(Mathf.Max(0,radius*radius-dy*dy));
        if(Radius<.001f)return;
        foreach(var dir in circle)Points.Add(dir*Radius);
        foreach(var other in flags){
            if(other.Id==focus.Id || Points.Count<3)continue;
            var offset=other.Pos-focus.Pos;
            var n=new Vector2(offset.x,offset.z);
            float cut=offset.sqrMagnitude*.5f-dy*offset.y;
            if(cut>=Radius*n.magnitude)continue;
            Split=true;temp.Clear();
            var a=Points[Points.Count-1];
            float da=Vector2.Dot(n,a)-cut;
            foreach(var b in Points){
                float db=Vector2.Dot(n,b)-cut;
                if((da<=0)!=(db<=0))temp.Add(a+(b-a)*(da/(da-db)));
                if(db<=0)temp.Add(b);
                a=b;da=db;
            }
            var swap=Points;Points=temp;temp=swap;
        }
    }
}
}
