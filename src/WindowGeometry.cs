using System;

// Coordinates in device-independent units. Keep mouse deltas relative to the initial
// screen position, so moving the window under the pointer cannot feed back into sizing.
internal struct Bounds {
    public readonly double X,Y,W,H;
    public Bounds(double x,double y,double w,double h){X=x;Y=y;W=w;H=h;}
    public double Right {get{return X+W;}}
    public double Bottom {get{return Y+H;}}
    public Bounds Blend(Bounds target,double fraction){
        return new Bounds(X+(target.X-X)*fraction,Y+(target.Y-Y)*fraction,
            W+(target.W-W)*fraction,H+(target.H-H)*fraction);
    }
}

internal static class WindowGeometry {
    public const int BaseW=326,BaseH=707;
    public const double MinW=200,MinH=280;
    public static double Clamp(double x,double lo,double hi){
        return Math.Min(hi,Math.Max(lo,x));
    }
    public static double MiniHeight(double width,double limit){
        return Math.Min(limit,Math.Min(128,width*64/BaseW));
    }
    public static Bounds Inside(Bounds area,double x,double y,double w,double h){
        return new Bounds(Clamp(x,area.X,area.Right-w),Clamp(y,area.Y,area.Bottom-h),w,h);
    }
    public static Bounds Fit(Bounds area,double w,double h,double right,double top,bool mini){
        w=Clamp(w,MinW,area.W);
        h=mini?MiniHeight(w,area.H):Clamp(h,MinH,area.H);
        return Inside(area,area.Right-w-right,area.Y+top,w,h);
    }
    public static Bounds Drag(Bounds area,Bounds start,int horizontal,int vertical,double dx,double dy,bool mini){
        if(horizontal==0 && vertical==0)
            return Inside(area,start.X+dx,start.Y+dy,start.W,start.H);
        double w=Clamp(start.W+horizontal*dx,MinW,area.W);
        double h=mini?MiniHeight(w,area.H):Clamp(start.H+vertical*dy,MinH,area.H);
        return Inside(area,horizontal<0?start.Right-w:start.X,vertical<0?start.Bottom-h:start.Y,w,h);
    }
    public static Bounds Zoom(Bounds area,Bounds start,double mouseX,double mouseY,double steps,bool mini){
        double lo=MinW/start.W,hi=area.W/start.W;
        if(!mini){lo=Math.Max(lo,MinH/start.H);hi=Math.Min(hi,area.H/start.H);}
        double factor=Clamp(Math.Pow(1.08,steps),Math.Min(1,lo),Math.Max(1,hi));
        double w=start.W*factor,h=mini?MiniHeight(w,area.H):start.H*factor;
        double x=start.X+Clamp((mouseX-start.X)/start.W,0,1)*(start.W-w);
        double y=start.Y+Clamp((mouseY-start.Y)/start.H,0,1)*(start.H-h);
        return Inside(area,x,y,w,h);
    }
    public static void Surface(double width,double height,bool mini,out double extraX,out double extraY){
        double scale=mini?height/64:Math.Min(width/BaseW,height/BaseH);
        extraX=Math.Max(0,width/scale-BaseW);
        extraY=mini?0:Math.Max(0,height/scale-BaseH);
    }
    public static Bounds Bar(int i,int count,double ratio,double left,double top,double width,double height){
        double step=width/count,w=Math.Min(40,step*.59);
        double h=ratio<=0?0:Math.Max(1,height*ratio);
        return new Bounds(left+step*(i+.5)-w/2,top+height-h,w,h);
    }
}

// A position or size consists of a base length plus a share of the surplus space.
// Horizontal and vertical bindings use their own axis. Only changing bindings run.
internal struct Length {
    public readonly double Base,Share;
    public Length(double basis,double share){Base=basis;Share=share;}
    public double At(double extra){return Base+Share*extra;}
    public static implicit operator Length(double n){return new Length(n,0);}
    public static Length operator +(Length a,Length b){return new Length(a.Base+b.Base,a.Share+b.Share);}
    public static Length operator -(Length a,Length b){return new Length(a.Base-b.Base,a.Share-b.Share);}
    public static Length operator *(Length a,double n){return new Length(a.Base*n,a.Share*n);}
    public static Length operator /(Length a,double n){return new Length(a.Base/n,a.Share/n);}
}

// Input can arrive much faster than the display. Each frame consumes at most one
// pointer update; mouse-up explicitly flushes the final coordinates.
internal sealed class FrameMotion {
    public bool Pending {get;private set;}
    public bool Zooming {get;private set;}
    public Bounds Target {get;private set;}
    Bounds from;
    double started;
    public void Request(){Pending=true;}
    public bool Consume(){
        if(!Pending)return false;
        Pending=false;return true;
    }
    public void StartZoom(Bounds start,Bounds target,double time){
        from=start;Target=target;started=time;Zooming=true;
    }
    public Bounds Advance(double time){
        double t=WindowGeometry.Clamp((time-started)/110.0,0,1);
        if(t>=1){Zooming=false;return Target;}
        double inverse=1-t;
        return from.Blend(Target,1-inverse*inverse*inverse);
    }
    public void Cancel(){Pending=Zooming=false;}
}
