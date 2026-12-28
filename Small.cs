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

// While Yak works or scrolls, his window is small, so that the page under it stays free. Writing, talking and stopping stay in reach the whole time.
sealed partial class Yak {
    static readonly string GlideName="Local\\HeyYakGlide-"+Guid.NewGuid().ToString("N");
    readonly EventWaitHandle glideOn=new EventWaitHandle(false,EventResetMode.ManualReset,GlideName+"-on");
    readonly EventWaitHandle glideFaster=new EventWaitHandle(false,EventResetMode.AutoReset,GlideName+"-faster");
    readonly EventWaitHandle glideSlower=new EventWaitHandle(false,EventResetMode.AutoReset,GlideName+"-slower");
    readonly EventWaitHandle glideHalt=new EventWaitHandle(false,EventResetMode.AutoReset,GlideName+"-halt");
    readonly DispatcherTimer glideWatch=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(250)};
    readonly TextBlock smallNow=Words("",17,InkMain,true),smallMore=Words("",15,InkSoft);
    Button smallCard;StackPanel headBox;
    bool small,fullAsked,wasGliding,chatRunning;string smallAnswer="",smallSaid="";
    bool Gliding {get{return glideOn.WaitOne(0);}}
    // A new message can come while Yak works: it steers the scrolling or replaces the task.
    bool Steerable {get{return child!=null && chatRunning && !cooperativeStopping && !openingMic && speech==null && mood!=Mood.Ask && reviewToken==null;}}

    void BuildSmall(StackPanel top){
        headBox=top;var words=new StackPanel();smallMore.MaxHeight=88;smallMore.TextTrimming=TextTrimming.CharacterEllipsis;smallMore.Margin=new Thickness(0,4,0,0);
        Say(smallNow);words.Children.Add(smallNow);words.Children.Add(smallMore);
        smallCard=new ShownButton {Visibility=Visibility.Collapsed,HorizontalContentAlignment=HorizontalAlignment.Stretch,Margin=new Thickness(16,14,16,4)};Dress(smallCard,Role.Quiet);smallCard.Background=Ink("Page");smallCard.FontWeight=FontWeights.Normal;
        smallCard.Padding=new Thickness(18,12,18,14);smallCard.Content=words;smallCard.ToolTip=L("small.open");
        smallCard.Click+=delegate {fullAsked=true;RefreshSmall();};DockPanel.SetDock(smallCard,Dock.Top);shellView.Children.Add(smallCard);
        glideWatch.Tick+=delegate {
            // A worker that ended cannot say that its scrolling ended too.
            if(child==null && (warmCore==null || warmCore.HasExited))glideOn.Reset();
            bool now=Gliding;if(now!=wasGliding && stop!=null){wasGliding=now;if(!now)smallSaid="";stop.IsEnabled=now || child!=null || speech!=null || openingMic || managedStarting || terminalActive;}
            if(now || small || child!=null)RefreshSmall();
        };
        glideWatch.Start();Closed+=delegate {glideWatch.Stop();};
    }
    void RefreshSmall(){
        if(smallCard==null)return;
        bool on=(child!=null && chatRunning && desktopPresentation || Gliding) && mood!=Mood.Ask && reviewToken==null && !fullAsked && sheetName.Length==0 && toolPage.Visibility!=Visibility.Visible;
        if(on){
            string now=microphoneCancel!=null?L("ui.listening"):child!=null && live!=null?liveTitle.Text:L("small.scrolling");
            string more=smallSaid.Length>0?smallSaid:child!=null && live!=null?liveWhere.Text:smallAnswer;
            if(smallNow.Text!=now)smallNow.Text=now;if(more.Length>420)more=more.Substring(0,420)+"…";if(smallMore.Text!=more)smallMore.Text=more;
            smallMore.Visibility=more.Length>0?Visibility.Visible:Visibility.Collapsed;
            System.Windows.Automation.AutomationProperties.SetName(smallCard,now+". "+more+" "+L("small.open"));
        }
        if(on==small)return;
        small=on;smallCard.Visibility=on?Visibility.Visible:Visibility.Collapsed;headBox.Visibility=pages.Visibility=on?Visibility.Collapsed:Visibility.Visible;
        Anchor();if(!on)feed.ScrollToEnd();
    }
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
            (word=="glide_faster"?glideFaster:word=="glide_slower"?glideSlower:glideHalt).Set();
            HostLog("steer_"+word);smallSaid=L(word=="glide_stop"?"instant.glide_stopped":"instant."+word);input.Clear();RefreshSmall();return true;
        }
        if(child==null)return false;
        if(!Steerable || text.Trim().Length==0)return true;
        if(word=="glide_stop"){input.Clear();Stop();return true;}
        HostLog("steer_new");Replace(text);return true;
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
