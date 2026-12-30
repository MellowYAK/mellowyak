// User-facing text must use translation keys only, including English. Edit language resources first.
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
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
    const string DeveloperModeEnv="HEYYAK_DEVELOPER_MODE";
    static readonly string prefsFile=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"HeyYak","preferences.txt");
    static int language;
    static readonly System.Collections.Generic.Dictionary<string,string> labels=new System.Collections.Generic.Dictionary<string,string>();
    static string L(string key) { string value; return labels.TryGetValue(key,out value)?value.Replace("\\n","\n"):"["+key+"]"; }
    // Built in from the VERSION file, so the display always matches the build.
    static readonly string appVersion=ReadVersion();
    static string ReadVersion(){
        using(var stream=System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("VERSION"))
        using(var reader=new StreamReader(stream))return reader.ReadToEnd().Trim();
    }
    static Yak() {
        var all=Tongues.Load(prefsFile,labels);language=Tongues.Language;
        // What Yak says while he works follows the language of the request, so these texts are kept in every language.
        foreach(var own in all.Keys.Where(k=>k.StartsWith("he.")).ToArray()){string[] each;string key=own.Substring(3);if(!all.TryGetValue(key,out each))continue;labels["en."+key]=each[0];labels["ru."+key]=each[1];labels["ar."+key]=each[3];}
    }
    readonly ComboBox locale=new ComboBox { ItemsSource=new[]{L("locale.en"),L("locale.ru"),L("locale.he"),L("locale.ar")},SelectedIndex=language };
    readonly ComboBox voice=new ComboBox { DisplayMemberPath="Description" };
    enum Mood { Rest, Listen, Think, Work, Ask, Happy, Sigh, Halt }
    Mood mood;
    readonly BitmapSource[] frames = new BitmapSource[20];
    readonly BitmapSource[] desktopYakFrames=new BitmapSource[8];
    BitmapSource desktopYakListening;
    readonly BitmapSource[] settingsYaks=new BitmapSource[7];
    BitmapSource calmYak,listenYak;
    readonly DispatcherTimer clock = new DispatcherTimer(DispatcherPriority.Render), deadline = new DispatcherTimer();
    readonly Stopwatch elapsed = Stopwatch.StartNew();
    readonly ScaleTransform breath = new ScaleTransform();
    readonly Image pet = new Image { Width=160, Height=160, Cursor=System.Windows.Input.Cursors.Hand,VerticalAlignment=VerticalAlignment.Bottom,Margin=new Thickness(0,0,0,-8) };
    readonly Image petFace = new Image {Width=160,Height=160,VerticalAlignment=VerticalAlignment.Bottom,Margin=new Thickness(0,0,0,-8),IsHitTestVisible=false,Opacity=0};
    readonly Image petEyes = new Image {Width=160,Height=160,VerticalAlignment=VerticalAlignment.Bottom,Margin=new Thickness(0,0,0,-8),IsHitTestVisible=false,Opacity=0};
    readonly Image petMouth = new Image {Width=160,Height=160,VerticalAlignment=VerticalAlignment.Bottom,Margin=new Thickness(0,0,0,-8),IsHitTestVisible=false,Opacity=0};
    readonly CheckBox quiet = new Tick { Content=L("ui.reduce_motion"), Margin=new Thickness(6) };
    readonly Forms.NotifyIcon tray = new Forms.NotifyIcon();
    readonly StackPanel pane = new StackPanel(), settings = new StackPanel(), controls = Row();
    readonly ComboBox tabList=new ComboBox {Width=160,Margin=new Thickness(3)};
    readonly TextBox criterion=new TextBox { MaxLength=240,Margin=new Thickness(4) };
    readonly TextBox input = new TextBox(), model = new TextBox { Text="qwen2.5:7b" };
    readonly ComboBox windows = new ComboBox { Margin=new Thickness(3) };
    readonly TextBlock status = new TextBlock { TextWrapping=TextWrapping.Wrap, Margin=new Thickness(5) };
    readonly Border card = new Border { Background=Ink("Side"), CornerRadius=new CornerRadius(20), BorderBrush=Ink(Hairline), BorderThickness=new Thickness(1),
        Width=460, Margin=new Thickness(4), Visibility=Visibility.Collapsed };
    readonly string home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"HeyYak");
    readonly JavaScriptSerializer json = new JavaScriptSerializer {MaxJsonLength=12582912};
    Process child,warmCore;
    System.Threading.EventWaitHandle workerCancelEvent;
    bool cooperativeStopping;
    bool cancelPending,timeoutPending,authoritativeTerminal;
    static bool TerminalEvent(string kind){return kind=="answer" || kind=="utility" || kind=="providerError" || kind=="error" || kind=="dependency" || kind=="blocked" || kind=="launch" || kind=="chooseWindow" || kind=="unknown" || kind=="changed" || kind=="repeat" || kind=="readonly" || kind=="limit" || kind=="catalogError";}
    string warmPython="";
    bool coreReady,terminalActive;
    SpeechRecognitionEngine speech;
    bool approved, openingMic;
    bool mutationUncertain=true;
    string pending;
    readonly CheckBox readOnlyMode = new Tick { Content=L("ui.read_only"), Margin=new Thickness(5) };
    readonly ListBox activity = new ListBox { MaxHeight=82, BorderThickness=new Thickness(0), Background=Brushes.Transparent };
    string workerPhase="start";
    string runTag="",audioTag="";
    void HostLog(string stage) {
        try {
            var now=DateTimeOffset.Now;
            var folder=Path.Combine(home,"Logs");
            int pid=child==null?0:child.Id;
            var record=new {time=now.ToString("o"),worker=pid,run=stage.StartsWith("audio_",StringComparison.Ordinal)?audioTag:runTag,stage=stage,phase=workerPhase,approved=approved};
            Later.Append(Path.Combine(folder,"host-"+now.ToString("yyyyMMdd")+"-"+System.Diagnostics.Process.GetCurrentProcess().Id+".jsonl"),json.Serialize(record)+Environment.NewLine);
        } catch(Exception) {}
    }
    /// <summary>An outside agent answers instead of the configured model. Set only by the environment that started Yak; the worker checks the address and token.</summary>
    static readonly bool OutsideBrain=!String.IsNullOrEmpty(Environment.GetEnvironmentVariable("HEY_YAK_BRAIN_URL")) || !String.IsNullOrEmpty(Environment.GetEnvironmentVariable("HEY_YAK_BRAIN_TOKEN"));
    /// <summary>A step after which the model may be asked again. An outside agent can need minutes; Stop still works at once.</summary>
    void StepTimeout(int seconds){TimeoutAfter(OutsideBrain?Math.Max(seconds,930):seconds);}
    void TimeoutAfter(int seconds) {
        deadline.Stop();
        deadline.Interval=TimeSpan.FromSeconds(seconds);
        deadline.Start();
    }
    int voiceId;
    readonly StackPanel reviewRow=new StackPanel { Orientation=Orientation.Vertical };
    Button acknowledgeReview, observedReview, absentReview, riskReview, revokeReview;
    string reviewToken, reviewDetail;
    async void RecordOutcome(string outcome){
        var p=child;
        if(p==null || reviewToken==null) return;
        if(outcome=="acknowledged_unknown" && (acknowledgeReview==null || acknowledgeReview.Visibility!=Visibility.Visible))return;
        if(outcome=="accept_risk" && riskReview.Visibility!=Visibility.Visible)return;
        if(outcome=="revoke_risk" && revokeReview.Visibility!=Visibility.Visible)return;
        var key=reviewToken; reviewToken=null;
        State(Mood.Work,L("task.wait"));
        try { await Write(p,new {review=key,outcome=outcome}); }
        catch { if(child==p) Finish(Mood.Sigh,L("ui.worker_disconnected")); }
    }
    void ConfirmRisk(){
        if(reviewToken==null || riskReview.Visibility!=Visibility.Visible)return;
        var dialog=new Window { Owner=this, Title=L("review.risk_title"), Width=510, SizeToContent=SizeToContent.Height,
            MaxHeight=SystemParameters.WorkArea.Height*0.85, WindowStartupLocation=WindowStartupLocation.CenterOwner,
            ResizeMode=ResizeMode.NoResize, ShowInTaskbar=false };
        var panel=new DockPanel { Margin=new Thickness(14) };
        var buttons=new WrapPanel { Margin=new Thickness(0,8,0,0) };
        DockPanel.SetDock(buttons,Dock.Bottom);panel.Children.Add(buttons);
        AddRiskButton(buttons,L("review.risk_accept"),delegate { dialog.DialogResult=true; });
        var cancel=AddRiskButton(buttons,L("review.risk_cancel"),delegate { dialog.DialogResult=false; });
        AddRiskButton(buttons,L("review.risk_known"),delegate { dialog.DialogResult=false; });
        panel.Children.Add(new ScrollViewer { VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
            Content=new TextBlock { Text=reviewDetail,TextWrapping=TextWrapping.Wrap } });
        dialog.Content=panel;dialog.Loaded+=delegate {cancel.Focus();};
        if(dialog.ShowDialog()==true)RecordOutcome("accept_risk");
    }
    static Button AddRiskButton(WrapPanel row,string caption,Action action){
        var b=new ShownButton {Content=caption,Margin=new Thickness(2),Padding=new Thickness(6)};
        b.Click+=delegate {action();};row.Children.Add(b);return b;
    }
    void ConfirmRevokeRisk(){
        if(reviewToken==null || revokeReview.Visibility!=Visibility.Visible)return;
        if(AskBox.Show(this,L("review.risk_revoke_confirm"),L("review.risk_revoke"),
            MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)==MessageBoxResult.Yes)
            RecordOutcome("revoke_risk");
    }
    Button accept, send, mic, stop;
    static StackPanel Row() { return new StackPanel { Orientation=Orientation.Horizontal }; }
    static Button Add(Panel row,string caption,Action action) {
        var b=new ShownButton { Content=caption, Margin=new Thickness(2), Padding=new Thickness(6,5,6,5),
            FontSize=14,MinHeight=40 };
        Dress(b,Role.Second);b.FontSize=14;b.MinHeight=40;b.Click+=delegate { action(); }; row.Children.Add(b); return b;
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
    void SettingsAtlas(){
        using(var stream=typeof(Yak).Assembly.GetManifestResourceStream("settings_yaks.png")){
            var bmp=BitmapFrame.Create(stream,BitmapCreateOptions.None,BitmapCacheOption.OnLoad);
            int width=bmp.PixelWidth/3,height=bmp.PixelHeight/2;
            for(int i=0;i<6;i++){
                var tile=new CroppedBitmap(bmp,new Int32Rect((i%3)*width,(i/3)*height,width,height));
                tile.Freeze();settingsYaks[i]=tile;
            }
        }
        using(var stream=typeof(Yak).Assembly.GetManifestResourceStream("settings_advanced_yak.png")){
            var bmp=BitmapFrame.Create(stream,BitmapCreateOptions.None,BitmapCacheOption.OnLoad);
            bmp.Freeze();settingsYaks[6]=bmp;
        }
    }
    void DesktopYakAtlas(){
        using(var stream=typeof(Yak).Assembly.GetManifestResourceStream("desktop_yak_listening.png")){
            var bmp=BitmapFrame.Create(stream,BitmapCreateOptions.None,BitmapCacheOption.OnLoad);
            var pixels=new FormatConvertedBitmap(bmp,PixelFormats.Bgra32,null,0);
            int width=bmp.PixelWidth,height=bmp.PixelHeight,stride=width*4;
            var data=new byte[stride*height];pixels.CopyPixels(data,stride,0);
            int left=width,top=height,right=0,bottom=0;
            for(int y=0;y<height;y++)for(int x=0;x<width;x++)if(data[y*stride+x*4+3]>24){left=Math.Min(left,x);right=Math.Max(right,x);top=Math.Min(top,y);bottom=Math.Max(bottom,y);}
            if(left>right){left=top=0;right=width-1;bottom=height-1;}
            var box=new Int32Rect(left,top,right-left+1,bottom-top+1);
            var crop=new CroppedBitmap(bmp,box);listenYak=crop;double scale=Math.Min(138.0/box.Width,145.0/box.Height);
            var drawing=new DrawingVisual();
            using(var dc=drawing.RenderOpen())dc.DrawImage(crop,new Rect(80-box.Width*scale/2,155-box.Height*scale,box.Width*scale,box.Height*scale));
            var frame=new RenderTargetBitmap(160,160,96,96,PixelFormats.Pbgra32);frame.Render(drawing);frame.Freeze();desktopYakListening=frame;
        }
        using(var stream=typeof(Yak).Assembly.GetManifestResourceStream("desktop_yak_states.png")){
            var bmp=BitmapFrame.Create(stream,BitmapCreateOptions.None,BitmapCacheOption.OnLoad);
            int width=bmp.PixelWidth/4,height=bmp.PixelHeight/2;
            var crops=new BitmapSource[desktopYakFrames.Length];
            var bounds=new Int32Rect[desktopYakFrames.Length];
            int maxWidth=1,maxHeight=1;
            for(int i=0;i<desktopYakFrames.Length;i++){
                var tile=new CroppedBitmap(bmp,new Int32Rect((i%4)*width,(i/4)*height,width,height));
                var pixels=new FormatConvertedBitmap(tile,PixelFormats.Bgra32,null,0);
                int stride=width*4;
                var data=new byte[stride*height];pixels.CopyPixels(data,stride,0);
                int left=width,top=height,right=0,bottom=0;
                for(int y=0;y<height;y++)for(int x=0;x<width;x++)if(data[y*stride+x*4+3]>24){
                    left=Math.Min(left,x);right=Math.Max(right,x);top=Math.Min(top,y);bottom=Math.Max(bottom,y);
                }
                if(left>right){left=top=0;right=width-1;bottom=height-1;}
                var box=new Int32Rect(left,top,right-left+1,bottom-top+1);
                bounds[i]=box;crops[i]=new CroppedBitmap(tile,box);if(i==0)calmYak=crops[i];
                maxWidth=Math.Max(maxWidth,box.Width);maxHeight=Math.Max(maxHeight,box.Height);
            }
            double scale=Math.Min(146.0/maxWidth,150.0/maxHeight);
            for(int i=0;i<desktopYakFrames.Length;i++){
                var box=bounds[i];
                var drawing=new DrawingVisual();
                using(var dc=drawing.RenderOpen())dc.DrawImage(crops[i],new Rect(80-box.Width*scale/2,155-box.Height*scale,box.Width*scale,box.Height*scale));
                var frame=new RenderTargetBitmap(160,160,96,96,PixelFormats.Pbgra32);
                frame.Render(drawing);frame.Freeze();desktopYakFrames[i]=frame;
            }
        }
    }
    static readonly int[][] poses = {
        new[]{0}, new[]{4,4,5,5,5,6,5,4,7,7}, new[]{11,11,11,9,9,11},
        new[]{8,9,10,9,8,10,9,11}, new[]{5,5,7,7}, new[]{19}, new[]{12,13,14,15}, new[]{1}
    };
    readonly DockPanel shellView=new DockPanel();
    readonly Grid pages=new Grid();
    readonly StackPanel workTools=new StackPanel();
    readonly ScrollViewer toolPage=new ScrollViewer {VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Visibility=Visibility.Collapsed};
    readonly ScrollViewer settingsPage=new ScrollViewer {VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
    // Wraps, because the notices together are often wider than the window and the last one was cut off.
    readonly WrapPanel alerts=new WrapPanel();
    readonly StackPanel footer=Row();
    readonly TextBlock modeLabel=new TextBlock {TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center,FontWeight=FontWeights.SemiBold,Foreground=Ink("warnText"),Margin=new Thickness(4)};
    string failureText="";
    Button detailsButton,reviewButton,gear,toolsButton,historyButton;
    readonly StackPanel welcome=new StackPanel();
    readonly TextBlock inputHint=new TextBlock {Text=L("compose.empty"),TextWrapping=TextWrapping.Wrap,FontSize=16,Foreground=Ink(InkSoft),Margin=new Thickness(9,0,6,0),VerticalAlignment=VerticalAlignment.Center,IsHitTestVisible=false};
    // What an empty conversation shows: what Yak is for, and examples that need one press.
    void BuildWelcome(){
        welcome.Children.Add(Portrait(settingsYaks[0],186,Mood.Happy,true));
        var title=Words(L("welcome.title"),26,InkMain,true);title.TextAlignment=TextAlignment.Center;title.Margin=new Thickness(0,0,0,18);welcome.Children.Add(title);
        foreach(var key in new[]{"welcome.try_open","welcome.try_screen","welcome.try_web"}){
            string words=L(key);
            // An example only fills the field. The person can still change it before it is sent.
            var line=Press(welcome,key,Role.Soft,delegate {if(child!=null || input.IsReadOnly)return;input.Text=words;input.CaretIndex=words.Length;input.Focus();});
            var inside=new DockPanel();var next=new TextBlock {Text=L("glyph.next"),FontFamily=new FontFamily("Segoe MDL2 Assets"),FontSize=13,Foreground=Ink(Teal),VerticalAlignment=VerticalAlignment.Center};DockPanel.SetDock(next,Dock.Right);inside.Children.Add(next);inside.Children.Add(new TextBlock {Text=words,TextWrapping=TextWrapping.Wrap});
            line.Content=inside;line.HorizontalContentAlignment=HorizontalAlignment.Stretch;line.MinHeight=56;line.Padding=new Thickness(18,10,16,10);line.Margin=new Thickness(0,0,0,10);
        }
        thread.LayoutUpdated+=delegate {var wanted=thread.Children.Count==0?Visibility.Visible:Visibility.Collapsed;if(welcome.Visibility!=wanted)welcome.Visibility=wanted;};
    }
    void ShowInputHint(){inputHint.Visibility=input.Text.Length==0 && !input.IsReadOnly?Visibility.Visible:Visibility.Collapsed;RefreshWriting();}
    static bool RightToLeftText(string value){
        foreach(char c in value??""){
            if(!Char.IsLetter(c))continue;
            var bidi=System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c);
            if(bidi==System.Globalization.UnicodeCategory.ModifierLetter)continue;
            return (c>=0x590 && c<=0x8ff) || (c>=0xfb1d && c<=0xfdff) || (c>=0xfe70 && c<=0xfefc);
        }
        return Tongues.FromRight;
    }
    static string DisplayMessage(string value){
        if(!RightToLeftText(value))return value;
        // Keep trailing path separators and URL punctuation with the Latin run.
        // The original editor text, model payload and stored conversation stay untouched.
        return System.Text.RegularExpressions.Regex.Replace(value,@"(?i)(?:https?://|[a-z]:\\|www\.)[^\s\u0590-\u08ff]+|[a-z]:\\|[a-z0-9_.+-]+@[a-z0-9_.-]+",delegate(System.Text.RegularExpressions.Match m){
            return "\u200e"+m.Value+"\u200e";
        });
    }
    static void Direction(FrameworkElement control,string value){
        var dir=RightToLeftText(value)?FlowDirection.RightToLeft:FlowDirection.LeftToRight;
        if(control.FlowDirection!=dir)control.FlowDirection=dir;
    }
    sealed class MessageDirection:System.Windows.Data.IValueConverter {
        public object Convert(object value,Type type,object parameter,System.Globalization.CultureInfo culture){
            return RightToLeftText(value as string)?System.Windows.FlowDirection.RightToLeft:System.Windows.FlowDirection.LeftToRight;
        }
        public object ConvertBack(object value,Type type,object parameter,System.Globalization.CultureInfo culture){
            return System.Windows.Data.Binding.DoNothing;
        }
    }
    static void AutoDirection(TextBlock line){
        line.SetBinding(FrameworkElement.FlowDirectionProperty,new System.Windows.Data.Binding("Text"){Source=line,Converter=new MessageDirection()});
    }
    static void Icon(Button button,string key,string hint){
        button.Content=L(key);button.ToolTip=L(hint);
        System.Windows.Automation.AutomationProperties.SetName(button,L(hint));
        RoundButton(button);button.FontFamily=new FontFamily("Segoe MDL2 Assets");
        button.Width=34;button.Height=34;button.FontSize=16;
        button.Padding=new Thickness(0);button.Background=Brushes.Transparent;button.Foreground=Ink("Accent");
    }
    // A sign and its word together. Nobody has to know what a sign means or wait for a tooltip.
    static void Labelled(Button button,string sign,string word,string hint,bool below){
        var inside=new StackPanel {Orientation=below?Orientation.Vertical:Orientation.Horizontal};
        inside.Children.Add(new TextBlock {Text=L(sign),FontFamily=new FontFamily("Segoe MDL2 Assets"),FontSize=below?18:15,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center});
        inside.Children.Add(new TextBlock {Text=L(word),FontSize=below?12:13,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center,Margin=below?new Thickness(0,3,0,0):new Thickness(6,0,0,0)});
        button.Content=inside;button.ToolTip=L(hint);System.Windows.Automation.AutomationProperties.SetName(button,L(hint));
        RoundButton(button);button.Background=Brushes.Transparent;button.Foreground=Ink("Accent");button.Padding=below?new Thickness(8,5,8,5):new Thickness(9,6,9,6);button.MinWidth=below?58:0;button.MinHeight=below?46:34;
    }
    void FitCard(double available){
        shellView.Height=small?Double.NaN:Math.Min(680,Math.Max(300,available));
        input.MinLines=1;input.MaxLines=available<420?2:3;
    }
    void ShowTools(bool show){
        sheetName="";settings.Visibility=Visibility.Collapsed;
        toolPage.Visibility=show?Visibility.Visible:Visibility.Collapsed;
        if(show)toolPage.ScrollToTop();
    }
    Window settingsWindow;
    void ShowSettings(){
        MarkActive();
        SyncAgentTools();
        if(settingsWindow!=null){settingsWindow.Activate();return;}
        settingsPage.Content=null;
        var win=new Window {Title=L("app.name")+" — "+L("ui.settings"),Owner=this,Width=900,Height=Math.Min(750,SystemParameters.WorkArea.Height-24),MinWidth=700,MinHeight=500,WindowStartupLocation=WindowStartupLocation.CenterScreen,Background=Ink("Page"),FontFamily=new FontFamily("Segoe UI"),FontSize=13,Topmost=true,Content=settingsBody};
        settingsLayout.Height=win.Height-108;
        win.SizeChanged+=delegate {settingsLayout.Height=Math.Max(380,win.ActualHeight-108);};
        settingsWindow=win;Names.From(settings);
        settings.Visibility=Visibility.Visible;
        win.PreviewMouseDown+=delegate {MarkActive();};
        win.PreviewKeyDown+=delegate {MarkActive();};
        win.MouseMove+=delegate {MarkActive();};
        // What was changed counts, however the window is closed.
        win.Closing+=delegate {if(settings.Visibility!=Visibility.Visible || child!=null)return;settingsWindow=null;Save();if(savedPreferences)ReadyModel();};
        win.Closed+=delegate {settingsWindow=null;settings.Visibility=Visibility.Collapsed;win.Content=null;settingsPage.Content=settingsBody;};
        win.Show();
    }
    // Larger boxes, lists and sliders: they are meant for a weak or shaking hand too. A press anywhere on the line counts.
    static void EasyToHit(ResourceDictionary all){
        Func<string,Style> look=key=>(Style)Application.Current.FindResource(key);
        all[typeof(ComboBox)]=look("Pick");all[typeof(TextBox)]=look("Field");
        foreach(var kind in new[]{typeof(CheckBox),typeof(Tick)})all[kind]=look("Switch");
        foreach(var kind in new[]{typeof(RadioButton),typeof(Pick)})all[kind]=look("Round");
        var bar=new Style(typeof(Slider));bar.Setters.Add(new Setter(FrameworkElement.LayoutTransformProperty,new ScaleTransform(1.5,1.5)));all[typeof(Slider)]=bar;
    }
    void RefreshPages(){
        if(settingsWindow!=null && settings.Visibility==Visibility.Collapsed){settingsWindow.Close();return;}
        bool prefs=settings.Visibility==Visibility.Visible && settingsWindow==null;
        if(prefs)toolPage.Visibility=Visibility.Collapsed;
        settingsPage.Visibility=prefs?Visibility.Visible:Visibility.Collapsed;
        bool tools=toolPage.Visibility==Visibility.Visible;
        bool list=sheetName.Length>0 && !prefs && !tools;sheet.Visibility=list?Visibility.Visible:Visibility.Collapsed;
        feed.Visibility=prefs||tools||list||listening.Visibility==Visibility.Visible?Visibility.Collapsed:Visibility.Visible;
        toolsButton.Visibility=tools?Visibility.Visible:Visibility.Collapsed;
        historyButton.Visibility=tools?Visibility.Collapsed:Visibility.Visible;
    }
    // These two buttons belong to the task that ended. A new task or chat starts clean; the menu keeps the check of an earlier result.
    void ForgetFailure(){failureText="";detailsButton.Visibility=reviewButton.Visibility=Visibility.Collapsed;UpdateBadge(false);}
    void RememberFailure(string message){
        failureText=DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")+"  ·  "+workerPhase+Environment.NewLine+message;
        detailsButton.Visibility=Visibility.Visible;
        if(approved || workerPhase=="blocked" || message.Contains(L("review.blocked")))reviewButton.Visibility=Visibility.Visible;
        UpdateBadge(false);
    }
    void ShowFailure(){
        if(failureText.Length==0)return;
        var dialog=new Window {Title=L("desktop.error"),Owner=this,Width=Math.Min(480,SystemParameters.WorkArea.Width),Height=Math.Min(340,SystemParameters.WorkArea.Height),WindowStartupLocation=WindowStartupLocation.CenterOwner};
        var body=new DockPanel {Margin=new Thickness(14)};
        var actions=Row();DockPanel.SetDock(actions,Dock.Bottom);body.Children.Add(actions);
        Add(actions,L("review.check"),delegate {dialog.Close();if(child==null)Execute("review");}).IsEnabled=child==null;
        Add(actions,L("diag.support"),delegate {dialog.Close();ExportReport(true);}).IsEnabled=child==null;
        Add(actions,L("issue.dismiss"),delegate {failureText="";detailsButton.Visibility=Visibility.Collapsed;unread=null;dialog.Close();UpdateBadge(false);});
        var detail=new TextBox {Text=failureText,TextWrapping=TextWrapping.Wrap,IsReadOnly=true,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Padding=new Thickness(10),BorderThickness=new Thickness(0)};
        Direction(detail,failureText);body.Children.Add(detail);dialog.Content=body;dialog.ShowDialog();
    }
    bool manualDirection;
    void SwitchDirection(){
        manualDirection=true;
        input.FlowDirection=input.FlowDirection==FlowDirection.LeftToRight?FlowDirection.RightToLeft:FlowDirection.LeftToRight;
        input.Focus();
    }
    static Expander Section(string key,StackPanel content,bool expanded){
        return new Expander {Header=new TextBlock {Text=L(key),FontWeight=FontWeights.SemiBold,Foreground=Ink("Text")},Content=content,IsExpanded=expanded,Margin=new Thickness(5,8,5,4)};
    }
    readonly StackPanel safetySettings=new StackPanel();
    readonly System.Collections.Generic.List<UIElement> busyLockedSettings=new System.Collections.Generic.List<UIElement>();
    readonly Grid settingsLayout=new Grid();
    // One card for things that belong together, with a heading that says what they are about.
    StackPanel settingsNav;
    void OpenSettingsPage(string key){
        if(settingsNav!=null)foreach(Button one in settingsNav.Children)if(Object.Equals(one.Content,L(key)))one.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
    }
    readonly System.Collections.Generic.List<UIElement> neverLocked=new System.Collections.Generic.List<UIElement>();
    static UIElement Find(StackPanel group,string key){
        foreach(UIElement one in group.Children){
            var press=one as Button;var text=one as TextBlock;var row=one as StackPanel;
            if(press!=null && Object.Equals(press.Content,L(key)) || text!=null && text.Text==L(key))return one;
            if(row!=null && Find(row,key)!=null)return one;
        }
        return null;
    }
    StackPanel Bundle(StackPanel group,string heading,params UIElement[] items){
        var together=new StackPanel();together.Children.Add(new TextBlock {Text=L(heading),FontSize=15,FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap,Foreground=Ink("Text"),Margin=new Thickness(4,0,4,6)});
        foreach(var item in items){
            if(item==null)continue;
            var from=group.Children.Contains(item)?group:VisualTreeHelper.GetParent(item) as StackPanel;if(from!=null)from.Children.Remove(item);
            var press=item as Button;
            if(press!=null){press.HorizontalAlignment=HorizontalAlignment.Left;press.Background=Ink("Chosen");press.Foreground=Ink("Accent");press.Padding=new Thickness(14,8,14,8);press.Margin=new Thickness(4,2,4,4);}
            together.Children.Add(item);
        }
        group.Children.Add(together);return together;
    }
    static TextBlock Note(string key){return new TextBlock {Text=L(key),TextWrapping=TextWrapping.Wrap,Foreground=Ink("Soft"),Margin=new Thickness(4,0,4,4)};}
    void GroupSettings(){
        var providerGroup=new StackPanel();
        var localGroup=new StackPanel();
        var accessGroup=safetySettings;
        var displayGroup=new StackPanel();
        var personalityGroup=new StackPanel();
        var extraGroup=new StackPanel();
        var voiceGroup=new StackPanel();
        var memoryGroup=new StackPanel();
        var skillsGroup=new StackPanel();
        var items=new UIElement[settings.Children.Count];
        settings.Children.CopyTo(items,0);
        settings.Children.Clear();
        bool localModels=false;
        foreach(var item in items){
            var label=item as TextBlock;
            var button=item as Button;
            if(item==followCursor || item==turnHead || item==curiousFace || item==wakeOnClick || item==sleepDelay || item==curiosityDelay || item==curiosityReturn || item==idleEnergy || button!=null && Object.Equals(button.Content,L("animation.lab")) || (label!=null && (label.Text==L("personality.sleep") || label.Text==L("personality.curious_delay") || label.Text==L("personality.curious_return") || label.Text==L("personality.energy"))))personalityGroup.Children.Add(item);
            else if(item==profile){localModels=true;localGroup.Children.Add(item);}
            else if(localModels && !(item is StackPanel && ((StackPanel)item).Children.Contains(memory)))localGroup.Children.Add(item);
            else if(item==provider || item==credentials || item==modelChoice || (label!=null && label.Text==L("provider.model")))providerGroup.Children.Add(item);
            else if(item==agentToolsPanel || item==desktopInput || item==autoApproveActions || item==browserMode || item==developerMode || item==developerPersist || item==developerWarning || item==visualContext || item==visualExternal || (label!=null && label.Text==L("interaction.mode")))accessGroup.Children.Add(item);
            else if(item==askCloud || item==askActions || item==directTools || (label!=null && label.Text==L("cloud.notice")))accessGroup.Children.Add(item);
            else if(item==voiceOptionsPanel || item==voice || item==wakeWord || (label!=null && label.Text==L("voice.label")))voiceGroup.Children.Add(item);
            else if(item==memory || item==useNotes || item is StackPanel && ((StackPanel)item).Children.Contains(memory) || (button!=null && (Object.Equals(button.Content,L("notes.title")) || Object.Equals(button.Content,L("chat.archive")) || Object.Equals(button.Content,L("diag.export"))))) {
                var row=item as StackPanel;
                if(row!=null && row.Children.Contains(speak)){row.Children.Remove(speak);voiceGroup.Children.Add(speak);}
                localModels=false;
                memoryGroup.Children.Add(item);
            }
            else if(item is Expander && (Object.Equals(((Expander)item).Header,L("chat.skills")) || Object.Equals(((Expander)item).Header,L("bridge.title"))) || item is StackPanel && ((StackPanel)item).Children.Contains(port))skillsGroup.Children.Add(item);
            else if(button!=null && Object.Equals(button.Content,L("scene.settings"))){}
            else if(button!=null && (Object.Equals(button.Content,L("setup.open")) || Object.Equals(button.Content,L("clicks.title"))))displayGroup.Children.Add(item);
            else if(button!=null && Object.Equals(button.Content,L("speech.setup")))voiceGroup.Children.Add(item);
            else if(item==tone || item==preview || item==feelings)personalityGroup.Children.Add(item);
            else if(item==locale || item==sizeControl || item==autoRest || item==quiet || (label!=null && (label.Text==L("locale.label") || label.Text==L("pet.size"))) || (button!=null && Object.Equals(button.Content,L("pet.reset"))))displayGroup.Children.Add(item);
            else if(button!=null && Object.Equals(button.Content,L("settings.save"))){button.HorizontalAlignment=HorizontalAlignment.Left;Dress(button,Role.Primary);button.MinWidth=110;button.Margin=new Thickness(232,12,0,12);settings.Children.Add(item);}
            else extraGroup.Children.Add(item);
        }
        var side=new DockPanel {Width=204,Background=Ink("Side")};
        var nav=new StackPanel {Margin=new Thickness(0,16,0,0)};settingsNav=nav;DockPanel.SetDock(nav,Dock.Top);side.Children.Add(nav);
        // The guide comes first: it is what most people look for.
        var guideOpen=(Button)Find(displayGroup,"clicks.title");var setupOpen=(Button)Find(displayGroup,"setup.open");
        Bundle(displayGroup,"group.guide",Note("group.guide_help"),guideOpen,setupOpen);
        guideOpen.Content=L("group.guide_open");guideOpen.Background=Ink("Accent");guideOpen.Foreground=Ink("OnAccent");setupOpen.Content=L("group.guide_self");
        Bundle(displayGroup,"group.stop",Note("group.stop_help"));
        Bundle(displayGroup,"locale.label",locale);displayGroup.Children.Remove(Find(displayGroup,"locale.label"));
        var sizes=Row();
        var smaller=Add(sizes,L("pet.smaller"),delegate {sizeControl.Value=Math.Max(sizeControl.Minimum,sizeControl.Value-10);});var larger=Add(sizes,L("pet.larger"),delegate {sizeControl.Value=Math.Min(sizeControl.Maximum,sizeControl.Value+10);});
        foreach(var one in new[]{smaller,larger}){one.FontSize=15;one.Padding=new Thickness(22,10,22,10);one.Margin=new Thickness(4,2,8,4);}
        Bundle(displayGroup,"pet.size",sizes,sizeControl,Find(displayGroup,"pet.reset"));displayGroup.Children.Remove(Find(displayGroup,"pet.size"));
        var paint=Row();Add(paint,L("colors.open"),ShowColors);Bundle(displayGroup,"colors.title",Note("colors.short"),paint);
        Bundle(displayGroup,"group.calm",quiet,autoRest);
        var working=Bundle(accessGroup,"interaction.mode",browserMode,desktopInput);
        var asking=Bundle(accessGroup,"group.ask",askEach,askRisky,askNever,developerPersist,developerWarning);neverLocked.Add(working);neverLocked.Add(asking);
        Bundle(accessGroup,"popups.title",closePopups,Note("popups.help"));
        Bundle(accessGroup,"group.net",askCloud,Find(accessGroup,"cloud.notice"),visualExternal,askGoogle,Note("google.help"),googleFirst,Note("google.first_help"),googleSees,Note("google.sees_help"),Find(extraGroup,"intent.search_mode"));
        Bundle(accessGroup,"team.title",TeamSettings());
        accessGroup.Children.Remove(Find(accessGroup,"interaction.mode"));
        var looking=Find(accessGroup,"review.check");Bundle(accessGroup,"group.look",looking,Find(accessGroup,"issue.hint"));
        neverLocked.Add(Bundle(accessGroup,"group.tools",agentToolsPanel,visualContext,directTools));
        Bundle(memoryGroup,"group.know",useNotes,Find(memoryGroup,"notes.title"));
        Bundle(memoryGroup,"group.talks",Find(memoryGroup,"chat.archive"),Find(memoryGroup,"diag.export"),Find(memoryGroup,"memory.recent"));
        Bundle(memoryGroup,"backup.title",BackupSettings());
        // Deleting stands alone. A hand that slips must not hit it.
        var deleting=Bundle(memoryGroup,"group.delete",Note("group.delete_help"),Find(extraGroup,"memory.delete"));
        var deleteRow=deleting.Children[deleting.Children.Count-1] as StackPanel;if(deleteRow!=null)foreach(var one in deleteRow.Children)if(one is Button){((Button)one).Background=Ink("Danger");((Button)one).Padding=new Thickness(14,8,14,8);}
        accessGroup.Children.Remove(autoApproveActions);accessGroup.Children.Remove(developerMode);
        Bundle(personalityGroup,"character.title",Note("character.help"),CharacterSettings());
        Bundle(personalityGroup,"group.tone",tone,preview,feelings);
        Bundle(personalityGroup,"group.mouse",followCursor,turnHead,curiousFace,wakeOnClick);
        Bundle(extraGroup,"group.how",Note("group.how_help"));
        // Two views for whoever checks how Yak works, each on its own: what he sees, and how he follows the steps of the expert.
        Bundle(skillsGroup,"war.group",showSeen,Note("seen.help"),seenShots,Note("seen.shots_help"),showPlan,Note("war.help"),planPause,Note("war.pause_help"),expertShow,Note("war.expert_show_help"),expertKeep,Note("war.expert_keep_help"));
        var testRow=Row();Add(testRow,L("group.test_open"),ShowClickLab);
        Bundle(extraGroup,"group.help",testRow,Find(extraGroup,"ready.check"),Find(extraGroup,"diag.support"),Find(extraGroup,"diag.folder"),diagnosticCapture);
        var costsGroup=new StackPanel();costsGroup.Children.Add(costsBody);foreach(var moved in new[]{Find(extraGroup,"timing.open")})if(moved!=null){extraGroup.Children.Remove(moved);costsGroup.Children.Add(moved);}
        extraGroup.Children.Remove(Find(extraGroup,"costs.title"));
        // Cards with a heading stand before the single settings.
        foreach(var group in new[]{displayGroup,accessGroup,memoryGroup,personalityGroup,extraGroup}){
            int at=0;for(int n=0;n<group.Children.Count;n++){var panel=group.Children[n] as StackPanel;var first=panel==null || panel.Children.Count==0?null:panel.Children[0] as TextBlock;if(first==null || first.FontSize!=15)continue;group.Children.RemoveAt(n);group.Children.Insert(at++,panel);}
        }
        // Help holds help only. What needs knowledge of the insides goes to the page for experts.
        for(int n=extraGroup.Children.Count-1;n>=0;n--){
            var one=extraGroup.Children[n];var panel=one as StackPanel;var first=panel==null || panel.Children.Count==0?null:panel.Children[0] as TextBlock;
            if(first!=null && first.FontSize==15)continue;
            extraGroup.Children.RemoveAt(n);skillsGroup.Children.Insert(0,one);
        }
        Add(skillsGroup,L("issue.activity"),delegate {if(settingsWindow!=null)settingsWindow.Close();ShowTools(true);});
        var content=new StackPanel();
        var scroller=new ScrollViewer {VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        var groups=new[]{displayGroup,providerGroup,voiceGroup,accessGroup,memoryGroup,personalityGroup,costsGroup,extraGroup,skillsGroup};
        var keys=new[]{"settings.general","settings.brain","settings.voice","settings.safety","settings.memory","settings.personality","settings.costs","settings.advanced","settings.skills"};
        for(int i=0;i<groups.Length;i++){
            var index=i;
            var panel=new StackPanel {Visibility=i==0?Visibility.Visible:Visibility.Collapsed,Margin=new Thickness(28,20,24,20)};
            if(i==1)busyLockedSettings.Add(panel);
            panel.Children.Add(new TextBlock {Text=L(keys[i]),FontSize=26,FontWeight=FontWeights.SemiBold,Foreground=Ink("Text")});
            panel.Children.Add(new TextBlock {Text=L(keys[i]+"_help"),FontSize=15,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,4,0,16),Foreground=Ink("Soft")});
            if(i==1){
                var guide=new StackPanel();guide.Children.Add(Note("group.guide_help"));var open=Add(guide,L("brain.guide"),ShowClickLab);open.HorizontalAlignment=HorizontalAlignment.Left;open.Padding=new Thickness(14,8,14,8);
                panel.Children.Add(new Border {Background=Ink("Page"),BorderBrush=Ink("Line"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(10),Padding=new Thickness(12),Margin=new Thickness(0,0,0,9),Child=guide});
                BuildDepth(panel);
                var freeCard=new Border {Background=Ink("Page"),BorderBrush=Ink("Line"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(10),Padding=new Thickness(12),Margin=new Thickness(0,0,0,9),Child=freeBody};
                freeCard.SetBinding(UIElement.VisibilityProperty,new System.Windows.Data.Binding("Visibility"){Source=freeBody});panel.Children.Add(freeCard);
                BuildConfigs(panel);var byHand=new StackPanel();BuildBrainPages(byHand,providerGroup,localGroup);
                byHandPart=new Expander {Header=new TextBlock {Text=L("brain.by_hand"),FontSize=15,Margin=new Thickness(6)},Content=byHand,Margin=new Thickness(0,4,0,0)};panel.Children.Add(byHandPart);content.Children.Add(panel);}
            else {
            var entries=groups[i].Children.OfType<UIElement>().ToArray();
            foreach(var entry in entries){
                groups[i].Children.Remove(entry);
                var part=new StackPanel {Margin=new Thickness(0,0,0,14)};part.Children.Add(entry);
                if(!neverLocked.Contains(entry) && entry!=costsBody)busyLockedSettings.Add(part);
                panel.Children.Add(part);
            }
            // A heading and its list may stand as two entries that belong on one line.
            for(int n=panel.Children.Count-1;n>0;n--){
                var above=panel.Children[n-1] as StackPanel;var here=panel.Children[n] as StackPanel;
                if(above!=null && here!=null && above.Children.Count==1 && above.Children[0] is TextBlock && !(here.Children[0] is TextBlock)){var word=above.Children[0];above.Children.Clear();here.Children.Insert(0,word);panel.Children.RemoveAt(n-1);busyLockedSettings.Remove(above);}
            }
            foreach(var part in panel.Children.OfType<StackPanel>().ToArray())Lay(part);
            content.Children.Add(panel);
            }
            var choice=new ShownButton {Content=L(keys[i])};if(i==0)Mark(choice,true);else Mark(choice,false);
            choice.Click+=delegate {for(int n=0;n<content.Children.Count;n++)((StackPanel)content.Children[n]).Visibility=n==index?Visibility.Visible:Visibility.Collapsed;foreach(Button b in nav.Children)Mark(b,b==choice);scroller.ScrollToTop();if(keys[index]=="settings.costs")FillCosts();};
            nav.Children.Add(choice);
        }
        var layout=settingsLayout;layout.Height=520;layout.ColumnDefinitions.Add(new ColumnDefinition {Width=GridLength.Auto});layout.ColumnDefinitions.Add(new ColumnDefinition());
        scroller.Content=content;HoldIn(scroller);
        var right=new Grid();
        right.Children.Add(scroller);
        Grid.SetColumn(side,0);Grid.SetColumn(right,1);layout.Children.Add(side);layout.Children.Add(right);
        settings.Children.Insert(0,layout);
    }
    readonly StackPanel settingsBody=new StackPanel();
    readonly Stopwatch planningWatch=new Stopwatch();
    readonly DispatcherTimer planningTimer=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(500)};
    string lastObservation="";
    int planningLimit;
    string planningLabel;
    bool attemptedTool,loadingFrom;
    void EndPlanning(){
        planningTimer.Stop();planningWatch.Reset();
    }
    void PlanningTick(){
        if(child==null){EndPlanning();return;}
        int seconds=(int)planningWatch.Elapsed.TotalSeconds;
        if(seconds>=planningLimit){
            HostLog("planning_deadline");
            var timeoutMessage=L(attemptedTool?"speed.after":"speed.before")+(lastObservation.Length>0?Environment.NewLine+lastObservation:"");
            Finish(Mood.Sigh,timeoutMessage);
            return;
        }
        if(live==null)status.Text=planningLabel+"  ·  "+String.Format(L("speed.clock"),seconds,planningLimit);
    }
    void ComposeCard(){
        var access=Row();access.Children.Add(readOnlyMode);
        var reviewLink=Add(access,L("review.check"),delegate {Execute("review");});
        reviewLink.SetBinding(UIElement.IsEnabledProperty,new System.Windows.Data.Binding("IsEnabled"){Source=send});
        safetySettings.Children.Add(access);
        safetySettings.Children.Add(new TextBlock {Text=L("issue.hint"),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(5),Foreground=Ink("Soft")});
        GroupSettings();
        toolPage.Content=workTools;workTools.Margin=new Thickness(24,10,22,16);
        settingsPage.Content=settingsBody;
        planningTimer.Tick+=delegate {PlanningTick();};
        pages.Children.Add(feed);pages.Children.Add(toolPage);pages.Children.Add(settingsPage);pages.Children.Add(sheet);BuildListening();
        DockPanel.SetDock(pane,Dock.Bottom);shellView.Children.Add(pane);
        if(OutsideBrain){
            var notice=new TextBlock {Text=L("outside_brain.notice"),FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap,Padding=new Thickness(10,6,10,6),Background=Ink("warn"),Foreground=Ink("warnText")};
            AutoDirection(notice);DockPanel.SetDock(notice,Dock.Top);shellView.Children.Add(notice);
        }
        shellView.Children.Add(pages);
        settings.Visibility=Visibility.Collapsed;
        var watch=System.ComponentModel.DependencyPropertyDescriptor.FromProperty(UIElement.VisibilityProperty,typeof(UIElement));
        EventHandler refresh=delegate {RefreshPages();};
        watch.AddValueChanged(settings,refresh);watch.AddValueChanged(toolPage,refresh);
        Closed+=delegate {watch.RemoveValueChanged(settings,refresh);watch.RemoveValueChanged(toolPage,refresh);};
        settingsBody.Children.Add(settings);
        readOnlyMode.Checked+=delegate {RefreshStrip();};readOnlyMode.Unchecked+=delegate {RefreshStrip();};
        readOnlyMode.Checked+=delegate {modeLabel.Text=L(child!=null && reviewToken==null?"speed.next":"ui.read_only");if(reviewToken!=null){Stop();ShowTools(false);input.Focus();}};
        readOnlyMode.Unchecked+=delegate {modeLabel.Text="";};
        detailsButton=Add(alerts,L("end.why"),ShowFailure);
        reviewButton=Add(alerts,L("review.check"),delegate {Execute("review");});
        detailsButton.Visibility=reviewButton.Visibility=Visibility.Collapsed;
        alerts.Children.Add(modeLabel);
        foreach(var one in new[]{detailsButton,reviewButton}){Dress(one,Role.Soft);one.Margin=new Thickness(0,0,8,8);}
        pane.Children.Add(reviewRow);
        pane.Children.Add(footer);
        footer.Visibility=Visibility.Collapsed;pane.Margin=new Thickness(16,6,16,16);
        var writing=new Grid();writing.Children.Add(input);writing.Children.Add(inputHint);BuildWelcome();
        input.Style=new Style(typeof(TextBox));input.AcceptsReturn=true;input.TextWrapping=TextWrapping.Wrap;input.MaxLength=0;
        input.VerticalScrollBarVisibility=ScrollBarVisibility.Auto;input.HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled;
        input.BorderThickness=new Thickness(0);input.Padding=new Thickness(5,4,5,4);input.FontSize=16;input.Foreground=Ink(InkMain);
        input.ToolTip=L("compose.hint");System.Windows.Automation.AutomationProperties.SetName(input,L("compose.name"));
        input.TextChanged+=delegate {
            ShowInputHint();
            if(input.Text.Length==0)manualDirection=false;
            else EarlyLook();
            if(!manualDirection)Direction(input,input.Text);
        };
        input.GotKeyboardFocus+=delegate {EarlyLook();};Activated+=delegate {EarlyLook();};
        input.PreviewKeyDown+=delegate(object sender,System.Windows.Input.KeyEventArgs e){
            if(e.Key==System.Windows.Input.Key.Space && System.Windows.Input.Keyboard.Modifiers==(System.Windows.Input.ModifierKeys.Control|System.Windows.Input.ModifierKeys.Shift)){
                e.Handled=true;if(!e.IsRepeat)SwitchDirection();return;
            }
            if(e.Key==System.Windows.Input.Key.Enter && (System.Windows.Input.Keyboard.Modifiers & System.Windows.Input.ModifierKeys.Shift)==0){
                e.Handled=true;if(!e.IsRepeat && send.IsEnabled)Run();
            }
        };
        Labelling(mic,"glyph.mic","word.talk","word.talk");Labelling(send,"glyph.send","ui.send","ui.send");Labelling(stop,"glyph.stop","ui.stop","ui.stop");
        stop.ClickMode=ClickMode.Press;stop.IsEnabledChanged+=delegate {RefreshWriting();};
        BuildWriting(writing);BuildAsk();
        AutoDirection(status);
        RefreshPages();FitCard(SystemParameters.WorkArea.Height-200);
    }
    bool desktopPresentation,inChat;
    void State(Mood next,string message) {
        if(detailsButton!=null && (next==Mood.Sigh || (next==Mood.Halt && message!=L("ui.stopped") && message!=L("ask.declined"))))RememberFailure(message);
        unread=card.IsVisible?null:next==Mood.Happy?DoneKey():next==Mood.Sigh?"desktop.error":next==Mood.Halt?"desktop.stop":null;
        mood=next; elapsed.Restart(); status.Text=message==L("desktop.prompt")||message==L("desktop.done")||message==L("ui.listening")||message==L("ui.stopped")?"":message;
        // What the conversation shows already is not written a second time below it.
        if(inChat)status.Text="";
        if(child==null)inChat=false;
        if(reviewButton!=null)reviewButton.IsEnabled=child==null;
        if(detailsButton!=null)detailsButton.IsEnabled=child==null;
        if(desktopPresentation) {
            // Keep the conversation visible while the worker operates. The worker lets
            // its own input pass through this window for the moment of each action.
            Topmost=true;
            if(!small && !byVoice)card.Visibility=Visibility.Visible;
        }
        if(next==Mood.Ask) card.Visibility=Visibility.Visible;
        if(detailsButton!=null)footer.IsEnabled=child==null;
        ShowInputHint();
        Draw();
        bool busy=child!=null || speech!=null || openingMic || managedStarting;
        bool settingsAvailable=!busy || reviewToken!=null;
        if(pauseStep!=null)pauseStep.Visibility=executingStep!=null?Visibility.Visible:Visibility.Collapsed;
        planPanel.IsEnabled=plan!=null && !busy;
        bool steer=Steerable;send.IsEnabled=!busy || steer; mic.IsEnabled=!busy || steer; intentSearch.IsEnabled=!busy; windows.IsEnabled=!busy; model.IsEnabled=settingsAvailable;
        targetSection.IsEnabled=!busy;
        inputMode.IsEnabled=!busy; provider.IsEnabled=settingsAvailable; settings.IsEnabled=true;
        foreach(var control in busyLockedSettings)control.IsEnabled=settingsAvailable;
        vision.IsEnabled=!busy; browser.IsEnabled=!busy; readOnlyMode.IsEnabled=true; criterion.IsReadOnly=child!=null; bool reopened=input.IsReadOnly && (child==null || steer); input.IsReadOnly=child!=null && !steer; if(reopened)RestoreTyping(); stop.IsEnabled=busy || terminalActive || Gliding; reviewRow.Visibility=reviewToken!=null?Visibility.Visible:Visibility.Collapsed;
        bool asks=next==Mood.Ask && reviewToken==null;
        if(asks)ShowAsk(message);if(live!=null)live.Visibility=asks?Visibility.Collapsed:Visibility.Visible;
        askPanel.Visibility=asks?Visibility.Visible:Visibility.Collapsed;if(asks)status.Text="";
        RefreshWriting();RefreshListening();RefreshStrip();RefreshSmall();
    }
    // A text box that was read-only during a task still looks focused afterwards but ignores typing until it is focused again.
    void RestoreTyping(){
        Dispatcher.BeginInvoke(new Action(delegate {
            if(!IsActive || input.IsReadOnly || card.Visibility!=Visibility.Visible)return;
            var focused=System.Windows.Input.Keyboard.FocusedElement;
            if(focused!=null && focused!=input && focused!=send && focused!=stop && focused!=this)return;
            System.Windows.Input.Keyboard.ClearFocus();input.Focus();
        }),System.Windows.Threading.DispatcherPriority.Input);
    }
    Expander targetSection;
    readonly StackPanel targetPanel=new StackPanel();
    readonly TextBlock badgeText=new TextBlock {FontSize=13,FontWeight=FontWeights.SemiBold,Foreground=Ink("OnAccent"),Margin=new Thickness(8,4,8,4)};
    readonly Border badge=new Border {Background=Ink("Strip"),CornerRadius=new CornerRadius(15),Padding=new Thickness(5),Margin=new Thickness(0,0,42,0),VerticalAlignment=VerticalAlignment.Center};
    Button compactStop;
    bool speakingNow;
    string unread;
    void Desktop(StackPanel root){
        var dock=Row(); dock.HorizontalAlignment=HorizontalAlignment.Right;
        var strip=Row(); badge.Child=strip; strip.Children.Add(badgeText);
        badgeText.Cursor=System.Windows.Input.Cursors.Hand;
        badgeText.MouseLeftButtonUp+=delegate {Open();if(failureText.Length>0 && child==null)ShowFailure();};
        compactTalk=Add(strip,L("word.talk"),Listen);Labelling(compactTalk,"glyph.mic","word.talk","word.talk");Dress(compactTalk,Role.Primary);compactTalk.MinHeight=36;compactTalk.Visibility=Visibility.Collapsed;
        compactSlower=Add(strip,L("word.slower"),delegate {SteerBy("glide_slower");});compactFaster=Add(strip,L("word.faster"),delegate {SteerBy("glide_faster");});
        foreach(var one in new[]{compactSlower,compactFaster}){Dress(one,Role.Soft);one.MinHeight=36;one.Visibility=Visibility.Collapsed;}
        compactStop=Add(strip,L("ui.stop"),Stop);compactStop.ClickMode=ClickMode.Press;
        Dress(compactStop,Role.Danger);compactStop.MinHeight=36;
        stop.IsEnabledChanged+=delegate {UpdateBadge(false);};
        dock.Children.Add(badge); dock.Children.Add(Stage()); root.Children.Add(dock);
    }
    void UpdateBadge(bool sleeping){
        if(compactStop==null)return;
        string key=speakingNow?"desktop.speaking":sleeping?"desktop.sleep":
            mood==Mood.Listen?"desktop.listen":mood==Mood.Think?"desktop.think":
            mood==Mood.Work?"desktop.work":mood==Mood.Ask?"desktop.ask":
            mood==Mood.Happy?DoneKey():mood==Mood.Sigh?"desktop.error":
            mood==Mood.Halt?"desktop.stop":"desktop.rest";
        string badgeLabel=T(failureText.Length>0 && mood==Mood.Rest && !speakingNow?"desktop.error":!speakingNow && unread!=null?unread:key);
        badgeText.Text=badgeLabel;badgeText.ToolTip=developerMode.IsChecked==true?developerIndicator.Text:null;
        badge.Background=CardPaper();badge.BorderBrush=mood==Mood.Ask || mood==Mood.Sigh?CardStop():CardLine();badge.BorderThickness=new Thickness(1);badgeText.Foreground=mood==Mood.Ask || mood==Mood.Sigh?CardStop():CardInk();
        var stopWord=compactStop.Content as TextBlock;if(stopWord!=null)stopWord.Text=T("card.stop");else if(compactStop.Content is string)compactStop.Content=T("card.stop");
        compactStop.Visibility=stop.IsEnabled?Visibility.Visible:Visibility.Collapsed;
    }
    void Open() {
        MarkActive();resting=false; byVoice=false; bubble.IsOpen=false; unread=null; if(child!=null || Gliding)fullAsked=true; Show(); card.Visibility=Visibility.Visible; RefreshSmall(); Draw(); Activate();
        if(windows.Items.Count==0 && child==null) RefreshTargets();
        input.Focus();
    }
    void HideIdle() { resting=false;StopWake(); if(child==null && speech==null && !openingMic) Hide(); else Open(); }
    async void RefreshTargets() {
        if(!windows.IsEnabled) return;
        windows.IsEnabled=false;
        int self=Process.GetCurrentProcess().Id;
        var targets=await Task.Run(delegate {
            var list=new System.Collections.Generic.List<Tuple<long,int,string,long>>();
            foreach(var p in Process.GetProcesses()) using(p) try {
                long h=p.MainWindowHandle.ToInt64(); string title=p.MainWindowTitle;
                if(h!=0 && p.Id!=self && title.Length>0) list.Add(Tuple.Create(h,p.Id,title,p.StartTime.ToFileTimeUtc()));
            } catch(Exception) {}
            return list;
        });
        if(child!=null) return;
        windows.Items.Clear();
        foreach(var t in targets) windows.Items.Add(new ComboBoxItem { Content=t.Item3, Tag=t });
        windows.IsEnabled=speech==null && !openingMic;
    }
    bool savedPreferences;
    void Save(){Save(false);}
    // stay: the settings stay open, for a choice that takes effect while the person watches it.
    void Save(bool stay) {
        DefaultRouter();savedPreferences=false;
        if(managedServer!=null && !(managedSelected && provider.SelectedIndex==0 && llama.IsChecked==true && model.Text==ManagedAlias))StopManaged();
        try {
            Directory.CreateDirectory(home);
            File.WriteAllLines(Path.Combine(home,"preferences.txt"),new[]{provider.SelectedIndex==0 && model.Text.Trim().Length>0?model.Text.Trim():savedLocal??"",quiet.IsChecked.ToString(),locale.SelectedIndex.ToString(),voice.SelectedValue as string ?? "",llama.IsChecked.ToString(),speak.IsChecked.ToString(),memory.IsChecked.ToString(),port.Text.Trim(),contextSize.Text,gpuLayers.Text,provider.SelectedIndex.ToString(),model.Text.Trim(),profile.SelectedIndex.ToString(),"1",split.Text.Trim(),tone.SelectedIndex.ToString(),managedSelected && provider.SelectedIndex==0 && llama.IsChecked==true && model.Text==ManagedAlias?"managed-local-v1":""});
            SaveMediaChoice();
            SavePersonality();
            SaveVoiceOptions();KeepFreeOnly();
            savedPreferences=true;
            if(!stay){settings.Visibility=Visibility.Collapsed; Draw();}
        } catch(IOException) { status.Text=L("ui.cannot_save_preferences"); }
        catch(UnauthorizedAccessException) { status.Text=L("ui.cannot_save_preferences"); }
    }
    Yak() {
        Title=L("app.name"); WindowStyle=WindowStyle.None; AllowsTransparency=true; Background=Brushes.Transparent;
        ShowActivated=false; ShowInTaskbar=true; Topmost=true; ResizeMode=ResizeMode.NoResize;
        SizeToContent=SizeToContent.WidthAndHeight; FontFamily=new FontFamily("Segoe UI"); FontSize=14;
        Atlas("motion.png",4,0); Atlas("mascot.png",2,16); SettingsAtlas(); DesktopYakAtlas();
        voice.SelectedValuePath="Id";
        // Without this a screen reader reads the name of a class for every recognizer.
        var known=new Style(typeof(ComboBoxItem),Application.Current==null?null:Application.Current.TryFindResource(typeof(ComboBoxItem)) as Style);known.Setters.Add(new Setter(System.Windows.Automation.AutomationProperties.NameProperty,new System.Windows.Data.Binding("Description")));voice.ItemContainerStyle=known;
        try { voice.ItemsSource=SpeechRecognitionEngine.InstalledRecognizers(); voice.SelectedIndex=0; } catch(Exception) {}
        try {
            var prefs=File.ReadAllLines(Path.Combine(home,"preferences.txt"));
            int savedTone;
            if(prefs.Length>15 && Int32.TryParse(prefs[15],out savedTone) && savedTone>=0 && savedTone<tone.Items.Count)tone.SelectedIndex=savedTone;
            if(prefs.Length>3 && prefs[3].Length>0) voice.SelectedValue=prefs[3];
            if(prefs.Length>=2) { model.Text=savedLocal=prefs[0]; quiet.IsChecked=prefs[1]=="True"; }
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
        var root=new StackPanel { HorizontalAlignment=HorizontalAlignment.Right };
        model.FlowDirection=FlowDirection.LeftToRight;
        if(Tongues.FromRight)card.FlowDirection=FlowDirection.RightToLeft;
        Content=root;root.Children.Add(card);card.Child=shellView;
        card.MouseMove+=delegate {MarkActive();};
        var top=new StackPanel();DockPanel.SetDock(top,Dock.Top);shellView.Children.Add(top);
        var head=new DockPanel {Height=72,Margin=new Thickness(14,2,8,0)};top.Children.Add(head);
        var signs=Row();signs.VerticalAlignment=VerticalAlignment.Center;DockPanel.SetDock(signs,Dock.Right);head.Children.Add(signs);
        BuildHead(top,head);BuildSmall();
        toolsButton=Add(signs,String.Empty,delegate {ShowTools(toolPage.Visibility!=Visibility.Visible);});NamedSign(toolsButton,"glyph.back","sign.back","desktop.chat");
        historyButton=Add(signs,String.Empty,Archive);NamedSign(historyButton,"glyph.history","sign.history","ui.history");
        gear=Add(signs,String.Empty,delegate {if(settingsWindow!=null)settingsWindow.Close();else ShowSettings();});Sign(gear,"glyph.settings","ui.settings");gear.Visibility=Visibility.Collapsed;
        NamedSign(Add(signs,String.Empty,MenuSheet),"glyph.menu","sign.menu","sheet.menu");
        NamedSign(Add(signs,String.Empty,delegate {if(mood!=Mood.Ask)card.Visibility=Visibility.Collapsed;}),"glyph.down","sign.hide","ui.hide");
        provider.SelectionChanged+=delegate {RefreshStrip();};
        model.TextChanged+=delegate {RefreshStrip();};
        secret.PasswordChanged+=delegate {RefreshStrip();};
        RefreshStrip();
        settings.Visibility=Visibility.Collapsed;
        settings.Children.Add(new TextBlock { Text=L("provider.model") });
        BuildModelChoice();settings.Children.Add(modelChoice);
        settings.Children.Add(new TextBlock { Text=L("locale.label") });
        settings.Children.Add(locale);
        locale.SelectionChanged+=delegate {
            if(locale.SelectedIndex<0 || locale.SelectedIndex==language || !IsLoaded || child!=null)return;
            Dispatcher.BeginInvoke(new Action(delegate {
                if(locale.SelectedIndex==language || AskBox.Show(settingsWindow??(Window)this,L("locale.restart"),L("app.name"),MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes)return;
                Save(true);if(savedPreferences){startAgain=true;Close();}
            }));
        };
        BuildVoiceOptions();settings.Children.Add(voiceOptionsPanel);settings.Children.Add(quiet); quiet.Click+=delegate { Draw(); };
        Studio();
        Add(settings,L("settings.save"),Save);
        var row=Row(); targetPanel.Children.Add(row);
        row.Children.Add(new TextBlock { Text=L("ui.choose_a_window"), Margin=new Thickness(4,6,12,3) });
        Add(row,L("ui.refresh"),RefreshTargets); targetPanel.Children.Add(windows);
        var chatRow=Row();
        Add(chatRow,L("ui.chat_without_window"),delegate { Execute("chat"); });
        targetPanel.Children.Add(chatRow);
        targetPanel.Children.Add(new Expander {Header=L("goal.label"),Content=criterion,Margin=new Thickness(4),ToolTip=L("goal.help")});
        var tabs=Row(); tabs.Children.Add(tabList);
        Add(tabs,L("tab.list"),delegate {Execute("tabs");});
        Add(tabs,L("tab.select"),delegate {Execute("selectTab");});
        tabs.Visibility=Visibility.Collapsed;
        browser.Checked+=delegate {tabs.Visibility=Visibility.Visible;};
        browser.Unchecked+=delegate {tabs.Visibility=Visibility.Collapsed;tabList.ItemsSource=null;};
        targetPanel.Children.Add(tabs);
        Lay(targetPanel);
        targetSection=new Expander {Header=L("desktop.tools"),Content=targetPanel,Margin=new Thickness(4)};
        targetSection.Collapsed+=delegate(object sender,RoutedEventArgs e){
            if(e.OriginalSource==targetSection) windows.SelectedIndex=-1;
        };
        workTools.Children.Add(targetSection);
        windows.SelectionChanged+=delegate {
            if(send!=null)send.ToolTip=L(windows.SelectedItem==null?"compose.send":"ui.send");
            if(child==null){criterion.Clear();tabList.ItemsSource=null;} };
        observedReview=Add(reviewRow,L("review.yes"),delegate { RecordOutcome("observed"); });
        absentReview=Add(reviewRow,L("review.no"),delegate { RecordOutcome("absent"); });
        acknowledgeReview=Add(reviewRow,L("review.acknowledge_unknown"),delegate { RecordOutcome("acknowledged_unknown"); });
        riskReview=Add(reviewRow,L("review.risk_title"),ConfirmRisk);
        revokeReview=Add(reviewRow,L("review.risk_revoke"),ConfirmRevokeRisk);
        riskReview.Visibility=revokeReview.Visibility=Visibility.Collapsed;
        acknowledgeReview.Visibility=Visibility.Collapsed;
        workTools.Children.Add(activity);ChatPanel();
        var said=new ScrollViewer {Content=status,MaxHeight=76,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Focusable=false};pane.Children.Add(said);
        var spoken=new Style(typeof(TextBlock));spoken.Triggers.Add(new Trigger {Property=TextBlock.TextProperty,Value="",Setters={new Setter(UIElement.VisibilityProperty,Visibility.Collapsed)}});status.Style=spoken;
        status.FontSize=12;status.Foreground=Ink("Soft");
        InitPlan();
        mic=Add(controls,L("ui.mic"),Listen); send=Add(controls,L("desktop.chat"),Run);
        accept=Add(controls,L("ui.approve"),Approve); stop=Add(controls,L("ui.stop"),Stop);
        pet.HorizontalAlignment=HorizontalAlignment.Right; pet.RenderTransformOrigin=new Point(.5,1); 
        pet.ToolTip=L("desktop.tip");
        LayoutControls();ReadCharacter();LocationChanged+=delegate {FollowBubble();};SizeChanged+=delegate {FollowBubble();};Loaded+=delegate {WearCharacter(false);Dispatcher.BeginInvoke(new Action(Greet),System.Windows.Threading.DispatcherPriority.ApplicationIdle);Dispatcher.BeginInvoke(new Action(ReadyModel),System.Windows.Threading.DispatcherPriority.ApplicationIdle);};pet.MouseEnter+=delegate {Greet();};
        
        Desktop(root); Interaction(); Extras(); PersonalitySettings(); SetupEntry(); ComposeCard();
        SizeChanged+=delegate { Anchor(); };
        IsVisibleChanged+=delegate { Draw(); };
        clock.Tick+=delegate { Draw(); };SourceInitialized+=delegate {ApplyDrawing();};
        SystemParameters.StaticPropertyChanged+=MotionChanged;
        deadline.Tick+=delegate { deadline.Stop(); if(child!=null){ HostLog("timeout"); if(cancelPending)timeoutPending=true; StopWithReason(Mood.Halt,L("trace.timeout")+" "+workerPhase); } };
        tray.Text=Title+" "+appVersion; tray.Icon=System.Drawing.SystemIcons.Application; tray.Visible=true;
        tray.DoubleClick+=delegate { Open(); };
        tray.ContextMenu=new Forms.ContextMenu(new[]{
            new Forms.MenuItem(L("app.name"),delegate { Open(); }),
            new Forms.MenuItem(L("ui.hide"),delegate { HideIdle(); }),
            new Forms.MenuItem(L("ui.exit"),delegate { Close(); }) });
        ContentRendered+=delegate {
            Guid nonce;
            if(Guid.TryParseExact(Environment.GetEnvironmentVariable("HEY_YAK_HANDSHAKE"),"N",out nonce)){
                Environment.SetEnvironmentVariable("HEY_YAK_HANDSHAKE",null);
                try {
                    Directory.CreateDirectory(home);
                    var file=Path.Combine(home,"ready-"+nonce.ToString("N")+".txt");
                    File.WriteAllText(file+".tmp",Process.GetCurrentProcess().Id+"|0.1.0-alpha.57.1");
                    File.Move(file+".tmp",file);
                } catch(Exception){HostLog("handshake_failed");}
            }
        };
        Closed+=delegate { SystemParameters.StaticPropertyChanged-=MotionChanged; Stop(); clock.Stop(); tray.Dispose(); CloseStudio(); FreeLocalModel(); };
        PreviewMouseDown+=delegate {MarkActive();};
        PreviewKeyDown+=delegate(object s,System.Windows.Input.KeyEventArgs e) {
            MarkActive();
            if(e.Key==System.Windows.Input.Key.Escape) Stop();
        };
        State(Mood.Rest,L("desktop.prompt"));
    }
    void Listen(){StartListening();}
    async void StartListening() {
        StopWake();
        Silence();
        if(!mic.IsEnabled || microphoneCancel!=null) return;
        audioTag=Guid.NewGuid().ToString("N");HostLog("audio_open");
        EarlyLook();
        int id=++voiceId; openingMic=true; State(Mood.Think,L("ui.starting_microphone"));
        var device=microphone.SelectedItem as MicrophoneCapture.Device;
        if(device==null){openingMic=false;State(Mood.Sigh,L("speech.no_microphone"));return;}
        var token=new System.Threading.CancellationTokenSource();microphoneCancel=token;
        string words=null;bool failed=false;
        try {
            State(Mood.Listen,L("ui.listening"));HeardOpen();HearNames();
            WarmEar();var along=new AlongTheWay();int hush=HushAfter();
            // Read here: the recording runs on another thread, and that one may not touch the controls of the window.
            Action<byte[],bool> heardSoFar=null;if(recognitionEngine.SelectedIndex==1)heardSoFar=(part,rest)=>Dispatcher.BeginInvoke(new Action(()=>HearAlong(along,part,rest,id)));
            var gain=microphoneGain.Value;bool playStartSound=listenSound.IsChecked==true;
            shortcutRecording=true;finishSpeaking=false;
            var wav=await Task.Run(()=>MicrophoneCapture.Record(device.Id,30000,gain,v=>Dispatcher.BeginInvoke(new Action(()=>microphoneLevel.Value=v)),token.Token,true,()=>{if(playStartSound)try{MicrophoneCapture.PlayListenCue();}catch(Exception){}},()=>finishSpeaking,heardSoFar,hush));
            shortcutRecording=false;
            if(id!=voiceId)return;
            State(Mood.Think,L("speech.transcribing"));
            words=null;if(along.Covers)try{words=await along.Last;}catch(Exception){}
            if(words==null)words=await RecognizeWave(wav);
            if(id!=voiceId)return;
            HostLog(String.IsNullOrWhiteSpace(words)?"audio_empty":"audio_success");HeardSays(words??"",true);earUsed=DateTime.UtcNow;
        } catch(Exception ex) {
            if(id!=voiceId) return;
            HostLog("audio_setup_failed");HostLog("audio_"+ex.GetType().Name);failed=true;if(cardMode=="listen")bubble.IsOpen=false;
        }finally{shortcutRecording=false;openingMic=false;microphoneLevel.Value=0;if(microphoneCancel==token)microphoneCancel=null;token.Dispose();}
        if(id!=voiceId)return;
        if(failed)State(Mood.Sigh,L("ui.check_windows_dictation_and_microphone_access_you_can_type_here"));
        else if(String.IsNullOrWhiteSpace(words))State(Mood.Sigh,L("ui.no_speech_detected_try_typing"));
        else {bool goes=autoSendSpeech.IsChecked==true || Gliding && SteerWord(words).Length>0;input.Text=words;handing=goes;try{State(Mood.Rest,L("ui.review_and_send"));}finally{handing=false;}if(goes){Execute("chat");RefreshSmall();}else if(!card.IsVisible)Open();}
    }
    bool SendLook(){
        if(child!=null || warmCore==null || externalWindow==0 || visualContext.IsChecked!=true || visualAssist.IsChecked!=true)return false;
        try{
            if(warmCore.HasExited)return false;
            byte[] line=Encoding.UTF8.GetBytes("{\"mode\":\"look\",\"window\":"+externalWindow+",\"pid\":"+externalPid+",\"stamp\":"+externalStamp+",\"ahead\":"+(readyModel.IsChecked==true && provider.SelectedIndex==0?"true":"false")+",\"conversation\":"+json.Serialize(conversation??"")+"}\n");
            var stream=warmCore.StandardInput.BaseStream;stream.Write(line,0,line.Length);stream.Flush();
            return true;
        }catch(Exception ex){HostLog(ex.GetType().Name);return false;}
    }
    // The model on this computer comes into memory while the person still thinks about the first request. A request that comes earlier waits for the same start.
    void ReadyModel(){ReadyModel(false);}
    void ReadyModel(bool chosenNow){
        if(readyModel.IsChecked!=true && !chosenNow || WithoutModel || OutsideBrain || provider.SelectedIndex!=0 || llama.IsChecked==true || String.IsNullOrWhiteSpace(model.Text))return;
        try{
            var python=PythonPath();
            if(!Path.IsPathRooted(python) || !File.Exists(python))return;
            var start=new ProcessStartInfo(python,"-I -B engine.py --ready \""+model.Text.Trim().Replace("\"","")+"\"");
            start.WorkingDirectory=AppDomain.CurrentDomain.BaseDirectory;start.UseShellExecute=false;start.CreateNoWindow=true;
            using(Process.Start(start)){}
            HostLog("model_ready");
        }catch(Exception ex){HostLog(ex.GetType().Name);}
    }
    void RetireWarmCore(){
        var idle=warmCore;warmCore=null;warmPython="";terminalActive=false;
        if(idle==null)return;
        try{if(!idle.HasExited)idle.Kill();}catch(Exception){}
        idle.Dispose();
    }
    void Stop() {
        bool scrolling=Gliding;if(scrolling){glideHalt.Set();HostLog("stop_scrolling");}
        // Only the scrolling was left: the waiting worker stays ready for the next request.
        if(scrolling && child==null && microphoneCancel==null && speech==null && !speakingNow){smallSaid="";State(Mood.Rest,L("instant.glide_stopped"));return;}
        StopWithReason(Mood.Halt,child!=null?T("stop.done"):L("ui.stopped"));
    }
    void CancelPendingCommand() {
        cancelPending=true;
        if(workerCancelEvent==null) { StopWithReason(Mood.Halt,L("ui.cancelled_before_execution_no_changes")); return; }
        workerCancelEvent.Set();
        TimeoutAfter(15);State(Mood.Work,L("ui.cancelled_before_execution_no_changes"));
    }
    bool InputCleanupPending(int pid) {
        try {
            var dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"HeyYak","InputRecovery");
            return Directory.Exists(dir) && Directory.GetFiles(dir,"input-"+pid+"-*.pending").Length>0;
        } catch(IOException) { return true; }
          catch(UnauthorizedAccessException) { return true; }
    }
    async void StopWithReason(Mood next,string message) {
        if(cooperativeStopping)return;
        HostLog("stop");if(live!=null && liveTitle!=null)liveTitle.Text=L("live.stopping");
        bool wasListening=microphoneCancel!=null && child==null;
        coreReady=false;
        RetireWarmCore();
        StopWake(); // The switch itself stays on: the call works again after a stop.
        CancelSetupJob();
        if(managedStarting)StopManaged();
        Silence();
        if(loading) UnloadNative(); ++voiceId; openingMic=false;if(microphoneCancel!=null){microphoneCancel.Cancel();microphoneCancel=null;}
        var rec=speech; speech=null;
        if(rec!=null) Task.Run(delegate { try { rec.RecognizeAsyncCancel(); rec.Dispose(); } catch {} });
        var stopping=child;
        if(stopping!=null && workerCancelEvent!=null){
            if(!timeoutPending)cooperativeStopping=true;
            workerCancelEvent.Set();
            try { await Task.Run(delegate { try { stopping.WaitForExit(2000); } catch(InvalidOperationException) {} }); }
            finally { if(!timeoutPending)cooperativeStopping=false; }
        }
        // A same-run terminal already presented is authoritative over a timeout.
        if(authoritativeTerminal){
            // The earlier task is already finished, but a recording that was just cancelled must
            // release the listening state, or the microphone and the text box stay locked.
            if(wasListening && child==null){HostLog("audio_cancelled");State(Mood.Rest,message);}
            return;
        }
        Finish(next,message);
    }
    void Finish(Mood next,string message) {
        if(cooperativeStopping)return;
        cancelPending=false;timeoutPending=false;
        if(desktopPresentation){
            desktopPresentation=false;Topmost=true;if(!small && !byVoice)card.Visibility=Visibility.Visible;
        }
        AcceptPointer();
        if(oneSnapshot && child!=null){vision.IsChecked=false;oneSnapshot=false;}
        EndPlanning();HostLog("finish_"+next.ToString());FeelResult(next);
        if(approved && next!=Mood.Happy && mutationUncertain){reviewButton.Visibility=Visibility.Visible;message+=Environment.NewLine+L("ui.outcome_unknown_check_the_window_before_retrying");}
        // Halt and failure already carry a specific terminal message. Leave
        // the pending block for the status handler below to display it.
        if(next!=Mood.Halt && next!=Mood.Sigh)EndChat(null);
        EndTracking(); reviewToken=null; deadline.Stop(); pending=null; var p=child; child=null;
        if(p!=null && coreReady && (next==Mood.Happy || next==Mood.Rest)){
            warmCore=p;warmPython=p.StartInfo.FileName;
        }else if(p!=null) try {
            if(!p.HasExited){p.Kill();p.WaitForExit(500);}
            if(InputCleanupPending(p.Id)){
                reviewButton.Visibility=Visibility.Visible;
                message+=Environment.NewLine+L("ui.input_cleanup_unknown");
            }
        } catch(InvalidOperationException) {}
        catch(System.ComponentModel.Win32Exception) { message=L("ui.could_not_stop_worker_check_the_target"); next=Mood.Sigh; }
        if(next==Mood.Halt || next==Mood.Sigh)Conclude(message,next);
        if(warmCore==null && workerCancelEvent!=null){workerCancelEvent.Dispose();workerCancelEvent=null;}
        if(!coreReady || (next!=Mood.Happy && next!=Mood.Rest))terminalActive=false;
        coreReady=false;

        if(executingStep!=null){
            ReleasePlan();input.Clear();criterion.Clear();windows.SelectedIndex=-1;
            message+=Environment.NewLine+L("plan.inspect");
        }
        if(next==Mood.Halt || next==Mood.Sigh)smallAnswer=DisplayMessage(message);
        approved=false; State(next,message);
    }
    async Task Write(Process p,object data) {
        byte[] line=Encoding.UTF8.GetBytes(json.Serialize(data)+"\n");
        var stream=p.StandardInput.BaseStream;
        await Task.Run(delegate { stream.Write(line,0,line.Length); stream.Flush(); });
        if(child==p)HostLog("frame_flushed");
    }
    [System.Runtime.InteropServices.DllImport("user32.dll",EntryPoint="GetWindowLongW")]
    static extern int WindowStyleBits(IntPtr window,int index);
    [System.Runtime.InteropServices.DllImport("user32.dll",EntryPoint="SetWindowLongW")]
    static extern int SetWindowStyleBits(IntPtr window,int index,int value);
    void AcceptPointer(){
        // A worker that was stopped during an action cannot restore this itself.
        var handle=new System.Windows.Interop.WindowInteropHelper(this).Handle;
        if(handle==IntPtr.Zero)return;
        int bits=WindowStyleBits(handle,-20);
        if((bits&0x20)!=0)SetWindowStyleBits(handle,-20,bits&~0x20);
    }
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool SetForegroundWindow(IntPtr window);
    long activeTarget;
    async void Approve() {
        var p=child; if(p==null || approved || mood!=Mood.Ask || pending==null || readOnlyMode.IsChecked==true) return;
        if(activeTarget!=0 && !SetForegroundWindow(new IntPtr(activeTarget))){Finish(Mood.Halt,L("ui.target_changed_refresh"));return;}
        var key=pending; pending=null; TimeoutAfter(30); approved=true; State(Mood.Work,L("ui.applying"));
        try { await Write(p,new { approve=key }); } catch { if(child==p) Finish(Mood.Sigh,L("ui.worker_disconnected")); }
    }
    public sealed class Event { public bool? acted {get;set;} public bool? confirmed {get;set;} public string kind {get;set;} public string token {get;set;} public string text {get;set;} public string reason {get;set;} public string run {get;set;} public Outcome outcome {get;set;} public bool reviewEligible {get;set;} public bool riskEligible {get;set;} public bool riskAccepted {get;set;} public bool? mutationUncertain {get;set;} }
    public sealed class Outcome { public string status {get;set;} public bool requires_review {get;set;} }
    void Run() { Execute(windows.SelectedItem==null?"chat":"task"); }
    Process NewCore(string python){
        var p=new Process();
        var start=p.StartInfo;
        if(workerCancelEvent!=null)workerCancelEvent.Dispose();
        string cancelName="Local\\HeyYakCancel-"+Guid.NewGuid().ToString("N");
        workerCancelEvent=new System.Threading.EventWaitHandle(false,System.Threading.EventResetMode.ManualReset,cancelName);
        start.EnvironmentVariables["HEYYAK_CANCEL_EVENT"]=cancelName;start.EnvironmentVariables["HEYYAK_GLIDE"]=GlideName;
        if(developerMode.IsChecked==true)start.EnvironmentVariables[DeveloperModeEnv]="1";
        else start.EnvironmentVariables.Remove(DeveloperModeEnv);
        start.FileName=python;
        start.Arguments="-I -B -u worker.py --core"; start.WorkingDirectory=AppDomain.CurrentDomain.BaseDirectory;
        start.UseShellExecute=false; start.RedirectStandardInput=true; start.RedirectStandardOutput=true;
        start.CreateNoWindow=true; start.StandardOutputEncoding=Encoding.UTF8;
        return p;
    }
    async void Execute(string mode) {
        if(heard)return;
        Silence();
        if(mode=="chat" && !showingSetup && Steer())return;
        if(mode=="chat" && child==null)Feel(input.Text);
        if(child!=null)return;
        if(showingSetup || !send.IsEnabled || loading || managedStarting) return;
        SyncDesktopSettings();
        DefaultRouter();
        var item=windows.SelectedItem as ComboBoxItem;
        if(mode=="task" && (item==null || String.IsNullOrWhiteSpace(input.Text) || String.IsNullOrWhiteSpace(model.Text))) {
            State(Mood.Sigh,L("ui.select_a_window_enter_a_request_and_check_the_model")); return;
        }
        if(mode=="call" && (readOnlyMode.IsChecked==true || !input.Text.Trim().StartsWith("{"))) {
            status.Text=L("ui.check_read_only_mode_and_input")+L("task.sample"); return;
        }
        if((mode=="tabs" || mode=="selectTab") && item==null){status.Text=L("tab.window");return;}
        if(mode=="selectTab" && (readOnlyMode.IsChecked==true || tabList.SelectedItem==null)){status.Text=L("tab.required");return;}
        var t=item==null?Tuple.Create(0L,0,"",0L):(Tuple<long,int,string,long>)item.Tag;
        if(mode=="chat" && mediaData.Length>0){status.Text=L("bridge.audio");ShowSettings();return;}
        if(mode=="chat" && String.IsNullOrWhiteSpace(input.Text)) return;
        var python=PythonPath();
        if(!Path.IsPathRooted(python) || !File.Exists(python) || !String.Equals(Path.GetFileName(python),"python.exe",StringComparison.OrdinalIgnoreCase)) {
            ShowSettings(); status.Text=L("ui.choose_trusted_python_3_12"); return;
        }
        bool active=(mode=="chat" || mode=="task" || mode=="selectTab" || mode=="call") && desktopInput.IsChecked==true && readOnlyMode.IsChecked!=true;
        if(active && !shortcut){ status.Text=L("mode.unavailable");return; }
        if((mode=="task" && fileLabel.Text.Length>0) || (mode=="chat" && photo.Length>0 && visionChoice.Length==0 && (provider.SelectedIndex<1 || provider.SelectedIndex>3))){
            status.Text=L("chat.chatOnly");return;
        }
        if(mode=="chat"){
            // One picture is drawn with the words that were heard. Everything that takes time comes after it.
            Heard(input.Text);await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Loaded);
            if(!heard || child!=null){NotTaken();return;}
        }
        if(managedSelected && !OutsideBrain && !WithoutModel && (mode=="task" || mode=="chat" || mode=="ready") &&
           provider.SelectedIndex==0 && llama.IsChecked==true && model.Text==ManagedAlias){
            if(!await EnsureManaged()){NotTaken();return;}
        }
        if(!ConfirmCloud(mode)){NotTaken();return;}
        if(!BeginStep()){NotTaken();return;}
        StopWake();
        string submittedGoal=input.Text;if(mode=="chat"){Tongue(submittedGoal);if(answerLanguage.SelectedIndex>0)tongue=speechLanguages[answerLanguage.SelectedIndex-1];}
        sceneChat=chatRunning=mode=="chat";fullAsked=acted=endSure=endAsks=false;rateNow=null;ForgetScene();smallAnswer=smallSaid="";pendingScene="";newScenePending=false;
        sceneRequest=sceneChat?submittedGoal:"";
        sceneProduced=false;
        if(mode=="chat" || mode=="media"){ForgetFailure();BeginChat();input.Clear();}
        activeTarget=active?t.Item1:0;
        if(warmCore!=null && (!String.Equals(warmPython,python,StringComparison.OrdinalIgnoreCase) || warmCore.HasExited))RetireWarmCore();
        bool reuseCore=warmCore!=null;
        var p=reuseCore?warmCore:NewCore(python);
        warmCore=null;warmPython="";coreReady=false;child=p;heard=false;
        if(active){
            inputMode.ToolTip=L("mode.warn");
            trackPointer=true;
        }
        State(Mood.Think,mode=="task"?L("ui.reading_the_selected_window"):L("task.wait"));RefreshSmall();
        if(mode!="task" && mode!="models" && mode!="reuse") settings.Visibility=Visibility.Collapsed;
        if(mode=="chat" || mode=="task" || mode=="review")ShowTools(false);
        lastObservation="";attemptedTool=false;workerPhase="start";mutationUncertain=true;cancelPending=false;timeoutPending=false;authoritativeTerminal=false; activity.Items.Clear(); StepTimeout(mode=="media"?540:mode=="tune"?240:110);
        try {
            if(!reuseCore)p.Start();
            runTag=Guid.NewGuid().ToString("N");HostLog("start");
            var speechTag=audioTag;audioTag="";
            await Write(p,new {hostRun=runTag,answerIn=answerLanguage.SelectedIndex>0?speechLanguages[answerLanguage.SelectedIndex-1]:"",feelingAnswer=mode=="chat"?feelingAnswer:"",audioRun=speechTag,closePopups=closePopups.IsChecked==true,googleAdvisor=askGoogle.IsChecked==true,googleFirst=googleFirst.IsChecked==true,googleSees=googleSees.IsChecked==true,expertRoles=expertRoles,expertsOnly=expertsOnly.IsChecked==true,expertTeacher=expertTeacher.IsChecked==true,intentSearch=intentSearch.SelectedIndex>=2,searchMode=new[]{"off","manual","auto","research"}[Math.Max(0,intentSearch.SelectedIndex)],diagnostics=diagnosticCapture.IsChecked==true,shareResults=shareResults.IsChecked==true,visualAssist=visualAssist.IsChecked==true,visualContext=visualContext.IsChecked==true,desktopInput=desktopInput.IsChecked==true,visualExternal=visualExternal.IsChecked==true,directVisualProfile=DirectVisualProfile,interactionMode=DesktopMode,browserMode=DesktopMode,externalWindow=visualContext.IsChecked==true?externalWindow:0L,externalPid=visualContext.IsChecked==true?externalPid:0,externalStamp=visualContext.IsChecked==true?externalStamp:0L,mediaServer=mediaServer.Text.Trim(),yakModel=mode=="chat"?YakModel():"",yakWay=yakWay,yakStyle=yakStyle,yakCheck=yakCheck,yakItem=mode=="chat"?ItemOfChat():"",yakPhoto=mode=="chat"?TakeYakPhoto():"",yakKey=mode=="chat" && YakModel().Length>0?MediaKey():"",mediaData=mode=="media"?(photo.Length>0?photo:mediaData):"",mediaMime=mode=="media"?(photo.Length>0?"image/jpeg":mediaMime):"",linkedWindow=linkedWindow,linkedPid=linkedPid,linkedStamp=linkedStamp,linkedTitle=linkedTitle,lastTarget=lastTarget,lastFolder=lastFolder,recentGoals=recentGoals.ToArray(),agent=autoApproveActions.IsChecked==true || askActions.IsChecked!=true,agentTools=AgentToolsEnabled(),conversation=conversation,resumeContext=resumedChat,tone=tone.SelectedIndex,document=mode=="chat"?document:"",photo=mode=="chat"?photo:"",checkpoint=mode=="stepHistory"?plan.Steps[0].Id:executingStep,tabName=mode=="selectTab"?tabList.SelectedItem as string:null,criterion=mode=="task"?criterion.Text:"",profile=profile.SelectedIndex,context=contextSize.Text,active=active,shortcut=shortcut,hasKey=secret.Password.Length>0,provider=(mode=="task" || mode=="chat" || mode=="ready")?provider.SelectedIndex:0,apiKey=(mode=="task" || mode=="chat")?secret.Password:"",strings=labels,mode=mode,hostHwnd=hookWindow.ToInt64(),llama=llama.IsChecked==true,useNotes=useNotes.IsChecked==true,memory=memory.IsChecked==true,vision=vision.IsChecked==true,browser=browser.IsChecked==true,port=port.Text,hwnd=t.Item1,pid=t.Item2,targetStamp=t.Item4,title=t.Item3,host=Process.GetCurrentProcess().Id,sceneTurns=sceneChat?sceneTurns.ToArray():null,sceneDiscussion=sceneChat?sceneDiscussion.ToArray():null,sceneImage=sceneChat?sceneImage:"",scenePrompt=sceneChat?scenePrompt:"",sceneAnchor=sceneChat?sceneAnchor:"",visionChoice=sceneChat?visionChoice:"",storyChoice=sceneChat?storyChoice:"",imageChoice=sceneChat?(imageUseMain?model.Text.Trim():imageChoice):"",videoChoice=sceneChat?(videoUseMain?model.Text.Trim():videoChoice):"",imageOptions=sceneChat?imageOptions:"",videoOptions=sceneChat?videoOptions:"",mediaKey=sceneChat && (imageChoice.Length>0 || videoChoice.Length>0 || visionChoice.Length>0 || storyChoice.Length>0 || imageUseMain || videoUseMain)?MediaKey():"",model=model.Text.Trim(),goal=submittedGoal,readOnly=readOnlyMode.IsChecked==true });
            while(child==p) {
                string line=await p.StandardOutput.ReadLineAsync();
                if(child!=p) return;
                if(cooperativeStopping){if(line==null)return;continue;}
                if(line==null) { Finish(Mood.Halt,timeoutPending?L("trace.timeout")+" "+workerPhase:L("ui.window_changed_or_worker_stopped_refresh")); return; }
                Event ev=json.Deserialize<Event>(line);
                if(!String.IsNullOrEmpty(ev.run) && !String.Equals(ev.run,runTag,StringComparison.Ordinal))continue;
                if(TerminalEvent(ev.kind))authoritativeTerminal=true;
                if(ev.kind!="partial" && ev.kind!="mouse" && ev.kind!="typing" && ev.kind!="aside" && ev.kind!="seen"){
                    workerPhase=ev.kind;if(ev.mutationUncertain.HasValue)mutationUncertain=ev.mutationUncertain.Value;HostLog("received");
                }
                if(ev.kind!="planning" && ev.kind!="usage" && ev.kind!="taskRating" && ev.kind!="taskBegun" && ev.kind!="loading")EndPlanning();
                switch(ev.kind) {
                    case "loading":
                        // Moving a model into memory is not thinking, so it has a time limit of its own.
                        if(ev.token=="start"){loadingFrom=planningTimer.IsEnabled;planningTimer.Stop();planningWatch.Stop();TimeoutAfter(330);State(Mood.Think,ev.text);ShowLoading(ev.text,true);}
                        else{ShowLoading("",false);if(loadingFrom){planningWatch.Start();planningTimer.Start();TimeoutAfter(planningLimit+1);}else StepTimeout(110);}
                        break;
                    case "sceneStart":newScenePending=true;break;
                    case "scenePrompt":
                        pendingScene=ev.text;lastMediaModel=ev.token;
                        if(live!=null)liveTitle.Text=L("gen.wait")+" · "+ev.token;
                        break;
                    case "mediaProgress":
                        TimeoutAfter(300);State(Mood.Work,ev.text);
                        if(live!=null)liveTitle.Text=ev.text;break;
                    case "yakSelf":YakSelf(ev.text,ev.token);break;
                    case "generated":
                        TimeoutAfter(300);SceneResult(ev.text,ev.token=="video");GeneratedCard(ev.text,ev.token=="video");break;
                    case "planning":
                        int budget;
                        if(!Int32.TryParse(ev.token,out budget))budget=18;
                        planningLimit=Math.Max(1,Math.Min(OutsideBrain?910:93,budget+3));
                        planningLabel=ev.text;
                        State(Mood.Think,ev.text);
                        if(mode=="chat")ShowProgress(ev.text,"wait");
                        planningWatch.Restart();planningTimer.Start();TimeoutAfter(planningLimit+1);break;
                    case "observation":
                        if(active)desktopPresentation=true;
                        lastObservation=ev.text;
                        activity.Items.Add(ev.text);activity.ScrollIntoView(ev.text);
                        State(Mood.Work,ev.text);StepTimeout(25);break;
                    case "runningTool":
                        if(active)desktopPresentation=true;
                        attemptedTool=true;
                        StepTimeout(115);State(Mood.Work,ev.text);break;
                    case "approvalAck": TimeoutAfter(30);State(Mood.Work,L("ui.applying"));break;
                    case "coreReady":coreReady=true;terminalActive=ev.token=="terminal";break;
                    case "partial":
                        if(mode=="chat" && pendingText!=null){pendingText.Visibility=Visibility.Visible;pendingText.Text=DisplayMessage(ev.text);feed.ScrollToEnd();}
                        break;
                    case "usage": if(mode=="chat" && ev.text.StartsWith("{")){usage=ev.text;LiveTick(null,null);}break;
                    case "taskBegun": if(mode=="chat")begunTurn=ev.text;break; // Known from the beginning, so that a stopped request can be judged as well.
                    case "taskRating": if(mode=="chat")ratingTurn=ev.text;break;
                    case "mouse": clickAt=motionTime.ElapsedMilliseconds; ActedHere(); ShowActionRing(); break;
                    case "seen": ShowSeen(ev.text); break;
                    case "plan": ShowPlan(ev.text); break; // The switch to show what Yak sees: frames around what he found.
                    case "aside": AsideFrom(ev.text); break; // Yak is about to press there: his card and he himself make room first.
                    case "typing": keyAt=motionTime.ElapsedMilliseconds; stroke++; break;
                    case "step": StepTimeout(mode=="media"?540:mode=="tune"?240:110); State(Mood.Work,L("ui.reading")+ev.text); break;
                    case "review":
                        if(mode!="review" || String.IsNullOrEmpty(ev.token)){ Stop(); return; }
                        reviewToken=ev.token;reviewDetail=ev.text;
                        observedReview.Visibility=absentReview.Visibility=ev.riskAccepted?Visibility.Collapsed:Visibility.Visible;
                        acknowledgeReview.Visibility=ev.reviewEligible?Visibility.Visible:Visibility.Collapsed;
                        riskReview.Visibility=ev.riskEligible?Visibility.Visible:Visibility.Collapsed;
                        revokeReview.Visibility=ev.riskAccepted?Visibility.Visible:Visibility.Collapsed;
                        TimeoutAfter(120);ShowTools(false);Open();State(Mood.Ask,ev.text);Turn(L("app.name"),ev.text,false);break;
                    case "taskPlan":if(mode=="chat")TakePlan(ev.text,ev.token);break; // The bubble ticks a step only when the worker says that the next one began.
                    case "toolStep":
                        StepTimeout(110);State(Mood.Work,ev.text);
                        if(mode=="chat" && !String.IsNullOrEmpty(ev.token))ShowProgress(ev.text,ev.token);
                        break;
                    case "saying":
                        // One sentence about what comes now: shown in the bubble, and spoken when answers are spoken. The work goes on meanwhile.
                        StepTimeout(110);State(Mood.Work,ev.text);if(mode=="chat")ShowProgress(ev.text,"named");
                        SayStep(ev.text);
                        break;
                    case "planPause":
                        // The developer asked to look at every plan before it is carried out, so this asks even in Developer Mode.
                        if(String.IsNullOrEmpty(ev.token)){Stop();return;}
                        deadline.Stop();
                        if(!ReviewCommand(ev.text) || child!=p){if(child==p)CancelPendingCommand();return;}
                        HostLog("plan_pause_approved");TimeoutAfter(15);State(Mood.Work,L("trace.await"));
                        await Write(p,new {approve=ev.token});
                        break;
                    case "commandReview":
                        if(readOnlyMode.IsChecked==true || String.IsNullOrEmpty(ev.token)){Stop();return;}
                        deadline.Stop();
                        // Developer Mode is the owner's advance approval of every task operation: no dialog.
                        if(developerMode.IsChecked==true)HostLog("developer_mode_approval");
                        else if(!ReviewCommand(ev.text) || child!=p){if(child==p)CancelPendingCommand();return;}
                        if(activeTarget!=0 && !SetForegroundWindow(new IntPtr(activeTarget))){Finish(Mood.Halt,L("ui.target_changed_refresh"));return;}
                        approved=true;workerPhase="approval";HostLog("run_once");
                        TimeoutAfter(15);State(Mood.Work,L("trace.await"));
                        await Write(p,new {approve=ev.token});
                        break;
                    case "routine":
                    case "confirm":
                        if(readOnlyMode.IsChecked!=true && !String.IsNullOrEmpty(ev.token) &&
                           (autoApproveActions.IsChecked==true || developerMode.IsChecked==true)){
                            if(activeTarget!=0 && !SetForegroundWindow(new IntPtr(activeTarget))){Finish(Mood.Halt,L("ui.target_changed_refresh"));return;}
                            approved=true;TimeoutAfter(30);State(Mood.Work,L("ui.applying"));
                            await Write(p,new { approve=ev.token });
                            if(child!=p)return;
                            break;
                        }
                        if(readOnlyMode.IsChecked==true || String.IsNullOrEmpty(ev.token)) {
                            Finish(Mood.Halt,L("ui.change_blocked_in_read_only_mode")); return;
                        }
                        // The person decides in their own time. A hand or a voice that needs longer must not lose the task.
                        pending=ev.token; deadline.Stop(); State(Mood.Ask,ev.text); break;
                    case "dispatch": StepTimeout(mode=="media"?540:115);State(Mood.Work,L("ui.applying_step")+ev.text); break;
                    case "verified":
                        if(!approved) { Finish(Mood.Sigh,L("ui.target_changed_refresh")); return; }
                        approved=false;
                        string lineItem=L("ui.verified")+ev.text;
                        activity.Items.Add(lineItem); activity.ScrollIntoView(lineItem);
                        State(Mood.Work,lineItem); StepTimeout(110); break;
                    case "repeat": Finish(Mood.Halt,L("ui.stopped_to_avoid_repeating_a_step")); return;
                    case "limit": Finish(Mood.Halt,L("ui.stopped_at_six_changes_check_progress")); return;
                    case "readonly": Finish(Mood.Halt,L("ui.change_blocked_in_read_only_mode")); return;
                    case "changed": approved=false; Finish(Mood.Halt,L("ui.target_changed_refresh")); return;
                    case "receipt": StepTimeout(110);approved=false; break;
                    case "blocked":
                        if(executingStep!=null){
                            if(!UpdatePlan(delegate(PlanData d){d.Steps[0].Review=false;})){
                                Finish(Mood.Sigh,L("plan.error"));return;
                            }
                            ReleasePlan();
                        }
                        string blockedText=ev.text;
                        if(ev.outcome!=null && ev.outcome.status=="cancelled_before_execution"){
                            cancelPending=false;
                            if(String.IsNullOrEmpty(blockedText))blockedText=L("ui.cancelled_before_execution_no_changes");
                            if(ev.outcome.requires_review && !blockedText.Contains(L("review.blocked")))
                                blockedText+=Environment.NewLine+L("review.blocked");
                        }
                        Finish(Mood.Halt,blockedText);return;
                    case "utility":
                        if(mode=="review"){
                            ShowTools(false);
                            reviewButton.Visibility=Visibility.Collapsed;
                            if(failureText.Contains(L("review.blocked")) || failureText.Contains(L("ui.outcome_unknown_check_the_window_before_retrying"))){
                                failureText="";detailsButton.Visibility=Visibility.Collapsed;
                            }
                        }
                        if(mode=="tabs"){
                            var names=json.Deserialize<string[]>(ev.text);
                            tabList.ItemsSource=names;
                            Finish(Mood.Rest,String.Format(L("tab.count"),names.Length));
                            tabList.IsDropDownOpen=names.Length>0;return;
                        }
                        if(mode=="selectTab") tabList.ItemsSource=null;
                        if(mode=="reuse") {
                            var goals=json.Deserialize<string[]>(ev.text);
                            routines.ItemsSource=goals; Finish(Mood.Rest,goals.Length==0?L("ui.no_saved_actions"):L("ui.review_and_send"));
                            routines.IsDropDownOpen=goals.Length>0; return;
                        }
                        if(mode=="forget"){ routines.ItemsSource=null;input.Clear(); }
                        if(mode=="clear" || mode=="forget") { ClearScene();thread.Children.Clear();bubble.IsOpen=false; routines.ItemsSource=null; activity.Items.Clear(); }
                        if(mode=="models") {nativeModelIds=ev.text.Split(new[]{(char)10},StringSplitOptions.RemoveEmptyEntries); ApplyNativeModelSearch(); choices.IsDropDownOpen=choices.HasItems;} Finish(Mood.Rest,ev.text); return;
                    case "dependency": Finish(Mood.Sigh,L("ui.missing_dependency")+" · "+ev.text); return;
                    case "fileContext":
                    case "bindTarget":
                        if(mode=="chat" && pendingText!=null){
                            lastTarget=ev.kind=="fileContext"?"explorer":ev.text;
                            lastFolder=ev.kind=="fileContext"?ev.text:"";
                            BindObserved(ev.token);
                        }
                        break;
                    case "desktopContext":
                        if(mode=="chat" && pendingText!=null){
                            lastTarget=ev.text;lastFolder=ev.text=="explorer"?(ev.token??""):"";
                            int appPid;
                            if(ev.text=="app" && Int32.TryParse(ev.token,out appPid))TrackLaunch(beforeChat,appPid);
                            else if(ev.text=="explorer")TrackLaunch(beforeChat,0);
                            else if(ev.text!="calculator")ForgetWindow();
                        }
                        break;
                    case "launch":
                        if(mode!="chat" || pendingText==null || fileLabel.Text.Length!=0 || !KnownLaunch(ev.text) || !AgentToolsEnabled()){
                            Finish(Mood.Halt,L("ui.stopped"));return;
                        }
                        deadline.Stop();Launch(ev.text,true);return;
                    case "chooseWindow":
                        if(mode!="chat"){Stop();return;}
                        EndChat(L("yak.target"));Finish(Mood.Rest,L("yak.target"));
                        input.Text=ev.text;ShowTools(true);targetSection.IsExpanded=true;RefreshTargets();windows.BringIntoView();return;
                    case "answer":
                        acted|=ev.acted==true;endSure=ev.confirmed==true;endAsks=ev.reason=="clarification";
                        smallAnswer=DisplayMessage(ev.text);if(mode=="chat" || mode=="media")EndChat(ev.text);
                        Finish(Mood.Happy,mode=="chat"?L("desktop.done"):L("ui.model_reply")+"\n"+ev.text); SayAnswer(ev.text); return;
                    case "providerError":
                        Finish(Mood.Sigh,ev.text); return;
                    default: Finish(Mood.Sigh,L("ui.check_the_window_and_local_model")+ev.text); return;
                }
            }
        } catch(Exception ex) { if(child==p) HostLog(ex.GetType().Name); if(child==p) Finish(Mood.Sigh,L("ui.check_setup")+ex.GetType().Name); }
        finally { if(warmCore!=p) p.Dispose(); }
    }
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool AllowSetForegroundWindow(int process);
    static bool OwnInstance(System.Threading.Mutex instance,int wait){
        try{return instance.WaitOne(wait);}
        catch(System.Threading.AbandonedMutexException){return true;}
    }
    static bool startAgain; // The person chose another language, which is read when Yak starts.
    [STAThread] static void Main() {
        Live();
        if(startAgain)try{using(Process.Start(new ProcessStartInfo(System.Reflection.Assembly.GetExecutingAssembly().Location){UseShellExecute=false})){}}catch(System.ComponentModel.Win32Exception){}
    }
    static void Live() {
        if(Newest.Started())return;
        // One Yak per signed-in user session, whichever folder or build starts it.
        System.Threading.Mutex instance;System.Threading.EventWaitHandle show;
        try{
            instance=new System.Threading.Mutex(false,"Local\\HeyYak-Instance");
            show=new System.Threading.EventWaitHandle(false,System.Threading.EventResetMode.AutoReset,"Local\\HeyYak-Show");
        }catch(UnauthorizedAccessException){return;} // An elevated Yak already owns the instance.
        using(instance)using(show){
            if(!OwnInstance(instance,0)){
                AllowSetForegroundWindow(-1);
                show.Set();
                // Continue only if the earlier Yak was already closing.
                if(!OwnInstance(instance,3000))return;
            }
            try{
                // The program comes first, because the windows take their colours from it.
                Palette.DrawSafely();var program=new Application();ResourceDictionary look;using(var stream=typeof(Yak).Assembly.GetManifestResourceStream("StudioTheme.xaml"))look=(ResourceDictionary)System.Windows.Markup.XamlReader.Load(stream);
                program.Resources=look;look["OnWord"]=L("switch.on");look["OffWord"]=L("switch.off");EasyToHit(look);Palette.Shape=button=>{Dress(button,Role.Second);};Palette.Begin(L);
                // Work that is begun while the window is being built has to come back to this thread too, otherwise it ends the program.
                System.Threading.SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
                var yak=new Yak();yak.ContentRendered+=delegate {yak.TellRestored();WhatsNew.Once(yak,"yak",L);};
                if(Array.Exists(Environment.GetCommandLineArgs(),arg=>arg=="--animation-lab"))yak.ContentRendered+=delegate {yak.OpenAnimationLab();};
                var waiting=System.Threading.ThreadPool.RegisterWaitForSingleObject(show,delegate {
                    yak.Dispatcher.BeginInvoke(new Action(delegate {yak.Open();}));
                },null,System.Threading.Timeout.Infinite,false);
                yak.Closed+=delegate {waiting.Unregister(null);};
                program.Run(yak);
            }finally{instance.ReleaseMutex();}
        }
    }
}
