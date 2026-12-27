using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Net;
using System.Text;
using System.Threading;
using System.Globalization;
using Map=System.Collections.Generic.Dictionary<string,object>;

// Keep global-only probabilities separate from joint outlook and message scores.
public sealed partial class ResetForecast {
    public const string Source="https://codex-reset.com/";
    public const string Endpoint=Source+"api/forecast";
    public const string TimelineEndpoint=Source+"api/timeline?locale=zh";
    public GlobalTimeline timeline=new GlobalTimeline();
    public int? day,twoDays;
    public string confidence,error;
    public long updated,lastReset,expires,nextTry;
    public bool signal,disabled;
    internal static long Stamp(object input){
        DateTimeOffset d;
        if(!(input is string) || !DateTimeOffset.TryParse((string)input,CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal|DateTimeStyles.AdjustToUniversal,out d))return 0;
        return d.ToUnixTimeSeconds();
    }
    internal static object Get(Map m,string key){
        object v;return m!=null && m.TryGetValue(key,out v)?v:null;
    }
    static int Percent(object o){
        int n;
        if(o==null || !int.TryParse(Convert.ToString(o,CultureInfo.InvariantCulture),out n) || n<0 || n>100)
            throw new InvalidDataException("缺少有效概率");
        return n;
    }
    public static ResetForecast Parse(string body,string checkedAt,string expiresAt,long now){
        var root=PriceBook.Serializer().DeserializeObject(body) as Map;
        var p=Get(root,"probabilities") as Map;
        var f=new ResetForecast{updated=Stamp(Get(root,"updated_at")),lastReset=Stamp(Get(root,"last_reset_at")),
            day=Percent(Get(p,"rounded_24h")),twoDays=Percent(Get(p,"rounded_48h"))};
        long check=Stamp(checkedAt),expiry=Stamp(expiresAt);
        if(f.day>f.twoDays || f.updated<=0 || f.updated>now+120 || check>now+120 ||
            f.lastReset>now+120 || Object.Equals(Get(root,"stale"),true) ||
            (!String.IsNullOrEmpty(expiresAt) && expiry==0) || (!String.IsNullOrEmpty(checkedAt) && check==0))
            throw new InvalidDataException("预测数据异常");
        f.expires=Math.Min(f.updated+900,expiry>0?expiry:f.updated+900);
        if(f.expires<=now || (check>0 && check<f.updated-900))throw new InvalidDataException("来源数据已过期");
        string confidence=Get(root,"confidence") as string;
        f.confidence=confidence=="high"?"高":confidence=="medium"?"中":confidence=="low"?"低":"未提供";
        long signalStamp=Stamp(Get(Get(root,"official_signal") as Map,"at"));
        f.signal=signalStamp>f.lastReset && signalStamp<=now+120 && now-signalStamp<86400;
        f.ReadOutlook(root,now);
        f.nextTry=now+Math.Max(65,Math.Min(120,f.expires-now-25));
        return f;
    }
    public bool Valid(long now){
        return !disabled && now<expires && updated>0 && updated<=now+120 && now<updated+900 &&
            day>=0 && twoDays>=day && twoDays<=100;
    }
    public static string Local(long stamp,string format){
        return stamp>0 && stamp<253390000000L?DateTimeOffset.FromUnixTimeSeconds(stamp).LocalDateTime.ToString(format):"—";
    }
    public string Chance(bool longer,long now){
        return Valid(now)?(longer?twoDays:day).Value+"%":"—";
    }
    public string State(long now){
        if(disabled)return "已暂停";
        if(!Valid(now))return error??(updated>0?"预测已过期":"等待更新");
        if(error!=null)return "已缓存";
        return "置信度"+confidence;
    }
    public string Detail(long now){
        string info="codex-reset.com · 社区预测\n综合含全员重置或新增重置券。全员预测不含重置券。";
        if(disabled)return info+"\n可在「模型与比价」重新启用。";
        if(Valid(now)){
            info+="\n预测起点  "+Local(updated,"MM/dd HH:mm:ss")+
                "\n综合 24h / 48h   "+Joint(false,now)+" / "+Joint(true,now)+"   置信度 "+(jointConfidence??"未知")+
                "\n全员 24h / 48h   "+Chance(false,now)+" / "+Chance(true,now)+"   置信度 "+confidence+
                "\n官方消息信号  "+Score(now)+"（社区评分）\n观察截止  "+Until(now)+
                "\n综合历史高峰  "+Peak(now)+"（本机时间）"+
                "\n最近全员重置记录  "+Local(lastReset,"MM/dd HH:mm");
            if(signal)info+="\n近期有公开线索，请打开重置日历查看原文。";
        }else if(updated>0)info+="\n上份预测已过期，暂停显示概率。";
        if(error!=null)info+="\n"+error;
        return info+"\n预测不能保证个人额度到账。";
    }
    public object Json(long now){
        bool fresh=Valid(now);
        return new {source=Source,scope="global_only",enabled=!disabled,available=fresh,
            probability_24h_percent=fresh?day:null,probability_48h_percent=fresh?twoDays:null,
            combined=new {scope="global_or_new_banked",probability_24h_percent=fresh?jointDay:null,
                probability_48h_percent=fresh?jointTwo:null,confidence=fresh?jointConfidence:null,
                historical_peak_local=fresh?Peak(now):null},
            signal_score_percent=fresh?score:null,signal_url=fresh?GlobalNotice.SafeLink(signalUrl):null,
            observation_deadline_local=fresh&&deadline>0?Local(deadline,"yyyy-MM-dd HH:mm:ss zzz"):null,
            deadline_source=fresh?deadlineSource:null,remaining_seconds=fresh&&deadline>0?(long?)Math.Max(0,deadline-now):null,
            calendar_utc=disabled?new CalendarEvent[0]:timeline.calendar,tibo=feed.Json(disabled,now),
            updated_local=Local(updated,"yyyy-MM-dd HH:mm:ss zzz"),expires_local=Local(expires,"yyyy-MM-dd HH:mm:ss zzz"),
            last_global_reset_local=fresh?Local(lastReset,"yyyy-MM-dd HH:mm:ss zzz"):null,
            confidence=fresh?confidence:null,recent_public_signal=fresh && signal,error,announcements=timeline.Json(disabled,now)};
    }
    public static long RetryTime(string retry,long now){
        int seconds;
        if(int.TryParse(retry,out seconds) && seconds>=0)return now+Math.Max(65,seconds);
        long stamp=Stamp(retry);
        return stamp>now?Math.Max(stamp,now+65):now+300;
    }
    public static ResetForecast Load(){
        var f=new ResetForecast();
        try{
            string file=Path.Combine(PriceBook.Home,"forecast.json");
            if(File.Exists(file))f=PriceBook.Serializer().Deserialize<ResetForecast>(File.ReadAllText(file))??f;
        }catch(Exception){}
        if(f.timeline==null || f.timeline.items==null || f.timeline.items.Any(n=>n==null))f.timeline=new GlobalTimeline();
        if(f.timeline.calendar==null || f.timeline.calendar.Any(n=>n==null))f.timeline.calendar=new CalendarEvent[0];
        if(f.feed==null || f.feed.items==null || f.feed.items.Any(n=>n==null))f.feed=new TiboFeed();
        f.disabled=File.Exists(Path.Combine(PriceBook.Home,"forecast.paused"));
        return f;
    }
    public static void SetPaused(bool pause){
        Directory.CreateDirectory(PriceBook.Home);
        string path=Path.Combine(PriceBook.Home,"forecast.paused");
        if(pause)File.WriteAllText(path,"paused");else if(File.Exists(path))File.Delete(path);
    }
    void Save(){
        Directory.CreateDirectory(PriceBook.Home);
        string path=Path.Combine(PriceBook.Home,"forecast.json"),temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            File.WriteAllText(temp,PriceBook.Serializer().Serialize(this),new UTF8Encoding(false));
            if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }
    public static ResetForecast Update(){
        using(var gate=new Mutex(false,@"Local\TokenPulse.GlobalForecast")){
            bool locked=false;
            try{
                try{locked=gate.WaitOne(0);}catch(AbandonedMutexException){locked=true;}
                var f=Load();long now=PriceBook.Now();
                if(!locked){f.nextTry=Math.Max(f.nextTry,now+15);return f;}
                if(f.disabled || now<f.nextTry)return f;
                // Persist the cooldown before sending a request, including across restarts.
                f.nextTry=now+65;
                try{f.Save();}catch(Exception){f.error="无法保存预测缓存";return f;}
                bool throttled=false;
                try{
                    WebHeaderCollection headers;
                    var text=PriceFeeds.Download(Endpoint,512*1024,out headers);
                    var parsed=Parse(text,headers["x-published-checked-at"],headers["x-published-expires-at"],PriceBook.Now());
                    parsed.timeline=f.timeline;parsed.feed=f.feed;f=parsed;
                }catch(WebException ex){
                    using(var response=ex.Response as HttpWebResponse){
                        if(response!=null && (int)response.StatusCode==429){
                            throttled=true;f.nextTry=RetryTime(response.Headers["Retry-After"],PriceBook.Now());f.error="服务限流，稍后重试";
                        }else f.error="暂时无法连接预测源";
                    }
                }catch(InvalidDataException ex){f.error=ex.Message;}
                catch(Exception){f.error="暂时无法读取预测";}
                // Preserve each last good response and respect the shared retry deadline.
                long start=PriceBook.Now();
                f.nextTry=Math.Max(start+65,f.nextTry);
                try{f.Save();}catch(Exception){f.timeline.error="无法保存公告缓存";return f;}
                if(!File.Exists(Path.Combine(PriceBook.Home,"forecast.paused")) && !throttled){
                    try{
                        WebHeaderCollection headers;
                        var text=PriceFeeds.Download(TimelineEndpoint,2*1024*1024,out headers);
                        f.timeline=GlobalTimeline.Parse(text,headers["x-published-checked-at"],headers["x-published-expires-at"],PriceBook.Now());
                        f.nextTry=Math.Max(start+65,Math.Min(f.nextTry,f.timeline.expires-25));
                    }catch(WebException ex){
                        using(var response=ex.Response as HttpWebResponse){
                            if(response!=null && (int)response.StatusCode==429){
                                f.nextTry=Math.Max(f.nextTry,RetryTime(response.Headers["Retry-After"],PriceBook.Now()));
                                throttled=true;
                                f.timeline.error="公告限流，稍后重试";
                            }else f.timeline.error="暂时无法连接公告源";
                        }
                    }catch(InvalidDataException ex){f.timeline.error=ex.Message;}
                    catch(Exception){f.timeline.error="暂时无法读取公告";}
                }
                f.MatchWindow();
                if(!throttled && !File.Exists(Path.Combine(PriceBook.Home,"forecast.paused"))){
                    long began=PriceBook.Now();
                    f.nextTry=Math.Max(f.nextTry,began+65);
                    try{f.Save();}catch(Exception){f.feed.error="无法保存动态缓存";return f;}
                    try{
                        WebHeaderCollection headers;
                        string text=PriceFeeds.Download(FeedEndpoint,2*1024*1024,out headers);
                        f.feed=TiboFeed.Parse(text,headers["x-published-checked-at"],headers["x-published-expires-at"],PriceBook.Now());
                        f.nextTry=Math.Max(began+65,Math.Min(f.nextTry,f.feed.expires-25));
                    }catch(WebException ex){
                        using(var response=ex.Response as HttpWebResponse){
                            if(response!=null && (int)response.StatusCode==429){
                                f.nextTry=Math.Max(f.nextTry,RetryTime(response.Headers["Retry-After"],PriceBook.Now()));
                                f.feed.error="动态限流，稍后重试";
                            }else f.feed.error="暂时无法连接动态源";
                        }
                    }catch(Exception){f.feed.error="暂时无法更新动态";}
                }
                try{f.Save();}catch(Exception){f.error="预测缓存写入失败";}
                return f;
            }finally{if(locked)gate.ReleaseMutex();}
        }
    }
}

