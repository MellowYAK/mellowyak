using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Web.Script.Serialization;
using System.Speech.Recognition;
using System.Threading.Tasks;
using Forms = System.Windows.Forms;

sealed partial class Yak : Window {
    static readonly string prefsFile=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"HeyYak","preferences.txt");
    static int language;
    static readonly System.Collections.Generic.Dictionary<string,string> labels=new System.Collections.Generic.Dictionary<string,string>();
    static string L(string key) { string value; return labels.TryGetValue(key,out value)?value:key; }
    static Yak() {
        try {
            var prefs=File.ReadAllLines(prefsFile);
            if(prefs.Length>2) Int32.TryParse(prefs[2],out language);
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
        if(language<0 || language>3) language=0;
        using(var reader=new StreamReader(typeof(Yak).Assembly.GetManifestResourceStream("languages.txt"))) {
            string line;
            while((line=reader.ReadLine())!=null) {
                var parts=line.Split('|'); labels[parts[0]]=parts[language];
            }
        }
    }
    readonly ComboBox locale=new ComboBox { ItemsSource=new[]{"English","Русский","Español","עברית"},SelectedIndex=language };
    readonly ComboBox voice=new ComboBox { DisplayMemberPath="Description" };
    enum Mood { Rest, Listen, Think, Work, Ask, Happy, Sigh, Halt }
    Mood mood;
    readonly BitmapSource[] frames = new BitmapSource[20];
    readonly DispatcherTimer clock = new DispatcherTimer(), deadline = new DispatcherTimer();
    readonly Stopwatch elapsed = Stopwatch.StartNew();
    readonly ScaleTransform breath = new ScaleTransform();
    readonly Image pet = new Image { Width=112, Height=112, Cursor=System.Windows.Input.Cursors.Hand };
    readonly CheckBox quiet = new CheckBox { Content=L("Reduce motion"), Margin=new Thickness(6) };
    readonly Forms.NotifyIcon tray = new Forms.NotifyIcon();
    readonly StackPanel pane = new StackPanel(), settings = new StackPanel(), controls = Row();
    readonly TextBox input = new TextBox(), model = new TextBox { Text="qwen2.5:7b" };
    readonly ComboBox windows = new ComboBox { Margin=new Thickness(3) };
    readonly TextBlock status = new TextBlock { TextWrapping=TextWrapping.Wrap, Margin=new Thickness(5) };
    readonly Border card = new Border { Background=Brushes.WhiteSmoke, CornerRadius=new CornerRadius(20),
        Padding=new Thickness(12), Width=402, Margin=new Thickness(4), Visibility=Visibility.Collapsed };
    readonly string home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"HeyYak");
    readonly JavaScriptSerializer json = new JavaScriptSerializer();
    Process child;
    SpeechRecognitionEngine speech;
    bool approved, openingMic;
    string pending;
    readonly CheckBox readOnlyMode = new CheckBox { Content=L("Read only"), Margin=new Thickness(5) };
    readonly ListBox activity = new ListBox { MaxHeight=82, BorderThickness=new Thickness(0), Background=Brushes.Transparent };
    void TimeoutAfter(int seconds) {
        deadline.Stop();
        deadline.Interval=TimeSpan.FromSeconds(seconds);
        deadline.Start();
    }
    int voiceId;
    Button accept, send, mic, stop;
    static StackPanel Row() { return new StackPanel { Orientation=Orientation.Horizontal }; }
    static Button Add(StackPanel row,string caption,Action action) {
        var b=new Button { Content=caption, Margin=new Thickness(2), Padding=new Thickness(6,5,6,5),
            Background=Brushes.Teal, Foreground=Brushes.White, BorderThickness=new Thickness(0) };
        b.Click+=delegate { action(); }; row.Children.Add(b); return b;
    }
    void Atlas(string file,int count,int start) {
        using(var stream=typeof(Yak).Assembly.GetManifestResourceStream(file)) {
            var bmp=BitmapFrame.Create(stream,BitmapCreateOptions.None,BitmapCacheOption.OnLoad);
            int n=bmp.PixelWidth/count;
            for(int i=0;i<count*count;i++) {
                var tile=new CroppedBitmap(bmp,new Int32Rect(i%count*n,i/count*n,n,n));
                tile.Freeze(); frames[start+i]=tile;
            }
        }
    }
    static readonly int[][] poses = {
        new[]{0}, new[]{4,4,5,5,5,6,5,4,7,7}, new[]{11,11,11,9,9,11},
        new[]{8,9,10,9,8,10,9,11}, new[]{5,5,7,7}, new[]{19}, new[]{12,13,14,15}, new[]{1}
    };
    void Draw() {
        clock.Stop();
        if(!IsVisible) return;
        int ms=(int)(elapsed.ElapsedMilliseconds%100000000);
        bool reduced=quiet.IsChecked==true || !SystemParameters.ClientAreaAnimation;
        int delay=mood==Mood.Work?135:mood==Mood.Listen?200:300;
        int[] seq=poses[(int)mood];
        int index=seq[reduced?0:ms/delay%seq.Length];
        if(mood==Mood.Rest && !reduced) {
            int cycle=ms%24000;
            if(ms>=60000) { index=16; delay=500; }
            else if(cycle>=21000 && cycle<22800) index=cycle<21300?1:cycle<22200?2:3;
            else if(cycle%5100>=4800 && cycle%5100<4950) { index=1; delay=140; }
        }
        if((mood==Mood.Sigh || mood==Mood.Happy || mood==Mood.Halt) && ms>=2100) {
            mood=Mood.Rest; elapsed.Restart(); index=0;
        }
        if((mood==Mood.Happy || mood==Mood.Halt) && ms>=1800) index=0;
        pet.Source=frames[index];
        double wave=reduced?0:Math.Sin(ms*(index==16 ? 0.0015 : 0.0024));
        breath.ScaleY=1+.022*wave; breath.ScaleX=1-.006*wave;
        if(!reduced) { clock.Interval=TimeSpan.FromMilliseconds(delay); clock.Start(); }
    }
    void State(Mood next,string message) {
        mood=next; elapsed.Restart(); Draw(); status.Text=message;
        bool busy=child!=null || speech!=null || openingMic;
        send.IsEnabled=!busy; mic.IsEnabled=!busy; windows.IsEnabled=!busy; model.IsEnabled=!busy;
        settings.IsEnabled=!busy; vision.IsEnabled=!busy; browser.IsEnabled=!busy; readOnlyMode.IsEnabled=child==null; input.IsReadOnly=child!=null; stop.IsEnabled=busy; accept.Visibility=next==Mood.Ask?Visibility.Visible:Visibility.Collapsed;
    }
    void Anchor() {
        var work=SystemParameters.WorkArea;
        Left=work.Right-ActualWidth-12; Top=work.Bottom-ActualHeight-4;
    }
    void Open() {
        Show(); card.Visibility=Visibility.Visible; Activate();
        if(windows.Items.Count==0) RefreshTargets();
        input.Focus();
    }
    void HideIdle() { if(child==null && speech==null && !openingMic) Hide(); else Open(); }
    async void RefreshTargets() {
        if(!windows.IsEnabled) return;
        windows.IsEnabled=false;
        int self=Process.GetCurrentProcess().Id;
        var targets=await Task.Run(delegate {
            var list=new System.Collections.Generic.List<Tuple<long,int,string>>();
            foreach(var p in Process.GetProcesses()) using(p) try {
                long h=p.MainWindowHandle.ToInt64(); string title=p.MainWindowTitle;
                if(h!=0 && p.Id!=self && title.Length>0) list.Add(Tuple.Create(h,p.Id,title));
            } catch(Exception) {}
            return list;
        });
        if(child!=null) return;
        windows.Items.Clear();
        foreach(var t in targets) windows.Items.Add(new ComboBoxItem { Content=t.Item3, Tag=t });
        windows.IsEnabled=speech==null && !openingMic;
    }
    void Save() {
        try {
            Directory.CreateDirectory(home);
            File.WriteAllLines(Path.Combine(home,"preferences.txt"),new[]{model.Text.Trim(),quiet.IsChecked.ToString(),locale.SelectedIndex.ToString(),voice.SelectedValue as string ?? "",llama.IsChecked.ToString(),speak.IsChecked.ToString(),memory.IsChecked.ToString(),port.Text.Trim(),contextSize.Text,gpuLayers.Text});
            settings.Visibility=Visibility.Collapsed; Draw();
        } catch(IOException) { status.Text=L("Cannot save preferences."); }
        catch(UnauthorizedAccessException) { status.Text=L("Cannot save preferences."); }
    }
    Yak() {
        Title="Hey Yak"; WindowStyle=WindowStyle.None; AllowsTransparency=true; Background=Brushes.Transparent;
        ShowActivated=false; ShowInTaskbar=false; Topmost=true; ResizeMode=ResizeMode.NoResize;
        SizeToContent=SizeToContent.WidthAndHeight; FontFamily=new FontFamily("Segoe UI"); FontSize=14;
        Atlas("motion.png",4,0); Atlas("mascot.png",2,16);
        voice.SelectedValuePath="Id";
        try { voice.ItemsSource=SpeechRecognitionEngine.InstalledRecognizers(); voice.SelectedIndex=0; } catch(Exception) {}
        try {
            var prefs=File.ReadAllLines(Path.Combine(home,"preferences.txt"));
            if(prefs.Length>3 && prefs[3].Length>0) voice.SelectedValue=prefs[3];
            if(prefs.Length>=2) { model.Text=prefs[0]; quiet.IsChecked=prefs[1]=="True"; }
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
        var root=new StackPanel { HorizontalAlignment=HorizontalAlignment.Right };
        if(language==3) pane.FlowDirection=FlowDirection.RightToLeft;
        model.FlowDirection=FlowDirection.LeftToRight;
        Content=root; root.Children.Add(card); card.Child=pane;
        var head=Row(); pane.Children.Add(head);
        head.Children.Add(new TextBlock { Text="Hey Yak", FontSize=19, FontWeight=FontWeights.Bold, Margin=new Thickness(4,2,5,4) });
        Add(head,L("Settings"),delegate { settings.Visibility=settings.IsVisible?Visibility.Collapsed:Visibility.Visible; });
        Add(head,"—",delegate { if(!stop.IsEnabled) card.Visibility=Visibility.Collapsed; });
        Add(head,L("Tray"),HideIdle);
        pane.Children.Add(new ScrollViewer { Content=settings,MaxHeight=255,VerticalScrollBarVisibility=ScrollBarVisibility.Auto }); settings.Visibility=Visibility.Collapsed;
        settings.Children.Add(new TextBlock { Text=L("Local model") });
        settings.Children.Add(model);
        settings.Children.Add(new TextBlock { Text=new[]{"Language (restart)","Язык (после перезапуска)","Idioma (reiniciar)","שפה (לאחר הפעלה מחדש)"}[language] });
        settings.Children.Add(locale);
        settings.Children.Add(new TextBlock { Text=new[]{"Windows speech","Распознавание Windows","Voz de Windows","זיהוי דיבור של Windows"}[language] });
        settings.Children.Add(voice); settings.Children.Add(quiet); quiet.Click+=delegate { Draw(); };
        Studio();
        Add(settings,L("Save"),Save);
        var row=Row(); pane.Children.Add(row);
        row.Children.Add(new TextBlock { Text=L("Choose a window"), Margin=new Thickness(4,6,12,3) });
        Add(row,L("Refresh"),RefreshTargets); pane.Children.Add(windows);
        var chatRow=Row(); chatRow.Children.Add(readOnlyMode);
        Add(chatRow,L("Chat without window"),delegate { Execute("chat"); });
        pane.Children.Add(chatRow);
        pane.Children.Add(activity);
        pane.Children.Add(new ScrollViewer { Content=status, MaxHeight=150, VerticalScrollBarVisibility=ScrollBarVisibility.Auto });
        input.Padding=new Thickness(7); input.Margin=new Thickness(3); input.MaxLength=1600;
        input.KeyDown+=delegate(object s,System.Windows.Input.KeyEventArgs e) {
            if(e.Key==System.Windows.Input.Key.Enter && send.IsEnabled) Run();
        };
        pane.Children.Add(input); pane.Children.Add(controls);
        mic=Add(controls,L("Mic"),Listen); send=Add(controls,L("Send"),Run);
        accept=Add(controls,L("Approve"),Approve); stop=Add(controls,L("Stop"),Stop);
        pet.HorizontalAlignment=HorizontalAlignment.Right; pet.RenderTransformOrigin=new Point(.5,1); pet.RenderTransform=breath;
        pet.ToolTip=L("Click to dictate · Right click to type");
        pet.MouseLeftButtonUp+=delegate { Open(); if(mic.IsEnabled) Listen(); };
        pet.MouseRightButtonUp+=delegate { Open(); };
        root.Children.Add(pet);
        SizeChanged+=delegate { Anchor(); };
        IsVisibleChanged+=delegate { Draw(); };
        clock.Tick+=delegate { Draw(); };
        deadline.Tick+=delegate { Stop(); };
        tray.Text=Title; tray.Icon=System.Drawing.SystemIcons.Application; tray.Visible=true;
        tray.DoubleClick+=delegate { Open(); };
        tray.ContextMenu=new Forms.ContextMenu(new[]{
            new Forms.MenuItem("Hey Yak",delegate { Open(); }),
            new Forms.MenuItem(L("Hide"),delegate { HideIdle(); }),
            new Forms.MenuItem(L("Exit"),delegate { Close(); }) });
        Closed+=delegate { Stop(); clock.Stop(); tray.Dispose(); };
        PreviewKeyDown+=delegate(object s,System.Windows.Input.KeyEventArgs e) {
            if(e.Key==System.Windows.Input.Key.Escape) Stop();
        };
        State(Mood.Rest,L("Choose a window and ask about it."));
    }
    async void Listen() {
        Silence();
        if(!mic.IsEnabled) return;
        int id=++voiceId; openingMic=true; State(Mood.Think,L("Starting microphone…"));
        SpeechRecognitionEngine engine=null;
        try {
            var recognizer=voice.SelectedItem as RecognizerInfo;
            engine=await Task.Run(delegate {
                var rec=recognizer==null?new SpeechRecognitionEngine():new SpeechRecognitionEngine(recognizer);
                try { rec.LoadGrammar(new DictationGrammar()); rec.SetInputToDefaultAudioDevice(); return rec; }
                catch { rec.Dispose(); throw; }
            });
            if(id!=voiceId) { engine.Dispose(); return; }
            speech=engine; openingMic=false;
            engine.RecognizeCompleted+=delegate(object sender,RecognizeCompletedEventArgs e) {
                Dispatcher.BeginInvoke(new Action(delegate {
                    if(id!=voiceId) return;
                    speech=null; engine.Dispose();
                    if(e.Error!=null || e.Cancelled || e.Result==null) State(Mood.Sigh,L("No speech detected. Try typing."));
                    else { input.Text=e.Result.Text; State(Mood.Rest,L("Review and send.")); }
                }));
            };
            engine.RecognizeAsync(RecognizeMode.Single); State(Mood.Listen,L("Listening…"));
        } catch(Exception) {
            if(id!=voiceId) return;
            openingMic=false; speech=null; if(engine!=null) engine.Dispose();
            State(Mood.Sigh,L("Check Windows dictation and microphone access. You can type here."));
        }
    }
    void Stop() {
        Silence();
        if(loading) UnloadNative(); ++voiceId; openingMic=false;
        var rec=speech; speech=null;
        if(rec!=null) Task.Run(delegate { try { rec.RecognizeAsyncCancel(); rec.Dispose(); } catch {} });
        Finish(Mood.Halt,L("Stopped."));
    }
    void Finish(Mood next,string message) {
        deadline.Stop(); pending=null; var p=child; child=null;
        if(p!=null) try { if(!p.HasExited) p.Kill(); } catch(InvalidOperationException) {}
        catch(System.ComponentModel.Win32Exception) { message=L("Could not stop worker. Check the target."); next=Mood.Sigh; }
        if(approved && next!=Mood.Happy) message=L("Outcome unknown. Check the window before retrying.");
        approved=false; State(next,message);
    }
    async Task Write(Process p,object data) {
        byte[] line=Encoding.UTF8.GetBytes(json.Serialize(data)+"\n");
        await p.StandardInput.BaseStream.WriteAsync(line,0,line.Length);
    }
    async void Approve() {
        var p=child; if(p==null || approved || mood!=Mood.Ask || pending==null || readOnlyMode.IsChecked==true) return;
        var key=pending; pending=null; TimeoutAfter(30); approved=true; State(Mood.Work,L("Applying…"));
        try { await Write(p,new { approve=key }); } catch { if(child==p) Finish(Mood.Sigh,L("Worker disconnected.")); }
    }
    public sealed class Event { public string kind {get;set;} public string token {get;set;} public string text {get;set;} }
    void Run() { Execute("task"); }
    async void Execute(string mode) {
        Silence();
        if(!send.IsEnabled || loading) return;
        var item=windows.SelectedItem as ComboBoxItem;
        if(mode=="task" && (item==null || String.IsNullOrWhiteSpace(input.Text) || String.IsNullOrWhiteSpace(model.Text))) {
            State(Mood.Sigh,L("Select a window, enter a request and check the model.")); return;
        }
        if(mode=="call" && (readOnlyMode.IsChecked==true || !input.Text.Trim().StartsWith("{"))) {
            status.Text=L("Check read-only mode and input")+" {\"name\":\"tool\",\"arguments\":{}}"; return;
        }
        var t=item==null?Tuple.Create(0L,0,""):(Tuple<long,int,string>)item.Tag;
        if(mode=="chat" && String.IsNullOrWhiteSpace(input.Text)) return;
        var python=Path.Combine(home,@"runtime\Scripts\python.exe");
        if(!File.Exists(python)) python=selectedPython;
        if(!Path.IsPathRooted(python) || !File.Exists(python) || !String.Equals(Path.GetFileName(python),"python.exe",StringComparison.OrdinalIgnoreCase)) {
            settings.Visibility=Visibility.Visible; status.Text=L("Choose trusted Python 3.12"); return;
        }
        var p=new Process(); child=p;
        var start=p.StartInfo;
        start.FileName=python;
        start.Arguments="-I -B -u worker.py"; start.WorkingDirectory=AppDomain.CurrentDomain.BaseDirectory;
        start.UseShellExecute=false; start.RedirectStandardInput=true; start.RedirectStandardOutput=true;
        start.CreateNoWindow=true; start.StandardOutputEncoding=Encoding.UTF8;
        State(Mood.Think,mode=="task"?L("Reading the selected window…"):"…");
        if(mode!="task" && mode!="models" && mode!="reuse") settings.Visibility=Visibility.Collapsed;
        activity.Items.Clear(); TimeoutAfter(mode=="tune"?240:110);
        try {
            p.Start();
            await Write(p,new { mode=mode,hostHwnd=hookWindow.ToInt64(),llama=llama.IsChecked==true,memory=memory.IsChecked==true,vision=vision.IsChecked==true,browser=browser.IsChecked==true,port=port.Text,hwnd=t.Item1,pid=t.Item2,title=t.Item3,host=Process.GetCurrentProcess().Id,model=model.Text.Trim(),goal=input.Text,readOnly=readOnlyMode.IsChecked==true });
            while(child==p) {
                string line=await p.StandardOutput.ReadLineAsync();
                if(child!=p) return;
                if(line==null) { Finish(Mood.Sigh,L("Window changed or worker stopped. Refresh.")); return; }
                Event ev=json.Deserialize<Event>(line);
                switch(ev.kind) {
                    case "step": TimeoutAfter(mode=="tune"?240:110); State(Mood.Work,L("Reading · ")+ev.text); break;
                    case "confirm":
                        if(readOnlyMode.IsChecked==true || String.IsNullOrEmpty(ev.token)) {
                            Finish(Mood.Halt,L("Change blocked in read-only mode.")); return;
                        }
                        pending=ev.token; TimeoutAfter(30); State(Mood.Ask,ev.text); break;
                    case "dispatch": State(Mood.Work,L("Applying · ")+ev.text); break;
                    case "verified":
                        if(!approved) { Finish(Mood.Sigh,L("Target changed. Refresh.")); return; }
                        approved=false;
                        string lineItem=L("Verified · ")+ev.text;
                        activity.Items.Add(lineItem); activity.ScrollIntoView(lineItem);
                        State(Mood.Happy,lineItem); TimeoutAfter(110); break;
                    case "repeat": Finish(Mood.Halt,L("Stopped to avoid repeating a step.")); return;
                    case "limit": Finish(Mood.Halt,L("Stopped at six changes. Check progress.")); return;
                    case "readonly": Finish(Mood.Halt,L("Change blocked in read-only mode.")); return;
                    case "changed": approved=false; Finish(Mood.Halt,L("Target changed. Refresh.")); return;
                    case "receipt": approved=false; break;
                    case "utility":
                        if(mode=="reuse") {
                            var goals=json.Deserialize<string[]>(ev.text);
                            routines.ItemsSource=goals; Finish(Mood.Rest,goals.Length==0?L("No saved actions"):L("Review and send."));
                            routines.IsDropDownOpen=goals.Length>0; return;
                        }
                        if(mode=="clear") { routines.ItemsSource=null; activity.Items.Clear(); }
                        if(mode=="models") {choices.ItemsSource=ev.text.Split(new[]{(char)10},StringSplitOptions.RemoveEmptyEntries); choices.IsDropDownOpen=true;} Finish(Mood.Rest,ev.text); return;
                    case "dependency": Finish(Mood.Sigh,L("Missing dependency")+" · "+ev.text); return;
                    case "answer": Finish(Mood.Rest,L("Model reply")+"\n"+ev.text); Reply(ev.text); return;
                    default: Finish(Mood.Sigh,L("Check the window and local model · ")+ev.text); return;
                }
            }
        } catch(Exception ex) { if(child==p) Finish(Mood.Sigh,L("Check setup · ")+ex.GetType().Name); }
        finally { p.Dispose(); }
    }
    [STAThread] static void Main() { new Application().Run(new Yak()); }
}
