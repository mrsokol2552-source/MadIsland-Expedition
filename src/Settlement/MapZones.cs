using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace Settlement {
internal sealed partial class Session {
    internal MapZones Atlas;
    bool mapFailed,mapShown;
    float nextMap;
    internal void DropMap(){
        Atlas?.Dispose();
        Atlas=null;mapShown=false;
    }
    internal void DrawMap(){
        if(mapFailed)return;
        try{
            if(!M || !M.uiMN || !M.uiMN.mapCanvas || !M.uiMN.mapCanvas.activeInHierarchy || !Ready()){
                if(mapShown)Atlas?.Visible(false);
                mapShown=false;return;
            }
            if(Atlas==null || !Atlas.Root){
                DropMap();
                Atlas=new MapZones(M.uiMN);
            }
            if(!mapShown || Time.unscaledTime>=nextMap){
                Atlas.Sync(Points(),opt.Radius);
                nextMap=Time.unscaledTime+.35f;
            }
            if(!mapShown)Atlas.Visible(true);
            mapShown=true;
            Atlas.Frame(Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift),Input.mousePosition);
        }catch(Exception ex){
            DropMap();mapFailed=true;log("Map boundaries unavailable. "+ex);
        }
    }
}

// Adventure CreateFastTravel positions every icon at local (world.x/2,world.z/2).
// Parent the layer there too. This follows both the native zoom pivot and right-button pan.
internal sealed class MapZones {
    internal readonly RectTransform Root,Card;
    readonly RectTransform image;
    readonly Canvas canvas;
    readonly TextMeshProUGUI title,summary,hint;
    readonly List<Vector2> sites=new List<Vector2>();
    readonly List<MapMark> fixedMarks=new List<MapMark>(),trialMarks=new List<MapMark>();
    readonly Color32 mint=new Color32(107,247,212,255),gold=new Color32(255,191,102,255);
    float unit,cardScale;
    int range;
    internal int Pairs {get;private set;}
    internal int Conflicts {get;private set;}
    internal Vector2? Trial {get;private set;}
    internal int Count=>sites.Count;

