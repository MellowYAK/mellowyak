// User-facing text must use translation keys only, including English. Edit language resources first.
using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Text;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;

sealed partial class Yak {
    readonly StackPanel thread=new StackPanel();
    readonly ScrollViewer feed=new ScrollViewer {HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
    readonly TextBlock fileLabel=new TextBlock {MaxWidth=330,FontSize=15,TextTrimming=TextTrimming.CharacterEllipsis,VerticalAlignment=VerticalAlignment.Center};
    readonly ComboBox tone=new ComboBox {ItemsSource=new[]{L("chat.normal"),L("chat.pro"),L("chat.warm"),L("chat.fun"),L("chat.short")},SelectedIndex=0};
    readonly CheckBox preview=Option("chat.preview");
    readonly ComboBox intentSearch=new ComboBox {ItemsSource=new[]{L("intent.off"),L("intent.manual"),L("intent.auto"),L("intent.research")},SelectedIndex=0};
    readonly CheckBox diagnosticCapture=Option("diag.capture");
    readonly Popup bubble=new Popup {Placement=PlacementMode.Top,AllowsTransparency=true};
    readonly DispatcherTimer dismiss=new DispatcherTimer {Interval=TimeSpan.FromSeconds(9)};
    TextBlock pendingText;
    string document="",photo="",usage="",ratingTurn="",begunTurn="",conversation=Guid.NewGuid().ToString("N");
    bool resumedChat;
    string KeyPath(int id){return Path.Combine(home,"provider-"+id+".bin");}
    byte[] Entropy(int id){return Encoding.UTF8.GetBytes("HeyYak/provider/"+id);}
    string ReadKey(int id){
        try{
            if(id>0 && File.Exists(KeyPath(id)))
                return Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(KeyPath(id)),Entropy(id),DataProtectionScope.CurrentUser));
        }catch(Exception){status.Text=L("chat.keyError");}
        return "";
    }
    string lastTarget="",lastFolder="",currentGoal="";
    readonly System.Collections.Generic.Queue<string> recentGoals=new System.Collections.Generic.Queue<string>();
    long linkedWindow,linkedStamp;
    int linkedPid,linkRevision;
    long externalWindow,externalStamp;
    int externalPid;
    readonly DispatcherTimer foregroundWatch=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(350)};
    void WatchForeground(){
        if(visualContext.IsChecked!=true || visualAssist.IsChecked!=true)return;
        var h=CurrentFront();
        int pid;
        if(h==IntPtr.Zero || !VisibleTarget(h) || WindowOwner(h,out pid)==0 ||
           pid==System.Diagnostics.Process.GetCurrentProcess().Id)return;
        var caption=new StringBuilder(1024);
        if(WindowCaption(h,caption,caption.Capacity)==0)return;
        if(externalWindow==h.ToInt64() && externalPid==pid)return;
        long stamp=ProcessStamp(pid);
        if(stamp==0)return;
        externalWindow=h.ToInt64();externalPid=pid;externalStamp=stamp;
    }
    void StartForegroundWatch(){
        foregroundWatch.Tick+=delegate {WatchForeground();};
        foregroundWatch.Start();
    }
    string linkedTitle="";
    delegate bool WindowVisitor(IntPtr h,IntPtr data);
    [System.Runtime.InteropServices.DllImport("user32.dll",EntryPoint="EnumWindows")]
    static extern bool ScanWindows(WindowVisitor visitor,IntPtr data);
    [System.Runtime.InteropServices.DllImport("user32.dll",EntryPoint="GetForegroundWindow")]
    static extern IntPtr CurrentFront();
    [System.Runtime.InteropServices.DllImport("user32.dll",EntryPoint="IsWindowVisible")]
    static extern bool VisibleTarget(IntPtr h);
    [System.Runtime.InteropServices.DllImport("user32.dll",EntryPoint="GetWindowThreadProcessId")]
    static extern uint WindowOwner(IntPtr h,out int pid);
    [System.Runtime.InteropServices.DllImport("user32.dll",EntryPoint="GetWindowTextW",ExactSpelling=true,CharSet=System.Runtime.InteropServices.CharSet.Unicode)]
    static extern int WindowCaption(IntPtr h,StringBuilder title,int size);
    static System.Collections.Generic.HashSet<long> WindowSet(){
        var result=new System.Collections.Generic.HashSet<long>();
        ScanWindows(delegate(IntPtr h,IntPtr ignored){
            if(VisibleTarget(h))result.Add(h.ToInt64());
            return true;
        },IntPtr.Zero);
        return result;
    }
    System.Collections.Generic.HashSet<long> beforeChat;
    static long ProcessStamp(int pid){
        try{using(var proc=System.Diagnostics.Process.GetProcessById(pid))return proc.StartTime.ToFileTimeUtc();}
        catch(Exception){return 0;}
    }
    bool FocusLinked(){
        var h=new IntPtr(linkedWindow);
        int pid;
        var title=new StringBuilder(1024);
        return WindowOwner(h,out pid)!=0 && pid==linkedPid && linkedStamp!=0 && ProcessStamp(pid)==linkedStamp && WindowCaption(h,title,title.Capacity)>0 &&
               SetForegroundWindow(h);
    }
    void BindObserved(string value){
        ForgetWindow();
        long hwnd;
        if(!Int64.TryParse(value,out hwnd) || hwnd==0)return;
        var h=new IntPtr(hwnd);
        int pid;
        var caption=new StringBuilder(1024);
        if(WindowOwner(h,out pid)==0 || pid==System.Diagnostics.Process.GetCurrentProcess().Id ||
           !VisibleTarget(h) || WindowCaption(h,caption,caption.Capacity)==0)return;
        linkedStamp=ProcessStamp(pid);if(linkedStamp==0)return;linkedWindow=hwnd;linkedPid=pid;linkedTitle=caption.ToString();
    }
    void ForgetWindow(){
        ++linkRevision;linkedWindow=0;linkedPid=0;linkedStamp=0;linkedTitle="";
    }
    async void TrackLaunch(System.Collections.Generic.HashSet<long> before,int launchedPid){
        ForgetWindow();
        if(before==null)return;
        int revision=linkRevision,self=System.Diagnostics.Process.GetCurrentProcess().Id;
        for(int attempt=0;attempt<32;attempt++){
            await System.Threading.Tasks.Task.Delay(125);
            if(revision!=linkRevision)return;
            IntPtr h=CurrentFront();
            int pid;
            if(h==IntPtr.Zero || !VisibleTarget(h) || WindowOwner(h,out pid)==0 || pid==self)continue;
            if(lastTarget=="app" && pid!=launchedPid)continue;
            if(pid!=launchedPid && before.Contains(h.ToInt64()))continue;
            var caption=new StringBuilder(1024);
            if(WindowCaption(h,caption,caption.Capacity)==0)continue;
            if(pid!=launchedPid && lastTarget!="app" && lastTarget!="file"){
                try{
                    using(var proc=System.Diagnostics.Process.GetProcessById(pid)){
                        string name=proc.ProcessName.ToLowerInvariant();
                        string expected=lastTarget=="paint"?"mspaint":lastTarget=="taskmanager"?"taskmgr":
                            lastTarget=="settings"?"systemsettings":lastTarget=="calculator"?"calculator":
                            lastTarget=="notepad"?"notepad":"explorer";
                        if(name!=expected && name!=expected+"app" && name!="applicationframehost")continue;
                    }
                }catch(Exception){continue;}
            }
            if(attempt<1)continue;
            linkedStamp=ProcessStamp(pid);if(linkedStamp==0)continue;linkedWindow=h.ToInt64();linkedPid=pid;linkedTitle=caption.ToString();return;
        }
    }
    void ResetContext(){
        ClearScene();
        ForgetWindow();
        recentGoals.Clear();lastTarget=lastFolder=currentGoal="";
    }
    void RememberGoal(string value){
        if(String.IsNullOrWhiteSpace(value) || value.Length>512)return;
        if(recentGoals.Count>=4)recentGoals.Dequeue();
        recentGoals.Enqueue(value);
    }
    void StoreProviderKey(int id,string value){
        value=value.Trim();
        if(id<=0 || value.Length==0 || WrongRouterKey(id,value))throw new InvalidDataException();
        Directory.CreateDirectory(home);
        string path=KeyPath(id),tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            File.WriteAllBytes(tmp,ProtectedData.Protect(Encoding.UTF8.GetBytes(value),Entropy(id),DataProtectionScope.CurrentUser));
            if(Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(tmp),Entropy(id),DataProtectionScope.CurrentUser))!=value)
                throw new InvalidDataException();
            if(File.Exists(path))File.Replace(tmp,path,null);
            else File.Move(tmp,path);
        }finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
    void Vault(bool remove){
        int id=provider.SelectedIndex;
        if(id<=0)return;
        try{
            if(remove){File.Delete(KeyPath(id));secret.Clear();status.Text=L("chat.removed");return;}
            if(String.IsNullOrWhiteSpace(secret.Password)){status.Text=L("setup.session");return;}
            StoreProviderKey(id,secret.Password);status.Text=L("chat.stored");
        }catch(Exception){status.Text=L("chat.keyError");}
    }
    void Detach(){mediaMime=mediaData=document=photo=fileLabel.Text="";}
    void Attach(string path){
        if(child!=null || showingSetup || speech!=null || openingMic)return;
        Open();Detach();
        try{
            var info=new FileInfo(path);
            if(info.Length<1 || info.Length>4194304)throw new InvalidDataException();
            var ext=info.Extension.ToLowerInvariant();
            if(ext==".txt" || ext==".md" || ext==".csv" || ext==".json"){
                if(info.Length>65536)throw new InvalidDataException();
                document=File.ReadAllText(path,new UTF8Encoding(false,true));
                if(String.IsNullOrWhiteSpace(document))throw new InvalidDataException();
            }else if(ext==".png" || ext==".jpg" || ext==".jpeg"){
                using(var stream=File.OpenRead(path)){
                    var decoder=BitmapDecoder.Create(stream,BitmapCreateOptions.DelayCreation,BitmapCacheOption.None);
                    var frame=decoder.Frames[0];
                    if((long)frame.PixelWidth*frame.PixelHeight>24000000)throw new InvalidDataException();
                    double scale=Math.Min(1,1440.0/Math.Max(frame.PixelWidth,frame.PixelHeight));
                    var jpg=new JpegBitmapEncoder {QualityLevel=82};
                    jpg.Frames.Add(BitmapFrame.Create(new TransformedBitmap(frame,new ScaleTransform(scale,scale))));
                    using(var mem=new MemoryStream()){
                        jpg.Save(mem);
                        if(mem.Length>1100000)throw new InvalidDataException();
                        photo=Convert.ToBase64String(mem.ToArray());
                    }
                }
            }else if(ext==".wav" || ext==".mp3" || ext==".ogg" || ext==".flac"){
                mediaMime=ext==".mp3"?"audio/mpeg":"audio/"+ext.Substring(1);
                mediaData=Convert.ToBase64String(File.ReadAllBytes(path));
            }else throw new InvalidDataException();
            fileLabel.Text=info.Name; windows.SelectedIndex=-1;status.Text=L("chat.attached");
        }catch(Exception){Detach();status.Text=L("chat.badFile");}
    }
    /// <summary>After a task that did something, the person can say whether it worked. The verdict strengthens or weakens the remembered way.</summary>
    void AskIfWorked(TextBlock line){
        string turn=ratingTurn,made=madeThing;ratingTurn=madeThing="";rateNow=null;
        var stack=HolderOf(line);
        if(made!="" && stack!=null){
            AskAboutDrawing(stack,made,async delegate(bool worked){if(turn=="" || setupProcess!=null)return;try{await SetupJob(PythonPath(),new {strings=labels,apiKey="",mode="taskFeedback",turn=turn,worked=worked},new TextBlock());}catch(Exception){}});return;
        }
        if(turn=="" || stack==null)return;
        var row=new WrapPanel {Margin=new Thickness(0,10,0,0)};stack.Children.Add(row);
        Action<string> show=delegate(string key){
            var note=new TextBlock {Text=L(key),FontSize=15,FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap,Foreground=Ink(InkMain),VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,12,8)};
            System.Windows.Automation.AutomationProperties.SetLiveSetting(note,System.Windows.Automation.AutomationLiveSetting.Polite);AutoDirection(note);row.Children.Add(note);
        };
        Action ask=null;
        Action<bool> give=async delegate(bool worked){
            if(setupProcess!=null){status.Text=L("task.wait");return;}
            row.Children.Clear();show("rate.saving");string result="";
            try{result=await SetupJob(PythonPath(),new {strings=labels,apiKey="",mode="taskFeedback",turn=turn,worked=worked},new TextBlock());}catch(Exception){}
            row.Children.Clear();
            if(result=="saved"){show(worked?"rate.thanks_worked":"rate.thanks_failed");TurnAction(row,"rate.details",false,delegate {RateDetails(row,turn,worked);});TurnAction(row,"runs.open_learned",false,delegate {ShowRuns(turn);});}
            else{show("rate.not_saved");ask();}
        };
        ask=delegate {
            foreach(bool good in new[]{true,false}){bool worked=good;var b=Press(row,good?"rate.worked":"rate.failed",Role.Soft,delegate {give(worked);});((TextBlock)b.Content).Text=L(good?"rate.yes":"rate.no");b.MinWidth=72;}
        };
        show("rate.question");ask();rateNow=give;
    }
    /// <summary>What exactly worked or not, about how much of the chat, in own words and with pictures. Everything here is optional.</summary>
    void RateDetails(WrapPanel row,string turn,bool worked){
        row.Children.Clear();
        var form=new StackPanel {Margin=new Thickness(0,8,0,0),MaxWidth=280};row.Children.Add(form);
        Action<string> title=delegate(string key){
            var line=new TextBlock {Text=L(key),FontSize=13,FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap,Foreground=Ink("Text"),Margin=new Thickness(0,6,0,2)};
            AutoDirection(line);form.Children.Add(line);
        };
        var kinds=new List<CheckBox>();var scopes=new List<RadioButton>();var pictures=new List<string>();
        title(worked?"rate.what_worked":"rate.what_failed");
        foreach(string kind in worked?new[]{"slow","partly","extra","said_failed"}:new[]{"nothing","missed","wrong","partly","said_failed","slow","extra"}){
            var box=new Tick {Tag=kind,Content=new TextBlock {Text=L("rate.kind."+kind),TextWrapping=TextWrapping.Wrap},Margin=new Thickness(0,3,0,3),Foreground=Ink("Text")};
            System.Windows.Automation.AutomationProperties.SetName(box,L("rate.kind."+kind));kinds.Add(box);form.Children.Add(box);
        }
        title("rate.about");
        foreach(string scope in new[]{"task","last","chat"}){
            var choice=new Pick {Tag=scope,GroupName="rate"+turn,IsChecked=scope=="task",Content=new TextBlock {Text=L("rate.scope."+scope),TextWrapping=TextWrapping.Wrap},Margin=new Thickness(0,3,0,3),Foreground=Ink("Text")};
            System.Windows.Automation.AutomationProperties.SetName(choice,L("rate.scope."+scope));scopes.Add(choice);form.Children.Add(choice);
        }
        title("rate.words");
        var words=new TextBox {AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,MinHeight=54,MaxHeight=120,MaxLength=2000,Padding=new Thickness(6),VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        System.Windows.Automation.AutomationProperties.SetName(words,L("rate.words"));form.Children.Add(words);
        var count=new TextBlock {FontSize=12,TextWrapping=TextWrapping.Wrap,Foreground=Ink("Soft"),Margin=new Thickness(0,6,0,0)};
        System.Windows.Automation.AutomationProperties.SetLiveSetting(count,System.Windows.Automation.AutomationLiveSetting.Polite);
        Action<string> tell=delegate(string text){count.Text=text;AutoDirection(count);};
        tell(L("rate.private"));
        var buttons=new WrapPanel();
        TurnAction(buttons,"rate.picture",false,delegate {
            var pick=new Microsoft.Win32.OpenFileDialog {Multiselect=true,Filter=L("rate.pictures")+"|*.png;*.jpg;*.jpeg"};
            if(pick.ShowDialog(this)!=true)return;
            foreach(string path in pick.FileNames)if(pictures.Count<5 && !pictures.Contains(path) && new FileInfo(path).Length<=20000000)pictures.Add(path);
            tell(String.Format(L("rate.picture_count"),pictures.Count));
        });
        TurnAction(buttons,"rate.paste",false,delegate {
            try{
                if(pictures.Count>=5 || !Clipboard.ContainsImage()){tell(L("rate.no_picture"));return;}
                string path=Path.Combine(Path.GetTempPath(),"HeyYak-feedback-"+Guid.NewGuid().ToString("N")+".png");
                var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(Clipboard.GetImage()));
                using(var file=File.Create(path))png.Save(file);
                pictures.Add(path);tell(String.Format(L("rate.picture_count"),pictures.Count));
            }catch(Exception){tell(L("rate.no_picture"));}
        });
        TurnAction(buttons,"rate.send",false,async delegate {
            if(setupProcess!=null){status.Text=L("task.wait");return;}
            var chosen=new List<string>();foreach(var box in kinds)if(box.IsChecked==true)chosen.Add((string)box.Tag);
            string about="task";foreach(var choice in scopes)if(choice.IsChecked==true)about=(string)choice.Tag;
            form.IsEnabled=false;tell(L("rate.saving"));string result="";
            try{result=await SetupJob(PythonPath(),new {strings=labels,apiKey="",mode="taskFeedback",turn=turn,worked=worked,kinds=chosen,scope=about,note=words.Text,pictures=pictures},new TextBlock());}catch(Exception){}
            if(result!="saved"){form.IsEnabled=true;tell(L("rate.not_saved"));return;}
            foreach(string path in pictures)if(Path.GetFileName(path).StartsWith("HeyYak-feedback-",StringComparison.Ordinal))try{File.Delete(path);}catch(Exception){}
            form.Children.Clear();tell(L("rate.details_saved"));form.IsEnabled=true;form.Children.Add(count);
        });
        form.Children.Add(buttons);form.Children.Add(count);form.BringIntoView();
    }
    static readonly string[] launchIds={"explorer","downloads","documents","pictures","desktop","notepad","calculator","paint","settings","taskmanager"};
    static bool KnownLaunch(string action){return Array.IndexOf(launchIds,action)>=0;}
    static string DirectLaunch(string text){
        string request=System.Text.RegularExpressions.Regex.Replace(text.Trim().ToLowerInvariant(),@"\s+"," ").TrimEnd('.','!','?');
        var match=System.Text.RegularExpressions.Regex.Match(request,(string)Spoken["direct_launch"]);
        if(!match.Success)return null;
        foreach(var names in (Dictionary<string,object>)Spoken["launch_aliases"])if(((System.Collections.IEnumerable)names.Value).Cast<string>().Contains(match.Groups["app"].Value))return names.Key;
        return null;
    }
    static Dictionary<string,object> spoken;
    // Words that Yak understands in a request. They are in words.json, the same file that the worker reads.
    static Dictionary<string,object> Spoken {get {
        if(spoken==null)using(var reader=new StreamReader(typeof(Yak).Assembly.GetManifestResourceStream("words.json")))spoken=(Dictionary<string,object>)new System.Web.Script.Serialization.JavaScriptSerializer().DeserializeObject(reader.ReadToEnd());
        return spoken;
    }}
    void Launch(string action,bool proposed){
        string launchGoal=input.Text;
        if(!proposed)input.Clear();
        string title=L("yak."+action);
        string result=L("ui.stopped");
        Mood outcome=Mood.Halt;
        if(readOnlyMode.IsChecked==true)result=L("ui.change_blocked_in_read_only_mode");
        else if(action==lastTarget && linkedWindow!=0 && VisibleTarget(new IntPtr(linkedWindow))){
            if(!FocusLinked()){result=L("yak.target");}
            else{
            outcome=Mood.Happy;result=String.Format(L("agent.focus"),title);
            if(!proposed)RememberGoal(launchGoal);
            }
        }
        else if(autoApproveActions.IsChecked==true || askActions.IsChecked!=true || AskBox.Show(this,String.Format(L("yak.ask"),title),Title,MessageBoxButton.YesNo,
            MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes){
            try{
                string file=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe");
                string args="";
                switch(action){
                    case "explorer":break;
                    case "downloads":args="shell:Downloads";break;
                    case "desktop":args="shell:Desktop";break;
                    case "pictures":args="shell:My Pictures";break;
                    case "documents":args="shell:Personal";break;
                    case "calculator":file=Path.Combine(Environment.SystemDirectory,"calc.exe");break;
                    case "notepad":file=Path.Combine(Environment.SystemDirectory,"notepad.exe");break;
                    case "paint":file=Path.Combine(Environment.SystemDirectory,"mspaint.exe");break;
                    case "taskmanager":file=Path.Combine(Environment.SystemDirectory,"Taskmgr.exe");break;
                    case "settings":file="ms-settings:";break;
                    default:throw new InvalidOperationException();
                }
                if(args.Length>0)args="\""+args+"\"";
                var before=WindowSet();
                int launchedPid=0;
                using(var launched=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(file,args){UseShellExecute=true})){if(launched!=null)try{launchedPid=launched.Id;}catch(InvalidOperationException){}}
                HostLog("launch_dispatched");
                lastTarget=action;lastFolder="";
                if(action=="documents")lastFolder=Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                if(action=="pictures")lastFolder=Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
                if(action=="desktop")lastFolder=Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                if(action=="downloads")lastFolder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"Downloads");
                TrackLaunch(before,launchedPid);
                if(!proposed)RememberGoal(launchGoal);
                outcome=Mood.Happy;result=String.Format(L("yak.sent"),title);
            }catch(Exception){HostLog("launch_unconfirmed");outcome=Mood.Sigh;result=String.Format(L("yak.failed"),title);}
        }
        if(proposed){EndChat(result);Finish(outcome,result);}
        else{Turn(L("app.name"),result,false);State(outcome,result);}
        if(outcome==Mood.Happy)RefreshTargets();
    }
    void BeginChat(){
        beforeChat=WindowSet();
        currentGoal=fileLabel.Text.Length==0?input.Text:"";
        usage="";ratingTurn=begunTurn=madeThing="";if(!small)bubble.IsOpen=false;
        Turn(L("chat.you"),input.Text+(fileLabel.Text.Length==0?"":Environment.NewLine+fileLabel.Text),true,input.Text);
        inChat=true;pendingText=Turn(L("app.name"),L("task.wait"),false);BeginLive();
    }
    void EndChat(string answer){
        if(pendingText==null)return;
        Conclude(answer==null?L("chat.interrupted"):answer,Mood.Happy);
        if(answer==null)return;
        if(sceneChat && !sceneProduced && !String.IsNullOrWhiteSpace(currentGoal)){
            sceneDiscussion.Add(currentGoal);
            while(sceneDiscussion.Count>3)sceneDiscussion.RemoveAt(0);
        }
        RememberGoal(currentGoal);currentGoal="";
        Detach();
        if(preview.IsChecked==true && !small && !card.IsVisible && IsVisible){
            ShowBubble(L("app.name"),answer);
        }
    }
    void NewChat(){
        if(child!=null || speech!=null || openingMic)return;
        thread.Children.Clear();input.Clear();Detach();windows.SelectedIndex=-1;ForgetFailure();
        ResetContext();conversation=Guid.NewGuid().ToString("N");resumedChat=false;Open();ShowTools(false);status.Text="";ShowItemBar();
    }
    void MenuAction(ContextMenu menu,string key,Action action){
        var entry=new MenuItem {Header=L(key)};
        entry.Click+=delegate {if(child==null && !showingSetup && !openingMic && speech==null)action();};menu.Items.Add(entry);
    }
    public sealed class ArchivedTurn {
        public long id {get;set;}
        public string goal {get;set;}
        public string reply {get;set;}
        public string source {get;set;} public string label {get;set;}
    }
    public sealed class HistoryEntry {
        public string role {get;set;}
        public string text {get;set;}
        public double stamp {get;set;}
    }
    public sealed class HistoryConversation {
        public string id {get;set;}
        public string title {get;set;}
        public string preview {get;set;}
        public string tags {get;set;}
        public double stamp {get;set;}
        public HistoryEntry[] entries {get;set;}
    }
    readonly CheckBox useNotes=Option("notes.use");
    void Archive(){ShowChatHistory();}
    void ResumeChat(HistoryConversation selected){
        if(selected==null || String.IsNullOrWhiteSpace(selected.id))return;
        ResetContext();conversation=selected.id;resumedChat=true;
        thread.Children.Clear();input.Clear();Detach();windows.SelectedIndex=-1;pendingText=null;live=null;bubble.IsOpen=false;
        foreach(var entry in selected.entries ?? new HistoryEntry[0]){
            if(entry.role=="user"){Turn(L("chat.you"),entry.text,true);RememberGoal(entry.text);}
            else if(entry.role=="terminal")Turn(L("app.name"),entry.text,false);
        }
        Open();ShowTools(false);status.Text="";ShowItemBar();feed.ScrollToEnd();input.Focus();
    }
    void ShowChatHistory(){
        if(showingSetup || child!=null || speech!=null || loading || openingMic)return;
        StopWake();showingSetup=true;
        var win=new Window {Owner=this,Title=L("ui.history"),Width=790,Height=590,MinWidth=620,MinHeight=430,WindowStartupLocation=WindowStartupLocation.CenterScreen,Background=Ink("Page"),FontFamily=new FontFamily("Segoe UI"),FontSize=13};
        HistoryConversation resume=null;
        var root=new DockPanel {Margin=new Thickness(16)};win.Content=root;
        var heading=new TextBlock {Text=L("ui.history"),FontSize=23,FontWeight=FontWeights.Bold,Foreground=Ink("Text"),Margin=new Thickness(2,0,0,12)};
        DockPanel.SetDock(heading,Dock.Top);root.Children.Add(heading);
        var hint=new TextBlock {Text=L("history.open_hint"),Foreground=Ink("Soft"),Margin=new Thickness(2,0,0,12)};
        DockPanel.SetDock(hint,Dock.Top);root.Children.Add(hint);
        var continueButton=new ShownButton {Content=L("history.continue"),HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,12,0,0),IsEnabled=false};Dress(continueButton,Role.Primary);
        DockPanel.SetDock(continueButton,Dock.Bottom);root.Children.Add(continueButton);
        var find=new TextBox {Margin=new Thickness(0,0,0,10),Padding=new Thickness(6),ToolTip=L("history.find")};
        System.Windows.Automation.AutomationProperties.SetName(find,L("history.find"));
        DockPanel.SetDock(find,Dock.Top);root.Children.Add(find);
        var findLabel=new TextBlock {Text=L("history.find"),Foreground=Ink("Soft"),Margin=new Thickness(2,0,0,4)};
        DockPanel.SetDock(findLabel,Dock.Top);root.Children.Insert(root.Children.IndexOf(find),findLabel);
        var columns=new Grid();columns.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(270)});columns.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(1,GridUnitType.Star)});root.Children.Add(columns);
        var list=new ListBox {Background=Brushes.Transparent,BorderThickness=new Thickness(0),Margin=new Thickness(0,0,12,0),HorizontalContentAlignment=HorizontalAlignment.Stretch};
        ScrollViewer.SetHorizontalScrollBarVisibility(list,ScrollBarVisibility.Disabled);Grid.SetColumn(list,0);columns.Children.Add(list);
        var previewPanel=new StackPanel {Margin=new Thickness(8)};
        var previewScroll=new ScrollViewer {Content=previewPanel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Background=Ink("Page")};
        var previewBorder=new Border {Background=Ink("Page"),BorderBrush=Ink("Line"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(12),Child=previewScroll};
        Grid.SetColumn(previewBorder,1);columns.Children.Add(previewBorder);
        Action<HistoryConversation> show=delegate(HistoryConversation selected){
            previewPanel.Children.Clear();
            if(selected==null)return;
            previewPanel.Children.Add(new TextBlock {Text=Tongues.Tidy(selected.title),FontSize=18,FontWeight=FontWeights.SemiBold,Foreground=Ink("Text"),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4,4,4,12)});
            foreach(var entry in selected.entries ?? new HistoryEntry[0]){
                bool user=entry.role=="user";
                var message=new StackPanel {Margin=new Thickness(10)};
                message.Children.Add(new TextBlock {Text=L(user?"history.you":"history.yak"),FontWeight=FontWeights.Bold,Foreground=Ink("Accent"),Margin=new Thickness(0,0,0,5)});
                message.Children.Add(new TextBlock {Text=Tongues.Tidy(entry.text),TextWrapping=TextWrapping.Wrap,Foreground=Ink("Text")});
                previewPanel.Children.Add(new Border {Child=message,Background=Ink(user?"Chosen":"Side"),CornerRadius=new CornerRadius(10),Margin=new Thickness(0,0,0,9)});
            }
            previewScroll.ScrollToTop();
        };
        list.SelectionChanged+=delegate {
            var item=list.SelectedItem as ListBoxItem;continueButton.IsEnabled=item!=null;
            foreach(ListBoxItem row in list.Items){var frame=row.Content as Border;if(frame==null)continue;frame.BorderBrush=Ink(row==item?"Accent":"Line");frame.BorderThickness=new Thickness(row==item?2:1);frame.Background=Ink(row==item?"Chosen":"Page");}
            show(item==null?null:item.Tag as HistoryConversation);
        };
        find.TextChanged+=delegate {
            var words=find.Text.Split(new[]{' '},StringSplitOptions.RemoveEmptyEntries);
            foreach(ListBoxItem row in list.Items){
                var chat=row.Tag as HistoryConversation;if(chat==null)continue;
                var text=new StringBuilder(chat.title+" "+chat.tags);
                foreach(var entry in chat.entries ?? new HistoryEntry[0])text.Append(' ').Append(entry.text);
                var all=text.ToString();bool match=true;
                foreach(var word in words)if(all.IndexOf(word,StringComparison.OrdinalIgnoreCase)<0)match=false;
                row.Visibility=match?Visibility.Visible:Visibility.Collapsed;
            }
        };
        Action continueSelected=delegate {var item=list.SelectedItem as ListBoxItem;if(item==null)return;resume=item.Tag as HistoryConversation;win.Close();};
        continueButton.Click+=delegate {continueSelected();};
        list.MouseDoubleClick+=delegate(object sender,System.Windows.Input.MouseButtonEventArgs e){
            var node=e.OriginalSource as DependencyObject;
            while(node!=null && !(node is ListBoxItem))node=VisualTreeHelper.GetParent(node);
            if(node is ListBoxItem)continueSelected();
        };
        win.Loaded+=async delegate {
            previewPanel.Children.Add(new TextBlock {Text=L("task.wait"),Margin=new Thickness(12)});
            try{
                var raw=await SetupJob(PythonPath(),new {strings=labels,mode="chatHistory"},new TextBlock());
                var rows=json.Deserialize<HistoryConversation[]>(raw);
                previewPanel.Children.Clear();
                if(rows==null || rows.Length==0){previewPanel.Children.Add(new TextBlock {Text=L("history.empty"),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(12)});return;}
                foreach(var row in rows){
                    var card=new StackPanel {Margin=new Thickness(10)};
                    card.Children.Add(new TextBlock {Text=Tongues.Tidy(row.title),FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap,TextTrimming=TextTrimming.CharacterEllipsis,MaxHeight=42,Foreground=Ink("Text")});
                    card.Children.Add(new TextBlock {Text=new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc).AddSeconds(row.stamp).ToLocalTime().ToString("g"),FontSize=11,Foreground=Ink("Soft"),Margin=new Thickness(0,5,0,3)});
                    if(!String.IsNullOrEmpty(row.tags))card.Children.Add(new TextBlock {Text=row.tags,TextWrapping=TextWrapping.Wrap,FontSize=11,Foreground=Ink("Accent"),Margin=new Thickness(0,0,0,3)});
                    card.Children.Add(new TextBlock {Text=row.preview,TextWrapping=TextWrapping.Wrap,TextTrimming=TextTrimming.CharacterEllipsis,MaxHeight=36,Foreground=Ink("Soft")});
                    list.Items.Add(new ListBoxItem {Content=new Border {Child=card,Background=Ink("Page"),BorderBrush=Ink("Line"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(10),Margin=new Thickness(0,0,0,8)},Tag=row,Padding=new Thickness(0),BorderThickness=new Thickness(0),Background=Brushes.Transparent});
                }
                list.SelectedIndex=0;
            }catch(Exception){previewPanel.Children.Clear();previewPanel.Children.Add(new TextBlock {Text=L("chat.failed"),Margin=new Thickness(12)});}
        };
        try{win.ShowDialog();}finally{CancelSetupJob();showingSetup=false;}
        if(resume!=null)ResumeChat(resume);
    }
    public sealed class MemoryPerson {public string key {get;set;} public string name {get;set;}}
    public sealed class MemoryRow {
        public long id {get;set;} public string kind {get;set;} public string person {get;set;} public string program {get;set;}
        public string title {get;set;} public string body {get;set;} public string view {get;set;} public string status {get;set;}
        public string source {get;set;} public int ok {get;set;} public int fail {get;set;} public double stamp {get;set;}
    }
    public sealed class MemoryScreen {public MemoryPerson[] people {get;set;} public MemoryRow[] rows {get;set;}}
    static Button MemoryButton(string caption,string color,Action action){
        var button=new ShownButton {Content=caption,Background=Ink(color),Margin=new Thickness(0,0,8,0)};
        Dress(button,color=="Accent"?Role.Primary:color=="Danger"?Role.Danger:Role.Second);
        button.Click+=delegate {action();};return button;
    }
    static Border MemoryBadge(string text,string back,string fore){
        return new Border {Background=Ink(back),CornerRadius=new CornerRadius(9),Padding=new Thickness(8,2,8,2),Margin=new Thickness(0,0,6,4),Child=new TextBlock {Text=text,FontSize=11,FontWeight=FontWeights.SemiBold,Foreground=Ink(fore)}};
    }
    // What Yak remembers, by person, general and by program. Every action works with the keyboard and with a screen reader.
    void ShowMemories(){
        if(showingSetup || child!=null || speech!=null || loading || openingMic)return;
        var python=PythonPath();
        StopWake();showingSetup=true;
        var win=new Window {Owner=this,Title=L("notes.title"),Width=940,Height=660,MinWidth=700,MinHeight=460,WindowStartupLocation=WindowStartupLocation.CenterScreen,Background=Ink("Page"),FontFamily=new FontFamily("Segoe UI"),FontSize=13};
        var root=new DockPanel {Margin=new Thickness(18)};win.Content=root;
        var top=new DockPanel {Margin=new Thickness(0,0,0,12)};DockPanel.SetDock(top,Dock.Top);root.Children.Add(top);
        var headings=new StackPanel();
        headings.Children.Add(new TextBlock {Text=L("notes.title"),FontSize=23,FontWeight=FontWeights.Bold,Foreground=Ink("Text")});
        headings.Children.Add(new TextBlock {Text=L("mem.help"),Foreground=Ink("Soft"),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,3,0,0)});
        var addButton=MemoryButton(L("mem.add"),"Accent",delegate {});addButton.Margin=new Thickness(12,0,0,0);addButton.VerticalAlignment=VerticalAlignment.Center;
        DockPanel.SetDock(addButton,Dock.Right);top.Children.Add(addButton);top.Children.Add(headings);
        var report=new TextBlock {Foreground=Ink("Soft"),Margin=new Thickness(2,10,0,0),TextWrapping=TextWrapping.Wrap};
        System.Windows.Automation.AutomationProperties.SetLiveSetting(report,System.Windows.Automation.AutomationLiveSetting.Polite);
        DockPanel.SetDock(report,Dock.Bottom);root.Children.Add(report);
        var columns=new Grid();columns.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(215)});columns.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(1,GridUnitType.Star)});root.Children.Add(columns);
        var groups=new ListBox {Background=Brushes.Transparent,BorderThickness=new Thickness(0),Margin=new Thickness(0,0,14,0),HorizontalContentAlignment=HorizontalAlignment.Stretch};
        System.Windows.Automation.AutomationProperties.SetName(groups,L("mem.groups"));
        ScrollViewer.SetHorizontalScrollBarVisibility(groups,ScrollBarVisibility.Disabled);columns.Children.Add(groups);
        var right=new DockPanel();Grid.SetColumn(right,1);columns.Children.Add(right);
        var findLabel=new TextBlock {Text=L("mem.find"),Foreground=Ink("Soft"),Margin=new Thickness(2,0,0,4)};DockPanel.SetDock(findLabel,Dock.Top);right.Children.Add(findLabel);
        var find=new TextBox {Padding=new Thickness(8,6,8,6),Margin=new Thickness(0,0,0,12)};
        System.Windows.Automation.AutomationProperties.SetName(find,L("mem.find"));DockPanel.SetDock(find,Dock.Top);right.Children.Add(find);
        var cards=new StackPanel();right.Children.Add(new ScrollViewer {Content=cards,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled});
        const int page=6;int most=page;MemoryScreen data=null;string group="all";bool filling=false;string launcher="";
        Func<string,string> nameOf=delegate(string key){
            if(key=="*")return L("mem.general");
            foreach(var person in data.people)if(person.key==(key??""))return person.name;
            return String.IsNullOrEmpty(key)?L("mem.unnamed"):key;
        };
        Func<MemoryRow,bool> personal=delegate(MemoryRow row){return row.kind=="person" || row.kind=="matter";};
        Func<MemoryRow,string> groupOf=delegate(MemoryRow row){return personal(row)?row.person=="*"?"general":"person:"+(row.person??""):row.kind=="method" && String.IsNullOrEmpty(row.program)?"general":"program:"+(row.program??"").ToLowerInvariant();};
        // What the person marked or taught, by how far it has come.
        Func<MemoryRow,string> learningOf=delegate(MemoryRow row){return row.kind=="verdict"?"learn:"+row.status:row.kind=="taught"?row.status=="active"?"learn:open":row.status=="learned"?"learn:learned":"":"";};
        Func<string,string> programName=delegate(string program){return program.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)?program.Substring(0,program.Length-4):program;};
        Action draw=null;Func<string,MemoryRow,string,string,string,Task> change=null;
        Action<StackPanel,MemoryRow> edit=delegate(StackPanel host,MemoryRow row){
            host.Children.Clear();
            var title=new TextBox {Text=row==null?"":row.title,MaxLength=200,Padding=new Thickness(7,5,7,5),Margin=new Thickness(0,3,0,9)};
            var body=new TextBox {Text=row==null?"":row.body,MaxLength=5000,MinHeight=70,MaxHeight=220,TextWrapping=TextWrapping.Wrap,AcceptsReturn=true,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Padding=new Thickness(7,5,7,5),Margin=new Thickness(0,3,0,9)};
            var owner=new ComboBox {IsEditable=true,ToolTip=L("mem.owner_hint"),Margin=new Thickness(0,3,0,11),MinWidth=190,HorizontalAlignment=HorizontalAlignment.Left,Padding=new Thickness(7,4,7,4)};
            var keys=new List<string>();foreach(var person in data.people){keys.Add(person.key);owner.Items.Add(person.name);}
            if(!keys.Contains("")){keys.Insert(0,"");owner.Items.Insert(0,L("mem.unnamed"));}
            keys.Add("*");owner.Items.Add(L("mem.general"));
            string preset=row!=null?row.person??"":group.StartsWith("person:")?group.Substring(7):group=="general"?"*":"";
            owner.SelectedIndex=Math.Max(0,keys.IndexOf(preset));
            System.Windows.Automation.AutomationProperties.SetName(title,L("mem.topic"));System.Windows.Automation.AutomationProperties.SetName(body,L("mem.text"));System.Windows.Automation.AutomationProperties.SetName(owner,L("mem.owner"));
            host.Children.Add(new TextBlock {Text=L("mem.topic"),Foreground=Ink("Soft")});host.Children.Add(title);
            host.Children.Add(new TextBlock {Text=L("mem.text"),Foreground=Ink("Soft")});host.Children.Add(body);
            if(row==null || personal(row)){host.Children.Add(new TextBlock {Text=L("mem.owner")+" · "+L("mem.owner_hint"),Foreground=Ink("Soft"),TextWrapping=TextWrapping.Wrap});host.Children.Add(owner);}
            var actions=Row();host.Children.Add(actions);
            actions.Children.Add(MemoryButton(L("ui.save"),"Accent",async delegate {
                if(title.Text.Trim()=="" || body.Text.Trim()==""){report.Text=L("mem.empty_fields");return;}
                await change(row==null?"noteAdd":"noteEdit",row,title.Text,body.Text,owner.SelectedIndex>=0 && owner.Text==(string)owner.Items[owner.SelectedIndex] && (keys[owner.SelectedIndex]=="" && owner.Text==L("mem.unnamed") || keys[owner.SelectedIndex]=="*")?keys[owner.SelectedIndex]:owner.Text.Trim());
            }));
            actions.Children.Add(MemoryButton(L("mem.cancel"),"Soft",delegate {draw();}));
            title.Focus();
        };
        Func<StackPanel> card=delegate {
            var panel=new StackPanel {Margin=new Thickness(14,12,14,12)};
            cards.Children.Add(new Border {Child=panel,Background=Ink("Page"),BorderBrush=Ink("Line"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(12),Margin=new Thickness(0,0,8,10)});
            return panel;
        };
        draw=delegate {
            cards.Children.Clear();if(data==null)return;
            var words=find.Text.Split(new[]{' '},StringSplitOptions.RemoveEmptyEntries);int shown=0;
            int found=0;
            // What belongs to people comes first. A long list is shown in short parts.
            foreach(var item in data.rows.OrderBy(r=>personal(r)?0:1)){
                var row=item;if(group.StartsWith("learn:")?learningOf(row)!=group:row.kind=="verdict" || group!="all" && groupOf(row)!=group)continue;
                string belongs=personal(row)?nameOf(row.person):String.IsNullOrEmpty(row.program)?L("mem.general"):programName(row.program);
                string all=row.title+" "+row.view+" "+belongs;bool match=true;
                foreach(var word in words)if(all.IndexOf(word,StringComparison.OrdinalIgnoreCase)<0)match=false;
                if(!match)continue;
                found++;if(found>most)continue;
                shown++;var panel=card();
                var badges=new WrapPanel();panel.Children.Add(badges);
                badges.Children.Add(MemoryBadge(belongs,personal(row)?"Chosen":"info",personal(row)?"Accent":"infoText"));
                badges.Children.Add(MemoryBadge(L("memory.kind."+row.kind),"Side","Soft"));
                if(row.kind=="taught" && row.status=="active")badges.Children.Add(MemoryBadge(L("memory.status.open"),"warn","warnText"));
                else if(row.status=="learned")badges.Children.Add(MemoryBadge(L("memory.status.learned"),"info","infoText"));
                else if(row.status!="active")badges.Children.Add(MemoryBadge(L("memory.status."+row.status),row.status=="failed"?"bad":"warn",row.status=="failed"?"Danger":"warnText"));
                var heading=new TextBlock {Text=row.kind=="map"?programName(row.title):Tongues.Tidy(row.title),FontSize=15,FontWeight=FontWeights.SemiBold,Foreground=Ink("Text"),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,3,0,3)};
                Direction(heading,heading.Text);panel.Children.Add(heading);
                if(row.view!=row.title){
                    var text=new TextBlock {Text=row.view,TextWrapping=TextWrapping.Wrap,TextTrimming=TextTrimming.CharacterEllipsis,MaxHeight=56,FontSize=14,Foreground=Ink("Text"),Margin=new Thickness(0,0,0,4)};
                    Direction(text,row.view);panel.Children.Add(text);
                    if(row.view.Length>200 || row.view.Split('\n').Length>3){
                        var more=new ShownButton {Content=L("mem.more"),Background=Brushes.Transparent,BorderThickness=new Thickness(0),Foreground=Ink("Accent"),HorizontalAlignment=HorizontalAlignment.Left,Padding=new Thickness(0,2,8,4)};
                        more.Click+=delegate {bool open=Double.IsInfinity(text.MaxHeight);text.MaxHeight=open?56:Double.PositiveInfinity;more.Content=L(open?"mem.more":"mem.less");};panel.Children.Add(more);
                    }
                }
                string origin=L("memory.source."+row.source)+" · "+new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc).AddSeconds(row.stamp).ToLocalTime().ToString("d");
                if(row.kind=="method" || row.kind=="site")origin+=" · "+String.Format(L("memory.counts"),row.ok,row.fail)+" · "+String.Format(L("memory.confidence"),(row.ok+1)*100/(row.ok+row.fail+2));
                panel.Children.Add(new TextBlock {Text=origin,FontSize=11,Foreground=Ink("Soft"),Margin=new Thickness(0,2,0,8)});
                var actions=Row();panel.Children.Add(actions);
                if(row.kind!="verdict" && row.kind!="map" && row.kind!="method" && row.kind!="lesson" && row.kind!="site"){
                    var change1=MemoryButton(L("mem.edit"),"Accent",delegate {edit(panel,row);});
                    System.Windows.Automation.AutomationProperties.SetName(change1,L("mem.edit")+" "+row.title);actions.Children.Add(change1);
                }
                if(row.kind=="program")actions.Children.Add(MemoryButton(L("gen.bind"),"Soft",async delegate {
                    var picker=new Microsoft.Win32.OpenFileDialog {Filter=L("gen.exe")+"|*.exe",CheckFileExists=true};
                    if(picker.ShowDialog(win)!=true)return;
                    launcher=picker.FileName;await change("noteBind",row,row.title,row.body,"");launcher="";
                }));
                if(row.kind=="verdict")continue;
                var remove=MemoryButton(L("chat.delete"),"Danger",delegate {
                    actions.Children.Clear();
                    actions.Children.Add(new TextBlock {Text=L("mem.sure"),VerticalAlignment=VerticalAlignment.Center,Foreground=Ink("Danger"),FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,10,0)});
                    actions.Children.Add(MemoryButton(L("mem.yes_delete"),"Danger",async delegate {await change("noteDelete",row,row.title,row.body,"");}));
                    var keep=MemoryButton(L("mem.keep"),"Soft",delegate {draw();});actions.Children.Add(keep);keep.Focus();
                });
                Dress(remove,Role.Second);remove.Style=Lettering("Danger");
                System.Windows.Automation.AutomationProperties.SetName(remove,L("chat.delete")+" "+row.title);actions.Children.Add(remove);
            }
            if(found>shown){
                var further=MemoryButton(String.Format(L("mem.next"),Math.Min(page,found-shown)),"Accent",delegate {most+=page;draw();});further.FontSize=15;further.Padding=new Thickness(22,10,22,10);further.HorizontalAlignment=HorizontalAlignment.Left;cards.Children.Add(further);
            }
            if(shown==0)cards.Children.Add(new TextBlock {Text=L(words.Length>0?"mem.none_found":"mem.none"),Foreground=Ink("Soft"),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4)});
            report.Text=String.Format(L("mem.count_of"),shown,found);
        };
        Action fill=delegate {
            filling=true;groups.Items.Clear();
            var counts=new Dictionary<string,int>();foreach(var row in data.rows){int n;string stage=learningOf(row);if(stage!=""){counts.TryGetValue(stage,out n);counts[stage]=n+1;}if(row.kind=="verdict")continue;string key=groupOf(row);counts.TryGetValue(key,out n);counts[key]=n+1;}
            Action<string> section=delegate(string text){groups.Items.Add(new ListBoxItem {Content=new TextBlock {Text=text,FontSize=11,FontWeight=FontWeights.Bold,Foreground=Ink("Soft")},IsEnabled=false,Focusable=false,Margin=new Thickness(0,10,0,2)});};
            Action<string,string,int> entry=delegate(string key,string text,int count){
                var line=new DockPanel();var number=new TextBlock {Text=count.ToString(),Foreground=Ink("Soft")};DockPanel.SetDock(number,Dock.Right);line.Children.Add(number);
                line.Children.Add(new TextBlock {Text=text,TextTrimming=TextTrimming.CharacterEllipsis,Foreground=Ink("Text"),FontWeight=FontWeights.SemiBold});
                var item=new ListBoxItem {Content=line,Tag=key,Padding=new Thickness(9,7,9,7)};System.Windows.Automation.AutomationProperties.SetName(item,text+" "+count);
                groups.Items.Add(item);if(key==group)groups.SelectedItem=item;
            };
            entry("all",L("mem.all"),data.rows.Count(r=>r.kind!="verdict"));
            section(L("mem.people"));
            var people=new List<string>();foreach(var person in data.people)people.Add(person.key);
            foreach(var key in counts.Keys)if(key.StartsWith("person:") && !people.Contains(key.Substring(7)))people.Add(key.Substring(7));
            foreach(var key in people){int n;counts.TryGetValue("person:"+key,out n);entry("person:"+key,nameOf(key),n);}
            section(L("mem.shared"));int general;counts.TryGetValue("general",out general);entry("general",L("mem.general"),general);
            var programs=new List<string>();foreach(var key in counts.Keys)if(key.StartsWith("program:"))programs.Add(key);programs.Sort(StringComparer.OrdinalIgnoreCase);
            if(programs.Count>0)section(L("mem.programs"));
            foreach(var key in programs)entry(key,key=="program:"?L("mem.general"):programName(key.Substring(8)),counts[key]);
            section(L("mem.learning"));
            foreach(var stage in new[]{"wrong","worked","handled","open","learned"}){int n;counts.TryGetValue("learn:"+stage,out n);entry("learn:"+stage,L("mem.learn."+stage),n);}
            if(groups.SelectedItem==null){group="all";groups.SelectedIndex=0;}
            filling=false;draw();
        };
        Func<Task> load=async delegate {
            data=json.Deserialize<MemoryScreen>(await SetupJob(python,new {strings=labels,apiKey="",mode="memoryScreen"},report));fill();
        };
        change=async delegate(string op,MemoryRow row,string title,string body,string person){
            root.IsEnabled=false;report.Text=L("task.wait");string result="mem.saved";
            try{
                await SetupJob(python,new {strings=labels,apiKey="",mode=op,launcher=launcher,rowId=row==null?0:row.id,oldGoal=row==null?"":row.title,oldReply=row==null?"":row.body,newGoal=title,newReply=body,newPerson=person},report);
                await load();if(op=="noteDelete")result="mem.deleted";
            }catch(Exception){result="chat.failed";}
            finally{root.IsEnabled=true;}
            report.Text=L(result);
        };
        addButton.Click+=delegate {
            if(data==null)return;
            var panel=new StackPanel {Margin=new Thickness(14,12,14,12)};
            draw();cards.Children.Insert(0,new Border {Child=panel,Background=Ink("Page"),BorderBrush=Ink("Accent"),BorderThickness=new Thickness(2),CornerRadius=new CornerRadius(12),Margin=new Thickness(0,0,8,10)});
            edit(panel,null);
        };
        groups.SelectionChanged+=delegate {var item=groups.SelectedItem as ListBoxItem;if(filling || item==null || item.Tag==null)return;group=(string)item.Tag;most=page;draw();};
        find.TextChanged+=delegate {most=page;draw();};
        win.PreviewKeyDown+=delegate(object sender,System.Windows.Input.KeyEventArgs e){if(e.Key==System.Windows.Input.Key.Escape){e.Handled=true;win.Close();}};
        win.Loaded+=async delegate {
            report.Text=L("task.wait");
            try{await load();find.Focus();}catch(Exception){report.Text=L("chat.failed");}
        };
        try{win.ShowDialog();}finally{CancelSetupJob();showingSetup=false;}
    }
    void ManageArchive(bool notes){
        if(showingSetup || child!=null || speech!=null || loading || openingMic)return;
        var python=PythonPath();
        StopWake();showingSetup=true;
        var win=new Window {Owner=this,Title=L(notes?"notes.title":"chat.archive"),Width=490,Height=540,WindowStartupLocation=WindowStartupLocation.CenterScreen};
        var panel=new StackPanel {Margin=new Thickness(14)};
        win.Content=new ScrollViewer {Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        var pick=new ComboBox {DisplayMemberPath=notes?"label":"goal"};
        var goal=new TextBox {MaxLength=1600,Height=76,TextWrapping=TextWrapping.Wrap,AcceptsReturn=true,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        var reply=new TextBox {MaxLength=5000,Height=225,TextWrapping=TextWrapping.Wrap,AcceptsReturn=true,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        var report=new TextBlock {TextWrapping=TextWrapping.Wrap};
        if(notes)panel.Children.Add(new TextBlock {Text=L("notes.help"),TextWrapping=TextWrapping.Wrap});
        var sourceInfo=new TextBlock {TextWrapping=TextWrapping.Wrap};
        panel.Children.Add(pick);panel.Children.Add(goal);panel.Children.Add(reply);
        if(notes)panel.Children.Add(sourceInfo);
        var actions=Row();panel.Children.Add(actions);panel.Children.Add(report);
        pick.SelectionChanged+=delegate {
            var t=pick.SelectedItem as ArchivedTurn;
            goal.Text=t==null?"":t.goal;reply.Text=t==null?"":t.reply;
            sourceInfo.Text=t==null?"":t.source??"";
        };
        string chosenLauncher="";
        Func<string,System.Threading.Tasks.Task> refresh=async delegate(string mode){
            var t=pick.SelectedItem as ArchivedTurn;
            if(mode!="archive" && mode!="noteAdd" && (t==null || AskBox.Show(win,L("chat.change"),Title,MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes))return;
            panel.IsEnabled=false;report.Text=L("task.wait");
            try{
                string op=notes?(mode=="archive"?"notes":mode=="revise"?"noteEdit":mode=="eraseTurn"?"noteDelete":mode):mode;
                string raw=await SetupJob(python,new {strings=labels,apiKey="",mode=op,launcher=chosenLauncher,rowId=t==null?0:t.id,oldGoal=t==null?"":t.goal,
                    oldReply=t==null?"":t.reply,newGoal=goal.Text,newReply=reply.Text},report);
                var rows=json.Deserialize<ArchivedTurn[]>(raw);
                pick.ItemsSource=rows;pick.SelectedIndex=rows.Length==0?-1:0;
                report.Text=String.Format(L("chat.count"),rows.Length);
                if(!notes && mode!="archive"){ResetContext();conversation=Guid.NewGuid().ToString("N");thread.Children.Clear();bubble.IsOpen=false;}
            }catch(Exception){report.Text=L("chat.failed");}
            finally{panel.IsEnabled=true;}
        };
        Add(actions,L("ui.save"),async delegate {await refresh("revise");});
        Add(actions,L("chat.delete"),async delegate {await refresh("eraseTurn");});
        if(notes){
            Add(actions,L("gen.bind"),async delegate {
                if(pick.SelectedItem==null)return;
                var picker=new Microsoft.Win32.OpenFileDialog {Filter=L("gen.exe")+"|*.exe",CheckFileExists=true};
                if(picker.ShowDialog(win)==true){chosenLauncher=picker.FileName;await refresh("noteBind");chosenLauncher="";}
            });
            Add(actions,L("notes.new"),delegate {pick.SelectedIndex=-1;goal.Clear();reply.Clear();goal.Focus();});
            Add(actions,L("notes.add"),async delegate {await refresh("noteAdd");});
        }
        else Add(actions,L("chat.export"),delegate {
            try{
                Directory.CreateDirectory(home);
                var path=Path.Combine(home,"history-"+Guid.NewGuid().ToString("N")+".json");
                File.WriteAllText(path,json.Serialize(pick.ItemsSource));report.Text=path;
            }catch(Exception){report.Text=L("chat.failed");}
        });
        win.Loaded+=async delegate {await refresh("archive");};
        try{win.ShowDialog();}finally{CancelSetupJob();showingSetup=false;}
    }
    void ExportConversation(){ExportReport(false);}
    async void ExportFeedback(){
        if(child!=null || showingSetup || loading || openingMic || speech!=null)return;
        if(AskBox.Show(this,L("diag.feedback_notice"),Title,MessageBoxButton.OKCancel,MessageBoxImage.Information)!=MessageBoxResult.OK)return;
        var dialog=new Microsoft.Win32.SaveFileDialog {Title=L("diag.feedback"),FileName="HeyYak-Feedback",Filter="JSON|*.json",AddExtension=true,OverwritePrompt=true};
        if(dialog.ShowDialog(this)!=true)return;
        showingSetup=true;
        try{
            status.Text=L("task.wait");
            status.Text=await SetupJob(PythonPath(),new {strings=labels,mode="exportConversation",conversation=conversation,exportPath=dialog.FileName,exportMode="feedback"},status);
        }catch(Exception){status.Text=L("diag.failed");}
        finally{showingSetup=false;CancelSetupJob();}
    }
    void ShowTaskTiming(){
        try{
            var folder=Path.Combine(home,"Logs","Private");string latest=null;
            if(Directory.Exists(folder))foreach(var file in Directory.GetFiles(folder,"Task-*.txt"))if(latest==null || String.CompareOrdinal(file,latest)>0)latest=file;
            if(latest==null){status.Text=L("timing.none");return;}
            System.Diagnostics.Process.Start("notepad.exe","\""+latest+"\"");
        }catch(Exception){status.Text=L("timing.none");}
    }
    async void ExportReport(bool support){
        if(child!=null || showingSetup || loading || openingMic || speech!=null)return;
        var dialog=new Microsoft.Win32.SaveFileDialog {Title=L(support?"diag.support":"diag.export"),FileName=support?"HeyYak-Support":"HeyYak-Private",Filter=L(support?"diag.zip":"diag.filters").Replace('¦','|'),FilterIndex=support?1:2,AddExtension=true,OverwritePrompt=true};
        if(AskBox.Show(this,L(support?"diag.safe":"diag.notice"),Title,MessageBoxButton.OKCancel,MessageBoxImage.Information)!=MessageBoxResult.OK)return;
        if(dialog.ShowDialog(this)!=true)return;
        showingSetup=true;
        try{
            status.Text=L("task.wait");
            string[] modes={"conversation","diagnostic"};
            await SetupJob(PythonPath(),new {strings=labels,mode="exportConversation",conversation=conversation,exportPath=dialog.FileName,exportMode=support?"support":modes[dialog.FilterIndex-1]},status);
            status.Text=L("diag.saved")+" · "+dialog.FileName;
        }catch(Exception){status.Text=L("diag.failed");}
        finally{showingSetup=false;CancelSetupJob();}
    }

    bool yakCheck=true;string imageChoice="",videoChoice="",visionChoice="",storyChoice="",yakChoice="",yakWay="",yakSvg="",yakStyle="",imageOptions="",videoOptions="",scenePrompt="",pendingScene="",lastMediaModel="";
    bool imageUseMain,videoUseMain;
    string MediaSettingsFile(){return Path.Combine(home,"media-preferences.json");}
    void UpdateMediaChoice(){
        generationButton.Content=L("word.media");
        generationButton.ToolTip=L("gen.image")+" · "+imageChoice+Environment.NewLine+L("gen.video")+" · "+videoChoice;
    }
    void SaveMediaChoice(){
        UpdateMediaChoice();
        try{
            Directory.CreateDirectory(home);
            File.WriteAllText(MediaSettingsFile(),json.Serialize(new[]{imageChoice,videoChoice,visionChoice,storyChoice,imageUseMain.ToString(),videoUseMain.ToString(),yakChoice,yakWay,yakSvg,yakStyle,yakCheck.ToString()}));
        }catch(Exception){status.Text=L("chat.failed");}
    }
    Border BrainCard(UIElement content){
        return new Border {Background=Ink("Page"),BorderBrush=Ink("Line"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(10),Padding=new Thickness(13),Margin=new Thickness(0,0,0,9),Child=content};
    }
    TextBlock BrainHeading(string key){return new TextBlock {Text=L(key),FontSize=16,FontWeight=FontWeights.SemiBold,Foreground=Ink("Text"),Margin=new Thickness(0,0,0,7)};}
    void BuildBrainPages(StackPanel host,StackPanel main,StackPanel local){
        var tabs=new WrapPanel {Margin=new Thickness(0,0,0,10)};
        var pages=new StackPanel[7];var buttons=new Button[7];
        var names=new[]{"brain.main","brain.vision","brain.image","brain.video","brain.story","brain.yak","brain.local"};
        for(int i=0;i<pages.Length;i++){
            int page=i;pages[i]=new StackPanel {Visibility=i==0?Visibility.Visible:Visibility.Collapsed};
            buttons[i]=new ShownButton {Content=L(names[i]),Margin=new Thickness(0,0,5,5),Padding=new Thickness(8,6,8,6),Background=i==0?Ink("Accent"):Ink("Side"),Foreground=i==0?Ink("OnAccent"):Ink("Text"),BorderThickness=new Thickness(0)};
            buttons[i].Click+=delegate {for(int n=0;n<pages.Length;n++){pages[n].Visibility=n==page?Visibility.Visible:Visibility.Collapsed;buttons[n].Background=n==page?Ink("Accent"):Ink("Side");buttons[n].Foreground=n==page?Ink("OnAccent"):Ink("Text");}};
            tabs.Children.Add(buttons[i]);
        }
        host.Children.Add(tabs);
        var mainContent=new StackPanel();mainContent.Children.Add(BrainHeading("brain.main"));
        while(main.Children.Count>0){var item=main.Children[0];main.Children.RemoveAt(0);mainContent.Children.Add(item);}
        pages[0].Children.Add(BrainCard(mainContent));
        pages[1].Children.Add(BrainModelRole("brain.vision","brain.vision_help",true));
        pages[2].Children.Add(BrainMediaRole("brain.image","brain.image_help",false));
        pages[3].Children.Add(BrainMediaRole("brain.video","brain.video_help",true));
        pages[4].Children.Add(BrainModelRole("brain.story","brain.story_help",false));
        var localContent=new StackPanel();localContent.Children.Add(BrainHeading("brain.local"));
        // First what most people come for: finding and downloading a model, in the model studio. Yak's own small model and the expert controls come after it.
        localContent.Children.Add(new TextBlock {Text=L("local.page_help"),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(3,4,3,8)});
        var find=Add(localContent,L("local.find_models"),delegate {OpenStudio("--find");});find.Background=Ink("Accent");find.Foreground=Brushes.White;find.FontWeight=FontWeights.SemiBold;
        string own=ManagedInstallStatus();localContent.Children.Add(new TextBlock {Text=own,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(3,12,3,8)});
        if(own==L("local.installed") || own==L("local.running"))Add(localContent,L("local.repair"),ShowManagedSetup);else Add(localContent,L("local.managed"),ShowManagedSetup);
        localContent.Children.Add(new TextBlock {Text=L("local.expert_help"),TextWrapping=TextWrapping.Wrap,Opacity=.75,Margin=new Thickness(3,14,3,4)});
        while(local.Children.Count>0){var item=local.Children[0];local.Children.RemoveAt(0);localContent.Children.Add(item);}
        pages[5].Children.Add(BrainYakRole());
        pages[6].Children.Add(BrainCard(localContent));
        foreach(var page in pages)host.Children.Add(page);
    }
    Border BrainModelRole(string title,string help,bool visionRole){
        var body=new StackPanel();body.Children.Add(BrainHeading(title));
        body.Children.Add(new TextBlock {Text=L(help),TextWrapping=TextWrapping.Wrap,Foreground=Ink("Soft"),Margin=new Thickness(0,0,0,9)});
        var field=new TextBox {Text=visionRole?visionChoice:storyChoice,Padding=new Thickness(6),Margin=new Thickness(0,6,0,6)};
        var mainBox=new Tick {Content=L("brain.use_main"),IsChecked=field.Text.Length==0,Margin=new Thickness(0,0,0,5)};
        field.IsEnabled=mainBox.IsChecked!=true;
        mainBox.Click+=delegate {field.IsEnabled=mainBox.IsChecked!=true;if(mainBox.IsChecked==true){field.Text="";if(visionRole)visionChoice="";else storyChoice="";SaveMediaChoice();}};
        body.Children.Add(mainBox);
        body.Children.Add(new TextBlock {Text=L("brain.model_id"),Foreground=Ink("Soft")});body.Children.Add(field);
        field.TextChanged+=delegate {if(visionRole)visionChoice=field.Text.Trim();else storyChoice=field.Text.Trim();};
        field.LostFocus+=delegate {SaveMediaChoice();};
        Add(body,L("brain.find_model"),delegate {PickBrainRole(visionRole,delegate(string id){field.Text=id;mainBox.IsChecked=false;field.IsEnabled=true;SaveMediaChoice();});});
        return BrainCard(body);
    }
    // The model that draws clothes and things for Yak. Until one is chosen here, the model for pictures does it.
    string YakModel(){return yakWay=="svg"?yakSvg:yakChoice.Length>0?yakChoice:imageUseMain?"":imageChoice;}
    Border BrainYakRole(){
        var body=new StackPanel();body.Children.Add(BrainHeading("brain.yak"));
        body.Children.Add(new TextBlock {Text=L("brain.yak_help"),TextWrapping=TextWrapping.Wrap,Foreground=Ink("Soft"),Margin=new Thickness(0,0,0,12)});
        var way=new ComboBox {Margin=new Thickness(0,4,0,4),HorizontalAlignment=HorizontalAlignment.Left,MinWidth=300};way.Items.Add(L("brain.yak_picture"));way.Items.Add(L("brain.yak_svg"));way.SelectedIndex=yakWay=="svg"?1:0;
        System.Windows.Automation.AutomationProperties.SetName(way,L("brain.yak_way"));
        var about=new TextBlock {TextWrapping=TextWrapping.Wrap,Foreground=Ink("Soft"),Margin=new Thickness(0,0,0,10)};
        var same=new Tick {Content=L("brain.use_image"),IsChecked=yakChoice.Length==0,Margin=new Thickness(0,0,0,8)};
        var selected=new TextBlock {TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,8)};
        var style=new TextBox {Text=yakStyle,AcceptsReturn=true,Height=64,MaxLength=600,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Padding=new Thickness(6),Margin=new Thickness(0,4,0,0)};
        System.Windows.Automation.AutomationProperties.SetName(style,L("brain.yak_style"));
        Action show=delegate {bool svg=yakWay=="svg";about.Text=L(svg?"brain.yak_svg_help":"brain.yak_picture_help");same.Visibility=svg?Visibility.Collapsed:Visibility.Visible;same.IsChecked=yakChoice.Length==0;selected.Text=L("brain.selected")+" · "+(YakModel().Length>0?YakModel():L("brain.none"));};
        way.SelectionChanged+=delegate {yakWay=way.SelectedIndex==1?"svg":"";SaveMediaChoice();show();};
        same.Click+=delegate {if(same.IsChecked==true)yakChoice="";SaveMediaChoice();show();};
        style.LostKeyboardFocus+=delegate {yakStyle=style.Text.Trim();SaveMediaChoice();};
        style.TextChanged+=delegate {yakStyle=style.Text.Trim();};
        body.Children.Add(new TextBlock {Text=L("brain.yak_way")});body.Children.Add(way);body.Children.Add(about);body.Children.Add(same);body.Children.Add(selected);
        Add(body,L("brain.find_model"),delegate {if(yakWay=="svg")PickBrainRole(false,delegate(string id){yakSvg=id;SaveMediaChoice();});else PickGeneration("yak");show();});
        var check=new Tick {Content=new TextBlock {Text=L("brain.yak_check"),TextWrapping=TextWrapping.Wrap},IsChecked=yakCheck,Margin=new Thickness(0,14,0,2)};System.Windows.Automation.AutomationProperties.SetName(check,L("brain.yak_check"));
        check.Click+=delegate {yakCheck=check.IsChecked==true;SaveMediaChoice();};body.Children.Add(check);body.Children.Add(new TextBlock {Text=L("brain.yak_check_help"),TextWrapping=TextWrapping.Wrap,Foreground=Ink("Soft")});
        body.Children.Add(new TextBlock {Text=L("brain.yak_style"),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,14,0,0)});body.Children.Add(style);
        body.IsVisibleChanged+=delegate {show();};show();
        return BrainCard(body);
    }
    Border BrainMediaRole(string title,string help,bool video){
        var body=new StackPanel();body.Children.Add(BrainHeading(title));
        body.Children.Add(new TextBlock {Text=L(help),TextWrapping=TextWrapping.Wrap,Foreground=Ink("Soft"),Margin=new Thickness(0,0,0,9)});
        var selected=new TextBlock {Text=L("brain.selected")+" · "+(video?videoChoice:imageChoice),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,4,0,8)};
        var mainBox=new Tick {Content=L("brain.use_main"),IsChecked=video?videoUseMain:imageUseMain,Margin=new Thickness(0,0,0,8)};
        mainBox.Click+=delegate {if(video)videoUseMain=mainBox.IsChecked==true;else imageUseMain=mainBox.IsChecked==true;SaveMediaChoice();};
        body.Children.Add(mainBox);body.Children.Add(selected);
        Add(body,L("brain.find_model"),delegate {PickGeneration(video?"video":"image");mainBox.IsChecked=video?videoUseMain:imageUseMain;selected.Text=L("brain.selected")+" · "+(video?videoChoice:imageChoice);});
        return BrainCard(body);
    }
    void PickBrainRole(bool visionRole,Action<string> selected){
        if(showingSetup || child!=null || openingMic || loading)return;
        var win=new Window {Owner=this,Title=L(visionRole?"brain.vision":"brain.story"),Width=470,Height=550,WindowStartupLocation=WindowStartupLocation.CenterScreen};
        var panel=new DockPanel {Margin=new Thickness(14)};win.Content=panel;
        var top=new StackPanel();DockPanel.SetDock(top,Dock.Top);panel.Children.Add(top);
        var search=new TextBox {Padding=new Thickness(6),Margin=new Thickness(0,0,0,8)};top.Children.Add(search);
        var report=new TextBlock {Text=L("task.wait"),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,8)};top.Children.Add(report);
        var list=new ListBox();var models=new System.Collections.Generic.List<string>();
        Action refresh=delegate {list.Items.Clear();foreach(string id in models)if(id.IndexOf(search.Text.Trim(),StringComparison.OrdinalIgnoreCase)>=0)list.Items.Add(id);report.Text=L(visionRole?"brain.vision_help":"brain.story_help")+" · "+list.Items.Count;};
        search.TextChanged+=delegate {refresh();};
        var controls=Row();DockPanel.SetDock(controls,Dock.Bottom);panel.Children.Add(controls);
        Action choose=delegate {if(list.SelectedItem==null)return;selected((string)list.SelectedItem);win.Close();};
        Add(controls,L("gen.pick"),delegate {choose();});list.MouseDoubleClick+=delegate {choose();};panel.Children.Add(list);
        win.Loaded+=async delegate {try{var raw=await SetupJob(PythonPath(),new {strings=labels,mode="catalog",provider=3,apiKey="",role=visionRole?"vision":"story"},report);models.AddRange(json.Deserialize<string[]>(raw));refresh();search.Focus();}catch(Exception){report.Text=L("catalog.network");}};
        StopWake();showingSetup=true;try{win.ShowDialog();}finally{CancelSetupJob();showingSetup=false;}
    }
    string MediaKey(){
        if(provider.SelectedIndex==3)return secret.Password;
        try{return Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(KeyPath(3)),Entropy(3),DataProtectionScope.CurrentUser));}
        catch(Exception){return "";}
    }
    readonly System.Collections.Generic.List<string> sceneTurns=new System.Collections.Generic.List<string>();
    readonly System.Collections.Generic.List<string> sceneDiscussion=new System.Collections.Generic.List<string>();
    string sceneImage="",sceneRequest="",sceneAnchor="";
    bool sceneProduced,sceneChat,newScenePending;
    void ClearScene(){
        sceneTurns.Clear();sceneDiscussion.Clear();scenePrompt=pendingScene=lastMediaModel="";sceneImage="";sceneRequest="";sceneAnchor="";sceneProduced=false;sceneChat=false;
    }
    void SceneResult(string path,bool video){
        if(!sceneChat)return;
        if(!sceneProduced){
            sceneProduced=true;scenePrompt=pendingScene;
            if(newScenePending){sceneTurns.Clear();sceneDiscussion.Clear();sceneAnchor="";newScenePending=false;}
            if(sceneAnchor.Length==0)sceneAnchor=pendingScene;
            foreach(string line in sceneDiscussion)sceneTurns.Add(line);
            sceneDiscussion.Clear();
            sceneTurns.Add(sceneRequest);
            while(sceneTurns.Count>10)sceneTurns.RemoveAt(1);
        }
        sceneImage=video?"":Path.GetFileName(path);
    }
    Button generationButton;
    void PickGeneration(){PickGeneration("image");}
    void PickGeneration(string initialCategory){
        if(showingSetup || child!=null || openingMic || loading)return;

        var win=new Window {Owner=this,Title=L("gen.title"),Width=460,Height=570,WindowStartupLocation=WindowStartupLocation.CenterScreen};
        var panel=new DockPanel {Margin=new Thickness(14)};
        win.Content=panel;
        var header=new StackPanel();
        DockPanel.SetDock(header,Dock.Top);panel.Children.Add(header);
        var actions=Row();header.Children.Add(actions);if(initialCategory=="yak")actions.Visibility=Visibility.Collapsed;
        var search=new TextBox {Margin=new Thickness(0,8,0,8),Padding=new Thickness(6)};
        var report=new TextBlock {Text=L("task.wait"),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,4,0,6)};
        var list=new ListBox();
        var models=new System.Collections.Generic.Dictionary<string,string>();
        string category=initialCategory;
        Action refresh=delegate {
            list.Items.Clear();
            foreach(var id in new System.Collections.Generic.SortedSet<string>(models.Keys)){
                if((models[id]=="video"?"video":"image")==(category=="yak"?"image":category) && id.IndexOf(search.Text.Trim(),StringComparison.OrdinalIgnoreCase)>=0)list.Items.Add(id);
            }
            report.Text=L(category=="video"?"gen.video":category=="yak"?"brain.yak":"gen.image")+" · "+list.Items.Count+" · "+(category=="video"?videoChoice:category=="yak"?yakChoice:imageChoice)+Environment.NewLine+L("scene.info");
        };
        TextBox options=null;
        Add(actions,L("gen.image"),delegate {category="image";options.Text=imageOptions;refresh();});
        Add(actions,L("gen.video"),delegate {category="video";options.Text=videoOptions;refresh();});
        Add(actions,L("scene.disable"),delegate {imageChoice=videoChoice=imageOptions=videoOptions="";imageUseMain=videoUseMain=false;SaveMediaChoice();win.Close();});
        Add(actions,L("scene.new"),delegate {ClearScene();win.Close();status.Text=L("scene.reset");});
        options=new TextBox {Text=category=="video"?videoOptions:imageOptions,AcceptsReturn=true,Height=65,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,TextWrapping=TextWrapping.Wrap};
        var advanced=new Expander {Header=L("gen.options"),Content=options,ToolTip=L("gen.example")};
        header.Children.Add(search);header.Children.Add(advanced);header.Children.Add(report);
        var buttons=Row();DockPanel.SetDock(buttons,Dock.Bottom);panel.Children.Add(buttons);
        Action select=delegate {
            if(list.SelectedItem==null)return;
            if(category=="yak"){yakChoice=(string)list.SelectedItem;SaveMediaChoice();win.Close();return;}
            if(category=="video"){videoChoice=(string)list.SelectedItem;videoOptions=options.Text.Trim();videoUseMain=false;}
            else{imageChoice=(string)list.SelectedItem;imageOptions=options.Text.Trim();imageUseMain=false;}
            if(provider.SelectedIndex==3 && models.ContainsKey(model.Text.Trim()))model.Text=L("router.auto_id");
            SaveMediaChoice();
            win.Close();
        };
        Add(buttons,L("gen.pick"),delegate {select();});
        Add(buttons,L("gen.folder"),delegate {
            try{var folder=Path.Combine(home,"Generated");Directory.CreateDirectory(folder);System.Diagnostics.Process.Start("explorer.exe","\""+folder+"\"");}
            catch(Exception){report.Text=L("gen.failed");}
        });
        panel.Children.Add(list);
        search.TextChanged+=delegate {refresh();};
        list.MouseDoubleClick+=delegate {select();};
        win.Loaded+=async delegate {
            try{
                var raw=await SetupJob(PythonPath(),new {strings=labels,mode="catalog",provider=3,apiKey="",mediaOnly=true},report);
                models=json.Deserialize<System.Collections.Generic.Dictionary<string,string>>(raw);refresh();search.Focus();
            }catch(Exception){report.Text=L("catalog.network");}
        };
        StopWake();showingSetup=true;
        try{win.ShowDialog();}finally{CancelSetupJob();showingSetup=false;}
    }

    void GeneratedCard(string path,bool video){
        try{
            if(!String.Equals(Path.GetDirectoryName(Path.GetFullPath(path)),Path.Combine(home,"Generated"),StringComparison.OrdinalIgnoreCase)
                || !File.Exists(path) || Path.GetExtension(path)!=(video?".mp4":".png"))throw new InvalidDataException();
            var parent=HolderOf(pendingText);
            if(parent==null)return;
            var controls=Row();
            if(video){
                var player=new MediaElement {LoadedBehavior=MediaState.Manual,UnloadedBehavior=MediaState.Close,Stretch=Stretch.Uniform,Width=255,Height=180};
                player.MediaFailed+=delegate {status.Text=L("gen.codec");};
                player.MediaEnded+=delegate {player.Stop();};
                player.Unloaded+=delegate {player.Close();};
                player.Source=new Uri(path);parent.Children.Add(player);
                Add(controls,L("gen.play"),delegate {player.Play();});
                Add(controls,L("gen.pause"),delegate {player.Pause();});
            }else{
                var source=new BitmapImage();source.BeginInit();source.CacheOption=BitmapCacheOption.OnLoad;
                source.DecodePixelWidth=640;source.UriSource=new Uri(path);source.EndInit();source.Freeze();
                var previewImage=new System.Windows.Controls.Image {Source=source,Width=255,MaxHeight=350,Stretch=Stretch.Uniform};
                parent.Children.Add(previewImage);
            }
            Add(controls,L("gen.open"),delegate {
                try{System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path){UseShellExecute=true});}
                catch(Exception){status.Text=L("gen.failed");}
            });
            Add(controls,L("ui.save"),delegate {
                var dialog=new Microsoft.Win32.SaveFileDialog {FileName=Path.GetFileName(path),DefaultExt=Path.GetExtension(path),AddExtension=true};
                if(dialog.ShowDialog(this)==true){
                    try{File.Copy(path,dialog.FileName,true);}catch(Exception){status.Text=L("gen.failed");}
                }
            });
            parent.Children.Add(controls);
            var branch=sceneTurns.ToArray();
            var branchImage=video?"":Path.GetFileName(path);
            var branchPrompt=scenePrompt;var branchModel=lastMediaModel;
            Add(parent,L("scene.continue"),delegate {
                if(child!=null)return;
                ClearScene();sceneTurns.AddRange(branch);sceneImage=branchImage;
                scenePrompt=branchPrompt;sceneAnchor=branchPrompt;lastMediaModel=branchModel;
                status.Text=L("scene.ready");input.Focus();
            });
            feed.ScrollToEnd();
        }catch(Exception){status.Text=L("gen.failed");}
    }

    bool oneSnapshot;
    void ChatPanel(){
        bubble.PlacementTarget=pet;
        dismiss.Tick+=delegate {bubble.IsOpen=false;dismiss.Stop();};
        Closed+=delegate {dismiss.Stop();bubble.IsOpen=false;};
        IsVisibleChanged+=delegate {if(!IsVisible)bubble.IsOpen=false;};
        var talk=new StackPanel {Margin=new Thickness(24,10,22,16)};talk.Children.Add(welcome);talk.Children.Add(thread);talk.Children.Add(askPanel);talk.Children.Add(alerts);feed.Content=talk;
        var bar=footer;
        generationButton=new ShownButton();
        try{
            var choices=json.Deserialize<string[]>(File.ReadAllText(MediaSettingsFile()));
            if(choices.Length>=2){imageChoice=choices[0]??"";videoChoice=choices[1]??"";}
            if(choices.Length>=6){visionChoice=choices[2]??"";storyChoice=choices[3]??"";Boolean.TryParse(choices[4],out imageUseMain);Boolean.TryParse(choices[5],out videoUseMain);}
            if(choices.Length>=7)yakChoice=choices[6]??"";
            if(choices.Length>=10){yakWay=choices[7]??"";yakSvg=choices[8]??"";yakStyle=choices[9]??"";}
            if(choices.Length>=11)Boolean.TryParse(choices[10],out yakCheck);
        }catch(Exception){}
        UpdateMediaChoice();
        Add(settings,L("scene.settings"),PickGeneration);
        bar.Children.Add(fileLabel);
        var detachButton=Add(bar,L("chat.detach"),delegate {if(child==null)Detach();});
        Icon(detachButton,"glyph.close","issue.closeFile");
        detachButton.Visibility=Visibility.Collapsed;
        var fileWatch=System.ComponentModel.DependencyPropertyDescriptor.FromProperty(TextBlock.TextProperty,typeof(TextBlock));
        EventHandler updateFile=delegate {detachButton.Visibility=footer.Visibility=fileLabel.Text.Length==0?Visibility.Collapsed:Visibility.Visible;};
        fileWatch.AddValueChanged(fileLabel,updateFile);
        Closed+=delegate {fileWatch.RemoveValueChanged(fileLabel,updateFile);};
        intentSearch.ToolTip=L("intent.search_notice");
        var searchFile=Path.Combine(home,"search-mode.txt");int searchChoice=1;
        try{if(File.Exists(searchFile) && (!Int32.TryParse(File.ReadAllText(searchFile).Trim(),out searchChoice) || searchChoice<0 || searchChoice>3))searchChoice=1;}catch(Exception){searchChoice=1;}
        intentSearch.SelectedIndex=searchChoice;
        intentSearch.SelectionChanged+=delegate {try{Directory.CreateDirectory(home);File.WriteAllText(searchFile,intentSearch.SelectedIndex.ToString());}catch(Exception){status.Text=L("chat.failed");}};
        var advisorRow=Row();advisorRow.Children.Add(new TextBlock {Text=L("intent.search_mode"),VerticalAlignment=VerticalAlignment.Center});
        advisorRow.Children.Add(intentSearch);settings.Children.Add(advisorRow);
        diagnosticCapture.IsChecked=true;diagnosticCapture.ToolTip=L("diag.notice");
        settings.Children.Add(diagnosticCapture);
        Add(settings,L("diag.folder"),delegate {
            try {
                var folder=Path.Combine(home,"Logs");
                Directory.CreateDirectory(folder);
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(folder){UseShellExecute=true});
            } catch(Exception){status.Text=L("diag.failed");}
        });
        Add(settings,L("diag.support"),delegate {ExportReport(true);});
        Add(settings,L("diag.export"),ExportConversation);
        Add(settings,L("costs.title"),ShowUsage);
        Add(settings,L("timing.open"),ShowTaskTiming);
        Add(settings,L("clicks.title"),ShowClickLab);
        var vault=Row();credentials.Children.Add(vault);
        Add(vault,L("chat.store"),delegate {Vault(false);});
        Add(vault,L("chat.remove"),delegate {Vault(true);});
        Add(settings,L("chat.archive"),Archive);
        var offFile=Path.Combine(home,"notes-off.flag");
        useNotes.IsChecked=!File.Exists(offFile);
        useNotes.ToolTip=L("notes.help");
        useNotes.Click+=delegate {
            try{
                Directory.CreateDirectory(home);
                if(useNotes.IsChecked==true)File.Delete(offFile);
                else File.WriteAllText(offFile,"1");
            }catch(Exception){useNotes.IsChecked=!File.Exists(offFile);status.Text=L("chat.failed");}
        };
        settings.Children.Add(useNotes);
        Add(settings,L("notes.title"),ShowMemories);
        settings.Children.Insert(0,feelings);settings.Children.Insert(0,preview);settings.Children.Insert(0,tone);
        secret.PasswordChanged+=delegate {ResetContext();thread.Children.Clear();bubble.IsOpen=false;};
        model.TextChanged+=delegate {ForgetWindow();recentGoals.Clear();lastTarget=lastFolder=currentGoal="";bubble.IsOpen=false;};
        AllowDrop=true;
        PreviewDragOver+=delegate(object sender,DragEventArgs e){
            e.Effects=child==null && e.Data.GetDataPresent(DataFormats.FileDrop)?DragDropEffects.Copy:DragDropEffects.None;e.Handled=true;
        };
        PreviewDrop+=delegate(object sender,DragEventArgs e){
            e.Handled=true;
            var files=e.Data.GetData(DataFormats.FileDrop) as string[];
            if(files!=null && files.Length==1)Attach(files[0]);
            else status.Text=L("chat.badFile");
        };
        var menu=new ContextMenu();pet.ContextMenu=menu;
        MenuAction(menu,"chat.new",NewChat);
        MenuAction(menu,"diag.support",delegate {ExportReport(true);});
        MenuAction(menu,"diag.export",ExportConversation);
        MenuAction(menu,"diag.feedback",ExportFeedback);
        MenuAction(menu,"costs.title",ShowUsage);
        MenuAction(menu,"timing.open",ShowTaskTiming);
        MenuAction(menu,"ui.mic",delegate {ListenAside();});
        MenuAction(menu,"chat.capture",delegate {Open();ShowTools(true);targetSection.IsExpanded=true;oneSnapshot=vision.IsChecked!=true;vision.IsChecked=true;status.Text=L("ui.image_may_include_private_data");});
        MenuAction(menu,"chat.tasks",delegate {Open();ShowTools(true);planPanel.IsExpanded=true;planPanel.BringIntoView();});
        MenuAction(menu,"ui.settings",delegate {Open();ShowSettings();});
        MenuAction(menu,"ui.hide",HideIdle);
    }
}
