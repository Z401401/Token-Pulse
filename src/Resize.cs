using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Threading;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Diagnostics;

partial class Panel {
    [StructLayout(LayoutKind.Sequential)] struct PixelPoint {public int x,y;}
    [DllImport("user32.dll")] static extern bool GetCursorPos(out PixelPoint point);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h,IntPtr after,int x,int y,int w,int height,uint flags);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr w,int attribute,ref int value,int size);

    double wantedW=W,wantedH=H,unitX=1,unitY=1;
    int dirX,dirY;
    Bounds area=new Bounds(0,0,2000,2000),shown=new Bounds(0,0,W,H),start;
    PixelPoint pointerStart;
    RectI lastPixels;
    bool placed,renderHook,savePending,dragging;
    readonly Stopwatch timer=Stopwatch.StartNew();
    readonly FrameMotion motion=new FrameMotion();
    readonly DispatcherTimer saveDelay=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(300)};
    bool Interacting {get{return dragging || motion.Zooming;}}
    static readonly string settings=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"TokenPulse","window.txt");

    void ReadSettings(){
        try{
            var parts=File.ReadAllLines(settings);
            if(parts.Length!=4)return;
            var num=Array.ConvertAll(parts,x=>double.Parse(x,CultureInfo.InvariantCulture));
            if(Array.Exists(num,x=>Double.IsNaN(x)||Double.IsInfinity(x)))return;
            wantedW=WindowGeometry.Clamp(num[0],WindowGeometry.MinW,32768);
            wantedH=WindowGeometry.Clamp(num[1],WindowGeometry.MinH,32768);
            dx=WindowGeometry.Clamp(num[2],0,32768);dy=WindowGeometry.Clamp(num[3],0,32768);
        }catch(IOException){}catch(UnauthorizedAccessException){}catch(FormatException){}catch(OverflowException){}
    }
    void Persist(){
        saveDelay.Stop();
        if(!savePending)return;
        if(Interacting && IsLoaded){saveDelay.Start();return;}
        savePending=false;
        try{
            Directory.CreateDirectory(Path.GetDirectoryName(settings));
            File.WriteAllLines(settings,Array.ConvertAll(new[]{wantedW,wantedH,dx,dy},x=>x.ToString("0.##",CultureInfo.InvariantCulture)));
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
    void Remember(bool resized){
        if(resized){wantedW=shown.W;if(!small)wantedH=shown.H;}
        dx=Math.Max(0,area.Right+8-shown.Right);
        dy=Math.Max(0,shown.Y-area.Y+10);
        savePending=true;saveDelay.Stop();saveDelay.Start();
    }
    void SetArea(RectI r,Matrix units){
        unitX=units.M11;unitY=units.M22;
        area=new Bounds(r.left*unitX+8,r.top*unitY+10,Math.Max(1,(r.right-r.left)*unitX-16),Math.Max(1,(r.bottom-r.top)*unitY-20));
    }
    // One native move + resize per frame. Round the two edges, not the origin
    // and size independently, to keep the stationary edge still at 125/150% DPI.
    void Present(Bounds b){
        var pixels=new RectI{left=(int)Math.Round(b.X/unitX),top=(int)Math.Round(b.Y/unitY),
            right=(int)Math.Round(b.Right/unitX),bottom=(int)Math.Round(b.Bottom/unitY)};
        int w=Math.Max(1,pixels.right-pixels.left),h=Math.Max(1,pixels.bottom-pixels.top);
        if(placed && lastPixels.left==pixels.left && lastPixels.top==pixels.top &&
           lastPixels.right==pixels.right && lastPixels.bottom==pixels.bottom)return;
        // SWP_NOZORDER | SWP_NOACTIVATE | SWP_NOOWNERZORDER
        if(!SetWindowPos(hwnd,IntPtr.Zero,pixels.left,pixels.top,w,h,0x0214))return;
        if((!placed || w!=lastPixels.right-lastPixels.left || h!=lastPixels.bottom-lastPixels.top) && !Interacting){
            FinishPlot();if(clearHover!=null)clearHover();
        }
        placed=true;lastPixels=pixels;
        shown=new Bounds(pixels.left*unitX,pixels.top*unitY,w*unitX,h*unitY);
        SetSurface(shown.W,shown.H);
    }
    void Fit(){
        Present(WindowGeometry.Fit(area,wantedW,wantedH,dx-8,dy-10,small));
    }
    void Toggle(){
        StopMotion();small=!small;
        Fit();Draw();
    }
    void Edges(Point pt,out int x,out int y){
        bool corner=pt.X>shown.W-25 && pt.Y>shown.H-25;
        x=pt.X<7?-1:pt.X>shown.W-7||corner?1:0;
        y=small?0:pt.Y<7?-1:pt.Y>shown.H-7||corner?1:0;
    }
    void WatchFrames(){
        if(renderHook)return;
        renderHook=true;CompositionTarget.Rendering+=OnFrame;
    }
    void StopMotion(){
        if(renderHook){CompositionTarget.Rendering-=OnFrame;renderHook=false;}
        motion.Cancel();
    }
    void OnFrame(object sender,EventArgs e){
        if(dragging){
            if(motion.Consume())MovePointer();
        }else if(motion.Zooming){
            Present(motion.Advance(timer.Elapsed.TotalMilliseconds));
            if(!motion.Zooming){
                StopMotion();Remember(true);FlushData();
            }
        }else StopMotion();
    }
    void MovePointer(){
        PixelPoint pt;
        if(!GetCursorPos(out pt))return;
        Present(WindowGeometry.Drag(area,start,dirX,dirY,(pt.x-pointerStart.x)*unitX,(pt.y-pointerStart.y)*unitY,small));
    }
    void BeginMove(MouseButtonEventArgs e){
        if(!GetCursorPos(out pointerStart))return;
        if(motion.Zooming)Remember(true);
        StopMotion();
        FinishPlot();if(clearHover!=null)clearHover();
        start=shown;
        dragging=CaptureMouse();
        if(dragging){WatchFrames();e.Handled=true;}
    }
    void EndMove(bool final){
        if(!dragging)return;
        if(final)MovePointer();
        dragging=false;StopMotion();
        if(IsMouseCaptured)ReleaseMouseCapture();
        Remember(dirX!=0 || dirY!=0);
        FlushData();Follow();
    }
    void SetupSize(){
        frame.Cursor=Cursors.SizeAll;
        saveDelay.Tick+=delegate{Persist();};
        Closed+=delegate{dragging=false;StopMotion();FinishPlot();Persist();};
        PreviewMouseLeftButtonDown+=(s,e)=>{
            Edges(e.GetPosition(this),out dirX,out dirY);
            if(dirX==0 && dirY==0)return;
            e.Handled=true;
            if(e.ClickCount==2){
                StopMotion();wantedW=W;wantedH=H;Fit();Remember(false);FlushData();return;
            }
            BeginMove(e);
        };
        MouseLeftButtonDown+=(s,e)=>{
            if(e.Handled)return;
            if(e.ClickCount==2){Toggle();return;}
            dirX=dirY=0;BeginMove(e);
        };
        PreviewMouseMove+=(s,e)=>{
            if(dragging){
                if(e.LeftButton==MouseButtonState.Released){EndMove(true);return;}
                motion.Request();return;
            }
            int x,y;Edges(e.GetPosition(this),out x,out y);
            ForceCursor=x!=0 || y!=0;
            Cursor=!ForceCursor?Cursors.SizeAll:x==0?Cursors.SizeNS:y==0?Cursors.SizeWE:x==y?Cursors.SizeNWSE:Cursors.SizeNESW;
        };
        PreviewMouseLeftButtonUp+=(s,e)=>{
            if(!dragging)return;
            EndMove(true);e.Handled=true;
        };
        LostMouseCapture+=delegate{if(!IsMouseCaptured)EndMove(false);};
        PreviewMouseWheel+=(s,e)=>{
            if(dragging || (Keyboard.Modifiers & ModifierKeys.Control)==0)return;
            PixelPoint pt;if(!GetCursorPos(out pt))return;
            FinishPlot();if(clearHover!=null)clearHover();
            var basis=motion.Zooming?motion.Target:shown;
            Bounds target=WindowGeometry.Zoom(area,basis,pt.x*unitX,pt.y*unitY,e.Delta/120.0,small);
            if(SystemParameters.ClientAreaAnimation){
                motion.StartZoom(shown,target,timer.Elapsed.TotalMilliseconds);WatchFrames();
            }else{Present(target);Remember(true);}
            e.Handled=true;
        };
    }
}
