using System;
using System.IO;
using System.Net;
using System.Linq;
using System.Text;
using System.Globalization;
using System.Collections;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Map=System.Collections.Generic.Dictionary<string,object>;

// Prices are stored per million tokens in the currency of the source.
public class UnitPrice {
    public decimal? input, read, write, output, call;
    public long minInput;
    public bool Valid(){
        if(new[]{input,read,write,output,call}.Any(x=>x<0 || x>1000000))return false;
        return (call.HasValue && !input.HasValue && !output.HasValue) ||
            (!call.HasValue && input.HasValue && output.HasValue);
    }
}
public class Offer : UnitPrice {
    public string model;
    public string[] groups;
    public List<UnitPrice> tiers;
    public UnitPrice At(long tokens){
        UnitPrice found=this;
        if(tiers!=null)foreach(var tier in tiers)
            if(tier.minInput<=tokens && tier.minInput>found.minInput)found=tier;
        return found;
    }
}
public class Catalog {
    public string kind, currency="USD";
    public Dictionary<string,decimal> groups=new Dictionary<string,decimal>();
    public List<Offer> prices=new List<Offer>();
    private Dictionary<string,Offer> index;
    public Offer Find(string model){
        if(String.IsNullOrEmpty(model))return null;
        if(index==null){
            index=new Dictionary<string,Offer>(StringComparer.OrdinalIgnoreCase);
            foreach(var p in prices)index[p.model]=p;
        }
        Offer match;
        if(index.TryGetValue(model,out match))return match;
        // Only strip or add a known vendor prefix. Never infer a model from a substring.
        if(model.StartsWith("openai/",StringComparison.OrdinalIgnoreCase))
            return index.TryGetValue(model.Substring(7),out match)?match:null;
        string prefix=model.StartsWith("claude-",StringComparison.OrdinalIgnoreCase)?"anthropic/":
                      model.StartsWith("gemini-",StringComparison.OrdinalIgnoreCase)?"google/":"openai/";
        return index.TryGetValue(prefix+model,out match)?match:null;
    }
}

