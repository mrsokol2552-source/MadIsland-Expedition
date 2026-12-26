using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Settlement {
internal sealed class ZoneOverlay {
    internal readonly GameObject Root;
    internal readonly ZoneShape Shape=new ZoneShape();
    internal readonly TextMeshProUGUI Title,State,Distance,Legend;
    internal readonly ZoneInk Ink;
    internal bool Inside,Preview,Proposal;
    internal Vector3 Hero,Probe;
    internal Camera Cam;
    internal int Range;
    internal Color32 Accent;
    static readonly Color32 mint=new Color32(101,246,210,255),amber=new Color32(255,189,108,255);
    internal ZoneOverlay(UIManager ui){
        Root=new GameObject("SettlementZone",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler));
        Root.SetActive(false);
        var canvas=Root.GetComponent<Canvas>();
        canvas.renderMode=RenderMode.ScreenSpaceOverlay;canvas.sortingOrder=16950;
        var scaler=Root.GetComponent<CanvasScaler>();
        scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution=new Vector2(1600,900);scaler.matchWidthOrHeight=.95f;
        // No raycaster. The overlay never competes with construction clicks or the flag menu.
        var r=new GameObject("Coverage",typeof(RectTransform)).GetComponent<RectTransform>();
        r.SetParent(Root.transform,false);
        r.anchorMin=Vector2.zero;r.anchorMax=Vector2.one;r.sizeDelta=Vector2.zero;
        Ink=r.gameObject.AddComponent<ZoneInk>();Ink.raycastTarget=false;Ink.Zone=this;
        var font=ui.stageNameText?ui.stageNameText.font:ui.langDrop.captionText.font;
        TextMeshProUGUI Label(string name,float x,float y,float w,float h,int size,Color32 color){
            var rect=new GameObject(name,typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(Root.transform,false);
            rect.anchorMin=rect.anchorMax=new Vector2(.5f,1);
            rect.pivot=new Vector2(0,1);rect.anchoredPosition=new Vector2(x,-y);
            rect.sizeDelta=new Vector2(w,h);
            var t=rect.gameObject.AddComponent<TextMeshProUGUI>();
            t.font=font;t.raycastTarget=false;t.richText=false;t.enableWordWrapping=false;
            t.alignment=TextAlignmentOptions.MidlineLeft;t.overflowMode=TextOverflowModes.Ellipsis;
            t.enableAutoSizing=true;t.fontSize=size;t.fontSizeMax=size;t.fontSizeMin=14;t.color=color;
            return t;
        }
        var white=new Color32(247,246,228,255);
        Title=Label("Base",-36,24,200,24,16,white);
        State=Label("Status",-36,49,200,30,21,mint);
        Distance=Label("Distance",-36,80,201,24,16,white);
        Label("You",-22,116,40,25,15,white).text="Вы";
        Legend=Label("Legend",32,116,128,25,15,white);
    }
    float nextText;
    internal void Show(Camera cam,List<Flag> flags,Flag focus,Vector3 hero,Vector3 probe,int range,
        bool preview,bool proposal,bool inside,bool other){
        bool update=!Root.activeSelf || Preview!=preview || Proposal!=proposal || Inside!=inside || Title.text!=focus.Name;
        Hero=hero;Probe=probe;Cam=cam;Range=range;Preview=preview;Proposal=proposal;Inside=inside;
        Shape.Compute(flags,focus,probe.y,range);
        Accent=inside?mint:amber;
        if(update || Time.unscaledTime>=nextText){
            nextText=Time.unscaledTime+.075f;
            Title.text=focus.Name;
            State.color=Accent;
            State.text=proposal?"После установки":inside?(preview?"Постройка в зоне":"Вы в зоне"):other?"У другого флага":"Вне поселения";
            float d=Vector3.Distance(probe,focus.Pos);
            Distance.text=proposal?"Радиус  "+range+(Shape.Split?"   ·   есть соседи":""):
                "До флага  "+d.ToString("0.0")+"  /  "+range;
            Legend.text=preview?(proposal?"Новый флаг":"Постройка"):"Флаг";
        }
        if(!Root.activeSelf)Root.SetActive(true);
        Ink.SetVerticesDirty();
    }
}

// One unlit UI mesh projects the ground contour and draws a compact overview at any zoom.
// All sizes below are in canvas units. World coordinates only enter via projection or XZ offsets.
internal sealed class ZoneInk:Graphic {
    internal ZoneOverlay Zone;
    static readonly Color32 dark=new Color32(8,27,30,216),gold=new Color32(255,212,115,255),
        blue=new Color32(149,211,255,255),white=new Color32(255,248,222,255);
    static readonly Color32 slate=new Color32(55,83,85,255);
    static readonly Vector2 X=Vector2.right,Y=Vector2.up;
    VertexHelper mesh;
    static Color32 Alpha(Color32 c,byte a)=>new Color32(c.r,c.g,c.b,a);
    void V(Vector2 p,Color32 c)=>mesh.AddVert(p,c,Vector2.zero);
    void Quad(Vector2 a,Vector2 b,Vector2 c,Vector2 d,Color32 ca,Color32 cb){
        int i=mesh.currentVertCount;
        V(a,ca);V(b,ca);V(c,cb);V(d,cb);
        mesh.AddTriangle(i,i+1,i+2);mesh.AddTriangle(i,i+2,i+3);
    }
    void Line(Vector2 a,Vector2 b,float width,Color32 color){
        var t=(b-a).normalized;
        if(t==Vector2.zero)return;
        var n=new Vector2(-t.y,t.x)*(width*.5f);
        a-=t*.45f;b+=t*.45f;
        Quad(a-n,b-n,b+n,a+n,color,color);
    }
    void Box(Vector2 at,float w,float h,Color32 color){
        var u=X*(w*.5f);var v=Y*(h*.5f);
        Quad(at-u-v,at+u-v,at+u+v,at-u+v,color,color);
    }
    void Disc(Vector2 p,float r,Color32 color,int count=20){
        int i=mesh.currentVertCount;
        V(p,color);
        for(int j=0;j<=count;j++){
            float a=2*Mathf.PI*j/count;
            V(p+new Vector2(Mathf.Cos(a),Mathf.Sin(a))*r,color);
            if(j>0)mesh.AddTriangle(i,i+j,i+j+1);
        }
    }
    void Diamond(Vector2 p,float r,Color32 color){
        Quad(p-X*r,p+Y*r,p+X*r,p-Y*r,color,color);
    }
    void Pennant(Vector2 p){
        Line(p-Y*3,p+Y*10,3,dark);Line(p-Y*3,p+Y*10,1.6f,white);
        Quad(p+Y*10,p+8*X+Y*9,p+6*X+Y*4,p+Y*5,gold,gold);
    }
    Vector2 Project(Vector3 screen,Vector2 scale,Vector2 half)=>new Vector2(screen.x*scale.x,screen.y*scale.y)-half;
    static Vector3 World(Vector3 center,Vector2 p)=>new Vector3(center.x+p.x,center.y,center.z+p.y);
    void Border(Vector2 half){
        var z=Zone;var list=z.Shape.Points;
        if(list.Count<3 || Screen.width<1 || Screen.height<1)return;
        var c=z.Cam;
        var k=new Vector2(2*half.x/Screen.width,2*half.y/Screen.height);
        var center=z.Shape.Center;
        var last=c.WorldToScreenPoint(World(center,list[list.Count-1]));
        // Reject edges behind the camera before drawing screen-space strokes.
        foreach(var q in list){
            var next=c.WorldToScreenPoint(World(center,q));
            var p=last;last=next;
            if(p.z<=c.nearClipPlane || next.z<=c.nearClipPlane)continue;
            var a=Project(p,k,half);var b=Project(next,k,half);
            if(Mathf.Min(a.x,b.x)>half.x+12 || Mathf.Max(a.x,b.x)<-half.x-12 ||
               Mathf.Min(a.y,b.y)>half.y+12 || Mathf.Max(a.y,b.y)<-half.y-12)continue;
            var t=(b-a).normalized;
            var n=new Vector2(-t.y,t.x);
            Quad(a,b,b+n*11,a+n*11,Alpha(z.Accent,107),Alpha(z.Accent,0));
            Line(a,b,5.6f,dark);
            Line(a,b,2.6f,z.Accent);
        }
        if(z.Preview){
            var sp=c.WorldToScreenPoint(z.Probe);
            if(sp.z>c.nearClipPlane){
                var point=Project(sp,k,half);
                Diamond(point,8,dark);Diamond(point,5,gold);
            }
        }
    }
    void Overview(Vector2 top){
        var z=Zone;
        Box(top-Y*73,362,138,new Color32(6,20,23,120));
        Box(top-Y*70,358,136,new Color32(15,32,36,246));
        Box(top-X*177-Y*70,4,136,z.Accent);
        Line(top-X*48-Y*17,top-X*48-Y*123,1,slate);
        Line(top-X*36-Y*96,top+X*160-Y*96,1,slate);
        var o=top-X*112-Y*70;
        Disc(o,58,new Color32(9,24,28,255),64);
        Line(o-X*56,o+X*56,1,slate);Line(o-Y*56,o+Y*56,1,slate);
        var right=z.Cam.transform.right;
        var east=new Vector2(right.x,right.z).normalized;
        if(east==Vector2.zero)east=X;
        var north=new Vector2(-east.y,east.x);
        Vector2 Map(Vector2 d)=>new Vector2(Vector2.Dot(d,east),Vector2.Dot(d,north))*(52f/z.Range);
        Vector2 Mark(Vector3 pos){
            var d=pos-z.Shape.Center;
            return o+Vector2.ClampMagnitude(Map(new Vector2(d.x,d.z)),58);
        }
        var list=z.Shape.Points;
        if(list.Count>=3){
            var a=o+Map(list[list.Count-1]);
            var basePoint=o+Map(list[0]);
            foreach(var q in list){
                var b=o+Map(q);
                int i=mesh.currentVertCount;var fill=Alpha(z.Accent,38);
                V(basePoint,fill);V(a,fill);V(b,fill);mesh.AddTriangle(i,i+1,i+2);
                Line(a,b,1.8f,z.Accent);a=b;
            }
        }
        var player=Mark(z.Hero);var probe=Mark(z.Probe);
        Line(o,probe,1.4f,Alpha(white,150));Pennant(o);
        Disc(player,5.6f,dark);Disc(player,3.9f,blue);
        if(z.Preview){
            Diamond(probe,6.4f,dark);Diamond(probe,4.6f,gold);
        }
        var key=top-X*31-Y*116;
        Disc(key,3.8f,blue);
        if(z.Preview)Diamond(key+X*52,4.6f,gold);else Pennant(key+X*50-Y*3);
    }
    protected override void OnPopulateMesh(VertexHelper vh){
        vh.Clear();
        if(Zone==null || !Zone.Cam)return;
        mesh=vh;
        var half=rectTransform.rect.size*.5f;
        Border(half);
        Overview(Y*(half.y-12));
        mesh=null;
    }
}
}
