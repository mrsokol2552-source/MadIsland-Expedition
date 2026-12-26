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
        Check(ToolRules.Classify("res_tree_02")==Job.Chop,"tree");
        Check(ToolRules.Classify("event_rope")==Job.Skip,"event");
        Check(ToolRules.Classify("res_junk")==Job.Mine,"junk");
        Check(ToolRules.Classify("ore_chaos_01")==Job.HardOre,"ore");
        Check(!ToolRules.CanMine(Job.HardOre,"Pickax"),"weak tool");
        Check(ToolRules.CanMine(Job.HardOre,"Pickax2"),"strong tool");
        Check(ToolRules.CanMine(Job.Mine,"Picknaxe") && !ToolRules.CanMine(Job.Mine,"Axe"),"mixed tools");
        foreach(int height in new[]{720,900,1080,1440,2160}){
            for(int rows=1;rows<=5;rows++){
                float h=FieldKit.HintLayout.Height(rows,true);
                float y=FieldKit.HintLayout.Top(height,h);
                Check(y>=height*.27 && y+h<height*.82,"vertical HUD clearance");
            }
        }
        Check(FieldKit.HintLayout.Width(32,142,0)==208 && FieldKit.HintLayout.Width(150,174,290)==288,"hint width");
        Check(FieldKit.HintLayout.Opacity==186,"hint opacity");
        Console.WriteLine("Rule assertions passed: "+passed);return 0;
    }
}
