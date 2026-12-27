using System;
using System.Linq;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;
using System.Threading;
using System.Windows.Threading;

partial class Panel {
    ResetForecast forecast=ResetForecast.Load();
    bool checking,forecastFresh,timelineFresh,feedFresh;
    NewsWindow news;
    void OpenNews(){
        if(news==null){
            news=new NewsWindow(SourcePage);
            news.Closed+=delegate{news=null;};
            news.ShowData(forecast);news.Show();
        }
        if(news.WindowState==WindowState.Minimized)news.WindowState=WindowState.Normal;
        news.Activate();
    }
    Action updatePrediction;
    static void SourcePage(){
        try{Process.Start(new ProcessStartInfo(ResetForecast.Source){UseShellExecute=true});}
        catch(Exception){MessageBox.Show("请在浏览器打开 "+ResetForecast.Source,"Token Pulse");}
    }
    void ShowPrediction(){
        forecastFresh=forecast.Valid(PriceBook.Now());timelineFresh=forecast.timeline.Fresh(PriceBook.Now());feedFresh=forecast.feed.Fresh(PriceBook.Now());
        if(news!=null)news.ShowData(forecast);
        if(updatePrediction!=null)updatePrediction();
        if(details!=null)details.SetForecast(forecast);
    }
    void PollForecast(){
        long now=PriceBook.Now();
        if(forecastFresh!=forecast.Valid(now) || timelineFresh!=forecast.timeline.Fresh(now) || feedFresh!=forecast.feed.Fresh(now))ShowPrediction();
        if(checking || forecast.disabled || now<forecast.nextTry)return;
        checking=true;
        ThreadPool.QueueUserWorkItem(delegate{
            ResetForecast next;
            try{next=ResetForecast.Update();}
            catch(Exception){next=new ResetForecast{error="预测服务不可用",nextTry=PriceBook.Now()+180};}
            if(Dispatcher.HasShutdownStarted)return;
            Dispatcher.BeginInvoke(DispatcherPriority.Background,new Action(delegate{
                checking=false;
                next.disabled=forecast.disabled;forecast=next;
                ShowPrediction();
            }));
        });
    }
    void TogglePrediction(){
        try{
            ResetForecast.SetPaused(!forecast.disabled);
            forecast.disabled=!forecast.disabled;
            ShowPrediction();PollForecast();
        }catch(Exception){MessageBox.Show("未能保存预测偏好，请检查本地数据目录。","Token Pulse");}
    }
    long lastTick;
    TextBlock smallClock;
    void TickForecast(){
        long now=PriceBook.Now();
        if(lastTick==now)return;
        lastTick=now;
        if(IsVisible && smallClock!=null)smallClock.Text="观察  "+forecast.Countdown(now);
        if(details!=null)details.Clock(forecast,now);
        if(news!=null)news.Clock(now);
    }
    void PredictionCard(){
        Length y=BottomY-257;
        var card=Box(14,y,RightX-28,96,"#222941",12);
        card.Background=Gradient("#282B50","#1B2944",35);
        card.BorderBrush=B("#3E4569");card.BorderThickness=new Thickness(1);
        Text(25,y+6,"重置预测  ›",12,White,true);
        var stamp=Text(101,y+7,"",10,Muted,false,RightX-235);
        stamp.TextTrimming=TextTrimming.CharacterEllipsis;
        Button(18,y+3,RightX-154,22,"打开重置日历和 Tibo 动态",OpenNews);
        Text(RightX-143,y+6,"codex-reset.com ↗",10.5,Blue,false,116,TextAlignment.Right);
        Button(RightX-141,y+3,118,22,"打开社区预测来源 "+ResetForecast.Source,SourcePage);
        var nums=new TextBlock[3];
        string[] names={"信号评分","综合 24h","综合 48h"};
        string[] colors={Gold,Mint,Blue};
        Length part=(RightX-44)/3;
        for(int i=0;i<3;i++){
            Length x=22+part*i;
            Text(x,y+25,names[i],10.5,Muted,false,part,TextAlignment.Center);
            nums[i]=Text(x,y+37,"—",16,colors[i],true,part,TextAlignment.Center);
            if(i>0)Box(x,y+28,1,26,"#414A68",0);
        }
        var hit=Box(16,y+25,RightX-32,36,"Transparent");
        hit.Cursor=Cursors.Hand;
        hit.MouseLeftButtonDown+=(s,e)=>{e.Handled=true;OpenNews();};
        Box(25,y+62,RightX-50,1,"#414760",0);
        smallClock=Text(25,y+69,"",11,Gold,true,126);
        var global=Text(146,y+69,"",11,White,false,RightX-173,TextAlignment.Right);
        global.TextTrimming=TextTrimming.CharacterEllipsis;
        Button(18,y+64,RightX-36,28,"查看观察窗口、历史高峰、日历和动态",OpenNews);
        updatePrediction=delegate{
            var now=PriceBook.Now();
            nums[0].Text=forecast.Score(now);nums[1].Text=forecast.Joint(false,now);nums[2].Text=forecast.Joint(true,now);
            stamp.Text=forecast.Valid(now)?(forecast.error==null?"更新 ":"缓存 ")+ResetForecast.Local(forecast.updated,"HH:mm"):forecast.State(now);
            smallClock.Text="观察  "+forecast.Countdown(now);
            global.Text="全员 24/48h  "+forecast.Chance(false,now)+" / "+forecast.Chance(true,now);
            hit.ToolTip=forecast.Detail(now)+"\n点击查看重置详情";
        };
        updatePrediction();
    }
}

