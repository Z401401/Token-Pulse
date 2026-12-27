using System;
using System.Collections.Generic;
using System.Linq;
using System.Globalization;

public class Site {
    public string name="",url="",group="",currency="USD";
    public decimal multiplier=1;
    public decimal? yuanPerUsd;
    public List<Offer> manual=new List<Offer>();
    public bool Valid(){
        return !String.IsNullOrWhiteSpace(name) && name.Length<=60 && !name.Any(char.IsControl) &&
            (currency=="CNY" || currency=="USD") && multiplier>0 && multiplier<=10000 &&
            (yuanPerUsd==null || (yuanPerUsd>0 && yuanPerUsd<=1000)) &&
            manual!=null && manual.All(p=>p!=null && !String.IsNullOrWhiteSpace(p.model) && p.Valid());
    }
}
public class ModelCost {
    public string model, price_model, source, reason, note;
    public int requests, tiered_requests;
    public decimal? cost;
    public decimal? all_write_cost, low_cost, high_cost;
    public long uncertain_input_tokens;
    public string range_issue;
    public decimal? input_per_million, read_per_million, write_per_million, output_per_million, per_call;
}
public class Estimate {
    public string site, currency;
    public decimal? total, subtotal, above_lowest;
    public decimal? all_write_total, range_low, range_high;
    public decimal? conservative_total {get{return range_high;}}
    public long uncertain_input_tokens;
    public string range_issue;
    public int priced_models;
    public List<ModelCost> models=new List<ModelCost>();
    public bool complete { get {return total.HasValue;} }
    public static void Differences(IEnumerable<Estimate> costs){
        foreach(var e in costs)e.above_lowest=null;
        foreach(var currency in costs.Where(c=>c.complete).GroupBy(c=>c.currency)){
            if(currency.Count()<2)continue;
            decimal min=currency.Min(c=>c.total.Value);
            foreach(var e in currency)e.above_lowest=e.total.Value-min;
        }
    }
}