static class PriceFeeds {
    public const string Router="https://openrouter.ai/api/v1/models";
    public const string Reference="https://raw.githubusercontent.com/BerriAI/litellm/main/model_prices_and_context_window.json";
    const int MaxBytes=16*1024*1024;
    public static string Normalize(string value){
        value=(value??"").Trim();
        if(value.Length==0)return "";
        Uri u;
        if(!Uri.TryCreate(value,UriKind.Absolute,out u)||u.Scheme!=Uri.UriSchemeHttps||u.IsLoopback||
           u.UserInfo.Length>0||u.Query.Length>0||u.Fragment.Length>0||u.HostNameType!=UriHostNameType.Dns||
           u.Host.IndexOf('.')<0||u.Host.EndsWith(".local",StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("请填写公开的 HTTPS 网址，不能含账号、参数或密钥。");
        string path=u.AbsolutePath.TrimEnd('/');
        if(path=="" || path=="/login" || path=="/pricing")return u.GetLeftPart(UriPartial.Authority)+"/api/pricing";
        return u.AbsoluteUri;
    }
    public static string Fetch(string address){
        WebHeaderCollection headers;
        return Download(address,MaxBytes,out headers);
    }
    public static string Download(string address,int byteLimit,out WebHeaderCollection headers){
        var request=(HttpWebRequest)WebRequest.Create(address==ResetForecast.TimelineEndpoint||address==ResetForecast.FeedEndpoint?address:Normalize(address));
        request.Method="GET";request.Accept="application/json";request.UserAgent="TokenPulse/1.4.0 (+https://github.com/Z401401/Token-Pulse)";
        request.AllowAutoRedirect=false;request.UseDefaultCredentials=false;
        request.Timeout=15000;request.ReadWriteTimeout=15000;
        request.AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate;
        request.CachePolicy=new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);
        using(var response=(HttpWebResponse)request.GetResponse()){
            if(response.StatusCode!=HttpStatusCode.OK)throw new InvalidDataException("HTTP "+(int)response.StatusCode);
            headers=response.Headers;
            if(response.ContentLength>byteLimit)throw new InvalidDataException("响应过大");
            using(var stream=response.GetResponseStream())
            using(var data=new MemoryStream()){
                byte[] buffer=new byte[32768];int count;
                var timer=System.Diagnostics.Stopwatch.StartNew();
                while((count=stream.Read(buffer,0,buffer.Length))>0){
                    if(timer.Elapsed.TotalSeconds>35)throw new InvalidDataException("下载超时");
                    if(data.Length+count>byteLimit)throw new InvalidDataException("响应过大");
                    data.Write(buffer,0,count);
                }
                return new UTF8Encoding(false,true).GetString(data.GetBuffer(),0,(int)data.Length);
            }
        }
    }
    static object Field(Map m,string key){
        object x;
        return m!=null && m.TryGetValue(key,out x)?x:null;
    }
    static string Str(Map m,string key){return Field(m,key) as string;}
    static decimal? Num(Map m,string key){
        var x=Field(m,key);decimal value;
        if(x==null)return null;
        if(!Decimal.TryParse(Convert.ToString(x,CultureInfo.InvariantCulture),NumberStyles.Float,CultureInfo.InvariantCulture,out value)
            ||value<0||value>1000000)throw new FormatException();
        return value;
    }
    static IEnumerable<Map> Rows(object list){
        var seq=list as IList;
        return seq==null?Enumerable.Empty<Map>():seq.OfType<Map>();
    }
    static void Add(Catalog cat,Offer price){
        if(price==null || String.IsNullOrWhiteSpace(price.model) || price.model.Length>256 ||
           price.model.Any(char.IsControl) || !price.Valid())return;
        if(price.tiers!=null && price.tiers.Any(t=>!t.Valid() || t.minInput<=0))return;
        cat.prices.Add(price);
    }
    static Offer NewApi(Map row){
        string mode=Str(row,"billing_mode");
        if(!String.IsNullOrEmpty(mode) && mode!="ratio" && mode!="per_call")return null;
        var price=new Offer{model=Str(row,"model_name")};
        var groups=Field(row,"enable_groups") as IList;
        if(groups!=null)price.groups=groups.OfType<string>().ToArray();
        decimal? type=Num(row,"quota_type");
        if(type==1)price.call=Num(row,"model_price");
        else if(type==0){
            price.input=Num(row,"model_ratio")*2m;
            price.output=price.input*Num(row,"completion_ratio");
            price.read=price.input*Num(row,"cache_ratio");
            price.write=price.input*Num(row,"create_cache_ratio");
        }
        return price;
    }
    static void PerToken(UnitPrice p,Map m,bool router,string suffix){
        p.input=Num(m,(router?"prompt":"input_cost_per_token")+suffix)*1000000m;
        p.output=Num(m,(router?"completion":"output_cost_per_token")+suffix)*1000000m;
        p.read=Num(m,(router?"input_cache_read":"cache_read_input_token_cost")+suffix)*1000000m;
        p.write=Num(m,(router?"input_cache_write":"cache_creation_input_token_cost")+suffix)*1000000m;
    }
    static Offer RouterPrice(Map row){
        var m=Field(row,"pricing") as Map;
        if(m==null || Num(m,"request")>0)return null;
        var p=new Offer{model=Str(row,"id")};
        PerToken(p,m,true,"");
        foreach(var part in Rows(Field(m,"overrides"))){
            decimal? threshold=Num(part,"min_prompt_tokens");
            if(!threshold.HasValue || threshold!=Decimal.Truncate(threshold.Value))return null;
            var tier=new UnitPrice{minInput=(long)threshold.Value};
            PerToken(tier,part,true,"");
            if(p.tiers==null)p.tiers=new List<UnitPrice>();
            p.tiers.Add(tier);
        }
        return p;
    }
    static readonly Regex LongContext=new Regex(@"^input_cost_per_token(_above_([0-9]{1,6})(k?)_tokens)$");
    static Offer ReferencePrice(string model,Map row){
        if(row==null || !row.ContainsKey("input_cost_per_token"))return null;
        var p=new Offer{model=model};
        PerToken(p,row,false,"");
        foreach(string k in row.Keys){
            if(!k.StartsWith("input_cost_per_token_above_",StringComparison.Ordinal))continue;
            var match=LongContext.Match(k);if(!match.Success)continue;
            var tier=new UnitPrice{minInput=long.Parse(match.Groups[2].Value,CultureInfo.InvariantCulture)*(match.Groups[3].Value=="k"?1000:1)+1};
            PerToken(tier,row,false,match.Groups[1].Value);
            tier.output=tier.output??p.output;tier.read=tier.read??p.read;tier.write=tier.write??p.write;
            if(p.tiers==null)p.tiers=new List<UnitPrice>();
            p.tiers.Add(tier);
        }
        return p;
    }
    public static Catalog Parse(string text){
        text=text.TrimStart('\ufeff',' ','\t','\r','\n');
        if(!text.StartsWith("{",StringComparison.Ordinal))throw new InvalidDataException("未返回 JSON 价表，可能需要登录");
        var root=PriceBook.Serializer().DeserializeObject(text) as Map;
        if(root==null || Object.Equals(Field(root,"success"),false))throw new InvalidDataException("接口未提供公开价格");
        var cat=new Catalog();
        if(Field(root,"data") is IList){
            var rows=Rows(Field(root,"data")).ToList();
            bool newApi=rows.Any(x=>x.ContainsKey("model_name")&&x.ContainsKey("quota_type"));
            cat.kind=newApi?"New API":"OpenRouter";
            var ratios=Field(root,"group_ratio") as Map;
            if(newApi && ratios!=null)foreach(string g in ratios.Keys){
                decimal? n=Num(ratios,g);
                if(n.HasValue && g.Length<=100 && !g.Any(char.IsControl))cat.groups[g]=n.Value;
            }
            foreach(var row in rows){
                try{Add(cat,newApi?NewApi(row):RouterPrice(row));}catch(FormatException){}
            }
        }else if(Field(root,"prices") is IList && Str(root,"unit")=="1M"){
            cat.kind="Token Pulse";cat.currency=Str(root,"currency");
            if(cat.currency!="USD" && cat.currency!="CNY")throw new InvalidDataException("仅支持 USD 和 CNY");
            foreach(var row in Rows(Field(root,"prices"))){
                try{Add(cat,new Offer{model=Str(row,"model"),input=Num(row,"input"),output=Num(row,"output"),
                    read=Num(row,"read"),write=Num(row,"write"),call=Num(row,"call")});}catch(FormatException){}
            }
        }else{
            cat.kind="LiteLLM";
            foreach(var pair in root){
                try{Add(cat,ReferencePrice(pair.Key,pair.Value as Map));}catch(FormatException){}
            }
        }
        if(cat.prices.Count==0)throw new InvalidDataException("没有可识别的单价，请检查接口格式");
        return cat;
    }
}
