using UnityEngine;
namespace FieldKit {
// Shared scratch space. Unity runs the (non-yielding) search on its main thread.
// Waypoints belong to one trip, never to the building or to the save file.
internal sealed class Approach {
    const int Limit=36, MaxEdges=180;
    const float Horizon=5f;
    static readonly int walls=LayerMask.GetMask("BG","BGNPC","PhysicBG","Border","Wall","Platform","Default");
    readonly Collider[] obstacles=new Collider[32];
    readonly Vector3[] nodes=new Vector3[Limit];
    readonly float[] cost=new float[Limit];
    readonly int[] previous=new int[Limit];
    readonly bool[] closed=new bool[Limit];
    float radius,top;
    int count,ends;
    static int frame,searches;
    static Vector3 Flat(Vector3 p){p.y=0;return p;}
    Vector3 Low(Vector3 p)=>p+Vector3.up*(radius+.04f);
    Vector3 High(Vector3 p)=>p+Vector3.up*top;
    bool Free(Vector3 p)=>!Physics.CheckCapsule(Low(p),High(p),radius,walls,QueryTriggerInteraction.Ignore);
    bool Clear(Vector3 a,Vector3 b){
        var d=b-a;
        float length=d.magnitude;
        return length<.001f || !Physics.CapsuleCast(Low(a),High(a),radius,d/length,length,walls,QueryTriggerInteraction.Ignore);
    }
    void Add(Vector3 p){
        if(count>=Limit || (p-nodes[0]).sqrMagnitude<.01f || !Free(p))return;
        for(int i=1;i<count;i++)if((p-nodes[i]).sqrMagnitude<.01f)return;
        nodes[count++]=p;
    }
    bool SetSize(CapsuleCollider body){
        var size=body.bounds.extents;
        radius=Mathf.Max(size.x,size.z)+.018f;
        if(radius<.06f || radius>.55f || body.direction!=1)return false;
        top=Mathf.Clamp(2*size.y-radius-.04f,radius+.05f,1.8f);
        return true;
    }
    // A cast misses colliders it already overlaps. If a building was turned
    // against a resident, take a small physical step away before planning.
    bool Unstick(Vector3 start,Vector3 forward,CapsuleCollider body,out Vector3 step){
        step=start;
        int n=Physics.OverlapCapsuleNonAlloc(Low(start),High(start),radius,obstacles,walls,QueryTriggerInteraction.Ignore);
        if(n==0 || n>=obstacles.Length)return false;
        var away=Vector3.zero;
        for(int i=0;i<n;i++){
            var wall=obstacles[i];
            if(Physics.ComputePenetration(body,body.transform.position,body.transform.rotation,
                wall,wall.transform.position,wall.transform.rotation,out var dir,out float depth)){
                away+=Flat(dir)*(depth+.2f);
            }else{
                if(!(wall is BoxCollider || wall is SphereCollider || wall is CapsuleCollider ||
                     wall is MeshCollider mesh && mesh.convex))continue;
                var nearest=wall.bounds.center;
                nearest.x=start.x;nearest.z=start.z;
                var delta=Flat(start-wall.ClosestPoint(nearest));
                if(delta.sqrMagnitude>.00001f)away+=delta.normalized*.2f;
            }
        }
        if(away.sqrMagnitude<.01f || Vector3.Dot(away.normalized,forward)>.35f)return false;
        step=start+Vector3.ClampMagnitude(away,.75f);
        return Free(step) && Clear(start,step) && Detour.Footing(start,step);
    }
    // 0 means use normal game movement. Targets are never excluded from
    // collision queries: the actor must have room on the selected side.
    internal int Plan(Vector3 start,Vector3 target,float stop,CapsuleCollider body,Vector3[] path){
        if(!SetSize(body))return 0;
        var delta=Flat(target-start);
        float dist=delta.magnitude;
        if(dist<=stop || Mathf.Abs(target.y-start.y)>1.25f)return 0;
        var forward=delta/dist;
        if(Unstick(start,forward,body,out path[0]))return 1;
        if(dist>Horizon+stop){dist=Horizon;stop=0;}
        var end=start+forward*dist;
        var straight=end-forward*(stop*.94f);
        if(Clear(start,straight) && Free(straight))return 0;
        if(frame!=Time.frameCount){frame=Time.frameCount;searches=0;}
        if(++searches>3)return 0;

        // Goals are inside the original arrival radius, never beyond it.
        // A precise work marker has a tiny tolerance, so aim for it directly.
        nodes[0]=start;count=1;
        if(stop<.2f)Add(end);
        else for(int i=0;i<12;i++)Add(end-Quaternion.AngleAxis(i*30f,Vector3.up)*forward*(stop*.86f));
        ends=count;
        if(ends==1)return 0;
        var span=end-start;
        var ext=new Vector3(Mathf.Abs(span.x)*.5f+1.4f,.68f,Mathf.Abs(span.z)*.5f+1.4f);
        int n=Physics.OverlapBoxNonAlloc((start+end)*.5f+Vector3.up*.72f,ext,obstacles,Quaternion.identity,walls,QueryTriggerInteraction.Ignore);
        if(n>=obstacles.Length)return 0;
        // Prioritize the obstacles on the direct line when the area is crowded.
        for(int pass=0;pass<2 && count<Limit;pass++){
            for(int i=0;i<n && count<Limit;i++){
                var box=obstacles[i].bounds;
                box.Expand(2*radius);
                var center=box.center;center.y=start.y;
                var ray=new Ray(new Vector3(start.x,box.center.y,start.z),forward);
                bool direct=box.IntersectRay(ray,out float hit) && hit<=dist;
                if(direct!=(pass==0))continue;
                var e=box.extents;
                for(int j=0;j<4;j++){
                    var corner=center+new Vector3((j%2==0?-1:1)*(e.x+.16f),0,(j<2?-1:1)*(e.z+.16f));
                    if((corner-start).magnitude+(corner-end).magnitude<dist+5f)Add(corner);
                }
            }
        }
        return Search(end,stop,path);
    }
    int Search(Vector3 end,float stop,Vector3[] path){
        // A* on a small visibility graph. Goal vertices are leaves.
        for(int i=0;i<count;i++){cost[i]=float.PositiveInfinity;closed[i]=false;}
        cost[0]=0;
        int budget=MaxEdges;
        for(;;){
            int at=-1;float best=float.PositiveInfinity;
            for(int i=0;i<count;i++){
                if(closed[i])continue;
                float estimate=cost[i]+Mathf.Max(0,(nodes[i]-end).magnitude-stop);
                if(estimate<best){best=estimate;at=i;}
            }
            if(at<0)return 0;
            if(at!=0 && at<ends){
                int len=0;
                while(at!=0 && len<path.Length){path[len++]=nodes[at];at=previous[at];}
                return at==0?len:0;
            }
            closed[at]=true;
            for(int j=1;j<count;j++){
                if(closed[j])continue;
                float next=cost[at]+(nodes[at]-nodes[j]).magnitude;
                if(next>=cost[j] || budget<=0)continue;
                budget--;
                if(!Clear(nodes[at],nodes[j]) || !Detour.Footing(nodes[at],nodes[j]))continue;
                previous[j]=at;cost[j]=next;
            }
        }
    }
    internal bool Usable(Vector3 here,Vector3 point,CapsuleCollider body){
        if(!SetSize(body))return false;
        point.y=here.y;
        return Clear(here,point) && Free(point) && Detour.Footing(here,point);
    }
}
}
