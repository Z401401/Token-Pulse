using System;
using System.Collections.Generic;
using System.Linq;

// Keep aggregation, missing-data rules and the normalized curve independent of
// WPF, viewport size and pointer motion. One series is reused for an entire drag.
internal sealed class Trend {
    public readonly Counts[] bins;
    public readonly Counts totals=new Counts();
    public readonly string[] names,labels;
    public readonly long?[] values;
    public readonly double[] slopes;
    public readonly int count,peak;
    public readonly double ceiling;
    public readonly string title;
    public readonly bool anyUsage,reported;
    public readonly long? total;
    public readonly int requestCount;
    public readonly int[] requests;
    public Trend(List<Sample> rows,int scope,int metric,DateTime now){
        bool hourly=scope==0,recent=scope==3;
        count=hourly?24:recent?Math.Max(1,Math.Min(rows.Count,12)):scope==2?14:7;
        title=hourly?"今日分时":recent?"最近 "+Math.Min(rows.Count,12)+" 次":scope==2?"近 14 天":scope==1?"本周每日":"近 7 天";
        DateTime start=hourly?now.Date:scope==1?now.Date.AddDays(-(((int)now.DayOfWeek+6)%7)):now.Date.AddDays(1-count);
        bins=Enumerable.Range(0,count).Select(i=>new Counts()).ToArray();
        names=new string[count];labels=new string[count];values=new long?[count];slopes=new double[count];
        requests=new int[count];
        if(recent){
            for(int i=0;i<count && i<rows.Count;i++){
                var row=rows[rows.Count-count+i];bins[i].Add(row.counts);requests[i]++;
                names[i]=row.time.ToString("HH:mm:ss");
            }
        }else foreach(var row in rows){
            int k=hourly?(int)Math.Floor((row.time-start).TotalHours):(row.time.Date-start).Days;
            if(k>=0 && k<count){bins[k].Add(row.counts);requests[k]++;}
        }
        anyUsage=requests.Any(x=>x>0);peak=-1;
        for(int i=0;i<count;i++){
            var time=hourly?start.AddHours(i):start.AddDays(i);
            if(!recent)names[i]=hourly?i.ToString("00")+" 时":time.ToString("MM/dd");
            if(hourly){if(i%6==0 || i==23)labels[i]=i.ToString("00")+"时";}
            else if(recent){if(i==0 || i==count-1 || (count>5 && i==count/2))labels[i]=names[i];}
            else if(count==7 || i==0 || i==4 || i==9 || i==13)labels[i]=names[i];
            if(!anyUsage || (!recent && time>now && requests[i]==0))continue;
            var c=bins[i];
            if(requests[i]>0)totals.Add(c);
            values[i]=requests[i]==0?0L:metric==1?c.output_tokens:metric==2?c.cached_input_tokens:
                metric==3?c.cache_write_input_tokens:(long?)c.total_tokens;
            if(values[i]>0 && (peak<0 || values[i]>values[peak]))peak=i;
        }
        requestCount=requests.Sum();
        reported=Enumerable.Range(0,count).Any(i=>requests[i]>0 && values[i].HasValue);
        if(!reported)Array.Clear(values,0,count);
        if(reported && !Enumerable.Range(0,count).Any(i=>requests[i]>0 && !values[i].HasValue))total=values.Sum();
        double highest=peak<0?1:values[peak].Value;
        double step=Math.Pow(10,Math.Floor(Math.Log10(highest)))/2;
        ceiling=Math.Max(2,Math.Ceiling(highest*1.065/step)*step);
        // Harmonic tangents keep adjacent points monotone, without fabricated peaks.
        for(int i=1;i<count-1;i++){
            if(!values[i-1].HasValue || !values[i].HasValue || !values[i+1].HasValue)continue;
            double a=Y(i)-Y(i-1),b=Y(i+1)-Y(i);
            if(a*b>0)slopes[i]=2*a*b/(a+b);
        }
    }
    public double X(int i){return (i+.5)/count;}
    public double Y(int i){return 1-values[i].GetValueOrDefault()/ceiling;}
    public double Out(int i){return Y(i)+slopes[i]/3;}
    public double In(int i){return Y(i)-slopes[i]/3;}
    public int Index(double fraction){return Math.Max(0,Math.Min(count-1,(int)(fraction*count)));}
}
