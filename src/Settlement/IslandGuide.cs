using System;
using System.Linq;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace Settlement {
// Use the game's map state so the player cannot issue world commands through the guide.
[HarmonyPatch(typeof(UIManager),"MapMove")]
internal static class GuidePan {
    static bool Prefix()=>Plugin.Saving?.Guide?.Active!=true;
}
[HarmonyPatch(typeof(UIManager),"MapScale")]
internal static class GuideZoom {
    static bool Prefix()=>Plugin.Saving?.Guide?.Active!=true;
}

internal sealed partial class Session {
    internal IslandGuide Guide;
    bool guideFailed,openedMap;
    internal void DropGuide(){
        Guide?.Dispose();Guide=null;openedMap=false;
    }
    internal void CloseGuide(){
        Guide?.Hide();
        bool close=openedMap;openedMap=false;
        if(close && M && M.uiMN && M.uiMN.mapCanvas && M.uiMN.mapCanvas.activeInHierarchy)
            M.uiMN.MapView(false);
    }
    internal void ToggleGuide(){
        if(Guide?.Active==true){CloseGuide();return;}
        if(guideFailed || !Ready() || !M.uiMN || !M.uiMN.mapCanvas || !M.uiMN.mapImage ||
           !M.uiMN.mapImage.sprite || !G.pMove || GameManager.nowEvent || M.buildMN.nowBuild ||
           G.tmpHouse!=0 || G.tmpStage!=0 || M.uiMN.settingMenu.activeInHierarchy ||
           (Window?.Root!=null && Window.Root.activeSelf) || G.pMove.NowInput())return;
        var ui=M.uiMN;
        openedMap=!ui.mapCanvas.activeInHierarchy;
        if(openedMap){
            if(!G.pMove.controllable || Time.timeScale<=0){openedMap=false;return;}
            ui.MapView(false);
            if(!ui.mapCanvas.activeInHierarchy){openedMap=false;return;}
        }
        if(Guide==null || !Guide.Root || Guide.Resized){
            Guide?.Dispose();Guide=new IslandGuide();
            Guide.Build(this);
        }
        Peek=false;HideZone();Navigation?.Hide();
        Atlas?.Visible(false);mapShown=false;
        Guide.Show();
    }
    internal bool DrawGuide(){
        if(guideFailed)return false;
        try{
            if(Guide?.Active==true){
                if(!Ready() || !M.uiMN || !M.uiMN.mapCanvas || !M.uiMN.mapCanvas.activeInHierarchy){
                    Guide.Hide();openedMap=false;return false;
                }
                if(Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.F6) ||
                   GameManager.nowEvent || M.uiMN.settingMenu.activeInHierarchy){
                    CloseGuide();return false;
                }
                if(Guide.Resized){
                    int page=Guide.Page,index=Guide.Index;bool pin=Guide.Pinned;
                    Guide.Dispose();Guide=new IslandGuide();Guide.Build(this);Guide.Show(page,index,pin);
                }
                Guide.Pointer(Input.mousePosition,Input.GetMouseButtonDown(0),Input.GetMouseButtonDown(1),
                    Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift));
                Guide.Track();
            }else if(Input.GetKeyDown(KeyCode.F6))ToggleGuide();
            return Guide?.Active==true;
        }catch(Exception ex){
            guideFailed=true;
            log("Guide disabled for this session. "+ex);
            try{CloseGuide();}catch(Exception err){log("Guide close failed. "+err);}
            DropGuide();return false;
        }
    }
}

