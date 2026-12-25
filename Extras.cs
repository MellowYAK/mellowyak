// User-facing text must use translation keys only, including English. Edit language resources first.
using System;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Speech.Recognition;
using System.Collections.Generic;

// WPF reports buttons that are not shown to screen readers and other assistive tools. A person who relies on them
// would hear "Approve" with nothing to approve, so a button takes part only while it is shown.
sealed class ShownButton : System.Windows.Controls.Button {
    public ShownButton(){
        IsVisibleChanged+=delegate {
            var peer=System.Windows.Automation.Peers.UIElementAutomationPeer.FromElement(this);
            if(peer==null)return;
            peer.InvalidatePeer();
            var parent=peer.GetParent();
            if(parent!=null)parent.InvalidatePeer();
        };
    }
    protected override System.Windows.Automation.Peers.AutomationPeer OnCreateAutomationPeer(){return new Peer(this);}
    sealed class Peer : System.Windows.Automation.Peers.ButtonAutomationPeer {
        public Peer(System.Windows.Controls.Button owner):base(owner){}
        protected override bool IsControlElementCore(){return Owner.IsVisible && base.IsControlElementCore();}
        protected override bool IsContentElementCore(){return Owner.IsVisible && base.IsContentElementCore();}
        protected override System.Collections.Generic.List<System.Windows.Automation.Peers.AutomationPeer> GetChildrenCore(){return Owner.IsVisible?base.GetChildrenCore():null;}
    }
}
sealed partial class Yak {
    // A ring around the pointer shows where Yak acts. It takes no clicks or focus and is left out of screen pictures.
    System.Windows.Window actionRing;
    System.Windows.Threading.DispatcherTimer actionRingTimer;
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool SetWindowDisplayAffinity(IntPtr window,uint affinity);
    [System.Runtime.InteropServices.DllImport("user32.dll",EntryPoint="SetWindowPos")]
    static extern bool PlaceActionRing(IntPtr window,IntPtr after,int x,int y,int width,int height,uint flags);
    // The calibration is a program of its own, so that Yak can also practise on it like on any other program.
    void ShowClickLab(){OpenStudio("");}
    void OpenStudio(string page){
        // The settings stay above every window, so they would hide the one that opens now.
        if(settingsWindow!=null)settingsWindow.Close();
        var program=System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"YakCalibration.exe");
        // Windows lets a program come to the front only when the one in front allows it.
        AllowSetForegroundWindow(-1);
        try{System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(program,"\""+PythonPath()+"\""+(page.Length>0?" "+page:"")){UseShellExecute=false,WorkingDirectory=AppDomain.CurrentDomain.BaseDirectory}).Dispose();}
        catch(Exception ex){HostLog(ex.GetType().Name);status.Text=L("clicks.failed");}
    }
    public sealed class RingChoice {public bool ring {get;set;} public RingChoice(){ring=true;}}
    bool RingWanted(){
        try{var path=System.IO.Path.Combine(home,"click-settings.json");return !System.IO.File.Exists(path) || json.Deserialize<RingChoice>(System.IO.File.ReadAllText(path)).ring;}catch(Exception){return true;}
    }
    void ShowActionRing(){
        if(!RingWanted())return;
        try{
            const int size=56;
            var at=System.Windows.Forms.Cursor.Position;
            if(actionRing==null){
                var ring=new System.Windows.Window {WindowStyle=System.Windows.WindowStyle.None,AllowsTransparency=true,Background=System.Windows.Media.Brushes.Transparent,
                    ShowInTaskbar=false,ShowActivated=false,Topmost=true,Focusable=false,IsHitTestVisible=false,Width=size,Height=size,Left=-4000,Top=-4000,ResizeMode=System.Windows.ResizeMode.NoResize,
                    Content=new System.Windows.Shapes.Ellipse {Stroke=Ink("#FF7A00"),StrokeThickness=5,Margin=new System.Windows.Thickness(2)}};
                var handle=new System.Windows.Interop.WindowInteropHelper(ring).EnsureHandle();
                // Transparent for the mouse, no activation, no entry in the window switcher.
                SetWindowStyleBits(handle,-20,WindowStyleBits(handle,-20)|0x20|0x80|0x8000000);
                // Without this the ring would hide part of the next picture, so it is not shown at all then.
                if(!SetWindowDisplayAffinity(handle,0x11)){ring.Close();return;}
                actionRing=ring;
                actionRingTimer=new System.Windows.Threading.DispatcherTimer {Interval=TimeSpan.FromMilliseconds(700)};
                actionRingTimer.Tick+=delegate {actionRingTimer.Stop();actionRing.Hide();};
                Closed+=delegate {actionRing.Close();};
            }
            actionRing.Show();
            PlaceActionRing(new System.Windows.Interop.WindowInteropHelper(actionRing).Handle,new IntPtr(-1),at.X-size/2,at.Y-size/2,size,size,0x10);
            actionRingTimer.Stop();actionRingTimer.Start();
        }catch(Exception ex){HostLog(ex.GetType().Name);}
    }
    readonly CheckBox wakeWord=Option("chat.wake"), autoRest=Option("chat.rest");
    readonly DispatcherTimer presence=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(950)};
    SpeechRecognitionEngine listener;
    bool resting,closing;
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [StructLayout(LayoutKind.Sequential)] struct Bounds {public int Left,Top,Right,Bottom;}
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd,out Bounds rect);
    bool Fullscreen(){
        var h=GetForegroundWindow();
        Bounds a;
        if(h==IntPtr.Zero || h==hookWindow || !GetWindowRect(h,out a))return false;
        var b=System.Windows.Forms.Screen.FromHandle(h).Bounds;
        if(!System.Windows.Forms.Screen.FromHandle(hookWindow).Bounds.Equals(b))return false;
        return a.Left==b.Left && a.Top==b.Top && a.Right==b.Right && a.Bottom==b.Bottom;
    }
    void StopWake(){
        var old=listener;listener=null;
        if(old==null)return;
        try{old.RecognizeAsyncCancel();}catch(Exception){}
        old.Dispose();
    }
    void Presence(){
        if(closing)return;
        bool idle=child==null && !openingMic && speech==null && !speakingNow && !showingSetup && !loading && !dragging;
        bool sleep=autoRest.IsChecked==true && idle && !card.IsVisible && Fullscreen();
        if(sleep && IsVisible){resting=true;Hide();}
        else if(!sleep && resting){resting=false;Show();Anchor();}
        if(!idle || !IsVisible || wakeWord.IsChecked!=true){StopWake();return;}
        if(listener!=null)return;
        try{
            var info=voice.SelectedItem as RecognizerInfo;
            if(info==null || info.Culture.TwoLetterISOLanguageName!="en")throw new InvalidOperationException();
            var rec=new SpeechRecognitionEngine(info);listener=rec;
            var phrase=new GrammarBuilder {Culture=info.Culture};phrase.Append(L("chat.wakePhrase"));
            rec.LoadGrammar(new Grammar(phrase));rec.SetInputToDefaultAudioDevice();
            rec.SpeechRecognized+=delegate(object sender,SpeechRecognizedEventArgs e){
                if(e.Result.Confidence<.8)return;
                Dispatcher.BeginInvoke(new Action(delegate {
                    if(listener!=rec || !IsVisible || !mic.IsEnabled || showingSetup || speakingNow || child!=null || !String.IsNullOrWhiteSpace(input.Text))return;
                    StopWake();Open();Listen();
                }));
            };
            rec.RecognizeAsync(RecognizeMode.Multiple);
        }catch(Exception){StopWake();wakeWord.IsChecked=false;status.Text=L("chat.voiceError");}
    }
    void Extras(){
        settings.Children.Add(wakeWord);settings.Children.Add(autoRest);
        wakeWord.Click+=delegate {Presence();};
        voice.SelectionChanged+=delegate {StopWake();};
        presence.Tick+=delegate {Presence();};presence.Start();
        Closed+=delegate {closing=true;presence.Stop();StopWake();};
        var names=new ComboBox {IsEditable=true,MaxDropDownHeight=160};
        var panel=new StackPanel();
        panel.Children.Add(new TextBlock {Text=L("chat.name")});panel.Children.Add(names);
        var buttons=Row();panel.Children.Add(buttons);
        var file=Path.Combine(home,"instructions.bin");
        var library=new SortedDictionary<string,string>();
        try{
            if(File.Exists(file)){
                var bytes=ProtectedData.Unprotect(File.ReadAllBytes(file),null,DataProtectionScope.CurrentUser);
                var stored=json.Deserialize<Dictionary<string,string>>(Encoding.UTF8.GetString(bytes));
                foreach(var entry in stored)library.Add(entry.Key,entry.Value);
            }
        }catch(Exception){buttons.IsEnabled=false;panel.Children.Add(new TextBlock {Text=L("chat.failed")});}
        names.ItemsSource=new List<string>(library.Keys);
        Action<bool> update=delegate(bool erase){
            string name=names.Text.Trim();
            if(name.Length==0 || name.Length>64 || (!erase && String.IsNullOrWhiteSpace(input.Text))){status.Text=L("chat.failed");return;}
            try{
                var copy=new SortedDictionary<string,string>(library);
                if(erase){if(!copy.Remove(name))return;}else copy[name]=input.Text;
                Directory.CreateDirectory(home);
                var data=ProtectedData.Protect(Encoding.UTF8.GetBytes(json.Serialize(new Dictionary<string,string>(copy))),null,DataProtectionScope.CurrentUser);
                string temp=file+"."+Guid.NewGuid().ToString("N");
                File.WriteAllBytes(temp,data);
                if(File.Exists(file))File.Replace(temp,file,null);else File.Move(temp,file);
                library=copy;names.ItemsSource=new List<string>(library.Keys);status.Text=L("chat.saved");
            }catch(Exception){status.Text=L("chat.failed");}
        };
        Add(buttons,L("ui.save"),delegate {update(false);});
        Add(buttons,L("chat.recall"),delegate {
            string text;
            if(library.TryGetValue(names.Text.Trim(),out text)){input.Text=text;settings.Visibility=Visibility.Collapsed;input.Focus();}
        });
        Add(buttons,L("chat.delete"),delegate {update(true);});
        settings.Children.Add(new Expander {Header=L("chat.skills"),Content=panel});
    }
}
