using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using CurvePath=System.Windows.Shapes.Path;

partial class Panel {
    bool bars,focusChart;
    readonly string[] firstInk={"#9684FF","#FF7FB0","#3B9EFF","#797FFF"};
    readonly string[] lastInk={"#42EACE","#FFD184","#5DF5C2","#E9A0FF"};
    const int PlotX=28,PlotWidth=W-86;
    int PlotY {get{return focusChart?230:305;}}
    Action clearHover;

    Action<int> Inspector(Trend series,string color){
        Text(21,82,series.title+"  /  "+chartTitles[chart]+"   ·   Token",12,Muted,true);
        var num=Text(20,100,chart==3?series.totals.WriteLabel():Value(series.total),series.total>9999999999?21:26,White,true,RightX-130);
        num.TextTrimming=TextTrimming.CharacterEllipsis;
        Text(RightX-119,116,N(series.requestCount)+" 次请求",11.5,color,true,97,TextAlignment.Right);
        Length top=BottomY-161;
        var card=Box(13,top,RightX-26,128,"#202640",13);
        card.Background=Gradient("#252C49","#1C243E",60);
        card.BorderBrush=B("#374462");card.BorderThickness=new Thickness(1);
        var selection=Text(26,top+11,"",12,White,true,RightX-117);
        var count=Text(RightX-105,top+12,"",11,Muted,false,79,TextAlignment.Right);
        var values=new TextBlock[4];
        bool showWrites=series.totals.ShowWrites();
        string[] labels={"输入","输出","缓存读",showWrites?"缓存写":"未命中输入"};
        string[] ink={Blue,Pink,Mint,showWrites?Purple:Gold};
        for(int i=0;i<4;i++){
            Length x=i%2==0?(Length)26:173+wide/2;
            Length y=top+38+(i/2)*41;
            Box(x,y+5,5,5,ink[i],3);
            Text(x+10,y,labels[i],10.5,Muted);
            values[i]=Text(x,y+13,"",15,ink[i],true,127+wide/2);
            values[i].TextTrimming=TextTrimming.CharacterEllipsis;
        }
        Text(22,BottomY-26,"移动鼠标查看各时段用量",10.5,Muted);
        Text(RightX-146,BottomY-26,"本机时间",10.5,Muted,false,120,TextAlignment.Right);
        return delegate(int selected){
            int k=selected>=0?selected:series.peak;
            if(k<0)k=Array.FindLastIndex(series.requests,v=>v>0);
            bool ok=k>=0 && series.requests[k]>0;
            selection.Text=k<0?"暂无数据":(selected<0 && k==series.peak?"峰值   ":"选中   ")+series.names[k];
            count.Text=k<0?"":N(series.requests[k])+" 次请求";
            var c=ok?series.bins[k]:new Counts();
            values[0].Text=k<0?"—":N(c.input_tokens);values[1].Text=k<0?"—":N(c.output_tokens);
            values[2].Text=Value(c.cached_input_tokens);values[3].Text=ok?(showWrites?c.WriteLabel():Value(c.uncached_input_tokens)):"—";
        };
    }
    void Chart(Canvas previous){
        oldElement=frame.Children.Count;oldBinding=layout.Count;
        var now=DateTime.Now;
        var series=new Trend(reader.rows,scope,chart,now);
        bool showWrites=series.totals.ShowWrites();
        if(chart==3 && !showWrites){
            chart=0;
            series=new Trend(reader.rows,scope,chart,now);
        }
        var color=chartColors[chart];
        Action<int> inspect=focusChart?Inspector(series,color):null;
        if(inspect!=null)inspect(-1);
        int top=focusChart?154:229;
        var card=Box(13,top,RightX-26,BottomY-(focusChart?324:493),"#1B213B",13);
        card.Background=Gradient("#262B4C","#131F36",70);
        card.BorderBrush=B("#3B4468");card.BorderThickness=new Thickness(1);
        Text(25,top+12,focusChart?"收起  ↙":series.title+"  ↗",12,White,true);
        Button(18,top+5,88,30,focusChart?"返回概览":"展开趋势与逐时段明细",ToggleChart);
        Length x=RightX-215;
        for(int i=0;i<(showWrites?4:3);i++){
            int index=i;int width=showWrites?(i<2?42:53):(i<2?60:70);
            if(chart==i)Box(x,top+9,width,24,"#26"+color.Substring(1),7);
            Text(x,top+13,chartTitles[i],11,chart==i?color:Muted,true,width,TextAlignment.Center);
            Button(x,top+9,width,24,"查看"+chartTitles[i]+"趋势",()=>SwitchChart(index,bars));
            x+=width;
        }
        Box(23,top+42,12,12,"#20"+color.Substring(1),6);
        Box(26,top+45,6,6,color,3);
        var summary=Text(39,top+39,"",11.5,White,true,RightX-165);
        summary.TextTrimming=TextTrimming.CharacterEllipsis;
        var peak=series.peak;
        string peakText=peak<0?"暂无峰值":"峰值   "+series.names[peak]+"   ·   "+Compact(series.values[peak].Value);
        if(chart==3 && series.anyUsage && !series.totals.cache_write_input_tokens.HasValue)peakText=series.totals.known_cache_write_tokens.HasValue?"部分请求缺少写入量":"日志缺少写入量";
        summary.Text=peakText;
        Box(RightX-111,top+36,86,23,"#141B33",7);
        for(int i=0;i<2;i++){
            bool columns=i==1;
            Length px=RightX-109+i*41;
            if(bars==columns)Box(px,top+38,41,19,"#3A4465",5);
            Text(px,top+40,columns?"柱形":"曲线",10.5,bars==columns?White:Muted,bars==columns,41,TextAlignment.Center);
            Button(px,top+37,41,21,columns?"切换到渐变柱形图":"切换到面积曲线",()=>SwitchChart(chart,columns));
        }
        Length pw=PlotWidth+wide,ph=BottomY-PlotY-(focusChart?206:296);
        for(int j=0;j<5;j++){
            var gy=PlotY+ph*(j*.25);
            var grid=Box(PlotX,gy,pw,1,j==4?"#46506E":"#2C3554",0);
            if(j!=4)grid.Background=Gradient("#123B567F",j%2==0?"#B2435070":"#733D4A69",0);
            if((j%2==0 || focusChart) && peak>=0){
                double tick=series.ceiling*(4-j)/4;
                Text(RightX-57,gy-7,tick>=1000?Compact((long)tick):tick.ToString("0.##"),9.5,Muted,false,36,TextAlignment.Right);
            }
        }
        plotHost=Put(new Canvas{IsHitTestVisible=false},0,0);
        plot=new Canvas();plotHost.Children.Add(plot);
        var brush=Gradient(firstInk[chart],lastInk[chart],bars?-84:0);
        drawingLayer=plot;
        if(peak>=0 && !bars)DrawCurve(series,brush,pw,ph);
        for(int i=0;i<series.count;i++){
            int k=i;
            var cx=PlotX+pw*series.X(i);var cy=PlotY+ph*series.Y(i);
            if(series.labels[i]!=null){
                drawingLayer=null;
                var axis=Text(0,PlotY+ph+8,series.labels[i],9.5,Muted,false,48,TextAlignment.Center);
                Bind((sx,sy)=>{
                    double left=WindowGeometry.Clamp(cx.At(sx)-24,13,W+sx-75);
                    if(Canvas.GetLeft(axis)!=left)Canvas.SetLeft(axis,left);
                });
                drawingLayer=plot;
            }
            if(!series.values[i].HasValue)continue;
            if(bars && peak>=0){
                if(series.values[i]==0)continue;
                var bar=Box(0,0,1,1,Track,4);
                bar.Background=i==peak?Gradient(color,lastInk[chart],-90):
                    Gradient("#60"+firstInk[chart].Substring(1),"#E6"+lastInk[chart].Substring(1),-86);
                var cap=Box(0,0,1,1,i==peak?White:lastInk[chart],2);
                Bind((sx,sy)=>{
                    Bounds b=WindowGeometry.Bar(k,series.count,1-series.Y(k),PlotX,PlotY,pw.At(sx),ph.At(sy));
                    if(Canvas.GetLeft(bar)!=b.X){Canvas.SetLeft(bar,b.X);Canvas.SetLeft(cap,b.X+1);}
                    if(Canvas.GetTop(bar)!=b.Y){Canvas.SetTop(bar,b.Y);Canvas.SetTop(cap,b.Y);}
                    if(bar.Width!=b.W){bar.Width=b.W;cap.Width=Math.Max(1,b.W-2);}
                    if(bar.Height!=b.H){bar.Height=b.H;cap.Height=Math.Min(1.6,b.H);}
                });
            }else if(peak>=0 && i==peak){
                Box(cx-11,cy-11,22,22,"#14"+color.Substring(1),11);
                Box(cx-7.5,cy-7.5,15,15,"#48"+color.Substring(1),8);
                Box(cx-4.5,cy-4.5,9,9,White,5);
                Box(cx-2.8,cy-2.8,5.6,5.6,color,3);
            }else if(peak>=0 && (series.count<=14 || i==0 || i==series.count-1 ||
                    !series.values[i-1].HasValue || !series.values[i+1].HasValue)){
                Box(cx-2.4,cy-2.4,4.8,4.8,color,2.4);
            }
        }
        drawingLayer=null;
        if(peak<0){
            string msg=!series.anyUsage?"暂无用量记录":!series.reported?"日志未提供"+chartTitles[chart]:"已记录的"+chartTitles[chart]+"为 0";
            if(chart==3 && series.anyUsage)msg=series.totals.cache_write_input_tokens==0?"日志为 0，实际写入量无法确认":series.totals.known_cache_write_tokens.HasValue?"已记录写入 "+series.totals.WriteLabel()+"，数据不完整":"日志未提供缓存写入量";
            Text(PlotX,PlotY+ph/2-9,msg,12,Muted,false,pw,TextAlignment.Center);
        }
        AttachProbe(series,pw,ph,summary,peakText,inspect,color);
        elementCount=frame.Children.Count-oldElement;bindingCount=layout.Count-oldBinding;
        Crossfade(previous);
    }