internal sealed class GuideCircle : MaskableGraphic {
    internal Color32 Edge;
    internal float Stroke=2;
    protected override void OnPopulateMesh(VertexHelper v){
        v.Clear();var center=rectTransform.rect.center;
        float r=rectTransform.rect.width/2;
        v.AddVert(center,color,Vector2.zero);
        for(int i=0;i<=64;i++){
            float a=i*Mathf.PI/32;
            Vector2 dir=new Vector2(Mathf.Cos(a),Mathf.Sin(a));
            Vector2 p=center+dir*(r-Stroke);
            v.AddVert(p,color,Vector2.zero);
            v.AddVert(p,Edge,Vector2.zero);
            v.AddVert(center+dir*r,Edge,Vector2.zero);
            if(i==0)continue;
            int k=3*i;
            v.AddTriangle(0,k+1,k-2);
            v.AddTriangle(k-1,k+2,k);v.AddTriangle(k,k+2,k+3);
        }
    }
}

internal sealed class IslandGuide {
    static readonly Color32 ink=new Color32(12,27,32,255),slate=new Color32(21,42,48,255),
        line=new Color32(46,73,77,255),light=new Color32(244,241,221,255),
        mint=new Color32(123,234,198,255),gold=new Color32(255,200,110,255),
        faded=new Color32(165,194,191,255),picked=new Color32(41,79,78,255);
    static readonly Color32[] colors={gold,new Color32(147,204,255,255),mint};
    const float Size=800,Top=82,H=938,RowY=127,Pitch=29.7f;
    internal GameObject Root;
    internal RectTransform Frame;
    internal int Page,Index;
    internal bool Pinned;
    internal bool Active=>Root && Root.activeInHierarchy;
    internal bool Resized=>sw!=Screen.width || sh!=Screen.height;
    internal float Width,MapX;
    internal Vector2[] Marks;
    internal int Offers=>offers?.Length??0;
    internal bool Trading=>Offers>0 && Items[Index].Recipe=="@shop";
    internal TextMeshProUGUI Title,Recipe,Price,Info,Route,Finds;
    Session owner;
    int sw,sh;
    float listWidth,detailX,detailWidth,tabX,lastCheck;
    TMP_FontAsset font;
    TextMeshProUGUI category,goalTag,routeTag,findsTag,coords,distance,pinText,listName,craftTag,playerHint;
    RectTransform player,focus;
    internal RectTransform TargetMark;
    internal TextMeshProUGUI ClearText;
    Image clearButton;
    Image icon,previous,next;
    ItemData[] offers;
    int offerIndex;
    sealed class Slot {
        internal Image track,bar;
        internal TextMeshProUGUI label,number,code;
        internal GuideCircle pin;
        internal RectTransform stem;
    }
    readonly Slot[] tabs=new Slot[AtlasData.Tabs.Length],rows=new Slot[AtlasData.Pages.Max(p=>p.Length)];
    readonly int[] last=new int[AtlasData.Tabs.Length];
    Landmark[] Items=>AtlasData.Pages[Page];
    Color32 Accent=>colors[Page];
    static RectTransform Rect(Transform parent,string name,float x,float y,float w,float h){
        var obj=new GameObject(name,typeof(RectTransform));
        obj.layer=parent.gameObject.layer;
        var rt=(RectTransform)obj.transform;
        rt.SetParent(parent,false);
        rt.anchorMin=rt.anchorMax=rt.pivot=Vector2.up;
        rt.sizeDelta=new Vector2(w,h);rt.anchoredPosition=new Vector2(x,-y);
        return rt;
    }
    Image Box(float x,float y,float w,float h,Color32 color,Transform parent=null){
        var img=Rect(parent?parent:Frame,"Panel",x,y,w,h).gameObject.AddComponent<Image>();
        img.color=color;img.raycastTarget=false;return img;
    }
    TextMeshProUGUI Text(string value,float x,float y,float w,float h,float size,Color32 color,
                         TextAlignmentOptions align=TextAlignmentOptions.MidlineLeft,Transform parent=null,bool wrap=false){
        var t=Rect(parent?parent:Frame,"Label",x,y,w,h).gameObject.AddComponent<TextMeshProUGUI>();
        t.font=font;t.richText=false;t.raycastTarget=false;t.enableWordWrapping=wrap;
        t.enableAutoSizing=true;t.fontSize=size;t.fontSizeMax=size;t.fontSizeMin=Mathf.Min(14,size);
        t.alignment=align;t.overflowMode=TextOverflowModes.Ellipsis;t.color=color;t.text=value;
        return t;
    }
    GuideCircle Circle(Transform parent,float d,Color32 fill,Color32 edge,float stroke=2){
        var c=Rect(parent,"Mark",0,0,d,d).gameObject.AddComponent<GuideCircle>();
        c.raycastTarget=false;c.rectTransform.pivot=new Vector2(.5f,.5f);
        c.Edge=edge;c.Stroke=stroke;c.color=fill;return c;
    }
    internal void Build(Session s){
        owner=s;var ui=s.M.uiMN;
        font=ui.stageNameText?ui.stageNameText.font:ui.langDrop.captionText.font;
        sw=Screen.width;sh=Screen.height;
        Root=new GameObject("IslandGuide",typeof(RectTransform),typeof(Canvas),typeof(GraphicRaycaster),typeof(Image));
        Root.SetActive(false);Root.layer=ui.mapCanvas.layer;
        var canvas=Root.GetComponent<Canvas>();
        canvas.renderMode=RenderMode.ScreenSpaceOverlay;canvas.sortingOrder=24000;
        canvas.scaleFactor=Mathf.Min(sw/1520f,sh/960f);
        Root.GetComponent<Image>().color=new Color32(9,23,28,255);
        Width=Mathf.Clamp(sw/canvas.scaleFactor-38,1482,1840);
        Frame=Rect(Root.transform,"Guide",0,0,Width,H);
        Frame.anchorMin=Frame.anchorMax=Frame.pivot=new Vector2(.5f,.5f);
        Frame.anchoredPosition=Vector2.zero;
        listWidth=(Width-Size-32)*.406f;
        MapX=listWidth+16;detailX=MapX+Size+16;detailWidth=Width-detailX;
        tabX=MapX+94;
        Box(0,12,5,43,mint);
        Text("Путеводитель",19,4,226,56,32,light).fontStyle=FontStyles.Bold;
        Text("MAD ISLAND   /   0.6.1",273,10,tabX-285,45,16,faded);
        for(int i=0;i<tabs.Length;i++){
            float x=tabX+206*i;var t=tabs[i]=new Slot();
            t.track=Box(x,10,197,45,slate);
            t.bar=Box(x,51,197,4,colors[i]);
            t.label=Text(AtlasData.Tabs[i],x,10,197,45,21,light,TextAlignmentOptions.Center);
        }
        clearButton=Box(Width-372,10,182,45,slate);
        ClearText=Text("",Width-370,10,178,45,18,gold,TextAlignmentOptions.Center);
        Box(Width-180,10,180,45,slate);
        Text("F6    Закрыть",Width-180,10,180,45,19,mint,TextAlignmentOptions.Center);
        Box(0,67,Width,1,line);
        Box(0,Top,listWidth,Size,slate);
        listName=Text("",14,Top+3,listWidth-26,39,17,mint);
        Box(13,Top+40,listWidth-26,1,line);
        var map=Box(MapX,Top,Size,Size,new Color32(255,255,255,255));
        map.sprite=ui.mapImage.sprite;
        var layer=map.rectTransform;
        layer.gameObject.AddComponent<RectMask2D>();
        focus=Circle(layer,60,new Color32(255,191,88,42),new Color32(255,219,135,230),2.3f).rectTransform;
        Marks=new Vector2[rows.Length];
        for(int i=0;i<rows.Length;i++){
            var slot=rows[i]=new Slot();
            slot.track=Box(5,RowY+Pitch*i,listWidth-10,Pitch-1,slate);
            var p=slot.track.transform;
            slot.number=Text("",3,0,39,Pitch-1,17,mint,TextAlignmentOptions.Center,p);
            slot.label=Text("",47,0,listWidth-65,Pitch-1,18,light,TextAlignmentOptions.MidlineLeft,p);
            slot.stem=Box(0,0,2,2,ink,layer).rectTransform;slot.stem.pivot=new Vector2(0,.5f);
            slot.pin=Circle(layer,34,ink,light);
            slot.code=Text("",1,0,32,34,18,light,TextAlignmentOptions.Center,slot.pin.transform);
            slot.code.fontStyle=FontStyles.Bold;
        }
        player=Circle(layer,16,new Color32(29,233,244,255),ink,3).rectTransform;
        // Keep the position visible as a cyan ring when the hero stands directly on a marker.
        player.SetSiblingIndex(1);
        var mark=Circle(layer,54,new Color32(0,0,0,0),new Color32(255,122,78,255),4);
        TargetMark=mark.rectTransform;
        var dot=Circle(TargetMark,13,new Color32(255,122,78,255),ink,2);
        dot.rectTransform.anchoredPosition=new Vector2(27,-2);
        TargetMark.gameObject.SetActive(false);
        Details();
        var shops=owner.M.shop?owner.M.shop.shops:null;
        if(shops!=null && shops.Length>0 && shops[0]?.shopItems!=null){
            offers=shops[0].shopItems.Where(d=>d && d.GetComponent<CraftInfo>()?.shopTrade?.Length>0).ToArray();
            offerIndex=Mathf.Max(0,Array.FindIndex(offers,d=>d.name=="diamond_01"));
        }
        Box(0,899,Width,1,line);
        Text("Shift + ЛКМ   Поставить цель     ·     ЛКМ   Закрепить     ·     ПКМ   Открепить",0,904,MapX+Size-300,34,17,faded);
        playerHint=Text("",MapX+Size-290,904,290,34,17,new Color32(85,222,233,255),TextAlignmentOptions.MidlineRight);
        Text("По картам John8r9   /   LewdGameCorner",detailX,904,detailWidth,34,16,faded,TextAlignmentOptions.MidlineRight);
    }
    void Details(){
        float x=detailX+22,w=detailWidth-44;
        Box(detailX,Top,detailWidth,Size,slate);
        category=Text("",x,Top+12,w-115,30,16,mint);
        pinText=Text("",x+w-114,Top+12,114,30,15,gold,TextAlignmentOptions.MidlineRight);
        Title=Text("",x,Top+45,w,47,30,light);Title.fontStyle=FontStyles.Bold;
        coords=Text("",x,Top+96,w*.54f,30,17,faded);
        distance=Text("",x+w*.54f,Top+96,w*.46f,30,17,faded,TextAlignmentOptions.MidlineRight);
        Box(x,Top+137,w,1,line);
        goalTag=Text("",x,Top+146,w,28,16,mint);
        Info=Text("",x,Top+179,w,91,20,light,TextAlignmentOptions.TopLeft,null,true);
        routeTag=Text("",x,Top+280,w,28,16,mint);
        Route=Text("",x,Top+313,w,115,20,light,TextAlignmentOptions.TopLeft,null,true);
        findsTag=Text("",x,Top+438,w,28,16,mint);
        Finds=Text("",x,Top+471,w,116,20,light,TextAlignmentOptions.TopLeft,null,true);
        Box(x-6,Top+605,w+12,177,ink);
        craftTag=Text("",x+12,Top+615,w-22,25,16,gold);
        previous=Box(x+w-100,Top+609,46,34,picked);
        next=Box(x+w-48,Top+609,46,34,picked);
        Text("<",0,0,46,34,23,mint,TextAlignmentOptions.Center,previous.transform);
        Text(">",0,0,46,34,23,mint,TextAlignmentOptions.Center,next.transform);
        icon=Box(x+12,Top+649,42,42,new Color32(255,255,255,255));icon.preserveAspect=true;
        Recipe=Text("",x+66,Top+645,w-74,46,21,light);
        Price=Text("",x+12,Top+700,w-24,72,18,light,TextAlignmentOptions.TopLeft,null,true);
    }
    internal void Show(int page=-1,int index=-1,bool pin=false){
        Root.SetActive(true);
        Switch(page<0?Page:page,index);
        Lock(pin);RefreshDestination();
    }
    void RefreshDestination(){
        var dest=owner.Goal;
        bool set=dest!=null;
        TargetMark.gameObject.SetActive(set);
        if(set)TargetMark.anchoredPosition=Spot(Map(dest.At));
        ClearText.text=set?"Снять цель":"Shift + ЛКМ   Цель";
        clearButton.color=set?picked:slate;
    }
    void SetDestination(Vector2 p){
        int hit=Hit(p);
        Vector2 pos=p-new Vector2(MapX,Top);
        bool row=p.x>0 && p.x<listWidth;
        if(hit>=0 && (row || Bearing.Snap(pos.x-Marks[hit].x,pos.y-Marks[hit].y))){
            Select(hit);Lock(true);
            owner.Goal=new Destination(Items[hit].At,Items[hit]);
        }else if(Bearing.OnMap(pos.x,pos.y,Size)){
            owner.Goal=new Destination(new Vector2(Bearing.WorldX(pos.x,Size),Bearing.WorldZ(pos.y,Size)));
            Lock(false);
        }
        RefreshDestination();
    }
    internal void Hide(){if(Root)Root.SetActive(false);}
    internal void Dispose(){Hide();if(Root)Object.Destroy(Root);}
    static Vector2 Map(Vector2 xz)=>new Vector2((500+xz.x)*.8f,(500-xz.y)*.8f);
    static Vector2 Spot(Vector2 position)=>new Vector2(position.x,-position.y);
    // Leave a fine leader to the real position if labels touch in the eastern quest chain.
    Vector2 Space(int i,Vector2 point){
        for(int ring=0;ring<6;ring++){
            for(int j=0;j<(ring==0?1:16);j++){
                var a=(j-4)*Mathf.PI/8;
                var p=point+new Vector2(Mathf.Cos(a),Mathf.Sin(a))*(ring*14);
                p.x=Mathf.Clamp(p.x,19,Size-19);p.y=Mathf.Clamp(p.y,19,Size-19);
                int k=0;
                while(k<i && (Marks[k]-p).sqrMagnitude>37*37)k++;
                if(k==i)return p;
            }
        }
        return point;
    }
    void Switch(int page,int index=-1){
        Page=page;Index=-1;Lock(false);
        for(int i=0;i<tabs.Length;i++){
            tabs[i].bar.gameObject.SetActive(i==Page);
            tabs[i].track.color=i==Page?picked:slate;
            tabs[i].label.color=i==Page?Accent:light;
        }
        listName.color=goalTag.color=routeTag.color=findsTag.color=category.color=Accent;
        listName.text=(page==0?"МЕСТА И БОССЫ":page==1?"СЮЖЕТНЫЕ ВЕТКИ":"ГДЕ ИСКАТЬ")+"    /    "+Items.Length;
        goalTag.text=page==0?"ЗАЧЕМ ИДТИ":page==1?"ГЕРОЙ И УСЛОВИЯ":"ЧТО СОБИРАТЬ";
        routeTag.text=page==0?"КАК ДОБРАТЬСЯ":page==1?"ЧТО ДЕЛАТЬ":"ГДЕ И КАК ДОБЫТЬ";
        findsTag.text=page==0?"НАХОДКИ И СОВЕТЫ":page==1?"ПОСЛЕДСТВИЯ И ПОДСКАЗКИ":"КУДА ПРИГОДИТСЯ";
        for(int i=0;i<rows.Length;i++){
            var r=rows[i];bool visible=i<Items.Length;
            r.track.gameObject.SetActive(visible);r.pin.gameObject.SetActive(visible);
            r.stem.gameObject.SetActive(false);
            if(!visible)continue;
            var item=Items[i];var pos=Map(item.At);
            Marks[i]=Space(i,pos);
            r.label.text=item.Name;r.number.text=r.code.text=item.Code;
            r.pin.rectTransform.anchoredPosition=Spot(Marks[i]);
            var v=Spot(Marks[i]-pos);
            if(v.magnitude>17){
                r.stem.gameObject.SetActive(true);r.stem.anchoredPosition=Spot(pos);
                r.stem.sizeDelta=new Vector2(v.magnitude-15,3);
                r.stem.localRotation=Quaternion.Euler(0,0,Mathf.Atan2(v.y,v.x)*Mathf.Rad2Deg);
            }
            Highlight(i,false);
        }
        Select(index<0?last[Page]:index);
    }
    void Highlight(int i,bool selected){
        var r=rows[i];
        r.track.color=selected?picked:slate;
        r.label.color=selected?Accent:light;r.number.color=Accent;
        r.pin.Edge=selected?light:Accent;r.pin.color=selected?picked:ink;r.pin.SetVerticesDirty();
        r.code.color=selected?light:Accent;
    }
    void Select(int i){
        if(i==Index)return;
        if(Index>=0)Highlight(Index,false);
        Index=last[Page]=i;
        Highlight(Index,true);
        var item=Items[Index];
        Title.text=item.Name;
        category.text=item.Code+"    /    "+(item.Approximate?"РАЙОН ПОИСКА":"ОРИЕНТИР");
        coords.text=(item.Approximate?"около   ":"X / Z     ")+(int)item.At.x+"  /  "+(int)item.At.y;
        Info.text=item.Goal;Route.text=item.Route;Finds.text=item.Finds;
        var size=Mathf.Max(48,item.Radius*1.6f);
        focus.sizeDelta=new Vector2(size,size);
        focus.anchoredPosition=Spot(Map(item.At));
        ShowRecipe(item.Recipe);
        lastCheck=0;Track();
    }
    internal void Track(){
        if(!Active || Time.unscaledTime<lastCheck)return;
        lastCheck=Time.unscaledTime+.25f;
        var p=owner.G.player.transform.position;
        var here=new Vector2(p.x,p.z);
        var point=Map(here);player.anchoredPosition=Spot(point);
        bool overlaps=false;
        for(int i=0;i<Items.Length;i++)if((point-Marks[i]).sqrMagnitude<21*21){overlaps=true;break;}
        float diameter=overlaps?44:16;
        if(player.sizeDelta.x!=diameter){
            player.sizeDelta=new Vector2(diameter,diameter);
            var dot=player.GetComponent<GuideCircle>();
            var cyan=new Color32(29,233,244,255);
            dot.Edge=overlaps?cyan:ink;dot.color=overlaps?new Color32(29,233,244,84):cyan;
            dot.SetVerticesDirty();
        }
        playerHint.text="Вы здесь    "+Mathf.RoundToInt(p.x)+"  /  "+Mathf.RoundToInt(p.z);
        distance.text=Mathf.RoundToInt((here-Items[Index].At).magnitude)+" ед. по прямой";
    }
    static string Bench(int id){
        switch(id){
            case 0:return "ВРУЧНУЮ";
            case 2:return "ДЕРЕВЯННЫЙ ВЕРСТАК";
            case 3:return "ЖЕЛЕЗНЫЙ ВЕРСТАК";
            case 4:return "ПЛАВИЛЬНАЯ ПЕЧЬ";
            case 6:return "ПАУЧИЙ ВЕРСТАК";
            case 7:return "ВЕРСТАК МУЖЧИНЫ";
            case 8:return "ВЕРСТАК ИЗ РАСТЕНИЙ";
            case 12:return "ПОЖИЛАЯ ЖИТЕЛЬНИЦА";
            case 16:return "ВЕРСТАК КЭССИ";
            case 19:return "КУХОННЫЙ СТОЛ";
            case 26:return "ВЕРСТАК ХАОСА";
            default:return "МАТЕРИАЛЫ";
        }
    }
    void ShowRecipe(string key){
        craftTag.text="РЕЦЕПТ";Recipe.text="Данные недоступны";Price.text="";icon.enabled=false;
        previous.gameObject.SetActive(Trading);next.gameObject.SetActive(Trading);
        if(key=="@shop"){
            if(Trading)ShowOffer(0);
            return;
        }
        var data=owner.M.craftMN?owner.M.craftMN.craftData:null;
        if(data==null)return;
        for(int i=0;i<data.Length;i++){
            var cat=data[i];if(cat?.craftInfo==null)continue;
            var r=cat.craftInfo.FirstOrDefault(c=>c && c.name==key);
            if(!r || r.required==null)continue;
            var d=r.GetComponent<ItemData>();if(!d)continue;
            craftTag.text="КРАФТ    /    "+Bench(i);
            Display(d,r.required);
            return;
        }
    }
    void ShowOffer(int step){
        offerIndex=(offerIndex+step+Offers)%Offers;
        var d=offers[offerIndex];
        craftTag.text="ОБМЕН    /    "+(offerIndex+1)+" из "+Offers;
        Display(d,d.GetComponent<CraftInfo>().shopTrade);
    }
    void Display(ItemData d,CraftInfo.Required[] cost){
        icon.sprite=d.itemSprite;icon.enabled=icon.sprite!=null;
        Recipe.text=d.GetItemName();
        Price.text=string.Join("   ·   ",cost.Where(m=>m!=null && m.itemData)
            .Select(m=>m.itemData.GetItemName()+" × "+m.count));
    }
    void Lock(bool value){
        Pinned=value;pinText.text=value?"Закреплено":"";
    }
    int Hit(Vector2 p){
        if(p.x>0 && p.x<listWidth && p.y>=RowY){
            int k=(int)((p.y-RowY)/Pitch);
            if(k<Items.Length)return k;
        }
        p-=new Vector2(MapX,Top);
        if(p.x<0 || p.y<0 || p.x>Size || p.y>Size)return -1;
        int found=-1;float best=float.PositiveInfinity;
        for(int i=0;i<Items.Length;i++){
            float pin=(Marks[i]-p).sqrMagnitude;
            if(pin<=17*17)return i;
            float dist=(Map(Items[i].At)-p).sqrMagnitude;
            float r=Mathf.Max(24,Items[i].Radius*.8f);
            if(dist<r*r && dist<best){found=i;best=dist;}
        }
        return found;
    }
    internal void Pointer(Vector2 screen,bool click,bool right,bool shift=false){
        if(!Active || !RectTransformUtility.ScreenPointToLocalPointInRectangle(Frame,screen,null,out var local))return;
        var p=new Vector2(local.x+Width*.5f,H*.5f-local.y);
        if(right){Lock(false);return;}
        if(click && p.y>=10 && p.y<=55){
            if(p.x>=Width-372 && p.x<=Width-190){
                if(owner.Goal!=null){owner.Goal=null;RefreshDestination();}
                return;
            }
            if(p.x>=Width-180 && p.x<=Width){owner.CloseGuide();return;}
            for(int i=0;i<tabs.Length;i++)
                if(p.x>=tabX+206*i && p.x<=tabX+206*i+197){Switch(i);return;}
        }
        if(click && shift){SetDestination(p);return;}
        if(Trading){
            int step=0;
            if(click && RectTransformUtility.RectangleContainsScreenPoint(previous.rectTransform,screen))step=-1;
            if(click && RectTransformUtility.RectangleContainsScreenPoint(next.rectTransform,screen))step=1;
            if(!click && Input.mouseScrollDelta.y!=0)step=Input.mouseScrollDelta.y<0?1:-1;
            if(step!=0){ShowOffer(step);return;}
        }
        if(Pinned && !click)return;
        int hit=Hit(p);if(hit<0)return;
        bool pin=click && (!Pinned || Index!=hit);
        Select(hit);
        if(click)Lock(pin);
    }
}
}
