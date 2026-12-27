using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Web.Script.Serialization;

public class Counts {
    public long input_tokens, output_tokens, total_tokens;
    public long? cached_input_tokens, cache_read_input_tokens, cache_write_input_tokens, cached_output_tokens;
    public long? known_cache_write_tokens {get{return started?knownWrites:cache_write_input_tokens;}}
    public int missing_write_requests {get{return started?missingWrites:(this is RequestCounts && !cache_write_input_tokens.HasValue?1:0);}}
    long? knownWrites;
    public bool ShowWrites(){return known_cache_write_tokens>0;}
    int missingWrites;
    public double? output_hit_percent {get{return output_tokens>0 && cached_output_tokens.HasValue ? (double?)Math.Round(100.0*cached_output_tokens.Value/output_tokens,4):null;}}
    public double? output_share_percent {get{return input_tokens+output_tokens>0 ? (double?)Math.Round(100.0*output_tokens/(input_tokens+output_tokens),4):null;}}
    public string WriteLabel(){
        if(cache_write_input_tokens==0)return "日志为 0";
        if(!known_cache_write_tokens.HasValue)return "未提供";
        return (cache_write_input_tokens.HasValue?"":"≥ ")+known_cache_write_tokens.Value.ToString("N0",System.Globalization.CultureInfo.InvariantCulture);
    }
    public string WriteHint(){
        if(!cache_write_input_tokens.HasValue)return known_cache_write_tokens.HasValue?
            "只汇总已记录的写入量。另有 "+missing_write_requests+" 次请求缺少写入数据。":"没有可用的缓存写入记录。";
        return cache_write_input_tokens==0?"日志写入字段均为 0。无法据此确认服务端实际写入量。":"日志明确记录的缓存写入量，已包含在输入中。";
    }
    public long? uncached_input_tokens { get { return input_tokens-cached_input_tokens; } }
    public double? hit_percent { get { return input_tokens>0 && cached_input_tokens.HasValue ? (double?) Math.Round(cached_input_tokens.Value*100.0/input_tokens,2) : null; } }
    private bool started;
    public void Add(Counts c) {
        // A missing counter in any request makes that aggregate unknown, never a false zero.
        if(!started){cached_input_tokens=cache_write_input_tokens=0; started=true;}
        if(c.known_cache_write_tokens.HasValue)knownWrites=(knownWrites??0)+c.known_cache_write_tokens.Value;
        missingWrites+=c.missing_write_requests;
        if(c.output_tokens>0)cached_output_tokens=output_tokens==0?c.cached_output_tokens:cached_output_tokens+c.cached_output_tokens;
        input_tokens+=c.input_tokens; cached_input_tokens+=c.cached_input_tokens;
        cache_read_input_tokens=cached_input_tokens;
        cache_write_input_tokens+=c.cache_write_input_tokens;
        output_tokens+=c.output_tokens; total_tokens+=c.input_tokens+c.output_tokens;
    }
}
public class Limit {
    public int window_minutes;
    public double? used_percent;
    public long? resets_at;
    public DateTime? Reset { get { return resets_at.HasValue ? (DateTime?)DateTimeOffset.FromUnixTimeSeconds(resets_at.Value).LocalDateTime : null; } }
    public double? Left { get { return Reset>DateTime.Now && used_percent.HasValue ? (double?) Math.Max(0,100-used_percent.Value) : null; } }
    public object Json() { return new {used_percent, remaining_percent=Left, resets_at_local=Reset.HasValue?Reset.Value.ToString("yyyy-MM-dd HH:mm:ss zzz"):null}; }
}
public class Rate {
    public string limit_id;
    public Limit primary,secondary;
    public Limit Find(int minutes) { return new[]{primary,secondary}.FirstOrDefault(w=>w!=null && w.window_minutes==minutes) ?? new Limit(); }
}
public class WriteLifetimes {public long? ttl_30m_tokens,ttl_12h_tokens;}
public class InputBreakdown {
    public long? cached_tokens,cache_write_tokens;
    public WriteLifetimes cache_write_tokens_details;
}
public class OutputBreakdown { public long? cached_tokens; }
public class RequestCounts : Counts {
    public string model;
    public long? cache_write_tokens,cache_read_output_tokens;
    public InputBreakdown input_tokens_details;
    public OutputBreakdown output_tokens_details;
    public void Normalize(){
        var d=input_tokens_details;
        cached_input_tokens=cached_input_tokens??cache_read_input_tokens??(d==null?null:d.cached_tokens);
        var ttl=d==null?null:d.cache_write_tokens_details;
        long? detailed=d==null?null:d.cache_write_tokens;
        if(!detailed.HasValue && ttl!=null && ttl.ttl_30m_tokens>=0 && ttl.ttl_12h_tokens>=0 &&
            ttl.ttl_30m_tokens<=input_tokens-ttl.ttl_12h_tokens)detailed=ttl.ttl_30m_tokens+ttl.ttl_12h_tokens;
        // Use the request breakdown without summing aliases.
        if(!cache_write_input_tokens.HasValue || cache_write_input_tokens==0)
            cache_write_input_tokens=detailed??cache_write_tokens??cache_write_input_tokens;
        cached_output_tokens=cached_output_tokens??cache_read_output_tokens??(output_tokens_details==null?null:output_tokens_details.cached_tokens);
        if(cached_output_tokens<0 || cached_output_tokens>output_tokens)cached_output_tokens=null;
    }
}
public class Usage { public RequestCounts last_token_usage,total_token_usage; public string model; }
public class Payload {
    public string type,model,turn_id,to_model,model_provider;
    public bool? account_scoped;
    public object source;
    public Usage info; public Rate rate_limits;
    public bool IsAccountGuardian(){
        var fields=source as IDictionary<string,object>;
        object sub,kind;
        if(account_scoped!=true || model_provider!="openai" || fields==null || !fields.TryGetValue("subagent",out sub))return false;
        var agent=sub as IDictionary<string,object>;
        return agent!=null && agent.TryGetValue("other",out kind) && (kind as string)=="guardian";
    }
}
public class Event { public string type,timestamp,model; public Payload payload; }
public class Sample {
    public DateTime time; public Counts counts; public string key, model;
    public bool accountGuardian;
    public bool IsReview {get{return String.Equals(model,"codex-auto-review",StringComparison.OrdinalIgnoreCase);}}
}
public class ReviewUsage : Counts {
    public int requests,confirmed_account_requests;
    public ReviewUsage(IEnumerable<Sample> samples){
        foreach(var r in samples){Add(r.counts);requests++;if(r.accountGuardian)confirmed_account_requests++;}
    }
}
public class ModelUsage : Counts {
    public string model;
    public int requests;
    internal List<Sample> samples=new List<Sample>();
    public static List<ModelUsage> Group(IEnumerable<Sample> rows) {
        var result=new List<ModelUsage>();
        foreach(var g in rows.GroupBy(x=>x.model,StringComparer.OrdinalIgnoreCase)){
            var item=new ModelUsage{model=g.Key};
            foreach(var row in g){item.Add(row.counts);item.requests++;item.samples.Add(row);}
            result.Add(item);
        }
        return result.OrderByDescending(m=>m.total_tokens).ThenBy(m=>m.model).ToList();
    }
}

