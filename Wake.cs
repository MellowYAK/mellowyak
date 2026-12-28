// User-facing text must use translation keys only, including English. Edit language resources first.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Speech.Recognition;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Forms=System.Windows.Forms;

// "Hey Yak": a small recogniser of Windows that knows only this call. It works on this computer alone, keeps no sound and tells nobody what else it heard.
sealed partial class Yak {
    readonly CheckBox wakeWord=Option("chat.wake");
    SpeechRecognitionEngine listener;
    // Every start and stop has a number, so that a recogniser that opened too late is put away instead of listening unseen.
    int wakeTurn,wakeFails;bool wakeStarting,wakeSpoke,wakeLocked,wakeMissing,wakeChecking;
    DateTime wakeNext,wakeSince,wakeChecked;string wakeDevices;TimeSpan wakeHeardUntil;
    const double WakeSure=.7;
    static readonly int[] WakePauses={2,5,15,60};
    string WakeFlag {get{return Path.Combine(home,"wake-on.flag");}}

    // ---- the switch: it stays as the person left it ----
    void SetWake(bool on){
        try{Directory.CreateDirectory(home);if(on)File.WriteAllText(WakeFlag,"1");else File.Delete(WakeFlag);}
        catch(Exception ex){HostLog(ex.GetType().Name);status.Text=L("ui.cannot_save_preferences");}
        wakeWord.IsChecked=on;wakeFails=0;wakeMissing=false;wakeNext=DateTime.MinValue;HostLog(on?"wake_on":"wake_off");
        if(on)Presence();else StopWake();
        ShowWake();
    }
    void StopWake(){
        ++wakeTurn;wakeStarting=false;var old=listener;listener=null;
        if(old!=null){PutAway(old);ShowWake();}
    }
    // Closing the recogniser can take a moment. The window does not wait for it, and what it still hears is dropped.
    static void PutAway(SpeechRecognitionEngine old){
        Task.Run(delegate {try{old.RecognizeAsyncCancel();}catch(Exception){}try{old.Dispose();}catch(Exception){}});
    }
    // Called when Yak begins to speak, so that he never hears himself.
    void WakeHush(){wakeSpoke=true;StopWake();}

    // ---- once a second: listen when nothing else needs the microphone ----
    void WakeTick(bool idle){
        bool wanted=wakeWord.IsChecked==true,free=idle && mic!=null && mic.IsEnabled && microphoneCancel==null && !wakeLocked && (voiceTune==null || voiceTune.IsEnabled);
        if(speakingNow)wakeSpoke=true;
        if(!wanted || !free){StopWake();return;}
        // The end of a sentence still sounds in the room, so one quiet round goes by first.
        if(wakeSpoke){wakeSpoke=false;return;}
        WatchWake();
        if(listener==null && !wakeStarting && DateTime.UtcNow>=wakeNext)StartWake();
    }
    async void StartWake(){
        wakeStarting=true;int turn=++wakeTurn;
        var info=voice.SelectedItem as RecognizerInfo;string chosen=info==null?"":info.Id,phrase=L("chat.wakePhrase");var near=L("chat.wakeNear").Split(';');
        SpeechRecognitionEngine made=null;Exception wrong=null;
        try{made=await Task.Run(()=>OpenWake(chosen,phrase,near));}catch(Exception ex){wrong=ex;}
        if(turn!=wakeTurn){if(made!=null)PutAway(made);return;}
        wakeStarting=false;
        if(wrong!=null){WakeFailed(wrong.GetType().Name);return;}
        if(made==null){NoWake();return;}
        listener=made;wakeMissing=false;wakeSince=wakeChecked=DateTime.UtcNow;wakeHeardUntil=TimeSpan.Zero;HostLog("wake_listens_"+made.RecognizerInfo.Culture.Name);ShowWake();
    }
    /// <summary>The recognisers that can hear the call, best first. The language of the dictation plays no part. The call is written in Latin letters, so only languages that read those can sound it out.</summary>
    static List<RecognizerInfo> WakeRecognizers(string chosen){
        var able=new[]{"en","de","fr","es"};
        return SpeechRecognitionEngine.InstalledRecognizers().Where(x=>able.Contains(x.Culture.TwoLetterISOLanguageName))
            .OrderBy(x=>Array.IndexOf(able,x.Culture.TwoLetterISOLanguageName)).ThenBy(x=>x.Id==chosen?0:1).ThenBy(x=>x.Culture.Name=="en-US"?0:1).ToList();
    }
    static SpeechRecognitionEngine WakeEngine(string chosen,string phrase,string[] near){
        foreach(var info in WakeRecognizers(chosen)){
            SpeechRecognitionEngine made=null;
            try{
                made=new SpeechRecognitionEngine(info);
                // Calls that sound alike get their own place, so that they are not taken for this one.
                foreach(var words in new[]{phrase}.Concat(near)){
                    var call=new GrammarBuilder {Culture=info.Culture};call.Append(words);made.LoadGrammar(new Grammar(call){Name=words});
                }
                // Without a place for everything else, any sound in the room is taken for the call, and sure of it. Other speech goes there and is dropped.
                try{made.LoadGrammar(new DictationGrammar(){Name="other speech"});}catch(Exception){}
                return made;
            }catch(Exception){if(made!=null)made.Dispose();}
        }
        return null;
    }
    SpeechRecognitionEngine OpenWake(string chosen,string phrase,string[] near){
        var made=WakeEngine(chosen,phrase,near);if(made==null)return null;
        try{
            made.SpeechRecognized+=delegate(object sender,SpeechRecognizedEventArgs e){
                if(e.Result.Grammar==null || e.Result.Grammar.Name!=phrase)return;
                double sure=e.Result.Confidence;Dispatcher.BeginInvoke(new Action(()=>WakeHeard(made,sure)));
            };
            made.RecognizeCompleted+=delegate(object sender,RecognizeCompletedEventArgs e){
                string why=e.Error==null?"ended":e.Error.GetType().Name;
                Dispatcher.BeginInvoke(new Action(delegate {if(listener==made)WakeFailed(why);}));
            };
            made.SetInputToDefaultAudioDevice();made.RecognizeAsync(RecognizeMode.Multiple);return made;
        }catch(Exception){made.Dispose();throw;}
    }
    // The log says when a call came, how sure it was and why it was not taken. Other words never get there.
    void WakeHeard(SpeechRecognitionEngine from,double sure){
        string score="_"+sure.ToString("0.00",CultureInfo.InvariantCulture);
        if(sure<WakeSure){if(sure>=.5)HostLog("wake_dropped_unsure"+score);return;}
        string why=speakingNow || wakeSpoke?"speaking":showingSetup?"setup":child!=null || !mic.IsEnabled || microphoneCancel!=null?"busy":listener!=from?"late":"";
        if(why.Length>0){HostLog("wake_dropped_"+why+score);return;}
        HostLog("wake_heard"+score);StopWake();ListenAside();
    }

