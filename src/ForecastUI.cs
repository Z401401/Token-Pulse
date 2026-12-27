using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;
using System.Threading;
using System.Windows.Threading;

partial class Panel {
    ResetForecast forecast=ResetForecast.Load();
    bool checking,forecastFresh,timelineFresh;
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
        forecastFresh=forecast.Valid(PriceBook.Now());timelineFresh=forecast.timeline.Fresh(PriceBook.Now());
        if(news!=null)news.ShowData(forecast);
        if(updatePrediction!=null)updatePrediction();
        if(details!=null)details.SetForecast(forecast);
    }
    void PollForecast(){
        long now=PriceBook.Now();
        if(forecastFresh!=forecast.Valid(now) || timelineFresh!=forecast.timeline.Fresh(now))ShowPrediction();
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
    void PredictionCard(){
        Length y=BottomY-257;
        var card=Box(14,y,RightX-28,96,"#222941",12);
        card.Background=Gradient("#282B50","#1B2944",35);
        card.BorderBrush=B("#3E4569");card.BorderThickness=new Thickness(1);
        Text(26,y+8,"全员重置预测",12,White,true);
        var status=Text(107,y+9,"",10.5,Purple,false,RightX-238);
        status.TextTrimming=TextTrimming.CharacterEllipsis;
        Text(RightX-143,y+9,"codex-reset.com ↗",10.5,Blue,false,116,TextAlignment.Right);
        Button(RightX-141,y+4,118,24,"打开社区预测来源 "+ResetForecast.Source,SourcePage);
        var numbers=new TextBlock[2];var tracks=new Border[2];
        Length cell=128+wide/2;
        for(int i=0;i<2;i++){
            Length x=i==0?(Length)26:172+wide/2;
            Text(x,y+33,i==0?"24 小时内":"48 小时内",11,Muted);
            numbers[i]=Text(x,y+28,"—",16,i==0?Mint:Blue,true,cell,TextAlignment.Right);
            Box(x,y+55,cell,4,"#3C4563",2);
            tracks[i]=Box(x,y+55,1,4,i==0?Mint:Blue,2);
            tracks[i].Background=i==0?Gradient("#18B6B3",Mint):Gradient("#6782FF",Blue);
        }
        var hit=Box(16,y+26,RightX-32,36,"Transparent");
        hit.Cursor=Cursors.Hand;
        hit.MouseLeftButtonDown+=(s,e)=>{e.Handled=true;OpenDetails();};
        Box(26,y+66,RightX-52,1,"#38405E",0);
        var headline=Text(26,y+72,"",11,White,false,RightX-68);
        headline.TextTrimming=TextTrimming.CharacterEllipsis;
        Text(RightX-40,y+67,"›",17,Blue,true,14,TextAlignment.Right);
        Button(18,y+66,RightX-36,28,"查看全员重置公告与线索，含发布时间和原文",OpenNews);
        Action widths=delegate{
            long now=PriceBook.Now();bool valid=forecast.Valid(now);
            tracks[0].Width=valid?cell.At(extraX)*forecast.day.Value/100:0;
            tracks[1].Width=valid?cell.At(extraX)*forecast.twoDays.Value/100:0;
        };
        Bind((sx,sy)=>widths());
        updatePrediction=delegate{
            long now=PriceBook.Now();
            headline.Text=forecast.timeline.Headline(forecast.disabled,now);
            status.Text=forecast.State(now);status.ToolTip=forecast.Detail(now);
            numbers[0].Text=forecast.Chance(false,now);numbers[1].Text=forecast.Chance(true,now);
            hit.ToolTip=forecast.Detail(now)+"\n点此打开详情与开关。";widths();
        };
        updatePrediction();
    }
}

