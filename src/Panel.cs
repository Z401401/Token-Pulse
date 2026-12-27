using System;
using System.Diagnostics;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Shapes;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Runtime.InteropServices;
using Path=System.IO.Path;
using Rectangle=System.Windows.Shapes.Rectangle;

partial class Panel : Window {
    const string White="#F3F6FF", Muted="#ACB6D5", Mint="#46EBC3", Blue="#67C6FF", Pink="#FF8EBE", Purple="#A899FF", Gold="#FFCA73", Track="#333955";
    const int W=WindowGeometry.BaseW, H=WindowGeometry.BaseH;
    static readonly Length wide=new Length(0,1),tall=new Length(0,1);
    static readonly Length RightX=W+wide,BottomY=H+tall;
    double extraX,extraY;
    readonly List<Action<double,double>> layout=new List<Action<double,double>>();
    void Bind(Action<double,double> update){
        layout.Add(update);update(extraX,extraY);
    }
    void SetSurface(double width,double height){
        double x,y;
        WindowGeometry.Surface(width,height,small,out x,out y);
        if(Math.Abs(extraX-x)<0.0001 && Math.Abs(extraY-y)<0.0001)return;
        extraX=x;extraY=y;
        frame.Width=W+x;frame.Height=small?64:H+y;
        foreach(var update in layout)update(x,y);
    }
    readonly Canvas frame=new Canvas{Width=W,Height=H};
    static Dictionary<string,Brush> brushes=new Dictionary<string,Brush>();
    static Brush B(string s) {
        if(!brushes.ContainsKey(s)){ var b=(Brush)new BrushConverter().ConvertFromString(s);b.Freeze();brushes.Add(s,b); }
        return brushes[s];
    }
    static LinearGradientBrush Gradient(string a,string b,double angle=0) {
        return new LinearGradientBrush(((SolidColorBrush)B(a)).Color,((SolidColorBrush)B(b)).Color,angle);
    }
    T Put<T>(T c,Length x,Length y,Length width=default(Length),Length height=default(Length)) where T:FrameworkElement {
        Canvas.SetLeft(c,x.At(extraX));Canvas.SetTop(c,y.At(extraY));
        if(width.Base>0)c.Width=width.At(extraX);
        if(height.Base>0)c.Height=height.At(extraY);
        if(x.Share!=0 || y.Share!=0 || width.Share!=0 || height.Share!=0){
            layout.Add((sx,sy)=>{
                if(x.Share!=0 && Canvas.GetLeft(c)!=x.At(sx))Canvas.SetLeft(c,x.At(sx));
                if(y.Share!=0 && Canvas.GetTop(c)!=y.At(sy))Canvas.SetTop(c,y.At(sy));
                if(width.Share!=0 && c.Width!=width.At(sx))c.Width=width.At(sx);
                if(height.Share!=0 && c.Height!=height.At(sy))c.Height=height.At(sy);
            });
        }
        (drawingLayer??frame).Children.Add(c);return c;
    }
    Border Box(Length x,Length y,Length w,Length h,string color,double r=7){
        return Put(new Border{Background=B(color),CornerRadius=new CornerRadius(r)},x,y,w,h);
    }
    TextBlock Text(Length x,Length y,string value,double size=12,string color=White,bool bold=false,Length width=default(Length),TextAlignment align=TextAlignment.Left){
        var t=new TextBlock{FontFamily=new FontFamily("Segoe UI, Microsoft YaHei UI"),Text=value,FontSize=size,Foreground=B(color),FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,TextAlignment=align};
        return Put(t,x,y,width);
    }
    void Button(Length x,Length y,Length w,Length h,string hint,Action click){
        var b=Box(x,y,w,h,"Transparent");
        b.ToolTip=hint; b.Cursor=Cursors.Hand;
        b.MouseEnter+=delegate{ b.Background=B("#19FFFFFF"); };
        b.MouseLeave+=delegate{ b.Background=B("Transparent"); };
        b.MouseLeftButtonDown+=(s,e)=>{e.Handled=true;click();};
    }
    static string N(long n){return n.ToString("N0",System.Globalization.CultureInfo.InvariantCulture);}
    static string Value(long? n){return n.HasValue?N(n.Value):"未提供";}
    static string Compact(long n){return n>=1000000000?(n/1e9).ToString("0.##")+"B":n>=1000000?(n/1e6).ToString("0.##")+"M":n>=1000?(n/1e3).ToString("0.#")+"K":N(n);}
    static string P(double? r){return r.HasValue?r.Value.ToString("0.#")+"%":"—";}
    static string RateLabel(double? n){return !n.HasValue?"未提供":n>0 && n<.01?"<0.01%":n.Value.ToString("0.##")+"%";}
    void Ring(Length x,double y,double? percent){
        Put(new Ellipse{Width=84,Height=84,Stroke=B(Track),StrokeThickness=8},x,y);
        if(percent>0){
            double angle=Math.Min(99.9999,percent.Value)*Math.PI/50;
            var g=new PathFigure{StartPoint=new Point(42,4)};
            g.Segments.Add(new ArcSegment(new Point(42+38*Math.Sin(angle),42-38*Math.Cos(angle)),new Size(38,38),0,angle>Math.PI,SweepDirection.Clockwise,true));
            Put(new System.Windows.Shapes.Path{Data=new PathGeometry(new[]{g}),Stroke=Gradient(Mint,Blue,65),StrokeThickness=8,StrokeStartLineCap=PenLineCap.Flat,StrokeEndLineCap=PenLineCap.Flat},x,y);
        }
        Text(x,y+20,P(percent),18,White,true,84,TextAlignment.Center);
        Text(x,y+45,"输入命中",10.5,Muted,false,84,TextAlignment.Center);
    }
    void Quota(Length x,int minutes,string title,string color){
        var l=reader.quota.Find(minutes);double? left=l.Left;
        if(left<=20)color=Gold;
        Length y=BottomY-153, w=141+wide/2;
        Box(x,y,w,89,"#222840",12);
        Text(x+11,y+11,title+"剩余",11,Muted);
        Text(x+10,y+7,left.HasValue?P(left):"待更新",left.HasValue?17:12,color,true,w-21,TextAlignment.Right);
        Box(x+11,y+36,w-22,6,Track,3);
        if(left>0)Box(x+11,y+36,(w-22)*Math.Max(.01,left.Value/100),6,color,3).Background=Gradient(color,minutes==300?Pink:Blue);
        Text(x+11,y+52,l.Reset.HasValue&&left.HasValue?l.Reset.Value.ToString("MM/dd  HH:mm")+" 恢复":"等待新额度记录",11.5,White);
        Box(x,y,w,89,"Transparent").ToolTip=(l.Reset.HasValue?"恢复时间  "+l.Reset.Value.ToString("yyyy-MM-dd HH:mm:ss")+"\n":"")+"账号额度包含官方云端任务的消耗。\n本机最新快照  "+(reader.asof==DateTime.MinValue?"暂无":reader.asof.ToString("MM/dd HH:mm:ss"))+"\n切换账号后请等待新记录。";
    }
    int scope=0, chart=0;
    bool small=false;
    Action updateModelBadge;
    string[] labels={"今日","本周","全部","最近一次","近 7 天"};
    string[] chartTitles={"总量","输出","缓存读","缓存写"};
    string[] chartColors={Blue,Pink,Mint,Purple};
    void Draw(bool transition=false){
        Canvas previous=ResetPlot(transition && !small);
        clearHover=null;updatePrediction=null;smallClock=null;updateModelBadge=null;layout.Clear();frame.Children.Clear();
        frame.Width=W+extraX;frame.Height=small?64:H+extraY;
        var bg=Box(0,0,RightX,small?(Length)64:BottomY,"#121628",9);
        bg.Background=Gradient("#1E2140","#111528",65);
        bg.BorderBrush=Gradient("#625E98","#2C3A50",70);bg.BorderThickness=new Thickness(1);
        var c=reader.Sum(scope);
        Box(17,17,8,8,reader.skipped>0?Gold:Mint,4);
        Text(33,9,small?labels[scope]+"   "+Compact(c.total_tokens)+"  ·  命中 "+P(c.hit_percent):"Token Pulse",small?14:16,White,true);
        if(!small){
            Box(RightX-174,7,95,26,"#383466",8);
            var entry=Text(RightX-174,11,focusChart?"‹  返回概览":"模型与比价  ›",12,White,true,95,TextAlignment.Center);
            if(!focusChart){
                updateModelBadge=delegate{
                    long now=PriceBook.Now();
                    int count=book.models.Names(now).Count(id=>book.models.Recent(id,now));
                    entry.Text=count==0?"模型与比价  ›":"模型比价  +"+(count>99?"99+":count.ToString());
                    entry.Foreground=B(count==0?White:Mint);
                };
                updateModelBadge();
            }
            Button(RightX-174,7,95,26,focusChart?"返回用量、预测与额度":"查看用量、比价与模型库。+ 数字表示近 7 天新收录的模型数",()=>{if(focusChart)ToggleChart();else OpenDetails();});
        }
        Text(RightX-69,5,small?"＋":"−",19,Muted,true,25,TextAlignment.Center);
        Text(RightX-39,6,"×",19,Muted,false,25,TextAlignment.Center);
        Button(RightX-73,4,31,31,small?"展开":"收起为迷你条",Toggle);
        Button(RightX-42,4,31,31,"关闭用量面板",()=>Close());
        if(small){
            Text(17,35,"5h  "+P(reader.quota.Find(300).Left),12,Gold,true);
            Text(100+wide/2,35,"周  "+P(reader.quota.Find(10080).Left),12,Purple,true);
            Text(175+wide,35,"入 "+Compact(c.input_tokens)+"  出 "+Compact(c.output_tokens),11,Blue,true,134,TextAlignment.Right);
            return;
        }
        Length tx=16;
        foreach(int j in new[]{0,1,4,2,3}){
            int k=j; Length width=(k==3?75:k==4?63:52)+wide/5;
            if(scope==k)Box(tx,43,width,26,"#6354D5",8);
            Text(tx,47,focusChart && k==2?"近 14 天":focusChart && k==3?"近 12 次":labels[k],12,scope==k?White:Muted,scope==k,width,TextAlignment.Center);
            Button(tx,43,width,26,k==1?"本地时间周一零点起":k==2?(focusChart?"近 14 天":"本机全部现存会话"):k==3?(focusChart?"最近 12 次模型请求":"本机最近一次模型请求"):labels[k],()=>{if(scope!=k){scope=k;Draw(true);}});
            tx+=width;
        }
        if(focusChart){Chart(previous);return;}
        Length col=117+wide*.34;
        Ring(19+wide*.17,104,c.hit_percent);
        Text(col,79,"主用量  /  Token",11,Muted).ToolTip="汇总本机日志，排除自动安全审核。未同步的云端用量不计入 Token 和估价。";
        Text(col-1,94,N(c.total_tokens),c.total_tokens>99999999999?17:c.total_tokens>999999999?20:23,White,true);
        string[] titles={"输入","输出","缓存读 · 命中","缓存写","未命中输入"};
        long?[] nums={c.input_tokens,c.output_tokens,c.cached_input_tokens,c.cache_write_input_tokens,c.uncached_input_tokens};
        string[] ink={Blue,Pink,Mint,Purple,Gold};
        bool showWrites=c.ShowWrites();
        for(int i=0;i<5;i++){
            if(i==3 && !showWrites)continue;
            int k=i; int y=showWrites?127+i*19:130+Math.Min(i,3)*24;
            Box(col+1,y+6,6,6,ink[i],3);Text(col+13,y,titles[i],11.5,Muted);
            Text(col+84,y-2,i==3?c.WriteLabel():Value(nums[i]),nums[i]>9999999999?11:13,ink[i],true,RightX-103-col,TextAlignment.Right);
            if(i==2 || i==3)Button(col,y-1,RightX-17-col,19,i==2?"有效命中已包含在输入量内，点击查看缓存读趋势":c.WriteHint()+"\n点击查看缓存写趋势。",()=>SwitchChart(k,bars));
        }
        Box(15,80,col-20,126,"Transparent").ToolTip="输入缓存命中率 = 有效命中 ÷ 输入\n缓存读写不会重复计入总消耗。";
        int modelCount=reader.Range(scope).Where(x=>x.model!=null).Select(x=>x.model).Distinct(StringComparer.OrdinalIgnoreCase).Count();
        var audit=reader.Review(scope);
        string auditTip=(scope==3?"最近一次审核":"自动安全审核")+"  "+N(audit.total_tokens)+" Token  ·  "+N(audit.requests)+" 次\n独立展示，不计入主用量或估价。点击查看明细。";
        Text(14,198,audit.requests>0?"审核 "+Compact(audit.total_tokens)+"  ›":modelCount>0?modelCount+" 个模型  ›":"查看明细  ›",11,Blue,true,col-15,TextAlignment.Center);
        Button(14,194,col-15,28,audit.requests>0?auditTip:"打开模型用量与费用比较",OpenDetails);
        Chart(previous);PredictionCard();
        Quota(17,300,"5 小时",Gold);Quota(168+wide/2,10080,"每周",Purple);
        var today=scope==0?c:reader.Sum(0);
        var week=scope==1?c:reader.Sum(1);
        Text(18,BottomY-52,"今日  "+Compact(today.total_tokens),12,Blue,true);
        Text(168+wide/2,BottomY-52,"本周  "+Compact(week.total_tokens),12,Mint,true);
        Button(15,BottomY-60,143+wide/2,28,"今日总用量  "+N(today.total_tokens),()=>{scope=0;Draw(true);});
        Button(166+wide/2,BottomY-60,143+wide/2,28,"本周总用量  "+N(week.total_tokens),()=>{scope=1;Draw(true);});
        Text(18,BottomY-27,reader.skipped>0?"部分记录未读取":reader.asof==DateTime.MinValue?"等待用量记录":"账号额度快照  "+reader.asof.ToString("MM/dd HH:mm:ss"),10.5,Muted);
        Text(RightX-155,BottomY-27,c.output_hit_percent.HasValue?"输出命中率  "+RateLabel(c.output_hit_percent):"输出占比  "+RateLabel(c.output_share_percent),11,Pink,true,124,TextAlignment.Right)
            .ToolTip=c.output_hit_percent.HasValue?"已记录的缓存输出 ÷ 总输出":"输出命中率未提供，无法计算。\n输出占比 = 输出 ÷ (输入 + 输出)。";
        foreach(int n in new[]{7,12,17})
            Put(new Line{X1=0,Y1=n-4,X2=n-4,Y2=0,Stroke=B(Purple),StrokeThickness=1.6},RightX-n-5,BottomY-n-5);
    }
}