    // One hit surface and two render transforms, without a layout pass for every mouse event.
    void AttachProbe(Trend series,Length pw,Length ph,TextBlock summary,string peakText,Action<int> inspect,string color){
        var probe=Put(new Canvas{IsHitTestVisible=false,Visibility=Visibility.Hidden},0,0);
        drawingLayer=probe;
        var horizontal=new TranslateTransform();probe.RenderTransform=horizontal;
        Box(-9,PlotY,18,ph,"#12"+color.Substring(1),5);
        Box(-.5,PlotY,1,ph,"#BBAFC6E7",0);
        var dot=Put(new Canvas(),0,0);
        var vertical=new TranslateTransform();dot.RenderTransform=vertical;
        drawingLayer=dot;
        Box(-9,-9,18,18,"#4A"+color.Substring(1),9);
        var point=Box(-5,-5,10,10,White,5);point.BorderBrush=B(color);point.BorderThickness=new Thickness(2);
        drawingLayer=null;
        var hit=Box(PlotX,PlotY-6,pw,ph+13,"Transparent",0);
        hit.Cursor=Cursors.Cross;
        var tip=new ToolTip{Padding=new Thickness(11,8,11,8),Background=B("#202941"),BorderBrush=B("#475574"),Foreground=B(White)};
        ToolTipService.SetInitialShowDelay(hit,350);
        int active=-1;
        Action clear=delegate{
            if(active<0)return;
            active=-1;probe.Visibility=Visibility.Hidden;tip.IsOpen=false;hit.ToolTip=null;
            summary.Text=peakText;if(inspect!=null)inspect(-1);
        };
        hit.MouseMove+=(sender,e)=>{
            if(Interacting)return;
            int k=series.Index(e.GetPosition(hit).X/pw.At(extraX));
            if(active==k)return;
            if(!series.values[k].HasValue && series.requests[k]==0){clear();return;}
            bool animate=active>=0 && CanAnimate;
            bool together=animate && Math.Abs(active-k)==1 && series.values[active].HasValue && series.values[k].HasValue;
            active=k;
            Slide(horizontal,TranslateTransform.XProperty,PlotX+pw.At(extraX)*series.X(k),animate);
            Slide(vertical,TranslateTransform.YProperty,PlotY+ph.At(extraY)*series.Y(k),together);
            probe.Visibility=Visibility.Visible;
            dot.Visibility=series.values[k].HasValue?Visibility.Visible:Visibility.Hidden;
            summary.Text=series.names[k]+"   "+chartTitles[chart]+"  "+(chart==3 && series.requests[k]>0?series.bins[k].WriteLabel():Value(series.values[k]));
            var bin=series.bins[k];
            if(inspect!=null)inspect(k);
            else{
                tip.Content=series.names[k]+"    ·    "+N(bin.total_tokens)+" Token\n输入   "+N(bin.input_tokens)+"    输出   "+N(bin.output_tokens)+
                    "\n缓存读   "+Value(bin.cached_input_tokens)+(bin.ShowWrites()?"    缓存写   "+bin.WriteLabel():"");
                if(hit.ToolTip==null)hit.ToolTip=tip;
            }
        };
        hit.MouseLeave+=delegate{clear();};
        clearHover=clear;
    }
    void DrawCurve(Trend s,Brush stroke,Length width,Length height){
        // Geometry is built once in unit coordinates. Only the scale matrix changes on resize.
        var transform=new ScaleTransform();
        var shape=new StreamGeometry{Transform=transform};
        using(var g=shape.Open()){
            for(int i=0;i<s.count;i++){
                if(!s.values[i].HasValue)continue;
                if(i==0 || !s.values[i-1].HasValue){
                    g.BeginFigure(new Point(s.X(i),1),true,false);
                    g.LineTo(new Point(s.X(i),s.Y(i)),false,false);
                }else{
                    double d=1.0/(3*s.count);
                    g.BezierTo(new Point(s.X(i-1)+d,s.Out(i-1)),new Point(s.X(i)-d,s.In(i)),
                        new Point(s.X(i),s.Y(i)),true,true);
                }
                if(i==s.count-1 || !s.values[i+1].HasValue)g.LineTo(new Point(s.X(i),1),false,false);
            }
        }
        Put(new CurvePath{Data=shape,Stroke=B("#20"+chartColors[chart].Substring(1)),StrokeThickness=7,
            StrokeLineJoin=PenLineJoin.Round,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,
            IsHitTestVisible=false,Stretch=Stretch.None},PlotX,PlotY);
        var fill=Gradient("#79"+chartColors[chart].Substring(1),"#00"+firstInk[chart].Substring(1),90);
        fill.GradientStops.Add(new GradientStop(((SolidColorBrush)B("#29"+firstInk[chart].Substring(1))).Color,0.62));
        Put(new CurvePath{Data=shape,Stroke=stroke,StrokeThickness=2.3,StrokeLineJoin=PenLineJoin.Round,
            StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,Fill=fill,
            IsHitTestVisible=false,Stretch=Stretch.None},PlotX,PlotY);
        Bind((sx,sy)=>{
            if(transform.ScaleX!=width.At(sx))transform.ScaleX=width.At(sx);
            if(transform.ScaleY!=height.At(sy))transform.ScaleY=height.At(sy);
        });
    }
}
