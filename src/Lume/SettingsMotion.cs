using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Lume;

public partial class SettingsWindow
{
    bool AnimateSheet => IsLoaded && !_loading && !_settings.PowerLimited && SystemParameters.ClientAreaAnimation;
    DoubleAnimation Transition(double from,double to,int ms,bool spring=false) =>
        new(from,to,TimeSpan.FromMilliseconds(ms*100d/Math.Clamp(_settings.MotionSpeed,60,150)))
        {
            FillBehavior=FillBehavior.Stop,
            EasingFunction=spring ? new BackEase{Amplitude=.45,EasingMode=EasingMode.EaseOut}
                                  : new CubicEase{EasingMode=EasingMode.EaseOut}
        };

    void EnterPage(FrameworkElement page)
    {
        page.BeginAnimation(OpacityProperty,null);
        page.RenderTransform=Transform.Identity;
        if(!AnimateSheet)return;
        var slide=new TranslateTransform();
        page.RenderTransform=slide;
        slide.BeginAnimation(TranslateTransform.YProperty,Transition(12,0,370,true));
        page.BeginAnimation(OpacityProperty,Transition(.32,1,225));
    }

    void AnimateDetail(object sender,RoutedEventArgs e)
    {
        if(sender==e.OriginalSource)SetDetail((Expander)sender,AnimateSheet && ((Expander)sender).IsVisible);
    }

    void SetDetail(Expander group,bool animate)
    {
        if(group.Template?.FindName("Detail",group) is not ContentPresenter host)return;
        bool open=group.IsExpanded;
        double start=host.IsVisible?host.ActualHeight:0;
        double opacity=host.IsVisible?host.Opacity:0;
        host.BeginAnimation(MaxHeightProperty,null);
        host.BeginAnimation(OpacityProperty,null);
        host.Visibility=open?Visibility.Visible:Visibility.Collapsed;
        if(!animate || group.ActualWidth<1)return;
        host.Visibility=Visibility.Visible;
        host.Measure(new Size(group.ActualWidth,double.PositiveInfinity));
        var motion=Transition(start,open?host.DesiredSize.Height:0,open?320:240);
        if(!open)motion.Completed+=(_,_)=>{if(!group.IsExpanded)host.Visibility=Visibility.Collapsed;};
        host.BeginAnimation(MaxHeightProperty,motion);
        host.BeginAnimation(OpacityProperty,Transition(opacity,open?1:0,open?260:225));
    }

    readonly Dictionary<Panel,RadioButton> sheetSelectors=new();
    void InitSheetMotion()
    {
        Loaded+=(_,_)=>{
            foreach(var radio in Descendants(this).OfType<RadioButton>())
                if(radio.IsChecked==true && radio.Parent is Panel parent)sheetSelectors[parent]=radio;
        };
        AddHandler(ToggleButton.CheckedEvent,new RoutedEventHandler(GlideSelection),true);
        AddHandler(Mouse.MouseMoveEvent,new MouseEventHandler(SheetPointer),true);
        MouseLeave+=(_,_)=>LightSurface(null);
    }

    void GlideSelection(object sender,RoutedEventArgs e)
    {
        if(e.OriginalSource is not RadioButton {Parent:Panel panel} next)return;
        sheetSelectors.TryGetValue(panel,out var prior);
        sheetSelectors[panel]=next;
        if(!AnimateSheet || prior==null || prior==next || !prior.IsVisible || !next.IsVisible || !next.IsArrangeValid)return;
        string part=panel==SideMenu?"Rail":"Bd";
        if(next.Template.FindName(part,next) is not Border tile || prior.Template.FindName(part,prior) is not Border old)return;
        var origin=old.TranslatePoint(new Point(),next);
        old.RenderTransform=Transform.Identity;
        var move=new TranslateTransform();
        tile.RenderTransform=move;
        if(Math.Abs(origin.X)>1)move.BeginAnimation(TranslateTransform.XProperty,Transition(origin.X,0,370,true));
        if(Math.Abs(origin.Y)>1)move.BeginAnimation(TranslateTransform.YProperty,Transition(origin.Y,0,390,true));
    }

    Border? litTile;
    void LightSurface(Border? tile)
    {
        if(tile==litTile)return;
        if(litTile is {} old)
        {
            old.BeginAnimation(OpacityProperty,AnimateSheet?Transition(old.Opacity,0,210):null);
            old.Opacity=0;
        }
        litTile=tile;
        if(tile==null)return;
        var color=((SolidColorBrush)FindResource("Accent")).Color;
        tile.Background=new RadialGradientBrush(Color.FromArgb(38,color.R,color.G,color.B),Color.FromArgb(0,color.R,color.G,color.B))
            {MappingMode=BrushMappingMode.Absolute,RadiusX=86,RadiusY=48};
        double from=tile.Opacity;
        tile.Opacity=1;
        tile.BeginAnimation(OpacityProperty,Transition(from==1?0:from,1,150));
    }

    void SheetPointer(object sender,MouseEventArgs e)
    {
        Border? tile=null;
        if(AnimateSheet && e.LeftButton==MouseButtonState.Released)
        {
            for(var node=e.OriginalSource as Visual;node!=null;node=VisualTreeHelper.GetParent(node) as Visual)
            {
                if(node is not RadioButton radio)continue;
                tile=radio.Template.FindName("Gleam",radio) as Border;
                break;
            }
        }
        LightSurface(tile);
        if(tile?.Background is RadialGradientBrush light)
            light.Center=light.GradientOrigin=e.GetPosition(tile);
    }
}
