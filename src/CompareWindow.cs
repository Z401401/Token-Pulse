using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Markup;
using System.Windows.Interop;
using System.Windows.Threading;
using WPanel=System.Windows.Controls.Panel;

class PulseWindow : Window {
    protected const string Ink="#1D2442",Sub="#5D6985",Purple="#5944CF",Teal="#087664",Amber="#975312",Line="#E2E6F1";
    protected static readonly CultureInfo Inv=CultureInfo.InvariantCulture;
    static readonly Dictionary<string,Brush> brushes=new Dictionary<string,Brush>();
    static readonly ControlTemplate buttonTemplate=(ControlTemplate)XamlReader.Parse(
        @"<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
            xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='{x:Type Button}'>
            <Border x:Name='baseBox' BorderThickness='0' CornerRadius='7' Background='{TemplateBinding Background}'
              Padding='{TemplateBinding Padding}'><ContentPresenter VerticalAlignment='Center' HorizontalAlignment='Center'/></Border>
            <ControlTemplate.Triggers>
                <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='baseBox' Property='Opacity' Value='0.82'/></Trigger>
                <Trigger Property='IsPressed' Value='True'><Setter TargetName='baseBox' Property='Opacity' Value='0.62'/></Trigger>
                <Trigger Property='IsEnabled' Value='False'><Setter TargetName='baseBox' Property='Opacity' Value='0.55'/></Trigger>
            </ControlTemplate.Triggers>
        </ControlTemplate>");
    protected PulseWindow(string title,double w,double h){
        Title=title;FontFamily=new FontFamily("Segoe UI, Microsoft YaHei UI");FontSize=13;
        Background=Paint("#F4F6FB");Foreground=Paint(Ink);
        WindowStartupLocation=WindowStartupLocation.CenterScreen;
        Width=Math.Min(w,SystemParameters.WorkArea.Width);Height=Math.Min(h,SystemParameters.WorkArea.Height);
        ResizeMode=ResizeMode.CanResize;
        MinWidth=Math.Min(390,Width);MinHeight=Math.Min(260,Height);
        UseLayoutRounding=true;TextOptions.SetTextFormattingMode(this,TextFormattingMode.Display);
        SourceInitialized+=delegate{
            var source=HwndSource.FromHwnd(new WindowInteropHelper(this).Handle);
            if(source==null)return;
            if(source.CompositionTarget!=null)source.CompositionTarget.BackgroundColor=Color.FromRgb(244,246,251);
            source.AddHook(WatchWindow);
        };
    }
    protected bool sizing;
    protected virtual void SizeSettled(){ArrangePage();}
    IntPtr WatchWindow(IntPtr hwnd,int message,IntPtr wp,IntPtr lp,ref bool handled){
        if(message==0x0231)sizing=true; // WM_ENTERSIZEMOVE
        if(message==0x0232){
            sizing=false;
            Dispatcher.BeginInvoke(DispatcherPriority.Background,new Action(SizeSettled));
        }
        return IntPtr.Zero;
    }
    protected void SetPage(DockPanel page){
        // Scroll horizontally below the form's natural width.
        var viewport=new ScrollViewer{Content=page,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility=ScrollBarVisibility.Disabled};
        page.Width=Math.Max(760,Width-16);
        viewport.SizeChanged+=delegate{
            double w=Math.Max(760,viewport.ActualWidth);
            if(page.Width!=w)page.Width=w;
        };
        Content=viewport;
    }
    protected void ArrangePage(){
        var viewport=Content as ScrollViewer;
        if(viewport==null || sizing)return;
        var page=viewport.Content as DockPanel;
        if(page!=null)page.Width=Math.Max(760,viewport.ActualWidth);
    }
    protected static Brush Paint(string hex){
        if(!brushes.ContainsKey(hex)){var b=(Brush)new BrushConverter().ConvertFromString(hex);b.Freeze();brushes[hex]=b;}
        return brushes[hex];
    }
    protected static T Add<T>(WPanel panel,T element,int column=0) where T:UIElement {
        Grid.SetColumn(element,column);panel.Children.Add(element);return element;
    }
    protected static Grid GridOf(params double[] widths){
        var grid=new Grid();
        foreach(double v in widths)grid.ColumnDefinitions.Add(new ColumnDefinition{
            Width=v==0?GridLength.Auto:v<0?new GridLength(-v,GridUnitType.Star):new GridLength(v)});
        return grid;
    }
    protected static Border Box(UIElement child,string color="White",double pad=0,double corner=12){
        return new Border{Background=Paint(color),Padding=new Thickness(pad),CornerRadius=new CornerRadius(corner),Child=child};
    }
    protected static TextBlock Label(string value,double size=13,string color=Ink,bool bold=false,bool wrap=false){
        var t=new TextBlock{Text=value,FontSize=size,Foreground=Paint(color),FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,
            TextTrimming=TextTrimming.CharacterEllipsis,VerticalAlignment=VerticalAlignment.Center,
            TextWrapping=wrap?TextWrapping.Wrap:TextWrapping.NoWrap};
        if(!wrap)t.ToolTip=value;
        return t;
    }
    protected static Button Btn(string title,Action click,string bg="#ECE9FE",string fg=Purple){
        var b=new Button{Content=title,Background=Paint(bg),Foreground=Paint(fg),Template=buttonTemplate,MinHeight=32,
            Padding=new Thickness(13,6,13,6),FontWeight=FontWeights.SemiBold,Cursor=Cursors.Hand,VerticalAlignment=VerticalAlignment.Center};
        b.Click+=delegate{click();};return b;
    }
    protected static string Num(decimal? n){return n.HasValue?n.Value.ToString("0.############",Inv):"—";}
    protected static string N(long? n){return n.HasValue?n.Value.ToString("N0",Inv):"—";}
    protected static string Money(decimal? n,string unit){
        return !n.HasValue?"—":(unit=="CNY"?"¥":"$")+(n.Value>0 && n.Value<0.000001m?"<0.000001":n.Value.ToString("#,0.00####",Inv));
    }
    protected static string Quote(Offer p,decimal scale){
        if(p==null)return "暂无单价";
        if(p.call.HasValue)return Num(p.call*scale)+" / 次";
        return "输入 "+Num(p.input*scale)+"    缓存读 "+Num(p.read*scale)+"    缓存写 "+Num(p.write*scale)+"    输出 "+Num(p.output*scale)
            +(p.tiers!=null?"    含长上下文阶梯":"");
    }
    protected static ComboBox Select(IEnumerable<string> values,int selected=0){
        var combo=new ComboBox{Height=32,VerticalContentAlignment=VerticalAlignment.Center,Padding=new Thickness(7,3,7,3)};
        foreach(string s in values)combo.Items.Add(s);
        combo.SelectedIndex=selected;return combo;
    }
    protected static ScrollViewer Scroll(UIElement child){
        return new ScrollViewer{Content=child,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
    }
    protected static void LineAfter(WPanel body){
        Add(body,new Border{Background=Paint(Line),Height=1});
    }
}

partial class CompareWindow : PulseWindow {
    readonly Reader reader;
    readonly Func<PriceBook> current;
    readonly Func<bool> busy;
    readonly Action<bool> refresh;
    readonly StackPanel body=new StackPanel{Margin=new Thickness(22,0,22,22)};
    readonly StackPanel ranges=new StackPanel{Orientation=Orientation.Horizontal};
    readonly Button sync;
    readonly ComboBox hours;
    readonly TextBlock report;
    readonly string[] titles={"今日","本周","全部","最近一次","近 7 天"};
    readonly int[] intervals={1,3,6,12,24,0};
    int scope;
    string modelFilter;
    PriceBook Book {get{return current();}}
    public CompareWindow(Reader r,int range,Func<PriceBook> book,Func<bool> updating,Action<bool> reload,Action toggle,Action source,Action openNews)
        :base("Token Pulse  ·  模型用量与中转站比价",1180,800){
        reader=r;scope=range;current=book;busy=updating;refresh=reload;
        var dock=new DockPanel();SetPage(dock);
        var top=GridOf(-1,0,132,0,0);
        var band=Box(top,"#1C203D",18,0);DockPanel.SetDock(band,Dock.Top);Add(dock,band);
        var head=new StackPanel{Margin=new Thickness(6,0,0,0)};Add(top,head);
        Add(head,Label("Token Pulse   /   模型与比价",19,"#FFFFFF",true));
        Add(head,Label("本机日志内各账号合计   ·   不含未同步的云端用量",11,"#C7CDE7")).Margin=new Thickness(0,3,0,0);
        Add(top,Label("自动更新",12,"#CCD3F1"),1).ToolTip="官方模型目录和各站公开价格的自动更新间隔";
        int index=Array.IndexOf(intervals,Book.settings.hours);
        var choices=intervals.Select(x=>x==0?"仅手动":"每 "+x+" 小时").ToList();
        if(index<0){choices.Add("每 "+Book.settings.hours+" 小时");index=choices.Count-1;}
        hours=Select(choices,index);hours.Margin=new Thickness(10,0,12,0);Add(top,hours,2);
        hours.SelectionChanged+=delegate{
            if(hours.SelectedIndex<0 || hours.SelectedIndex>=intervals.Length)return;
            int value=intervals[hours.SelectedIndex];
            if(value==Book.settings.hours)return;
            try{
                var next=Book.Copy();next.hours=value;Book.Save(next);
                RenderData();refresh(false);
            }catch(Exception ex){
                MessageBox.Show(this,"无法保存更新间隔。"+ex.Message,Title);
                hours.SelectedIndex=Array.IndexOf(intervals,Book.settings.hours);
            }
        };
        sync=Btn("立即刷新",()=>refresh(true),"#7861E7","White");Add(top,sync,3);
        Add(top,Btn("＋ 添加站点",()=>Edit(-1),"#373E62","White"),4).Margin=new Thickness(10,0,5,0);
        var page=new StackPanel();BuildForecast(page,toggle,source,openNews);
        var line=GridOf(0,-1,0);line.Margin=new Thickness(22,15,22,15);
        Add(page,line);Add(line,ranges);
        report=Add(line,Label("",12,Sub),1);report.TextAlignment=TextAlignment.Right;
        browse=Add(line,Btn("模型库  ›",OpenModels,"#E6E3FD",Purple),2);
        browse.Margin=new Thickness(12,0,0,0);
        Add(page,body);Add(dock,Scroll(page));
        RenderData();
    }
    void Edit(int site){
        var editor=new SiteWindow(this,Book,site,reader.rows.Select(x=>x.model));
        if(editor.ShowDialog()==true){
            RenderData();refresh(false);
        }
    }
    static TextBlock Cell(Grid row,int i,string value,string color=Ink,bool right=false,bool bold=false,string tip=null,double size=13){
        var t=Label(value,size,color,bold);
        if(right)t.TextAlignment=TextAlignment.Right;
        t.Margin=new Thickness(8,0,8,0);t.ToolTip=tip??value;ToolTipService.SetShowDuration(t,30000);
        return Add(row,t,i);
    }
    static Grid TableRow(StackPanel table,double height,double[] widths,string bg="White"){
        var row=GridOf(widths);row.Height=height;row.Background=Paint(bg);Add(table,row);return row;
    }
    static void Caption(WPanel panel,string title,string note){
        var row=GridOf(0,-1);row.Margin=new Thickness(0,19,0,10);
        Add(row,Label(title,16,Ink,true));var sub=Add(row,Label(note,12,Sub),1);
        sub.Margin=new Thickness(14,0,0,0);Add(panel,row);
    }
    static void Metric(Grid grid,int col,string title,string value,string detail,string color){
        var labels=new StackPanel();
        Add(labels,Label(title,12,Sub,true));Add(labels,Label(value,value.Length>15?17:21,color,true)).Margin=new Thickness(0,4,0,3);
        Add(labels,Label(detail,11,Sub));
        Add(grid,Box(labels,"White",14),col).Margin=new Thickness(col==0?0:5,0,col==3?0:5,0);
    }
    bool renderPending;
    protected override void SizeSettled(){
        base.SizeSettled();
        if(renderPending && !sizing && IsLoaded)RenderData();
    }
    public void RenderData(){
        if(sizing){renderPending=true;return;}
        renderPending=false;
        bool updating=busy();
        sync.IsEnabled=!updating;UpdateModels();
        sync.ToolTip="立即更新官方模型目录和公开价表";
        sync.Content=updating?"更新中…":"立即刷新";
        ranges.Children.Clear();
        foreach(int n in new[]{0,1,4,2,3}){
            int k=n;
            var b=Btn(titles[k],()=>{scope=k;modelFilter=null;RenderData();},scope==k?Purple:"#E7EBF5",scope==k?"White":Sub);
            b.Margin=new Thickness(0,0,5,0);Add(ranges,b);
        }
        var rows=reader.Range(scope);
        var models=ModelUsage.Group(rows);
        var counts=new Counts();foreach(var m in models)counts.Add(m);
        int unidentified=models.Where(m=>m.model==null).Sum(m=>m.requests);
        int known=models.Count(x=>x.model!=null);
        report.Text=known+" 个主模型   ·   "+N(rows.Count)+" 次主请求   ·   本机时间 "+DateTime.Now.ToString("HH:mm");
        report.ToolTip=report.Text;
        body.Children.Clear();
        var totals=GridOf(-1,-1,-1,-1);Add(body,totals);
        Metric(totals,0,titles[scope]+"主用量",N(counts.total_tokens),"Token  ·  不含自动安全审核",Purple);
        Metric(totals,1,"输入",N(counts.input_tokens),"未命中  "+N(counts.uncached_input_tokens),"#226DAE");
        Metric(totals,2,"缓存读",N(counts.cached_input_tokens),"输入命中率  "+(counts.hit_percent.HasValue?counts.hit_percent.Value.ToString("0.##")+"%":"—"),Teal);
        Metric(totals,3,"输出",N(counts.output_tokens),counts.ShowWrites()?"缓存写  "+counts.WriteLabel():
            "输出占比  "+(counts.output_share_percent.HasValue?counts.output_share_percent.Value.ToString("0.##")+"%":"—"),"#B34170");
        var warnings=new List<string>();
        if(Book.warning!=null)warnings.Add(Book.warning);
        if(reader.skipped>0)warnings.Add("跳过 "+reader.skipped+" 条记录或文件，用量可能不完整。");
        if(unidentified>0)warnings.Add(N(unidentified)+" 次请求没有模型名，保留用量并单独列出。");
        if(rows.Count==0)warnings.Add("此范围暂无主用量。可切换到「全部」查看本机现有的 Codex 会话。");
        if(warnings.Count>0)Add(body,Box(Label(String.Join("  ",warnings),12,Amber,false,true),"#FFF2DA",10,7)).Margin=new Thickness(0,12,0,0);
        var estimates=Book.Compare(models);
        if(modelFilter!=null && !models.Any(x=>(x.model??"")==modelFilter))modelFilter=null;
        var selected=modelFilter==null?models:models.Where(x=>(x.model??"")==modelFilter).ToList();
        var costs=modelFilter==null?estimates:Book.Compare(selected);
        Caption(body,"费用估算",modelFilter==null?"点「设置」查看单价或换算人民币  ·  点「添加站点」按不同倍率比价":"仅看  "+(modelFilter==""?"未识别模型":modelFilter)+"  ·  再点下方高亮的模型即可恢复全部");
        DrawSites(costs);
        Add(body,Label("基础估价按日志计算。写入为 0 或缺失时，区间分别考虑未命中输入按普通价和写入价计费的情况。保守估价取逐次较高价。",12,Sub,false,true)).Margin=new Thickness(0,8,0,0);
        Caption(body,"分模型明细","点模型名可单独比价  ·  缓存已包含在输入中  ·  悬停金额查看单价");
        DrawModels(models,estimates);
        DrawReview(reader.Review(scope));
        Add(body,Label("费用为当前价表下的估算，不含工具、图片、税费及套餐抵扣。* 表示缓存信息不全，悬停可查看算法。— 表示未提供或无法计价。",12,Sub,false,true)).Margin=new Thickness(0,14,0,4);
        Add(body,Label("运行期间按设定间隔下载公开价表，失败时沿用注明日期的旧价。仅在本机分析日志，不发送模型名、对话、Token 用量或密钥。",12,Sub,false,true));
    }
    void DrawReview(ReviewUsage review){
        bool confirmed=review.requests>0 && review.confirmed_account_requests==review.requests;
        Caption(body,scope==3?"最近一次自动安全审核":"自动安全审核",confirmed?"ChatGPT 账号免费  ·  不计入主用量、命中率和估价":"单独统计  ·  不计入主用量、命中率和估价");
        var table=new StackPanel();Add(body,Box(table,"White",8));
        if(review.requests==0){
            Add(table,Label("此范围暂无自动安全审核记录",13,Sub)).Margin=new Thickness(8,5,8,5);
            return;
        }
        var widths=new double[]{-1.65,-.80,-1.2,-1.2,-1,-1.25};
        string[] columns={"模型","审核次数","输入","缓存读","输出","审核 Token"};
        var header=TableRow(table,30,widths,"#F1F5FC");
        for(int k=0;k<columns.Length;k++)Cell(header,k,columns[k],Sub,k!=0,false,null,12);
        var row=TableRow(table,38,widths);
        Cell(row,0,"codex-auto-review",Sub,false,true,"审核用量独立保留。普通代码审查和其他子任务仍按原规则统计。");
        Cell(row,1,N(review.requests),Sub,true);
        Cell(row,2,N(review.input_tokens),Ink,true);
        Cell(row,3,N(review.cached_input_tokens),Teal,true);
        Cell(row,4,N(review.output_tokens),Ink,true);
        Cell(row,5,N(review.total_tokens),Purple,true,true);
    }
    static TextBlock MeterName(Grid row,string name,string color,string tip,double share,string first,string last){
        var label=Label(name,13,color,true);label.ToolTip=tip;
        var stack=Add(row,new StackPanel{Margin=new Thickness(8,0,8,0),VerticalAlignment=VerticalAlignment.Center});
        Add(stack,label);
        if(share>0){
            double fill=Math.Min(1,share);
            var line=GridOf(-fill,-(1-fill));line.Height=4;line.Margin=new Thickness(0,5,0,0);
            var ink=new LinearGradientBrush(((SolidColorBrush)Paint(first)).Color,((SolidColorBrush)Paint(last)).Color,0);
            ink.Freeze();
            var track=new Border{Background=Paint("#EBEEF8"),CornerRadius=new CornerRadius(2),ToolTip=tip};
            Grid.SetColumnSpan(track,2);Add(line,track);
            Add(line,new Border{Background=ink,CornerRadius=new CornerRadius(2),ToolTip=tip});
            Add(stack,line);
        }
        return label;
    }
    void DrawSites(List<Estimate> estimates){
        var table=new StackPanel();
        var wrap=Box(table,"White",8);Add(body,wrap);
        double[] widths={-1.32,-1.06,-1.06,-2.02,78,65};
        var head=TableRow(table,32,widths,"#F6F7FD");
        string[] names={"站点","基础估价","保守估价","预估价格区间","覆盖模型",""};
        for(int i=0;i<names.Length;i++)Cell(head,i,names[i],Sub,i>0,false,null,12);
        if(estimates.Count==0)Add(table,Label("点击右上角「添加站点」配置价格来源。",13,Sub)).Margin=new Thickness(8,10,8,10);
        for(int i=0;i<estimates.Count;i++){
            int k=i;var e=estimates[i];var s=Book.settings.sites[i];var p=Book.Get(s);var f=p.state;
            var row=TableRow(table,51,widths);
            var note=String.Join("\n",e.models.Select(m=>(m.model??"未识别")+"  "+(m.reason??Money(m.cost,e.currency))+"  "+m.note));
            decimal largest=estimates.Where(v=>v.currency==e.currency && v.complete).Select(v=>v.total.Value).DefaultIfEmpty(0m).Max();
            double relative=e.complete && e.above_lowest.HasValue && largest>0?(double)(e.total.Value/largest):0;
            MeterName(row,s.name,Ink,s.name+"\n"+s.url+"\n"+note,relative,"#6055DA","#B1A0FA");
            bool approx=e.models.Any(x=>x.note!=null);
            var amount=Money(e.subtotal,e.currency)+(approx?" *":"");
            if(!e.complete && e.subtotal!=null)amount="小计 "+amount;
            var figures=Add(row,new StackPanel{VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(5,0,8,0)},1);
            var figure=Add(figures,Label(amount,14,e.complete?Teal:Amber,true));
            figure.TextAlignment=TextAlignment.Right;figure.ToolTip=amount+"\n"+note;
            if(e.above_lowest.HasValue){
                string delta=e.above_lowest==0?"同币种基础价最低":"较最低多 "+Money(e.above_lowest,e.currency);
                var diff=Add(figures,Label(delta,10.5,e.above_lowest==0?Teal:Sub));
                diff.TextAlignment=TextAlignment.Right;diff.ToolTip=delta+"，仅比较覆盖全部所选模型的同币种估算。";
            }
            var info=e.range_issue??("待确认的输入量  "+N(e.uncertain_input_tokens)+" Token\n全部按写入价  "+Money(e.all_write_total,e.currency)+
                "\n区间按每次请求的实际阶梯和倍率分别计算。按次收费部分保持不变。");
            string interval=e.range_issue??(Money(e.range_low,e.currency)+"  ～  "+Money(e.range_high,e.currency));
            Cell(row,2,Money(e.conservative_total,e.currency),Amber,true,true,info,14);
            Cell(row,3,interval,e.range_issue==null?Purple:Sub,true,true,interval+"\n"+info,13);
            Cell(row,4,e.priced_models+" / "+e.models.Count,e.complete?Sub:Amber,true,false,note);
            Add(row,Btn("设置",()=>Edit(k)),5).Margin=new Thickness(2,0,2,0);
            var meta=TableRow(table,28,new double[]{-1.3,160,-2.2},"#FAFBFF");
            var kind=p.data==null?(s.url==""?"手填":"等待价表"):p.data.kind=="LiteLLM"?"LiteLLM 参考":p.data.kind;
            if(s.manual.Count>0 && s.url!="")kind+=" + 手填";
            string src=kind+(p.group==""?"":" · "+p.group);
            Cell(meta,0,src,Purple,false,false,src+"\n站点倍率 × "+Num(s.multiplier)+"    分组 × "+Num(p.ratio)+"\n"+s.url,12);
            string date=f.updated==0?"—":DateTimeOffset.FromUnixTimeSeconds(f.updated).LocalDateTime.ToString("MM-dd HH:mm");
            Cell(meta,1,"价表  "+date,f.bundled||f.error!=null?Amber:Sub,false,false,(f.bundled?"随包快照  ":"价表时间  ")+(FeedState.Date(f.updated)??"暂无"),12);
            string msg;
            if(s.url=="")msg="已手填 "+s.manual.Count+" 个模型";
            else if(f.error!=null)msg=(f.data!=null?(f.bundled?"随包价 · ":"旧价 · "):"")+f.error;
            else if(f.bundled)msg="随包快照";
            else if(p.issue!=null)msg=p.issue;
            else msg="已获取 "+N(p.data.prices.Count)+" 个价格";
            if(busy() && s.url!="")msg="更新中…  "+msg;
            string next=Book.settings.hours==0 || s.url==""?"":f.tried==0?"\n等待首次更新":
                "\n下次自动检查  "+FeedState.Date(f.tried+Book.settings.hours*3600L);
            string detail=msg+"\n上次尝试  "+(FeedState.Date(f.tried)??"暂无")+next+(p.issue!=null?"\n"+p.issue:"")+"\n"+note;
            Cell(meta,2,msg,(f.error!=null || f.bundled || p.issue!=null) && s.url!=""?Amber:Sub,false,false,detail,12);
            if(i+1<estimates.Count)LineAfter(table);
        }
    }
    void DrawModels(List<ModelUsage> models,List<Estimate> estimates){
        bool showWrites=models.Any(m=>m.ShowWrites());
        var table=new StackPanel{MinWidth=(showWrites?785:673)+estimates.Count*135};
        var scroll=new ScrollViewer{Content=table,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Disabled};
        Add(body,Box(scroll,"White",8));
        var columns=new List<string>{"模型","请求","输入","缓存读"};
        var weights=new List<double>{-1.65,-.65,-1.15,-1.10};
        if(showWrites){columns.Add("缓存写");weights.Add(-1.10);}
        int outputColumn=columns.Count;
        columns.Add("输出");columns.Add("合计");weights.Add(-1.10);weights.Add(-1.20);
        columns.AddRange(estimates.Select(e=>e.site));
        var widths=weights.Concat(estimates.Select(e=>-1.34)).ToArray();
        var head=TableRow(table,32,widths,"#F6F7FD");
        for(int i=0;i<columns.Count;i++)Cell(head,i,columns[i],Sub,i!=0,false,null,12);
        double allTokens=models.Sum(m=>(double)m.total_tokens);
        for(int j=0;j<models.Count;j++){
            var m=models[j];string id=m.model??"";
            var row=TableRow(table,43,widths,modelFilter==id?"#EEEAFE":"White");
            double share=allTokens>0?m.total_tokens/allTokens:0;
            var value=MeterName(row,m.model??"未识别模型",Purple,(m.model??"日志未记录模型")+"  ·  用量占比 "+share.ToString("P1")+
                "\n点击切换单模型比价",share,"#527CE7","#29BDA6");
            value.Cursor=Cursors.Hand;
            value.MouseLeftButtonUp+=delegate{modelFilter=modelFilter==id?null:id;RenderData();};
            Cell(row,1,N(m.requests),Sub,true);Cell(row,2,N(m.input_tokens),Ink,true);
            Cell(row,3,N(m.cached_input_tokens),Teal,true);
            if(showWrites)Cell(row,4,m.WriteLabel(),Sub,true,false,m.WriteHint());
            Cell(row,outputColumn,N(m.output_tokens),Ink,true);
            Cell(row,outputColumn+1,N(m.total_tokens),Ink,true,true);
            for(int k=0;k<estimates.Count;k++){
                var e=estimates[k];var c=e.models[j];var p=Book.Get(Book.settings.sites[k]);
                string origin,reason;decimal scale;
                var offer=p.Match(m.model,out origin,out reason,out scale);
                string tip=c.reason??(origin+"  ·  "+c.price_model+"  ·  "+e.currency+" / 百万 Token\n"+Quote(offer,scale)+
                    (c.tiered_requests>0?"\n长上下文阶梯  "+N(c.tiered_requests)+" 次":"")+(c.note==null?"":"\n"+c.note));
                if(c.cost.HasValue)tip+="\n基础估价  "+Money(c.cost,e.currency)+"\n"+(c.range_issue??("预估区间  "+Money(c.low_cost,e.currency)+" ～ "+Money(c.high_cost,e.currency)+"\n保守估价  "+Money(c.high_cost,e.currency)));
                Cell(row,outputColumn+2+k,Money(c.cost,e.currency)+(c.note==null?"":" *"),c.cost==null?Amber:Purple,true,false,tip);
            }
            if(j<models.Count-1)LineAfter(table);
        }
        if(models.Count==0)Add(table,Label("暂无记录",13,Sub)).Margin=new Thickness(8,12,8,12);
    }
}