partial class CompareWindow {
    TextBlock forecastTime,ticker,forecastGlobal;
    TextBlock[] metrics=new TextBlock[4];
    Button pauseButton;
    Border predictionBox;
    void BuildForecast(StackPanel page,Action toggle,Action source,Action openNews){
        var stack=new StackPanel();
        predictionBox=Box(stack,"#EBEEFF",12,12);
        predictionBox.Margin=new Thickness(22,12,22,0);Add(page,predictionBox);
        var top=GridOf(0,-1,0,0);Add(stack,top);
        Add(top,Label("重置预测",15,Ink,true));
        forecastTime=Add(top,Label("",11.5,Sub),1);forecastTime.Margin=new Thickness(14,0,0,0);
        Add(top,Btn("codex-reset.com ↗",source,"Transparent",Purple),2);
        pauseButton=Add(top,Btn("暂停",toggle,"White",Purple),3);
        var grid=GridOf(-1,-1,-1,-1.26);grid.Margin=new Thickness(0,8,0,6);Add(stack,grid);
        var labels=new[]{"官方消息 · 社区评分","综合预测  24h","综合预测  48h","观察窗口倒计时"};
        var colors=new[]{Amber,Teal,Purple,"#AB435B"};
        for(int i=0;i<4;i++){
            var part=new StackPanel();
            var block=Box(part,"White",9,9);block.Margin=new Thickness(i==0?0:7,0,0,0);Add(grid,block,i);
            Add(part,Label(labels[i],11.5,Sub,true));
            metrics[i]=Add(part,Label("—",19,colors[i],true));
            block.Cursor=Cursors.Hand;block.MouseLeftButtonUp+=delegate{openNews();};
        }
        forecastGlobal=Add(stack,Label("",12,Ink,true,true));
        var row=GridOf(-1,0);Add(stack,row);row.Margin=new Thickness(0,6,0,0);
        ticker=Add(row,Label("",12,Sub));ticker.Margin=new Thickness(0,0,10,0);
        Add(row,Btn("重置日历与 Tibo 动态  ›",openNews,Purple,"White"),1);
    }
    public void Clock(ResetForecast f,long now){metrics[3].Text=f.Countdown(now);}
    public void SetForecast(ResetForecast f){
        long now=PriceBook.Now();
        metrics[0].Text=f.Score(now);metrics[1].Text=f.Joint(false,now);metrics[2].Text=f.Joint(true,now);
        Clock(f,now);
        forecastTime.Text=f.Valid(now)?(f.error==null?"更新于 ":"缓存于 ")+ResetForecast.Local(f.updated,"MM/dd HH:mm")+"   ·   综合含新增重置券   ·   置信度 "+(f.jointConfidence??"—"):f.State(now);
        forecastGlobal.Text=f.disabled?"已暂停预测、日历与动态同步":"纯全员 24h / 48h   "+f.Chance(false,now)+" / "+f.Chance(true,now)+"      上次全员  "+f.Last()+"      历史高峰  "+f.Peak(now)+"      本机时间";
        forecastGlobal.ToolTip=predictionBox.ToolTip=f.Detail(now);
        metrics[3].ToolTip=f.Until(now)+"\n到时仍需确认全员重置。";
        ticker.Text=f.TopStory(now);ticker.ToolTip=ticker.Text;
        pauseButton.Content=f.disabled?"启用":"暂停";
        pauseButton.ToolTip="控制预测、日历、公告与 Tibo 的同步";
    }
}

