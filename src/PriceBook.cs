using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

public class PriceSettings {
    public int hours=6;
    public List<Site> sites=new List<Site>();
    public static PriceSettings Defaults(){
        var p=new PriceSettings();
        p.sites.Add(new Site{name="LiteLLM 公开价",url=PriceFeeds.Reference});
        return p;
    }
    public static PriceSettings FromLegacy(PriceSettings old){
        // Do not import unrelated network endpoints or overwrite the previous version's settings.
        var p=new PriceSettings{hours=old.hours};
        p.sites.AddRange(old.sites.Where(s=>s.url==PriceFeeds.Reference || s.url==""));
        if(!p.sites.Any(s=>s.url==PriceFeeds.Reference && s.multiplier==1 && s.manual.Count==0)){
            var baseline=Defaults().sites.Single();
            int n=2;
            while(p.sites.Any(s=>String.Equals(s.name,baseline.name,StringComparison.OrdinalIgnoreCase)))
                baseline.name="LiteLLM 公开价 "+n++;
            p.sites.Insert(0,baseline);
        }
        return p;
    }
    public Site NewComparison(){
        var source=sites.FirstOrDefault(s=>s.url==PriceFeeds.Reference);
        var site=new Site{url=PriceFeeds.Reference};
        if(source!=null){
            site.currency=source.currency;
            site.yuanPerUsd=source.yuanPerUsd;
        }
        return site;
    }
}
public class FeedState {
    public Catalog data;
    public bool bundled;
    public string error;
    public long tried, updated;
    public bool Due(long now,int hours){
        return hours>0 && (tried<=0 || now<tried || now-tried>=hours*3600L);
    }
    public static string Date(long time){
        return time<=0?null:DateTimeOffset.FromUnixTimeSeconds(time).LocalDateTime.ToString("yyyy-MM-dd HH:mm:ss zzz");
    }
    public FeedState Refresh(string url,Func<string,string> fetch,long now){
        var next=new FeedState{tried=now,data=data,updated=updated,bundled=bundled};
        try{
            var catalog=PriceFeeds.Parse(fetch(url));
            if(data!=null && (catalog.kind!=data.kind || catalog.currency!=data.currency))
                throw new InvalidDataException("价表格式或币种变化，请核实来源");
            next.data=catalog;next.updated=now;next.bundled=false;
        }catch(WebException e){
            using(var response=e.Response as HttpWebResponse){
                next.error=response==null?"无法连接或请求超时":"HTTP "+(int)response.StatusCode+
                    ((int)response.StatusCode==403 || (int)response.StatusCode==401?" · 未获公开访问权限":"");
            }
        }catch(InvalidDataException e){next.error=e.Message;}
        catch(Exception){next.error="读取价表失败，请检查网络或数据格式";}
        return next;
    }
}

