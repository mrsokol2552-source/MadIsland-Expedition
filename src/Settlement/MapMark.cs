using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Settlement {
// Each mark owns a small mesh so a save with many flags cannot exceed one UI mesh's vertex limit.
internal sealed class MapMark:MaskableGraphic {
    static readonly Color32 shadow=new Color32(6,28,33,224),mint=new Color32(87,255,217,255),
        fill=new Color32(60,219,182,32),sand=new Color32(255,244,202,255),
        orange=new Color32(255,151,27,161),pale=new Color32(255,247,205,40);
    const int Steps=96;
    static readonly Vector2[] circle=CreateCircle(),cross={Vector2.right,Vector2.up};
    static Vector2[] CreateCircle(){
        var ring=new Vector2[Steps+1];
        for(int i=0;i<Steps;i++){
            float a=i*(2*Mathf.PI/Steps);
            ring[i]=new Vector2(Mathf.Cos(a),Mathf.Sin(a));
        }
        ring[Steps]=ring[0];return ring;
    }
    Vector2 center,axis,normal;
    float baseMin,baseMax;
    float radius,half,min,max,stroke;
    bool overlap,preview;
    VertexHelper v;
    internal void Circle(Vector2 p,float r,float line,bool plan){
        center=p;radius=r;stroke=line;preview=plan;overlap=false;SetVerticesDirty();
    }
    internal void Lens(Vector2 a,Vector2 b,List<Vector2> sites,float r,float line){
        overlap=true;center=(a+b)*.5f;radius=r;stroke=line;
        half=(a-b).magnitude*.5f;
        axis=half>.0001f?(b-a).normalized:Vector2.right;
        normal=new Vector2(-axis.y,axis.x);
        max=Mathf.Sqrt(Mathf.Max(0,r*r-half*half));min=-max;
        // Draw the bisector only where these two flags are the closest pair.
        foreach(var site in sites){
            if(site==a || site==b)continue;
            var delta=site-center;
            float k=2*Vector2.Dot(delta,normal);
            float cut=delta.sqrMagnitude-half*half;
            if(k>.0001f)max=Mathf.Min(max,cut/k);
            else if(k<-.0001f)min=Mathf.Max(min,cut/k);
            else if(cut<0)max=min;
        }
        baseMin=min;baseMax=max;
        SetVerticesDirty();
    }
    internal void ClipForPlan(Vector2? requested){
        float lo=baseMin,hi=baseMax;
        if(requested.HasValue){
            var delta=requested.Value-center;
            float k=2*Vector2.Dot(delta,normal);
            float cut=delta.sqrMagnitude-half*half;
            if(k>.0001f)hi=Mathf.Min(hi,cut/k);
            else if(k<-.0001f)lo=Mathf.Max(lo,cut/k);
            else if(cut<0)hi=lo;
        }
        if(min==lo && max==hi)return;
        min=lo;max=hi;SetVerticesDirty();
    }
    void Vertex(Vector2 p,Color32 c)=>v.AddVert(p,c,Vector2.zero);
    void Fan(Vector2 a,Vector2 b,Color32 color){
        int i=v.currentVertCount;
        Vertex(center,color);Vertex(a,color);Vertex(b,color);v.AddTriangle(i,i+1,i+2);
    }
    void Quad(Vector2 a,Vector2 b,Vector2 c,Vector2 d,Color32 color){
        int i=v.currentVertCount;
        Vertex(a,color);Vertex(b,color);Vertex(c,color);Vertex(d,color);
        v.AddTriangle(i,i+1,i+2);v.AddTriangle(i+2,i+3,i);
    }
    void Line(Vector2 a,Vector2 b,float width,Color32 color){
        var delta=(b-a).normalized;
        var n=new Vector2(-delta.y,delta.x)*(.5f*width);
        Quad(a-n,b-n,b+n,a+n,color);
    }
    void Outline(float width,Color32 color){
        float inner=radius-width*.5f,outer=radius+width*.5f;
        for(int i=0;i<Steps;i++){
            if(preview && i%6>=4)continue;
            var a=circle[i];var b=circle[i+1];
            Quad(center+a*inner,center+a*outer,center+b*outer,center+b*inner,color);
        }
    }
    void DrawRing(){
        var tint=preview?pale:fill;
        for(int i=0;i<Steps;i++)Fan(center+circle[i]*radius,center+circle[i+1]*radius,tint);
        Outline(3.4f*stroke,shadow);
        Outline(1.75f*stroke,preview?sand:mint);
        if(!preview)return;
        foreach(var dir in cross){
            Line(center-dir*(6*stroke),center+dir*(6*stroke),3.5f*stroke,shadow);
            Line(center-dir*(5*stroke),center+dir*(5*stroke),1.8f*stroke,sand);
        }
    }
    void DrawLens(){
        float arc=Mathf.Acos(Mathf.Clamp01(half/radius));
        Vector2 prev=Vector2.zero;
        for(int i=0;i<=32;i++){
            float a=arc*(i/16f-1);
            var point=axis*(radius*Mathf.Cos(a)-half)+normal*(radius*Mathf.Sin(a));
            if(i>0){Fan(center+prev,center+point,orange);Fan(center-prev,center-point,orange);}
            prev=point;
        }
        if(max<=min || half<.0001f)return;
        Line(center+normal*min,center+normal*max,2.65f*stroke,shadow);
        for(float t=min;t<max;t+=6*stroke)
            Line(center+normal*t,center+normal*Mathf.Min(t+3.6f*stroke,max),1.35f*stroke,sand);
    }
    protected override void OnPopulateMesh(VertexHelper vh){
        vh.Clear();
        if(stroke<=0 || radius<=0)return;
        v=vh;
        if(overlap)DrawLens();else DrawRing();
        v=null;
    }
}
}
