using System;
using System.IO;
using System.Threading;
using System.Text;
using System.Runtime.CompilerServices;

static class Program {
    public const string Prefix=@"Local\TokenPulse.Desktop.";
    public static readonly string Root=Environment.GetEnvironmentVariable("CODEX_HOME")??
        Path.Combine(Environment.GetEnvironmentVariable("USERPROFILE")??Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".codex");
    static void PrintJson(string json){
        // Keep WinExe output readable in Windows PowerShell even on non-UTF-8 consoles.
        var ascii=new StringBuilder(json.Length);
        foreach(char c in json){if(c<128)ascii.Append(c);else ascii.Append("\\u").Append(((int)c).ToString("x4"));}
        Console.WriteLine(ascii.ToString());
    }
    [STAThread] static int Main(string[] args){
        var mode=args.Length>0?args[0]:"";
        if(mode=="--json"){
            var reader=new Reader();reader.Refresh(Root);
            PrintJson(reader.Json(new PriceBook(PriceBook.Home),ResetForecast.Load().Json(PriceBook.Now())));return 0;
        }
        if(mode=="--forecast"){
            PrintJson(PriceBook.Serializer().Serialize(ResetForecast.Update().Json(PriceBook.Now())));return 0;
        }
        if(mode=="--refresh-prices" || mode=="--update-if-due"){
            var book=PriceBook.Update(mode=="--refresh-prices");
            PrintJson(PriceBook.Serializer().Serialize(book.Status()));
            EventWaitHandle signal;
            if(EventWaitHandle.TryOpenExisting(Prefix+"Reload",out signal))using(signal)signal.Set();
            return 0;
        }
        if(mode=="--close" || mode=="--status"){
            EventWaitHandle e;
            if(EventWaitHandle.TryOpenExisting(Prefix+"Quit",out e)){
                using(e)if(mode=="--close")e.Set();
                Console.WriteLine(mode=="--close"?"Closing":"Running");
            }else Console.WriteLine("Stopped");
            return 0;
        }
        return Desktop(args);
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    static int Desktop(string[] args){return Panel.Desktop(args);}
}