// One selected group on a single site, resolved against the latest valid catalog.
class Pricing {
    public Site site;
    public FeedState state;
    public string group, issue;
    public decimal ratio=1;
    public decimal factor;
    public Catalog data {get{return state==null?null:state.data;}}
    public Pricing(Site s,FeedState feed){
        site=s;state=feed;group=s.group??"";factor=s.multiplier;
        if(data==null){issue=s.url==""?"仅手填":"暂无价表";return;}
        if(data.groups.Count>0){
            if(group==""){
                if(data.groups.ContainsKey("default"))group="default";
                else if(data.groups.Count==1)group=data.groups.Keys.First();
                else {issue="请选择分组";return;}
            }
            if(!data.groups.TryGetValue(group,out ratio)){issue="未找到该分组";return;}
        }else if(group!=""){issue="接口缺少分组倍率";return;}
        if(data.currency!=s.currency){
            if(data.currency=="USD" && s.yuanPerUsd.HasValue)factor*=s.yuanPerUsd.Value;
            else {issue=data.currency=="USD"?"请填写美元折算价":"请选择人民币";return;}
        }
        factor*=ratio;
    }
    public Offer Match(string model,out string source,out string reason,out decimal scale){
        reason=null;source=null;scale=site.multiplier;
        if(String.IsNullOrEmpty(model)){reason="日志缺少模型名";return null;}
        var manual=site.manual.FirstOrDefault(x=>String.Equals(x.model,model,StringComparison.OrdinalIgnoreCase));
        if(manual!=null){source="手填";return manual;}
        if(issue!=null){reason=issue=="仅手填"?"未填单价":issue;return null;}
        var offer=data.Find(model);
        if(offer==null){reason="未找到该模型单价";return null;}
        if(offer.groups!=null && !offer.groups.Contains("all") &&
            !(group!="" && offer.groups.Contains(group)) && !(group=="" && offer.groups.Contains("default"))){
            reason="当前分组未提供该模型";return null;
        }
        scale=factor;
        source=data.kind=="LiteLLM"?"LiteLLM 参考":data.kind;
        return offer;
    }
    public ModelCost Cost(ModelUsage usage){
        var result=new ModelCost{model=usage.model,requests=usage.requests};
        decimal scale;
        var offer=Match(usage.model,out result.source,out result.reason,out scale);
        if(offer==null)return result;
        result.price_model=offer.model;
        result.input_per_million=offer.input*scale;result.output_per_million=offer.output*scale;
        result.read_per_million=offer.read*scale;result.write_per_million=offer.write*scale;
        result.per_call=offer.call*scale;
        decimal amount=0,deltaLow=0,deltaHigh=0;
        var issues=new HashSet<string>();
        var notes=new HashSet<string>();
        if(offer.call.HasValue)amount=usage.requests*offer.call.Value;
        else foreach(var item in usage.samples){
            var c=item.counts;var p=offer.At(c.input_tokens);
            if(p!=offer)result.tiered_requests++;
            long read=c.cached_input_tokens??0, write=c.cache_write_input_tokens??0;
            if(read>c.input_tokens || write>c.input_tokens-read){
                result.reason="缓存读写与输入量冲突";return result;
            }
            if(!c.cached_input_tokens.HasValue && p.read!=p.input)notes.Add("缺缓存读量");
            if(!c.cache_write_input_tokens.HasValue && p.write.HasValue && p.write!=p.input)notes.Add("缺缓存写量");
            if(read>0 && !p.read.HasValue)notes.Add("缺缓存读价");
            if(write>0 && !p.write.HasValue)notes.Add("缺缓存写价");
            // Price only the uncertain portion again, using the price difference for this request's tier.
            // Explicit positive write counts are already included in the baseline.
            long remaining=c.input_tokens-read-write;
            if(!c.cached_input_tokens.HasValue && remaining>0)issues.Add("缺缓存读量");
            if(read>0 && !p.read.HasValue)issues.Add("缺缓存读价");
            if(write>0 && !p.write.HasValue)issues.Add("缺缓存写价");
            if(write==0 && remaining>0){
                result.uncertain_input_tokens+=remaining;
                if(!p.write.HasValue)issues.Add("缺缓存写价");
                else {
                    decimal difference=remaining*(p.write.Value-p.input.Value)/1000000m;
                    deltaLow+=Math.Min(0m,difference);
                    deltaHigh+=Math.Max(0m,difference);
                }
            }
            amount+=((c.input_tokens-read-write)*p.input.Value + read*(p.read??p.input.Value)
                +write*(p.write??p.input.Value) + c.output_tokens*p.output.Value)/1000000m;
        }
        if(notes.Count>0)result.note=String.Join("、",notes)+"，相应部分按普通输入估算";
        result.cost=amount*scale;
        if(issues.Count==0){
            result.low_cost=(amount+deltaLow)*scale;
            result.high_cost=(amount+deltaHigh)*scale;
            result.all_write_cost=(amount+deltaLow+deltaHigh)*scale;
        }else result.range_issue=String.Join("、",issues);
        return result;
    }
    public Estimate Compare(IEnumerable<ModelUsage> usages){
        var e=new Estimate{site=site.name,currency=site.currency};
        foreach(var item in usages){
            ModelCost c;
            try{c=Cost(item);}catch(OverflowException){c=new ModelCost{model=item.model,requests=item.requests,reason="金额超出范围"};}
            e.models.Add(c);
            if(c.cost.HasValue){e.priced_models++;e.subtotal=(e.subtotal??0)+c.cost.Value;}
        }
        // A partial subtotal cannot win a comparison for the full workload.
        if(e.priced_models==e.models.Count)e.total=e.subtotal;
        e.uncertain_input_tokens=e.models.Sum(m=>m.uncertain_input_tokens);
        if(!e.complete)e.range_issue=e.models.Count==0?"暂无用量":"模型价格不全";
        else if(e.models.Any(m=>!m.high_cost.HasValue))
            e.range_issue=String.Join("、",e.models.Where(m=>m.range_issue!=null).Select(m=>m.range_issue).Distinct());
        else{
            e.range_low=e.models.Sum(m=>m.low_cost.Value);
            e.range_high=e.models.Sum(m=>m.high_cost.Value);
            e.all_write_total=e.models.Sum(m=>m.all_write_cost.Value);
        }
        return e;
    }
}