    static RectTransform Child(Transform parent,string name){
        var obj=new GameObject(name,typeof(RectTransform));
        obj.layer=parent.gameObject.layer;
        var r=(RectTransform)obj.transform;
        r.SetParent(parent,false);r.localPosition=Vector3.zero;
        return r;
    }
    internal MapZones(UIManager ui){
        var icons=ui.travelPointObj.transform.parent;
        image=(RectTransform)icons.parent;
        canvas=ui.mapCanvas.GetComponentInParent<Canvas>().rootCanvas;
        Root=Child(icons,"SettlementAreas");
        Root.sizeDelta=image.rect.size;
        Root.SetAsFirstSibling();
        Card=Child(ui.mapCanvas.transform,"SettlementLegend");
        // Isolate changing labels from the native map mask and its hundreds of tile graphics.
        var legendCanvas=Card.gameObject.AddComponent<Canvas>();
        legendCanvas.overrideSorting=true;
        legendCanvas.sortingOrder=canvas.sortingOrder+1;
        Card.anchorMin=Card.anchorMax=Card.pivot=new Vector2(0,1);
        Card.sizeDelta=new Vector2(252,104);
        var bg=Card.gameObject.AddComponent<Image>();
        bg.color=new Color32(14,31,36,244);bg.raycastTarget=false;
        var stripe=Child(Card,"Stripe");
        stripe.anchorMin=Vector2.zero;stripe.anchorMax=Vector2.up;stripe.pivot=Vector2.zero;
        stripe.sizeDelta=new Vector2(4,0);stripe.anchoredPosition=Vector2.zero;
        var bar=stripe.gameObject.AddComponent<Image>();bar.color=mint;bar.raycastTarget=false;
        TextMeshProUGUI Text(string key,float y,int size,Color32 color){
            var rect=Child(Card,key);
            rect.anchorMin=rect.anchorMax=rect.pivot=new Vector2(0,1);
            rect.anchoredPosition=new Vector2(16,-y);rect.sizeDelta=new Vector2(226,28);
            var t=rect.gameObject.AddComponent<TextMeshProUGUI>();
            t.font=ui.stageNameText?ui.stageNameText.font:ui.langDrop.captionText.font;
            t.raycastTarget=false;t.richText=false;t.enableWordWrapping=false;
            t.alignment=TextAlignmentOptions.MidlineLeft;t.overflowMode=TextOverflowModes.Ellipsis;
            t.enableAutoSizing=true;t.fontSize=size;t.fontSizeMax=size;t.fontSizeMin=13;t.color=color;
            return t;
        }
        title=Text("Zones",7,18,mint);
        summary=Text("Overlap",37,16,gold);
        hint=Text("Plan",68,16,new Color32(243,239,220,255));
    }
    internal void Dispose(){
        if(Root)Object.Destroy(Root.gameObject);
        if(Card)Object.Destroy(Card.gameObject);
    }
    internal void Visible(bool on){
        if(Root)Root.gameObject.SetActive(on);
        if(Card)Card.gameObject.SetActive(on);
    }
    internal static Vector2 Project(Vector3 p)=>new Vector2(p.x,p.z)*.5f;
    internal void Sync(List<Flag> flags,int radius){
        bool changed=range!=radius || flags.Count!=sites.Count;
        if(!changed)for(int i=0;i<flags.Count;i++)if(sites[i]!=Project(flags[i].Pos)){changed=true;break;}
        if(!changed)return;
        range=radius;sites.Clear();
        foreach(var f in flags)sites.Add(Project(f.Pos));
        Rebuild();
    }
    MapMark Mark(List<MapMark> pool,int index){
        if(index==pool.Count){
            var r=Child(Root,pool==fixedMarks?"Territory":"Proposed");
            r.sizeDelta=Root.sizeDelta;
            var m=r.gameObject.AddComponent<MapMark>();m.raycastTarget=false;
            pool.Add(m);
        }
        var mark=pool[index];
        if(!mark.gameObject.activeSelf)mark.gameObject.SetActive(true);
        return mark;
    }
    static void HideRest(List<MapMark> pool,int count){
        for(int i=count;i<pool.Count;i++)if(pool[i].gameObject.activeSelf)pool[i].gameObject.SetActive(false);
    }
    void Rebuild(){
        int n=0;
        float r=range*.5f;
        for(int i=0;i<sites.Count;i++)Mark(fixedMarks,n++).Circle(sites[i],r,unit,false);
        for(int i=0;i<sites.Count;i++)for(int j=0;j<i;j++){
            if((sites[i]-sites[j]).sqrMagnitude>=range*range)continue;
            Mark(fixedMarks,n++).Lens(sites[i],sites[j],sites,r,unit);
        }
        Pairs=n-sites.Count;
        HideRest(fixedMarks,n);
        var last=Trial;Trial=null;
        ResetText();
        if(last.HasValue)Plan(last);
        foreach(var m in trialMarks)m.transform.SetAsLastSibling();
    }
    void ResetText(){
        title.text="Зон "+sites.Count+"    ·    Радиус "+range;
        summary.text="Пересечений на карте   "+Pairs;
        hint.text="F6  Путеводитель   ·   Shift  Флаг";
    }
    internal void Plan(Vector2? cursor){
        if(Trial==cursor)return;
        Trial=cursor;Conflicts=0;
        for(int j=0;j<Pairs;j++)fixedMarks[sites.Count+j].ClipForPlan(cursor);
        if(!cursor.HasValue){
            HideRest(trialMarks,0);ResetText();return;
        }
        var at=cursor.Value;
        int n=0;
        float nearest=float.PositiveInfinity;
        foreach(var p in sites){
            float d=(p-at).sqrMagnitude;
            nearest=Mathf.Min(d,nearest);
            if(d>=range*range)continue;
            Mark(trialMarks,n++).Lens(p,at,sites,range*.5f,unit);
        }
        Conflicts=n;
        Mark(trialMarks,Conflicts).Circle(at,range*.5f,unit,true);
        HideRest(trialMarks,Conflicts+1);
        title.text="Новый флаг    ·    Радиус "+range;
        summary.text=Conflicts==0?"Без пересечений":"Пересечений   "+Conflicts;
        hint.text=sites.Count>0?"До ближайшего   "+(2*Mathf.Sqrt(nearest)).ToString("0.0"):"Выберите место";
    }
    internal void Frame(bool shift,Vector2 screen){
        float scale=Mathf.Clamp(Screen.height/900f,.65f,2.4f);
        float k=scale/Mathf.Max(.01f,canvas.scaleFactor);
        if(!Mathf.Approximately(k,cardScale)){
            cardScale=k;Card.localScale=new Vector3(k,k,1);
            Card.anchoredPosition=new Vector2(18,-18)*k;
        }
        float width=k/Mathf.Max(.01f,Root.lossyScale.x/canvas.transform.lossyScale.x);
        if(!Mathf.Approximately(width,unit)){unit=width;Rebuild();}
        var camera=canvas.renderMode==RenderMode.ScreenSpaceOverlay?null:canvas.worldCamera;
        if(shift && RectTransformUtility.RectangleContainsScreenPoint(image,screen,camera) &&
           RectTransformUtility.ScreenPointToLocalPointInRectangle(Root,screen,camera,out var local))
            Plan(local);
        else Plan(null);
    }
}
}
