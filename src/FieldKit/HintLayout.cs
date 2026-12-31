using System;
namespace FieldKit {
// Units match the 900-high canvas. Reserve the top and bottom for the stock HUD.
internal static class HintLayout {
    internal const float Left=14,Padding=10,Row=34,Header=28;
    internal const byte Opacity=186;
    // A crafting window can be dragged. Use its current screen edges in canvas units.
    // Keep glyphs readable on a small display while shrinking to 55% on a 1440p desktop.
    internal static float CraftScale(float canvasScale)=>Math.Min(1f,Math.Max(.55f,.84f/canvasScale));
    internal const float Gap=14f;
    internal struct Bounds {
        internal float X,Y,Right,Bottom;
        internal Bounds(float x,float y,float right,float bottom){X=x;Y=y;Right=right;Bottom=bottom;}
        internal bool Intersects(float x,float y,float w,float h)=>
            Right>X && Bottom>Y && x<Right+Gap && x+w>X-Gap && y<Bottom+Gap && y+h>Y-Gap;
    }
    internal static bool Dock(float w,float h,float width,float height,Bounds[] panels,out float x,out float y){
        var craft=panels[0];
        float limitX=w-width-Left,limitY=h-height-Left;
        float x0=craft.Right+Gap;
        float y0=Math.Min(limitY,Math.Max(Left,craft.Bottom-height));
        // Try the side facing the world first. Never cover recipes or open containers.
        for(int i=0;i<8;i++){
            x=i switch {
                0 or 2=>x0,
                1 or 3=>craft.X-Gap-width,
                4 or 5=>limitX,
                _=>Left
            };
            y=i switch {
                0 or 1=>y0,
                2 or 3=>Math.Max(Left,craft.Y),
                4 or 6=>Math.Min(limitY,Math.Max(Left,h*.54f-height*.5f)),
                _=>Math.Max(Left,h*.25f)
            };
            if(x<Left || y<Left || x>limitX || y>limitY)continue;
            bool free=true;
            foreach(var panel in panels)if(panel.Intersects(x,y,width,height)){free=false;break;}
            if(free)return true;
        }
        x=y=0;return false;
    }
    // Rope uses screen pixels (origin at the bottom left), independent of the normal HUD.
    internal static Bounds RopeFrame(float x,float y,float span,float screenHeight,out float scale,out bool below){
        scale=Math.Max(.8f,Math.Min(1.65f,screenHeight/1080f));
        float half=58*scale,dy=Math.Max(38*scale,span*.5f+9*scale);
        below=y+dy+26*scale>screenHeight;
        return new Bounds(x-half,y-dy-(below?26*scale:0),x+half,y+dy+(below?0:26*scale));
    }
    internal static float Height(int count,bool heading)=>2*Padding+Row*count+(heading?Header:0);
    internal static float Top(float screen,float height)=>Math.Max(8,Math.Min(screen-8-height,screen*.54f-height*.5f));
    internal static float Width(float key,float text,float title)=>
        Math.Max(208,Math.Min(288,2*Padding+Math.Max(title,key+9+text)));
}
}
