using System;
using System.IO;
using System.Net;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Map=System.Collections.Generic.Dictionary<string,object>;

// Only the public identifiers are retained. Server-supplied text is never executed.
public sealed class ModelSource {
    public long updated;
    public string error;
    public string[] ids=new string[0];
}

public sealed class ModelDirectory {
    const string Shared="https://raw.githubusercontent.com/openai/openai-python/main/src/openai/types/shared/";
    public static readonly string[] Urls={
        "https://raw.githubusercontent.com/openai/codex/main/codex-rs/models-manager/models.json",
        Shared+"chat_model.py",Shared+"responses_model.py"
    };
    public static readonly string[] Labels={"Codex","OpenAI Chat SDK","OpenAI Responses SDK"};
    static readonly StringComparer Key=StringComparer.OrdinalIgnoreCase;
    static readonly Regex Id=new Regex(@"\A[a-zA-Z0-9][a-zA-Z0-9_.:-]{0,127}\z",RegexOptions.CultureInvariant);
    public ModelSource[] sources={new ModelSource(),new ModelSource(),new ModelSource()};
    // The bundled snapshot and first sync establish the baseline with time 0.
    public Dictionary<string,long> discovered=new Dictionary<string,long>(Key);
    public long tried;
    public string warning;
    public static string[] Parse(string text,int kind){
        var result=new List<string>();
        if(kind==0){
            var root=PriceBook.Serializer().DeserializeObject(text) as Map;
            object rows;
            if(root==null || !root.TryGetValue("models",out rows) || !(rows is object[]))
                throw new InvalidDataException("目录格式变化");
            foreach(var row in ((object[])rows).OfType<Map>()){
                object visible,slug;
                if(!row.TryGetValue("visibility",out visible) || !Object.Equals(visible,"list") ||
                   !row.TryGetValue("slug",out slug) || !(slug is string))continue;
                result.Add((string)slug);
            }
        }else{
            // Read the generated SDK's Literal values as plain text, ignoring all documentation and code.
            string alias=kind==1?"ChatModel":"ResponsesModel";
            var type=Regex.Match(text,@"(?m)^"+alias+@"\s*:\s*TypeAlias\s*=\s*");
            if(!type.Success)throw new InvalidDataException("SDK 格式变化");
            int start=text.IndexOf("Literal[",type.Index+type.Length,StringComparison.Ordinal);
            int end=start<0?-1:text.IndexOf(']',start);
            if(start<0 || end<0 || start-type.Index>200)throw new InvalidDataException("SDK 格式变化");
            foreach(var line in text.Substring(start+8,end-start-8).Split(',')){
                var item=line.Trim();
                if(item.Length>=3 && (item[0]=='"' || item[0]=='\'') && item[0]==item[item.Length-1])
                    result.Add(item.Substring(1,item.Length-2));
            }
        }
        var ids=result.Where(s=>s!=null && Id.IsMatch(s)).Distinct(Key).ToArray();
        if(ids.Length==0 || ids.Length>5000)throw new InvalidDataException("没有可验证的模型 ID");
        return ids;
    }
    public static ModelDirectory Read(string file){
        var m=PriceBook.Serializer().Deserialize<ModelDirectory>(File.ReadAllText(file));
        if(m==null || m.sources==null || m.sources.Length!=Urls.Length || m.discovered==null ||
           m.sources.Any(s=>s==null || s.ids==null || s.ids.Any(id=>id==null || !Id.IsMatch(id))))
            throw new InvalidDataException("模型目录缓存无效");
        var rebuilt=new Dictionary<string,long>(Key);
        foreach(var d in m.discovered)if(Id.IsMatch(d.Key))rebuilt[d.Key]=d.Value;
        foreach(var id in m.sources.SelectMany(s=>s.ids))if(!rebuilt.ContainsKey(id))rebuilt[id]=0;
        m.discovered=rebuilt;return m;
    }
    public bool Due(long now,int hours){return hours>0 && (tried<=0 || tried>now || now-tried>=3600L*hours);}
    public bool Refresh(bool force,int hours,long now,Func<string,string> fetch){
        if(!force && !Due(now,hours))return false;
        tried=now;warning=null;
        var next=new ModelSource[Urls.Length];
        System.Threading.Tasks.Parallel.For(0,Urls.Length,i=>{
            var old=sources[i];
            try{
                next[i]=new ModelSource{ids=Parse(fetch(Urls[i]),i),updated=now};
            }catch(Exception ex){
                var web=ex as WebException;
                if(web!=null && web.Response!=null)web.Response.Close();
                next[i]=new ModelSource{ids=old.ids,updated=old.updated,
                    error=ex is InvalidDataException?ex.Message:"获取失败"};
            }
        });
        for(int i=0;i<next.Length;i++){
            foreach(string id in next[i].ids){
                if(!discovered.ContainsKey(id))discovered[id]=sources[i].ids.Length==0?0:now;
            }
        }
        sources=next;return true;
    }
    public bool Recent(string id,long now){
        long seen;return discovered.TryGetValue(id,out seen) && seen>0 && now>=seen && now-seen<604800;
    }
    public IEnumerable<string> Names(long now){
        return sources.SelectMany(x=>x.ids).Distinct(Key).OrderByDescending(id=>Recent(id,now)?discovered[id]:0);
    }
    public object Status(long now){
        var ids=Names(now).ToArray();
        return new{model_count=ids.Length,warning,checked_local=FeedState.Date(tried),
            new_last_7_days=ids.Where(id=>Recent(id,now)).Select(id=>new{id,first_seen_local=FeedState.Date(discovered[id])}).ToArray(),
            sources=sources.Select((s,i)=>new{name=Labels[i],url=Urls[i],updated_local=FeedState.Date(s.updated),s.error,s.ids}).ToArray()};
    }
}
