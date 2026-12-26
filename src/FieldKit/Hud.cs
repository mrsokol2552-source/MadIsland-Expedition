using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using TMPro;
using Object=UnityEngine.Object;
namespace FieldKit {
internal sealed partial class Hud {
    readonly Play s;
    internal readonly GameObject Root;
    readonly Canvas canvas;
    readonly TMP_FontAsset font;
    static Sprite shape;
    const int Ink=0x162725,Deep=0x0c191a,Gold=0xffd28b,Cream=0xfff4db,Quiet=0xc8d7cd,Green=0x94dbb5;
    static Color32 C(int rgb,byte alpha=255)=>new Color32((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb,alpha);
    static Sprite Shape {
        get{
            if(shape)return shape;
            const int n=24;
            var tex=new Texture2D(n,n,TextureFormat.RGBA32,false){name="FieldKit corners",wrapMode=TextureWrapMode.Clamp,hideFlags=HideFlags.HideAndDontSave};
            for(int y=0;y<n;y++)for(int x=0;x<n;x++){
                float a=Mathf.Max(0,Mathf.Abs(x-11.5f)-4),b=Mathf.Max(0,Mathf.Abs(y-11.5f)-4);
                tex.SetPixel(x,y,new Color(1,1,1,Mathf.Clamp01(8-Mathf.Sqrt(a*a+b*b))));
            }
            tex.Apply(false,true);
            shape=Sprite.Create(tex,new Rect(0,0,n,n),new Vector2(.5f,.5f),100,0,SpriteMeshType.FullRect,Vector4.one*9);
            shape.hideFlags=HideFlags.HideAndDontSave;
            return shape;
        }
    }
    static RectTransform Rect(Transform parent,string name,float x,float y,float w,float h){
        var r=(RectTransform)new GameObject(name,typeof(RectTransform)).transform;
        r.SetParent(parent,false);
        r.anchorMin=r.anchorMax=r.pivot=new Vector2(0,1);
        r.sizeDelta=new Vector2(w,h);r.anchoredPosition=new Vector2(x,-y);
        return r;
    }
    internal static RectTransform Box(Transform parent,string name,float x,float y,float w,float h,int color,byte alpha=245,float radius=7){
        var r=Rect(parent,name,x,y,w,h);
        var im=r.gameObject.AddComponent<Image>();
        im.raycastTarget=false;im.color=C(color,alpha);
        if(radius>0){im.sprite=Shape;im.type=Image.Type.Sliced;im.pixelsPerUnitMultiplier=7f/radius;}
        return r;
    }
    internal TextMeshProUGUI Text(Transform parent,string name,string value,float x,float y,float w,float h,float size,int color=Cream,bool center=false){
        var r=Rect(parent,name,x,y,w,h);
        var t=r.gameObject.AddComponent<TextMeshProUGUI>();
        t.font=font;t.text=value;t.color=C(color);t.richText=false;t.raycastTarget=false;
        t.alignment=center?TextAlignmentOptions.Center:TextAlignmentOptions.MidlineLeft;
        t.enableWordWrapping=false;t.fontSize=size;t.enableAutoSizing=true;t.fontSizeMax=size;t.fontSizeMin=Mathf.Min(size,11);
        t.overflowMode=TextOverflowModes.Ellipsis;
        return t;
    }
    static void Toggle(Component c,bool on){if(c.gameObject.activeSelf!=on)c.gameObject.SetActive(on);}
    internal static void Position(RectTransform panel,float x,float top){
        panel.anchoredPosition=new Vector2(x,-top);
    }
    internal float Scale=>canvas.scaleFactor;
    internal float W=>Screen.width/Scale;
    internal float H=>Screen.height/Scale;
    class Badge {
        internal RectTransform target,box;
        internal TextMeshProUGUI label;
        internal bool menu;
        internal string action;
        internal Button button;
        internal KeyCode key;
    }
    readonly List<Badge> badges=new List<Badge>();
    readonly Vector3[] world=new Vector3[4];
    readonly RectTransform bar,prompt,guide,time;
    readonly TextMeshProUGUI heading,clock;
    readonly TextMeshProUGUI day;
    readonly Dictionary<string,Button> buttons=new Dictionary<string,Button>();
    Badge food,water;
    float next;
    readonly RectTransform[] cells=new RectTransform[5],caps=new RectTransform[5];
    readonly TextMeshProUGUI[] keys=new TextMeshProUGUI[5],actions=new TextMeshProUGUI[5];
    readonly RectTransform[] mouse=new RectTransform[5];
    readonly Image[] left=new Image[5],right=new Image[5];
    internal Hud(Play play){
        s=play;font=s.U.stageNameText.font;
        Root=new GameObject("FieldKit",typeof(RectTransform),typeof(Canvas));
        canvas=Root.GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceOverlay;canvas.sortingOrder=17100;
        bar=Rect(Root.transform,"Shortcuts",0,0,0,0);
        var main=s.U.mainCanvasGrp.transform;
        foreach(var b in main.GetComponentsInChildren<Button>(true)){
            if(b.transform.parent==main || b.transform.parent.name=="MenuPanel")buttons[b.name]=b;
        }
        for(int k=0;k<9;k++)if(s.I.itemSlot[k])Add(s.I.itemSlot[k].transform,(k+1).ToString(),16,false);
        ButtonKey("BackpackButton","I","Рюкзак",KeyCode.I);
        ButtonKey("EquipButton","K","Экипировка",KeyCode.K,true);
        ButtonKey("StatusButton","C","Характеристики",KeyCode.C,true);
        ButtonKey("MapButton","M","Карта",KeyCode.M);
        ButtonKey("QuestButton","J","Задания",KeyCode.J,true);
        ButtonKey("ToggleRunButton","X","Автобег",KeyCode.X);
        ButtonKey("SettingButton","Tab","Меню",KeyCode.Tab);
        ButtonKey("CraftButton","B","Создание предметов",KeyCode.B,true);
        ButtonKey("CollectionButton","V","Коллекция",KeyCode.V,true);
        ButtonKey("FriendButton","N","Жители",KeyCode.N,true);
        food=Add(s.G.foodImage.transform,"",36,false);water=Add(s.G.waterImage.transform,"",36,false);
        day=s.G.dayImage.transform.parent.Find("dayCount")?.GetComponent<TextMeshProUGUI>();
        time=Box(bar,"Clock",0,0,69,28,Ink,230);
        clock=Text(time,"Time","",0,0,69,28,16,Gold,true);
        if(s.Config.Menu)StyleMenu();
        prompt=Box(Root.transform,"Hint",HintLayout.Left,0,208,156,Deep,HintLayout.Opacity,8);
        heading=Text(prompt,"Target","",HintLayout.Padding,7,188,HintLayout.Header,16,Gold);
        for(int i=0;i<cells.Length;i++){
            var r=cells[i]=Rect(prompt,"Action"+i,0,0,100,HintLayout.Row);
            var key=caps[i]=Box(r,"Key",0,3,36,28,0x354844,210,5);
            keys[i]=Text(key,"Binding","",0,0,36,28,15,Gold,true);
            actions[i]=Text(r,"Action","",42,0,80,HintLayout.Row,16,Cream);
            var icon=mouse[i]=Box(key,"Mouse",6,4,14,20,0xa9b9ac,255,6);
            Box(icon,"Body",1.3f,1.3f,11.4f,17.4f,Ink,255,5);
            left[i]=Box(icon,"L",1,1,5.5f,8,Gold,255,2).GetComponent<Image>();
            right[i]=Box(icon,"R",7.5f,1,5.5f,8,Gold,255,2).GetComponent<Image>();
        }
        guide=HelpPanel();
        Toggle(guide,false);Toggle(prompt,false);
    }
    Badge Add(Transform t,string value,float width,bool menu){
        var r=Box(bar,"Badge "+t.name,0,0,width,18,Ink,248,4);
        var badge=new Badge{target=t as RectTransform,box=r,label=Text(r,"Key",value,0,0,width,18,12.5f,menu?Gold:Cream,true),menu=menu};
        badges.Add(badge);return badge;
    }
    void ButtonKey(string name,string label,string action,KeyCode key,bool extra=false){
        if(!buttons.TryGetValue(name,out var b) || extra && !s.Config.Shortcuts)return;
        var badge=Add(b.transform,label,label.Length==1?18:32,true);
        badge.action=action;badge.button=b;badge.key=key;
    }
    internal bool Invoke(KeyCode code){
        foreach(var b in badges)if(b.button && b.key==code && b.button.isActiveAndEnabled && b.button.IsInteractable()){
            b.button.onClick.Invoke();return true;
        }
        return false;
    }
    internal void Shortcut(){
        if(canvas==null || !s.G.pMove.controllable || s.G.nowAction || s.G.pMove.toolAction || s.M.buildMN.nowBuild ||
           Play.On(s.U.mapCanvas)||Play.On(s.U.settingMenu)||Play.On(s.U.npcPanel)||Play.On(s.I.hoverSlot.gameObject) ||
           s.G.pMove.NowInput() || Time.timeScale<=0)return;
        foreach(var key in Extra)if(Input.GetKeyDown(key)){Invoke(key);return;}
    }
    static readonly KeyCode[] Extra={KeyCode.B,KeyCode.V,KeyCode.K,KeyCode.C,KeyCode.J,KeyCode.N};
    void StyleMenu(){
        var root=s.U.settingMenu;
        if(!root || !root.TryGetComponent<VerticalLayoutGroup>(out var layout))return;
        if(root.TryGetComponent<Image>(out var bg)){
            bg.sprite=Shape;bg.type=Image.Type.Sliced;bg.pixelsPerUnitMultiplier=2.8f;bg.color=C(Deep,242);
        }
        layout.childControlWidth=true;layout.childForceExpandWidth=true;layout.spacing=1.2f;
        layout.padding=new RectOffset(2,2,2,2);
        var fitter=root.GetComponent<ContentSizeFitter>();
        if(fitter)fitter.horizontalFit=ContentSizeFitter.FitMode.PreferredSize;
        foreach(var b in root.GetComponentsInChildren<Button>(true)){
            if(b.transform.parent!=root.transform)continue;
            var e=b.GetComponent<LayoutElement>()??b.gameObject.AddComponent<LayoutElement>();
            e.preferredWidth=71;e.minWidth=71;
            if(b.targetGraphic is Image im){
                im.sprite=Shape;im.type=Image.Type.Sliced;im.pixelsPerUnitMultiplier=4;im.color=Color.white;
                b.transition=Selectable.Transition.ColorTint;
                var colors=b.colors;colors.normalColor=C(0x253733);colors.highlightedColor=C(0x496056);
                colors.selectedColor=C(0x394b45);colors.pressedColor=C(0x84633c);colors.fadeDuration=.075f;b.colors=colors;
            }
            var tx=b.GetComponentInChildren<TextMeshProUGUI>(true);
            if(tx){
                if(b.name=="TitleButton" && tx.text.Contains("титульный"))tx.text="Главное меню";
                tx.rectTransform.anchorMin=Vector2.zero;tx.rectTransform.anchorMax=Vector2.one;
                tx.rectTransform.offsetMin=new Vector2(4,0);tx.rectTransform.offsetMax=new Vector2(-3,0);
                tx.alignment=TextAlignmentOptions.MidlineLeft;tx.color=C(b.name=="EndButton"?0xffb49d:Cream);
                tx.enableWordWrapping=false;tx.enableAutoSizing=true;tx.fontSizeMax=7.8f;tx.fontSizeMin=5.2f;
            }
        }
    }
    void DrawBar(){
        int t=(int)s.G.tmpDayTime;
        string now=(t/60%24).ToString("00")+":"+(t%60).ToString("00");
        if(clock.text!=now)clock.text=now;
        if(day){var d="День "+s.G.dayCount;if(day.text!=d)day.text=d;}
        var phase=s.G.dayText.rectTransform;
        phase.GetWorldCorners(world);
        Position(time,world[0].x/Scale,H-world[0].y/Scale+3);
        Toggle(time,s.G.dayText.gameObject.activeInHierarchy && !Play.On(s.U.logPanel));
        float prev=float.NegativeInfinity;
        foreach(var b in badges){
            var tform=b.target;
            if(!tform || !tform.gameObject.activeInHierarchy){Toggle(b.box,false);continue;}
            tform.GetWorldCorners(world);
            var x=(world[1].x+world[2].x)*.5f/Scale;
            var y=H-world[1].y/Scale;
            bool stat=b==food || b==water;
            if(stat){
                var n=Mathf.Clamp(Mathf.CeilToInt(b==food?s.G.CurrentPlayer.food:s.G.CurrentPlayer.water),0,100);
                b.label.text=n+"%";b.label.color=C(n<25?0xff9c78:b==food?Gold:0x99ddff);
                if(b==food){prev=x;if(world[1].x>0)x-=2;}
                if(b==water)x=Mathf.Max(x+2,prev+36);
            }
            float w=b.box.sizeDelta.x;
            if(b.menu && b.button.name!="SettingButton")x=(world[1].x/Scale)+w*.42f;
            if(b.menu && b.button.name=="SettingButton")x=world[2].x/Scale-w*.5f;
            Position(b.box,Mathf.Clamp(x-w*.5f,2,W-w-2),stat?y-17:y-10);
            Toggle(b.box,y>12 && y<H && !(Play.On(s.U.settingMenu) && b.menu && b.button.name=="SettingButton"));
        }
    }
    RectTransform HelpPanel(){
        var p=Box(Root.transform,"Guide",0,0,508,602,Deep,250,12);
        Box(p,"Stripe",0,14,4,40,Gold);
        Text(p,"Title","Управление",20,10,320,42,25);
        Text(p,"Dismiss","F1   Закрыть",365,12,125,38,15,Gold,true);
        float y=59;
        void Line(string key,string value){
            Text(p,"Key",key,21,y,172,26,15,Gold);
            Text(p,"Meaning",value,201,y,297,26,15,Cream);y+=26;
        }
        void Group(string title){
            Text(p,"Section",title,21,y,438,28,13,Green);y+=28;
        }
        Group("НА ОСТРОВЕ");
        Line("WASD  /  ЛКМ","Идти  /  удерживать для ходьбы");
        Line("Shift  /  X","Бежать  /  переключить бег");
        Line("ЛКМ  /  E","Выбрать цель  /  ближайший объект");
        Line("Пробел  /  F","Атака  /  сильная атака");
        Line("ПКМ  /  Z","Защита или действие инструмента");
        if(s.Config.Markers)Line("Левый Alt","Показать доступные ресурсы");
        Group("ПРЕДМЕТЫ И ПОСТРОЙКИ");
        Line("1–9  /  I  /  M","Быстрые слоты  /  рюкзак  /  карта");
        if(s.Config.Rotation)Line("R  /  Shift + R","Повернуть при стройке на 90° / 15°");
        Line("Красная кнопка","Снять постройку в инвентарь");
        Line("Ctrl + ЛКМ","Взять половину стопки");
        Line("Shift + ЛКМ","Перенос или создание до 10 шт.");
        Line("Ctrl + Shift + ЛКМ","Создать до 100 шт. по рецепту");
        if(s.Config.Shortcuts){
            Line("B  /  V  /  N","Крафт  /  коллекция  /  жители");
            Line("K  /  C  /  J","Экипировка  /  герой  /  задания");
        }
        if(s.Config.Settlement)Line("F6  /  Shift + ЛКМ","Путеводитель  /  поставить цель");
        if(s.Config.Settlement)Line("ПКМ по флагу  /  F7","Жители, оружие, плавка и школа");
        Line("Карта  ·  ПКМ / колесо","Сдвиг  /  масштаб");
        Line("Tab  /  F2","Меню  /  подсказки");
        if(s.Config.Pack)Line("Крафт","Панель и рюкзак");
        if(s.Config.Settlement)Line("Верстак","Добыча и сундуки своей базы");
        if(s.Config.Homes && s.Config.Settlement){
            Group("ДОМА  ·  F7 НА БАЗЕ ИЛИ ПКМ ПО ФЛАГУ");
            Line("Стрелки внизу","Выберите дом и нажмите его роль");
            Line("Склад","Излишки идут в сундуки дома");
            Line("Школа","На базе нажмите «Провести занятие»");
        }
        p.sizeDelta=new Vector2(508,y+15);
        return p;
    }
    internal void Draw(){
        float scale=Mathf.Clamp(Mathf.Min(Screen.height/900f,Screen.width/1410f),.45f,2.4f);
        if(Mathf.Abs(Scale-scale)>.001f)canvas.scaleFactor=scale;
        if(s.Help!=guide.gameObject.activeSelf){Toggle(guide,s.Help);next=0;}
        if(s.Help){Position(guide,(W-guide.sizeDelta.x)/2,(H-guide.sizeDelta.y)/2);guide.SetAsLastSibling();}
        bool map=Play.On(s.U.mapCanvas);
        bool badgesOn=s.Config.Badges && !map && !s.Help && !Play.On(s.U.editPanel);
        Toggle(bar,badgesOn);
        bool alt=s.Config.Markers && Input.GetKey(KeyCode.LeftAlt) && s.G.tmpStage==0 && s.G.tmpHouse==0 && !map && !s.Help &&
           !Play.On(s.U.settingMenu) && !Play.On(s.I.subInventory) && !s.M.buildMN.nowBuild && s.G.pMove.controllable;
        s.Nature.Draw(alt);
        bool nowCrafting=Play.On(s.I.craftPanel);
        if(nowCrafting!=crafting){crafting=nowCrafting;next=0;}
        if(Time.unscaledTime<next){
            if(crafting && !s.Help && s.Hints && Last.Length>0)PositionPrompt();
            return;
        }
        next=Time.unscaledTime+.09f;
        if(badgesOn)DrawBar();
        if(s.Help || !s.Hints){Toggle(prompt,false);return;}
        Context(map,alt);
    }
}
}