partial class CompareWindow {
    TextBlock forecast24,forecast48,forecastNote,forecastTime,ticker;
    Button pauseButton;
    Border predictionBox;
    void BuildForecast(StackPanel page,Action toggle,Action source,Action openNews){
        var grid=GridOf(140,98,98,-1,132,66);
        var stack=new StackPanel();Add(stack,grid);
        predictionBox=Box(stack,"#EAEAFB",10,10);
        predictionBox.Margin=new Thickness(22,12,22,0);
        Add(page,predictionBox);
        var name=Add(grid,new StackPanel{VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(5,0,0,0)});
        Add(name,Label("全员重置预测",14,Ink,true));Add(name,Label("社区估算 · 非个人额度",11,Sub));
        var col=Add(grid,new StackPanel{VerticalAlignment=VerticalAlignment.Center},1);
        Add(col,Label("24 小时内",11,Sub));forecast24=Add(col,Label("—",17,Teal,true));
        col=Add(grid,new StackPanel{VerticalAlignment=VerticalAlignment.Center},2);
        Add(col,Label("48 小时内",11,Sub));forecast48=Add(col,Label("—",17,Purple,true));
        col=Add(grid,new StackPanel{VerticalAlignment=VerticalAlignment.Center},3);
        forecastNote=Add(col,Label("",12,Ink,true));forecastTime=Add(col,Label("",11,Sub));
        Add(grid,Btn("codex-reset.com ↗",source,"Transparent",Purple),4).Padding=new Thickness(1);
        pauseButton=Add(grid,Btn("暂停",toggle,"White",Purple),5);
        var row=GridOf(-1,0);Add(stack,row).Margin=new Thickness(5,5,0,0);
        ticker=Add(row,Label("",12,Ink));
        ticker.Margin=new Thickness(0,0,10,0);
        Add(row,Btn("公告与线索  ›",openNews,"White",Purple),1);
    }
    public void SetForecast(ResetForecast f){
        long now=PriceBook.Now();
        ticker.Text=f.timeline.Headline(f.disabled,now);ticker.ToolTip=ticker.Text;
        forecast24.Text=f.Chance(false,now);forecast48.Text=f.Chance(true,now);
        forecastNote.Text=f.State(now)+(f.Valid(now) && f.signal?"  ·  有公开线索":"");
        forecastTime.Text=f.disabled?"预测与公告已暂停":f.Valid(now)?"更新于 "+ResetForecast.Local(f.updated,"MM/dd HH:mm")+"  ·  滚动时间窗":"无有效预测，暂不显示概率";
        forecastNote.ToolTip=forecastTime.ToolTip=forecast24.ToolTip=forecast48.ToolTip=predictionBox.ToolTip=f.Detail(now);
        pauseButton.ToolTip=f.disabled?"恢复预测与公告的自动同步":"暂停预测与公告的自动同步";
        pauseButton.Content=f.disabled?"启用":"暂停";
    }
}

class NewsWindow : PulseWindow {
    readonly StackPanel list=new StackPanel{Margin=new Thickness(17,0,17,16)};
    readonly TextBlock status;
    string lastKey;
    public NewsWindow(Action source):base("Token Pulse  ·  全员重置公告与线索",680,665){
        var dock=new DockPanel();Content=dock;
        var header=new StackPanel();
        var banner=Box(header,"#1C203D",18,0);
        DockPanel.SetDock(banner,Dock.Top);Add(dock,banner);
        var row=GridOf(-1,0);Add(header,row);
        Add(row,Label("全员重置动态",18,"White",true));
        Add(row,Btn("codex-reset.com ↗",source,"#363D68","#D6DBFF"),1);
        status=Add(header,Label("",11.5,"#C7CDE7",false,true));
        status.Margin=new Thickness(0,5,0,0);
        var content=new StackPanel();
        Add(content,Label("“已公告”按社区来源标记。线索尚未确认，个人额度请查看本机快照。中文摘要可能有翻译误差，具体时间以原文为准。",12,Sub,false,true)).Margin=new Thickness(19,14,19,12);
        Add(content,list);Add(dock,Scroll(content));
    }
    void Open(string link){
        string safe=GlobalNotice.SafeLink(link);
        if(safe==null)return;
        try{Process.Start(new ProcessStartInfo(safe){UseShellExecute=true});}
        catch(Exception){MessageBox.Show(this,"请在浏览器打开 "+safe,Title);}
    }
    public void ShowData(ResetForecast f){
        var data=f.timeline;
        bool cached=!data.Fresh(PriceBook.Now()) || data.error!=null;
        status.Text=f.disabled?"同步已暂停，可在「模型与比价」启用。":
            data.updated==0?(data.error??"等待同步…"):
            (cached?"历史缓存":"最近核对")+"  "+ResetForecast.Local(data.updated,"MM/dd HH:mm:ss")+
            "  ·  本机时间  ·  最近 "+data.items.Length+" 条"+(data.error==null?"":"  ·  "+data.error);
        string key=f.disabled?"paused":PriceBook.Serializer().Serialize(data.items);
        if(key==lastKey && list.Children.Count>0)return;
        lastKey=key;
        list.Children.Clear();
        if(f.disabled || data.items.Length==0){
            Add(list,Label(f.disabled?"已暂停预测与公告同步":"暂无全员重置动态",14,Sub,true));return;
        }
        foreach(var item in data.items){
            var stack=new StackPanel();var head=GridOf(0,-1,0);
            Add(stack,head);
            var badge=Box(Label(item.Label(),12,item.announced?Teal:Purple,true),item.announced?"#DCF7EF":"#ECE9FE",6,7);
            Add(head,badge);
            Add(head,Label(ResetForecast.Local(item.at,"yyyy/MM/dd  HH:mm"),12,Sub,true),1).Margin=new Thickness(10,0,0,0);
            var url=GlobalNotice.SafeLink(item.url);
            if(url!=null)Add(head,Btn("原文 ↗",()=>Open(url),"Transparent",Purple),2).ToolTip=url;
            else Add(head,Label("无原文链接",11,Sub),2);
            Add(stack,Label(item.summary,14,Ink,true,true)).Margin=new Thickness(0,9,0,0);
            if(!String.IsNullOrEmpty(item.original))
                Add(stack,Label(item.original,12.5,Sub,false,true)).Margin=new Thickness(0,7,0,0);
            Add(list,Box(stack,"White",15,12)).Margin=new Thickness(0,0,0,10);
        }
    }
}