    // ---- coming back by itself ----
    void WakeFailed(string why){
        StopWake();int pause=WakePauses[Math.Min(wakeFails,WakePauses.Length-1)];++wakeFails;
        wakeNext=DateTime.UtcNow.AddSeconds(pause);HostLog("wake_lost_"+why+"_again_in_"+pause);ShowWake();
    }
    void WakeAnew(string why,int seconds){
        HostLog("wake_"+why);StopWake();wakeFails=0;wakeNext=DateTime.UtcNow.AddSeconds(seconds);
    }
    // A microphone that was pulled out does not always report it. Its name leaves the list, or the time of the sound stands still.
    async void WatchWake(){
        if(wakeChecking || (DateTime.UtcNow-wakeChecked).TotalSeconds<5)return;
        wakeChecking=true;wakeChecked=DateTime.UtcNow;var now=listener;
        if(now!=null && (DateTime.UtcNow-wakeSince).TotalSeconds>30)wakeFails=0;
        string devices=null;var until=TimeSpan.Zero;
        try{await Task.Run(delegate {devices=String.Join("|",MicrophoneCapture.Devices().Select(x=>x.Name));if(now!=null)until=now.AudioPosition;});}
        catch(Exception){}finally{wakeChecking=false;}
        if(wakeWord.IsChecked!=true)return;
        if(devices!=null){
            bool changed=wakeDevices!=null && wakeDevices!=devices;wakeDevices=devices;
            if(changed){WakeAnew("microphone_changed",2);return;}
        }
        if(now==null || listener!=now)return;
        if(until==wakeHeardUntil)WakeFailed("silent");else wakeHeardUntil=until;
    }
    void WakePower(object sender,Microsoft.Win32.PowerModeChangedEventArgs e){
        var mode=e.Mode;if(mode==Microsoft.Win32.PowerModes.StatusChange)return;
        Dispatcher.BeginInvoke(new Action(()=>WakeAnew(mode==Microsoft.Win32.PowerModes.Resume?"after_sleep":"before_sleep",3)));
    }
    // Behind the lock screen anybody could call, so Yak hears nobody there.
    void WakeSession(object sender,Microsoft.Win32.SessionSwitchEventArgs e){
        bool shut=e.Reason==Microsoft.Win32.SessionSwitchReason.SessionLock,open=e.Reason==Microsoft.Win32.SessionSwitchReason.SessionUnlock;if(!shut && !open)return;
        Dispatcher.BeginInvoke(new Action(delegate {wakeLocked=shut;WakeAnew(shut?"locked":"unlocked",1);}));
    }
    // Said once for each time the switch is turned on. The settings keep showing it.
    void NoWake(){
        wakeMissing=true;wakeNext=DateTime.UtcNow.AddMinutes(10);HostLog("wake_no_recognizer");ShowWake();
        try{if(File.ReadAllText(WakeFlag)=="told")return;File.WriteAllText(WakeFlag,"told");}catch(Exception ex){HostLog(ex.GetType().Name);}
        status.Text=T("chat.wakeNone");if(IsVisible && !card.IsVisible)BuildBubble(L("app.name"),T("chat.wakeNone"),"",true);Reply(T("chat.wakeNone"));
    }

