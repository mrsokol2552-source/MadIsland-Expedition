using System;
using System.Linq;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Settlement {
internal sealed class FlagClick : MonoBehaviour, IPointerClickHandler {
    internal int Id;
    public void OnPointerClick(PointerEventData e){
        if(e.button!=PointerEventData.InputButton.Right)return;
        var session=Plugin.Current;
        if(session!=null && session.M.uiMN.mapCanvas.activeInHierarchy && session.OpenFlag(Id,true))e.Use();
    }
}
[HarmonyPatch(typeof(GameManager),nameof(GameManager.IsRightClick))]
internal static class WorldClick {
    static bool Prefix(GameManager __instance,GameManager.ClickType type,ref bool __result){
        if(type!=GameManager.ClickType.Down || !Input.GetMouseButtonDown(1) || __instance.OnUI)return true;
        var s=Plugin.Current;
        if(s==null || __instance!=s.G || s.M.uiMN.mapCanvas.activeInHierarchy || s.M.buildMN.nowBuild ||
           s.G.pMove==null || !s.G.pMove.controllable || Camera.main==null || Input.GetKey(KeyCode.LeftControl))return true;
        var cam=Camera.main;
        if(!Physics.Raycast(cam.ScreenPointToRay(Input.mousePosition),out var hit,100,s.G.pMove.movableLayer))return true;
        if(!s.WorldFlag(hit.collider.gameObject))return true;
        __result=false;return false;
    }
}
internal sealed partial class Session {
    internal FlagWindow Window;
    internal int MenuRange=>opt.Radius;
    bool menuFailed;
    internal bool WorldFlag(GameObject target){
        if(target==null || G.tmpStage!=0 || G.tmpHouse!=0)return false;
        var sp=target.GetComponentInParent<NPCSpawner>();
        if(sp==null || !Near(G.player.transform.position,sp.transform.position,8f))return false;
        return OpenFlag(sp.GetInstanceID(),false);
    }
    internal bool OpenFlag(int id,bool onMap){
        if(menuFailed || !Ready())return false;
        try{
            var p=Inspect(id);
            if(p==null)return false;
            if(Window==null || Window.Root==null)Window=new FlagWindow(this);
            Peek=false;
            Window.Open(p,onMap);
            return true;
        }catch(Exception ex){MenuError(ex);return false;}
    }
    internal void MenuError(Exception ex){
        menuFailed=true;
        if(Window?.Root!=null)Window.Root.SetActive(false);
        log("Flag interface unavailable. "+ex);
    }
    internal void BindFlags(){
        if(menuFailed || M.uiMN==null)return;
        try{
            void Bind(GameObject icon,int id){
                if(icon==null)return;
                if(!icon.TryGetComponent<FlagClick>(out var click))click=icon.AddComponent<FlagClick>();
                click.Id=id;
            }
            var ui=M.uiMN;
            Bind(ui.travelPointBaseObj,BaseId);
            if(ui.travelPoint!=null)foreach(var sp in ui.travelPoint)if(sp!=null && sp.stageID<=0)Bind(sp.travelIcon,sp.GetInstanceID());
            Window?.Refresh();
        }catch(Exception ex){MenuError(ex);}
    }
}
internal sealed class FlagWindow {
    readonly Session s;
    internal readonly GameObject Root;
    readonly TMP_FontAsset font;
    readonly RectTransform box;
    readonly TextMeshProUGUI name,coords,population,reserve,detail,message,qty,facilities,level,smelt,status,school;
    readonly Button down,up,prevHouse,nextHouse;
    readonly Button[] houseButtons=new Button[Session.HouseRoles.Length];
    readonly TextMeshProUGUI houseInfo,houseUse;
    ItemInfo selected;
    readonly Button send,receive,clear,decrease,increase;
    int id,amount=1;
    internal int? WorldId=>!map && Root && Root.activeSelf?id:(int?)null;
    bool map;
    string note="";
    static Color ColorOf(int hex)=>new Color32((byte)(hex>>16),(byte)(hex>>8),(byte)hex,255);
    static RectTransform Rect(Transform parent,string key,float x,float y,float w,float h){
        var rect=(RectTransform)new GameObject(key,typeof(RectTransform)).transform;
        rect.SetParent(parent,false);
        rect.anchorMin=rect.anchorMax=rect.pivot=new Vector2(0,1);
        rect.anchoredPosition=new Vector2(x,-y);
        rect.sizeDelta=new Vector2(w,h);
        return rect;
    }
    TextMeshProUGUI Label(RectTransform parent,string key,string value,float x,float y,float w,float h,int size,int color=0xf4f4e9,bool center=false){
        var text=Rect(parent,key,x,y,w,h).gameObject.AddComponent<TextMeshProUGUI>();
        text.font=font;text.text=value;text.fontSize=size;text.richText=false;
        text.color=ColorOf(color);text.raycastTarget=false;
        text.alignment=center?TextAlignmentOptions.Center:TextAlignmentOptions.MidlineLeft;
        text.enableAutoSizing=true;text.fontSizeMax=size;text.fontSizeMin=Math.Min(15,size);
        text.overflowMode=TextOverflowModes.Ellipsis;
        return text;
    }
    Button ActionButton(string key,string title,float x,float y,float w,float h,int color,Action run){
        var r=Rect(box,key,x,y,w,h);
        var image=r.gameObject.AddComponent<Image>();
        image.color=ColorOf(color);
        var b=r.gameObject.AddComponent<Button>();
        b.targetGraphic=image;
        var nav=b.navigation;nav.mode=Navigation.Mode.None;b.navigation=nav;
        var colors=b.colors;colors.highlightedColor=new Color(1.25f,1.25f,1.25f,1);
        colors.disabledColor=new Color(.55f,.55f,.55f,.48f);b.colors=colors;
        Label(r,"Title",title,3,0,w-6,h,18,0xffffff,true);
        b.onClick.AddListener(()=>{
            try{
                if(Root==null || !Root.activeInHierarchy || Plugin.Current!=s || !b.interactable)return;
                run();Refresh();
            }catch(Exception ex){s.MenuError(ex);}
        });
        return b;
    }
    internal FlagWindow(Session session){
        s=session;
        var ui=s.M.uiMN;
        font=ui.stageNameText!=null?ui.stageNameText.font:ui.langDrop.captionText.font;
        if(font==null)throw new InvalidOperationException("Missing game font");
        Root=new GameObject("SettlementFlags",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster));
        Root.SetActive(false);
        var canvas=Root.GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceOverlay;canvas.sortingOrder=22000;
        var scaler=Root.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution=new Vector2(1600,900);scaler.matchWidthOrHeight=.95f;
        box=Rect(Root.transform,"Panel",0,0,408,716);
        box.anchorMin=box.anchorMax=box.pivot=new Vector2(1,.5f);box.anchoredPosition=new Vector2(-24,0);
        box.gameObject.AddComponent<Image>().color=new Color32(21,32,36,249);
        Rect(box,"Accent",0,0,4,716).gameObject.AddComponent<Image>().color=ColorOf(0x7dd3b6);
        name=Label(box,"Flag","",20,11,312,32,24);
        coords=Label(box,"Position","",20,40,360,30,15,0xaec7c8);
        ActionButton("Close","X",352,14,38,36,0x3a4a51,()=>Root.SetActive(false));
        population=Label(box,"Population","",20,73,222,33,23);
        reserve=Label(box,"Reserve","",243,73,150,33,22,0x8fe2c5);
        detail=Label(box,"Available","",20,104,369,27,16,0xbcd0d2);
        facilities=Label(box,"Facilities","",20,130,370,28,16);
        Label(box,"Size","Группа",20,166,84,36,18);
        decrease=ActionButton("Less","-",110,166,39,36,0x3a4a51,()=>{amount--;note="";});
        qty=Label(box,"Qty","",149,166,48,36,20,0xffffff,true);
        increase=ActionButton("More","+",197,166,39,36,0x3a4a51,()=>{amount++;note="";});
        ActionButton("One","1 чел.",247,166,66,36,0x3a4a51,()=>{amount=1;note="";});
        ActionButton("Four","4 чел.",322,166,68,36,0x3a4a51,()=>{amount=4;note="";});
        send=ActionButton("Send","-  В резерв",20,214,179,44,0x745130,()=>note=s.Reserve(id,amount));
        receive=ActionButton("Receive","+  Поселить",211,214,179,44,0x176451,()=>note=s.Settle(id,amount));
        clear=ActionButton("Cancel","Снять весь резерв",20,269,370,34,0x39484e,()=>{s.CancelBookings();note="Все остались на своих местах.";});
        message=Label(box,"Notice","",20,308,370,80,16,0xbcd0d2);
        message.enableWordWrapping=true;
        Rect(box,"Separator",20,387,370,1).gameObject.AddComponent<Image>().color=ColorOf(0x426057);
        Label(box,"Arms","Вооружение",20,397,142,36,19,0x91e2c8);
        down=ActionButton("TierDown","–",169,397,36,36,0x3a4a51,()=>Change(-1));
        up=ActionButton("TierUp","+",354,397,36,36,0x3a4a51,()=>Change(1));
        level=Label(box,"Tier","",205,397,149,36,18,0xffe4a6,true);
        var forge=ActionButton("Smelt","",20,444,370,37,0x235348,()=>Change(0));
        smelt=forge.transform.Find("Title").GetComponent<TextMeshProUGUI>();
        var lesson=ActionButton("Teach","",20,490,370,37,0x3b515e,()=>note=s.Teach(id));
        school=lesson.transform.Find("Title").GetComponent<TextMeshProUGUI>();
        status=Label(box,"Production","",20,535,372,54,15,0xbcd0d2);
        status.enableWordWrapping=true;
        Rect(box,"HomesLine",20,596,370,1).gameObject.AddComponent<Image>().color=ColorOf(0x426057);
        prevHouse=ActionButton("PrevHouse","<",20,607,35,35,0x3a4a51,()=>SelectHouse(-1));
        nextHouse=ActionButton("NextHouse",">",355,607,35,35,0x3a4a51,()=>SelectHouse(1));
        houseInfo=Label(box,"SelectedHouse","",57,605,296,36,17,0xf3ede0,true);
        houseUse=Label(box,"RoleInfo","",20,641,370,24,15,0x91e2c8,true);
        for(int i=0;i<houseButtons.Length;i++){
            int k=Session.HouseRoles[i];
            houseButtons[i]=ActionButton("Role"+k,Session.HouseTitle(k),20+126*i,668,118,35,0x354a53,()=>note=s.SetRole(s.Inspect(id),selected,k));
        }
    }
    void SelectHouse(int direction){
        var p=s.Inspect(id);if(p==null)return;
        var homes=s.LocalHomes(p);
        if(homes.Count==0)return;
        selected=homes[(Math.Max(0,homes.IndexOf(selected))+homes.Count+direction)%homes.Count];
        note="";
    }
    void DrawHomes(Flag p,bool canChange){
        var homes=s.LocalHomes(p);
        if(!selected || !homes.Contains(selected))selected=homes.OrderBy(h=>(h.transform.position-(map?p.Pos:s.G.player.transform.position)).sqrMagnitude).FirstOrDefault();
        prevHouse.interactable=nextHouse.interactable=homes.Count>1;
        int role=selected?s.HouseUse(selected):-1;
        if(!selected){
            houseInfo.text="Нет домов возле флага";
            houseUse.text="Постройте дом в радиусе "+s.MenuRange;
        }else{
            Vector3 pos=selected.transform.position;
            houseInfo.text="Дом "+(homes.IndexOf(selected)+1)+"/"+homes.Count+"     "+Mathf.RoundToInt(pos.x)+" / "+Mathf.RoundToInt(pos.z);
            int dist=Mathf.RoundToInt(Vector3.Distance(pos,map?p.Pos:s.G.player.transform.position));
            houseUse.text=(role==1?"Склад излишков":Session.HouseTitle(role))+"     ·     "+dist+(map?" от флага":" от героя");
        }
        for(int i=0;i<houseButtons.Length;i++){
            var b=houseButtons[i];b.interactable=selected && canChange && !SaveManager.nowSaving;
            b.targetGraphic.color=ColorOf(Session.HouseRoles[i]==role?0x15715e:0x354a53);
        }
    }
    void Change(int direction){
        var p=s.Inspect(id);
        if(p==null || SaveManager.nowSaving)return;
        var o=s.Policy(p);
        if(direction==0)o.Stock=!o.Stock;
        else o.Level=Mathf.Clamp(o.Level+direction,0,4);
        o.Report="";
        note=o.Level>=3?"Разрешён расход редких материалов. Сохраните игру, чтобы запомнить выбор.":"Настройки этого флага сохранятся с игрой.";
    }
    internal void Open(Flag flag,bool onMap){
        map=onMap;id=flag.Id;note="";selected=null;
        Root.SetActive(true);
        Draw(flag);
    }
    internal void Refresh(){
        if(Root==null || !Root.activeSelf)return;
        if(!s.Ready() || map!=s.M.uiMN.mapCanvas.activeInHierarchy){Root.SetActive(false);return;}
        var p=s.Inspect(id);
        if(p==null){Root.SetActive(false);return;}
        if(!map && Vector3.Distance(p.Pos,s.G.player.transform.position)>s.MenuRange){
            Root.SetActive(false);s.Peek=true;return;
        }
        Draw(p);
    }
    void Draw(Flag p){
        var blocked=s.BlockedReason();
        DrawHomes(p,blocked=="");
        var o=s.Policy(p);
        level.text=Session.RankName(o.Level);
        down.interactable=o.Level>0;up.interactable=o.Level<4;
        smelt.text=o.Stock?"Печь · запас до "+s.TargetIngots+" слитков":o.Level>=2?"Печь · только для оружия":"Печь · запас выключен";
        int eligible=p.People.Count(s.CanArm);
        school.text="Провести занятие   ·   Обучено "+p.People.Count(c=>s.CanArm(c) && s.Learned(c))+"/"+eligible;
        status.text="Вооружены   "+p.People.Count(c=>s.CanArm(c) && s.WeaponInUse(c) is ItemSlot w && (w.toolType==ItemData.ToolType.Weapon || w.toolType==ItemData.ToolType.Stun || w.toolType==ItemData.ToolType.Knife || w.toolType==ItemData.ToolType.Bow))+"/"+eligible+"      Со щитом   "+p.People.Count(c=>s.CanArm(c) && s.Guard(c)>0)+"\n"+
            (o.Report!=""?o.Report:o.Level>=3?"Разрешены редкие материалы":o.Stock?"Печь и сундук рядом с флагом":"Назначение дома выбирается ниже");
        name.text=p.Name;coords.text="Радиус "+s.MenuRange+"     ·     Флаг  "+Mathf.RoundToInt(p.Pos.x)+" / "+Mathf.RoundToInt(p.Pos.z);
        population.text="Жители   "+(p.Leaving==0?p.People.Count.ToString():p.People.Count+" → "+p.Remaining);
        reserve.text="Резерв   "+p.InReserve;
        detail.text="Можно отправить "+p.Available.Count+"     Можно принять "+p.Incoming;
        facilities.text=p.Food&&p.Water?"Рядом есть колодец и хранилище еды":
            p.Food?"Нет колодца рядом":p.Water?"Нет хранилища еды рядом":"Нет колодца и хранилища еды рядом";
        facilities.color=ColorOf(p.Food&&p.Water?0x90d8ba:0xf2c27b);
        qty.text=amount.ToString();decrease.interactable=amount>1;increase.interactable=amount<12;
        send.interactable=blocked=="" && p.Available.Count>=amount;
        receive.interactable=blocked=="" && p.Incoming>=amount;
        clear.interactable=p.InReserve>0;
        message.text=blocked!=""?blocked:note!=""?note:p.InReserve==0?
            "Добавьте жителей в резерв.\nПКМ по другому флагу на карте — переезд.":
            "До переезда жители работают дома. При загрузке игры резерв снимается.";
    }
}
}
