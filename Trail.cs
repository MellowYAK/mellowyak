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

// The planned steps of a longer request: one card for each, above the bubble that tells what Yak does now. Yak writes them in front of the person while the work already begins behind it.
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
    readonly System.Windows.Threading.DispatcherTimer trailPen=new System.Windows.Threading.DispatcherTimer {Interval=TimeSpan.FromMilliseconds(45)};
    string[] trailSteps=new string[0];int trailAt;bool trailOver,trailMissed,trailWriting,trailPenReady;DateTime trailShown,trailEnded;StackPanel trailBody;TextBlock trailWords;
    const int TrailBefore=900,TrailThink=450,TrailLetter=22,TrailAfter=180;
    void TrailTold(string text,string at){
        string[] told;try{told=json.Deserialize<string[]>(text);}catch(Exception ex){HostLog(ex.GetType().Name);return;}
        int step;if(told==null || told.Length<2 || !Int32.TryParse(at,out step))return;
        bool first=trailSteps.Length==0;trailSteps=told;trailAt=step;
        if(first){
            trailShown=DateTime.UtcNow;trailOver=trailMissed=false;if(trailHint)trailShown=trailShown.AddMilliseconds(-TrailBefore);trailHint=false;trailWriting=quiet.IsChecked!=true && SystemParameters.ClientAreaAnimation;HostLog("plan_"+told.Length);
            if(!trailPenReady){trailPenReady=true;trailPen.Tick+=delegate {TrailWrite();};}
            if(trailWriting)trailPen.Start();
        }
        TrailDraw();TrailTick();
    }
    // The person sees that Yak plans in the same moment in which the request is sent; the steps follow as soon as they are known.
    bool trailHint;DateTime trailHinted;
    void TrailHint(string goal){
        object rule;if(!Spoken.TryGetValue("step_break",out rule))return;
        try{if(Regex.Split(goal,Convert.ToString(rule),RegexOptions.IgnoreCase).Count(p=>p!=null && Regex.Matches(p,@"\w+").Count>1)<2)return;}catch(ArgumentException ex){HostLog(ex.GetType().Name);return;}
        trailHint=trailWriting=true;trailOver=trailMissed=false;trailHinted=DateTime.UtcNow;trailAt=1;TrailDraw();
    }
    void TrailEnd(){trailSteps=new string[0];trailHint=false;trailWriting=false;trailPen.Stop();trail.IsOpen=false;}
    void TrailTick(){
        var now=DateTime.UtcNow;
        if(trailHint){if((now-trailHinted).TotalSeconds>9){TrailEnd();return;}bool shown=!card.IsVisible && bubble.IsOpen;if(shown)TrailAim();if(trail.IsOpen!=shown)trail.IsOpen=shown;return;}
        if(trailSteps.Length==0)return;
        if(child==null && !trailOver){trailOver=true;trailWriting=false;trailPen.Stop();trailEnded=now;trailMissed=mood==Mood.Sigh && trailAt<=trailSteps.Length;TrailDraw();}
        if(trailOver && (now-trailEnded).TotalSeconds>6 || !IsVisible){TrailEnd();return;}
        bool on=!card.IsVisible && bubble.IsOpen && (small || trailOver);
        if(on)TrailAim();if(trail.IsOpen!=on)trail.IsOpen=on;
    }
    // How far the writing is: the step under the pen and its letters; -1 letters while Yak still thinks about it.
    int trailDrawn=-2;
    bool TrailPlace(out int step,out int letters){
        double left=(DateTime.UtcNow-trailShown).TotalMilliseconds-TrailBefore;step=-1;letters=-1;if(left<0)return true;
        for(step=0;step<trailSteps.Length;step++){
            int size=trailSteps[step].Length;if(left<TrailThink)return true;left-=TrailThink;letters=(int)(left/TrailLetter);
            if(letters<size)return true;left-=size*TrailLetter+TrailAfter;letters=-1;if(left<0){letters=size;return true;}
        }
        return false;
    }
    void TrailWrite(){
        int step,letters;if(!trailWriting || trailSteps.Length==0){trailPen.Stop();return;}
        if(!TrailPlace(out step,out letters)){trailWriting=false;trailPen.Stop();TrailDraw();return;}
        int now=step*2+(letters<0?0:1);
        if(now!=trailDrawn)TrailDraw();else if(letters>=0 && trailWords!=null)trailWords.Text=DisplayMessage(trailSteps[step].Substring(0,Math.Min(letters,trailSteps[step].Length)));
    }
    void TrailDraw(){
        int step=trailHint?-1:trailSteps.Length,letters=-1;if(trailWriting && !trailHint)TrailPlace(out step,out letters);trailDrawn=step*2+(letters<0?0:1);trailWords=null;
        var outer=new Grid {FlowDirection=FlowDirection.LeftToRight};
        trailBody=new StackPanel {Margin=new Thickness(12,8,12,6),Width=304,FlowDirection=tongue=="he"?FlowDirection.RightToLeft:FlowDirection.LeftToRight};
        bool all=trailAt>trailSteps.Length;string title=trailWriting?step<0?T("plan.preparing"):T("plan.building"):all?T("plan.all_done"):String.Format(T("plan.at"),trailAt,trailSteps.Length);
        trailBody.Children.Add(TrailCard(all?L("glyph.check"):"",title,Ink("Page"),Ink("Text"),all && !trailWriting?Ink("goodText"):Ink("Flag"),true));
        if(trailWriting){
            for(int i=0;i<Math.Min(step,trailSteps.Length);i++)trailBody.Children.Add(TrailStep(i));
            if(step>=0 && step<trailSteps.Length){
                if(letters<0)trailBody.Children.Add(TrailCard((step+1).ToString(),String.Format(T("plan.writing"),step+1),Ink("Page"),Ink("Soft"),Ink("Accent"),false));
                else trailBody.Children.Add(TrailCard((step+1).ToString(),trailSteps[step].Substring(0,Math.Min(letters,trailSteps[step].Length)),Ink("Page"),Ink("Text"),Ink("Accent"),false,true));
            }
        }else{
            // A long plan shows the three steps around the present one, and says in words how many stand before and after.
            int from=0,to=trailSteps.Length;if(to>4){from=Math.Max(0,Math.Min(to-3,trailAt-2));to=from+3;}
            if(from>0)trailBody.Children.Add(TrailCard(L("glyph.check"),String.Format(T("plan.before"),from),Ink("good"),Ink("goodText"),Ink("goodText"),false));
            for(int i=from;i<to;i++)trailBody.Children.Add(TrailStep(i));
            if(to<trailSteps.Length)trailBody.Children.Add(TrailCard("+",String.Format(T("plan.more"),trailSteps.Length-to),Ink("Page"),Ink("Soft"),Ink("Line"),false));
        }
        System.Windows.Automation.AutomationProperties.SetName(trailBody,title+(all || trailWriting?"":": "+trailSteps[trailAt-1]));
        // Windows puts a popup that is written from the right on the other side of its point, so the frame around it is not.
        outer.Children.Add(trailBody);trail.Child=outer;TrailAim();
    }
    // Green with a check: done. A thick pink frame: now. Plain white: still to come. The words are always dark on a light ground.
    FrameworkElement TrailStep(int i){
        bool done=i<trailAt-1,here=i==trailAt-1,missed=here && trailMissed;
        if(trailWriting)return TrailCard((i+1).ToString(),trailSteps[i],Ink("Page"),Ink("Text"),here?Ink("Accent"):Ink("Line"),false);
        return TrailCard(done?L("glyph.check"):missed?L("glyph.failed"):(i+1).ToString(),trailSteps[i],done?Ink("good"):missed?Ink("bad"):here?Ink("Chosen"):Ink("Page"),done?Ink("goodText"):Ink("Text"),done?Ink("goodText"):missed?Ink("Danger"):here?Ink("Accent"):Ink("Line"),here);
    }
    FrameworkElement TrailCard(string sign,string words,Brush paper,Brush ink,Brush edge,bool strong,bool pen=false){
        var row=new DockPanel {LastChildFill=true};bool check=sign==L("glyph.check"),full=edge!=null && (strong || check);var signInk=full?Ink("Page"):ink;
        if(sign.Length>0){
            var mark=new Border {Width=24,Height=24,CornerRadius=new CornerRadius(12),BorderBrush=full?edge:ink,Background=full?edge:Brushes.Transparent,BorderThickness=new Thickness(1.6),VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,9,0)};
            mark.Child=new TextBlock {Text=sign,FontFamily=new FontFamily(check?"Segoe MDL2 Assets":"Segoe UI"),FontSize=check?12:13,FontWeight=FontWeights.Bold,Foreground=signInk,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
            DockPanel.SetDock(mark,Dock.Left);row.Children.Add(mark);
        }
        var text=new TextBlock {Text=DisplayMessage(words),FontSize=15,FontWeight=strong?FontWeights.SemiBold:FontWeights.Normal,Foreground=ink,TextWrapping=TextWrapping.Wrap,MaxHeight=42,TextTrimming=TextTrimming.CharacterEllipsis,VerticalAlignment=VerticalAlignment.Center};
        if(pen)trailWords=text;row.Children.Add(text);
        var made=new Border {Child=row,Background=paper,BorderBrush=edge??paper,BorderThickness=new Thickness(strong && sign.Length>0?2.6:1.6),CornerRadius=new CornerRadius(13),Padding=new Thickness(9,6,11,6),Margin=new Thickness(0,0,0,6),HorizontalAlignment=sign.Length==0 || strong && check?HorizontalAlignment.Left:HorizontalAlignment.Stretch,Cursor=System.Windows.Input.Cursors.Hand,
            Effect=new System.Windows.Media.Effects.DropShadowEffect {BlurRadius=9,ShadowDepth=1,Opacity=.28,Color=Colors.Black}};
        made.MouseLeftButtonUp+=delegate {Open();};return made;
    }
    // Above his bubble; where the screen ends there, beside it.
    void TrailAim(){
        if(trailBody==null || bubbleBody==null || !bubble.IsOpen || PresentationSource.FromVisual(animationStage)==null)return;
        trailBody.Measure(new Size(420,600));var corner=stagePoint(0,0);var screen=Area(Forms.Screen.FromPoint(new System.Drawing.Point((int)corner.X,(int)corner.Y)));
        double wide=trailBody.DesiredSize.Width,high=trailBody.DesiredSize.Height,left=bubble.HorizontalOffset+(bubbleBody.DesiredSize.Width-wide)/2,top=bubble.VerticalOffset-high+8;
        if(top<screen.Top){left=bubble.HorizontalOffset-wide+14;top=bubble.VerticalOffset+16;if(left<screen.Left)left=bubble.HorizontalOffset+bubbleBody.DesiredSize.Width-14;}
        trail.HorizontalOffset=Math.Max(screen.Left,Math.Min(screen.Right-wide,left));trail.VerticalOffset=Math.Max(screen.Top,Math.Min(screen.Bottom-high,top));
    }
}
