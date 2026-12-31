using System;
using System.Collections.Generic;
using System.Reflection.Emit;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace FieldKit {
// The chief's rope follows an animated bone. Keep the real collider, range and
// interaction code intact. Only the player's pointer can use the extra margin.
[HarmonyPatch(typeof(PlayerMove),"Update")]
internal sealed class RopeFocus {
    CommonStates chief;
    ItemInfo rope;
    Collider hitbox;
    float nextSearch;
    GameObject root;
    RectTransform frame,label,progress;
    TextMeshProUGUI title;
    readonly RectTransform[] corners=new RectTransform[4];
    readonly Image[] lines=new Image[8];
    Rect area;
    bool ready;
    static bool hooked;

    internal void Hide(){
        ready=false;
        if(root && root.activeSelf)root.SetActive(false);
    }
    void Disable(Play s,Exception e){
        Hide();s.Config.RopeAssist=false;Plugin.Warn("Rope assist disabled",e);
    }
    bool FindRope(){
        if(hitbox && chief && rope)return true;
        if(Time.unscaledTime<nextSearch)return false;
        nextSearch=Time.unscaledTime+.5f;
        var stage=GameObject.Find("st_gen_boss");
        if(!stage || !stage.transform.parent)return false;
        var boss=stage.transform.parent.Find("npc/e_genboss");
        var target=boss?boss.Find("Event_Rope"):null;
        return target && boss.TryGetComponent(out chief) && target.TryGetComponent(out rope) &&
            target.TryGetComponent(out hitbox);
    }
    bool Active(Play s)=>GameManager.eventBattle && s.Config.RopeAssist && chief && chief.dead==0 && chief.life>0 &&
        rope && rope.itemKey=="event_rope" && rope.life>0 && hitbox && hitbox.enabled && Play.On(hitbox.gameObject) &&
        s.G.pMove.controllable && s.G.CurrentPlayer.dead==0 && Time.timeScale>0 && !s.M.buildMN.nowBuild &&
        !s.Modal && !Play.On(s.U.mapCanvas) && !Play.On(s.U.settingMenu) && !Play.On(s.U.npcPanel) &&
        s.U.mainCanvasGrp && s.U.mainCanvasGrp.alpha>.1f && !s.Typing();
    static string Prompt(Play s){
        if(GameManager.selectPlayer==0 || s.G.IsControlledNpc(s.G.CurrentPlayer))return "Нужен мужчина";
        var gear=s.G.CurrentPlayer.equip;
        return gear!=null && gear.Length>1 && gear[1] && gear[1].toolType==ItemData.ToolType.Knife
            ?Cut:"Возьмите нож";
    }
    const string Cut="ЛКМ · Срезать";

    // nowEvent stays true throughout this playable battle. The usual HUD is hidden.
    internal void Tick(Play s){
        if(!hooked || !GameManager.eventBattle || !s.Config.RopeAssist){Hide();return;}
        try{
            if(!FindRope() || !Active(s)){Hide();return;}
            var cam=Camera.main;
            if(!cam){Hide();return;}
            var b=hitbox.bounds;
            var p=cam.WorldToScreenPoint(b.center);
            if(p.z<=0 || !cam.pixelRect.Contains(p)){Hide();return;}
            var dy=Vector3.up*b.extents.y;
            float span=Mathf.Abs(cam.WorldToScreenPoint(b.center+dy).y-cam.WorldToScreenPoint(b.center-dy).y);
            var box=HintLayout.RopeFrame(p.x,p.y,span,Screen.height,out float scale,out bool below);
            area=Rect.MinMaxRect(box.X,box.Y,box.Right,box.Bottom);
            if(!root)Create(s);
            string prompt=Prompt(s);
            ready=prompt==Cut;
            var actor=s.G.pMove;
            bool selected=ready && actor.target==rope.gameObject;
            if(selected)prompt=s.G.nowAction?"Режу верёвку":"Иду к верёвке";
            else if(ready && rope.life<rope.lifeMax)prompt="ЛКМ · Дорезать";
            bool hover=!s.G.OnUI && actor.cursoring==rope.gameObject && area.Contains(Input.mousePosition);
            Draw(scale,below,prompt,selected || ready && hover);
        }catch(Exception e){Disable(s,e);}
    }
    void Create(Play s){
        root=new GameObject("FieldKit_Rope",typeof(RectTransform),typeof(Canvas));
        var canvas=root.GetComponent<Canvas>();
        canvas.renderMode=RenderMode.ScreenSpaceOverlay;canvas.sortingOrder=17101;
        frame=Hud.Box(root.transform,"Focus",0,0,116,76,0xffcd70,20,6);
        label=Hud.Box(frame,"Key",0,0,116,24,0x102421,235,6);
        title=s.View.Text(label,"Action","",3,0,110,24,15,0xfff4db,true);
        progress=Hud.Box(label,"Cut progress",6,21,0,2,0x83ffc9,255,0);
        for(int i=0;i<4;i++){
            var r=corners[i]=Hud.Box(frame,"Corner",0,0,0,0,0,0,0);
            r.localScale=new Vector3(i%2==0?1:-1,i<2?1:-1,1);
            Hud.Box(r,"Shadow",-1,-1,16,5,0x102421,220,0);
            Hud.Box(r,"Shadow",-1,-1,5,16,0x102421,220,0);
            lines[i*2]=Hud.Box(r,"Edge",0,0,14,3,0xffcd70,255,0).GetComponent<Image>();
            lines[i*2+1]=Hud.Box(r,"Edge",0,0,3,14,0xffcd70,255,0).GetComponent<Image>();
        }
    }
    void Draw(float scale,bool below,string prompt,bool hover){
        float height=area.height/scale-26;
        frame.localScale=new Vector3(scale,scale,1);
        frame.sizeDelta=new Vector2(116,height);
        Hud.Position(frame,area.xMin,Screen.height-area.yMax+(below?0:26*scale));
        Hud.Position(label,0,below?height+2:-26);
        if(title.text!=prompt)title.text=prompt;
        Color32 tint=hover?new Color32(131,255,201,255):new Color32(255,211,114,255);
        title.color=tint;
        float cut=rope.lifeMax>0?Mathf.Clamp01(1-rope.life/rope.lifeMax):0;
        progress.sizeDelta=new Vector2(104*cut,2);
        for(int i=0;i<4;i++){
            Hud.Position(corners[i],i%2==0?0:116,i<2?0:height);
            lines[2*i+1].color=lines[2*i].color=tint;
        }
        if(!root.activeSelf)root.SetActive(true);
    }

    // Resolve against the last displayed frame. Aim a fresh ray at the moving
    // collider so the game receives a real RaycastHit, including point and normal.
    bool Pick(Play s,PlayerMove actor,Vector3 origin,Vector3 dir,float distance,int mask,ref RaycastHit hit){
        if(!ready || actor!=s.G.pMove || s.G.OnUI || actor.toolAction || !Active(s) || Prompt(s)!=Cut ||
           (mask & (1<<hitbox.gameObject.layer))==0 || Input.GetMouseButton(1))return false;
        if(hit.collider && hit.collider.transform.IsChildOf(chief.transform))return false;
        if(Input.GetMouseButton(0) && !Input.GetMouseButtonDown(0) && actor.target!=rope.gameObject)return false;
        var cam=Camera.main;
        if(!cam || !area.Contains(cam.WorldToScreenPoint(origin+dir)))return false;
        if(!hitbox.Raycast(new Ray(origin,hitbox.bounds.center-origin),out var cut,distance))return false;
        hit=cut;return true;
    }
    internal static bool CursorRay(Vector3 origin,Vector3 dir,out RaycastHit hit,float distance,int mask,PlayerMove actor){
        bool found=Physics.Raycast(origin,dir,out hit,distance,mask);
        if(!GameManager.eventBattle)return found;
        var s=Plugin.Live;
        if(s==null || !s.Config.RopeAssist)return found;
        try{if(s.Rope.Pick(s,actor,origin,dir,distance,mask,ref hit))return true;}
        catch(Exception e){s.Rope.Disable(s,e);}
        return found;
    }
    static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions){
        var ray=AccessTools.Method(typeof(Physics),nameof(Physics.Raycast),new[]{typeof(Vector3),typeof(Vector3),
            typeof(RaycastHit).MakeByRefType(),typeof(float),typeof(int)});
        var code=new List<CodeInstruction>(instructions);
        int i=code.FindIndex(c=>c.Calls(ray));
        hooked=i>=0 && i==code.FindLastIndex(c=>c.Calls(ray));
        if(hooked){
            var actor=new CodeInstruction(OpCodes.Ldarg_0);
            actor.labels.AddRange(code[i].labels);code[i].labels.Clear();
            code[i].operand=AccessTools.Method(typeof(RopeFocus),nameof(CursorRay));
            code.Insert(i,actor);
        }
        return code;
    }
}
}