public sealed class GlobalNotice {
    public string id,summary,original,url;
    public bool announced;
    public bool reply;
    public long end;
    public long at;
    public string Label(){return announced?"已公告":"公开线索";}
    // No userinfo, ports, query, fragments, escaped bytes or shell parameters.
    public static string SafeLink(string link){
        if(String.IsNullOrEmpty(link) || link.Length>350)return null;
        return Regex.IsMatch(link,@"\Ahttps://(?:(?:x|twitter)\.com/[A-Za-z0-9_]{1,32}/status/[0-9]{1,24}|(?:(?:www|help|developers|status)\.)?openai\.com/[A-Za-z0-9/_-]+)\z",
            RegexOptions.CultureInvariant)?link:null;
    }
    public static string Clean(string value,int limit){
        if(String.IsNullOrEmpty(value))return "";
        var text=Regex.Replace(value,@"https://t\.co/\w+"," ");
        text=Regex.Replace(text,@"[\p{C}\s]+"," ").Trim();
        return text.Length<=limit?text:text.Substring(0,limit-1)+"…";
    }
}

public sealed class GlobalTimeline {
    public CalendarEvent[] calendar=new CalendarEvent[0];
    public GlobalNotice[] items=new GlobalNotice[0];
    public long updated,expires;
    public string error;
    public bool Fresh(long now){return updated>0 && updated<=now+120 && now<expires && now<updated+900;}
    public static GlobalTimeline Parse(string body,string checkedAt,string expiresAt,long now){
        var root=PriceBook.Serializer().DeserializeObject(body) as Map;
        var rows=ResetForecast.Get(root,"events") as object[];
        long stamp=ResetForecast.Stamp(checkedAt);
        if(stamp<=0)stamp=ResetForecast.Stamp(ResetForecast.Get(root,"updated_at"));
        long expiry=ResetForecast.Stamp(expiresAt);
        if(rows==null || stamp<=0 || stamp>now+120 || Object.Equals(ResetForecast.Get(root,"stale"),true) ||
            (!String.IsNullOrEmpty(expiresAt) && expiry==0) || (!String.IsNullOrEmpty(checkedAt) && ResetForecast.Stamp(checkedAt)==0))
            throw new InvalidDataException("无法校验公告");
        var result=new GlobalTimeline{updated=stamp,expires=Math.Min(stamp+900,expiry>0?expiry:stamp+900)};
        if(!result.Fresh(now))throw new InvalidDataException("公告源已过期");
        result.calendar=CalendarEvent.Read(rows,now);
        var list=new List<GlobalNotice>();
        foreach(var row in rows.OfType<Map>()){
            if(!Object.Equals(ResetForecast.Get(row,"group"),"reset") ||
               !Object.Equals(ResetForecast.Get(row,"type"),"reset") ||
               !Object.Equals(ResetForecast.Get(row,"scope"),"global") ||
               !Object.Equals(ResetForecast.Get(row,"preview")??false,false) ||
               !Object.Equals(ResetForecast.Get(row,"banked_grant")??false,false))continue;
            var entry=new GlobalNotice{
                end=ResetForecast.WindowEnd(ResetForecast.Get(row,"official_window") as Map,ResetForecast.Stamp(ResetForecast.Get(row,"announced_at"))),
                id=ResetForecast.Get(row,"id") as string,at=ResetForecast.Stamp(ResetForecast.Get(row,"announced_at")),
                announced=Object.Equals(ResetForecast.Get(row,"announcement_state"),"announced"),
                summary=GlobalNotice.Clean(ResetForecast.Get(row,"localized_summary") as string,360),
                original=GlobalNotice.Clean(ResetForecast.Get(row,"summary") as string,580),
                url=GlobalNotice.SafeLink(ResetForecast.Get(row,"url") as string)};
            if(String.IsNullOrWhiteSpace(entry.id) || entry.id.Length>128 || entry.at<=0 || entry.at>now+120)continue;
            if(entry.summary=="")entry.summary=entry.original;
            if(entry.summary=="")continue;
            if(entry.summary==entry.original)entry.original=null;
            list.Add(entry);
        }
        result.items=list.OrderByDescending(n=>n.at).ThenByDescending(n=>n.announced)
            .GroupBy(n=>n.id).Select(g=>g.First()).Take(8).ToArray();
        return result;
    }
    public string Headline(bool paused,long now){
        if(paused)return "公告同步已暂停";
        if(items.Length==0)return error??(updated>0?"暂无全员重置公告":"正在等待公告同步");
        var n=items[0];
        return (Fresh(now) && error==null?"":"缓存 · ")+n.Label()+"  "+ResetForecast.Local(n.at,"MM/dd")+"  "+n.summary;
    }
    public object Json(bool paused,long now){
        return new{source=ResetForecast.Source,enabled=!paused,fresh=!paused && Fresh(now),
            checked_local=ResetForecast.Local(updated,"yyyy-MM-dd HH:mm:ss zzz"),error,
            items=items.Where(n=>!paused).Select(n=>new{type=n.announced?"announced":"clue",
                published_local=ResetForecast.Local(n.at,"yyyy-MM-dd HH:mm:ss zzz"),n.summary,n.original,url=GlobalNotice.SafeLink(n.url)}).ToArray()};
    }
}