class NewsWindow : PulseWindow {
    readonly StackPanel body=new StackPanel{Margin=new Thickness(18,0,18,20)};
    readonly TextBlock status;
    TextBlock clock;
    ResetForecast data;
    int monthOffset,tab;
    long lastDay;
    bool valid,currentFeed,currentTimeline;
    readonly ScrollViewer scroll;
    public NewsWindow(Action source):base("Token Pulse  ·  重置日历与 Tibo 动态",950,890){
        var dock=new DockPanel();SetPage(dock);
        var title=GridOf(-1,0);
        var block=Box(title,"#191F3E",17,0);DockPanel.SetDock(block,Dock.Top);Add(dock,block);
        var left=Add(title,new StackPanel());
        Add(left,Label("重置日历与 Tibo 动态",19,"White",true));
        status=Add(left,Label("",11.5,"#C7CDE7"));status.Margin=new Thickness(0,4,0,0);
        Add(title,Btn("codex-reset.com ↗",source,"#363D68","#D6DBFF"),1);
        scroll=Scroll(body);Add(dock,scroll);
    }
    void Open(string link){
        var safe=GlobalNotice.SafeLink(link);if(safe==null)return;
        try{Process.Start(new ProcessStartInfo(safe){UseShellExecute=true});}
        catch(Exception){MessageBox.Show(this,"请在浏览器打开 "+safe,Title);}
    }
    public void Clock(long now){
        if(data==null)return;
        if(valid!=data.Valid(now)||currentFeed!=data.feed.Fresh(now)||currentTimeline!=data.timeline.Fresh(now)||lastDay!=now/86400){ShowData(data);return;}
        if(clock!=null)clock.Text=data.Countdown(now);
    }
    void Tile(Grid grid,int index,string title,string value,string hint,string ink){
        var p=new StackPanel();
        var card=Box(p,"White",11,11);card.Margin=new Thickness(index==0?0:7,0,0,0);Add(grid,card,index);
        Add(p,Label(title,12,Sub,true));
        var v=Add(p,Label(value,18,ink,true));v.Margin=new Thickness(0,3,0,3);
        if(index==3)clock=v;
        Add(p,Label(hint,11,Sub,false,true));
    }
    public void ShowData(ResetForecast f){
        long now=PriceBook.Now();data=f;clock=null;
        valid=f.Valid(now);currentFeed=f.feed.Fresh(now);currentTimeline=f.timeline.Fresh(now);lastDay=now/86400;
        body.Children.Clear();
        status.Text=f.disabled?"已暂停同步":(valid?(f.error==null?"预测更新  ":"预测缓存  ")+ResetForecast.Local(f.updated,"MM/dd HH:mm:ss"):f.State(now))+"    ·    社区数据，不能确认个人额度到账";
        if(f.disabled){Add(body,Label("请在「模型与比价」点击「启用」恢复同步。",14,Sub)).Margin=new Thickness(5,22,0,0);return;}
        var metrics=GridOf(-1,-1.24,-1.2,-1.45);Add(body,metrics).Margin=new Thickness(0,14,0,8);
        Tile(metrics,0,"官方消息信号",f.Score(now),"社区评分","#B46608");
        Tile(metrics,1,"综合 24h / 48h",f.Joint(false,now)+" / "+f.Joint(true,now),"含重置券 · 置信度"+(valid?f.jointConfidence??"—":"—"),Teal);
        Tile(metrics,2,"全员 24h / 48h",f.Chance(false,now)+" / "+f.Chance(true,now),"不含券 · 置信度"+(valid?f.confidence??"—":"—"),Purple);
        Tile(metrics,3,"观察窗口倒计时",f.Countdown(now),f.Until(now),"#AC395F");
        metrics.ToolTip=f.Detail(now);
        var signal=GridOf(-1,0);Add(body,signal);
        Add(signal,Label("上次全员重置  "+ResetForecast.Local(f.lastReset,"yyyy/MM/dd HH:mm:ss")+"     ·     综合历史高峰  "+f.Peak(now)+"    （本机时间）",12,Ink,true,true));
        if(valid && GlobalNotice.SafeLink(f.signalUrl)!=null)Add(signal,Btn("信号原文 ↗",()=>Open(f.signalUrl),"Transparent",Purple),1);
        if(valid && f.deadline>0)Add(body,Label("观察截止  "+ResetForecast.Local(f.deadline,"yyyy/MM/dd HH:mm:ss zzz")+"  ·  "+f.deadlineSource+"，到时仍需核实是否重置。",11.5,Sub,false,true));
        var nav=GridOf(-1,0,0,0);Add(body,nav).Margin=new Thickness(0,9,0,8);
        string freshness=(!currentTimeline||f.timeline.error!=null)?"   ·   历史缓存":"";
        Add(nav,Label("历史日历   /   UTC 日期"+freshness,14,Ink,true));
        Add(nav,Btn("‹ 上月",()=>{monthOffset--;ShowData(f);}),1).IsEnabled=monthOffset> -120;
        var today=Add(nav,Btn("本月",()=>{monthOffset=0;ShowData(f);},"White",Purple),2);
        today.Margin=new Thickness(6,0,6,0);
        Add(nav,Btn("下月 ›",()=>{monthOffset++;ShowData(f);}),3).IsEnabled=monthOffset<0;
        var months=GridOf(-1,-1);Add(body,months);
        var utc=DateTime.UtcNow;
        var first=new DateTime(utc.Year,utc.Month,1).AddMonths(monthOffset);
        Month(months,0,first.AddMonths(-1));Month(months,1,first);
        var hint=Add(body,Label("绿 · 全员重置      橙 · 最近全员重置      蓝 · 重置券动态      日期按 UTC 标记，悬停查看摘要。",11.5,Sub,false,true));
        hint.Margin=new Thickness(2,7,0,8);
        if(f.timeline.calendar.Length==0 || f.timeline.error!=null)Add(body,Label(f.timeline.error??"暂无历史记录",12,Amber));
        var actions=GridOf(0,0,0,0,-1);Add(body,actions).Margin=new Thickness(0,6,0,9);
        string[] names={"Tibo 帖子","回复","全部动态","公告与线索"};
        for(int i=0;i<names.Length;i++){
            int pick=i;
            var btn=Btn(names[i],()=>{tab=pick;ShowData(f);},i==tab?Purple:"#E7EBF5",i==tab?"White":Sub);
            Add(actions,btn,i).Margin=new Thickness(0,0,6,0);
        }
        var posts=tab==3?f.timeline.items:f.feed.items.Where(n=>tab==2||n.reply==(tab==1)).ToArray();
        bool fresh=tab==3?currentTimeline:currentFeed;
        string error=tab==3?f.timeline.error:f.feed.error;
        long updated=tab==3?f.timeline.updated:f.feed.updated;
        var state=Add(actions,Label((fresh&&error==null?"更新 ":"缓存 ")+ResetForecast.Local(updated,"MM/dd HH:mm")+" · "+posts.Length+" 条",11.5,Sub),4);
        state.TextAlignment=TextAlignment.Right;
        if(error!=null)Add(body,Label(error,12,Amber));
        if(posts.Length==0)Add(body,Label("暂无记录，等待来源更新。",13,Sub));
        foreach(var n in posts)Notice(n,tab==3);
    }
    void Month(Grid parent,int col,DateTime first){
        var stack=new StackPanel();var card=Box(stack,"White",11,12);
        card.Margin=col==0?new Thickness(0,0,5,0):new Thickness(5,0,0,0);
        Add(parent,card,col);
        Add(stack,Label(first.ToString("yyyy 年 M 月"),14,Ink,true)).Margin=new Thickness(6,0,0,6);
        var tile=new System.Windows.Controls.Primitives.UniformGrid{Columns=7,Rows=7};Add(stack,tile);
        foreach(char c in "一二三四五六日")Add(tile,Label(c.ToString(),11,Sub)).TextAlignment=TextAlignment.Center;
        for(int i=0;i<((int)first.DayOfWeek+6)%7;i++)Add(tile,new Border());
        string last=data.lastReset>0?DateTimeOffset.FromUnixTimeSeconds(data.lastReset).UtcDateTime.ToString("yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture):"";
        for(int day=1;day<=DateTime.DaysInMonth(first.Year,first.Month);day++){
            var dt=first.AddDays(day-1);
            string key=dt.ToString("yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture);
            var entries=data.timeline.calendar.Where(e=>e.date==key).ToArray();
            bool reset=entries.Any(e=>!e.banked),banked=entries.Any(e=>e.banked),latest=key==last;
            var label=Label(day.ToString(),12,latest?"#734100":reset?Teal:banked?"#235699":dt>DateTime.UtcNow.Date?"#B9C1CE":Sub,reset||banked||latest);
            label.TextAlignment=TextAlignment.Center;
            var cell=Box(label,latest?"#FFD28A":reset?"#C3F4DF":banked?"#DAEDFF":"#F4F6FB",3,5);
            cell.Height=24;cell.Margin=new Thickness(2);Add(tile,cell);
            if(banked){cell.BorderThickness=new Thickness(1);cell.BorderBrush=Paint("#619AEA");}
            if(entries.Length>0){
                cell.ToolTip=key+" UTC\n"+String.Join("\n",entries.Select(e=>(e.banked?"重置券 · ":"全员 · ")+e.summary));
                string url=entries.Select(e=>GlobalNotice.SafeLink(e.url)).FirstOrDefault(v=>v!=null);
                if(url!=null){cell.Cursor=Cursors.Hand;cell.MouseLeftButtonUp+=delegate{Open(url);};}
            }
        }
    }
    void Notice(GlobalNotice item,bool announcement){
        var stack=new StackPanel();var head=GridOf(0,-1,0);Add(stack,head);
        string tag=announcement?item.Label():item.reply?"Tibo 回复":"Tibo 帖子";
        Add(head,Box(Label(tag,11.5,Teal,true),"#DCF7EF",5,6));
        Add(head,Label(ResetForecast.Local(item.at,"yyyy/MM/dd HH:mm")+"  ·  "+(String.IsNullOrEmpty(item.original)?"原文":"中文机译"),11.5,Sub),1).Margin=new Thickness(9,0,0,0);
        var url=GlobalNotice.SafeLink(item.url);
        if(url!=null)Add(head,Btn("原文 ↗",()=>Open(url),"Transparent",Purple),2);
        Add(stack,Label(item.summary,14,Ink,true,true)).Margin=new Thickness(0,5,0,0);
        if(!String.IsNullOrEmpty(item.original))Add(stack,Label(item.original,12.5,Sub,false,true)).Margin=new Thickness(0,5,0,0);
        Add(body,Box(stack,"White",12,11)).Margin=new Thickness(0,0,0,8);
    }
}
