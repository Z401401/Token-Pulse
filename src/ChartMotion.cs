using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

partial class Panel {
    Canvas plotHost,plot,drawingLayer,outgoing;
    int oldElement,elementCount,oldBinding,bindingCount;
    bool CanAnimate {get{return IsLoaded && SystemParameters.ClientAreaAnimation && !Interacting;}}
    static DoubleAnimation Ease(double from,double to,double milliseconds){
        return new DoubleAnimation(from,to,TimeSpan.FromMilliseconds(milliseconds)){
            EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop
        };
    }
    // Transition only the data ink. Axes, numbers and hit targets always use the new values.
    void FinishPlot(){
        if(outgoing==null)return;
        outgoing.BeginAnimation(UIElement.OpacityProperty,null);
        plotHost.Children.Remove(outgoing);outgoing=null;
        plot.BeginAnimation(UIElement.OpacityProperty,null);
        plot.RenderTransform=Transform.Identity;
    }
    Canvas ResetPlot(bool retain){
        FinishPlot();
        if(clearHover!=null)clearHover();
        Canvas previous=retain && CanAnimate?plot:null;
        if(previous!=null)plotHost.Children.Remove(previous);
        plot=plotHost=drawingLayer=null;
        return previous;
    }
    void Crossfade(Canvas previous){
        if(previous==null || !CanAnimate)return;
        outgoing=previous;
        plotHost.Children.Insert(0,previous);
        previous.Opacity=0;
        previous.BeginAnimation(UIElement.OpacityProperty,Ease(1,0,160));
        var shift=new TranslateTransform();
        plot.RenderTransform=shift;
        shift.BeginAnimation(TranslateTransform.YProperty,Ease(4,0,185));
        var show=Ease(0,1,185);
        show.Completed+=delegate{if(outgoing==previous)FinishPlot();};
        plot.BeginAnimation(UIElement.OpacityProperty,show);
    }
    static void Slide(TranslateTransform t,DependencyProperty axis,double target,bool animate){
        double from=(double)t.GetValue(axis);
        t.BeginAnimation(axis,null);
        t.SetValue(axis,target);
        if(animate && Math.Abs(from-target)>.2)t.BeginAnimation(axis,Ease(from,target,86));
    }
    void ToggleChart(){
        focusChart=!focusChart;Draw();
    }
    void SwitchChart(int index,bool columns){
        if(index==chart && columns==bars)return;
        var previous=ResetPlot(true);
        frame.Children.RemoveRange(oldElement,elementCount);
        layout.RemoveRange(oldBinding,bindingCount);
        bars=columns;chart=index;
        Chart(previous);
    }
}
