using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Map=System.Collections.Generic.Dictionary<string,object>;

public sealed partial class ResetForecast {
    public const string FeedEndpoint=Source+"api/feed?locale=zh";
    public int? jointDay,jointTwo,score,peakStart,peakEnd;
    public long deadline,signalAt;
    public string jointConfidence,deadlineSource,signalUrl,signalId;
    public TiboFeed feed=new TiboFeed();
    static int? Optional(object value,int max=100){
        int n;
        return int.TryParse(Convert.ToString(value,CultureInfo.InvariantCulture),out n) && n>=0 && n<=max?(int?)n:null;
    }
    static string Confidence(object c){
        return Object.Equals(c,"high")?"高":Object.Equals(c,"medium")?"中":Object.Equals(c,"low")?"低":"未知";
    }
    internal void ReadOutlook(Map root,long now){
        var joint=Get(root,"reset_outlook") as Map;
        if(!Object.Equals(Get(joint,"scope"),"global_or_new_banked"))joint=null;
        var jp=Get(joint,"probabilities") as Map;
        long stamp=Stamp(Get(joint,"updated_at"));
        if(stamp==0 || (stamp<=now+120 && stamp+900>now)){
            jointDay=Optional(Get(jp,"rounded_24h"));jointTwo=Optional(Get(jp,"rounded_48h"));
            if(!jointDay.HasValue || !jointTwo.HasValue || jointDay>jointTwo)jointDay=jointTwo=null;
            jointConfidence=Confidence(Get(joint,"confidence"));
            var peak=Get(joint,"time_window") as Map;
            if(Object.Equals(Get(peak,"timezone"),"UTC")){
                peakStart=Optional(Get(peak,"start_hour"),23);peakEnd=Optional(Get(peak,"end_hour"),24);
            }
        }else joint=null;
        var msg=Get(joint,"display_signal") as Map ?? Get(root,"official_signal") as Map;
        signalAt=Stamp(Get(msg,"at"));
        if(signalAt<=lastReset || signalAt<=0 || signalAt>now+120 || Object.Equals(Get(msg,"active"),false))return;
        signalId=GlobalNotice.Clean(Get(msg,"tweet_id") as string,48);
        signalUrl=GlobalNotice.SafeLink(Get(msg,"url") as string);
        score=Optional(Get(Get(msg,"score") as Map,"value"))??Optional(Get(Get(root,"signal_score") as Map,"value"))
              ??Optional(Get(Get(root,"probabilities") as Map,"signal_percent"));
        var window=Get(msg,"window") as Map;
        long until=WindowEnd(window,signalAt);
        if(until>0){deadline=until;deadlineSource="来源时间窗";}
        else{
            deadline=ParsePacific(Get(msg,"summary") as string,signalAt);
            if(deadline>0)deadlineSource="按原文换算";
        }
    }
    internal static long WindowEnd(Map window,long at){
        long end=Stamp(Get(window,"target_at"));
        if(end==0)end=Stamp(Get(window,"end_at"));
        return end>at && end-at<=7*86400?end:0;
    }
    public void MatchWindow(){
        if(String.IsNullOrEmpty(signalId) || signalAt<=lastReset)return;
        var evt=timeline.items.FirstOrDefault(x=>x.id==signalId);
        if(evt!=null && evt.end>signalAt && evt.end-signalAt<=7*86400){
            deadline=evt.end;deadlineSource="来源时间窗";
        }
    }
    // Only interpret explicit Pacific clock times with an unambiguous relative date.
    internal static long ParsePacific(string raw,long at){
        if(at<=0 || String.IsNullOrWhiteSpace(raw) || raw.Length>4096)return 0;
        var text=Regex.Replace(raw,@"\s+"," ");
        var days=Regex.Matches(text,@"\b(today|tomorrow)\b",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        var times=Regex.Matches(text,@"\b(?:by|before|at|until|lands?)\s+(1[0-2]|[1-9])(?::([0-5][0-9]))?\s*([ap])\.?m\.?\s+(pst|pdt|pt)\b",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        if(days.Count!=1 || times.Count!=1 || Regex.IsMatch(text,@"\b(?:not|cancelled|canceled|postponed|delayed)\b",RegexOptions.IgnoreCase))return 0;
        var t=times[0];var day=days[0];
        if(Math.Abs(t.Index-day.Index)>180)return 0;
        int h=int.Parse(t.Groups[1].Value)%12+(t.Groups[3].Value.ToLowerInvariant()=="p"?12:0);
        int min=t.Groups[2].Success?int.Parse(t.Groups[2].Value):0;
        var zone=t.Groups[4].Value.ToUpperInvariant();
        var sent=DateTimeOffset.FromUnixTimeSeconds(at);
        int plus=day.Value.ToLowerInvariant()=="tomorrow"?1:0;
        long result;
        if(zone=="PT"){
            TimeZoneInfo pacific;
            try{pacific=TimeZoneInfo.FindSystemTimeZoneById("Pacific Standard Time");}
            catch(TimeZoneNotFoundException){return 0;}catch(InvalidTimeZoneException){return 0;}
            var target=TimeZoneInfo.ConvertTime(sent,pacific).Date.AddDays(plus).AddHours(h).AddMinutes(min);
            if(pacific.IsAmbiguousTime(target)||pacific.IsInvalidTime(target))return 0;
            result=new DateTimeOffset(target,pacific.GetUtcOffset(target)).ToUnixTimeSeconds();
        }else{
            var offset=TimeSpan.FromHours(zone=="PDT"?-7:-8);
            var target=sent.ToOffset(offset).Date.AddDays(plus).AddHours(h).AddMinutes(min);
            result=new DateTimeOffset(target,offset).ToUnixTimeSeconds();
        }
        return result>at?result:0;
    }
    public string Joint(bool longer,long now){
        var n=longer?jointTwo:jointDay;
        return Valid(now)&&n.HasValue?n.Value+"%":"—";
    }
    public string Score(long now){return Valid(now)&&score.HasValue?score.Value+"%":"—";}
    public string Countdown(long now){
        if(disabled)return "已暂停";
        if(!Valid(now))return "待更新";
        if(deadline<=0)return "暂无明确时间";
        if(deadline<=now)return "已截止，待确认";
        long left=deadline-now;
        return String.Format("{0:00}:{1:00}:{2:00}",left/3600,left/60%60,left%60);
    }
    public string Peak(long now){
        if(!Valid(now)||!peakStart.HasValue||!peakEnd.HasValue)return "—";
        var start=DateTimeOffset.FromUnixTimeSeconds(now).UtcDateTime.Date.AddHours(peakStart.Value);
        int span=(peakEnd.Value-peakStart.Value+24)%24;
        if(span==0)return "—";
        var a=start.ToLocalTime();var b=start.AddHours(span).ToLocalTime();
        return a.ToString("HH:mm")+"–"+(b.Date!=a.Date?"次日 ":"")+b.ToString("HH:mm");
    }
    public string Until(long now){
        return Valid(now)&&deadline>0?Local(deadline,"MM/dd HH:mm")+" · "+deadlineSource:"无可核实的截止时间";
    }
    public string Last(){return disabled?"—":Local(lastReset,"MM/dd HH:mm");}
    public string TopStory(long now){
        if(disabled)return "动态已暂停";
        var n=feed.items.FirstOrDefault();
        if(n==null)return timeline.Headline(disabled,now);
        return (feed.Fresh(now)&&feed.error==null?"":"缓存 · ")+"Tibo  "+n.summary;
    }
}
public class CalendarEvent {
    public string date,summary,url;
    public bool banked;
    public static CalendarEvent[] Read(object[] rows,long now){
        var events=new List<CalendarEvent>();
        foreach(var r in rows.OfType<Map>()){
            if(!Object.Equals(ResetForecast.Get(r,"scope"),"global") || Object.Equals(ResetForecast.Get(r,"preview"),true))continue;
            bool reset=Object.Equals(ResetForecast.Get(r,"type"),"reset") && Object.Equals(ResetForecast.Get(r,"group"),"reset");
            bool confirmed=Object.Equals(ResetForecast.Get(r,"confirmed"),true) || Object.Equals(ResetForecast.Get(r,"announcement_state"),"announced");
            bool banked=Object.Equals(ResetForecast.Get(r,"banked_grant"),true);
            if(!confirmed || (!reset&&!banked))continue;
            var stamp=ResetForecast.Stamp(ResetForecast.Get(r,"announced_at"));
            if(stamp<=0||stamp>now+120)continue;
            string date=DateTimeOffset.FromUnixTimeSeconds(stamp).UtcDateTime.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);
            var e=new CalendarEvent{date=date,banked=banked&&!reset,
                summary=GlobalNotice.Clean(ResetForecast.Get(r,"localized_summary") as string,320),
                url=GlobalNotice.SafeLink(ResetForecast.Get(r,"url") as string)};
            if(e.summary=="")e.summary=GlobalNotice.Clean(ResetForecast.Get(r,"summary") as string,320);
            events.Add(e);
            if(banked && reset)events.Add(new CalendarEvent{date=date,banked=true,summary=e.summary,url=e.url});
        }
        return events.GroupBy(e=>e.date+"/"+e.banked+"/"+e.url).Select(g=>g.First()).OrderByDescending(e=>e.date).Take(500).ToArray();
    }
}
public class TiboFeed {
    public GlobalNotice[] items=new GlobalNotice[0];
    public long updated,expires;
    public string error;
    public bool Fresh(long now){return updated>0 && updated<=now+120 && now<expires && now<updated+900;}
    public static TiboFeed Parse(string body,string check,string expiry,long now){
        var root=PriceBook.Serializer().DeserializeObject(body) as Map;
        var tweets=ResetForecast.Get(root,"tweets") as object[];
        var more=ResetForecast.Get(root,"radar_context") as object[]??new object[0];
        long stamp=ResetForecast.Stamp(check??ResetForecast.Get(root,"fetched_at"));
        long end=String.IsNullOrEmpty(expiry)?stamp+900:ResetForecast.Stamp(expiry);
        var feed=new TiboFeed{updated=stamp,expires=Math.Min(stamp+900,end)};
        if(tweets==null || !feed.Fresh(now) || Object.Equals(ResetForecast.Get(root,"stale"),true))throw new InvalidDataException("动态已过期或不完整");
        var entries=new List<GlobalNotice>();
        foreach(var row in tweets.Concat(more).OfType<Map>()){
            string url=GlobalNotice.SafeLink(ResetForecast.Get(row,"url") as string);
            if(url==null || !Regex.IsMatch(url,@"^https://(?:x|twitter)\.com/thsottiaux/status/\d+$",RegexOptions.IgnoreCase))continue;
            long at=ResetForecast.Stamp(ResetForecast.Get(row,"at"));
            if(at<=0 || at>now+120)continue;
            var en=GlobalNotice.Clean(ResetForecast.Get(row,"text") as string,1400);
            var zh=GlobalNotice.Clean(ResetForecast.Get(row,"localized_text") as string,1400);
            if(en==""&&zh=="")continue;
            entries.Add(new GlobalNotice{id=url.Substring(url.LastIndexOf('/')+1),at=at,url=url,
                reply=Object.Equals(ResetForecast.Get(row,"is_reply"),true) || ResetForecast.Get(row,"replying_to") is string ||
                    (ResetForecast.Get(row,"is_reply")==null && Regex.IsMatch(en,@"^@[A-Za-z0-9_]+\s")),
                summary=zh!=""?zh:en,original=zh!="" && zh!=en?en:null});
        }
        feed.items=entries.GroupBy(n=>n.id).Select(g=>g.First()).OrderByDescending(n=>n.at).Take(32).ToArray();
        return feed;
    }
    public object Json(bool paused,long now){
        return new {source=ResetForecast.Source,fresh=!paused&&Fresh(now),error,
            checked_local=ResetForecast.Local(updated,"yyyy-MM-dd HH:mm:ss zzz"),
            items=items.Where(n=>!paused).Select(n=>new {n.id,n.reply,published_local=ResetForecast.Local(n.at,"yyyy-MM-dd HH:mm:ss zzz"),n.summary,n.original,url=GlobalNotice.SafeLink(n.url)}).ToArray()};
    }
}
