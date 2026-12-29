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
    bool small,fullAsked,wasGliding,chatRunning,cardWas,acted,byVoice,endSure,endAsks;string smallAnswer="",smallSaid="";
    bool Gliding {get{return glideOn.WaitOne(0);}}
    // A new message can come while Yak works: it steers the scrolling or replaces the task.
    bool Steerable {get{return child!=null && chatRunning && !cooperativeStopping && !openingMic && speech==null && mood!=Mood.Ask && reviewToken==null;}}

    void BuildSmall(){
        var beat=System.Diagnostics.Stopwatch.StartNew();
        glideWatch.Tick+=delegate {
            // When the window itself stood still, the log says for how long. Otherwise nobody can tell a slow answer from a stuck window.
            if(beat.ElapsedMilliseconds>1500)HostLog("window_stood_"+beat.ElapsedMilliseconds+"ms");beat.Restart();
            // A worker that ended cannot say that its scrolling ended too.
            if(child==null && (warmCore==null || warmCore.HasExited))glideOn.Reset();
            bool now=Gliding;if(now!=wasGliding && stop!=null){wasGliding=now;if(!now)smallSaid="";stop.IsEnabled=now || child!=null || speech!=null || openingMic || managedStarting || terminalActive;}
            if(now)glidedAt=DateTime.UtcNow;FeelTick();EarTick();MouthTick();
            if(now || small || child!=null)RefreshSmall();
        };
        bubble.Closed+=delegate {if(!small)CardGone();};BuildFeelings();glideWatch.Start();Closed+=delegate {glideWatch.Stop();};microphoneLevel.ValueChanged+=delegate {HeardLevel(microphoneLevel.Value);};
    }
    // The request was taken but its worker does not run yet. The bubble says so before anything else is prepared.
    bool heard,handing;
    void Heard(string text){
        HostLog("request_heard");heard=true;fullAsked=acted=false;smallAnswer=smallSaid="";rateNow=null;steps.Clear();ForgetPlan();
        Tongue(text);if(answerLanguage.SelectedIndex>0)tongue=speechLanguages[answerLanguage.SelectedIndex-1];
        currentGoal=text;status.Text="";dismiss.Stop();RefreshSmall();
    }
    void NotTaken(){if(!heard)return;heard=false;currentGoal="";RefreshSmall();}
    // From the moment of the request the chat folds away and everything is told in the bubble over Yak: what he does, where, and what he is busy with.
    void RefreshSmall(){
        if(compactTalk==null || handing)return;
        bool on=(heard || child!=null && chatRunning || Gliding || byVoice && openingMic) && mood!=Mood.Ask && reviewToken==null && !fullAsked && IsVisible && sheetName.Length==0 && toolPage.Visibility!=Visibility.Visible;
        if(on){
            if(!small){cardWas=card.IsVisible && !byVoice;card.Visibility=Visibility.Collapsed;}
            acted|=desktopPresentation || Gliding || steps.Count>0;
            if(microphoneCancel!=null && !card.IsVisible){bool writes=mood==Mood.Think;string drawn=writes?"writes":"hears";if(cardMode!="listen" || cardDrawn!=drawn){if(cardMode!="listen")heardWords="";DrawHeard(writes);cardDrawn=drawn;}else CardAim();}
            else WorkCard(child!=null && live!=null?liveTitle.Text+(liveWhere.Text.Length>0?" · "+liveWhere.Text:""):T(heard || child!=null?"live.preparing":"small.scrolling"));
        }
        if(on==small)return;
        small=on;
        if(!on){
            // The same card changes its words, so that the answer does not blink.
            bool tells=!(fullAsked || mood==Mood.Ask || reviewToken!=null || child==null && cardWas && !acted) && child==null && IsVisible && (smallAnswer.Length>0 || status.Text.Length>0);
            cardTight=false;if(!tells)bubble.IsOpen=false;
            // An answer in words alone belongs to the conversation. After an action the page stays free and the bubble tells how it ended.
            if(fullAsked || mood==Mood.Ask || reviewToken!=null || child==null && cardWas && !acted)card.Visibility=Visibility.Visible;
            else if(tells)EndBubble();
        }
        Anchor();if(card.IsVisible)feed.ScrollToEnd();
    }
    string DoneKey(){return acted && !endSure?"end.unsure":"desktop.done";}
    void EndBubble(){
        string said=smallAnswer.Length>0?smallAnswer:status.Text;if(said.Length==0)return;
        string heading=T("end.stopped")+". ";if(mood==Mood.Halt && said.StartsWith(heading,StringComparison.Ordinal))said=said.Substring(heading.Length); // The heading says it already.
        said=PlainWords(said);string brief=Brief(said),more=brief.Length<said.Trim().Length?T("small.more"):"";
        // "Done" needs a result that the worker confirmed. Words alone are no proof, and what was done without proof says so.
        bool bad=mood==Mood.Sigh,sure=mood==Mood.Happy && endSure,open=mood==Mood.Happy && acted && !endSure;
        SayCard(bad?"bad":mood==Mood.Halt?"stop":sure?"good":open?"open":"",bad?T("end.failed"):mood==Mood.Halt?T("end.stopped"):sure?T("end.done"):open && !endAsks?T("end.unsure"):"",brief,more,bad);
        if(rateNow==null)return;
        var rate=rateNow;dismiss.Interval=TimeSpan.FromSeconds(sure?brief.Length>120?20:12:30);bubbleSmall.Text=(more.Length>0?more+"\n":"")+T("rate.question");bubbleSmall.Visibility=Visibility.Visible;bubbleAnswers.Visibility=Visibility.Visible;
        foreach(bool good in new[]{true,false}){
            bool worked=good;string word=T(good?"rate.yes":"rate.no");
            var b=CardButton("",word,T("rate.question")+" "+word,CardInk(),CardLine(),delegate {
                rate(worked);bubbleAnswers.Visibility=Visibility.Collapsed;bubbleSmall.Text=T(worked?"rate.saving":"small.tell_why");dismiss.Stop();dismiss.Interval=TimeSpan.FromSeconds(worked?3:12);dismiss.Start();aim();
            });b.MinWidth=72;bubbleAnswers.Children.Add(b);
        }
        aim();dismiss.Stop();if(!bad)dismiss.Start();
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
    DateTime glidedAt;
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
        for(int i=0;i<240 && (child!=null || cooperativeStopping);i++)await Task.Delay(25);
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
