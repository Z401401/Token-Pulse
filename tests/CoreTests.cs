using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Globalization;
using System.Threading;
using System.Web.Script.Serialization;

class CoreTests {
    static int passed;
    static void Check(bool ok,string message){
        if(!ok)throw new Exception(message);
        passed++;
    }
    static void Reject(Action a,string message){
        bool rejected=false;
        try{a();}catch(Exception){rejected=true;}
        Check(rejected,message);
    }
    static readonly JavaScriptSerializer js=PriceBook.Serializer();
    static readonly string path=Path.Combine(Path.GetTempPath(),"PulseTest-"+Guid.NewGuid().ToString("N"));
    static string Context(string name){
        return js.Serialize(new {type="turn_context",payload=new {model=name}});
    }
    static string Record(DateTime at,long total,long input,long output,long? cached,long? write,string model=null){
        return js.Serialize(new {type="event_msg",timestamp=new DateTimeOffset(at).ToString("o"),
            payload=new {type="token_count",model,info=new {
                last_token_usage=new {input_tokens=input,output_tokens=output,cache_read_input_tokens=cached,cache_write_input_tokens=write},
                total_token_usage=new {input_tokens=total,output_tokens=total/2}
            },rate_limits=new {limit_id="codex",primary=new {window_minutes=300,used_percent=24,resets_at=PriceBook.Now()+10000}}}});
    }
    static void ReaderTest(){
        var dir=Path.Combine(path,"sessions","nested");Directory.CreateDirectory(dir);
        var archive=Path.Combine(path,"archived_sessions");Directory.CreateDirectory(archive);
        var now=DateTime.Today.AddHours(1);
        string file=Path.Combine(dir,"session.jsonl");
        var a=Record(now,100,100,15,70,5);
        var b=Record(now.AddSeconds(1),180,80,10,0,null);
        var c=Record(now.AddSeconds(2),210,30,5,4,0,"explicit");
        File.WriteAllText(file,String.Join("\r\n",new[]{Context("gpt-5.4"),a,Context("gpt-5.3-codex"),
            Record(now.AddMilliseconds(50),100,100,15,70,5),b,c}),Encoding.UTF8);
        File.WriteAllText(Path.Combine(archive,"fork.jsonl"),Context("gpt-5.4")+"\n"+a+"\n");
        var reader=new Reader();reader.Refresh(path);
        var models=ModelUsage.Group(reader.Range(0));
        Check(models.Count==3 && reader.rows.Count==3,"Forks and cumulative snapshots");
        Check(reader.rows[0].model=="gpt-5.4" && reader.rows[1].model=="gpt-5.3-codex","Switch model");
        Check(reader.Range(3).Single().model=="explicit","Explicit model beats context, no newline");
        Check(reader.Sum(0).total_tokens==240 && reader.Sum(0).cached_input_tokens==74,"Token sum");
        Check(reader.Sum(0).cache_write_input_tokens==null && reader.Sum(0).uncached_input_tokens==136,"Missing fields not zero");
        Check(reader.quota.Find(300).Left==76,"Quota retained");
        var d=Record(now.AddSeconds(3),240,30,8,0,0);
        File.AppendAllText(file,"\n"+d.Substring(0,d.Length/2));reader.Refresh(path);
        Check(reader.rows.Count==3,"Ignore unfinished writes");
        File.AppendAllText(file,d.Substring(d.Length/2)+"\n");reader.Refresh(path);
        Check(reader.rows.Count==4 && reader.rows.Last().model=="gpt-5.3-codex","Incremental context");
        File.AppendAllText(file,"{\"type\":\"event_msg\",\"payload\":{\"type\":\"model_reroute\",\"to_model\":\"other\"}}\n"+
            Record(now.AddSeconds(4),280,40,7,3,0)+"\n");reader.Refresh(path);
        Check(reader.rows.Last().model=="other","Model reroute");
        File.WriteAllText(file,Record(now,11,11,1,null,null)+"\n"+Record(now.AddSeconds(1),30,19,4,30,2)+"\n");
        reader.Refresh(path);
        Check(reader.rows.Any(x=>x.model==null) && reader.rows.Count==2 && reader.skipped==1,"Log truncation and invalid data");
        File.AppendAllText(file,Record(now.AddDays(-8),50,20,5,1,0)+"\n");reader.Refresh(path);
        Check(reader.Range(4).Count==2 && reader.Range(2).Count==3 && reader.Range(1).Count==2,"Period filters");
        var snapshot=reader.rows;
        File.AppendAllText(file,Context("another-model")+"\n");reader.Refresh(path);
        Check(reader.rows==snapshot,"Ignore non-usage events during hover");
        File.AppendAllText(file,Record(now.AddSeconds(5),80,30,7,1,0)+"\n");reader.Refresh(path);
        Check(reader.rows!=snapshot && reader.rows.Last().model=="another-model","Retain context on a later usage event");
        var json=reader.Json(new PriceBook(path,false));
        Check(json.Contains("\"by_model\"") && json.Contains("\"comparison\"") && !json.Contains("\"samples\""),"Aggregates only");
    }
    const string NewApi=@"{""success"":true,""group_ratio"":{""default"":1,""vip"":0.5},""data"":[
        {""model_name"":""demo"",""quota_type"":0,""model_ratio"":1.25,""completion_ratio"":6,""cache_ratio"":0.1,""create_cache_ratio"":1.25,""enable_groups"":[""vip""]},
        {""model_name"":""flat"",""quota_type"":1,""model_price"":0.02},
        {""model_name"":""bad"",""quota_type"":0,""model_ratio"":-1,""completion_ratio"":3},
        {""model_name"":""unsupported"",""quota_type"":0,""billing_mode"":""tiered_expr"",""model_ratio"":0,""completion_ratio"":0}]}";
    const string Router=@"{""data"":[{""id"":""openai/demo"",""pricing"":{""prompt"":""2.5e-6"",""completion"":""0.000015"",""input_cache_read"":""0.00000025"",
        ""overrides"":[{""min_prompt_tokens"":272000,""prompt"":""0.000005"",""completion"":""0.0000225"",""input_cache_read"":""0.0000005""}]}}]}";
    const string Ref=@"{""demo"":{""input_cost_per_token"":2.5e-6,""output_cost_per_token"":1.5e-5,""cache_read_input_token_cost"":2.5e-7,
        ""input_cost_per_token_above_272k_tokens"":0.000005,""output_cost_per_token_above_272k_tokens"":0.0000225}}";
    const string Generic=@"{""unit"":""1M"",""currency"":""CNY"",""prices"":[{""model"":""demo"",""input"":2,""output"":6,""read"":0.5}]}";
    static ModelUsage Model(string name,long i=100000,long o=10000,long? r=40000,long? w=10000,int repeats=1){
        var c=new Counts{input_tokens=i,output_tokens=o,cached_input_tokens=r,cache_write_input_tokens=w};
        return ModelUsage.Group(Enumerable.Range(0,repeats).Select(x=>new Sample{model=name,counts=c})).Single();
    }
    static Pricing Prices(Site s,string json){return new Pricing(s,new FeedState{data=PriceFeeds.Parse(json)});}
    static void CostTest(){
        var s=new Site{name="site",url="https://example.com/api/pricing"};
        var p=Prices(s,NewApi);
        Check(p.data.prices.Count==2,"Unsupported/negative excluded");
        Check(p.Cost(Model("demo")).cost==null,"Disabled group");
        s.group="vip";p=Prices(s,NewApi);
        Check(p.Cost(Model("demo")).cost==0.158125m,"Cache split, ratio and group");
        Check(p.Cost(Model("flat",repeats:2)).cost==0.02m,"Fixed fee");
        Check(p.Cost(Model("demo",r:99000)).cost==null,"Overlapping cache");
        s.multiplier=2;s.currency="CNY";s.yuanPerUsd=7;
        p=Prices(s,NewApi);
        Check(p.Cost(Model("demo")).cost==2.21375m,"Multiplier and FX");
        Check(p.Cost(Model(null)).cost==null,"Unknown model");
        var work=new[]{Model("demo"),Model("unpriced")};
        var partial=p.Compare(work);
        Check(!partial.complete && partial.subtotal==2.21375m && partial.priced_models==1,"Missing not free");
        var compared=new[]{partial,new Estimate{currency="USD",total=0.03m},
            new Estimate{currency="CNY",total=5},new Estimate{currency="CNY",total=3.25m}};
        Estimate.Differences(compared);
        Check(compared[0].above_lowest==null && compared[1].above_lowest==null,"Ignore partial or different currencies");
        Check(compared[2].above_lowest==1.75m && compared[3].above_lowest==0,"Site comparison difference");
        Check(p.Compare(new ModelUsage[0]).total==null,"No usage");
        s.manual.Add(new Offer{model="demo",input=1,read=0,write=0,output=1});
        Check(p.Cost(Model("demo")).cost==0.12m && p.Cost(Model("demo")).source=="手填","Manual override");
        s=new Site{name="site"};p=Prices(s,Router);
        Check(p.data.Find("demo").read==0.25m && p.data.Find("demo-mini")==null,"Exact vendor match");
        var tiered=p.Cost(Model("demo",i:272000,o:0,r:0,w:0,repeats:2));
        Check(tiered.cost==2.72m && tiered.tiered_requests==2,"Per-request tiers");
        Check(p.Cost(Model("demo",i:200000,o:0,r:0,w:0,repeats:2)).cost==1m,"Do not tier a sum");
        Check(p.Cost(Model("demo")).note!=null && p.Cost(Model("demo",r:null,w:null)).note!=null,"Cache fallback labelled");
        p=Prices(s,Ref);
        Check(p.data.Find("demo").At(272000).input==2.5m && p.data.Find("demo").At(272001).input==5m,"LiteLLM tiers");
        p=Prices(s,Generic);Check(p.Cost(Model("demo")).cost==null,"Avoid mixing currencies");
        s.currency="CNY";p=Prices(s,Generic);
        Check(p.Cost(Model("demo")).cost==0.2m,"CNY per million");
        Check(PriceFeeds.Normalize("https://example.com/login")=="https://example.com/api/pricing","Login URL");
        Reject(()=>PriceFeeds.Normalize("https://user:password@example.com/"),"No credentials");
        Reject(()=>PriceFeeds.Normalize("https://example.com/path?key=secret"),"No query keys");
        Reject(()=>PriceFeeds.Normalize("http://example.com"),"Only HTTPS");
        Reject(()=>PriceFeeds.Parse("<html>login</html>"),"Non-JSON");
        Reject(()=>PriceFeeds.Parse("{\"success\":false}"),"Provider error");
        Reject(()=>PriceFeeds.Parse("{\"data\":[]}"),"Empty catalog");
    }
    static void PublicPrices(){
        var folder=Path.Combine(path,"price-profiles");
        Directory.CreateDirectory(folder);
        var b=new PriceBook(folder,false);
        Check(b.Urls().Single()==PriceFeeds.Reference && b.settings.hours==6,"Only the public source by default");
        var profile=b.settings.NewComparison();
        Check(profile.url==PriceFeeds.Reference && profile.multiplier==1,"New plans use the public price");
        profile.multiplier=0.8m;profile.name="Plan 80%";
        b.settings.sites.Add(profile);
        int calls=0;
        b.Refresh(false,u=>{Interlocked.Increment(ref calls);return Ref;},1000);
        var both=b.Compare(new List<ModelUsage>{Model("demo")});
        Check(calls==1 && both[1].total==0.8m*both[0].total,"One shared public price download");
        var old=new PriceSettings{hours=12};
        old.sites.Add(new Site{name="Old",url="https://example.com/api/pricing"});
        old.sites.Add(new Site{name="OpenRouter",url=PriceFeeds.Router});
        old.sites.Add(new Site{name="USD public",url=PriceFeeds.Reference,currency="CNY",yuanPerUsd=6.7m});
        old.sites.Add(new Site{name="Local",url="",manual=new List<Offer>{new Offer{model="demo",input=1,output=3}}});
        string legacy=Path.Combine(folder,"sites.json");
        File.WriteAllText(legacy,js.Serialize(old));
        var migrated=new PriceBook(folder,false);
        Check(migrated.settings.hours==12 && migrated.Urls().Single()==PriceFeeds.Reference,"Legacy sources inactive");
        Check(migrated.settings.sites.Count==2 && migrated.settings.sites[1].manual.Single().output==3,"Preserve manual prices");
        var fresh=migrated.settings.NewComparison();
        Check(fresh.currency=="CNY" && fresh.yuanPerUsd==6.7m,"New plans match comparison currency");
        migrated.Save(migrated.Copy());
        Check(File.ReadAllText(legacy)==js.Serialize(old),"Previous config retained");
        var back=new PriceBook(folder,false);
        Check(back.settings.sites.Count==2 && back.Urls().Single()==PriceFeeds.Reference,"Upgrade survives restart");
    }
    static void AccountScope(){
        var reader=new Reader();var t=DateTime.Today.AddHours(2);
        var first=Path.Combine(path,"firstHome");var second=Path.Combine(path,"secondHome");
        var logs=Directory.CreateDirectory(Path.Combine(first,"sessions")).FullName;
        var other=Directory.CreateDirectory(Path.Combine(second,"sessions")).FullName;
        File.WriteAllText(Path.Combine(logs,"a.jsonl"),Record(t,100,100,10,0,0,"demo"));
        File.WriteAllText(Path.Combine(logs,"b.jsonl"),Record(t.AddMinutes(1),60,60,20,0,0,"demo"));
        File.WriteAllText(Path.Combine(other,"b.jsonl"),Record(t.AddMinutes(1),60,60,20,0,0,"demo"));
        reader.Refresh(first);
        Check(reader.Sum(2).total_tokens==190 && reader.rows.Count==2,"Sessions in the same home are added");
        reader.Refresh(second);
        Check(reader.Sum(2).total_tokens==80 && reader.rows.Count==1,"A different home has its own totals");
    }
    static void Updates(){
        var b=new PriceBook(path,false);var cfg=new PriceSettings{hours=6};
        cfg.sites.Add(new Site{name="A",url="https://example.com"});
        cfg.sites.Add(new Site{name="B",url="https://example.com/login",group="vip"});
        cfg.sites.Add(new Site{name="手填",manual=new List<Offer>{new Offer{model="x",input=2,output=5}}});
        b.Save(cfg);
        int calls=0;
        Func<string,string> load=url=>{Interlocked.Increment(ref calls);return NewApi;};
        b.Refresh(false,load,10000);
        Check(calls==1 && b.Urls().Length==1,"Same endpoint downloaded once");
        b.Refresh(false,load,31599);Check(calls==1,"Respect cadence");
        b.Refresh(false,load,31600);Check(calls==2,"Refresh on deadline");
        b.Refresh(true,u=>"not a price list",31602);
        b=new PriceBook(path,false);var state=b.State("https://example.com/api/pricing");
        Check(state.error!=null && state.updated==31600 && state.tried==31602 && state.data.prices.Count==2,"Atomic fallback survives restart");
        Check(b.settings.sites[2].manual[0].output==5,"Manual persistence");
        cfg=b.Copy();cfg.hours=0;b.Save(cfg);b.Refresh(false,load,60000);
        Check(calls==2,"Manual only");
        b.Refresh(true,load,60001);Check(calls==3 && b.State(b.Urls()[0]).error==null,"Force refresh");
        b.Refresh(true,u=>NewApi.Replace("1.25","2.25"),60002);
        Check(b.State(b.Urls()[0]).data.Find("demo").input==4.5m,"Price changes applied");
        cfg=b.Copy();cfg.sites[0].name="B";Reject(()=>b.Save(cfg),"Unique site names");
    }
    static bool Close(double a,double b){return Math.Abs(a-b)<0.000001;}
    static void WindowTests(){
        var area=new Bounds(-1912,10,1904,1060);
        var a=WindowGeometry.Fit(area,326,656,200,100,false);
        var p=WindowGeometry.Drag(area,a,-1,-1,-46.5,-37,false);
        Check(Close(p.Right,a.Right)&&Close(p.Bottom,a.Bottom)&&Close(p.W,a.W+46.5),"Northwest anchor");
        p=WindowGeometry.Drag(area,a,1,0,340,-100,false);
        Check(p.H==a.H && p.W==666 && p.Right<=area.Right,"Horizontal only");
        p=WindowGeometry.Drag(area,a,0,1,-52,-180,false);
        Check(p.W==a.W && p.H==476,"Vertical only");
        p=WindowGeometry.Drag(area,a,0,0,999,-1000,false);
        Check(p.Right==area.Right && p.Y==area.Y && p.W==a.W,"Move bounded");
        p=WindowGeometry.Fit(new Bounds(0,0,120,210),200,330,10,25,false);
        Check(p.W==120 && p.H==210 && p.X==0 && p.Y==0,"Small host overrides minimum");
        p=WindowGeometry.Fit(new Bounds(0,0,4000,3060),3400,2700,0,0,false);
        Check(p.W==3400 && p.H==2700,"No 2400 cap");
        p=WindowGeometry.Zoom(area,a,a.X+.25*a.W,a.Y+.3*a.H,1,false);
        Check(Close(p.X+p.W*.25,a.X+a.W*.25) && Close(p.Y+p.H*.3,a.Y+a.H*.3),"Cursor-anchored zoom");
        Check(Close(p.W/p.H,a.W/a.H),"Zoom uniform");
        var motion=new FrameMotion();
        motion.StartZoom(a,p,1200);
        var mid=motion.Advance(1240);
        Check(mid.W>a.W && mid.W<p.W && motion.Zooming,"Interpolated zoom");
        Check(Close(motion.Advance(1311).W,p.W) && !motion.Zooming,"Zoom settles to exact target");
        bool bounded=true,fits=true;int frames=0;
        var random=new Random(544);
        for(int i=0;i<100000;i++){
            motion.Request();
            if(i%20!=19 || !motion.Consume())continue;
            frames++;bool mini=i%7==0;
            int x=random.Next(-1,2),y=random.Next(-1,2);
            var b=WindowGeometry.Drag(area,mini?WindowGeometry.Fit(area,326,656,100,100,true):a,
                x,y,random.Next(-2400,2400),random.Next(-1800,1800),mini);
            bounded&=b.X>=area.X-0.001 && b.Y>=area.Y-0.001 && b.Right<=area.Right+0.001 && b.Bottom<=area.Bottom+0.001;
            double sx,sy;WindowGeometry.Surface(b.W,b.H,mini,out sx,out sy);
            fits&=Close((WindowGeometry.BaseW+sx)/((mini?64:WindowGeometry.BaseH)+sy),b.W/b.H);
            var bar=WindowGeometry.Bar(23,24,0.82,28,302,240+sx,83+sy);
            fits&=bar.Right<=268+sx && bar.Bottom<=385+sy+0.001;
        }
        Check(frames==5000 && !motion.Consume(),"100000 input events coalesced to 5000 simulated frames");
        Check(bounded && fits,"All sizes stay in host and chart area");
        motion.Request();motion.Cancel();Check(!motion.Consume(),"Cancel pending input");
    }
    static void ChartTests(){
        var now=new DateTime(2026,6,17,15,25,0);
        var rows=new List<Sample>();
        long[] values={0,0,50,15,66,108,0,26,32};
        for(int i=0;i<values.Length;i++)
            rows.Add(new Sample{time=now.Date.AddHours(i+7),counts=new Counts{input_tokens=values[i],cached_input_tokens=i==3?(long?)null:values[i]/2}});
        var d=new Trend(rows,0,0,now);
        Check(d.peak==12 && d.values[12]==108 && d.values[16]==null,"Hourly peak and future gap");
        Check(d.Index(-1)==0 && d.Index(1)==23 && d.Index(d.X(6))==6,"Hover boundaries");
        var c=new Trend(rows,0,2,now);
        Check(c.values[10]==null && c.values[11]==33,"Missing cache is a gap");
        var week=new Trend(rows,1,0,now);
        Check(week.values[3]==null && week.values[2]==values.Sum(),"Week buckets and future gap");
        var empty=new Trend(new List<Sample>(),3,0,now);
        Check(!empty.anyUsage && empty.peak==-1,"Empty history");
        var last=new Trend(rows,3,0,now);
        Check(last.count==values.Length && last.values.Last()==32,"Recent requests");
        bool bounded=true;
        for(int i=0;i<15;i++){
            double low=Math.Min(d.Y(i),d.Y(i+1)),high=Math.Max(d.Y(i),d.Y(i+1));
            for(int k=0;k<=100;k++){
                double t=k/100.0,u=1-t;
                double y=u*u*u*d.Y(i)+3*u*u*t*d.Out(i)+3*u*t*t*d.In(i+1)+t*t*t*d.Y(i+1);
                bounded&=y>=low-1e-8 && y<=high+1e-8;
            }
        }
        Check(bounded,"Curve creates no false extrema");
        Check(d.total==values.Sum() && d.requestCount==values.Length && d.requests[12]==1,"Focus totals and peak count");
        Check(c.reported && !c.total.HasValue,"Missing cache does not produce an incomplete total");
        var unknown=new Trend(rows,0,3,now);
        Check(!unknown.reported && !unknown.total.HasValue && unknown.values.All(v=>!v.HasValue),"No invented zero for missing metrics");
        Check(d.ceiling>=d.values[d.peak].Value*1.06,"Leave room for the highlighted peak");
        Check(WindowGeometry.Bar(0,7,0,28,305,240,106).H==0,"Empty bucket has no artificial column");
        var longRange=Enumerable.Range(0,20).Select(i=>new Sample{time=now.AddDays(-19+i),counts=new Counts{input_tokens=2}}).ToList();
        var fortnight=new Trend(longRange,2,0,now);
        Check(fortnight.count==14 && fortnight.total==28 && fortnight.requestCount==14,"Focus matches 14 plotted days");
        var dozen=new Trend(longRange,3,0,now);
        Check(dozen.count==12 && dozen.total==24 && dozen.requestCount==12,"Latest 12 requests");
    }
    static void ForecastTests(){
        long now=1750000000;
        string at=DateTimeOffset.FromUnixTimeSeconds(now).ToString("o");
        string expiry=DateTimeOffset.FromUnixTimeSeconds(now+110).ToString("o");
        var payload=js.Serialize(new{updated_at=at,confidence="medium",
            probabilities=new{rounded_24h=21,rounded_48h=42,signal_percent=98},
            reset_outlook=new{scope="global_or_new_banked",probabilities=new{rounded_24h=90,rounded_48h=99}},
            official_signal=new{at=at}});
        var f=ResetForecast.Parse(payload,at,expiry,now);
        Check(f.day==21 && f.twoDays==42 && f.signal,"Use global forecast only, ignore voucher and signal percentages");
        Check(f.Valid(now+109) && !f.Valid(now+110) && f.Chance(false,now+110)=="—","Honor publisher expiry");
        Check(js.Serialize(f.Json(now+111)).Contains("\"probability_24h_percent\":null"),"Expired API result hidden");
        Check(f.nextTry>=now+60 && f.nextTry<now+110,"Respect polling limit");
        Check(ResetForecast.RetryTime("600",now)==now+600 && ResetForecast.RetryTime(expiry,now)==now+110,"Rate limiting");
        f.disabled=true;Check(!f.Valid(now),"Paused forecast hidden");
        Reject(()=>ResetForecast.Parse(js.Serialize(new{updated_at=at,reset_outlook=new{probabilities=new{rounded_24h=99,rounded_48h=100}}}),at,expiry,now),"Never use only vouchers");
        Reject(()=>ResetForecast.Parse(js.Serialize(new{updated_at=at,probabilities=new{signal_percent=95}}),at,expiry,now),"No probability derived from a signal");
        Reject(()=>ResetForecast.Parse(payload,at,expiry,now+120),"Expired forecast rejected");
        Reject(()=>ResetForecast.Parse(payload.Replace("\"rounded_48h\":42","\"rounded_48h\":12"),at,expiry,now),"Invalid cumulative probabilities");
        Reject(()=>ResetForecast.Parse("<html/>",at,expiry,now),"Invalid forecast response");
        Check(!ResetForecast.Parse(payload,at,null,now).Valid(now+901),"Age cap without expiry header");
    }
    static void NoticeTests(){
        long now=1750000000;
        string at=DateTimeOffset.FromUnixTimeSeconds(now).ToString("o");
        string older=DateTimeOffset.FromUnixTimeSeconds(now-50).ToString("o");
        string expiry=DateTimeOffset.FromUnixTimeSeconds(now+110).ToString("o");
        const string src="https://x.com/author/status/123";
        var good=new{id="abc",scope="global",group="reset",type="reset",announcement_state="announced",announced_at=older,
            summary="A message https://t.co/abc",localized_summary="中文\n摘要",url=src};
        var clue=new{id="pending",scope="global",group="reset",type="reset",announcement_state="none",announced_at=at,
            summary="Public clue",url="file:///example"};
        var rows=new object[]{good,good,clue,
            new{id="other",scope="team",group="reset",type="reset",announcement_state="announced",announced_at=at,summary="team"},
            new{id="missing",group="reset",type="reset",announcement_state="announced",announced_at=at,summary="unknown scope"},
            new{id="credit",scope="global",group="credits",type="credits",announcement_state="announced",announced_at=at,summary="credits"},
            new{id="banked",scope="global",group="reset",type="reset",banked_grant=true,announcement_state="announced",announced_at=at,summary="coupon"},
            new{id="future",scope="global",group="reset",type="reset",preview=true,announced_at=at,summary="test"}};
        var payload=js.Serialize(new{events=rows,updated_at=at});
        var t=GlobalTimeline.Parse(payload,at,expiry,now);
        Check(t.items.Length==2,"Only global resets, deduplicated, no vouchers or previews");
        Check(!t.items[0].announced && t.items[1].announced && t.items[0].id=="pending","Newest first and explicitly announced only");
        Check(t.items[0].summary=="Public clue" && t.items[0].url==null,"English fallback, no unsafe link");
        Check(t.items[1].summary=="中文 摘要" && t.items[1].original=="A message" && t.items[1].url==src,"Translation, source and shortlink cleanup");
        Check(GlobalNotice.SafeLink("https://x.com@other.com/a/status/12")==null &&
            GlobalNotice.SafeLink("https://x.com/a/status/1?go=elsewhere")==null &&
            GlobalNotice.SafeLink("https://x.com.evil.org/a/status/1")==null &&
            GlobalNotice.SafeLink("https://openai.com/index/test/")!=null,"Article URL allowlist");
        Check(t.Fresh(now) && t.Headline(false,now).StartsWith("公开线索") && t.Headline(false,now+110).StartsWith("缓存"),"Cached news labeled");
        Check(!js.Serialize(t.Json(true,now)).Contains("Public clue") && t.Headline(true,now).Contains("已暂停"),"Pause hides notices");
        var f=js.Deserialize<ResetForecast>(js.Serialize(new ResetForecast{timeline=t}));
        Check(!f.Valid(now) && f.timeline.items.Length==2 && f.timeline.Fresh(now),"Timeline cache independent of forecast");
        Check(js.Serialize(f.Json(now)).Contains("\"type\":\"announced\"") && js.Serialize(f.Json(now)).Contains("\"type\":\"clue\""),"Announcement JSON labels");
        Reject(()=>GlobalTimeline.Parse(payload,at,expiry,now+200),"Expired publication rejected");
        Reject(()=>GlobalTimeline.Parse("{\"events\":123}",at,expiry,now),"Invalid timeline rejected");
        Reject(()=>PriceFeeds.Normalize(ResetForecast.TimelineEndpoint),"Custom pricing queries still rejected");
        var many=Enumerable.Range(0,14).Select(i=>new{id=i.ToString(),scope="global",group="reset",type="reset",summary="test",announced_at=at});
        var more=GlobalTimeline.Parse(js.Serialize(new{events=many}),at,expiry,now);
        Check(more.items.Length==8 && more.items.All(n=>!n.announced),"Limit 8 and never infer announcement from missing state");
    }
    static void CatalogTests(){
        const string baseline="{\"models\":[{\"visibility\":\"list\",\"slug\":\"model-1\"},{\"visibility\":\"hide\",\"slug\":\"internal\"},{\"visibility\":\"list\",\"slug\":\"Model-1\"}]}";
        const string current="{\"models\":[{\"visibility\":\"list\",\"slug\":\"model-2\"},{\"visibility\":\"list\",\"slug\":\"model-1\"}]}";
        const string chat="ChatModel: TypeAlias = Literal[\n\"model-1\",\n\"old-model\",\n]\n\"\"\"Deprecated examples: \\n\"ignore\"";
        const string responses="ResponsesModel: TypeAlias = Union[str, ChatModel, Literal[\"extra-id\",\"bad id\",]]";
        const string rate="{\"model-2\":{\"input_cost_per_token\":0.000001,\"output_cost_per_token\":0.000003}}";
        Check(ModelDirectory.Parse(baseline,0).Single()=="model-1","Exclude hidden and duplicate model ids");
        Check(ModelDirectory.Parse(chat,1).SequenceEqual(new[]{"model-1","old-model"}),"SDK type aliases only");
        Check(ModelDirectory.Parse(responses,2).Single()=="extra-id","Responses literal and valid IDs only");
        Reject(()=>ModelDirectory.Parse("{\"models\":[]}",0),"Reject empty official list");
        Reject(()=>ModelDirectory.Parse("ignore this",1),"Unsupported SDK changes keep last data");
        var folder=Directory.CreateDirectory(Path.Combine(path,"catalog")).FullName;
        var book=new PriceBook(folder,false);
        long now=1750000000;
        int calls=0;
        Func<string,string> initial=url=>{Interlocked.Increment(ref calls);return url==ModelDirectory.Urls[0]?baseline:url==ModelDirectory.Urls[1]?chat:responses;};
        book.RefreshModels(false,initial,now);
        Check(calls==3 && book.models.Names(now).Count()==3 && !book.models.Names(now).Any(id=>book.models.Recent(id,now)),"Deduplicate sources and baseline without a new badge");
        book.RefreshModels(false,initial,now+21599);Check(calls==3,"Model sync interval respected");
        long then=now+21600;
        book.RefreshModels(false,url=>url==ModelDirectory.Urls[0]?current:url==ModelDirectory.Urls[1]?"<html>":responses,then);
        Check(book.models.Names(then).First()=="model-2" && book.models.Recent("model-2",then),"New public ID added without price");
        Check(book.models.sources[1].error!=null && book.models.sources[1].updated==now && book.models.Names(then).Contains("old-model"),"Per-source fallback");
        book=new PriceBook(folder,false);
        Check(book.models.Recent("MODEL-2",then+5) && !book.models.Recent("model-2",then+604800),"New badges survive restart and expire after a week");
        var usage=new List<ModelUsage>{Model("model-2",100000,10000,0,0)};
        book.Refresh(true,url=>Ref,then);
        Check(!book.Compare(usage).Single().total.HasValue && usage[0].total_tokens==110000,"Unpriced model usage retained");
        book.Refresh(true,url=>rate,then+3600);
        Check(book.Compare(usage).Single().total==0.13m,"Automatic cost backfill from later matching quote");
        book.settings.sites[0].manual.Add(new Offer{model="model-2",input=2,output=9});
        book.Refresh(true,url=>rate,then+7200);
        Check(book.Compare(usage).Single().total==0.29m,"User override retained");
        book.settings.hours=0;
        book.RefreshModels(false,initial,then+25000);Check(calls==3,"Only manual also pauses catalog");
        book.RefreshModels(true,initial,then+25001);Check(calls==6 && !book.models.Names(then+25001).Contains("model-2"),"Manual update and retired ID removed from official list");
        book.RefreshModels(true,url=>url==ModelDirectory.Urls[0]?current:initial(url),then+25002);
        Check(book.models.discovered["model-2"]==then,"Returning ID keeps original discovery time");
    }
    static void CacheFields(){
        var a=js.Deserialize<RequestCounts>(@"{""input_tokens"":100,""output_tokens"":20,""cache_write_input_tokens"":0,
            ""input_tokens_details"":{""cached_tokens"":60,""cache_write_tokens"":30},
            ""output_tokens_details"":{""cached_tokens"":5}}");
        a.Normalize();
        Check(a.cache_write_input_tokens==30 && a.cached_input_tokens==60,"Read nested cache usage");
        Check(a.output_hit_percent==25 && a.output_share_percent==16.6667,"Output share is separate");
        var b=new RequestCounts{input_tokens=80,output_tokens=10,cache_write_input_tokens=0,cached_output_tokens=1};
        b.Normalize();
        Check(b.WriteLabel()=="日志为 0","Explicit zero");
        Check(!b.ShowWrites() && !new Counts().ShowWrites(),"Hide empty or zero write metrics");
        Check(a.ShowWrites(),"Show reported writes");
        var c=new Counts(); c.Add(a);c.Add(b);
        Check(c.output_hit_percent==20 && c.cache_write_input_tokens==30 && c.total_tokens==210,"Weighted output rate and no double counting");
        var incomplete=new RequestCounts{input_tokens=200,output_tokens=30};
        c.Add(incomplete);
        Check(!c.output_hit_percent.HasValue && c.output_share_percent>0,"Missing output is not zero");
        Check(!c.cache_write_input_tokens.HasValue && c.known_cache_write_tokens==30 && c.missing_write_requests==1,"Partial write subtotal");
        Check(c.ShowWrites(),"Show known positive subtotal even with gaps");
        var ttl=new RequestCounts{input_tokens=100,input_tokens_details=new InputBreakdown{cache_write_tokens_details=new WriteLifetimes{ttl_30m_tokens=8,ttl_12h_tokens=12}}};
        ttl.Normalize();
        Check(ttl.cache_write_input_tokens==20,"Disjoint TTL counts");
        ttl.cache_write_input_tokens=40;ttl.Normalize();Check(ttl.cache_write_input_tokens==40,"Never sum aliases");
        Check(!new Counts().output_share_percent.HasValue && !new Counts().output_hit_percent.HasValue,"Empty period");
        var file=Path.Combine(path,"increments.jsonl");
        var lines=new List<string>();
        foreach(int k in new[]{1,2,2,4}){
            lines.Add(js.Serialize(new {type="event_msg",timestamp=DateTimeOffset.Now.AddSeconds(k).ToString("o"),payload=new {type="token_count",info=new {
                last_token_usage=new {input_tokens=100,output_tokens=10,cache_write_input_tokens=0},
                total_token_usage=new {input_tokens=100*k,output_tokens=10*k,cache_write_input_tokens=20*k,cached_output_tokens=2*k}}}}));
        }
        File.WriteAllLines(file,lines);
        var log=new Log();log.Update(new FileInfo(file));
        Check(log.items.Count==3 && log.items[0].counts.cache_write_input_tokens==0,"Ignore inherited and repeated metrics");
        Check(log.items[1].counts.cache_write_input_tokens==20 && log.items[1].counts.output_hit_percent==20,"Corroborated cumulative delta");
        Check(log.items[2].counts.cache_write_input_tokens==0 && !log.items[2].counts.output_hit_percent.HasValue,"No inferred count across gaps");
    }
    static void PriceRanges(){
        var site=new Site{name="Range"};
        var offer=new Offer{model="g",input=8,read=.4m,write=10,output=40};
        site.manual.Add(offer);
        var prices=new Pricing(site,null);
        var usage=Model("g",4244681,14817,4095129,0);
        var sample=prices.Compare(new[]{usage});
        Check(sample.total==3.4271476m && sample.range_low==sample.total,"Preserve baseline");
        Check(sample.conservative_total==3.7262516m && sample.all_write_total==sample.range_high,"All nonhits as writes");
        Check(sample.uncertain_input_tokens==149552,"Do not include cache reads in uncertainty");
        Check(prices.Cost(Model("g",w:null)).high_cost==prices.Cost(Model("g",w:0)).high_cost,"Null or zero logged writes");
        var exact=prices.Cost(Model("g",w:15000));
        Check(exact.high_cost==exact.cost && exact.low_cost==exact.cost && exact.uncertain_input_tokens==0,"Retain positive writes");
        offer.write=null;
        var missing=prices.Compare(new[]{usage});
        Check(missing.complete && !missing.range_low.HasValue && missing.range_issue!=null,"Missing rate prevents range");
        Check(prices.Cost(Model("g",100,0,100,0)).high_cost==.00004m,"Fully cached requires no write price");
        offer.write=2;
        var cheap=prices.Cost(Model("g",1000000,0,0,0));
        Check(cheap.low_cost==2 && cheap.high_cost==8 && cheap.all_write_cost==2,"Discounted writes");
        offer.tiers=new List<UnitPrice>{new UnitPrice{minInput=1500000,input=9,output=1,write=12,read=.4m}};
        var combined=ModelUsage.Group(Model("g",1000000,0,0,0).samples.Concat(Model("g",2000000,0,0,0).samples)).Single();
        var tier=prices.Compare(new[]{combined});
        Check(tier.total==26 && tier.range_low==20 && tier.range_high==32 && tier.all_write_total==26,"Mixed tier directions");
        var partial=prices.Compare(new[]{combined,Model("missing")});
        Check(partial.subtotal==26 && !partial.conservative_total.HasValue && !partial.range_low.HasValue,"No partial site ranking");
        Check(!prices.Cost(Model("g",r:null,w:0)).low_cost.HasValue,"Unknown read count");
        site.manual.Add(new Offer{model="fixed",call=.5m});
        var flat=prices.Compare(new[]{Model("fixed",repeats:3)});
        Check(flat.range_low==1.5m && flat.range_high==1.5m,"Flat price unaffected");
        var fx=Prices(new Site{name="FX",currency="CNY",yuanPerUsd=7,multiplier=2,group="vip"},NewApi);
        var fxCost=fx.Cost(Model("demo",1000000,0,0,0));
        Check(fxCost.low_cost==17.5m && fxCost.high_cost==21.875m,"Apply FX and multipliers once");
        Check(!prices.Compare(new ModelUsage[0]).range_low.HasValue,"No rows");
    }
    static void ReviewSplit(){
        var dir=Path.Combine(path,"review");
        var sessions=Directory.CreateDirectory(Path.Combine(dir,"sessions")).FullName;
        var now=DateTime.Today.AddHours(1);
        var main=Record(now,100,100,20,60,0,"demo");
        var guardian=js.Serialize(new {type="session_meta",payload=new {account_scoped=true,model_provider="openai",source=new {subagent=new {other="guardian"}}}});
        var check=Record(now.AddSeconds(1),400,300,15,290,0,"codex-auto-review");
        var file=Path.Combine(sessions,"main.jsonl");
        File.WriteAllText(file,main+"\n"+guardian+"\n"+check+"\n"+check+"\n");
        var reader=new Reader();reader.Refresh(dir);
        Check(reader.rows.Count==1 && reader.reviews.Count==1,"Review deduplicated and separate");
        Check(reader.Sum(0).total_tokens==120 && reader.Sum(0).hit_percent==60,"Main totals and hit rate exclude review");
        Check(reader.Review(0).total_tokens==315 && reader.Review(0).confirmed_account_requests==1,"Guardian review identified");
        Check(reader.Sum(3).total_tokens==120 && reader.Review(3).requests==1,"Latest use and review independent");
        Check(new Trend(reader.rows,0,0,now.AddMinutes(1)).total==120,"No audit in trend");
        var book=new PriceBook(dir,false);
        book.settings.sites[0].manual.Add(new Offer{model="demo",input=8,output=40,read=.4m,write=10});
        var est=book.Compare(ModelUsage.Group(reader.Range(2))).Single();
        Check(est.complete && est.priced_models==1 && est.range_high>est.total,"Audit cannot block range");
        var previous=reader.rows;
        File.AppendAllText(file,Record(now.AddSeconds(2),600,200,5,100,0,"codex-auto-review")+"\n");
        reader.Refresh(dir);
        Check(reader.rows!=previous && reader.Review(0).requests==2 && reader.Sum(0).total_tokens==120,"Live review update");
        File.WriteAllText(file,Record(now,200,200,1,0,0,"codex-auto-review")+"\n");
        reader.Refresh(dir);
        Check(reader.rows.Count==0 && reader.Review(0).confirmed_account_requests==0 && reader.quota.Find(300).Left==76,"Review only, no assumed account");
        File.AppendAllText(file,Record(now.AddSeconds(3),500,300,5,0,0,"codex-auto-review-other")+"\n");
        reader.Refresh(dir);
        Check(reader.rows.Count==1 && reader.Review(2).requests==1,"Exact model only");
        Check(!book.Compare(ModelUsage.Group(reader.rows)).Single().complete,"Ordinary missing prices still block complete totals");
    }
    static void OutlookTests(){
        string stamp="2026-12-27T06:32:48Z";
        long now=ResetForecast.Stamp(stamp),sent=ResetForecast.Stamp("2026-12-27T01:21:52Z");
        var message=new {at="2026-12-27T01:21:52Z",tweet_id="777",summary="Tomorrow is the day. Lands by 4pm PST.",score=new {value=83}};
        var raw=js.Serialize(new {updated_at=stamp,last_reset_at="2026-12-26T22:33:59Z",official_signal=message,
            probabilities=new {rounded_24h=10,rounded_48h=20},
            reset_outlook=new {updated_at=stamp,scope="global_or_new_banked",confidence="low",
            probabilities=new {rounded_24h=18,rounded_48h=33},time_window=new {start_hour=4,end_hour=7,timezone="UTC"}}});
        var f=ResetForecast.Parse(raw,stamp,null,now);
        Check(f.Score(now)=="83%" && f.Joint(false,now)=="18%" && f.Joint(true,now)=="33%" && f.day==10 && f.twoDays==20,"Separate forecast scopes");
        Check(f.deadline==1798416000 && f.Countdown(now)=="17:27:12","Pacific date, not UTC date");
        Check(f.Score(now+901)=="—" && f.Joint(false,now+901)=="—" && f.Countdown(now+901)=="待更新","Hide expired values");
        Check(ResetForecast.ParsePacific("By 4pm PST",sent)==0 && ResetForecast.ParsePacific("Tomorrow by 4pm",sent)==0,"No guessed zone or date");
        Check(ResetForecast.ParsePacific("Tomorrow or today by 4pm PST",sent)==0 && ResetForecast.ParsePacific("Not tomorrow by 4pm PST",sent)==0,"Reject ambiguous and negative notices");
        Check(ResetForecast.ParsePacific("Tomorrow by 4pm PDT",sent)==1798412400,"Explicit summer offset");
        Check(ResetForecast.ParsePacific("Tomorrow by 4pm PT",sent)==1798416000,"Pacific winter zone");
        Check(f.Peak(now)!="—" && f.Peak(now+910)=="—","Local peak respects freshness");
        var malformed=ResetForecast.Parse(raw.Replace("global_or_new_banked","unknown"),stamp,null,now);
        Check(!malformed.jointDay.HasValue && malformed.day==10,"Missing joint is not the global value");
        var signal=ResetForecast.Parse(raw.Replace("2026-12-27T01:21:52Z","2026-12-25T01:21:52Z"),stamp,null,now);
        Check(signal.Score(now)=="—" && signal.deadline==0,"Past signals do not reopen a reset");
        f.timeline.items=new[]{new GlobalNotice{id="777",end=now+10}};
        f.MatchWindow();
        Check(f.Countdown(now)=="00:00:10" && f.Countdown(now+10).Contains("待确认"),"Structured deadline wins, expiry is not a reset");
        var msg=new{id="1",url="https://x.com/thsottiaux/status/1",at=stamp,text="first",localized_text="中文机译"};
        var answer=new{id="2",url="https://x.com/thsottiaux/status/2",at=stamp,text="reply",is_reply=true};
        var bad=new{id="3",url="https://x.com/different/status/3",at=stamp,text="not Tibo"};
        string text=js.Serialize(new{tweets=new object[]{msg,answer,bad},radar_context=new[]{msg},fetched_at=stamp});
        f.feed=TiboFeed.Parse(text,null,null,now);
        Check(f.feed.items.Length==2 && f.feed.items.Count(x=>x.reply)==1 && f.feed.items[0].original=="first","Dedup, provenance and translation");
        Reject(()=>TiboFeed.Parse(text,null,null,now+1200),"Reject expired feed");
        var events=new object[]{new{type="reset",group="reset",confirmed=true,scope="global",announced_at="2026-12-26T22:33:59Z"},
           new{type="credits",banked_grant=true,confirmed=true,scope="global",announced_at=stamp},
           new{type="reset",group="reset",confirmed=false,scope="global",announced_at=stamp}};
        var calendar=GlobalTimeline.Parse(js.Serialize(new{events,updated_at=stamp}),stamp,null,now).calendar;
        Check(calendar.Length==2 && calendar[0].banked && calendar[1].date=="2026-12-26","UTC calendar, separate vouchers and pending claims");
        f.disabled=true;
        Check(!js.Serialize(f.Json(now)).Contains("中文机译") && f.Score(now)=="—" && f.Countdown(now)=="已暂停","Privacy on pause");
    }
    public static int Main(){
        Directory.CreateDirectory(path);
        try{
            ReaderTest();CostTest();Updates();PublicPrices();AccountScope();WindowTests();ChartTests();ForecastTests();NoticeTests();CatalogTests();CacheFields();PriceRanges();ReviewSplit();OutlookTests();
            Console.WriteLine("PASS: "+passed+" checks");return 0;
        }finally{Directory.Delete(path,true);}
    }
}
