using System;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using TMPro;
namespace FieldKit {
internal sealed partial class Hud {
    internal string Last="";
    readonly HintLayout.Bounds[] openPanels=new HintLayout.Bounds[4];
    bool crafting;
    HintLayout.Bounds PanelBounds(GameObject panel){
        if(!Play.On(panel) || !(panel.transform is RectTransform rt))return default;
        rt.GetWorldCorners(world);
        var parent=rt.GetComponentInParent<Canvas>()?.rootCanvas;
        var cam=parent && parent.renderMode!=RenderMode.ScreenSpaceOverlay?parent.worldCamera:null;
        Vector2 a=RectTransformUtility.WorldToScreenPoint(cam,world[0])/Scale;
        Vector2 b=RectTransformUtility.WorldToScreenPoint(cam,world[2])/Scale;
        return new HintLayout.Bounds(a.x,H-b.y,b.x,H-a.y);
    }
    void PositionPrompt(){
        float height=prompt.sizeDelta.y;
        if(!Play.On(s.I.craftPanel)){
            prompt.localScale=Vector3.one;
            Position(prompt,HintLayout.Left,HintLayout.Top(H,height));
            Toggle(prompt,true);return;
        }
        openPanels[0]=PanelBounds(s.I.craftPanel);
        openPanels[1]=PanelBounds(s.I.subInventory);
        openPanels[2]=PanelBounds(s.I.equipPanel);
        openPanels[3]=PanelBounds(s.U.propPanel);
        float factor=HintLayout.CraftScale(Scale);
        bool show=HintLayout.Dock(W,H,prompt.sizeDelta.x*factor,height*factor,openPanels,out float x,out float y);
        prompt.localScale=new Vector3(factor,factor,1);
        Position(prompt,x,y);Toggle(prompt,show);
    }
    internal void Strip(string title,params string[] list){
        if(list.Length==0 && title==""){Toggle(prompt,false);Last="";return;}
        Last=title+" "+string.Join(" ",list);
        heading.text=title;
        int count=Math.Min(cells.Length,list.Length/2);
        bool named=!string.IsNullOrEmpty(title);
        float column=32,verbWidth=0;
        for(int n=0;n<count;n++){
            string key=list[2*n];
            if(key!="ЛКМ" && key!="ПКМ")
                column=Mathf.Max(column,Mathf.Min(151,keys[n].GetPreferredValues(key).x+16));
            verbWidth=Mathf.Max(verbWidth,actions[n].GetPreferredValues(list[2*n+1]).x+4);
        }
        float width=HintLayout.Width(column,verbWidth,named?heading.GetPreferredValues(title).x+6:0);
        float height=HintLayout.Height(count,named);
        float inside=width-2*HintLayout.Padding;
        heading.rectTransform.sizeDelta=new Vector2(inside,HintLayout.Header);
        float y=HintLayout.Padding+(named?HintLayout.Header:0);
        for(int n=0;n<cells.Length;n++){
            Toggle(cells[n],n<count);if(n>=count)continue;
            string key=list[2*n];
            bool l=key=="ЛКМ",r=key=="ПКМ",click=l||r;
            Toggle(mouse[n],click);
            keys[n].text=click?"":key;actions[n].text=list[2*n+1];
            if(click){
                left[n].color=C(l?Gold:0x50665e);right[n].color=C(r?Gold:0x50665e);
                Position(mouse[n],(column-14)*.5f,4);
            }
            caps[n].sizeDelta=keys[n].rectTransform.sizeDelta=new Vector2(column,28);
            actions[n].rectTransform.sizeDelta=new Vector2(inside-column-9,HintLayout.Row);
            Position(actions[n].rectTransform,column+9,0);
            cells[n].sizeDelta=new Vector2(inside,HintLayout.Row);
            Position(cells[n],HintLayout.Padding,y+n*HintLayout.Row);
        }
        prompt.sizeDelta=new Vector2(width,height);
        PositionPrompt();
    }
    internal void SlotHint(ItemSlot item){
        if(!item){Strip("");return;}
        var id=item.slotID;
        if(id>=100 && id<1000){
            Strip("Рецепт","ЛКМ","Создать","Shift + ЛКМ","До 10","Ctrl + Shift + ЛКМ","До 100");return;
        }
        if(id>=1000 || id<0){Strip("");return;}
        if(Play.On(s.I.hoverSlot.gameObject)){Strip("Перенос","ЛКМ","Положить");return;}
        if(string.IsNullOrEmpty(item.itemKey)){Strip("");return;}
        if(id>=40 && id<50){Strip("Экипировка","ЛКМ","Снять");return;}
        var d=s.M.itemMN.FindItem(item.itemKey);
        if(d && s.Config.Pack && (d.itemType==ItemData.ItemType.Resource || d.itemType==ItemData.ItemType.ResourceW) &&
            (id<s.I.baseCount || s.I.tmpSubInventory==s.G.CurrentPlayer.bag && id>=50)){
            if(Play.On(s.I.subInventory))Strip("Доступно для крафта","ЛКМ","Взять","Shift + ЛКМ","Перенести","Ctrl + ЛКМ","Половина");
            else Strip("Доступно для крафта","ЛКМ","Взять","Ctrl + ЛКМ","Половина");
            return;
        }
        string right=d && d.itemType==ItemData.ItemType.Prop?"Построить":"Использовать";
        if(item.stack>1){
            if(Play.On(s.I.subInventory))Strip("Стопка","ЛКМ","Взять","ПКМ",right,"Ctrl + ЛКМ","Половина","Shift + ЛКМ","Перенести");
            else Strip("Стопка","ЛКМ","Взять","ПКМ",right,"Ctrl + ЛКМ","Половина","H","Выбросить");
        }else if(Play.On(s.I.subInventory))Strip("Предмет","ЛКМ","Взять","ПКМ",right,"Shift + ЛКМ","Перенести");
        else Strip("Предмет","ЛКМ","Взять","ПКМ",right,"H","Выбросить");
    }
    internal bool WorldHint(GameObject go){
        if(!go)return false;
        if(go.layer==14){Strip("Персонаж","ЛКМ","Взаимодействие");return true;}
        if(!go.TryGetComponent<ItemInfo>(out var it))it=go.GetComponentInParent<ItemInfo>();
        if(it==null || string.IsNullOrEmpty(it.itemKey)){
            if(go.TryGetComponent<DropItem>(out var loose) && loose.enabled || go.GetComponent<ItemSlot>()){Strip(Forage.Loose(go)??"На земле","ЛКМ","Подобрать","E","Ближайший объект");return true;}
            return false;
        }
        var k=it.itemKey;
        if(k=="event_rope"){
            var equip=s.G.CurrentPlayer.equip;
            bool knife=equip!=null && equip.Length>1 && equip[1] && equip[1].toolType==ItemData.ToolType.Knife;
            string action=GameManager.selectPlayer==0?"Смените героя на мужчину":knife?"Перережьте верёвку":"Возьмите нож в руку";
            Strip("Кана   ·   "+action,"F6","Сюжет   ·   К0");return true;
        }
        if(k=="flag_01" || k=="flag_02"){
            if(s.Config.Settlement && s.G.tmpStage==0 && s.G.tmpHouse==0 && Vector3.Distance(s.G.player.transform.position,it.transform.position)<=8)
                Strip("Флаг","ЛКМ","Действия","ПКМ","Поселение","M","Карта");
            else Strip("Флаг","ЛКМ","Действия","M","Карта");
            return true;
        }
        if(s.M.buildMN.IsHouseItem(it)){
            var role=s.Buildings.Role(it);
            Strip(role==Homes.Store?"Склад":role==Homes.School?"Школа":"Дом","ЛКМ","Действия","F7","Назначить роль");
            return true;
        }
        if(it.TryGetComponent<InventorySlot>(out var inv)){
            if(inv.type==InventorySlot.Type.Bench){Strip("Верстак","ЛКМ","Крафт");return true;}
            if(inv.type==InventorySlot.Type.Material || k.StartsWith("chest_")){
                int free=0;
                if(inv.slots!=null)foreach(var x in inv.slots)if(x!=null && x.common==null && x.stack==0 && string.IsNullOrEmpty(x.itemKey))free++;
                Strip("Свободно "+free+" / "+inv.size,"ЛКМ","Открыть");return true;
            }
            if((k.StartsWith("well_") || k.StartsWith("foodstorage_")) && inv.slots!=null && inv.slots.Length>0 && inv.slots[0]!=null){
                Strip((k.StartsWith("well_")?"Вода  ":"Еда  ")+Mathf.FloorToInt(inv.slots[0].itemLife),"ЛКМ","Открыть");return true;
            }
        }
        if(k.StartsWith("res_") || k.StartsWith("ore_") || k=="diamond_01"){
            string action=k.StartsWith("res_tree") || k=="res_cactus"?"Рубить":k=="res_bush"?"Собрать":"Добыть";
            Strip(Forage.Name(it),"ЛКМ",action,"E","Ближайший объект");return true;
        }
        if(go.TryGetComponent<DropItem>(out var drop) && drop.enabled && !s.M.buildMN.OwnCheck(it)){Strip("На земле","ЛКМ","Подобрать");return true;}
        if(s.M.buildMN.OwnCheck(it)){Strip("Постройка","ЛКМ","Действия");return true;}
        return false;
    }
    internal void BuildHint(){
        var mode=s.Placement;
        if(mode.Removing){Strip("Демонтаж","ЛКМ","Снять","ПКМ","Закончить");return;}
        string heading=mode.Moving?"Перемещение":"Строительство";
        if(!s.Config.Rotation || !mode.Active){Strip(heading,"ЛКМ","Поставить","ПКМ","Отмена","Shift","Без привязки");return;}
        if(mode.Degrees!=0)heading+="  +"+mode.Degrees+"°";
        Strip(heading,"ЛКМ","Поставить","ПКМ","Отмена","R","Поворот 90°","Shift + R","Поворот 15°","Левый Shift","Без привязки");
    }
    bool BuildingButton(Vector2 pointer){
        if(!Play.On(s.U.buildPanel))return false;
        bool Over(string name){
            var button=s.U.buildPanel.transform.Find(name) as RectTransform;
            return button && button.gameObject.activeInHierarchy && RectTransformUtility.RectangleContainsScreenPoint(button,pointer);
        }
        if(Over("RemoveButton")){
            Strip("Снять в инвентарь","ЛКМ","Снять","Лев. Ctrl + ЛКМ","Режим снятия");return true;
        }
        if(Over("MoveButton")){
            if(s.Config.Rotation)Strip("Перемещение","ЛКМ","Перенести","R","Поворот 90°","Shift + R","Поворот 15°");
            else Strip("Перемещение","ЛКМ","Перенести");
            return true;
        }
        return false;
    }
    internal void MapHint(){
        if(s.Config.Settlement)Strip("Карта","ЛКМ","Перейти к флагу","ПКМ","Жители у флага","Колесо","Масштаб","M","Закрыть");
        else Strip("Карта","ЛКМ","Перейти к флагу","M","Закрыть");
    }
    internal void Context(bool map,bool alt){
        if(map){MapHint();return;}
        if(s.M.buildMN.nowBuild){BuildHint();return;}
        if(BuildingButton(Input.mousePosition))return;
        if(alt){Strip("Поиск ресурсов","Alt","Отпустить, чтобы скрыть","ЛКМ","Выбрать объект");return;}
        var pointer=Input.mousePosition;
        if(s.G.OnUI){
            foreach(var b in badges)if(b.button && b.button.gameObject.activeInHierarchy && RectTransformUtility.RectangleContainsScreenPoint(b.target,pointer)){
                Strip(b.action,b.label.text,"Переключить","ЛКМ","Выбрать");return;
            }
            int id=s.I.useSlotID;
            if(id>=0 && id<s.I.itemSlot.Length && s.I.itemSlot[id] && s.I.itemSlot[id].gameObject.activeInHierarchy &&
                RectTransformUtility.RectangleContainsScreenPoint(s.I.itemSlot[id].transform as RectTransform,pointer)){
                SlotHint(s.I.itemSlot[id]);return;
            }
            if(id>=100 && id<1000 && Play.On(s.I.craftPanel)){Strip("Рецепт","ЛКМ","Создать","Shift + ЛКМ","До 10","Ctrl + Shift + ЛКМ","До 100");return;}
        }
        if(Play.On(s.U.settingMenu)){Strip("Меню","Tab","Закрыть","F1","Управление");return;}
        if(Play.On(s.I.craftPanel)){
            string stock=s.I.craftPanelID==0?"":s.Buildings.Sources;
            Strip(stock!=""?stock:s.Config.Pack?(s.I.craftPanelID==0?"Панель и рюкзак":"Верстак и рюкзак"):"Крафт","ЛКМ","Создать","Shift + ЛКМ","До 10","Ctrl + Shift + ЛКМ","До 100");return;
        }
        if(Play.On(s.I.subInventory)){Strip("Перенос","Shift + ЛКМ","Быстро","Ctrl + ЛКМ","Половина","I","Закрыть");return;}
        if(Play.On(s.U.npcPanel) || Play.On(s.U.statusPanel) || Play.On(s.U.propPanel) || Play.On(s.U.friendListPanel) ||
           Play.On(s.I.equipPanel) || Play.On(s.U.questDiaryPanel) || !s.G.pMove.controllable || Time.timeScale<=0){Strip("");return;}
        var p=s.G.pMove;
        if(s.Path.Status!=""){Strip(s.Path.Status,"WASD","Ручное управление");return;}
        if(!s.G.OnUI && WorldHint(p.cursoring))return;
        string tool="Защита";
        if(s.G.CurrentPlayer.equip!=null && s.G.CurrentPlayer.equip.Length>1 && s.G.CurrentPlayer.equip[1]!=null)
            tool=s.G.CurrentPlayer.equip[1].toolType switch{
                ItemData.ToolType.Bow=>"Лук",ItemData.ToolType.Net=>"Сеть",ItemData.ToolType.FishingRod=>"Рыбалка",
                ItemData.ToolType.Shovel=>"Копать",_=>"Защита"};
        if(s.Config.Markers)Strip("","E","Ближайший объект","ПКМ",tool,"Alt","Ресурсы","F1","Управление");
        else Strip("","E","Ближайший объект","ПКМ",tool,"F1","Управление");
    }
}
}
