using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace Settlement {
internal sealed class Destination {
    internal readonly Vector2 At;
    internal readonly string Name;
    internal readonly Landmark Site;
    internal Destination(Vector2 at,Landmark site=null){
        At=at;Site=site;
        Name=site!=null?site.Name:"Метка   "+Mathf.RoundToInt(at.x)+" / "+Mathf.RoundToInt(at.y);
    }
}
internal sealed partial class Session {
    internal Destination Goal;
    internal Compass Navigation;
    bool compassFailed;
    internal void DropNavigation(){
        Goal=null;Navigation?.Dispose();Navigation=null;
    }
    internal void DrawNavigation(){
        if(compassFailed)return;
        try{
            if(SaveManager.SaveStatic.loaded || (M && M.save && Loading(M.save))){DropNavigation();return;}
            if(!Ready()){Navigation?.Hide();return;}
            if(Goal==null){Navigation?.Hide();return;}
            var u=M.uiMN;
            if(!u || !u.mainCanvasGrp || u.mainCanvasGrp.alpha<.1f || G.tmpStage!=0 || G.tmpHouse!=0 ||
               GameManager.nowEvent || !G.CurrentPlayer || G.CurrentPlayer.dead!=0 ||
               u.mapCanvas.activeInHierarchy || u.settingMenu.activeInHierarchy ||
               (u.talkPanel && u.talkPanel.activeInHierarchy) || (u.savePanel && u.savePanel.activeInHierarchy) ||
               (Window?.Root!=null && Window.Root.activeSelf) || (Zone?.Root!=null && Zone.Root.activeSelf) ||
               M.buildMN.nowBuild){Navigation?.Hide();return;}
            var camera=Camera.main;
            if(!camera){Navigation?.Hide();return;}
            if(Navigation==null || !Navigation.Root){
                Navigation=new Compass();Navigation.Build(u);
            }
            Navigation.Draw(camera,G.player.transform.position,Goal);
        }catch(Exception e){
            compassFailed=true;DropNavigation();log("Navigation hidden until reload. "+e);
        }
    }
}
internal sealed class Compass {
    internal GameObject Root;
    internal RectTransform Needle;
    internal TextMeshProUGUI Distance,Title;
    Canvas canvas;
    int width,height,range=-1;
    bool arrived;
    Destination shown;
    static readonly Color32 gold=new Color32(255,209,118,255),mint=new Color32(131,251,215,255);
    internal void Build(UIManager ui){
        Root=new GameObject("IslandNavigation",typeof(RectTransform),typeof(Canvas));
        Root.layer=ui.mapCanvas.layer;
        canvas=Root.GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceOverlay;canvas.sortingOrder=120;
        RectTransform Child(string name,float x,float y,float w,float h){
            var obj=new GameObject(name,typeof(RectTransform));obj.layer=Root.layer;
            var rect=(RectTransform)obj.transform;rect.SetParent(Root.transform,false);
            rect.anchorMin=rect.anchorMax=new Vector2(.5f,1);
            rect.sizeDelta=new Vector2(w,h);rect.anchoredPosition=new Vector2(x,-y);return rect;
        }
        void Panel(float x,float y,float w,float h,Color32 c){
            var b=Child("Band",x,y,w,h).gameObject.AddComponent<Image>();b.color=c;b.raycastTarget=false;
        }
        TextMeshProUGUI Label(string name,float y,int h,int size,Color32 c){
            var t=Child(name,26,y,252,h).gameObject.AddComponent<TextMeshProUGUI>();
            t.font=ui.stageNameText?ui.stageNameText.font:ui.langDrop.captionText.font;
            t.richText=false;t.raycastTarget=false;t.enableWordWrapping=false;
            t.enableAutoSizing=true;t.fontSize=size;t.fontSizeMax=size;t.fontSizeMin=13;
            t.alignment=TextAlignmentOptions.MidlineLeft;t.overflowMode=TextOverflowModes.Ellipsis;t.color=c;
            return t;
        }
        Panel(0,48,326,62,new Color32(11,31,36,226));Panel(-161,48,4,62,gold);
        var circle=Child("Bearing",-131,48,44,44).gameObject.AddComponent<GuideCircle>();
        circle.color=new Color32(18,51,57,255);circle.Edge=new Color32(108,157,149,255);circle.raycastTarget=false;
        Needle=Child("Turn",-131,48,34,34);
        var arrow=Needle.gameObject.AddComponent<ArrowGraphic>();arrow.raycastTarget=false;arrow.color=gold;
        Title=Label("Destination",35,27,18,new Color32(242,244,232,255));
        Distance=Label("Remaining",61,25,17,gold);
    }
    internal void Draw(Camera cam,Vector3 hero,Destination target){
        if(!Root.activeSelf)Root.SetActive(true);
        if(width!=Screen.width || height!=Screen.height){
            width=Screen.width;height=Screen.height;
            canvas.scaleFactor=Mathf.Clamp(Mathf.Min(width/1440f,height/900f),.65f,2.6f);
        }
        var delta=new Vector3(target.At.x-hero.x,0,target.At.y-hero.z);
        float units=Bearing.Units(delta.x,delta.z);
        int rounded=Mathf.CeilToInt(units);bool near=units<=Bearing.Arrival;
        if(shown!=target || rounded!=range || near!=arrived){
            shown=target;range=rounded;arrived=near;
            Title.text=target.Name;
            Distance.text=(near?(target.Site?.Approximate==true?"Район поиска":"На месте"):"До цели")+"   ·   "+rounded+" ед.";
            Distance.color=near?mint:gold;
            Needle.gameObject.SetActive(!near);
        }
        if(near)return;
        // Project a short segment at the hero. A distant destination itself can be behind the camera.
        var start=cam.WorldToScreenPoint(hero);
        var end=cam.WorldToScreenPoint(hero+delta/units);
        var v=end-start;
        if(start.z<=0 || end.z<=0 || v.x*v.x+v.y*v.y<.000001f){
            v=new Vector3(Vector3.Dot(delta,cam.transform.right),Vector3.Dot(delta,cam.transform.forward),0);
        }
        Needle.localRotation=Quaternion.Euler(0,0,Bearing.Angle(v.x,v.y));
    }
    internal void Hide(){if(Root && Root.activeSelf)Root.SetActive(false);}
    internal void Dispose(){Hide();if(Root)Object.Destroy(Root);}
}
internal sealed class ArrowGraphic:MaskableGraphic {
    protected override void OnPopulateMesh(VertexHelper v){
        v.Clear();
        v.AddVert(new Vector3(0,17),color,Vector2.zero);
        v.AddVert(new Vector3(12,-12),color,Vector2.zero);
        v.AddVert(new Vector3(0,-6),color,Vector2.zero);
        v.AddVert(new Vector3(-12,-12),color,Vector2.zero);
        v.AddTriangle(0,1,2);v.AddTriangle(0,2,3);
    }
}
}
