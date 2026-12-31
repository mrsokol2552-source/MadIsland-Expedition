using System;
using Settlement;
using Expedition.Tools;
static class Rules {
    static int passed;
    static void Check(bool ok,string why){
        if(!ok)throw new Exception(why);
        passed++;
    }
    static void Angle(float x,float y,float want){
        float a=Bearing.Angle(x,y);
        Check(Math.Abs(a-want)<.001 || Math.Abs(a-want)>359.999,"needle angle "+a);
    }
    static int Main(){
        AutoSaveRules.Run(Check);
        Angle(0,1,0);Angle(1,0,-90);Angle(0,-1,180);Angle(-1,0,90);
        Angle(1,1,-45);Angle(-1,1,45);Angle(1,-1,-135);Angle(-1,-1,135);
        Check(Bearing.Units(3,-4)==Bearing.Arrival,"arrival at 5");
        Check(Bearing.Units(-6,0)>Bearing.Arrival,"outside");
        Check(Bearing.Units(0,0)==0,"same point");
        Check(Bearing.OnMap(0,800,800) && !Bearing.OnMap(-1,0,800) && !Bearing.OnMap(1,801,800),"map limits");
        Check(Bearing.Snap(17,0) && !Bearing.Snap(15,15),"disc hit test");
        for(int x=-500;x<=500;x+=10)for(int z=-500;z<=500;z+=10){
            Check(Math.Abs(Bearing.WorldX((500+x)*.8f,800)-x)<.001 &&
                  Math.Abs(Bearing.WorldZ((500-z)*.8f,800)-z)<.001,"map coordinates");
        }
        foreach(string kind in new[]{"Weapon","Knife","Bow","Stun"})Check(ToolRules.Combat(kind),"restore "+kind);
        foreach(string kind in new[]{"Axe","Axe2","Picknaxe","Pickax","Pickax2","None","Shovel","Throwing",""})Check(!ToolRules.Combat(kind),"skip "+kind);
        Check(ToolRules.Classify("res_tree_02")==Job.Chop,"tree");
        Check(ToolRules.Classify("event_rope")==Job.Skip,"event");
        Check(ToolRules.Classify("res_junk")==Job.Mine,"junk");
        Check(ToolRules.Classify("ore_chaos_01")==Job.HardOre,"ore");
        Check(!ToolRules.CanMine(Job.HardOre,"Pickax"),"weak tool");
        Check(ToolRules.CanMine(Job.HardOre,"Pickax2"),"strong tool");
        Check(ToolRules.CanMine(Job.Mine,"Picknaxe") && !ToolRules.CanMine(Job.Mine,"Axe"),"mixed tools");
        foreach(int height in new[]{720,900,1080,1440,2160}){
            var frame=FieldKit.HintLayout.RopeFrame(300,height/2,110,height,out float scale,out bool below);
            Check(!below && frame.X<260 && frame.Right>340 && frame.Y<height/2-55 && frame.Bottom>height/2+55+26*scale,"rope padding and label");
            frame=FieldKit.HintLayout.RopeFrame(300,height-45,65,height,out scale,out below);
            Check(below && frame.Bottom>=height-45 && frame.Y<height-45-38*scale-25*scale,"rope label flips near top");
            for(int rows=1;rows<=5;rows++){
                float h=FieldKit.HintLayout.Height(rows,true);
                float y=FieldKit.HintLayout.Top(height,h);
                Check(y>=height*.27 && y+h<height*.82,"vertical HUD clearance");
            }
        }
        Check(FieldKit.HintLayout.Width(32,142,0)==208 && FieldKit.HintLayout.Width(150,174,290)==288,"hint width");
        Check(FieldKit.HintLayout.Opacity==186,"hint opacity");
        var panels=new FieldKit.HintLayout.Bounds[4];
        panels[0]=new FieldKit.HintLayout.Bounds(30/1.6f,88/1.6f,480/1.6f,782/1.6f);
        float factor=FieldKit.HintLayout.CraftScale(1.6f);
        Check(Math.Abs(factor-.55f)<.001,"ultrawide craft scale");
        float cw=224*factor,ch=150*factor;
        Check(FieldKit.HintLayout.Dock(2150,900,cw,ch,panels,out float px,out float py)
            && px>panels[0].Right && py+ch<=panels[0].Bottom+.001,"screenshot case");
        panels[1]=new FieldKit.HintLayout.Bounds(300,40,850,720);
        Check(FieldKit.HintLayout.Dock(2150,900,cw,ch,panels,out px,out py)
            && !panels[1].Intersects(px,py,cw,ch),"secondary window");
        panels[1]=default;
        panels[0]=new FieldKit.HintLayout.Bounds(1130,100,1400,650);
        Check(FieldKit.HintLayout.Dock(1410,900,cw,ch,panels,out px,out py)
            && px+cw<panels[0].X,"craft near right edge");
        panels[0]=new FieldKit.HintLayout.Bounds(0,0,1410,900);
        Check(!FieldKit.HintLayout.Dock(1410,900,cw,ch,panels,out px,out py),"no space");
        foreach(int pixels in new[]{1280,1920,2560,3440,3840}){
            float screen=pixels==3440?1440:pixels*9f/16;
            float scale=Math.Min(pixels/1410f,screen/900);
            float w=pixels/scale,h=screen/scale;
            float f=FieldKit.HintLayout.CraftScale(scale);
            for(int i=0;i<21;i++){
                float left=(w-292)*i/20;
                panels[0]=new FieldKit.HintLayout.Bounds(left,125,left+292,710);
                foreach(int rows in new[]{1,3,5}){
                    float pw=288*f,ph=FieldKit.HintLayout.Height(rows,true)*f;
                    bool ok=FieldKit.HintLayout.Dock(w,h,pw,ph,panels,out px,out py);
                    Check(ok && px>=0 && px+pw<=w && py>=0 && py+ph<=h
                        && !panels[0].Intersects(px,py,pw,ph),"dock bounds and separation");
                }
            }
        }
        Console.WriteLine("Rule assertions passed: "+passed);return 0;
    }
}
