using System;
using System.Collections.Generic;
using UnityEngine;
using TMPro;
namespace FieldKit {
internal sealed class Forage {
    readonly Play s;
    readonly Collider[] found=new Collider[512];
    readonly List<Transform> near=new List<Transform>(96);
    readonly Dictionary<int,string> titles=new Dictionary<int,string>(96);
    readonly HashSet<int> seen=new HashSet<int>();
    readonly HashSet<string> edges=new HashSet<string>();
    readonly int mask=LayerMask.GetMask("BG","PhysicBG","BGNPC");
    readonly RectTransform[] labels=new RectTransform[12];
    readonly TextMeshProUGUI[] text=new TextMeshProUGUI[12];
    readonly Vector2[] coords=new Vector2[12];
    float next;bool active;
    internal Forage(Play game){s=game;
        for(int i=0;i<labels.Length;i++){
            labels[i]=Hud.Box(game.View.Root.transform,"Resource"+i,0,0,125,24,0x142320,226,6);
            text[i]=game.View.Text(labels[i],"Label","",3,0,119,24,14,0xf8e5b7,true);
            labels[i].gameObject.SetActive(false);
        }
    }
    internal static string Name(ItemInfo it)=>it.itemKey switch{
        "res_tree"=>"Дерево","res_tree_02"=>"Крепкое дерево","res_tree_03"=>"Особое дерево","res_cactus"=>"Кактус",
        "res_stone"=>"Камень","res_bush"=>"Куст","res_bush_02"=>"Колючий куст","res_junk"=>"Металлолом",
        "res_woodbox"=>"Ящик","ore_blood_01"=>"Кровавая руда","ore_chaos_01"=>"Руда хаоса","diamond_01"=>"Алмаз",_=>"Ресурс"};
    internal static Color Shade(Vector3 p){
        int mix=unchecked(Mathf.RoundToInt(p.x*10)*73856093 ^ Mathf.RoundToInt(p.z*10)*19349663);
        switch(mix&3){
            case 0:return new Color(.91f,.99f,1f);
            case 1:return new Color(1f,.986f,.87f);
            case 2:return new Color(.925f,.957f,.92f);
            default:return new Color(.992f,1f,.96f);
        }
    }
    internal static string Loose(GameObject obj){
        if(!obj || !obj.TryGetComponent<DropItem>(out var d) || !d.enabled || obj.GetComponent<CommonStates>() || obj.GetComponent<ItemInfo>())return null;
        string k=d.drop!=null && d.drop.Length>0 && d.drop[0]!=null && d.drop[0].item?d.drop[0].item.name:obj.name;
        if(k.StartsWith("branch_"))return "Ветка";
        if(k.StartsWith("leaf_"))return "Лист";
        if(k.StartsWith("fiber_"))return "Волокно";
        if(k.StartsWith("stone_"))return "Камешек";
        if(k.StartsWith("wood_"))return "Древесина";
        if(k.StartsWith("mushroom_"))return "Гриб";
        if(k.StartsWith("herb_"))return "Трава";
        if(k.StartsWith("berry_"))return "Ягоды";
        if(k.StartsWith("flower_"))return "Цветок";
        if(k.StartsWith("shell_"))return "Ракушка";
        if(k.StartsWith("acorn_"))return "Жёлудь";
        return null;
    }
    internal void Scan(Vector3 player,bool show){
        int n=Physics.OverlapSphereNonAlloc(player,show?26:12,found,mask,QueryTriggerInteraction.Collide);
        near.Clear();seen.Clear();titles.Clear();
        for(int i=0;i<n;i++){
            var collider=found[i];found[i]=null;
            if(!collider)continue;
            if(!collider.TryGetComponent<ItemInfo>(out var info)){
                if(!show || Mathf.Abs(player.y-collider.transform.position.y)>4 || !seen.Add(collider.transform.GetInstanceID()))continue;
                var title=Loose(collider.gameObject);
                if(title!=null){titles[collider.transform.GetInstanceID()]=title;near.Add(collider.transform);}
                continue;
            }
            if(info.houseID!=0 || string.IsNullOrEmpty(info.itemKey) ||
               (info.lifeMax>0 && info.life<=0) || !seen.Add(info.GetInstanceID()))continue;
            var k=info.itemKey;
            if(!(k.StartsWith("res_tree",StringComparison.Ordinal) || k=="res_bush" || k=="res_stone" || k=="res_cactus" || k=="res_bush_02" || k=="res_junk" ||
                k=="res_woodbox" || k=="diamond_01" || k=="ore_chaos_01" || k=="ore_blood_01"))continue;
            if(Mathf.Abs(player.y-info.transform.position.y)>4)continue;
            if(s.Config.Tint && (k=="res_bush" || k=="res_stone")){
                var r=info.GetComponentInChildren<SpriteRenderer>();
                if(r && r.color==Color.white)r.color=Shade(info.transform.position);
            }
            if(show){near.Add(info.transform);titles[info.transform.GetInstanceID()]=Name(info);}
        }
        if(show)near.Sort((a,b)=>((a.transform.position-player).sqrMagnitude).CompareTo((b.transform.position-player).sqrMagnitude));
    }
    internal void Draw(bool show){
        var pos=s.G.player.transform.position;
        if((show!=active || Time.unscaledTime>=next) && (show || s.Config.Tint) && s.G.tmpStage==0 && s.G.tmpHouse==0){
            Scan(pos,show);next=Time.unscaledTime+(show?.30f:1.2f);
        }
        if(!show && !active)return;
        active=show;
        int count=0;
        var cam=show?Camera.main:null;
        if(cam){
            float scale=s.View.Scale,w=s.View.W,h=s.View.H;
            var hero=cam.WorldToScreenPoint(pos);
            float px=hero.x/scale,py=h-hero.y/scale;
            edges.Clear();
            for(int pass=0;pass<2;pass++)foreach(var obj in near){
                if(count>=labels.Length)break;
                if(!obj || !obj.gameObject.activeInHierarchy)continue;
                string title=titles[obj.GetInstanceID()];
                var v=cam.WorldToScreenPoint(obj.transform.position+Vector3.up*.67f);
                if(v.z<=0)continue;
                float x=v.x/scale-62,y=h-v.y/scale-28;
                bool edge=x<8 || y<62 || x>w-133 || y>h-190 || (x<155 && y<190);
                if(edge!=(pass==1))continue;
                string arrow="";
                if(edge){
                    if(edges.Contains(title))continue;
                    arrow=x<8?"← ":x>w-133?"→ ":y>h-190?"↓ ":"↑ ";
                    x=Mathf.Clamp(x,10,w-135);
                    y=Mathf.Clamp(y,x<155?198:65,h-193);
                    if(x>w-335 && Play.On(s.U.settingMenu))continue;
                }
                // Move labels to the side when a resource is directly behind the character.
                if(!edge && x<px+50 && x+125>px-50 && y<py+12 && y+24>py-230){
                    if(x+62<px){x=px-179;arrow="→ ";}else{x=px+54;arrow="← ";}
                    if(x<8 || x>w-133)continue;
                }
                bool clash=false;
                for(int i=0;i<count;i++)if(Mathf.Abs(coords[i].x-x)<130 && Mathf.Abs(coords[i].y-y)<28){clash=true;break;}
                if(clash)continue;
                edges.Add(title);
                coords[count]=new Vector2(x,y);
                var panel=labels[count];
                if(!panel.gameObject.activeSelf)panel.gameObject.SetActive(true);
                string value=arrow+title+"   "+Mathf.CeilToInt((obj.transform.position-pos).magnitude);
                if(text[count].text!=value)text[count].text=value;
                Hud.Position(panel,x,y);count++;
            }
        }
        for(int j=count;j<labels.Length;j++)if(labels[j].gameObject.activeSelf)labels[j].gameObject.SetActive(false);
    }
}
}
