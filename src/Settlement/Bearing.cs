using System;

namespace Settlement {
// No Unity dependencies. X/Z use island units. Screen axes point right and up.
internal static class Bearing {
    internal const float Arrival=5f;
    internal static float Units(float dx,float dz)=>(float)Math.Sqrt(dx*dx+dz*dz);
    internal static float Angle(float screenX,float screenY)=>
        (float)(Math.Atan2(-screenX,screenY)*180.0/Math.PI);
    internal static float WorldX(float x,float size)=>x/size*1000f-500f;
    internal static float WorldZ(float y,float size)=>500f-y/size*1000f;
    internal static bool OnMap(float x,float y,float size)=>x>=0 && y>=0 && x<=size && y<=size;
    internal static bool Snap(float dx,float dy)=>dx*dx+dy*dy<=17*17;
}
}