    // ---- the sign that he listens ----
    Button wakeSign;TextBlock wakeSignWord;TextBlock wakeNote;Forms.MenuItem wakeMenu;
    static Button WakeSign(TextBlock word){
        var inside=new StackPanel {Orientation=Orientation.Horizontal};
        inside.Children.Add(new TextBlock {Text=L("glyph.mic"),FontFamily=new FontFamily("Segoe MDL2 Assets"),FontSize=14,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,1,7,0)});inside.Children.Add(word);
        var sign=Dress(new ShownButton {Content=inside},Role.Quiet);sign.Background=CardPaper();sign.BorderBrush=CardLine();sign.BorderThickness=new Thickness(1);sign.Padding=new Thickness(12,5,12,5);
        sign.FontSize=13;sign.Margin=new Thickness(3,3,42,8);sign.HorizontalAlignment=HorizontalAlignment.Right;return sign;
    }
    void ShowWake(){
        if(wakeSign==null || closing)return;
        bool on=listener!=null,wanted=wakeWord.IsChecked==true;
        wakeSignWord.Text=T("chat.wakePhrase");wakeSign.ToolTip=T("chat.wakeSign");AutomationProperties.SetName(wakeSign,T("chat.wakeSign"));
        wakeSign.Visibility=on?Visibility.Visible:Visibility.Collapsed;
        wakeNote.Text=L(!wanted?"chat.wakeHelp":on?"chat.wakeNow":wakeMissing?"chat.wakeNone":wakeFails>0?"chat.wakeWait":"chat.wakePause");
        // While his window is hidden the sign stands at the clock.
        if(wakeMenu!=null)wakeMenu.Checked=wanted;
        string name=Title+" "+appVersion+(on?" - "+L("chat.wakePhrase"):"");tray.Text=name.Length>63?name.Substring(0,63):name;
    }
    void BuildWake(){
        wakeWord.IsChecked=File.Exists(WakeFlag);wakeWord.Click+=delegate {SetWake(wakeWord.IsChecked==true);};
        wakeNote=Note("chat.wakeHelp");voiceOptionsPanel.Children.Insert(1,wakeWord);voiceOptionsPanel.Children.Insert(2,wakeNote);
        wakeSignWord=new TextBlock {VerticalAlignment=VerticalAlignment.Center};wakeSign=WakeSign(wakeSignWord);AutomationProperties.SetAutomationId(wakeSign,"chat.wakeSign");
        wakeSign.Click+=delegate {SetWake(false);status.Text=T("chat.wakeOff");};
        // Above the words beside Yak, so that it stays in sight while a bubble takes their place.
        var dock=(Panel)badge.Parent;int at=dock.Children.IndexOf(badge);dock.Children.Remove(badge);
        var column=new StackPanel {VerticalAlignment=VerticalAlignment.Center};column.Children.Add(wakeSign);column.Children.Add(badge);dock.Children.Insert(at,column);
        Loaded+=delegate {
            if(wakeMenu!=null || tray.ContextMenu==null)return;
            wakeMenu=new Forms.MenuItem(L("chat.wake"),delegate {SetWake(wakeWord.IsChecked!=true);});tray.ContextMenu.MenuItems.Add(1,wakeMenu);ShowWake();
        };
        Microsoft.Win32.SystemEvents.PowerModeChanged+=WakePower;Microsoft.Win32.SystemEvents.SessionSwitch+=WakeSession;
        Closed+=delegate {Microsoft.Win32.SystemEvents.PowerModeChanged-=WakePower;Microsoft.Win32.SystemEvents.SessionSwitch-=WakeSession;};
        ShowWake();
    }
}
