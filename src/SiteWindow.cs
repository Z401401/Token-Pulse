using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;

public class PriceEntry {
    public string Model {get;set;}
    public string Input {get;set;}
    public string Read {get;set;}
    public string Write {get;set;}
    public string Output {get;set;}
}

class SiteWindow : PulseWindow {
    readonly PriceBook book;
    readonly int index;
    readonly TextBox siteName, address, multiplier, exchange;
    readonly ComboBox group,unit,preview;
    readonly DataGrid table;
    readonly TextBlock note,sourceInfo;
    readonly ObservableCollection<PriceEntry> entries=new ObservableCollection<PriceEntry>();
    static TextBox Field(string value){
        return new TextBox{Text=value,Height=32,Padding=new Thickness(8,4,8,4),VerticalContentAlignment=VerticalAlignment.Center,
            BorderBrush=Paint("#C9D1E4"),BorderThickness=new Thickness(1),MaxLength=2048};
    }
    static void Form(Grid grid,int col,string title,Control field){
        var cell=new StackPanel{Margin=new Thickness(col==0?0:7,5,0,6)};
        Add(grid,cell,col);Add(cell,Label(title,12,Sub,true)).Margin=new Thickness(0,0,0,5);Add(cell,field);
    }
    static string Fill(decimal? n){return n.HasValue?Num(n):"";}
    public SiteWindow(Window parent,PriceBook b,int siteIndex,IEnumerable<string> names)
        :base(siteIndex<0?"添加中转站":"站点设置与单价",845,765){
        Owner=parent;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        book=b;index=siteIndex;
        var s=index<0?book.settings.NewComparison():b.settings.sites[index];
        var dock=new DockPanel();SetPage(dock);
        var actions=GridOf(0,-1,0,0);
        var footer=Box(actions,"White",14,0);DockPanel.SetDock(footer,Dock.Bottom);Add(dock,footer);
        if(index>=0)Add(actions,Btn("移除站点",Remove,"#FFECEE","#B03451"));
        Add(actions,Btn("取消",()=>{DialogResult=false;}),2).IsCancel=true;
        Add(actions,Btn("保存设置",Save,Purple,"White"),3).Margin=new Thickness(10,0,0,0);
        var main=new StackPanel{Margin=new Thickness(20,16,20,18)};
        Add(dock,Scroll(main));
        Add(main,Label(index<0?"添加中转站":s.name,18,Ink,true));
        Add(main,Label("默认按 LiteLLM 公开价估算。填入站点名称和额外倍率即可比较，例如八折填 0.8。所有倍率方案共用同一份价表。",12,Sub,false,true)).Margin=new Thickness(0,5,0,10);
        var form=new StackPanel();Add(main,Box(form,"White",14));
        var line=GridOf(-1,-1);Add(form,line);
        siteName=Field(s.name);siteName.MaxLength=60;
        int preset=s.url==PriceFeeds.Router?1:s.url==PriceFeeds.Reference?2:index>=0 && s.url==""?3:0;
        var source=Select(new[]{"中转站网址 / 公开 JSON","OpenRouter 公开价","LiteLLM 公开价","仅手动填写"},preset);
        Form(line,0,"站点名称",siteName);Form(line,1,"价格来源",source);
        var link=GridOf(-1);Add(form,link);
        address=Field(s.url);address.IsReadOnly=preset!=0;
        Form(link,0,"公开 HTTPS 网址   ·   无需账号或密钥，只使用公开价表",address);
        var adjustments=GridOf(-1.3,-.9,-1,-1.25);Add(form,adjustments);
        group=Select(new string[0],-1);group.IsEditable=true;group.Text=s.group??"";
        multiplier=Field(Num(s.multiplier));unit=Select(new[]{"美元  USD","人民币  CNY"},s.currency=="CNY"?1:0);
        exchange=Field(Fill(s.yuanPerUsd));exchange.IsEnabled=unit.SelectedIndex==1;
        Form(adjustments,0,"New API 分组（可留空）",group);Form(adjustments,1,"额外倍率",multiplier);
        Form(adjustments,2,"显示币种",unit);Form(adjustments,3,"每美元额度实付 ¥",exchange);
        sourceInfo=Add(form,Label("",12,Sub,false,true));sourceInfo.Margin=new Thickness(0,4,0,0);
        var check=GridOf(0,-1,0);check.Margin=new Thickness(0,15,0,8);
        Add(main,check);Add(check,Label("查单价",15,Ink,true)).Margin=new Thickness(0,0,12,0);
        var choices=names.Where(x=>x!=null).Concat(s.manual.Select(x=>x.model)).OrderBy(x=>x)
            .Concat(book.models.Names(PriceBook.Now())).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        preview=Select(choices,choices.Count==0?-1:0);preview.IsEditable=true;
        preview.DropDownOpened+=delegate{
            var known=new HashSet<string>(preview.Items.OfType<string>(),StringComparer.OrdinalIgnoreCase);
            foreach(var id in book.models.Names(PriceBook.Now()))if(known.Add(id))preview.Items.Add(id);
        };
        Add(check,preview,1);
        Add(check,Btn("查看单价",ShowQuote),2).Margin=new Thickness(8,0,0,0);
        note=Add(main,Label("",12,Teal,false,true));
        var manual=GridOf(-1,0,0,0);manual.Margin=new Thickness(0,13,0,7);
        Add(main,manual);Add(manual,Label("手填单价   /   每百万 Token",15,Ink,true));
        Add(manual,Btn("填入所选模型",()=>NewLine(preview.Text)),1);
        Add(manual,Btn("＋ 新增一行",()=>NewLine("")),2).Margin=new Thickness(7,0,7,0);
        Add(manual,Btn("删除选中行",()=>{var row=table.SelectedItem as PriceEntry;if(row!=null)entries.Remove(row);}),3);
        Add(main,Label("手填优先，按显示币种填写，仅乘额外倍率。输入和输出必填，缓存空白按普通输入计。删除该行即可恢复自动报价。",12,Sub,false,true));
        table=new DataGrid{AutoGenerateColumns=false,CanUserAddRows=false,CanUserDeleteRows=true,CanUserResizeRows=false,
            CanUserReorderColumns=false,HeadersVisibility=DataGridHeadersVisibility.Column,SelectionMode=DataGridSelectionMode.Single,
            SelectionUnit=DataGridSelectionUnit.FullRow,RowHeight=30,ColumnHeaderHeight=30,Height=130,GridLinesVisibility=DataGridGridLinesVisibility.All,
            HorizontalGridLinesBrush=Paint(Line),VerticalGridLinesBrush=Paint(Line),BorderBrush=Paint(Line),Background=Paint("White"),
            AlternatingRowBackground=Paint("#F6F7FC"),Margin=new Thickness(0,9,0,0)};
        string[] labels={"模型 ID","输入","缓存读","缓存写","输出"};
        string[] fields={"Model","Input","Read","Write","Output"};
        for(int i=0;i<labels.Length;i++)table.Columns.Add(new DataGridTextColumn{
            Header=labels[i],Binding=new Binding(fields[i]){UpdateSourceTrigger=UpdateSourceTrigger.PropertyChanged},
            Width=new DataGridLength(i==0?2.3:1,DataGridLengthUnitType.Star)});
        foreach(var p in s.manual)entries.Add(new PriceEntry{Model=p.model,Input=Fill(p.input),Output=Fill(p.output),Read=Fill(p.read),Write=Fill(p.write)});
        table.ItemsSource=entries;Add(main,table);
        string custom=preset==0?s.url:"";
        source.SelectionChanged+=delegate{
            if(!address.IsReadOnly)custom=address.Text;
            int j=source.SelectedIndex;
            address.IsReadOnly=j!=0;
            address.Text=j==1?PriceFeeds.Router:j==2?PriceFeeds.Reference:j==3?"":custom;
            group.Text="";SetGroups();
        };
        address.LostFocus+=delegate{SetGroups();};
        unit.SelectionChanged+=delegate{exchange.IsEnabled=unit.SelectedIndex==1;};
        SetGroups();ShowQuote();
    }
    void SetGroups(){
        string before=group.Text;group.Items.Clear();
        try{
            string url=PriceFeeds.Normalize(address.Text);
            var f=book.State(url);
            if(f.data!=null)foreach(var key in f.data.groups.Keys)group.Items.Add(key);
            group.Text=before;group.IsEnabled=url!="" && url!=PriceFeeds.Reference && url!=PriceFeeds.Router;
            if(url=="")sourceInfo.Text="不联网。请在下方填写所需模型的单价。";
            else if(f.data==null)sourceInfo.Text=(f.error??"保存后等待更新")+"。若需登录才能查看价格，请切换参考倍率或手填。";
            else sourceInfo.Text=f.data.kind+"  ·  "+f.data.currency+"  ·  "+N(f.data.prices.Count)+" 个价格"+
                (f.data.groups.Count>0?"  ·  分组留空优先使用 default 或唯一分组":"  ·  以美元报价、人民币显示时需填折算价")+
                (f.error==null?"":"  ·  上次刷新失败，沿用旧价");
        }catch(Exception ex){sourceInfo.Text=ex.Message;}
    }
    void NewLine(string model){
        model=(model??"").Trim();
        var found=entries.FirstOrDefault(x=>String.Equals(x.Model,model,StringComparison.OrdinalIgnoreCase));
        if(found==null){found=new PriceEntry{Model=model};entries.Add(found);}
        table.SelectedItem=found;table.ScrollIntoView(found);table.Focus();
        table.CurrentCell=new DataGridCellInfo(found,table.Columns[model==""?0:1]);table.BeginEdit();
    }
    static decimal? Number(string text,string label,bool optional=false){
        if(optional && String.IsNullOrWhiteSpace(text))return null;
        decimal n;
        if(!Decimal.TryParse((text??"").Trim(),NumberStyles.AllowDecimalPoint,Inv,out n) || n<0 || n>1000000)
            throw new ArgumentException(label+"需填写非负数字，小数点请用 .");
        return n;
    }
    Site ReadFields(){
        table.CommitEdit(DataGridEditingUnit.Cell,true);table.CommitEdit(DataGridEditingUnit.Row,true);
        var s=new Site{name=siteName.Text.Trim(),url=PriceFeeds.Normalize(address.Text),group=group.Text.Trim(),
            currency=unit.SelectedIndex==1?"CNY":"USD",multiplier=Number(multiplier.Text,"额外倍率").Value,
            yuanPerUsd=unit.SelectedIndex==1?Number(exchange.Text,"美元折算价",true):null};
        if(s.multiplier<=0 || s.multiplier>10000 || s.yuanPerUsd<=0 || s.yuanPerUsd>1000)
            throw new ArgumentException("倍率与折算价须大于零，倍率上限 10000，折算价上限 1000。");
        foreach(var row in entries){
            string model=(row.Model??"").Trim();
            if(model=="" && new[]{row.Input,row.Read,row.Write,row.Output}.All(String.IsNullOrWhiteSpace))continue;
            if(model=="" || model.Length>256 || model.Any(char.IsControl))throw new ArgumentException("请填写有效的模型 ID。");
            if(s.manual.Any(x=>String.Equals(x.model,model,StringComparison.OrdinalIgnoreCase)))throw new ArgumentException(model+" 重复填写。");
            s.manual.Add(new Offer{model=model,input=Number(row.Input,model+" 输入"),output=Number(row.Output,model+" 输出"),
                read=Number(row.Read,model+" 缓存读",true),write=Number(row.Write,model+" 缓存写",true)});
        }
        return s;
    }
    void ShowQuote(){
        try{
            string id=preview.Text.Trim();
            if(id==""){note.Text="选择目录中的模型，或输入完整模型 ID 后点「查看单价」。";return;}
            var s=ReadFields();var p=book.Get(s);
            decimal scale;string from,why;var effective=p.Match(id,out from,out why,out scale);
            note.Text=effective==null?why:from+"  ·  "+s.currency+"  ·  "+Quote(effective,scale)+"   （含倍率）";
        }catch(Exception e){note.Text=e.Message;}
    }
    void Save(){
        try{
            Site s=ReadFields();
            if(s.name=="")throw new ArgumentException("请填写站点名称。");
            if(s.url=="" && s.manual.Count==0)throw new ArgumentException("请提供公开网址或手填至少一个模型。");
            if(s.url!="" && s.currency=="CNY" && s.yuanPerUsd==null &&
                (book.State(s.url).data==null || book.State(s.url).data.currency=="USD") && s.manual.Count==0 &&
                (s.url==PriceFeeds.Router || s.url==PriceFeeds.Reference || book.State(s.url).data!=null))
                throw new ArgumentException("美元价表换算为人民币时，请填写每美元额度的实际人民币成本。");
            var next=book.Copy();
            if(index<0)next.sites.Add(s);else next.sites[index]=s;
            book.Save(next);DialogResult=true;
        }catch(Exception e){MessageBox.Show(this,e.Message,"设置未保存",MessageBoxButton.OK,MessageBoxImage.Information);}
    }
    void Remove(){
        if(MessageBox.Show(this,"确认移除这个站点及其手填单价？","移除站点",MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes)return;
        try{
            var next=book.Copy();next.sites.RemoveAt(index);book.Save(next);DialogResult=true;
        }catch(Exception e){MessageBox.Show(this,e.Message,"未能移除站点");}
    }
}
