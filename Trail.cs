// User-facing text must use translation keys only, including English. Edit language resources first.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Forms=System.Windows.Forms;

// The planned steps of a longer request: one small bubble for each, above the bubble that tells what Yak does now. After a moment only the present step keeps its words, so that the page stays free.
sealed partial class Yak {
    static string tongue="";
    /// <summary>A text for the person in the language of their last request, where one exists.</summary>
    static string T(string key){string own=tongue+"."+key;return tongue.Length>0 && labels.ContainsKey(own)?L(own):L(key);}
    // The same rule as main_language in the worker: most words decide, and a few foreign names or an address do not.
    static void Tongue(string text){
        int hebrew=0,russian=0,latin=0;
        foreach(Match word in Regex.Matches(Regex.Replace(text,@"\S+[./\\@]\S+"," "),@"[^\W\d_]+")){char c=word.Value[0];if(c>=0x05D0 && c<=0x05EA)hebrew++;else if(c>=0x0400 && c<=0x04FF)russian++;else if(c<0x0250)latin++;}
        if(hebrew+russian+latin==0)return;
        int own=Math.Max(hebrew,russian);tongue=own>0 && !(latin>own && latin>=4)?(hebrew>=russian?"he":"ru"):"en";
    }

    readonly Popup trail=new Popup {AllowsTransparency=true,Placement=PlacementMode.AbsolutePoint};
    string[] trailSteps=new string[0];int trailAt;bool trailFolded,trailOver,trailMissed;DateTime trailShown,trailEnded;StackPanel trailBody;
    void TrailTold(string text,string at){
        string[] told;try{told=json.Deserialize<string[]>(text);}catch(Exception ex){HostLog(ex.GetType().Name);return;}
        int step;if(told==null || told.Length<2 || !Int32.TryParse(at,out step))return;
        bool first=trailSteps.Length==0;trailSteps=told;trailAt=step;
        if(first){trailShown=DateTime.UtcNow;trailFolded=trailOver=trailMissed=false;HostLog("plan_"+told.Length);}
        TrailDraw(first);TrailTick();
    }
    void TrailEnd(){trailSteps=new string[0];trail.IsOpen=false;}
    void TrailTick(){
        if(trailSteps.Length==0)return;var now=DateTime.UtcNow;
        if(child==null && !trailOver){trailOver=true;trailEnded=now;trailMissed=mood==Mood.Sigh && trailAt<=trailSteps.Length;TrailDraw(false);}
        if(trailOver && (now-trailEnded).TotalSeconds>6 || !IsVisible){TrailEnd();return;}
        if(!trailFolded && !trailOver && (now-trailShown).TotalSeconds>6){trailFolded=true;TrailDraw(false);}
        bool on=!card.IsVisible && bubble.IsOpen && (small || trailOver);
        if(on)TrailAim();if(trail.IsOpen!=on)trail.IsOpen=on;
    }
    void TrailDraw(bool first){
        bool moves=first && quiet.IsChecked!=true && SystemParameters.ClientAreaAnimation;
        trailBody=new StackPanel {Margin=new Thickness(12,8,12,2)};
        if(trailFolded){
            // One line of numbers and the present step under it: no wider than what Yak says.
            var row=new StackPanel {Orientation=Orientation.Horizontal,Margin=new Thickness(0,0,0,5)};for(int i=0;i<trailSteps.Length;i++)row.Children.Add(TrailPill(i,false));
            trailBody.Children.Add(row);if(trailAt<=trailSteps.Length)trailBody.Children.Add(TrailPill(trailAt-1,true));
        }else for(int i=0;i<trailSteps.Length;i++){
            var pill=TrailPill(i,true);trailBody.Children.Add(pill);if(!moves)continue;
            // One after the other they rise out of his laptop, the first step first.
            var grow=new ScaleTransform(.2,.2);var rise=new TranslateTransform(0,40);pill.RenderTransformOrigin=new Point(.5,1);pill.RenderTransform=new TransformGroup {Children={grow,rise}};pill.Opacity=0;
            var wait=TimeSpan.FromMilliseconds(260*i);var time=TimeSpan.FromMilliseconds(420);var soft=new BackEase {Amplitude=.35,EasingMode=EasingMode.EaseOut};
            grow.BeginAnimation(ScaleTransform.ScaleXProperty,new DoubleAnimation(.2,1,time){BeginTime=wait,EasingFunction=soft});grow.BeginAnimation(ScaleTransform.ScaleYProperty,new DoubleAnimation(.2,1,time){BeginTime=wait,EasingFunction=soft});
            rise.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(40,0,time){BeginTime=wait,EasingFunction=soft});pill.BeginAnimation(UIElement.OpacityProperty,new DoubleAnimation(0,1,TimeSpan.FromMilliseconds(220)){BeginTime=wait});
        }
        System.Windows.Automation.AutomationProperties.SetName(trailBody,String.Format(T("plan.at"),Math.Min(trailAt,trailSteps.Length),trailSteps.Length)+": "+trailSteps[Math.Min(trailAt,trailSteps.Length)-1]);
        trail.Child=trailBody;TrailAim();
    }
    FrameworkElement TrailPill(int i,bool words){
        bool done=i<trailAt-1,here=i==trailAt-1,missed=here && trailMissed;
        var sign=new Border {Width=22,Height=22,CornerRadius=new CornerRadius(11),BorderBrush=Ink("Flag"),BorderThickness=new Thickness(1.6),Background=done?Ink("Flag"):Brushes.Transparent,VerticalAlignment=VerticalAlignment.Center};
        sign.Child=new TextBlock {Text=done?L("glyph.check"):missed?L("glyph.failed"):(i+1).ToString(),FontFamily=new FontFamily(done?"Segoe MDL2 Assets":"Segoe UI"),FontSize=done?12:13,FontWeight=done?FontWeights.Bold:FontWeights.SemiBold,Foreground=Ink(done?"OnFlag":"OnNight"),HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
        var row=new StackPanel {Orientation=Orientation.Horizontal,Children={sign}};
        if(words){
            var text=new TextBlock {Text=DisplayMessage(trailSteps[i]),FontSize=15,FontWeight=here?FontWeights.SemiBold:FontWeights.Normal,Foreground=Ink("OnNight"),MaxWidth=250,TextTrimming=TextTrimming.CharacterEllipsis,Margin=new Thickness(9,0,4,1),VerticalAlignment=VerticalAlignment.Center};
            AutoDirection(text);row.Children.Add(text);
        }
        var pill=new Border {Child=row,Background=Ink("Night"),BorderBrush=Ink("Flag"),BorderThickness=new Thickness(here?2:1),CornerRadius=new CornerRadius(17),Padding=new Thickness(5,4,words?10:5,4),Margin=words?new Thickness(0,0,0,5):new Thickness(0,0,5,0),HorizontalAlignment=HorizontalAlignment.Left,Opacity=done || here || words?1:.82,Cursor=System.Windows.Input.Cursors.Hand};
        pill.MouseLeftButtonUp+=delegate {Open();};return pill;
    }
    // Above his bubble; where the screen ends there, beside it.
    void TrailAim(){
        if(trailBody==null || bubbleBody==null || !bubble.IsOpen || PresentationSource.FromVisual(animationStage)==null)return;
        trailBody.Measure(new Size(420,600));var corner=stagePoint(0,0);var screen=Area(Forms.Screen.FromPoint(new System.Drawing.Point((int)corner.X,(int)corner.Y)));
        double wide=trailBody.DesiredSize.Width,high=trailBody.DesiredSize.Height,left=bubble.HorizontalOffset+8,top=bubble.VerticalOffset-high+14;
        if(top<screen.Top && !trailFolded){trailFolded=true;TrailDraw(false);return;}
        if(top<screen.Top){left=bubble.HorizontalOffset-wide+14;top=bubble.VerticalOffset+16;if(left<screen.Left)left=bubble.HorizontalOffset+bubbleBody.DesiredSize.Width-14;}
        trail.HorizontalOffset=Math.Max(screen.Left,Math.Min(screen.Right-wide,left));trail.VerticalOffset=Math.Max(screen.Top,Math.Min(screen.Bottom-high,top));
    }
}
