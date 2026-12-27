using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

partial class CompareWindow {
    ModelWindow library;
    Button browse;
    void OpenModels(){
        if(library==null){
            library=new ModelWindow(this,reader,current,busy,()=>refresh(true));
            library.Closed+=delegate{library=null;};
            library.Show();
        }
        if(library.WindowState==WindowState.Minimized)library.WindowState=WindowState.Normal;
        library.Activate();
    }
    void UpdateModels(){
        long now=PriceBook.Now();
        var dir=Book.models;
        int count=dir.Names(now).Count(id=>dir.Recent(id,now));
        bool error=dir.warning!=null || dir.sources.Any(s=>s.error!=null);
        browse.Content=count>0?"模型库  +"+count:error?"模型库  ·  !":"模型库  ›";
        browse.ToolTip=error?"模型源更新异常，点此查看状态":"查看 Codex 公开清单、OpenAI SDK 和各站价表，近 7 天新收录 "+count+" 个模型";
        if(library!=null)library.Update();
    }
}

class ModelWindow : PulseWindow {
    const int PageSize=12;
    readonly Reader reader;
    readonly Func<PriceBook> current;
    readonly Func<bool> busy;
    readonly TextBox query;
    readonly ComboBox group,site;
    readonly TextBlock subtitle,info,pageLabel,unit;
    readonly StackPanel rows=new StackPanel();
    readonly Button previous,next,refresh;
    int page;
    bool binding;
    readonly DispatcherTimer searchDelay=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(130)};
    public ModelWindow(Window parent,Reader data,Func<PriceBook> book,Func<bool> updating,Action sync)
        :base("Token Pulse  ·  模型库",950,794){
        Owner=parent;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        reader=data;current=book;busy=updating;
        var dock=new DockPanel();SetPage(dock);
        var top=GridOf(-1,0);
        var band=Box(top,"#1C203D",16,0);
        DockPanel.SetDock(band,Dock.Top);Add(dock,band);
        var title=Add(top,new StackPanel{Margin=new Thickness(5,0,0,0)});
        Add(title,Label("模型库",19,"White",true));
        subtitle=Add(title,Label("",11.5,"#C7CDE7"));subtitle.Margin=new Thickness(0,3,0,0);
        refresh=Add(top,Btn("立即更新",sync,"#7861E7","White"),1);
        refresh.ToolTip="同时刷新官方模型目录和已配置的公开价格";
        var main=new StackPanel{Margin=new Thickness(20,14,20,15)};Add(dock,Scroll(main));
        var filter=GridOf(178,-1,0,202);Add(main,filter);
        group=Select(new[]{"Codex 公开清单","近 7 天新收录","OpenAI SDK","本机已用","所选站点价表"},0);
        long now=PriceBook.Now();
        if(book().models.Names(now).Any(id=>book().models.Recent(id,now)))group.SelectedIndex=1;
        Add(filter,group);
        var search=GridOf(0,-1);Add(filter,search,1).Margin=new Thickness(13,0,13,0);
        Add(search,Label("搜索",12,Sub,true));
        query=Add(search,new TextBox{Height=32,Padding=new Thickness(7,4,7,4),MaxLength=256,
            VerticalContentAlignment=VerticalAlignment.Center,BorderBrush=Paint("#CAD2E5"),BorderThickness=new Thickness(1)},1);
        query.Margin=new Thickness(8,0,0,0);query.ToolTip="输入模型 ID 的一部分";
        Add(filter,Label("报价方案",12,Sub,true),2).Margin=new Thickness(0,0,8,0);
        site=Add(filter,Select(new string[0],-1),3);
        info=Add(main,Label("",11.5,Sub,false,true));info.Margin=new Thickness(0,11,0,10);
        var nav=GridOf(-1,0,0,0);Add(main,nav);
        unit=Add(nav,Label("",12,Sub,true));
        previous=Add(nav,Btn("上一页",()=>{page--;ShowRows();}),1);
        pageLabel=Add(nav,Label("",12,Ink,true),2);pageLabel.Margin=new Thickness(12,0,12,0);
        next=Add(nav,Btn("下一页",()=>{page++;ShowRows();}),3);
        Add(main,Box(rows,"White",9,11)).Margin=new Thickness(0,10,0,10);
        Add(main,Label("新收录按本机首次发现时间计算。SDK 可能包含旧型号，实际可用性由账号和服务商决定。价格来自所选方案，未定价的模型仍会记录用量。",11.5,Sub,false,true));
        group.SelectionChanged+=delegate{if(!binding){page=0;ShowRows();}};
        site.SelectionChanged+=delegate{if(!binding){page=0;ShowRows();}};
        query.TextChanged+=delegate{searchDelay.Stop();searchDelay.Start();};
        searchDelay.Tick+=delegate{searchDelay.Stop();page=0;ShowRows();};
        Closed+=delegate{searchDelay.Stop();};
        Update();
    }
    protected override void SizeSettled(){base.SizeSettled();Update();}
    public void Update(){
        if(sizing)return;
        var book=current();
        string selected=site.SelectedItem as string;
        binding=true;
        site.Items.Clear();
        foreach(var s in book.settings.sites)site.Items.Add(s.name);
        site.SelectedIndex=site.Items.Count==0?-1:Math.Max(0,site.Items.IndexOf(selected));
        binding=false;
        var dir=book.models;
        long now=PriceBook.Now();
        string cadence=book.settings.hours==0?"仅手动更新":"每 "+book.settings.hours+" 小时自动检查";
        int count=dir.Names(now).Count(id=>dir.Recent(id,now));
        subtitle.Text=cadence+"   ·   公开目录 "+dir.Names(now).Count()+" 个 ID   ·   近 7 天新收录 "+count+" 个";
        subtitle.ToolTip=subtitle.Text;
        string[] state=dir.sources.Select((s,i)=>ModelDirectory.Labels[i]+"  "+s.ids.Length+" 个  "+
            (s.error!=null?s.error+(s.updated>0?" · 缓存 ":" "):dir.tried==0?"快照 ":"")+ResetForecast.Local(s.updated,"MM/dd HH:mm")).ToArray();
        info.Text=(dir.warning!=null?dir.warning+"  ·  ":"")+String.Join("     /     ",state);
        info.ToolTip=String.Join("\n",ModelDirectory.Urls);
        info.Foreground=Paint(dir.warning==null && dir.sources.All(s=>s.error==null)?Sub:Amber);
        refresh.IsEnabled=!busy();refresh.Content=busy()?"更新中…":"立即更新";
        ShowRows();
    }
    static void Cell(Grid line,int col,string v,string ink,bool strong=false,bool right=false,string hint=null){
        var t=Add(line,Label(v,12,ink,strong),col);t.Margin=new Thickness(7,0,7,0);
        t.TextAlignment=right?TextAlignment.Right:TextAlignment.Left;
        t.ToolTip=hint??v;
    }
    static Grid Row(StackPanel parent,string bg,double h){
        var line=GridOf(-2.15,-1.18,-1,-1,-1,-1);line.Height=h;line.Background=Paint(bg);return Add(parent,line);
    }
    void ShowRows(){
        if(binding || sizing)return;
        var book=current();long now=PriceBook.Now();
        var dir=book.models;var chosen=book.settings.sites.ElementAtOrDefault(site.SelectedIndex);
        var price=chosen==null?null:book.Get(chosen);
        IEnumerable<string> ids;
        switch(group.SelectedIndex){
            case 1:ids=dir.Names(now).Where(id=>dir.Recent(id,now));break;
            case 2:ids=dir.sources.Skip(1).SelectMany(s=>s.ids);break;
            case 3:ids=reader.rows.AsEnumerable().Reverse().Select(r=>r.model);break;
            case 4:
                ids=price!=null && price.data!=null?price.data.prices.Select(p=>p.model):Enumerable.Empty<string>();
                if(chosen!=null)ids=chosen.manual.Select(m=>m.model).Concat(ids);
                break;
            default:ids=dir.sources[0].ids;break;
        }
        string search=query.Text.Trim();
        var matches=ids.Where(id=>!String.IsNullOrWhiteSpace(id) && id.IndexOf(search,StringComparison.OrdinalIgnoreCase)>=0)
            .Distinct(StringComparer.OrdinalIgnoreCase).OrderByDescending(id=>dir.Recent(id,now)?dir.discovered[id]:0).ToList();
        int pages=Math.Max(1,(matches.Count+PageSize-1)/PageSize);
        page=Math.Max(0,Math.Min(page,pages-1));
        pageLabel.Text=(page+1)+" / "+pages;pageLabel.ToolTip=pageLabel.Text;
        previous.IsEnabled=page>0;next.IsEnabled=page+1<pages;
        unit.Text=N(matches.Count)+" 个模型   ·   "+(chosen==null?"暂无报价方案":chosen.currency+" / 百万 Token   ·   基础单价含倍率");
        unit.ToolTip=unit.Text;
        rows.Children.Clear();
        var header=Row(rows,"#F5F7FD",31);
        var labels=new[]{"模型 ID","报价来源","输入","缓存读","缓存写","输出"};
        for(int c=0;c<labels.Length;c++)Cell(header,c,labels[c],Sub,true,c>=2);
        int index=0;
        foreach(string id in matches.Skip(page*PageSize).Take(PageSize)){
            var line=Row(rows,index++%2==0?"White":"#F9FAFE",36);
            bool recent=dir.Recent(id,now);
            Cell(line,0,id,recent?Teal:Ink,true);
            decimal factor=1;string origin=null,reason=null;
            var p=price==null?null:price.Match(id,out origin,out reason,out factor);
            string state=p==null?(chosen==null || reason=="未找到该模型单价" || reason=="未填单价"?"待定价":"暂无报价"):origin;
            if(recent)state="新 · "+state;
            string tip=(recent?"首次收录  "+FeedState.Date(dir.discovered[id])+"\n":"")+(p==null?reason??"等待价表":origin+"  ·  "+Quote(p,factor)+(p.tiers!=null?"  ·  长上下文另计":""));
            Cell(line,1,state,recent?Teal:p==null?Amber:Purple,true,false,tip);
            var rates=p==null?new decimal?[4]:new[]{p.input,p.read,p.write,p.output};
            for(int c=0;c<4;c++)Cell(line,c+2,c==0 && p!=null && p.call.HasValue?Num(p.call*factor)+"/次":Num(rates[c]*factor),
                c==1?Teal:Ink,false,true,tip);
        }
        if(matches.Count==0)Add(rows,Label(group.SelectedIndex==1?"近 7 天没有匹配的新模型":"没有匹配的模型，试试其他分类或关键词。",13,Sub)).Margin=new Thickness(12);
    }
}
