// User-facing text must use translation keys only, including English. Edit language resources first.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using Forms=System.Windows.Forms;

// One card over Yak for everything: what he hears, what he does and how it ended. It tells only what really happened, never a plan or a number of steps that nobody knows yet.
// It takes no focus, and it moves out of the way of the place that is worked on.
sealed partial class Yak {
    // The colours of the card are fixed, so that it can be read over any page. High contrast follows Windows.
    static Brush Tone(string role,string colour){return SystemParameters.HighContrast?Ink(role):Ink(colour);}
    static Brush CardPaper(){return Tone("Page","#FFFFFF");}
    static Brush CardInk(){return Tone("Text","#142B40");}
    static Brush CardSoft(){return Tone("Soft","#40556A");}
    static Brush CardLine(){return Tone("Line","#CBD5DF");}
    static Brush CardNow(){return Tone("Accent","#006B60");}
    static Brush CardNowPaper(){return Tone("Chosen","#E5F6F1");}
    static Brush CardStop(){return Tone("Danger","#B42339");}
    // The text size that the person chose in Windows.
    static double textScale;
    static double Sized(double size){
        if(textScale==0){textScale=1;try{using(var key=Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Accessibility")){object told=key==null?null:key.GetValue("TextScaleFactor");if(told is int)textScale=Math.Max(1,Math.Min(2.25,(int)told/100.0));}}catch(Exception){}}
        return size*textScale;
    }
    bool CardMoves {get{return quiet.IsChecked!=true && SystemParameters.ClientAreaAnimation;}}

    FrameworkElement bubbleBody;Panel bubbleAnswers;TextBlock bubbleSmall;Action aim=delegate {};
    string cardMode="",cardDrawn="",cardNow="",cardOpened="";DateTime cardNowSince;bool cardFolded,cardTight;DateTime tightSince;TextBlock cardTime;
    static TextBlock CardText(string words,double size,Brush ink,bool strong){
        var line=new TextBlock {Text=DisplayMessage(words),FontFamily=new FontFamily("Segoe UI"),FontSize=Sized(size),FontWeight=strong?FontWeights.SemiBold:FontWeights.Normal,Foreground=ink,TextWrapping=TextWrapping.Wrap,TextTrimming=TextTrimming.CharacterEllipsis,VerticalAlignment=VerticalAlignment.Center};
        AutoDirection(line);return line;
    }
    static TextBlock CardGlyph(string glyph,double size,Brush ink){return new TextBlock {Text=L(glyph),FontFamily=new FontFamily("Segoe MDL2 Assets"),FontSize=size,Foreground=ink,VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center};}
    // A button of the card never takes the focus from the program in front.
    static Button CardButton(string glyph,string words,string name,Brush ink,Brush edge,Action action){
        var frame=new FrameworkElementFactory(typeof(Border));frame.SetValue(Border.CornerRadiusProperty,new CornerRadius(12));
        frame.SetValue(Border.BackgroundProperty,new TemplateBindingExtension(Control.BackgroundProperty));frame.SetValue(Border.BorderBrushProperty,new TemplateBindingExtension(Control.BorderBrushProperty));
        frame.SetValue(Border.BorderThicknessProperty,new TemplateBindingExtension(Control.BorderThicknessProperty));frame.SetValue(Border.PaddingProperty,new TemplateBindingExtension(Control.PaddingProperty));
        var inside=new FrameworkElementFactory(typeof(ContentPresenter));inside.SetValue(FrameworkElement.HorizontalAlignmentProperty,HorizontalAlignment.Center);inside.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);frame.AppendChild(inside);
        var row=new StackPanel {Orientation=Orientation.Horizontal};
        if(glyph.Length>0)row.Children.Add(CardGlyph(glyph,18,ink));
        if(words.Length>0){var text=CardText(words,16,ink,true);text.TextWrapping=TextWrapping.NoWrap;if(glyph.Length>0)text.Margin=new Thickness(8,0,0,0);row.Children.Add(text);}
        var b=new Button {Template=new ControlTemplate(typeof(Button)){VisualTree=frame},Content=row,Focusable=false,MinWidth=44,MinHeight=44,Padding=new Thickness(words.Length>0?14:6,4,words.Length>0?14:6,4),Background=CardPaper(),BorderBrush=edge,BorderThickness=new Thickness(1.5),Margin=new Thickness(0,0,8,0),Cursor=Cursors.Hand};
        b.MouseEnter+=delegate {b.Background=CardNowPaper();};b.MouseLeave+=delegate {b.Background=CardPaper();};
        AutomationProperties.SetName(b,name);b.Click+=delegate {bubblePressed=DateTime.UtcNow;action();};return b;
    }
    static DateTime bubblePressed;
    /// <summary>Puts new content into the one card. Its width stays the same, so that nothing jumps.</summary>
    void CardShow(string mode,FrameworkElement content,string spoken){
        // The clock of an earlier message must not close the card of the work.
        if(mode!="say")dismiss.Stop();
        bool fresh=!bubble.IsOpen || cardMode!=mode;cardMode=mode;
        content.FlowDirection=(tongue==""?Tongues.FromRight:tongue=="he" || tongue=="ar")?FlowDirection.RightToLeft:FlowDirection.LeftToRight;
        var box=new Border {Width=332,Background=CardPaper(),BorderBrush=CardLine(),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(16),Padding=new Thickness(cardMode=="work" && Folded?8:16),Child=content,Effect=new System.Windows.Media.Effects.DropShadowEffect {Color=Colors.Black,BlurRadius=10,ShadowDepth=2,Opacity=.18}};
        box.MouseLeftButtonUp+=delegate {if((DateTime.UtcNow-bubblePressed).TotalSeconds>.5)Open();};
        // Windows puts a popup that is written from the right on the other side of its point, so the frame around it is not.
        var outer=new Grid {FlowDirection=FlowDirection.LeftToRight,Margin=new Thickness(CardAir)};outer.Children.Add(box);bubbleBody=outer;
        cardBox=box;AutomationProperties.SetName(box,spoken);AutomationProperties.SetHelpText(box,T("small.open"));
        outer.Measure(new Size(460,700));bubble.Placement=PlacementMode.AbsolutePoint;aim=CardAim;bubble.Child=outer;
        if(fresh && CardMoves && !SystemParameters.HighContrast)content.BeginAnimation(UIElement.OpacityProperty,new DoubleAnimation(.35,1,TimeSpan.FromMilliseconds(150)));
        CardAim();if(bubble.Child!=outer)return;badge.Visibility=bubble.IsOpen?Visibility.Collapsed:Visibility.Visible;
        if(fresh && bubble.IsOpen && cardOpened!=mode){cardOpened=mode;HostLog("card_"+mode);}
    }
    void CardGone(){cardMode=cardDrawn=cardOpened="";cardTight=false;cardPlace=0;badge.Visibility=Visibility.Visible;animationStage.Opacity=1;animationStage.IsHitTestVisible=true;}

    // ---- 1: Yak listens ----
    readonly List<ScaleTransform> heardBars=new List<ScaleTransform>();TextBlock heardText;string heardWords="";int heardTimes;
    void HeardOpen(){if(card.IsVisible || !IsVisible)return;heardWords="";heardTimes=0;cardDrawn="";DrawHeard(false);}
    void DrawHeard(bool writes){
        var all=new StackPanel();var head=new DockPanel {LastChildFill=false,MinHeight=28};
        var mark=CardGlyph("glyph.mic",22,CardNow());DockPanel.SetDock(mark,Dock.Left);head.Children.Add(mark);
        var title=CardText(T(writes?"speech.transcribing":"card.listening"),18,CardNow(),true);title.Margin=new Thickness(10,0,0,0);DockPanel.SetDock(title,Dock.Left);head.Children.Add(title);Say(title);
        heardBars.Clear();var bars=new Canvas {Width=58,Height=26,VerticalAlignment=VerticalAlignment.Center};double[] tall={8,15,22,26,18,24,14,8};
        for(int i=0;i<tall.Length;i++){var grow=new ScaleTransform(1,.2,0,13);heardBars.Add(grow);bars.Children.Add(new Line {X1=3+i*7,X2=3+i*7,Y1=13-tall[i]/2,Y2=13+tall[i]/2,Stroke=CardNow(),StrokeThickness=3,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,RenderTransform=grow});}
        if(!writes){DockPanel.SetDock(bars,Dock.Right);head.Children.Add(bars);}all.Children.Add(head);
        heardText=CardText("",18,CardInk(),true);heardText.Margin=new Thickness(0,10,0,0);heardText.MinHeight=Sized(26);all.Children.Add(heardText);
        if(!writes){
            var foot=new StackPanel {Orientation=Orientation.Horizontal,Margin=new Thickness(0,12,0,0)};
            foot.Children.Add(CardButton("glyph.stop",T("card.finish"),T("card.finish"),CardStop(),CardStop(),delegate {finishSpeaking=true;}));
            foot.Children.Add(CardButton("glyph.keyboard",T("card.type"),T("card.type"),CardSoft(),CardLine(),TypeInstead));all.Children.Add(foot);
        }
        CardShow("listen",all,T(writes?"speech.transcribing":"card.listening"));HeardSays(heardWords,writes);
    }
    // The newest two lines. Words that came again unchanged are sure; the last ones can still change and are a little paler.
    System.Threading.EventWaitHandle voiceActivity;
    System.Windows.Threading.DispatcherTimer voiceExpiry;
    void SignalVoiceActivity(){
        try{
            if(voiceActivity==null){
                voiceActivity=new System.Threading.EventWaitHandle(false,System.Threading.EventResetMode.ManualReset,"HeyYakVoiceActivity");
                voiceExpiry=new System.Windows.Threading.DispatcherTimer {Interval=TimeSpan.FromSeconds(60)};
                voiceExpiry.Tick+=delegate {voiceExpiry.Stop();voiceActivity.Reset();};
            }
            voiceActivity.Set();voiceExpiry.Stop();voiceExpiry.Start();
        }catch(System.UnauthorizedAccessException){}catch(System.Threading.WaitHandleCannotBeOpenedException){}
    }
    void HeardSays(string words,bool last){
        if(!String.IsNullOrWhiteSpace(words))SignalVoiceActivity();
        if(cardMode!="listen" || heardText==null)return;
        words=System.Text.RegularExpressions.Regex.Replace(words.Trim(),@"\s+"," ");if(words.Length>0 && !last)heardTimes++;if(last)HostLog("heard_live_"+heardTimes);
        int sure=0;if(last)sure=words.Length;else{while(sure<words.Length && sure<heardWords.Length && words[sure]==heardWords[sure])sure++;if(sure<words.Length){int space=words.LastIndexOf(' ',Math.Max(0,sure-1));sure=space<0?0:space;}}
        heardWords=words;const int room=62;int from=0;if(words.Length>room){int space=words.IndexOf(' ',words.Length-room);from=space<0?words.Length-room:space+1;}
        heardText.Text=(from>0?"…":"")+words.Substring(from);AutoDirection(heardText);
        if(sure>from && sure<words.Length){heardText.Inlines.Clear();heardText.Inlines.Add(new Run((from>0?"…":"")+words.Substring(from,sure-from)));heardText.Inlines.Add(new Run(words.Substring(sure)){Foreground=CardSoft()});}
        else if(!last && words.Length>0)heardText.Foreground=sure<=from?CardSoft():CardInk();
        if(words.Length>0)AutomationProperties.SetName(heardText,words);CardAim();
    }
    void HeardLevel(double level){
        if(cardMode!="listen")return;double size=.2+Math.Min(1,Math.Sqrt(level)*1.7)*.8;
        for(int i=0;i<heardBars.Count;i++)heardBars[i].ScaleY=Math.Max(.15,size*(i%2==0?1:.85));
    }
    // The person turns to the keyboard: what was heard so far waits in the text box and nothing is sent.
    void TypeInstead(){
        string had=heardWords;HostLog("type_instead");
        if(microphoneCancel!=null){++voiceId;openingMic=false;microphoneCancel.Cancel();microphoneCancel=null;microphoneLevel.Value=0;if(child==null)State(Mood.Rest,L("ui.review_and_send"));}
        if(input.Text.Trim().Length==0)input.Text=had;Open();input.CaretIndex=input.Text.Length;
    }

    // ---- 2: Yak works ----
    bool Folded {get{return cardFolded || cardTight;}}
    // A calculation or a time stays in one piece and is read from the left, also between Hebrew words.
    static string Whole(string said){return System.Text.RegularExpressions.Regex.Replace(said,@"\d+(?:(?:[+\-*/=:.,]| [+\-*/=\u00D7\u00F7\u2212] )\d+)+",m=>m.Value.IndexOf(' ')>=0?"\u202A"+m.Value.Replace(' ','\u00A0')+"\u202C":"\u200E"+System.Text.RegularExpressions.Regex.Replace(m.Value,@"[+\-*/=:]","\u2060$0\u2060")+"\u200E");}
    string GoalLine(){
        string said=System.Text.RegularExpressions.Regex.Replace(currentGoal.Trim(),@"\s+"," ");if(said.Length==0)return T("card.your_request");
        const int room=58;if(said.Length<=room)return Whole(said);int end=said.LastIndexOf(' ',room);return Whole(said.Substring(0,end>20?end:room))+"…";
    }
    // The plan of this request as the worker told it, and the step it is at, counted from 1. After the last one it is one more.
    List<string> planSteps=new List<string>();int planAt;TextBlock cardWords;Border cardBox;
    void ForgetPlan(){planSteps.Clear();planAt=0;}
    void TakePlan(string text,string at){
        try{
            var told=json.Deserialize<string[]>(text).Select(PlainStep).Where(x=>x.Length>0).ToList();int number;
            if(told.Count<2 || !Int32.TryParse(at,out number))return;
            planSteps=told;planAt=Math.Max(1,number);RefreshSmall();
        }catch(Exception ex){HostLog("plan_"+ex.GetType().Name);}
    }
    /// <summary>With a plan: its steps, the finished ones ticked, and what happens now under the present one. Without a plan up to two things that are done, and one that goes on now. All of it comes from the worker.</summary>
    void WorkCard(string now){
        now=PlainStep(now);bool planned=planSteps.Count>0 && child!=null;
        // No more than four rows, so that the card stays small: the last finished one, the present one and what follows.
        int planFrom=planned?Math.Max(0,Math.Min(planAt-2,planSteps.Count-4)):0,planTo=Math.Min(planSteps.Count,planFrom+4);
        var facts=planned?planSteps.Select((s,i)=>Tuple.Create(s,true)).Where((s,i)=>i>=planFrom && i<planAt-1).ToList():steps.Where(s=>s.state!=0 && !s.look).Reverse().Take(2).Reverse().Select(s=>Tuple.Create(s.state==2?String.Format(T("step.missed"),s.text):s.text,s.state==1)).ToList();
        if(!planned && facts.Count==0 && (child!=null || heard))facts.Add(Tuple.Create(T("card.received"),true));
        if(cardTight && (DateTime.UtcNow-tightSince).TotalSeconds>3)cardTight=false;
        bool talk=(Steerable || Gliding && child==null) && microphoneCancel==null,glides=Gliding;
        string drawn=String.Join("|",facts.Select(f=>f.Item1+f.Item2))+"|"+(planned?planAt+"/"+String.Join("|",planSteps):"")+"|"+Folded+talk+glides+smallSaid+GoalLine();
        bool same=cardMode=="work" && drawn==cardDrawn && bubble.Child!=null && cardWords!=null;
        // Steps can follow each other faster than anyone reads. A line stays a moment; the next look, a quarter of a second later, brings the newest.
        if(now!=cardNow && !(same && bubble.IsOpen && (DateTime.UtcNow-cardNowSince).TotalMilliseconds<300)){cardNow=now;cardNowSince=DateTime.UtcNow;}
        now=cardNow;
        double spent=(DateTime.UtcNow-cardNowSince).TotalSeconds;string time=spent>=4?Seconds(spent):"";
        // Only the words changed: they are exchanged in their place and nothing is drawn anew.
        if(same){
            string shown=DisplayMessage(now);if(cardWords.Text!=shown){cardWords.Text=shown;AutoDirection(cardWords);AutomationProperties.SetName(cardBox,GoalLine()+". "+now);}
            if(cardTime!=null && cardTime.Text!=time)cardTime.Text=time;CardAim();return;
        }
        // A button does not move away under a finger.
        if(cardMode=="work" && bubble.IsOpen && bubbleBody.IsMouseOver && Mouse.LeftButton==MouseButtonState.Pressed)return;
        cardDrawn=drawn;
        var all=new StackPanel();var row=NowRow(now,time,planned && !Folded && planAt<=planSteps.Count?planSteps[planAt-1]:"");
        if(Folded){
            var line=new DockPanel();var halt=CardButton("glyph.stop","",T("card.stop"),CardStop(),CardStop(),Stop);halt.ClickMode=ClickMode.Press;halt.Margin=new Thickness(8,0,0,0);DockPanel.SetDock(halt,Dock.Right);line.Children.Add(halt);
            if(!cardTight){var more=CardButton("glyph.history","",T("card.unfold"),CardSoft(),CardLine(),delegate {cardFolded=false;cardDrawn="";RefreshSmall();});more.Margin=new Thickness(8,0,0,0);DockPanel.SetDock(more,Dock.Right);line.Children.Add(more);}
            line.Children.Add(row);all.Children.Add(line);
        }else{
            var head=new DockPanel {Margin=new Thickness(0,0,0,6)};var fold=CardButton("glyph.down","",T("card.fold"),CardInk(),Brushes.Transparent,delegate {cardFolded=true;cardDrawn="";RefreshSmall();});fold.Margin=new Thickness(6,-8,-8,-8);DockPanel.SetDock(fold,Dock.Right);head.Children.Add(fold);
            var goal=CardText(GoalLine(),18,CardInk(),true);goal.MaxHeight=Sized(52);head.Children.Add(goal);all.Children.Add(head);
            foreach(var fact in facts)all.Children.Add(FactRow(fact.Item1,fact.Item2));
            all.Children.Add(row);
            if(planned)for(int i=planAt;i<planTo;i++)all.Children.Add(LaterRow(planSteps[i]));
            if(smallSaid.Length>0 || glides)all.Children.Add(CardText(smallSaid.Length>0?smallSaid:T("small.steer"),14,CardSoft(),false));
            var foot=new WrapPanel {Margin=new Thickness(0,12,0,-6)};
            var halt=CardButton("glyph.stop",T("card.stop"),T("card.stop"),CardStop(),CardStop(),Stop);halt.ClickMode=ClickMode.Press;foot.Children.Add(halt);
            if(glides){foot.Children.Add(CardButton("",T("word.slower"),T("word.slower"),CardNow(),CardLine(),delegate {SteerBy("glide_slower");}));foot.Children.Add(CardButton("",T("word.faster"),T("word.faster"),CardNow(),CardLine(),delegate {SteerBy("glide_faster");}));}
            if(talk)foot.Children.Add(CardButton("glyph.mic",glides?"":T("card.talk"),T("card.talk"),CardNow(),CardLine(),Listen));
            foreach(FrameworkElement one in foot.Children)one.Margin=new Thickness(0,0,8,6);all.Children.Add(foot);
        }
        CardShow("work",all,GoalLine()+". "+now);
    }
    static Grid MarkedRow(UIElement mark,TextBlock words,bool line){
        var row=new Grid {MinHeight=34};row.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(34)});row.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(1,GridUnitType.Star)});
        if(line)row.Children.Add(new Rectangle {Width=1.6,Fill=CardNow(),HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,27,0,-7),Opacity=.55});
        row.Children.Add(mark);words.Margin=new Thickness(8,5,0,5);Grid.SetColumn(words,1);row.Children.Add(words);return row;
    }
    static UIElement FactRow(string words,bool good){
        var mark=new Border {Width=22,Height=22,CornerRadius=new CornerRadius(11),Background=good?CardNow():CardStop(),HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
        if(good)mark.Child=CardGlyph("glyph.check",12,CardPaper());else mark.Child=new TextBlock {Text=L("glyph.failed"),FontWeight=FontWeights.Bold,FontSize=14,Foreground=CardPaper(),HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
        var text=CardText(words,16,CardInk(),false);text.MaxHeight=Sized(46);return MarkedRow(mark,text,true);
    }
    // A planned step that has not begun: an empty ring and quiet letters.
    static UIElement LaterRow(string words){
        var text=CardText(words,16,CardSoft(),false);text.MaxHeight=Sized(46);
        return MarkedRow(new Ellipse {Width=14,Height=14,Stroke=CardLine(),StrokeThickness=2,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center},text,false);
    }
    UIElement NowRow(string now,string time,string step){
        var ring=new Grid {Width=22,Height=22,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center,RenderTransformOrigin=new Point(.5,.5)};
        ring.Children.Add(new Ellipse {Stroke=CardLine(),StrokeThickness=3});ring.Children.Add(new System.Windows.Shapes.Path {Data=Geometry.Parse("M11,1.5 A9.5,9.5 0 0 1 20.5,11"),Stroke=CardNow(),StrokeThickness=3,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round});
        if(CardMoves){var turn=new RotateTransform();ring.RenderTransform=turn;turn.BeginAnimation(RotateTransform.AngleProperty,new DoubleAnimation(motionTime.ElapsedMilliseconds%1400*360/1400.0,motionTime.ElapsedMilliseconds%1400*360/1400.0+360,TimeSpan.FromSeconds(1.4)){RepeatBehavior=RepeatBehavior.Forever});}
        var words=CardText(now,step.Length>0?14:16,step.Length>0?CardSoft():CardInk(),step.Length==0);words.MaxHeight=Sized(46);Say(words);cardWords=words;var row=MarkedRow(ring,words,false);
        if(step.Length>0){
            row.Children.Remove(words);words.Margin=new Thickness(0,1,0,0);var main=CardText(step,16,CardInk(),true);main.MaxHeight=Sized(46);
            var both=new StackPanel {Margin=new Thickness(8,5,0,5),VerticalAlignment=VerticalAlignment.Center};both.Children.Add(main);both.Children.Add(words);Grid.SetColumn(both,1);row.Children.Add(both);
        }
        row.ColumnDefinitions.Add(new ColumnDefinition {Width=GridLength.Auto});cardTime=CardText(time,14,CardSoft(),false);cardTime.Margin=new Thickness(8,0,2,0);cardTime.TextWrapping=TextWrapping.NoWrap;Grid.SetColumn(cardTime,2);row.Children.Add(cardTime);
        return new Border {Child=row,Background=CardNowPaper(),CornerRadius=new CornerRadius(10),Padding=new Thickness(0,3,6,3),MinHeight=44};
    }

    // ---- 3: what Yak says, and how it ended ----
    void ShowBubble(string title,string text){BuildBubble(title,text,"",false);}
    void BuildBubble(string title,string text,string small,bool stays){SayCard("",title,text,small,stays);}
    /// <summary>sign: good only when the worker confirmed the result, open when something was done without proof, bad for a failure, stop, or nothing.</summary>
    void SayCard(string sign,string title,string text,string small,bool stays){
        var all=new StackPanel();cardDrawn="";
        if(title==L("app.name") || title==T("app.name"))title="";if(text.Length==0){text=title;title="";}
        var words=new StackPanel();if(title.Length>0)words.Children.Add(CardText(title,sign=="good"?22:18,sign=="bad"?CardStop():sign=="good"?CardNow():CardInk(),true));
        var main=CardText(Whole(text),text.Length<=60 && title.Length==0?18:16,CardInk(),text.Length<=60 && title.Length==0);main.MaxHeight=Sized(200);Say(main);words.Children.Add(main);
        if(sign.Length>0){
            var mark=new Border {Width=sign=="good"?36:30,Height=sign=="good"?36:30,CornerRadius=new CornerRadius(18),Background=sign=="good"?CardNow():sign=="bad"?CardStop():CardSoft(),VerticalAlignment=VerticalAlignment.Top};
            if(sign=="bad" || sign=="open")mark.Child=new TextBlock {Text=L(sign=="bad"?"glyph.failed":"glyph.unsure"),FontWeight=FontWeights.Bold,FontSize=18,Foreground=CardPaper(),HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};else mark.Child=CardGlyph(sign=="good"?"glyph.check":"glyph.stop",15,CardPaper());
            var row=new DockPanel();DockPanel.SetDock(mark,Dock.Left);row.Children.Add(mark);words.Margin=new Thickness(12,2,0,0);row.Children.Add(words);all.Children.Add(row);
        }else all.Children.Add(words);
        bubbleSmall=CardText(small,14,CardSoft(),false);bubbleSmall.Margin=new Thickness(0,6,0,0);bubbleSmall.Visibility=small.Length>0?Visibility.Visible:Visibility.Collapsed;all.Children.Add(bubbleSmall);
        bubbleAnswers=new WrapPanel {Margin=new Thickness(0,8,0,0),Visibility=Visibility.Collapsed};all.Children.Add(bubbleAnswers);
        all.Children.Add(new Rectangle {Height=1,Fill=CardLine(),Margin=new Thickness(0,12,0,8)});
        var foot=new DockPanel {LastChildFill=false};
        var talk=CardButton("glyph.mic",T("card.talk"),T("card.talk"),CardNow(),Brushes.Transparent,ListenAside);talk.Margin=new Thickness(-8,0,0,-6);DockPanel.SetDock(talk,Dock.Left);foot.Children.Add(talk);
        var type=CardButton("glyph.keyboard","",T("card.type"),CardNow(),Brushes.Transparent,Open);type.Margin=new Thickness(0,0,-8,-6);DockPanel.SetDock(type,Dock.Right);foot.Children.Add(type);all.Children.Add(foot);
        CardShow("say",all,(title.Length>0?title+". ":"")+text+" "+small);
        dismiss.Stop();dismiss.Interval=TimeSpan.FromSeconds(text.Length>120?20:9);if(!stays)dismiss.Start();
    }

    // ---- where the card stands ----
    const double CardAir=12;int cardPlace;Point actedAt;DateTime actedWhen;
    [StructLayout(LayoutKind.Sequential)] struct PixelBox {public int left,top,right,bottom;}
    [StructLayout(LayoutKind.Sequential)] struct TypingInfo {public int size,flags;public IntPtr active,focus,capture,menu,moving,caret;public PixelBox place;}
    [DllImport("user32.dll")] static extern bool GetGUIThreadInfo(uint thread,ref TypingInfo info);
    [DllImport("user32.dll",EntryPoint="MapWindowPoints")] static extern int ToScreen(IntPtr from,IntPtr to,ref PixelBox box,int points);
    [DllImport("user32.dll",CharSet=CharSet.Unicode,EntryPoint="FindWindowExW")] static extern IntPtr NextWindow(IntPtr parent,IntPtr after,string kind,string title);
    [DllImport("user32.dll",EntryPoint="IsWindowVisible")] static extern bool WindowSeen(IntPtr window);
    [DllImport("user32.dll",EntryPoint="GetWindowRect")] static extern bool WindowBox(IntPtr window,out PixelBox box);
    /// <summary>What may not be covered: the place where something is written, an open menu, and the place where Yak just acted. With a margin of 32.</summary>
    List<Rect> Guarded(){
        var found=new List<Rect>();var units=Units();
        Action<PixelBox> add=b=>{var r=new Rect(units.Transform(new Point(b.left,b.top)),units.Transform(new Point(Math.Max(b.right,b.left+1),Math.Max(b.bottom,b.top+1))));r.Inflate(32,32);found.Add(r);};
        try{
            var info=new TypingInfo {size=Marshal.SizeOf(typeof(TypingInfo))};
            if(GetGUIThreadInfo(0,ref info) && info.caret!=IntPtr.Zero && info.caret!=new System.Windows.Interop.WindowInteropHelper(this).Handle){var box=info.place;ToScreen(info.caret,IntPtr.Zero,ref box,2);add(box);}
            var menu=IntPtr.Zero;for(int i=0;i<12 && (menu=NextWindow(IntPtr.Zero,menu,"#32768",null))!=IntPtr.Zero;i++){PixelBox box;if(WindowSeen(menu) && WindowBox(menu,out box))add(box);}
        }catch(Exception ex){HostLog(ex.GetType().Name);}
        if((DateTime.UtcNow-actedWhen).TotalSeconds<5)add(new PixelBox {left=(int)actedAt.X,top=(int)actedAt.Y,right=(int)actedAt.X+1,bottom=(int)actedAt.Y+1});
        return found;
    }
    /// <summary>Yak is about to press at this place of the screen. The card moves away from it and the character fades there, so that neither covers what is pressed or looked at. No click is needed.</summary>
    void AsideFrom(string text){
        var m=System.Text.RegularExpressions.Regex.Match(text??"","\"x\":\\s*(-?\\d+)\\s*,\\s*\"y\":\\s*(-?\\d+)");
        if(!m.Success)return;
        actedAt=new Point(int.Parse(m.Groups[1].Value),int.Parse(m.Groups[2].Value));actedWhen=DateTime.UtcNow;
        if(bubble.Child!=null)CardAim();
        AsideFade();
        var again=new System.Windows.Threading.DispatcherTimer {Interval=TimeSpan.FromSeconds(5.5)};
        again.Tick+=delegate {again.Stop();AsideFade();};again.Start();
    }
    void AsideFade(){
        if(!pet.IsVisible || PresentationSource.FromVisual(animationStage)==null)return;
        var units=Units();var self=new Rect(units.Transform(stagePoint(0,0)),units.Transform(stagePoint(160,176)));
        bool covers=Guarded().Any(g=>g.IntersectsWith(self));animationStage.Opacity=covers?0:1;animationStage.IsHitTestVisible=!covers;
        if(covers)HostLog("yak_aside");
    }
    void ActedHere(){var at=Forms.Cursor.Position;actedAt=new Point(at.X,at.Y);actedWhen=DateTime.UtcNow;if(bubble.Child!=null && cardMode=="work")CardAim();}
    // Over Yak first, then beside him, then the corners of the screen. The place stays as long as nothing important lies under it.
    void CardAim(){
        if(bubbleBody==null || bubble.Child!=bubbleBody || !pet.IsVisible || PresentationSource.FromVisual(animationStage)==null)return;
        if(bubble.IsOpen && bubbleBody.IsMouseOver && Mouse.LeftButton==MouseButtonState.Pressed)return;
        bubbleBody.InvalidateMeasure();bubbleBody.Measure(new Size(460,700));double wide=bubbleBody.DesiredSize.Width,high=bubbleBody.DesiredSize.Height;
        var corner=stagePoint(80,0);var units=Units();var screen=Area(Forms.Screen.FromPoint(new System.Drawing.Point((int)corner.X,(int)corner.Y)));
        var self=new Rect(units.Transform(stagePoint(0,0)),units.Transform(stagePoint(160,176)));var guarded=Guarded();
        double middle=self.Left+self.Width/2-wide/2,over=self.Top-high+CardAir-8;
        var places=new[]{new Point(middle,over),new Point(self.Left-wide+4,self.Bottom-high),new Point(self.Right-4,self.Bottom-high),
            new Point(screen.Right-wide,screen.Top),new Point(screen.Left,screen.Top),new Point(screen.Left,screen.Bottom-high),new Point(screen.Right-wide,screen.Bottom-high)};
        Func<int,Rect> at=i=>new Rect(Math.Max(screen.Left,Math.Min(screen.Right-wide,places[i].X)),Math.Max(screen.Top,Math.Min(screen.Bottom-high,places[i].Y)),wide,high);
        Func<int,bool> free=i=>{var r=at(i);r.Inflate(-CardAir,-CardAir);var yak=self;yak.Inflate(-14,-6);return !r.IntersectsWith(yak) && !guarded.Any(g=>g.IntersectsWith(r));};
        int best=free(cardPlace)?cardPlace:Enumerable.Range(0,places.Length).Where(free).DefaultIfEmpty(-1).First();
        bool covers=guarded.Any(g=>g.IntersectsWith(self));animationStage.Opacity=covers?0:1;animationStage.IsHitTestVisible=!covers;
        if(best<0){
            // No room for the whole card: first the narrow line, then nothing. Voice and the stop shortcut stay.
            if(cardMode=="work" && !Folded){cardTight=true;tightSince=DateTime.UtcNow;cardDrawn="";WorkCard(cardNow);return;}
            if(cardMode=="work"){if(bubble.IsOpen){bubble.IsOpen=false;HostLog("card_aside");}return;}
            best=0;
        }
        if(best!=cardPlace){cardPlace=best;HostLog("card_place_"+best);}
        var spot=at(best);if(Math.Abs(bubble.HorizontalOffset-spot.X)>.5)bubble.HorizontalOffset=spot.X;if(Math.Abs(bubble.VerticalOffset-spot.Y)>.5)bubble.VerticalOffset=spot.Y;
        if(!bubble.IsOpen && IsVisible)bubble.IsOpen=true;
    }
    void FollowBubble(){if(bubble.IsOpen)Dispatcher.BeginInvoke(aim,System.Windows.Threading.DispatcherPriority.Loaded);}
    Point stagePoint(double x,double y){return animationStage.PointToScreen(new Point(x,y));}
    void Greet(){
        if(card.IsVisible || bubble.IsOpen || child!=null || speech!=null || openingMic || held || !IsVisible)return;
        greetUntil=motionTime.ElapsedMilliseconds+2400;if(mood==Mood.Rest)elapsed.Restart();ShowBubble(L("app.name"),T("bubble.ask"));Draw();
    }
}
