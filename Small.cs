// User-facing text must use translation keys only, including English. Edit language resources first.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Forms=System.Windows.Forms;

// While Yak works or scrolls, his window folds away and a bubble tells what he does, so that the page stays free. Writing, talking and stopping stay in reach the whole time.
sealed partial class Yak {
    static readonly string GlideName="Local\\HeyYakGlide-"+Guid.NewGuid().ToString("N");
    readonly EventWaitHandle glideOn=new EventWaitHandle(false,EventResetMode.ManualReset,GlideName+"-on");
    readonly EventWaitHandle glideFaster=new EventWaitHandle(false,EventResetMode.AutoReset,GlideName+"-faster");
    readonly EventWaitHandle glideSlower=new EventWaitHandle(false,EventResetMode.AutoReset,GlideName+"-slower");
    readonly EventWaitHandle glideHalt=new EventWaitHandle(false,EventResetMode.AutoReset,GlideName+"-halt");
    readonly DispatcherTimer glideWatch=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(250)};
    Button compactTalk,compactSlower,compactFaster;Action<bool> rateNow;
    bool small,fullAsked,wasGliding,chatRunning,cardWas,acted,byVoice;string smallAnswer="",smallSaid="";
    bool Gliding {get{return glideOn.WaitOne(0);}}
    // A new message can come while Yak works: it steers the scrolling or replaces the task.
    bool Steerable {get{return child!=null && chatRunning && !cooperativeStopping && !openingMic && speech==null && mood!=Mood.Ask && reviewToken==null;}}

    void BuildSmall(){
        glideWatch.Tick+=delegate {
            // A worker that ended cannot say that its scrolling ended too.
            if(child==null && (warmCore==null || warmCore.HasExited))glideOn.Reset();
            bool now=Gliding;if(now!=wasGliding && stop!=null){wasGliding=now;if(!now)smallSaid="";stop.IsEnabled=now || child!=null || speech!=null || openingMic || managedStarting || terminalActive;}
            if(now)glidedAt=DateTime.UtcNow;FeelTick();HeardTick();EarTick();MouthTick();TrailTick();
            if(now || small || child!=null)RefreshSmall();
        };
        heard.Closed+=delegate {if(bubble.IsOpen)aim();};BuildFeelings();glideWatch.Start();Closed+=delegate {glideWatch.Stop();heard.IsOpen=false;trail.IsOpen=false;};microphoneLevel.ValueChanged+=delegate {HeardLevel(microphoneLevel.Value);};
    }
    // From the moment of the request the chat folds away and everything is told in the bubble over Yak: what he does, where, and what he is busy with.
    void RefreshSmall(){
        if(compactTalk==null)return;
        bool on=(child!=null && chatRunning || Gliding || byVoice && openingMic) && mood!=Mood.Ask && reviewToken==null && !fullAsked && IsVisible && sheetName.Length==0 && toolPage.Visibility!=Visibility.Visible;
        if(on){
            if(!small){cardWas=card.IsVisible && !byVoice;card.Visibility=Visibility.Collapsed;}
            acted|=desktopPresentation || Gliding || steps.Count>0;
            string now=microphoneCancel!=null?T(mood==Mood.Think?"speech.transcribing":"ui.listening"):child!=null && live!=null?liveTitle.Text:T("small.scrolling");
            string more=smallSaid.Length>0?smallSaid:child!=null && live!=null?liveWhere.Text:Gliding?T("small.steer"):"";
            string fun=child!=null && busySays.Length>0 && (mood==Mood.Think || mood==Mood.Work)?T(busySays):"";
            double spent=(DateTime.UtcNow-taskStart).TotalSeconds;if(child!=null && spent>=5)fun+=(fun.Length>0?" · ":"")+Seconds(spent);
            if(!small || !bubble.IsOpen)BuildBubble(now,more,fun,true);else if(BubbleWords(now,more,fun)){bubbleBody.UpdateLayout();aim();}
        }
        foreach(var one in new[]{compactSlower,compactFaster})one.Visibility=on && Gliding?Visibility.Visible:Visibility.Collapsed;
        compactTalk.Visibility=small && on && (Steerable || Gliding && child==null) && microphoneCancel==null?Visibility.Visible:Visibility.Collapsed;badgeText.Visibility=on?Visibility.Collapsed:Visibility.Visible;
        if(on==small)return;
        small=on;
        if(!on){
            bubble.IsOpen=false;
            // An answer in words alone belongs to the conversation. After an action the page stays free and the bubble tells how it ended.
            if(fullAsked || mood==Mood.Ask || reviewToken!=null || child==null && cardWas && !acted)card.Visibility=Visibility.Visible;
            else if(child==null && IsVisible)EndBubble();
        }
        Anchor();if(card.IsVisible)feed.ScrollToEnd();
    }
    void EndBubble(){
        string said=smallAnswer.Length>0?smallAnswer:status.Text;if(said.Length==0)return;
        string brief=Brief(said),more=brief.Length<said.Trim().Length?T("small.more"):"";
        BuildBubble(T(mood==Mood.Sigh?"end.failed":mood==Mood.Halt?"end.stopped":"app.name"),brief,more,false);
        if(rateNow==null)return;
        var rate=rateNow;dismiss.Interval=TimeSpan.FromSeconds(30);bubbleSmall.Text=(more.Length>0?more+"\n":"")+T("rate.question");bubbleSmall.Visibility=Visibility.Visible;AutoDirection(bubbleSmall);bubbleAnswers.Visibility=Visibility.Visible;
        foreach(bool good in new[]{true,false}){
            bool worked=good;var b=Press(bubbleAnswers,good?"rate.worked":"rate.failed",Role.Soft,delegate {
                rate(worked);bubbleAnswers.Visibility=Visibility.Collapsed;bubbleSmall.Text=T(worked?"rate.saving":"small.tell_why");dismiss.Stop();dismiss.Interval=TimeSpan.FromSeconds(worked?3:12);dismiss.Start();
            });
            ((TextBlock)b.Content).Text=T(good?"rate.yes":"rate.no");b.MinWidth=72;b.MinHeight=38;b.Margin=new Thickness(0,0,10,0);b.PreviewMouseLeftButtonUp+=delegate {bubblePressed=DateTime.UtcNow;};
        }
        bubbleBody.UpdateLayout();aim();dismiss.Stop();dismiss.Start();
    }
    // The bubble holds the beginning of an answer, up to the end of a sentence. The whole answer waits in the chat.
    static string Brief(string said){
        string all=System.Text.RegularExpressions.Regex.Replace(said.Trim(),@"\s+"," ");const int room=150;if(all.Length<=room)return all;
        int end=0;foreach(System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(all,@"(?<!\d)[.!?](?=\s)"))if(m.Index<room)end=m.Index+1;
        if(end>=40)return all.Substring(0,end);
        end=all.LastIndexOf(' ',room);return all.Substring(0,end>40?end:room)+"…";
    }
    // Speaking needs no window: the page and the program in front stay as they are, and the bubble shows what was heard and what Yak does. Only a click opens the chat.
    void ListenAside(){
        if(showingSetup || !mic.IsEnabled || microphoneCancel!=null)return;
        MarkActive();resting=false;unread=null;
        if(child==null){byVoice=true;fullAsked=false;smallAnswer=smallSaid="";rateNow=null;ShowTools(false);card.Visibility=Visibility.Collapsed;}
        if(!IsVisible){bool takes=ShowActivated;ShowActivated=false;Show();ShowActivated=takes;}
        HostLog("listen_aside");Listen();
    }
    // ---- the bubble of the person: what Yak hears, while it is being said ----
    readonly System.Windows.Controls.Primitives.Popup heard=new System.Windows.Controls.Primitives.Popup {AllowsTransparency=true,Placement=System.Windows.Controls.Primitives.PlacementMode.AbsolutePoint};
    TextBlock heardText;StackPanel heardBody;System.Windows.Shapes.Path heardTail;readonly List<ScaleTransform> heardBars=new List<ScaleTransform>();DateTime heardAt;int heardTimes;
    void HeardOpen(){
        if(card.IsVisible || !IsVisible)return;
        heardBars.Clear();heardTimes=0;heardAt=DateTime.UtcNow;
        var bars=new Canvas {Width=34,Height=24,Margin=new Thickness(10,0,0,0),VerticalAlignment=VerticalAlignment.Center};
        double[] tall={10,17,24,17,10};
        for(int i=0;i<tall.Length;i++){
            var grow=new ScaleTransform(1,.25,0,12);heardBars.Add(grow);
            bars.Children.Add(new System.Windows.Shapes.Line {X1=3+i*7,X2=3+i*7,Y1=12-tall[i]/2,Y2=12+tall[i]/2,Stroke=Ink("Flag"),StrokeThickness=3.4,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,RenderTransform=grow});
        }
        var name=new TextBlock {Text=L("chat.you"),FontSize=14,FontWeight=FontWeights.SemiBold,Foreground=Ink("Night"),Opacity=.7,VerticalAlignment=VerticalAlignment.Center};
        var top=new StackPanel {Orientation=Orientation.Horizontal,Children={name,bars}};
        heardText=new TextBlock {FontSize=17,Foreground=Ink("Night"),TextWrapping=TextWrapping.Wrap,MaxWidth=270,Margin=new Thickness(0,3,0,0),Visibility=Visibility.Collapsed};
        var box=new Border {Background=Ink("OnNight"),BorderBrush=Ink("Flag"),BorderThickness=new Thickness(1.6),CornerRadius=new CornerRadius(22),Padding=new Thickness(16,8,16,10),Child=new StackPanel {Children={top,heardText}}};
        heardTail=new System.Windows.Shapes.Path {Data=Geometry.Parse("M0,0 L4,14 20,0"),Fill=Ink("OnNight"),Stroke=Ink("Flag"),StrokeThickness=1.6,StrokeLineJoin=PenLineJoin.Round,HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(26,-1.8,0,0)};
        heardTail.Visibility=Visibility.Collapsed;heardHigh=0;heardBody=new StackPanel {Children={box,heardTail},Margin=new Thickness(12,8,12,4),Cursor=System.Windows.Input.Cursors.Hand,Effect=new System.Windows.Media.Effects.DropShadowEffect {BlurRadius=12,ShadowDepth=2,Opacity=.35}};
        heardBody.MouseLeftButtonUp+=delegate {Open();};System.Windows.Automation.AutomationProperties.SetName(heardBody,L("chat.you"));
        heard.Child=heardBody;HeardAim();heard.IsOpen=true;if(bubble.IsOpen)aim();
    }
    // Over Yak and under what he says, so that all bubbles stand in one column and nothing beside him is covered.
    double heardHigh;
    void HeardAim(){
        if(heardBody==null || PresentationSource.FromVisual(animationStage)==null)return;
        heardBody.Measure(new Size(360,400));var units=Units();var corner=stagePoint(80,0);var screen=Area(Forms.Screen.FromPoint(new System.Drawing.Point((int)corner.X,(int)corner.Y)));
        double wide=heardBody.DesiredSize.Width,high=heardBody.DesiredSize.Height,at=units.Transform(stagePoint(80,0)).X;
        heard.HorizontalOffset=Math.Max(screen.Left,Math.Min(screen.Right-wide,at-wide/2));heard.VerticalOffset=Math.Max(screen.Top,units.Transform(corner).Y-high+6);
        if(Math.Abs(heardHigh-high)>.5){heardHigh=high;if(bubble.IsOpen)aim();}
    }
    void HeardSays(string words,bool last){
        if(!heard.IsOpen)return;
        words=System.Text.RegularExpressions.Regex.Replace(words.Trim(),@"\s+"," ");heardAt=DateTime.UtcNow;
        if(last)HostLog("heard_live_"+heardTimes);else heardTimes++;
        if(words.Length==0){if(last)heard.IsOpen=false;return;}
        // While the person speaks the newest words matter most; a long request loses its beginning here, never in the chat.
        const int room=170;if(words.Length>room){int cut=words.IndexOf(' ',words.Length-room);words="…"+words.Substring(cut<0?words.Length-room:cut+1);}
        heardText.Text=words;heardText.Visibility=Visibility.Visible;AutoDirection(heardText);heardText.Opacity=last?1:.8;
        System.Windows.Automation.AutomationProperties.SetName(heardBody,L("chat.you")+": "+words);
        if(last)HeardLevel(0);HeardAim();
    }
    void HeardLevel(double level){
        if(!heard.IsOpen)return;double size=.2+Math.Min(1,Math.Sqrt(level)*1.7)*.8;
        for(int i=0;i<heardBars.Count;i++)heardBars[i].ScaleY=Math.Max(.2,size*(i%2==0?1:.85));
    }
    // The words stay beside the answer to them, like in a conversation, and go away together with it.
    void HeardTick(){
        if(!heard.IsOpen)return;
        if(!IsVisible || card.IsVisible || microphoneCancel==null && !openingMic && child==null && !bubble.IsOpen && (DateTime.UtcNow-heardAt).TotalSeconds>2)heard.IsOpen=false;else HeardAim();
    }
    DateTime bubblePressed,glidedAt;
    // The words for the scrolling are known here as well, so that they work at once, also while a model thinks.
    static string SteerWord(string text){
        string said=text.Trim().TrimEnd('.','!','?',',').Trim().ToLowerInvariant();
        foreach(var key in new[]{"glide_faster","glide_slower","glide_stop"})foreach(var language in new[]{"he","en","ru"}){
            object found;if(Spoken.TryGetValue("instant_words."+language+"."+key,out found) && ((object[])found).Any(x=>(string)x==said))return key;
        }
        return "";
    }
    /// <summary>Returns true when the message was dealt with here.</summary>
    bool Steer(){
        string text=input.Text,word=SteerWord(text);
        if(Gliding && word.Length>0){
            input.Clear();SteerBy(word);return true;
        }
        // "Faster" just after the end of the page is still about the scrolling, not a wish for later.
        if(child==null && word.Length>0 && (DateTime.UtcNow-glidedAt).TotalMinutes<2){input.Clear();smallAnswer=L("small.scroll_over");fullAsked=false;BuildBubble(L("app.name"),smallAnswer,"",false);HostLog("steer_late");return true;}
        if(child==null)return false;
        if(!Steerable || text.Trim().Length==0)return true;
        if(word=="glide_stop"){input.Clear();Stop();return true;}
        HostLog("steer_new");Replace(text);return true;
    }
    void SteerBy(string word){
        if(!Gliding)return;
        (word=="glide_faster"?glideFaster:word=="glide_slower"?glideSlower:glideHalt).Set();
        HostLog("steer_"+word);smallSaid=T(word=="glide_stop"?"instant.glide_stopped":"instant."+word);RefreshSmall();
    }
    async void Replace(string text){
        input.Clear();StopWithReason(Mood.Halt,L("small.replaced"));
        for(int i=0;i<60 && (child!=null || cooperativeStopping);i++)await Task.Delay(100);
        if(child!=null){input.Text=text;return;}
        input.Text=text;Execute("chat");
    }
    // The person turned to Yak: what their screen shows is read now, before the request. Nothing is read while they work without him.
    DateTime lookedAt;
    void EarlyLook(){
        if(child!=null || (DateTime.UtcNow-lookedAt).TotalSeconds<(input.Text.Length>0?8:1.5))return;
        EnsureCore();if(!SendLook())return;
        lookedAt=DateTime.UtcNow;HostLog("early_look");
    }
    void EnsureCore(){
        if(child!=null || warmCore!=null && !warmCore.HasExited || showingSetup || loading || model.Text.Trim().Length==0)return;
        var python=PythonPath();if(!System.IO.Path.IsPathRooted(python) || !System.IO.File.Exists(python) || !String.Equals(System.IO.Path.GetFileName(python),"python.exe",StringComparison.OrdinalIgnoreCase))return;
        var p=NewCore(python);
        try{p.Start();warmCore=p;warmPython=python;HostLog("core_ready_early");}catch(Exception ex){HostLog(ex.GetType().Name);p.Dispose();}
    }
}