class PriceBook {
    public static readonly string Home=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"TokenPulse");
    readonly string folder;
    public PriceSettings settings;
    public ModelDirectory models=new ModelDirectory();
    public string warning;
    public Dictionary<string,FeedState> feeds=new Dictionary<string,FeedState>();
    public static JavaScriptSerializer Serializer(){return new JavaScriptSerializer{MaxJsonLength=32*1024*1024,RecursionLimit=48};}
    public static long Now(){return DateTimeOffset.UtcNow.ToUnixTimeSeconds();}
    static T Load<T>(string path){
        return Serializer().Deserialize<T>(File.ReadAllText(path,Encoding.UTF8));
    }
    void Write(string leaf,object value){
        Directory.CreateDirectory(folder);
        var file=Path.Combine(folder,leaf);
        var temp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            File.WriteAllText(temp,Serializer().Serialize(value),new UTF8Encoding(false));
            if(File.Exists(file))File.Replace(temp,file,null);else File.Move(temp,file);
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }
    public PriceBook(string path,bool useStarter=true){
        folder=path;
        var saved=Path.Combine(folder,"model-index.json");
        var bundled=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"starter-models.json");
        if(useStarter && File.Exists(bundled))try{models=ModelDirectory.Read(bundled);}catch(Exception){}
        if(File.Exists(saved))try{models=ModelDirectory.Read(saved);}catch(Exception){models.warning="模型缓存读取失败，请刷新";}
        string cfg=Path.Combine(folder,"public-sites.json"),legacy=Path.Combine(folder,"sites.json");
        string cache=Path.Combine(folder,"public-prices.json");
        if(!File.Exists(cache))cache=Path.Combine(folder,"prices.json");
        try{
            bool upgrade=!File.Exists(cfg) && File.Exists(legacy);
            settings=upgrade?PriceSettings.FromLegacy(Load<PriceSettings>(legacy)):
                File.Exists(cfg)?Load<PriceSettings>(cfg):PriceSettings.Defaults();
            Validate(settings);
        }catch(Exception){
            settings=new PriceSettings{hours=0};
            warning="站点设置无法读取，已暂停查价。请检查本地站点设置文件";
        }
        try{
            if(File.Exists(cache)){
                var loaded=Load<Dictionary<string,FeedState>>(cache);
                foreach(var url in Urls()){
                    FeedState f;
                    if(loaded.TryGetValue(url,out f) && f!=null && f.tried>=0 && f.tried<=253390000000L && f.updated>=0 && f.updated<=253390000000L &&
                       (f.data==null || (f.data.prices!=null && f.data.groups!=null &&
                        f.data.prices.All(p=>p!=null && p.model!=null && p.Valid()))))feeds[url]=f;
                }
            }
        }catch(Exception){warning="本地价表缓存无法读取，请刷新价格。";}
        string starter=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"starter-prices.json");
        if(useStarter && File.Exists(starter) && Urls().Contains(PriceFeeds.Reference) && State(PriceFeeds.Reference).data==null){
            try{
                var initial=Load<Dictionary<string,FeedState>>(starter);
                foreach(string url in Urls()){
                    FeedState source;var state=State(url);
                    if(state.data!=null || !initial.TryGetValue(url,out source))continue;
                    state.data=source.data;state.updated=source.updated;state.bundled=true;
                    feeds[url]=state;
                }
            }catch(Exception){warning="附带的参考价表不可用，请联网刷新。";}
        }
    }
    static void Validate(PriceSettings p){
        if(p==null || p.hours<0 || p.hours>720 || p.sites==null ||
            p.sites.Any(s=>s==null || !s.Valid()) ||
            p.sites.GroupBy(s=>s.name,StringComparer.OrdinalIgnoreCase).Any(g=>g.Count()>1))
            throw new ArgumentException("请检查站点名、币种、倍率及单价，站名不能重复。");
        foreach(var s in p.sites)s.url=PriceFeeds.Normalize(s.url);
    }
    public void Save(PriceSettings next){
        Validate(next);Write("public-sites.json",next);settings=next;warning=null;
    }
    public PriceSettings Copy(){
        return Serializer().Deserialize<PriceSettings>(Serializer().Serialize(settings));
    }
    public string[] Urls(){
        return settings.sites.Select(s=>s.url).Where(s=>!String.IsNullOrEmpty(s)).Distinct().ToArray();
    }
    public FeedState State(string url){
        FeedState state;
        return feeds.TryGetValue(url,out state)?state:new FeedState();
    }
    public bool Due(){
        return models.Due(Now(),settings.hours) || Urls().Any(u=>State(u).Due(Now(),settings.hours));
    }
    public Pricing Get(Site site){return new Pricing(site,State(site.url));}
    public List<Estimate> Compare(List<ModelUsage> models){
        var estimates=settings.sites.Select(s=>Get(s).Compare(models)).ToList();
        Estimate.Differences(estimates);
        return estimates;
    }
    public object Status(){
        return new {auto_hours=settings.hours,warning,model_directory=models.Status(Now()),sites=settings.sites.Select(s=>{
            var p=Get(s);var f=p.state;
            return new {s.name,s.url,s.multiplier,s.currency,s.yuanPerUsd,p.group,group_ratio=p.ratio,
                type=p.data==null?null:p.data.kind,model_count=p.data==null?0:p.data.prices.Count,manual_prices=s.manual.Count,
                tried_local=FeedState.Date(f.tried),updated_local=FeedState.Date(f.updated),f.error,p.issue,f.bundled,
                next_check_local=s.url=="" || settings.hours==0 || f.tried==0?null:FeedState.Date(f.tried+settings.hours*3600L),
                stale=f.data!=null && (f.bundled || f.error!=null || f.Due(Now(),settings.hours))};
        }).ToArray()};
    }
    // Work on a separate snapshot. Never hold the UI thread while waiting on the network.
    public static PriceBook Update(bool force){
        using(var gate=new Mutex(false,@"Local\TokenPulse.PriceUpdate")){
            bool acquired=false;
            try{
                try{acquired=gate.WaitOne(0);}catch(AbandonedMutexException){acquired=true;}
                var next=new PriceBook(Home);
                if(!acquired){next.warning="另一个窗口正在刷新，请稍后再试。";return next;}
                long now=Now();
                System.Threading.Tasks.Parallel.Invoke(
                    ()=>next.RefreshModels(force,PriceFeeds.Fetch,now),
                    ()=>next.Refresh(force,PriceFeeds.Fetch,now));
                return next;
            }finally{if(acquired)gate.ReleaseMutex();}
        }
    }
    public void RefreshModels(bool force,Func<string,string> fetch,long now){
        if(!models.Refresh(force,settings.hours,now,fetch))return;
        try{Write("model-index.json",models);}catch(Exception){models.warning="模型缓存写入失败";}
    }
    public void Refresh(bool force,Func<string,string> fetch,long now){
        var due=Urls().Where(u=>force || State(u).Due(now,settings.hours)).ToArray();
        if(due.Length==0)return;
        var results=new FeedState[due.Length];
        System.Threading.Tasks.Parallel.For(0,due.Length,new System.Threading.Tasks.ParallelOptions{MaxDegreeOfParallelism=3},i=>{
            results[i]=State(due[i]).Refresh(due[i],fetch,now);
        });
        for(int i=0;i<due.Length;i++)feeds[due[i]]=results[i];
        try{Write("public-prices.json",feeds);}
        catch(Exception){warning="本次已查询，价表缓存写入失败。";}
    }
}
