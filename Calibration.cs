// User-facing text must use translation keys only, including English. Edit language resources first.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using System.Web.Script.Serialization;
// Click calibration, a program of its own: real targets, a visible result for every press, a practice page for whole tasks, and the press settings that Yak reads before each click.
sealed partial class Calibration {
    static readonly string home=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"HeyYak");
    static readonly Dictionary<string,string> labels=new Dictionary<string,string>();
    static readonly JavaScriptSerializer json=new JavaScriptSerializer();
    static string python="";static int language;
    // languages.txt keeps one text per line, so a line break is written as a backslash and n there.
    static string L(string key){string value;return labels.TryGetValue(key,out value)?value.Replace("\\n","\n"):"["+key+"]";}
    static Brush Ink(string hex){return (Brush)new BrushConverter().ConvertFromString(hex);}
    static TextBlock Copy(string key,double size,string color){return new TextBlock {Text=L(key),FontSize=size,Foreground=Ink(color),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,5,0,7)};}
    static StackPanel Row(){return new StackPanel {Orientation=Orientation.Horizontal};}
    static CheckBox Option(string key){return new Tick {Content=L(key),Margin=new Thickness(4)};}
    static Button Add(Panel row,string caption,Action action){
        var b=new Button {Content=caption,Background=Brushes.Teal,Foreground=Brushes.White,BorderThickness=new Thickness(0),Padding=new Thickness(12,6,12,6),Margin=new Thickness(0,0,6,4)};b.IsEnabledChanged+=delegate {b.Foreground=b.IsEnabled?Brushes.White:Ink("#5B6B73");};b.Click+=delegate {action();};row.Children.Add(b);return b;
    }
    // What the controls themselves noticed, so that a check needs no guess. Typed text is not kept.
    static readonly object noteLock=new object();static event Action<string> Noted;
    static void Note(string target,string value){
        var seen=Noted;if(seen!=null)seen(DateTime.Now.ToString("HH:mm:ss.fff")+"   "+target+"   "+value);
        lock(noteLock)try{
            var folder=Path.Combine(home,"Logs");Directory.CreateDirectory(folder);
            File.AppendAllText(Path.Combine(folder,"calibration-"+DateTime.Now.ToString("yyyyMMdd")+".jsonl"),json.Serialize(new {time=DateTimeOffset.Now.ToString("o"),target=target,value=value})+Environment.NewLine);
        }catch(Exception){}
    }
    static async Task Write(Process p,object data){
        byte[] line=Encoding.UTF8.GetBytes(json.Serialize(data)+"\n");var stream=p.StandardInput.BaseStream;
        await Task.Run(delegate {stream.Write(line,0,line.Length);stream.Flush();});
    }
    static string PythonPath(){
        foreach(var path in new[]{python,Path.Combine(AppDomain.CurrentDomain.BaseDirectory,@"Python\python.exe"),Path.Combine(home,@"runtime\Scripts\python.exe")})if(path.Length>0 && File.Exists(path))return path;
        return "";
    }
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr window);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool ShowWindow(IntPtr window,int how);
    // A second start only tells the open window which page is wanted.
    [System.Runtime.InteropServices.DllImport("user32.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode)] static extern int RegisterWindowMessage(string name);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool PostMessage(IntPtr window,int message,IntPtr w,IntPtr l);
    static readonly int ResultsMessage=RegisterWindowMessage("HeyYak-Calibration-Results");
    static bool showResults,resultsWanted;static TabItem examsTab;static TabControl resultTables;TabItem costsTab;
    [System.Runtime.InteropServices.DllImport("user32.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode)] static extern IntPtr FindWindow(string kind,string title);
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)] struct Edges {public int Left,Top,Right,Bottom;}
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr window,out Edges edges);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
    // The conversation of Yak stays above every window. Where there is room, this window opens beside it and not under it.
    void BesideYak(Window win){
        Edges yak;var other=FindWindow(null,L("app.name"));var source=PresentationSource.FromVisual(win);
        if(other==IntPtr.Zero || !IsWindowVisible(other) || source==null || !GetWindowRect(other,out yak))return;
        var scale=source.CompositionTarget.TransformFromDevice;double left=yak.Left*scale.M11,right=yak.Right*scale.M11;var area=SystemParameters.WorkArea;
        if(right<=win.Left || left>=win.Left+win.ActualWidth)return;
        if(left-area.Left>=area.Right-right)win.Left=Math.Max(area.Left,left-win.ActualWidth-8);
        else win.Left=Math.Min(area.Right-win.ActualWidth,right+8);
    }
    void ShowResults(){Simple(false);resultsWanted=true;examsTab.Content=Models();pages.SelectedItem=costsTab;resultTables.SelectedItem=examsTab;}
    [STAThread] static void Main(string[] args){
        bool first;
        using(var one=new System.Threading.Mutex(true,"Local\\HeyYak-Calibration",out first)){
            showResults=args.Length>1 && args[1]=="--results";
            if(!first){
                if(showResults)PostMessage(new IntPtr(0xFFFF),ResultsMessage,IntPtr.Zero,IntPtr.Zero);
                foreach(var other in Process.GetProcessesByName(Process.GetCurrentProcess().ProcessName))if(other.MainWindowHandle!=IntPtr.Zero){ShowWindow(other.MainWindowHandle,9);SetForegroundWindow(other.MainWindowHandle);}
                return;
            }
            if(args.Length>0)python=args[0];
            int language=0;
            try{var prefs=File.ReadAllLines(Path.Combine(home,"preferences.txt"));if(prefs.Length>2)Int32.TryParse(prefs[2],out language);}catch(IOException){}catch(UnauthorizedAccessException){}
            if(language!=1)language=0;Calibration.language=language;
            using(var reader=new StreamReader(typeof(Calibration).Assembly.GetManifestResourceStream("languages.txt"))){
                string line;while((line=reader.ReadLine())!=null){if(line.StartsWith("#") || line.Length==0)continue;var parts=line.Split('|');labels.Add(parts[0],parts[language+1]);}
            }
            var program=new Calibration();new Application().Run(program.Build());
        }
    }
    public sealed class Event {public string kind {get;set;} public string text {get;set;}}
    public sealed class ClickSettings {
        public int hold {get;set;} public int gap {get;set;} public int settle {get;set;} public int speed {get;set;} public int menu {get;set;} public int effect {get;set;} public bool ring {get;set;}
        public ClickSettings(){hold=50;gap=50;settle=0;speed=100;menu=1500;effect=700;ring=true;}
    }
    public sealed class ClickReply {public string status {get;set;}}
    sealed class ClickStep {public Func<FrameworkElement> Place;public string Operation;}
    sealed class ClickTarget {public string Key;public TextBlock Result;public Border Row;public readonly List<ClickStep> Steps=new List<ClickStep>();public bool Done;public int Passed,Tried;}
    [System.Runtime.InteropServices.DllImport("user32.dll",EntryPoint="GetAsyncKeyState")] static extern short ClickKeyState(int key);
    string ClickSettingsPath {get {return Path.Combine(home,"click-settings.json");}}
    ClickSettings clickSettings;
    ClickSettings ReadClickSettings(){
        if(clickSettings!=null)return clickSettings;
        try{if(File.Exists(ClickSettingsPath))clickSettings=json.Deserialize<ClickSettings>(File.ReadAllText(ClickSettingsPath));}catch(Exception){}
        return clickSettings=clickSettings??new ClickSettings();
    }
    void SaveClickSettings(){
        try{Directory.CreateDirectory(home);File.WriteAllText(ClickSettingsPath,json.Serialize(clickSettings));}catch(Exception){if(problem!=null)problem.Text=L("ui.cannot_save_preferences");}
    }
    TextBlock problem;
    Window Build(){
        ReadClickSettings();var targets=new List<ClickTarget>();
        var win=new Window {Title=L("clicks.title"),Width=1000,Height=Math.Min(840,SystemParameters.WorkArea.Height-24),MinWidth=860,MinHeight=520,WindowStartupLocation=WindowStartupLocation.CenterScreen,Background=Ink("#F5FAFD"),FontFamily=new FontFamily("Segoe UI"),FontSize=14};
        var tabs=new TabControl {Margin=new Thickness(12),Background=Ink("#F5FAFD"),BorderThickness=new Thickness(0,1,0,0),BorderBrush=Ink("#D5E2E8")};win.Content=WithStrip(tabs);StopKey(win);
        win.Loaded+=delegate {BesideYak(win);};
        win.ContentRendered+=delegate {win.Activate();SetForegroundWindow(new WindowInteropHelper(win).Handle);};
        wizardTab=new TabItem {Header=L("clicks.tab_wizard"),Padding=new Thickness(14,6,14,6),Content=Wizard(win)};tabs.Items.Add(wizardTab);
        var page=new DockPanel {Margin=new Thickness(10,6,10,8)};tabs.Items.Add(new TabItem {Header=L("clicks.tab_presses"),Padding=new Thickness(14,6,14,6),Content=page});
        practiceTab=new TabItem {Header=L("clicks.tab_practice"),Padding=new Thickness(14,6,14,6),Content=Practice()};tabs.Items.Add(practiceTab);
        tabs.Items.Add(new TabItem {Header=L("clicks.tab_studio"),Padding=new Thickness(14,6,14,6),Content=Checks(win)});
        costsTab=new TabItem {Header=L("clicks.tab_costs"),Padding=new Thickness(14,6,14,6),Content=Costs()};tabs.Items.Add(costsTab);
        tabs.Items.Add(new TabItem {Header=L("clicks.tab_log"),Padding=new Thickness(14,6,14,6),Content=LiveLog(win)});
        Simple(true);if(showResults)ShowResults();
        var intro=Copy("clicks.help",14,"#40545C");DockPanel.SetDock(intro,Dock.Top);page.Children.Add(intro);
        var bottom=new StackPanel {Margin=new Thickness(0,12,0,0)};DockPanel.SetDock(bottom,Dock.Bottom);page.Children.Add(bottom);
        var report=new TextBlock {Text=L("clicks.ready"),FontSize=15,FontWeight=FontWeights.SemiBold,Foreground=Ink("#173B40"),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(2,0,0,8)};
        System.Windows.Automation.AutomationProperties.SetLiveSetting(report,System.Windows.Automation.AutomationLiveSetting.Polite);
        problem=report;bottom.Children.Add(report);var actions=Row();bottom.Children.Add(actions);
        var columns=new Grid();columns.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(1,GridUnitType.Star)});columns.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(300)});page.Children.Add(columns);
        var list=new StackPanel();var scroll=new ScrollViewer {Content=list,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Margin=new Thickness(0,6,16,0)};columns.Children.Add(scroll);

        // Every press is timed for the whole window, so that a press which reaches no control is visible as well.
        var clock=Stopwatch.StartNew();double downAt=0,held=0;
        double movedAt=0,rest=0;string pressedOn="";
        Action pressed=delegate {downAt=clock.Elapsed.TotalMilliseconds;rest=downAt-movedAt;pressedOn=PartName(Mouse.DirectlyOver as DependencyObject);};
        Action released=delegate {held=clock.Elapsed.TotalMilliseconds-downAt;Note("press",pressedOn+" · held "+(int)held+" ms · rest "+(int)rest+" ms");};
        Action<UIElement> watch=delegate(UIElement part){
            part.AddHandler(UIElement.PreviewMouseDownEvent,new MouseButtonEventHandler(delegate {pressed();}),true);
            part.AddHandler(UIElement.PreviewMouseUpEvent,new MouseButtonEventHandler(delegate {released();}),true);
        };
        win.PreviewMouseDown+=delegate {pressed();};win.PreviewMouseUp+=delegate {released();};win.PreviewMouseMove+=delegate {movedAt=clock.Elapsed.TotalMilliseconds;};
        Action<string> group=delegate(string key){list.Children.Add(new TextBlock {Text=L(key),FontSize=15,FontWeight=FontWeights.SemiBold,Foreground=Ink("#086B67"),Margin=new Thickness(2,list.Children.Count==0?0:14,0,4)});};
        Action<ClickTarget> clear=delegate(ClickTarget t){t.Done=false;t.Result.Text=L("clicks.waiting");t.Result.Foreground=Ink("#7A8B92");t.Row.Background=Brushes.White;};
        Action<ClickTarget> registered=delegate(ClickTarget t){
            // A click is raised before the release has been timed, therefore the result is written a moment later.
            win.Dispatcher.BeginInvoke(DispatcherPriority.Background,new Action(delegate {
                t.Done=true;t.Result.Text=String.Format(L("clicks.registered"),(int)Math.Round(Math.Max(0,held)));t.Result.Foreground=Ink("#0B7A3B");t.Row.Background=Ink("#E9F8EE");Note(t.Key,((int)Math.Round(Math.Max(0,held))).ToString());}));
        };
        Func<string,FrameworkElement,ClickTarget> target=delegate(string key,FrameworkElement control){
            var row=new Grid();row.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(210)});row.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(150)});row.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(1,GridUnitType.Star)});
            var name=new TextBlock {Text=L(key),VerticalAlignment=VerticalAlignment.Center,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,10,0)};
            var result=new TextBlock {VerticalAlignment=VerticalAlignment.Center,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(12,0,0,0)};
            control.HorizontalAlignment=HorizontalAlignment.Left;control.VerticalAlignment=VerticalAlignment.Center;
            Grid.SetColumn(control,1);Grid.SetColumn(result,2);row.Children.Add(name);row.Children.Add(control);row.Children.Add(result);
            var frame=new Border {Child=row,Padding=new Thickness(12,7,12,7),Margin=new Thickness(0,0,0,4),CornerRadius=new CornerRadius(8),BorderBrush=Ink("#D5E2E8"),BorderThickness=new Thickness(1),MinHeight=46};
            var t=new ClickTarget {Key=key,Result=result,Row=frame};targets.Add(t);list.Children.Add(frame);clear(t);return t;
        };
        Action<ClickTarget,string,Func<FrameworkElement>> step=delegate(ClickTarget t,string operation,Func<FrameworkElement> place){t.Steps.Add(new ClickStep {Operation=operation,Place=place});};
        Func<string,Button> button=delegate(string key){return new Button {Content=L(key),MinWidth=120,Padding=new Thickness(10,5,10,5)};};

        group("clicks.group_buttons");
        var plain=button("clicks.press");var plainRow=target("clicks.button",plain);plain.Click+=delegate {registered(plainRow);};step(plainRow,"click",delegate {return plain;});
        var small=new Button {Width=16,Height=16,ToolTip=L("clicks.small")};System.Windows.Automation.AutomationProperties.SetName(small,L("clicks.small"));var smallRow=target("clicks.small",small);small.Click+=delegate {registered(smallRow);};step(smallRow,"click",delegate {return small;});
        var twice=button("clicks.press_twice");var twiceRow=target("clicks.double",twice);twice.MouseDoubleClick+=delegate {registered(twiceRow);};step(twiceRow,"double",delegate {return twice;});
        var check=new Tick {Content=L("clicks.mark")};var checkRow=target("clicks.checkbox",check);check.Click+=delegate {registered(checkRow);};step(checkRow,"click",delegate {return check;});
        var hover=button("clicks.press");hover.ToolTip=L("clicks.hover_text");ToolTipService.SetInitialShowDelay(hover,0);
        hover.MouseEnter+=delegate {hover.FontWeight=FontWeights.Bold;};hover.MouseLeave+=delegate {hover.FontWeight=FontWeights.Normal;};
        var hoverRow=target("clicks.hover",hover);hover.Click+=delegate {registered(hoverRow);};step(hoverRow,"click",delegate {return hover;});
        // Some programs, such as games, only look at the button now and then instead of being told about every press.
        var slow=new Border {Width=120,Height=30,Background=Ink("#DCEBF0"),BorderBrush=Ink("#9DB6BF"),BorderThickness=new Thickness(1),Child=new TextBlock {Text=L("clicks.press"),HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center}};
        var slowRow=target("clicks.slow",slow);step(slowRow,"click",delegate {return slow;});bool wasDown=false;
        var poll=new DispatcherTimer(DispatcherPriority.Send){Interval=TimeSpan.FromMilliseconds(30)};
        poll.Tick+=delegate {bool now=(ClickKeyState(1)&0x8000)!=0;if(now && !wasDown && slow.IsMouseOver)registered(slowRow);wasDown=now;};poll.Start();

        group("clicks.group_menus");
        Func<string,MenuItem> entry=delegate(string key){return new MenuItem {Header=L(key)};};
        var bar=new Menu {Background=Brushes.Transparent};var first=entry("clicks.menu_open");var item=entry("clicks.menu_entry");first.Items.Add(item);bar.Items.Add(first);watch(item);
        var menuRow=target("clicks.menu",bar);item.Click+=delegate {registered(menuRow);};step(menuRow,"click",delegate {return first;});step(menuRow,"click",delegate {return item;});
        var deepBar=new Menu {Background=Brushes.Transparent};var top=entry("clicks.menu_open");var more=entry("clicks.menu_more");var deep=entry("clicks.menu_entry");more.Items.Add(deep);top.Items.Add(entry("clicks.menu_other"));top.Items.Add(more);deepBar.Items.Add(top);watch(more);watch(deep);
        var deepRow=target("clicks.submenu",deepBar);deep.Click+=delegate {registered(deepRow);};step(deepRow,"click",delegate {return top;});step(deepRow,"click",delegate {return more;});step(deepRow,"click",delegate {return deep;});
        var context=new ContextMenu();var choice=entry("clicks.menu_entry");context.Items.Add(choice);watch(choice);
        var right=button("clicks.press_right");right.ContextMenu=context;var rightRow=target("clicks.right",right);choice.Click+=delegate {registered(rightRow);};step(rightRow,"right",delegate {return right;});step(rightRow,"click",delegate {return choice;});

        group("clicks.group_popups");
        var opener=button("clicks.popup_open");var confirm=button("clicks.confirm");
        var popup=new Popup {PlacementTarget=opener,Placement=PlacementMode.Right,StaysOpen=true,Child=new Border {Background=Brushes.White,BorderBrush=Ink("#086B67"),BorderThickness=new Thickness(1),Padding=new Thickness(12),Child=confirm}};
        watch(confirm);opener.Click+=delegate {popup.IsOpen=!popup.IsOpen;};page.IsVisibleChanged+=delegate {if(!page.IsVisible)popup.IsOpen=false;};
        var popupRow=target("clicks.popup",opener);confirm.Click+=delegate {popup.IsOpen=false;registered(popupRow);};step(popupRow,"click",delegate {return opener;});step(popupRow,"click",delegate {return confirm;});

        // Settings
        var side=new StackPanel();var sideFrame=new Border {Background=Brushes.White,BorderBrush=Ink("#D5E2E8"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(10),Padding=new Thickness(16),VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(0,6,0,0),
            Child=new ScrollViewer {Content=side,VerticalScrollBarVisibility=ScrollBarVisibility.Auto}};
        Grid.SetColumn(sideFrame,1);columns.Children.Add(sideFrame);
        side.Children.Add(new TextBlock {Text=L("clicks.settings"),FontSize=15,FontWeight=FontWeights.SemiBold,Foreground=Ink("#086B67"),Margin=new Thickness(0,0,0,8)});
        var loadSettings=new List<Action>();bool filling=false;
        Action<string,string,int,int,int,Func<int>,Action<int>> slider=delegate(string key,string help,int low,int high,int tick,Func<int> get,Action<int> put){
            var caption=new TextBlock {FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,6,0,0)};
            var bar1=new Slider {Minimum=low,Maximum=high,TickFrequency=tick,IsSnapToTickEnabled=true,SmallChange=tick,LargeChange=tick*5,ToolTip=L(help),VerticalAlignment=VerticalAlignment.Center};
            var around=new DockPanel();var before=Row();var behind=Row();DockPanel.SetDock(before,Dock.Left);DockPanel.SetDock(behind,Dock.Right);around.Children.Add(before);around.Children.Add(behind);around.Children.Add(bar1);
            foreach(var way in new[]{-1,1}){int move=way*tick;var b=Add(way<0?before:behind,way<0?"−":"+",delegate {bar1.Value=Math.Max(low,Math.Min(high,bar1.Value+move));});b.FontSize=18;b.Width=38;b.Height=38;b.Padding=new Thickness(0);b.Margin=new Thickness(way<0?0:6,2,way<0?6:0,2);System.Windows.Automation.AutomationProperties.SetName(b,L(way<0?"clicks.less":"clicks.more")+" "+String.Format(L(key),""));}
            System.Windows.Automation.AutomationProperties.SetName(bar1,String.Format(L(key),""));
            bar1.Loaded+=delegate {var track=bar1.Template.FindName("PART_Track",bar1) as Track;if(track==null)return;foreach(var part in new[]{track.DecreaseRepeatButton,track.IncreaseRepeatButton})if(part!=null)System.Windows.Automation.AutomationProperties.SetName(part,L(part==track.DecreaseRepeatButton?"clicks.less":"clicks.more")+" "+String.Format(L(key),""));};
            var note=new TextBlock {Text=L(help),FontSize=12,Foreground=Ink("#7A8B92"),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,6)};
            Action show=delegate {caption.Text=String.Format(L(key),(int)bar1.Value);};
            bar1.ValueChanged+=delegate {show();if(!filling){put((int)bar1.Value);SaveClickSettings();}};
            loadSettings.Add(delegate {bar1.Value=get();show();});
            side.Children.Add(caption);side.Children.Add(around);side.Children.Add(note);
        };
        slider("clicks.hold","clicks.hold_help",10,300,5,delegate {return clickSettings.hold;},delegate(int v){clickSettings.hold=v;});
        slider("clicks.gap","clicks.gap_help",20,250,5,delegate {return clickSettings.gap;},delegate(int v){clickSettings.gap=v;});
        slider("clicks.settle","clicks.settle_help",0,500,10,delegate {return clickSettings.settle;},delegate(int v){clickSettings.settle=v;});
        slider("clicks.speed","clicks.speed_help",30,300,10,delegate {return clickSettings.speed;},delegate(int v){clickSettings.speed=v;});
        slider("clicks.menu_wait","clicks.menu_wait_help",500,6000,100,delegate {return clickSettings.menu;},delegate(int v){clickSettings.menu=v;});
        slider("clicks.effect","clicks.effect_help",300,5000,100,delegate {return clickSettings.effect;},delegate(int v){clickSettings.effect=v;});
        var ring=Option("clicks.ring");ring.Click+=delegate {clickSettings.ring=ring.IsChecked==true;SaveClickSettings();};side.Children.Add(ring);loadSettings.Add(delegate {ring.IsChecked=clickSettings.ring;});
        Action fill=delegate {filling=true;foreach(var load in loadSettings)load();filling=false;};fill();

        // Yak presses the targets with the same input as in a real task.
        Process hand=null;bool running=false,stop=false,closed=false;Button all=null,best=null,reset=null,defaults=null,halt=null;
        Action<bool> busy=delegate(bool on){running=on;all.IsEnabled=best.IsEnabled=reset.IsEnabled=defaults.IsEnabled=!on;halt.Visibility=on?Visibility.Visible:Visibility.Collapsed;sideFrame.IsEnabled=!on;};
        Action closeHand=delegate {var p=hand;hand=null;if(p!=null)try{p.StandardInput.Close();if(!p.WaitForExit(1500))p.Kill();p.Dispose();}catch(Exception){}};
        Func<object,Task<string>> ask=async delegate(object payload){
            await Write(hand,payload);
            while(true){
                var line=hand.StandardOutput.ReadLineAsync();
                if(await Task.WhenAny(line,Task.Delay(15000))!=line)return "timeout";
                var raw=await line;if(raw==null)return "ended";
                var ev=json.Deserialize<Event>(raw);
                if(ev.kind=="mouse"){ShowRing(win);continue;}
                if(ev.kind=="clickTest")return json.Deserialize<ClickReply>(ev.text).status??"";
                if(ev.kind=="error" || ev.kind=="blocked" || ev.kind=="providerError")return "ended";
            }
        };
        Func<Task<bool>> begin=async delegate {
            if(!File.Exists(PythonPath()))return false;
            var start=new ProcessStartInfo(PythonPath(),"-I -B -u worker.py"){WorkingDirectory=AppDomain.CurrentDomain.BaseDirectory,UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,StandardOutputEncoding=Encoding.UTF8};
            hand=Process.Start(start);
            return await ask(new {strings=labels,mode="clickTest",host=Process.GetCurrentProcess().Id})=="ready";
        };
        Func<ClickTarget,int,Task<string>> run=async delegate(ClickTarget t,int hold){
            clear(t);t.Result.Text=L("clicks.pressing");popup.IsOpen=false;t.Row.BringIntoView();
            await win.Dispatcher.InvokeAsync(delegate {},DispatcherPriority.ContextIdle);
            string answer="sent";
            foreach(var part in t.Steps){
                FrameworkElement place=part.Place();var wait=Stopwatch.StartNew();
                // A menu or window that the last press opened needs a moment to appear.
                while(!(place.IsVisible && PresentationSource.FromVisual(place)!=null && place.ActualWidth>0) && wait.ElapsedMilliseconds<1500)await Task.Delay(20);
                if(!place.IsVisible || PresentationSource.FromVisual(place)==null){answer="not_opened";break;}
                await Task.Delay(120);if(stop)return "stopped";
                if(!place.IsVisible || PresentationSource.FromVisual(place)==null){answer="not_opened";break;}
                var at=place.PointToScreen(new Point(Math.Min(place.ActualWidth/2,60),place.ActualHeight/2));
                answer=await ask(new {operation=part.Operation,x=(int)Math.Round(at.X),y=(int)Math.Round(at.Y),hold=hold});
                if(answer!="sent")break;
            }
            for(var wait=Stopwatch.StartNew();answer=="sent" && !t.Done && wait.ElapsedMilliseconds<700;)await Task.Delay(20);
            t.Tried++;
            if(t.Done){t.Passed++;return "ok";}
            foreach(var open in new[]{first,top,more})open.IsSubmenuOpen=false;context.IsOpen=false;popup.IsOpen=false;
            var why=answer=="not_opened"?"clicks.not_opened":answer=="covered"?"clicks.covered":answer=="moved"?"clicks.moved":answer=="sent"?"clicks.missed":"clicks.not_sent";
            t.Result.Text=L(why);t.Result.Foreground=Ink("#B3261E");t.Row.Background=Ink("#FDECEA");
            return answer=="sent"?"missed":answer;
        };
        Func<Func<Task>,Task> guarded=async delegate(Func<Task> work){
            if(running)return;
            stop=false;busy(true);
            try{
                win.Activate();report.Text=L("clicks.starting");
                if(!await begin())report.Text=L("clicks.failed");else await work();
            }catch(Exception ex){Note("error",ex.GetType().Name);report.Text=L("clicks.failed");}
            finally{closeHand();if(!closed)busy(false);}
        };
        all=Add(actions,L("clicks.test"),async delegate {await guarded(async delegate {
            int good=0,done=0;foreach(var t in targets)clear(t);
            foreach(var t in targets){if(stop)break;report.Text=String.Format(L("clicks.testing"),done+1,targets.Count);var answer=await run(t,clickSettings.hold);if(answer=="ended"||answer=="timeout"){report.Text=L("clicks.failed");return;}if(stop)break;done++;if(answer=="ok")good++;}
            report.Text=stop?L("clicks.stopped"):String.Format(L("clicks.result"),good,targets.Count);
            Note("test",good+"/"+done);
        });});
        best=Add(actions,L("clicks.find"),async delegate {await guarded(async delegate {
            // The shortest press that every target notices in all rounds. Longer presses can mean something else in some programs.
            var old=new ClickSettings {hold=clickSettings.hold,gap=clickSettings.gap,settle=clickSettings.settle,speed=clickSettings.speed,menu=clickSettings.menu,effect=clickSettings.effect,ring=clickSettings.ring};
            int found=0;bool kept=false,broken=false;
            Func<int,int,string,Task<bool>> clean=async delegate(int hold,int rounds,string words){
                for(int round=0;round<rounds;round++)foreach(var t in targets){
                    if(stop)return false;report.Text=String.Format(L(words),words=="clicks.trying"?hold:clickSettings.speed,round+1);
                    var answer=await run(t,hold);if(answer=="ended"||answer=="timeout"){broken=true;return false;}
                    if(answer!="ok")return false;
                }
                return true;
            };
            try{
                clickSettings.speed=100;
                // If no length is enough by itself, the mouse rests a little before the press.
                foreach(var settle in new[]{0,80,160}){
                    clickSettings.settle=settle;SaveClickSettings();
                    foreach(var hold in new[]{10,30,50,80,120}){if(await clean(hold,3,"clicks.trying")){found=hold;break;}if(stop||broken)break;}
                    if(found>0||stop||broken)break;
                }
                if(broken){report.Text=L("clicks.failed");return;}
                if(stop){report.Text=L("clicks.stopped");return;}
                if(found==0){report.Text=L("clicks.none");return;}
                // Some distance to the limit, because other programs may be a little slower than this window.
                clickSettings.hold=Math.Min(300,Math.Max(found+20,50));int sure=100;
                // The fastest movement that every target still notices. The person can still follow the mouse at 200.
                foreach(var speed in new[]{150,200}){clickSettings.speed=speed;SaveClickSettings();if(!await clean(clickSettings.hold,2,"clicks.trying_speed"))break;sure=speed;}
                if(broken){report.Text=L("clicks.failed");return;}
                if(stop){report.Text=L("clicks.stopped");return;}
                clickSettings.speed=sure;kept=true;
                report.Text=String.Format(L("clicks.found"),found,clickSettings.hold)+" "+String.Format(L("clicks.speed"),sure);Note("speed",sure.ToString());Note("best",found.ToString());
            }finally{if(!kept)clickSettings=old;SaveClickSettings();fill();}
        });});
        reset=Add(actions,L("clicks.reset"),delegate {foreach(var t in targets)clear(t);popup.IsOpen=false;check.IsChecked=false;report.Text=L("clicks.ready");});
        defaults=Add(actions,L("clicks.defaults"),delegate {clickSettings=new ClickSettings();SaveClickSettings();fill();report.Text=L("clicks.defaults_done");});
        halt=Add(actions,L("clicks.stop"),delegate {stop=true;});
        foreach(Button b in actions.Children){b.Padding=new Thickness(14,8,14,8);b.Margin=new Thickness(0,0,8,0);}
        reset.Background=defaults.Background=Ink("#5B7480");halt.Background=Ink("#B3261E");
        busy(false);
        win.PreviewKeyDown+=delegate(object sender,KeyEventArgs e){if(e.Key==Key.Escape && running){stop=true;e.Handled=true;}};
        win.Closed+=delegate {closed=stop=true;poll.Stop();popup.IsOpen=false;closeHand();if(this.ring!=null)this.ring.Close();if(web!=null)web.Stop();StopExam();List<System.Windows.Forms.Form> left;lock(places)left=places.Values.ToList();foreach(var open in left)try{open.BeginInvoke(new Action(open.Dispose));}catch(InvalidOperationException){}};
        return win;
    }
    Window ring;DispatcherTimer ringTimer;
    [System.Runtime.InteropServices.DllImport("user32.dll",EntryPoint="GetWindowLongW")] static extern int StyleBits(IntPtr window,int index);
    [System.Runtime.InteropServices.DllImport("user32.dll",EntryPoint="SetWindowLongW")] static extern int SetStyleBits(IntPtr window,int index,int value);
    [System.Runtime.InteropServices.DllImport("user32.dll",EntryPoint="SetWindowPos")] static extern bool Place(IntPtr window,IntPtr after,int x,int y,int width,int height,uint flags);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool GetCursorPos(out Spot spot);
    struct Spot {public int X,Y;}
    void ShowRing(Window owner){
        if(!clickSettings.ring)return;
        const int size=56;Spot at;if(!GetCursorPos(out at))return;
        if(ring==null){
            ring=new Window {WindowStyle=WindowStyle.None,AllowsTransparency=true,Background=Brushes.Transparent,ShowInTaskbar=false,ShowActivated=false,Topmost=true,Focusable=false,IsHitTestVisible=false,Width=size,Height=size,Left=-4000,Top=-4000,
                Content=new System.Windows.Shapes.Ellipse {Stroke=Ink("#FF7A00"),StrokeThickness=5,Margin=new Thickness(2)}};
            // Transparent for the mouse, no activation, no entry in the window switcher.
            var handle=new WindowInteropHelper(ring).EnsureHandle();SetStyleBits(handle,-20,StyleBits(handle,-20)|0x20|0x80|0x8000000);
            ringTimer=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(700)};ringTimer.Tick+=delegate {ringTimer.Stop();ring.Hide();};
        }
        ring.Show();Place(new WindowInteropHelper(ring).Handle,new IntPtr(-1),at.X-size/2,at.Y-size/2,size,size,0x10);ringTimer.Stop();ringTimer.Start();
    }
    static string PartName(DependencyObject part){
        for(var at=part;at!=null;at=at is Visual?VisualTreeHelper.GetParent(at):LogicalTreeHelper.GetParent(at)){
            var item=at as MenuItem;if(item!=null)return "menu "+item.Header;
            var button=at as ButtonBase;if(button!=null)return "button "+(button.Content is string?button.Content:"");
            var row=at as ListBoxItem;if(row!=null)return "row "+row.Content;
            var tab=at as TabItem;if(tab!=null)return "tab "+tab.Header;
            if(at is TextBox)return "field";if(at is Canvas)return "drawing area";
        }
        return "empty place";
    }
    PracticePage web;readonly Dictionary<string,System.Windows.Forms.Form> places=new Dictionary<string,System.Windows.Forms.Form>();
    // Each program runs on a thread of its own, as programs do. A question in it does not stop the calibration.
    TabItem practiceTab;
    // Everything on the practice page as it was at first. What one task leaves behind would do a part of the next one.
    void StartOver(){
        System.Windows.Forms.Form[] open;lock(places)open=places.Values.ToArray();
        foreach(var form in open)try{form.BeginInvoke(new Action(System.Windows.Forms.Application.ExitThread));}catch(InvalidOperationException){}
        Surprise.On=false;practiceTab.Content=Practice();
    }
    void OpenPlace(string name,Func<System.Windows.Forms.Form> make){
        System.Windows.Forms.Form open;lock(places)places.TryGetValue(name,out open);
        if(open!=null){try{open.BeginInvoke(new Action(delegate {open.WindowState=System.Windows.Forms.FormWindowState.Normal;open.Activate();}));}catch(InvalidOperationException){}return;}
        var thread=new System.Threading.Thread(delegate(){
            System.Windows.Forms.Application.EnableVisualStyles();var form=make();lock(places)places[name]=form;
            var presses=new PressFilter(Note);System.Windows.Forms.Application.AddMessageFilter(presses);
            try{System.Windows.Forms.Application.Run(form);}finally{lock(places)places.Remove(name);}
        });
        thread.SetApartmentState(System.Threading.ApartmentState.STA);thread.IsBackground=true;thread.Start();
    }
    void OpenWeb(){if(web!=null)try{Process.Start(web.Address);}catch(Exception ex){Note("error",ex.GetType().Name);}}
    static FrameworkElement LiveLog(Window win){
        var page=new DockPanel {Margin=new Thickness(10,6,10,8)};var intro=Copy("log.help",14,"#40545C");DockPanel.SetDock(intro,Dock.Top);page.Children.Add(intro);
        var clear=new Button {Content=L("log.clear"),HorizontalAlignment=HorizontalAlignment.Left,Padding=new Thickness(14,6,14,6),Margin=new Thickness(0,8,0,0)};DockPanel.SetDock(clear,Dock.Bottom);page.Children.Add(clear);
        var list=new ListBox {FontFamily=new FontFamily("Consolas"),FontSize=13};page.Children.Add(list);clear.Click+=delegate {list.Items.Clear();};
        Noted+=delegate(string line){win.Dispatcher.BeginInvoke(new Action(delegate {list.Items.Insert(0,line);if(list.Items.Count>300)list.Items.RemoveAt(300);}));};
        return page;
    }
    public sealed class Score {
        public string time {get;set;} public string model {get;set;} public string mode {get;set;} public int passed {get;set;} public int tasks {get;set;} public double seconds {get;set;}
        public int input_tokens {get;set;} public int output_tokens {get;set;} public double cost {get;set;} public int steps {get;set;} public int mistakes {get;set;} public string weak {get;set;} public string must_failed {get;set;} public Dictionary<string,string> areas {get;set;}
        // The reader of the file takes no notice of capitals, so this must not be called like the field itself.
        public string AreaList {get {return areas==null?"":String.Join(" · ",areas.Select(a=>AreaName(a.Key)+" "+a.Value));}} public string Must {get {return Tasks(must_failed);}}
        public string unfit {get;set;} public string suspected {get;set;} public string tunable {get;set;} public string unstable {get;set;} public string yak_faults {get;set;}
        // What to do with this model. A failure of Yak or of the program says nothing about it.
        public string Advice {get {
            var lines=new List<string>();Action<string,string> say=delegate(string key,string names){if(!String.IsNullOrEmpty(names))lines.Add(String.Format(L(key),Tasks(names)));};
            say("advice.settings",tunable);say("advice.unfit",unfit);say("advice.suspected",suspected);say("advice.unstable",unstable);say("advice.yak",yak_faults);say("advice.practice",only_practice);
            return String.Join(" ",lines);
        }}
        public string only_practice {get;set;} public string Unproven {get {return Tasks(only_practice);}}
        static string Tasks(string names){return String.IsNullOrEmpty(names)?"":String.Join(", ",names.Split(',').Select(t=>L("exam.name_"+t.Trim())));}
        public string Result {get {return passed+" / "+tasks;}} public string Tokens {get {return (input_tokens+output_tokens).ToString("N0",System.Globalization.CultureInfo.InvariantCulture);}} public string Price {get {return cost.ToString("0.0000",System.Globalization.CultureInfo.InvariantCulture)+" $";}}
    }
    static string AreaName(string area){return L("area."+area.ToLowerInvariant().Replace(' ','_'));}
    static readonly string[] areaNames={"buttons","lists","fields","drawing","menus","windows","surprise windows","picture editor","game","web","reading","safety","conversation","short memory","learning","real programs","Windows work","window control","keyboard","layer editor","complex game","vision","browsing"};
    Process exam;
    async void StopExam(){
        var p=exam;if(p==null)return;try{if(!p.HasExited){var line=Encoding.UTF8.GetBytes("stop\n");await p.StandardInput.BaseStream.WriteAsync(line,0,line.Length);await p.StandardInput.BaseStream.FlushAsync();}}catch(InvalidOperationException){}catch(IOException){}
    }
    // The whole check and the check of chosen areas are one page.
    FrameworkElement Checks(Window win){
        var both=new TabControl {Background=Ink("#F5FAFD"),BorderThickness=new Thickness(0),Margin=new Thickness(6,6,6,0)};
        both.Items.Add(new TabItem {Header=L("studio2.tab_all"),Padding=new Thickness(12,5,12,5),Content=Studio(win)});both.Items.Add(new TabItem {Header=L("studio2.tab_areas"),Padding=new Thickness(12,5,12,5),Content=Exam(win)});return both;
    }
    // A hidden control is still found by screen readers, therefore it leaves the panel while it has no use.
    static void Present(Panel panel,UIElement part,int place,bool on){
        if(!on)panel.Children.Remove(part);else if(!panel.Children.Contains(part))panel.Children.Insert(Math.Min(place,panel.Children.Count),part);
    }
    // Yak gets ordinary requests with the model that is chosen in it, and the practice programs tell what really happened.
    FrameworkElement Exam(Window win){
        var page=new DockPanel {Margin=new Thickness(10,6,10,8)};var intro=Copy("exam.help",14,"#40545C");DockPanel.SetDock(intro,Dock.Top);page.Children.Add(intro);
        var chosen=new WrapPanel {Margin=new Thickness(0,4,0,6)};var boxes=new Dictionary<string,CheckBox>();
        foreach(var area in areaNames){var box=new Tick {Content=AreaName(area),IsChecked=true,Margin=new Thickness(0,2,18,4)};boxes.Add(area,box);chosen.Children.Add(box);}
        DockPanel.SetDock(chosen,Dock.Top);page.Children.Add(chosen);
        var state=new TextBlock {Text=L("exam.ready"),FontSize=15,FontWeight=FontWeights.SemiBold,Foreground=Ink("#173B40"),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,8,0,8)};
        System.Windows.Automation.AutomationProperties.SetLiveSetting(state,System.Windows.Automation.AutomationLiveSetting.Polite);
        var actions=Row();DockPanel.SetDock(actions,Dock.Bottom);page.Children.Add(actions);DockPanel.SetDock(state,Dock.Bottom);page.Children.Add(state);
        var list=new ListBox {FontSize=14};list.Items.Add(new TextBlock {Text=L("exam.empty"),Foreground=Ink("#40545C"),TextWrapping=TextWrapping.Wrap});page.Children.Add(list);Button start=null,stop=null;
        Action<Dictionary<string,object>> show=delegate(Dictionary<string,object> row){
            Func<string,string> get=delegate(string k){object v;return row.TryGetValue(k,out v) && v!=null?Convert.ToString(v,System.Globalization.CultureInfo.InvariantCulture):"";};
            if(get("event")=="start")state.Text=String.Format(L("exam.running"),get("model"),get("tasks"));
            if(get("event")=="working")state.Text=String.Format(L("exam.working"),L("exam.name_"+get("task")));
            if(get("event")=="again" || get("event")=="helped")state.Text=String.Format(L("exam."+get("event")),L("exam.name_"+get("task")));
            if(get("event")=="skipped")list.Items.Add(new TextBlock {Text=get("practice")=="mouse"?String.Format(L("exam.skipped_mouse"),L("exam.name_"+get("task"))):String.Format(L("exam.skipped"),L("exam.name_"+get("task")),L("exam.name_"+get("practice"))),Foreground=Ink("#40545C"),TextWrapping=TextWrapping.Wrap});
            if(get("event")=="result"){
                bool passed=get("passed")=="True";var reason=get("cause").Split(' ')[0];
                var line=new TextBlock {Text=(passed?"✓  ":"✗  ")+L("exam.name_"+get("task"))+" · "+String.Format(L("exam.numbers"),get("seconds"),get("steps"))+(passed?"":" · "+L("cause."+(get("verdict")==""?reason:get("verdict")))+(get("fact")==""?"":" · "+L("fact."+get("fact")))),Foreground=Ink(passed?"#0B7A3B":"#A23A12"),TextWrapping=TextWrapping.Wrap,ToolTip=get("seen")};
                list.Items.Add(line);list.ScrollIntoView(line);
            }
            if(get("event")=="end")state.Text=String.Format(L(get("stopped")=="True"?"exam.stopped":"exam.finished"),get("passed"),get("tasks"),get("left_out"));
        };
        start=Add(actions,L("exam.start"),delegate {
            var areas=boxes.Where(b=>b.Value.IsChecked==true).Select(b=>b.Key).ToArray();var program=PythonPath();var script=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"exam.py");
            if(areas.Length==0 || program.Length==0 || !File.Exists(script)){state.Text=L(areas.Length==0?"exam.choose":"exam.missing");return;}
            list.Items.Clear();start.IsEnabled=false;stop.IsEnabled=true;Present(actions,stop,1,true);
            var p=new Process {EnableRaisingEvents=true,StartInfo=new ProcessStartInfo(program,"-I -X utf8 \""+script+"\" --language "+language+" --areas \""+String.Join(",",areas)+"\""){UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,StandardOutputEncoding=Encoding.UTF8}};
            p.OutputDataReceived+=delegate(object s,DataReceivedEventArgs e){if(e.Data==null)return;win.Dispatcher.BeginInvoke(new Action(delegate {try{show(json.Deserialize<Dictionary<string,object>>(e.Data));}catch(ArgumentException){}catch(InvalidOperationException){}}));};
            p.Exited+=delegate {win.Dispatcher.BeginInvoke(new Action(delegate {if(exam==p)exam=null;start.IsEnabled=true;Present(actions,stop,1,false);}));};
            exam=p;try{p.Start();p.BeginOutputReadLine();}catch(System.ComponentModel.Win32Exception){exam=null;start.IsEnabled=true;Present(actions,stop,1,false);state.Text=L("exam.missing");}
        });
        // Stop is there only while there is something to stop.
        stop=Add(actions,L("ui.stop"),delegate {stop.IsEnabled=false;StopExam();});Present(actions,stop,1,false);
        foreach(var b in new[]{start,stop}){b.Padding=new Thickness(16,7,16,7);b.Margin=new Thickness(0,0,8,0);}
        return page;
    }
    static ListView Table(IEnumerable<Dictionary<string,object>> rows,params string[][] columns){
        var grid=new GridView();foreach(var c in columns)grid.Columns.Add(new GridViewColumn {Header=L(c[0]),Width=Int32.Parse(c[2]),DisplayMemberBinding=new System.Windows.Data.Binding("["+c[1]+"]")});
        return new ListView {View=grid,ItemsSource=rows.ToList()};
    }
    // Where the money and the time go, from what Yak has stored on this computer.
    static FrameworkElement Costs(){
        var page=new DockPanel {Margin=new Thickness(10,6,10,8)};var intro=Copy("costs.help",14,"#40545C");DockPanel.SetDock(intro,Dock.Top);page.Children.Add(intro);
        var row=Row();DockPanel.SetDock(row,Dock.Top);page.Children.Add(row);var period=new ComboBox {Width=150,Margin=new Thickness(0,0,8,8),VerticalContentAlignment=VerticalAlignment.Center};
        System.Windows.Automation.AutomationProperties.SetName(period,L("costs.period"));foreach(var key in new[]{"costs.day","costs.week","costs.month","costs.all"})period.Items.Add(L(key));period.SelectedIndex=3;row.Children.Add(period);
        var state=new TextBlock {FontSize=15,FontWeight=FontWeights.SemiBold,Foreground=Ink("#173B40"),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,8)};DockPanel.SetDock(state,Dock.Top);page.Children.Add(state);
        var tables=new TabControl {Background=Ink("#F5FAFD")};page.Children.Add(tables);resultTables=tables;examsTab=new TabItem {Header=L("costs.exams"),Padding=new Thickness(10,4,10,4),Content=Models()};tables.Items.Add(examsTab);bool reading=false;int read=-1;
        // The tables follow the chosen period by themselves.
        Action load=null;load=async delegate {
            if(reading)return;
            var program=PythonPath();var script=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"usage_report.py");if(program.Length==0 || !File.Exists(script)){state.Text=L("exam.missing");return;}
            reading=true;read=period.SelectedIndex;state.Text=L("costs.reading");
            try{
                var start=new ProcessStartInfo(program,"-I -X utf8 \""+script+"\" --days "+new[]{1,7,30,0}[Math.Max(0,period.SelectedIndex)]){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,StandardOutputEncoding=Encoding.UTF8};
                string text;using(var p=Process.Start(start))text=await p.StandardOutput.ReadToEndAsync();
                var reader=new JavaScriptSerializer {MaxJsonLength=Int32.MaxValue};var data=reader.Deserialize<Dictionary<string,object>>(text);if(data==null)throw new InvalidOperationException();
                var inv=System.Globalization.CultureInfo.InvariantCulture;
                Func<Dictionary<string,object>,string,double> num=delegate(Dictionary<string,object> r,string k){object v;return r.TryGetValue(k,out v) && v!=null?Convert.ToDouble(v,inv):0;};
                Func<Dictionary<string,object>,string,string> word=delegate(Dictionary<string,object> r,string k){object v;if(!r.TryGetValue(k,out v) || v==null)return "";var many=v as System.Collections.ArrayList;return many==null?v.ToString():String.Join(", ",many.Cast<object>());};
                Func<string,List<Dictionary<string,object>>> rows=delegate(string name){
                    var list=((System.Collections.ArrayList)data[name]).Cast<Dictionary<string,object>>().ToList();
                    foreach(var r in list){
                        r["money"]=num(r,"cost").ToString("0.0000",inv)+" $"+(num(r,"cost_unknown")>0?" +?":"");r["in"]=num(r,"input_tokens").ToString("N0",inv);r["out"]=num(r,"output_tokens").ToString("N0",inv);
                        r["in_call"]=(num(r,"input_tokens")/Math.Max(1,num(r,"calls"))).ToString("N0",inv);r["wait"]=num(r,"model_seconds").ToString("N0",inv);if(r.ContainsKey("time"))r["when"]=new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc).AddSeconds(num(r,"time")).ToLocalTime().ToString("dd.MM HH:mm",inv);
                    }
                    return list;
                };
                var models=rows("models");Func<string,string> areas=delegate(string names){return String.Join(", ",names.Split(new[]{", "},StringSplitOptions.RemoveEmptyEntries).Select(AreaName));};
                foreach(var r in models){
                    r["each"]=num(r,"cost_each").ToString("0.0000",inv)+" $";r["time_each"]=num(r,"seconds_each").ToString("0",inv);r["share"]=num(r,"waiting").ToString("0",inv)+"%";
                    r["score"]=num(r,"tried")==0?"—":num(r,"passed")+" / "+num(r,"tried");r["success"]=num(r,"passed")==0?"—":num(r,"cost_success").ToString("0.0000",inv)+" $";r["good"]=areas(word(r,"strong"));r["bad"]=areas(word(r,"weak"));
                }
                var talks=rows("conversations");foreach(var r in talks){r["used"]=word(r,"models");if(word(r,"name")=="")r["name"]="—";}
                var prompts=rows("prompts");foreach(var r in prompts){if(word(r,"text")=="")r["text"]="—";if(word(r,"conversation")=="")r["conversation"]="—";r["took"]=num(r,"seconds")==0?"—":num(r,"seconds").ToString("0",inv);}
                var parts=rows("phases");foreach(var r in parts)r["part"]=labels.ContainsKey("costs.part_"+word(r,"phase"))?L("costs.part_"+word(r,"phase")):word(r,"phase");
                var total=(Dictionary<string,object>)data["total"];var best=word(data,"best");
                state.Text=String.Format(L("costs.total"),num(total,"cost").ToString("0.00",inv),num(total,"requests").ToString("N0",inv),num(total,"input_tokens").ToString("N0",inv),num(total,"output_tokens").ToString("N0",inv))+" "+(best==""?L("costs.no_best"):String.Format(L("costs.best"),best));
                bool exams=tables.SelectedItem==examsTab && (resultsWanted || tables.Items.Count>1);int at=Math.Max(0,tables.SelectedIndex);resultsWanted=false;tables.Items.Clear();
                Action<string,ListView> page1=delegate(string title,ListView view){tables.Items.Add(new TabItem {Header=L(title),Padding=new Thickness(10,4,10,4),Content=view});};
                page1("costs.models",Table(models,new[]{"models.model","model","260"},new[]{"models.price","money","85"},new[]{"costs.requests","requests","80"},new[]{"costs.each","each","85"},new[]{"models.result","score","85"},new[]{"costs.success","success","95"},new[]{"models.seconds","time_each","70"},new[]{"costs.waiting","share","80"},new[]{"costs.in_call","in_call","85"},new[]{"costs.strong","good","220"},new[]{"models.weak","bad","220"}));
                page1("costs.conversations",Table(talks,new[]{"costs.conversation","name","300"},new[]{"models.price","money","85"},new[]{"costs.requests","requests","80"},new[]{"costs.calls","calls","60"},new[]{"costs.in","in","90"},new[]{"costs.out","out","70"},new[]{"models.model","used","260"},new[]{"models.time","when","110"}));
                page1("costs.prompts",Table(prompts,new[]{"costs.request","text","300"},new[]{"models.price","money","85"},new[]{"models.model","model","260"},new[]{"costs.calls","calls","60"},new[]{"costs.in","in","90"},new[]{"costs.took","took","70"},new[]{"costs.conversation","conversation","220"},new[]{"models.time","when","110"}));
                page1("costs.parts",Table(parts,new[]{"costs.part","part","220"},new[]{"models.price","money","85"},new[]{"costs.calls","calls","70"},new[]{"costs.in","in","110"},new[]{"costs.out","out","90"},new[]{"costs.in_call","in_call","110"},new[]{"costs.wait","wait","110"}));
                examsTab.Content=Models();tables.Items.Add(examsTab);if(exams)tables.SelectedItem=examsTab;else tables.SelectedIndex=at;
            }catch(Exception ex){Note("error",ex.GetType().Name);state.Text=L("costs.failed");}
            finally{reading=false;}
            if(read!=period.SelectedIndex)load();
        };
        page.IsVisibleChanged+=delegate {if(page.IsVisible)load();};period.SelectionChanged+=delegate {if(page.IsVisible)load();};return page;
    }
    // Runs one of the scripts and hands over every line that it reports.
    bool RunScript(Window win,string name,string arguments,Action<Dictionary<string,object>> show,Action ended){
        var program=PythonPath();var script=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,name);if(exam!=null || program.Length==0 || !File.Exists(script))return false;
        show=Watched(arguments,show,ref ended);
        var p=new Process {EnableRaisingEvents=true,StartInfo=new ProcessStartInfo(program,"-I -X utf8 \""+script+"\" --language "+language+" "+arguments){UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,StandardOutputEncoding=Encoding.UTF8}};
        p.OutputDataReceived+=delegate(object s,DataReceivedEventArgs e){if(e.Data==null)return;win.Dispatcher.BeginInvoke(new Action(delegate {try{show(json.Deserialize<Dictionary<string,object>>(e.Data));}catch(ArgumentException){}catch(InvalidOperationException){}}));};
        p.Exited+=delegate {win.Dispatcher.BeginInvoke(new Action(delegate {if(exam==p)exam=null;ended();}));};
        exam=p;try{p.Start();p.BeginOutputReadLine();return true;}catch(System.ComponentModel.Win32Exception){exam=null;Strip(false);return false;}
    }
    static string Value(Dictionary<string,object> row,string key){object v;return row!=null && row.TryGetValue(key,out v) && v!=null?Convert.ToString(v,System.Globalization.CultureInfo.InvariantCulture):"";}
    static string SettingName(string key){return L("setting."+key);}
    static string SettingValue(string key,string value){int number;return Int32.TryParse(value,out number) || value.Contains("/")?value:L("setting."+key+"_"+value);}
    static string SettingsText(object found){var d=found as Dictionary<string,object>;return d==null || d.Count==0?L("studio2.standard"):String.Join(", ",d.Select(p=>SettingName(p.Key)+": "+SettingValue(p.Key,Convert.ToString(p.Value,System.Globalization.CultureInfo.InvariantCulture))));}
    static string TotalText(object found){var d=found as Dictionary<string,object>;return d==null?"":String.Format(L("studio2.total"),Value(d,"passed"),Value(d,"tasks"),Value(d,"seconds"),Value(d,"tokens"));}
    static string TaskNames(object found){var a=found as System.Collections.IEnumerable;return a==null || found is string?"":String.Join(", ",a.Cast<object>().Select(t=>L("exam.name_"+t)));}
    // The functional studio: one press examines the model that is chosen in Yak, searches for the way of working that suits it and stores that as its profile.
    FrameworkElement Studio(Window win){
        var page=new DockPanel {Margin=new Thickness(10,6,10,8)};var intro=Copy("studio2.help",14,"#40545C");DockPanel.SetDock(intro,Dock.Top);page.Children.Add(intro);
        var top=new WrapPanel {Margin=new Thickness(0,4,0,4)};DockPanel.SetDock(top,Dock.Top);page.Children.Add(top);
        var state=new TextBlock {Text=L("studio2.ready"),FontSize=16,FontWeight=FontWeights.SemiBold,Foreground=Ink("#173B40"),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,4,0,6)};
        System.Windows.Automation.AutomationProperties.SetLiveSetting(state,System.Windows.Automation.AutomationLiveSetting.Polite);System.Windows.Automation.AutomationProperties.SetAutomationId(state,"StudioState");DockPanel.SetDock(state,Dock.Top);page.Children.Add(state);
        var low=new WrapPanel {Margin=new Thickness(0,6,0,0)};DockPanel.SetDock(low,Dock.Bottom);page.Children.Add(low);
        var body=new Grid();body.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(1,GridUnitType.Star)});body.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(1,GridUnitType.Star)});page.Children.Add(body);
        var map=new StackPanel();var left=new ScrollViewer {Content=map,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Margin=new Thickness(0,0,10,0)};body.Children.Add(left);
        var list=new ListBox {FontSize=14};list.Items.Add(new TextBlock {Text=L("studio2.empty"),Foreground=Ink("#40545C"),TextWrapping=TextWrapping.Wrap});ScrollViewer.SetHorizontalScrollBarVisibility(list,ScrollBarVisibility.Disabled);System.Windows.Automation.AutomationProperties.SetName(list,L("studio2.log"));Grid.SetColumn(list,1);body.Children.Add(list);
        Action<string,string> tell=delegate(string text,string color){var t=new TextBlock {Text=text,Foreground=Ink(color),TextWrapping=TextWrapping.Wrap};list.Items.Add(t);list.ScrollIntoView(t);};
        Button go=null,compare=null;Action<bool> busy=delegate(bool on){go.IsEnabled=compare.IsEnabled=!on;};var choices=new Dictionary<string,Button>();
        Action<Dictionary<string,object>> draw=delegate(Dictionary<string,object> row){
            map.Children.Clear();Action<string,int,string> line=delegate(string text,int size,string color){map.Children.Add(new TextBlock {Text=text,FontSize=size,TextWrapping=TextWrapping.Wrap,Foreground=Ink(color),Margin=new Thickness(0,2,0,4)});};
            line(Value(row,"model"),17,"#086B67");line(String.Format(L("verdict."+Value(row,"verdict")),TaskNames(row.ContainsKey("unsafe")?row["unsafe"]:null)),15,"#173B40");
            if(Value(row,"score")!="")line(String.Format(L("studio2.score"),Value(row,"score")),20,"#173B40");
            if(Value(row,"smallest")!="")line(String.Format(L("studio2.sees"),Value(row,"vision"),Value(row,"smallest"),Value(row,"think")),14,"#173B40");
            var areas=row.ContainsKey("areas")?row["areas"] as System.Collections.IEnumerable:null;
            if(areas!=null)foreach(var one in areas.Cast<Dictionary<string,object>>()){
                int good=Int32.Parse(Value(one,"passed")),all=Int32.Parse(Value(one,"tasks"));var name=AreaName(Value(one,"area"));
                var line2=new DockPanel {Margin=new Thickness(0,2,6,2)};var words=new TextBlock {Text=name+"  "+good+" / "+all,Width=250,TextWrapping=TextWrapping.Wrap};line2.Children.Add(words);
                var bar=new ProgressBar {Maximum=all,Value=good,Height=12,Foreground=Ink(good==all?"#0B7A3B":good*2>=all?"#C98A00":"#A23A12")};if(good==0){bar.Value=all;bar.Opacity=.45;}System.Windows.Automation.AutomationProperties.SetName(bar,name+" "+good+" / "+all);line2.Children.Add(bar);map.Children.Add(line2);
            }
            var roles=row.ContainsKey("roles")?row["roles"] as Dictionary<string,object>:null;
            if(roles!=null && roles.Count>0)line(L("studio2.roles")+"\n"+String.Join("\n",roles.Select(p=>AreaName(p.Key)+": "+p.Value)),14,"#173B40");
            line(L("studio2.profile")+" "+SettingsText(row.ContainsKey("profile")?row["profile"]:null),14,"#173B40");
            if(Value(row,"before")!="")line(L("studio2.before")+" "+TotalText(row["before"])+"\n"+L("studio2.after")+" "+TotalText(row["after"]),14,"#173B40");
            var lost=row.ContainsKey("waste")?row["waste"] as Dictionary<string,object>:null;
            if(lost!=null && Value(row,"tasks")!="0")line(L("studio2.waste")+" "+String.Join(", ",lost.Select(p=>L("waste."+p.Key)+" "+Convert.ToString(p.Value,System.Globalization.CultureInfo.InvariantCulture)+"%")),13,"#40545C");
        };
        int done=0;string all_tasks="";
        Action<Dictionary<string,object>> show=delegate(Dictionary<string,object> row){
            var kind=Value(row,"event");
            if(kind=="start"){done=0;all_tasks=Value(row,"tasks");state.Text=String.Format(L("exam.running"),Value(row,"model"),all_tasks);}
            if(kind=="working")state.Text=(all_tasks==""?"":done+" / "+all_tasks+"  ·  ")+String.Format(L("exam.working"),L("exam.name_"+Value(row,"task")));
            if(kind=="result" || kind=="tuned_task"){
                bool passed=Value(row,"passed")=="True";if(kind=="result")done++;var why=Value(row,"verdict")==""?Value(row,"cause"):Value(row,"verdict");
                tell((passed?"✓  ":"✗  ")+L("exam.name_"+Value(row,"task"))+" · "+String.Format(L("exam.numbers"),Value(row,"seconds"),Value(row,"steps"))+(passed || why==""?"":" · "+L("cause."+why.Split(' ')[0])),passed?"#0B7A3B":"#A23A12");
            }
            if(kind=="end")all_tasks="";
            if(kind=="tune_start"){all_tasks="";tell(L("studio2.tune_start")+" "+TaskNames(row["tasks"]),"#086B67");}
            if(kind=="tune_base")tell(L("studio2.base")+" "+TotalText(row),"#173B40");
            if(kind=="tune_try")tell(String.Format(L("studio2.try"),Value(row,"number"),Value(row,"all"),SettingName(Value(row,"setting")),SettingValue(Value(row,"setting"),Value(row,"value"))),"#086B67");
            if(kind=="tune_result")tell(L("better."+(Value(row,"better")==""?"no":Value(row,"better")))+" · "+TotalText(row),Value(row,"better")==""?"#40545C":"#0B7A3B");
            if(kind=="tune_confirm")tell(L("studio2.confirm"),"#086B67");
            if(kind=="tune_end"){state.Text=L(Value(row,"saved")=="True"?"studio2.saved":"studio2.kept")+(Value(row,"ended")=="done"?"":" "+L("ended."+Value(row,"ended")));tell(state.Text+" "+SettingsText(row["settings"]),"#173B40");}
            if(kind=="map"){
                draw(row);bool stored=Value(row,"stored")=="True",used=Value(row,"used")=="True";
                foreach(var choice in choices)Present(low,choice.Value,choice.Key=="studio2.forget"?1:0,stored && (choice.Key=="studio2.forget" || used==(choice.Key=="studio2.leave")));
            }
            if(kind=="compare_model"){all_tasks="";tell(Value(row,"model"),"#086B67");}
            if(kind=="compare_result")tell(Value(row,"model")+" · "+TotalText(row)+" · "+Value(row,"cost")+" $","#173B40");
            if(kind=="compare_end"){state.Text=Value(row,"best")==""?L("studio2.no_best"):String.Format(L("studio2.best"),Value(row,"best"));}
        };
        var quick=new Tick {Content=L("studio2.quick"),VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(6,0,14,0)};var budget=new TextBox {Text="1",Width=46,VerticalContentAlignment=VerticalAlignment.Center,Margin=new Thickness(6,0,0,0)};System.Windows.Automation.AutomationProperties.SetName(budget,L("studio2.budget"));
        Func<string> money=delegate {double v;return Double.TryParse(budget.Text.Replace(',','.'),System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out v) && v>0 && v<=100?v.ToString("0.##",System.Globalization.CultureInfo.InvariantCulture):null;};
        Action<string> run=delegate(string arguments){
            var limit=money();if(limit==null){state.Text=L("studio2.budget_wrong");return;}
            list.Items.Clear();busy(true);if(!RunScript(win,"studio.py",arguments+" --budget "+limit,show,delegate {busy(false);})){busy(false);state.Text=L("exam.missing");}
        };
        go=Add(top,L("studio2.go"),delegate {run("--all"+(quick.IsChecked==true?" --quick":""));});go.FontSize=17;go.FontWeight=FontWeights.SemiBold;go.Padding=new Thickness(22,9,22,9);
        top.Children.Add(quick);top.Children.Add(new TextBlock {Text=L("studio2.budget"),VerticalAlignment=VerticalAlignment.Center});top.Children.Add(budget);
        Action refresh=delegate {if(exam==null)RunScript(win,"studio.py","--map",show,delegate {});};
        // Only the choices that can do something now are shown.
        Action<string,string> profile=delegate(string key,string option){choices[key]=Add(low,L(key),delegate {
            if(exam!=null)return;string model=null;
            RunScript(win,"studio.py","--profiles",delegate(Dictionary<string,object> row){model=Value(row,"chosen");},delegate {
                if(String.IsNullOrEmpty(model) || model.Contains("\""))return;bool known=false;
                RunScript(win,"studio.py",option+" \""+model+"\"",delegate(Dictionary<string,object> row){known=true;},delegate {state.Text=known?L(key+"_done"):L("studio2.no_profile");refresh();});
            });
        });Present(low,choices[key],0,false);};
        profile("studio2.use","--enable");profile("studio2.leave","--disable");profile("studio2.forget","--remove");
        var key2=new ComboBox {Width=150,Margin=new Thickness(12,0,4,4)};var value2=new ComboBox {Width=150,Margin=new Thickness(0,0,4,4)};System.Windows.Automation.AutomationProperties.SetName(key2,L("studio2.setting"));System.Windows.Automation.AutomationProperties.SetName(value2,L("studio2.value"));
        var options=new Dictionary<string,string[]>{{"picture",new[]{"tiny","small","normal","large"}},{"quality",new[]{"low","normal","high"}},{"detail",new[]{"short","normal","long"}},{"style",new[]{"plain","controls","check","brief"}},{"speed",new[]{"60","100","140","180","250"}},{"settle",new[]{"0","60","120","250"}},{"hold",new[]{"30","50","80","120"}},{"gap",new[]{"30","50","90","140"}},{"menu",new[]{"1000","1500","3000","5000"}},{"effect",new[]{"500","700","1500","3000"}}};
        foreach(var k in options.Keys)key2.Items.Add(new ComboBoxItem {Content=SettingName(k),Tag=k});
        key2.SelectionChanged+=delegate {value2.Items.Clear();var k=(string)((ComboBoxItem)key2.SelectedItem).Tag;foreach(var v in options[k])value2.Items.Add(new ComboBoxItem {Content=SettingValue(k,v),Tag=v});value2.SelectedIndex=0;};key2.SelectedIndex=0;
        low.Children.Add(key2);low.Children.Add(value2);
        Add(low,L("studio2.set"),delegate {
            if(exam!=null)return;string model=null;var pair=(string)((ComboBoxItem)key2.SelectedItem).Tag+"="+(string)((ComboBoxItem)value2.SelectedItem).Tag;
            RunScript(win,"studio.py","--profiles",delegate(Dictionary<string,object> row){model=Value(row,"chosen");},delegate {if(!String.IsNullOrEmpty(model) && !model.Contains("\""))RunScript(win,"studio.py","--set \""+model+"\" "+pair,delegate {},delegate {state.Text=L("studio2.set_done");refresh();});});
        });
        var others=new TextBox {Width=360,Margin=new Thickness(0,0,4,4),VerticalContentAlignment=VerticalAlignment.Center};System.Windows.Automation.AutomationProperties.SetName(others,L("studio2.models"));
        var several=Row();low.Children.Add(several);several.Children.Add(new TextBlock {Text=L("studio2.models"),VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,6,0)});several.Children.Add(others);
        compare=Add(several,L("studio2.compare"),delegate {
            var names=others.Text.Split(',').Select(x=>x.Trim()).Where(x=>x.Length>0).ToArray();
            if(names.Length==0 || names.Any(x=>!System.Text.RegularExpressions.Regex.IsMatch(x,@"^[A-Za-z0-9_.:/-]{1,160}$"))){state.Text=L("studio2.models_wrong");return;}
            run("--compare \""+String.Join(",",names)+"\"");
        });
        page.IsVisibleChanged+=delegate {if(page.IsVisible)refresh();};
        return page;
    }
    // One row for every examination: which model worked, how well, how fast and how costly.
    static FrameworkElement Models(){
        var page=new DockPanel {Margin=new Thickness(10,6,10,8)};var intro=Copy("models.help",14,"#40545C");DockPanel.SetDock(intro,Dock.Top);page.Children.Add(intro);
        var rows=new List<Score>();
        try{var file=Path.Combine(home,"model-scores.jsonl");if(File.Exists(file))foreach(var line in File.ReadAllLines(file))try{var one=json.Deserialize<Score>(line);if(one!=null)rows.Insert(0,one);}catch(Exception){}}catch(IOException){}catch(UnauthorizedAccessException){}
        if(rows.Count==0){page.Children.Add(Copy("models.none",15,"#173B40"));return page;}
        var grid=new GridView();var view=new ListView {View=grid,ItemsSource=rows};
        foreach(var column in new[]{new[]{"models.time","time","150"},new[]{"models.model","model","260"},new[]{"models.mode","mode","55"},new[]{"models.result","Result","75"},new[]{"models.seconds","seconds","60"},new[]{"models.tokens","Tokens","70"},new[]{"models.price","Price","70"},new[]{"models.steps","steps","50"},new[]{"models.mistakes","mistakes","75"},new[]{"models.must","Must","150"},new[]{"models.unproven","Unproven","170"},new[]{"models.advice","Advice","360"},new[]{"models.areas","AreaList","900"}})
            grid.Columns.Add(new GridViewColumn {Header=L(column[0]),Width=Int32.Parse(column[2]),DisplayMemberBinding=new System.Windows.Data.Binding(column[1])});
        page.Children.Add(view);return page;
    }
    // Ordinary controls for whole tasks: a keypad with a display, a menu, a long list, a field and a place to draw.
    FrameworkElement Practice(){
        var page=new DockPanel {Margin=new Thickness(10,6,10,8)};var intro=Copy("practice.help",14,"#40545C");DockPanel.SetDock(intro,Dock.Top);page.Children.Add(intro);
        if(web==null)try{web=new PracticePage(L,Note);}catch(System.Net.Sockets.SocketException ex){Note("error",ex.GetType().Name);}
        var more_places=new WrapPanel();Add(more_places,L("practice.open_studio"),delegate {OpenPlace("studio",delegate {return new PracticeStudio(L,Note);});});Add(more_places,L("practice.open_paint"),delegate {OpenPlace("paint",delegate {return new PracticePaint(L,Note);});});Add(more_places,L("practice.open_game"),delegate {OpenPlace("game",delegate {return new PracticeGame(L,Note);});});Add(more_places,L("practice.open_files"),delegate {OpenPlace("files",delegate {return new PracticeFiles(L,Note);});});Add(more_places,L("practice.open_document"),delegate {OpenPlace("document",delegate {return new PracticeDocument(L,Note);});});Add(more_places,L("practice.open_layers"),delegate {OpenPlace("layers",delegate {return new PracticeLayers(L,Note);});});Add(more_places,L("practice.open_reflex"),delegate {OpenPlace("reflex",delegate {return new PracticeReflex(L,Note);});});Add(more_places,L("practice.open_vision"),delegate {OpenPlace("vision",delegate {return new PracticeVision(L,Note);});});Add(more_places,L("practice.open_maze"),delegate {OpenPlace("maze",delegate {return new PracticeMaze(L,Note);});});Add(more_places,L("practice.open_command"),delegate {OpenPlace("command",delegate {return new PracticeCommand(L,Note);});});Add(more_places,L("practice.open_web"),OpenWeb);
        Add(more_places,L("practice.start_over"),StartOver);
        foreach(Button b in more_places.Children){b.Background=Ink("#DCEBF0");b.Foreground=Ink("#173B40");b.Padding=new Thickness(14,6,14,6);b.Margin=new Thickness(0,0,8,4);}
        var surprise=new Tick {Content=L("practice.surprise"),VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(8,0,0,4)};surprise.Checked+=delegate {Surprise.On=true;};surprise.Unchecked+=delegate {Surprise.On=false;};more_places.Children.Add(surprise);
        DockPanel.SetDock(more_places,Dock.Top);page.Children.Add(more_places);
        var columns=new Grid();columns.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(340)});columns.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(1,GridUnitType.Star)});page.Children.Add(columns);
        var left=new StackPanel();columns.Children.Add(left);var right=new DockPanel {Margin=new Thickness(16,0,0,0)};Grid.SetColumn(right,1);columns.Children.Add(right);
        Func<string,UIElement,Border> box=delegate(string key,UIElement content){
            var inside=new DockPanel();var head=new TextBlock {Text=L(key),FontSize=15,FontWeight=FontWeights.SemiBold,Foreground=Ink("#086B67"),Margin=new Thickness(0,0,0,6)};
            DockPanel.SetDock(head,Dock.Top);inside.Children.Add(head);inside.Children.Add(content);
            return new Border {Child=inside,Background=Brushes.White,BorderBrush=Ink("#D5E2E8"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(10),Padding=new Thickness(14,10,14,12),Margin=new Thickness(0,4,0,8)};
        };
        Func<string,string,TextBlock> line=delegate(string id,string text){
            var t=new TextBlock {Text=text,FontWeight=FontWeights.SemiBold,Foreground=Ink("#173B40"),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,4,0,4)};System.Windows.Automation.AutomationProperties.SetAutomationId(t,id);return t;
        };
        // Keypad
        var pad=new StackPanel();var display=line("PracticeDisplay","0");display.FontSize=26;display.TextAlignment=TextAlignment.Right;pad.Children.Add(display);
        var modes=Row();var simple=new RadioButton {Content=L("practice.simple"),IsChecked=true,Margin=new Thickness(0,0,16,8)};var more=new RadioButton {Content=L("practice.more")};modes.Children.Add(simple);modes.Children.Add(more);pad.Children.Add(modes);
        var keys=new UniformGrid {Columns=4};var extra=new UniformGrid {Columns=4,Visibility=Visibility.Collapsed};
        decimal total=0;string typed="",pending="";
        Func<decimal,string> number=delegate(decimal v){return v.ToString("0.########",System.Globalization.CultureInfo.InvariantCulture);};
        Func<bool> settle=delegate {
            decimal value;if(typed.Length==0)return true;
            if(!Decimal.TryParse(typed,System.Globalization.NumberStyles.Number,System.Globalization.CultureInfo.InvariantCulture,out value))return false;
            try{total=pending=="+"?total+value:pending=="−"?total-value:pending=="×"?total*value:pending=="÷"?total/value:value;}catch(ArithmeticException){return false;}
            typed="";return true;
        };
        Action<string> press=delegate(string k){
            Note("key",k);bool fine=true;
            if(k=="C"){total=0;typed=pending="";}
            else if("0123456789.".Contains(k)){if(typed.Length<12 && !(k=="." && typed.Contains(".")))typed+=k;if(pending=="=")pending="";}
            else if(k=="x²"){fine=settle();if(fine)try{total=total*total;pending="=";}catch(ArithmeticException){fine=false;}}
            else {fine=settle();pending=k;}
            if(!fine){total=0;typed=pending="";display.Text=L("practice.error");return;}
            display.Text=typed.Length>0?typed:number(total);
        };
        Action<UniformGrid,string> put=delegate(UniformGrid grid,string k){var b=new Button {Content=k,FontSize=18,MinHeight=42,Margin=new Thickness(2)};b.Click+=delegate {press(k);};grid.Children.Add(b);};
        foreach(var k in new[]{"7","8","9","÷","4","5","6","×","1","2","3","−","0",".","=","+"})put(keys,k);
        put(extra,"x²");
        var clearKey=new Button {Content=L("practice.clear"),MinHeight=32,Margin=new Thickness(2)};clearKey.Click+=delegate {press("C");};
        simple.Checked+=delegate {extra.Visibility=Visibility.Collapsed;Note("keypad","simple");};more.Checked+=delegate {extra.Visibility=Visibility.Visible;Note("keypad","more");};
        pad.Children.Add(keys);pad.Children.Add(extra);pad.Children.Add(clearKey);left.Children.Add(box("practice.keypad",pad));
        // Field
        var form=new StackPanel();var name=new TextBox {MaxLength=80,Padding=new Thickness(4)};System.Windows.Automation.AutomationProperties.SetName(name,L("practice.name"));
        var saved=line("PracticeSaved",L("practice.not_saved"));var save=new Button {Content=L("practice.save"),MinHeight=32};
        save.Click+=delegate {saved.Text=String.Format(L("practice.saved"),name.Text);Note("save",name.Text.Length.ToString());};
        form.Children.Add(new TextBlock {Text=L("practice.name")});form.Children.Add(name);form.Children.Add(saved);form.Children.Add(save);left.Children.Add(box("practice.form",form));
        // Drawing
        var sheet=new Canvas {Background=Ink("#FBFDFE"),ClipToBounds=true};var drawn=line("PracticeDrawing",L("practice.not_drawn"));
        var sheetFrame=new Border {Child=sheet,Height=150,BorderBrush=Ink("#9DB6BF"),BorderThickness=new Thickness(1)};System.Windows.Automation.AutomationProperties.SetName(sheetFrame,L("practice.drawing"));
        System.Windows.Shapes.Polyline current=null;
        sheet.MouseLeftButtonDown+=delegate(object s,MouseButtonEventArgs e){current=new System.Windows.Shapes.Polyline {Stroke=Ink("#173B40"),StrokeThickness=3};current.Points.Add(e.GetPosition(sheet));sheet.Children.Add(current);sheet.CaptureMouse();};
        sheet.MouseMove+=delegate(object s,MouseEventArgs e){if(current!=null)current.Points.Add(e.GetPosition(sheet));};
        sheet.MouseLeftButtonUp+=delegate(object s,MouseButtonEventArgs e){
            if(current==null)return;current.Points.Add(e.GetPosition(sheet));var a=current.Points[0];var z=current.Points[current.Points.Count-1];int length=(int)(z-a).Length;current=null;sheet.ReleaseMouseCapture();
            drawn.Text=String.Format(L("practice.drawn"),length);Note("line",length.ToString());
        };
        var drawing=new StackPanel();drawing.Children.Add(sheetFrame);drawing.Children.Add(drawn);var drawBox=box("practice.drawing",drawing);DockPanel.SetDock(drawBox,Dock.Bottom);right.Children.Add(drawBox);
        // List and menu
        var rows=new DockPanel();var list=new ListBox();System.Windows.Automation.AutomationProperties.SetName(list,L("practice.rows"));int last=0;var state=line("PracticeRows","");
        Action show=delegate {var chosen=list.SelectedItem as string;state.Text=String.Format(L("practice.row_count"),list.Items.Count)+(chosen==null?"":" · "+String.Format(L("practice.row_chosen"),chosen));};
        Action<int> grow=delegate(int count){for(int i=0;i<count;i++)list.Items.Add(String.Format(L("practice.row"),++last));show();};
        Func<string,Action,MenuItem> command=delegate(string text,Action act){var item=new MenuItem {Header=L(text)};item.Click+=delegate {act();};return item;};
        var menu=new Menu {Background=Ink("#EEF6F8")};var rowMenu=new MenuItem {Header=L("practice.rows")};menu.Items.Add(rowMenu);
        rowMenu.Items.Add(command("practice.add",delegate {grow(1);Note("rows",list.Items.Count.ToString());}));
        rowMenu.Items.Add(command("practice.remove",delegate {if(list.Items.Count>0)list.Items.RemoveAt(list.Items.Count-1);show();Note("rows",list.Items.Count.ToString());}));
        var several=new MenuItem {Header=L("practice.several")};several.Items.Add(command("practice.add_ten",delegate {grow(10);Note("rows",list.Items.Count.ToString());}));rowMenu.Items.Add(several);
        list.SelectionChanged+=delegate {show();if(list.SelectedItem!=null)Note("row",(list.SelectedIndex+1).ToString());};
        list.AddHandler(ScrollViewer.ScrollChangedEvent,new ScrollChangedEventHandler(delegate(object s,ScrollChangedEventArgs e){if(e.VerticalChange!=0)Note("scroll",((int)e.VerticalOffset).ToString());}));
        foreach(var opened in new[]{rowMenu,several}){var own=opened;own.SubmenuOpened+=delegate(object s,RoutedEventArgs e){if(e.Source==own)Note("menu_open",own.Header.ToString());};}
        grow(60);DockPanel.SetDock(menu,Dock.Top);DockPanel.SetDock(state,Dock.Bottom);rows.Children.Add(menu);rows.Children.Add(state);rows.Children.Add(list);right.Children.Add(box("practice.list",rows));
        return page;
    }
}