class Log {
    long position, modified;
    string previous, currentModel, turn;
    bool accountGuardian;
    Counts priorTotal;
    public int skipped;
    public Rate rate;
    public DateTime asof;
    public List<Sample> items=new List<Sample>();
    readonly JavaScriptSerializer parser=new JavaScriptSerializer{MaxJsonLength=16*1024*1024};
    static string Name(params string[] names){
        foreach(var n in names)if(!String.IsNullOrWhiteSpace(n) && n.Length<=256 && !n.Any(char.IsControl))return n.Trim();
        return null;
    }
    void Parse(string line) {
        if(line.IndexOf("\"turn_context\"",StringComparison.Ordinal)<0 &&
           line.IndexOf("\"session_meta\"",StringComparison.Ordinal)<0 &&
           line.IndexOf("\"model_reroute\"",StringComparison.Ordinal)<0 &&
           line.IndexOf("\"token_count\"",StringComparison.Ordinal)<0)return;
        if(line.Length>0 && line[0]=='\ufeff')line=line.Substring(1);
        var e=parser.Deserialize<Event>(line);
        if(e==null || e.payload==null)return;
        var p=e.payload;
        if(e.type=="session_meta" || e.type=="turn_context"){
            if(e.type=="session_meta")accountGuardian=p.IsAccountGuardian();
            currentModel=Name(p.model,e.model);turn=p.turn_id;return;
        }
        if(e.type!="event_msg")return;
        if(p.type=="model_reroute"){currentModel=Name(p.to_model,p.model);turn=p.turn_id??turn;return;}
        if(p.type!="token_count")return;
        var t=DateTimeOffset.Parse(e.timestamp).LocalDateTime;
        var r=e.payload.rate_limits;
        if(r!=null && (r.limit_id=="codex" || String.IsNullOrEmpty(r.limit_id)) && t>=asof && (r.primary!=null || r.secondary!=null)) {
            rate=r; asof=t;
        }
        var u=e.payload.info;
        if(u==null)return;
        var a=u.total_token_usage; var b=u.last_token_usage;
        if(b==null){skipped++;return;}
        b.Normalize();
        if(a!=null)a.Normalize();
        if(b.input_tokens<0 || b.output_tokens<0 || b.cached_input_tokens<0 || b.cached_input_tokens>b.input_tokens || b.cache_write_input_tokens<0){skipped++;return;}
        string context=p.turn_id!=null && turn!=null && p.turn_id!=turn ? null : currentModel;
        string model=Name(b.model,u.model,p.model,e.model,context);
        // Repeated cumulative snapshots carry the same last request. Forks can inherit prior totals.
        string stamp=a==null?e.timestamp+"/"+model+"/"+b.input_tokens+"/"+b.output_tokens+"/"+b.cached_input_tokens+"/"+b.cache_write_input_tokens
            :a.input_tokens+"/"+a.output_tokens+"/"+(a.cached_input_tokens??a.cache_read_input_tokens)+"/"+a.cache_write_input_tokens;
        if(previous==stamp)return;
        // Only a matching adjacent request can be recovered from cumulative counters.
        // Never attribute an inherited session or fork balance to its first request.
        if(a!=null && priorTotal!=null && a.input_tokens-priorTotal.input_tokens==b.input_tokens &&
            a.output_tokens-priorTotal.output_tokens==b.output_tokens){
            long? write=a.cache_write_input_tokens-priorTotal.cache_write_input_tokens;
            if(b.cache_write_input_tokens.GetValueOrDefault()==0 && write>0 && write<=b.input_tokens-(b.cached_input_tokens??0))
                b.cache_write_input_tokens=write;
            long? outputRead=a.cached_output_tokens-priorTotal.cached_output_tokens;
            if(!b.cached_output_tokens.HasValue && outputRead>=0 && outputRead<=b.output_tokens)
                b.cached_output_tokens=outputRead;
        }
        priorTotal=a;
        previous=stamp;
        items.Add(new Sample{time=t,counts=b,model=model,accountGuardian=accountGuardian,key=e.timestamp+"/"+stamp+"/"+b.input_tokens+"/"+b.output_tokens});
    }
    public bool Update(FileInfo f) {
        long size=f.Length; long mt=f.LastWriteTimeUtc.Ticks;
        if(size==position && modified==mt)return false;
        // Unrelated log events still advance the cursor, but should not invalidate a hovered chart.
        int priorCount=items.Count;
        var priorRate=rate;
        bool replaced=size<=position;
        using(var s=new FileStream(f.FullName,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
            if(replaced){position=0; items.Clear(); previous=currentModel=turn=null; priorTotal=null; accountGuardian=false; skipped=0; rate=null; asof=DateTime.MinValue;}
            s.Position=position;
            var buf=new byte[65536];
            using(var line=new MemoryStream()){
                while(s.Position<size){
                    int n=s.Read(buf,0,(int)Math.Min(buf.Length,size-s.Position));
                    if(n==0)break;
                    int start=0;
                    while(start<n){
                        int end=Array.IndexOf<byte>(buf,10,start,n-start);
                        if(end<0){line.Write(buf,start,n-start);break;}
                        line.Write(buf,start,end-start);
                        try{Parse(System.Text.Encoding.UTF8.GetString(line.GetBuffer(),0,(int)line.Length));}
                        catch(Exception){skipped++;}
                        line.SetLength(0);
                        start=end+1;
                        position=s.Position-n+start;
                    }
                }
                // Accept the last complete JSON object even without a newline. Retry a partial write later.
                if(line.Length>0){
                    string tail=System.Text.Encoding.UTF8.GetString(line.GetBuffer(),0,(int)line.Length).TrimEnd();
                    if(tail.EndsWith("}",StringComparison.Ordinal)){
                        try{Parse(tail);position=s.Position;}catch(Exception){}
                    }
                }
            }
            modified=mt;
        }
        return replaced || items.Count!=priorCount || rate!=priorRate;
    }
}
class Reader {
    Dictionary<string,Log> logs=new Dictionary<string,Log>(StringComparer.OrdinalIgnoreCase);
    public List<Sample> rows=new List<Sample>();
    public List<Sample> reviews=new List<Sample>();
    public Rate quota=new Rate();
    public DateTime asof;
    public int skipped;
    static IEnumerable<Sample> Unique(IGrouping<string,Sample> group){
        bool known=false;
        foreach(var model in group.Where(x=>x.model!=null).GroupBy(x=>x.model,StringComparer.OrdinalIgnoreCase)){
            known=true;yield return model.First();
        }
        if(!known)yield return group.First();
    }
    public void Refresh(string root) {
        var fresh=new Dictionary<string,Log>(StringComparer.OrdinalIgnoreCase);
        bool changed=false; skipped=0;
        foreach(string part in new[]{"sessions","archived_sessions"}) {
            var dir=new DirectoryInfo(Path.Combine(root,part));
            if(!dir.Exists)continue;
            try{
                foreach(var f in dir.EnumerateFiles("*.jsonl",SearchOption.AllDirectories)){
                    Log log;
                    if(!logs.TryGetValue(f.FullName,out log)){log=new Log();changed=true;}
                    try{changed|=log.Update(f);}catch(IOException){skipped++;}catch(UnauthorizedAccessException){skipped++;}
                    fresh[f.FullName]=log;
                    skipped+=log.skipped;
                }
            } catch(IOException){skipped++;} catch(UnauthorizedAccessException){skipped++;}
        }
        changed|=fresh.Count!=logs.Count; logs=fresh;
        if(!changed)return;
        // Deduplicate before splitting. Replacing both lists also publishes review-only changes to the desktop.
        var allRows=logs.Values.SelectMany(l=>l.items).GroupBy(x=>x.key).SelectMany(Unique).OrderBy(x=>x.time).ToList();
        rows=allRows.Where(x=>!x.IsReview).ToList();
        reviews=allRows.Where(x=>x.IsReview).ToList();
        var latest=logs.Values.OrderByDescending(l=>l.asof).FirstOrDefault();
        quota=latest==null?new Rate():latest.rate??new Rate();
        asof=latest==null?DateTime.MinValue:latest.asof;
    }
    public List<Sample> Range(int index) {return Period(rows,index);}
    public ReviewUsage Review(int index){return new ReviewUsage(Period(reviews,index));}
    static List<Sample> Period(List<Sample> rows,int index) {
        if(index==3)return rows.Skip(Math.Max(0,rows.Count-1)).ToList();
        if(index==2)return rows;
        DateTime start=DateTime.Today.AddDays(index==0?0:index==1?-(((int)DateTime.Today.DayOfWeek+6)%7):-6);
        return rows.Where(x=>x.time>=start && x.time<DateTime.Today.AddDays(1)).ToList();
    }
    public Counts Sum(int index){
        var c=new Counts();foreach(var x in Range(index))c.Add(x.counts);return c;
    }
    public string Json(PriceBook book,object reset_forecast=null){
        var by_model=new Dictionary<string,List<ModelUsage>>();
        var comparison=new Dictionary<string,List<Estimate>>();
        var auto_review=new Dictionary<string,ReviewUsage>();
        string[] periods={"today","week","all","last","rolling7"};
        for(int i=0;i<periods.Length;i++){
            var models=ModelUsage.Group(Range(i));
            auto_review[periods[i]]=Review(i);
            by_model[periods[i]]=models;
            comparison[periods[i]]=book.Compare(models);
        }
        return PriceBook.Serializer().Serialize(new {today=Sum(0),week=Sum(1),rolling7=Sum(4),all=Sum(2),last=Sum(3),requests=rows.Count,skipped,
            by_model,comparison,auto_review,pricing=book.Status(),reset_forecast,
            quota_snapshot_local=asof==DateTime.MinValue?null:asof.ToString("yyyy-MM-dd HH:mm:ss zzz"),five_hour=quota.Find(300).Json(),weekly=quota.Find(10080).Json()});
    }
}
