using System;
using System.Diagnostics;
using System.Threading;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Controls;
using System.Reflection;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Runtime.InteropServices;
[assembly: AssemblyVersion("1.4.0.0")]
[assembly: AssemblyProduct("Token Pulse")]
[assembly: AssemblyFileVersion("1.4.0.0")]


partial class Panel {
    [StructLayout(LayoutKind.Sequential)] struct RectI {public int left,top,right,bottom;}
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr w,out RectI rect);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr w,out int pid);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr w);
    [DllImport("user32.dll")] static extern bool IsWindow(IntPtr w);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr w,int index);
    [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr w,int index,int value);
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    static string root=Program.Root;
    static Reader reader=new Reader();
    static EventWaitHandle quit, bring, compare, reload, outlook;
    PriceBook book=new PriceBook(PriceBook.Home);
    CompareWindow details;
    bool syncing, standalone;
    IntPtr host,hwnd;
    double dx=19,dy=80;
    bool refreshOnShow,scanning,dataDirty;
    readonly Reader scanner=new Reader();
    DateTime lastDate=DateTime.Today;
    public Panel(){
        // A normal opaque DWM surface avoids resizing a per-pixel layered bitmap on every frame.
        WindowStyle=WindowStyle.None; AllowsTransparency=false; Background=B("#15192E");
        Title="Token Pulse";Width=W;Height=H;ShowInTaskbar=false;ShowActivated=false;
        ResizeMode=ResizeMode.NoResize;Topmost=true;
        Content=new Viewbox{Child=frame,Stretch=Stretch.Uniform};
        TextOptions.SetTextFormattingMode(this,TextFormattingMode.Ideal);
        SetupSize();
        SourceInitialized+=delegate{
            hwnd=new WindowInteropHelper(this).Handle;
            var target=HwndSource.FromHwnd(hwnd).CompositionTarget;
            if(target!=null)target.BackgroundColor=Color.FromRgb(21,25,46);
            int rounded=2; // DWMWA_WINDOW_CORNER_PREFERENCE, available on Windows 11
            DwmSetWindowAttribute(hwnd,33,ref rounded,sizeof(int));
            SetWindowLong(hwnd,-20,GetWindowLong(hwnd,-20)|0x08000000|0x80);
        };
        Draw();
    }
    static bool IsCodex(IntPtr w){
        int id; GetWindowThreadProcessId(w,out id);
        try{
            using(var p=Process.GetProcessById(id)){
                if(!p.ProcessName.Equals("ChatGPT",StringComparison.OrdinalIgnoreCase) && !p.ProcessName.Equals("Codex",StringComparison.OrdinalIgnoreCase))return false;
                string file=p.MainModule.FileName;
                return file.IndexOf(@"\OpenAI.Codex_",StringComparison.OrdinalIgnoreCase)>=0 || file.EndsWith(@"\Codex.exe",StringComparison.OrdinalIgnoreCase);
            }
        }catch{return false;}
    }
    IntPtr lastWindow;
    void Follow(){
        if(standalone || Interacting)return;
        IntPtr fg=GetForegroundWindow();
        if(fg!=lastWindow && fg!=hwnd){
            lastWindow=fg;
            if(IsCodex(fg))host=fg;
        }
        RectI rect;
        if(host==IntPtr.Zero || (fg!=host && fg!=hwnd) || IsIconic(host) || !IsWindow(host) || !GetWindowRect(host,out rect) || rect.right-rect.left<230){
            if(IsVisible)Hide();
            return;
        }
        var source=HwndSource.FromHwnd(hwnd);
        if(source==null || source.CompositionTarget==null)return;
        SetArea(rect,source.CompositionTarget.TransformFromDevice);
        Fit();
        if(!IsVisible){Show();refreshOnShow=true;}
    }
    void RefreshDetails(){
        if(updateModelBadge!=null)updateModelBadge();
        if(details==null)return;
        if(Interacting){dataDirty=true;return;}
        details.RenderData();
    }
    void FlushData(){
        if(Interacting || !dataDirty)return;
        dataDirty=false;
        if(IsVisible)Draw();
        RefreshDetails();
    }
    void Scan(bool force){
        if(scanning){dataDirty|=force;return;}
        scanning=true;
        // The worker owns the incremental log cache. It replaces, never mutates,
        // a published list. The next scan starts only after the UI has accepted it.
        ThreadPool.QueueUserWorkItem(delegate{
            bool success=true;
            try{scanner.Refresh(root);}catch(Exception){success=false;}
            if(Dispatcher.HasShutdownStarted)return;
            Dispatcher.BeginInvoke(DispatcherPriority.Background,new Action(delegate{
                scanning=false;
                if(success){
                    reader.reviews=scanner.reviews;
                    dataDirty|=force || reader.rows!=scanner.rows || reader.asof!=scanner.asof || reader.skipped!=scanner.skipped;
                    reader.rows=scanner.rows;reader.asof=scanner.asof;reader.quota=scanner.quota;reader.skipped=scanner.skipped;
                }else{reader.skipped=Math.Max(reader.skipped,1);dataDirty=true;}
                FlushData();
            }));
        });
    }
    void OpenDetails(){
        if(details==null){
            details=new CompareWindow(reader,scope,()=>book,()=>syncing,RefreshPrices,TogglePrediction,SourcePage,OpenNews);
            details.SetForecast(forecast);
            details.Closed+=delegate{
                details=null;
                if(standalone && news==null)Close();
            };
            details.Show();
        }
        if(details.WindowState==WindowState.Minimized)details.WindowState=WindowState.Normal;
        details.Activate();
    }
    void RefreshPrices(bool force){
        if(syncing || (!force && !book.Due()))return;
        syncing=true;
        RefreshDetails();
        ThreadPool.QueueUserWorkItem(delegate{
            PriceBook next=null;
            try{next=PriceBook.Update(force);}catch(Exception){}
            Dispatcher.BeginInvoke(new Action(delegate{
                syncing=false;
                if(next!=null){
                    book.feeds=next.feeds;book.models=next.models;book.warning=next.warning;
                }else book.warning="刷新未完成，保留原价表。";
                RefreshDetails();
                if(book.Due() && book.warning==null)RefreshPrices(false);
            }));
        });
    }
    void RunPanel(bool showOutlook=false){
        new WindowInteropHelper(this).EnsureHandle();
        if(showOutlook)OpenNews();else if(standalone)OpenDetails();else Follow();
        Scan(true);PollForecast();
        RefreshPrices(false);
        var clock=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(160)};
        int ticks=0;
        clock.Tick+=delegate{
            if(quit.WaitOne(0)){Close();return;}
            if(bring.WaitOne(0)){standalone=false;if(small)Toggle();}
            if(compare.WaitOne(0))OpenDetails();
            if(outlook.WaitOne(0))OpenNews();
            if(reload.WaitOne(0)){
                book=new PriceBook(PriceBook.Home);
                RefreshDetails();
            }
            if(!standalone)Follow();
            else if(details==null && news==null){Close();return;}
            ticks++;
            TickForecast();
            if(ticks%10==0)PollForecast();
            if(ticks%180==0 && !Interacting)RefreshPrices(false);
            if((ticks%13!=0 && !refreshOnShow) || (!IsVisible && details==null) || Interacting)return;
            bool force=refreshOnShow || lastDate!=DateTime.Today || ticks%390==0 || IsExpiring(300) || IsExpiring(10080);
            refreshOnShow=false;lastDate=DateTime.Today;
            Scan(force);
        };
        clock.Start();
    }
    bool IsExpiring(int window){
        var reset=reader.quota.Find(window).Reset;
        return reset.HasValue && reset.Value<=DateTime.Now && reset.Value>DateTime.Now.AddSeconds(-5);
    }
    void LayoutPanel(double w,double h){
        Width=w;Height=h;SetSurface(w,h);Draw();
    }
    void Save(string file){
        var visual=(Viewbox)Content;
        visual.Measure(new Size(Width,Height));visual.Arrange(new Rect(0,0,Width,Height));visual.UpdateLayout();
        var target=new RenderTargetBitmap((int)Width*2,(int)Height*2,192,192,PixelFormats.Pbgra32);target.Render(visual);
        var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(target));
        using(var fs=File.Create(file))enc.Save(fs);
    }
    public static int Desktop(string[] args){
        const string name=Program.Prefix;
        string mode=args.Length>0?args[0]:"";
        SetProcessDPIAware();
        if(mode=="--preview" && args.Length==2){
            reader.Refresh(root);var p=new Panel();p.Save(args[1]+".png");
            p.chart=3;p.Draw();p.Save(args[1]+"-writes.png");
            p.scope=1;p.chart=2;p.bars=true;p.LayoutPanel(490,536);p.Save(args[1]+"-week.png");
            p.focusChart=true;p.bars=false;p.chart=2;p.LayoutPanel(278,570);p.Save(args[1]+"-tall.png");
            p.small=true;p.LayoutPanel(W,64);p.Save(args[1]+"-mini.png");return 0;
        }
        bool first;
        bring=new EventWaitHandle(false,EventResetMode.AutoReset,name+"Show",out first);
        bool newHandle;
        compare=new EventWaitHandle(false,EventResetMode.AutoReset,name+"Compare",out newHandle);
        outlook=new EventWaitHandle(false,EventResetMode.AutoReset,name+"Outlook");
        if(!first){
            if(newHandle)MessageBox.Show("旧版 Token Pulse 正在运行。请先关闭旧版悬浮窗，再启动新版。","Token Pulse");
            else (mode=="--outlook"?outlook:mode=="--compare"?compare:bring).Set();
            return 0;
        }
        reload=new EventWaitHandle(false,EventResetMode.AutoReset,name+"Reload");
        quit=new EventWaitHandle(false,EventResetMode.AutoReset,name+"Quit");
        var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
        var panel=new Panel{standalone=mode=="--compare" || mode=="--outlook"};panel.ReadSettings();panel.Closed+=delegate{app.Shutdown();};
        panel.RunPanel(mode=="--outlook");app.Run();return 0;
    }
}
