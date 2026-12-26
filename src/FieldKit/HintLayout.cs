using System;
namespace FieldKit {
// Units match the 900-high canvas. Reserve the top and bottom for the stock HUD.
internal static class HintLayout {
    internal const float Left=14,Padding=10,Row=34,Header=28;
    internal const byte Opacity=186;
    internal static float Height(int count,bool heading)=>2*Padding+Row*count+(heading?Header:0);
    internal static float Top(float screen,float height)=>Math.Max(8,Math.Min(screen-8-height,screen*.54f-height*.5f));
    internal static float Width(float key,float text,float title)=>
        Math.Max(208,Math.Min(288,2*Padding+Math.Max(title,key+9+text)));
}
}
