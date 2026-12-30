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
using Data=System.Collections.Generic.Dictionary<string,object>;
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
    // A role of the chosen colour theme, or a fixed colour for the figure of Yak and drawn scenes.
    static Brush Ink(string role){return role[0]=='#'?(Brush)new BrushConverter().ConvertFromString(role):Palette.Of(role);}
    // What the controls themselves noticed, so that a check needs no guess. Typed text is not kept.
    static readonly object noteLock=new object();static event Action<string,string,string> Noted;
    static void Note(string target,string value){
        var seen=Noted;if(seen!=null)seen(DateTime.Now.ToString("HH:mm:ss"),target,value);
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
    static bool showResults,showFind; // --find opens the page of models with the search for Hugging Face and Ollama open.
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
    [STAThread] static void Main(string[] args){
        if(Newest.Started())return;
        bool first;
        using(var one=new System.Threading.Mutex(true,"Local\\HeyYak-Calibration",out first)){
            showResults=args.Length>1 && args[1]=="--results";showFind=args.Length>1 && args[1]=="--find";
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
            Palette.DrawSafely();var program=new Calibration();var app=new Application();var win=program.Build();win.ContentRendered+=delegate {WhatsNew.Once(win,"studio",L);program.Ask("models.py","--free-cards",false,delegate(Dictionary<string,object> d){},delegate {});}; // Owner's rule: Studio opens with every card empty.
            // When Yak is closed, Studio closes with it.
            using(var leaving=new System.Threading.EventWaitHandle(false,System.Threading.EventResetMode.AutoReset,"Local\\HeyYak-Leaving")){
                var waiting=System.Threading.ThreadPool.RegisterWaitForSingleObject(leaving,delegate {app.Dispatcher.BeginInvoke(new Action(app.Shutdown));},null,System.Threading.Timeout.Infinite,true);
                app.Run(win);waiting.Unregister(null);program.EndScripts();
            }
        }
    }
    public sealed class Event {public string kind {get;set;} public string text {get;set;}}
    public sealed class ClickSettings {
        public int hold {get;set;} public int gap {get;set;} public int settle {get;set;} public int speed {get;set;} public int menu {get;set;} public int effect {get;set;} public bool ring {get;set;}
        public ClickSettings(){hold=50;gap=50;settle=0;speed=100;menu=1500;effect=700;ring=true;}
    }
    public sealed class ClickReply {public string status {get;set;}}
    sealed class ClickStep {public Func<FrameworkElement> Place;public string Operation;}
    sealed class ClickTarget {public string Key,Page;public TextBlock Result;public Border Row;public readonly List<ClickStep> Steps=new List<ClickStep>();public bool Done;public int Passed,Tried;}
    [System.Runtime.InteropServices.DllImport("user32.dll",EntryPoint="GetAsyncKeyState")] static extern short ClickKeyState(int key);
    string ClickSettingsPath {get {return Path.Combine(home,"click-settings.json");}}
    ClickSettings clickSettings;
    ClickSettings ReadClickSettings(){
        if(clickSettings!=null)return clickSettings;
        try{if(File.Exists(ClickSettingsPath))clickSettings=json.Deserialize<ClickSettings>(File.ReadAllText(ClickSettingsPath));}catch(Exception){}
        return clickSettings=clickSettings??new ClickSettings();
    }
    void SaveClickSettings(){
        try{Directory.CreateDirectory(home);File.WriteAllText(ClickSettingsPath,json.Serialize(clickSettings));}catch(Exception){Say(L("ui.cannot_save_preferences"));}
    }
    readonly Dictionary<string,Border> clickPages=new Dictionary<string,Border>();Button clickTest,clickFind;Action clickClear,clickRun,clickSearch;
    Window Build(){
        Theme();ReadClickSettings();var targets=new List<ClickTarget>();
        var win=new Window {Title=L("clicks.title"),Width=1000,Height=Math.Min(840,SystemParameters.WorkArea.Height-24),MinWidth=560,MinHeight=480,WindowStartupLocation=WindowStartupLocation.CenterScreen};
        BuildShell(win);SetupPages();ToolPages();ResultPages();WatchLog();
        // The first page is drawn when the window runs. Reading that begins earlier would come back outside its thread.
        win.Loaded+=delegate {BesideYak(win);Draw();Refresh();RefreshMap();};
        win.ContentRendered+=delegate {win.Activate();SetForegroundWindow(new WindowInteropHelper(win).Handle);};

        // Every press is timed for the whole window, so that a press which reaches no control is visible as well.
        var clock=Stopwatch.StartNew();double downAt=0,held=0;
        double movedAt=0,rest=0;string pressedOn="";
        Action pressed=delegate {downAt=clock.Elapsed.TotalMilliseconds;rest=downAt-movedAt;pressedOn=PartName(Mouse.DirectlyOver as DependencyObject);};
        Action released=delegate {held=clock.Elapsed.TotalMilliseconds-downAt;Note("press",String.Format(L("clicks.pressed"),pressedOn,(int)held,(int)rest));};
        Action<UIElement> watch=delegate(UIElement part){
            part.AddHandler(UIElement.PreviewMouseDownEvent,new MouseButtonEventHandler(delegate {pressed();}),true);
            part.AddHandler(UIElement.PreviewMouseUpEvent,new MouseButtonEventHandler(delegate {released();}),true);
        };
        win.PreviewMouseDown+=delegate {pressed();};win.PreviewMouseUp+=delegate {released();};win.PreviewMouseMove+=delegate {movedAt=clock.Elapsed.TotalMilliseconds;};
        Action<ClickTarget> clear=delegate(ClickTarget t){t.Done=false;t.Result.Text=L("say.not_tested");t.Result.SetResourceReference(TextBlock.ForegroundProperty,"Soft");t.Row.SetResourceReference(Border.BackgroundProperty,"Page");};
        Action<ClickTarget> registered=delegate(ClickTarget t){
            // A click is raised before the release has been timed, therefore the result is written a moment later.
            win.Dispatcher.BeginInvoke(DispatcherPriority.Background,new Action(delegate {
                t.Done=true;t.Result.Text=String.Format(L("clicks.registered"),(int)Math.Round(Math.Max(0,held)));t.Result.SetResourceReference(TextBlock.ForegroundProperty,"goodText");t.Row.SetResourceReference(Border.BackgroundProperty,"good");Note(t.Key,((int)Math.Round(Math.Max(0,held))).ToString());}));
        };
        string on="clicks.buttons";var rows=new List<FrameworkElement>();
        Func<string,FrameworkElement,ClickTarget> target=delegate(string key,FrameworkElement control){
            var words=Named(L(key),"-","");var result=(TextBlock)words.Children[1];System.Windows.Automation.AutomationProperties.SetLiveSetting(result,System.Windows.Automation.AutomationLiveSetting.Polite);
            var line=new DockPanel {MinHeight=46};control.VerticalAlignment=VerticalAlignment.Center;control.Margin=new Thickness(12,0,0,0);DockPanel.SetDock(control,Dock.Right);line.Children.Add(control);line.Children.Add(words);
            var frame=new Border {Child=line,Padding=new Thickness(18,9,16,9)};var t=new ClickTarget {Key=key,Page=on,Result=result,Row=frame};targets.Add(t);rows.Add(frame);clear(t);return t;
        };
        Action<ClickTarget,string,Func<FrameworkElement>> step=delegate(ClickTarget t,string operation,Func<FrameworkElement> place){t.Steps.Add(new ClickStep {Operation=operation,Place=place});};
        Func<string,string,Button> button=delegate(string key,string row){return B(L(key),delegate {},"Plain",null,L(key)+", "+L(row));};

        var plain=button("clicks.press","clicks.button");var plainRow=target("clicks.button",plain);plain.Click+=delegate {registered(plainRow);};step(plainRow,"click",delegate {return plain;});
        // The target itself is as small as in some programs. The place around it is large enough to be found.
        var small=new Button {Width=16,Height=16,ToolTip=L("clicks.small")};System.Windows.Automation.AutomationProperties.SetName(small,L("clicks.small"));var around=new Border {Child=small,Width=88,Height=44,CornerRadius=new CornerRadius(7),BorderThickness=new Thickness(1)};around.SetResourceReference(Border.BorderBrushProperty,"Line");
        var smallRow=target("clicks.small",around);small.Click+=delegate {registered(smallRow);};step(smallRow,"click",delegate {return small;});
        var twice=button("clicks.press_twice","clicks.double");var twiceRow=target("clicks.double",twice);twice.MouseDoubleClick+=delegate {registered(twiceRow);};step(twiceRow,"double",delegate {return twice;});
        var check=Mark(L("clicks.mark"),false,null);var checkRow=target("clicks.checkbox",check);check.Click+=delegate {registered(checkRow);};step(checkRow,"click",delegate {return check;});
        var hover=button("clicks.press","clicks.hover");hover.ToolTip=L("clicks.hover_text");ToolTipService.SetInitialShowDelay(hover,0);
        hover.MouseEnter+=delegate {hover.Padding=new Thickness(26,8,26,8);};hover.MouseLeave+=delegate {hover.ClearValue(Control.PaddingProperty);};
        var hoverRow=target("clicks.hover",hover);hover.Click+=delegate {registered(hoverRow);};step(hoverRow,"click",delegate {return hover;});
        // Some programs, such as games, only look at the button now and then instead of being told about every press.
        var slowWords=T(L("clicks.press"),15,"Text",true);slowWords.HorizontalAlignment=HorizontalAlignment.Center;slowWords.VerticalAlignment=VerticalAlignment.Center;var slow=new Border {MinWidth=88,Height=44,CornerRadius=new CornerRadius(7),Padding=new Thickness(16,0,16,0),BorderThickness=new Thickness(1),Child=slowWords};slow.SetResourceReference(Border.BackgroundProperty,"Head");slow.SetResourceReference(Border.BorderBrushProperty,"Edge");
        var slowRow=target("clicks.slow",slow);step(slowRow,"click",delegate {return slow;});bool wasDown=false;
        var poll=new DispatcherTimer(DispatcherPriority.Send){Interval=TimeSpan.FromMilliseconds(30)};
        poll.Tick+=delegate {bool now=(ClickKeyState(1)&0x8000)!=0;if(now && !wasDown && slow.IsMouseOver)registered(slowRow);wasDown=now;};poll.Start();
        clickPages[on]=Group(rows);rows.Clear();on="clicks.menus";

        Func<string,MenuItem> entry=delegate(string key){return new MenuItem {Header=L(key),FontSize=15,Padding=new Thickness(10,10,16,10)};};
        Func<MenuItem,FrameworkElement> bar=delegate(MenuItem first){var m=new Menu {VerticalAlignment=VerticalAlignment.Center};m.SetResourceReference(Control.BackgroundProperty,"Head");m.SetResourceReference(Control.ForegroundProperty,"Text");m.Items.Add(first);return MenuFrame(m);};
        var first1=entry("clicks.menu_open");var item=entry("clicks.menu_entry");first1.Items.Add(item);watch(item);
        var menuRow=target("clicks.menu",bar(first1));item.Click+=delegate {registered(menuRow);};step(menuRow,"click",delegate {return first1;});step(menuRow,"click",delegate {return item;});
        var top=entry("clicks.menu_open");var more=entry("clicks.menu_more");var deep=entry("clicks.menu_entry");more.Items.Add(deep);top.Items.Add(entry("clicks.menu_other"));top.Items.Add(more);watch(more);watch(deep);
        var deepRow=target("clicks.submenu",bar(top));deep.Click+=delegate {registered(deepRow);};step(deepRow,"click",delegate {return top;});step(deepRow,"click",delegate {return more;});step(deepRow,"click",delegate {return deep;});
        var context=new ContextMenu();var choice=entry("clicks.menu_entry");context.Items.Add(choice);watch(choice);
        var right=button("clicks.press_right","clicks.right");right.ContextMenu=context;var rightRow=target("clicks.right",right);choice.Click+=delegate {registered(rightRow);};step(rightRow,"right",delegate {return right;});step(rightRow,"click",delegate {return choice;});
        var opener=button("clicks.popup_open","clicks.popup");var confirm=button("clicks.confirm","clicks.popup");
        var inside=new StackPanel {Width=230};inside.Children.Add(T(L("say.practice_window"),18,"Text",true));var ask1=T(L("say.practice_window_help"),15,"Soft");ask1.Margin=new Thickness(0,6,0,12);inside.Children.Add(ask1);confirm.HorizontalAlignment=HorizontalAlignment.Left;inside.Children.Add(confirm);var paper=Frame(inside,"Page","Accent",16);paper.Margin=new Thickness(0);
        var popup=new Popup {PlacementTarget=opener,Placement=PlacementMode.Left,StaysOpen=true,Child=paper};
        watch(confirm);opener.Click+=delegate {popup.IsOpen=!popup.IsOpen;if(popup.IsOpen)win.Dispatcher.BeginInvoke(DispatcherPriority.Input,new Action(delegate {confirm.Focus();}));};opener.IsVisibleChanged+=delegate {if(!opener.IsVisible)popup.IsOpen=false;};
        var popupRow=target("clicks.popup",opener);confirm.Click+=delegate {popup.IsOpen=false;registered(popupRow);opener.Focus();};step(popupRow,"click",delegate {return opener;});step(popupRow,"click",delegate {return confirm;});
        clickPages[on]=Group(rows);

        // Yak presses the targets with the same input as in a real task.
        Process hand=null;bool stop=false,closed=false;Action<string> tell=delegate(string text){if(job!=null){job.Detail=text;ShowStrip();}else note=text;};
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
            if(page!=t.Page)Turn(t.Page);clear(t);t.Result.Text=L("clicks.pressing");popup.IsOpen=false;t.Row.BringIntoView();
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
            foreach(var open in new[]{first1,top,more})open.IsSubmenuOpen=false;context.IsOpen=false;popup.IsOpen=false;
            var why=answer=="not_opened"?"clicks.not_opened":answer=="covered"?"clicks.covered":answer=="moved"?"clicks.moved":answer=="sent"?"clicks.missed":"clicks.not_sent";
            t.Result.Text=L(why);t.Result.SetResourceReference(TextBlock.ForegroundProperty,"badText");t.Row.SetResourceReference(Border.BackgroundProperty,"bad");
            return answer=="sent"?"missed":answer;
        };
        Func<Func<Task<string>>,Task> guarded=async delegate(Func<Task<string>> work){
            if(job!=null || waiting>0){Say(L("run.busy"));return;}
            stop=false;var from=page;string said=L("clicks.failed");Begin(new Job {Kind="clicks",Title=L("run.clicks"),Detail=L("clicks.starting"),Halt=delegate {stop=true;}});
            try{win.Activate();if(await begin())said=await work();}
            catch(Exception ex){Note("error",ex.GetType().Name);}
            finally{closeHand();if(!closed){Finish();note=said;page=from;Draw();}}
        };
        clickRun=async delegate {await guarded(async delegate {
            int good=0,done=0;foreach(var t in targets)clear(t);
            foreach(var t in targets){if(stop)break;tell(String.Format(L("clicks.testing"),done+1,targets.Count));var answer=await run(t,clickSettings.hold);if(answer=="ended"||answer=="timeout")return L("clicks.failed");if(stop)break;done++;if(answer=="ok")good++;}
            Note("test",good+"/"+done);return stop?L("clicks.stopped"):String.Format(L("clicks.result"),good,targets.Count);
        });};
        clickSearch=async delegate {await guarded(async delegate {
            // The shortest press that every target notices in all rounds. Longer presses can mean something else in some programs.
            var old=new ClickSettings {hold=clickSettings.hold,gap=clickSettings.gap,settle=clickSettings.settle,speed=clickSettings.speed,menu=clickSettings.menu,effect=clickSettings.effect,ring=clickSettings.ring};
            int found=0;bool kept=false,broken=false;
            Func<int,int,string,Task<bool>> clean=async delegate(int hold,int rounds,string words){
                for(int round=0;round<rounds;round++)foreach(var t in targets){
                    if(stop)return false;tell(String.Format(L(words),words=="clicks.trying"?hold:clickSettings.speed,round+1));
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
                if(broken)return L("clicks.failed");if(stop)return L("clicks.stopped");if(found==0)return L("clicks.none");
                // Some distance to the limit, because other programs may be a little slower than this window.
                clickSettings.hold=Math.Min(300,Math.Max(found+20,50));int sure=100;
                // The fastest movement that every target still notices. The person can still follow the mouse at 200.
                foreach(var speed in new[]{150,200}){clickSettings.speed=speed;SaveClickSettings();if(!await clean(clickSettings.hold,2,"clicks.trying_speed"))break;sure=speed;}
                if(broken)return L("clicks.failed");if(stop)return L("clicks.stopped");
                clickSettings.speed=sure;kept=true;Note("speed",sure.ToString());Note("best",found.ToString());
                return String.Format(L("clicks.found"),found,clickSettings.hold)+" "+String.Format(L("clicks.speed"),sure);
            }finally{if(!kept)clickSettings=old;SaveClickSettings();}
        });};
        clickClear=delegate {foreach(var t in targets)clear(t);popup.IsOpen=false;check.IsChecked=false;Say("");};
        win.PreviewKeyDown+=delegate(object sender,KeyEventArgs e){if(e.Key==Key.Escape && job!=null && job.Kind=="clicks"){StopNow();e.Handled=true;}};
        win.Closed+=delegate {closed=stop=true;poll.Stop();popup.IsOpen=false;closeHand();if(this.ring!=null)this.ring.Close();if(web!=null)web.Stop();StopExam();List<System.Windows.Forms.Form> left;lock(places)left=places.Values.ToList();foreach(var open in left)try{open.BeginInvoke(new Action(open.Dispose));}catch(InvalidOperationException){}};
        page=showResults?"results.tests":"model";finding=showFind;return win;
    }
    void ToolPages(){
        Add("clicks.buttons","clicks",ClicksPage);Add("clicks.menus","clicks",ClicksPage);Add("clicks.timing","clicks",TimingPage);
        Add("practice.apps","practice",PracticeApps);Add("practice.games","practice",PracticeGames);Add("practice.web","practice",PracticeWeb);Add("practice.quick","practice",PracticeQuick);
    }
    static readonly string[] ClickTabs={"clicks.buttons","clicks.menus","clicks.timing"},PracticeTabs={"practice.apps","practice.games","practice.web","practice.quick"};
    void ClickActions(bool search,bool test){
        if(search){clickFind=B(L("btn.find_press"),clickSearch,test?"Plain":"Primary","ClickFind");clickFind.IsEnabled=job==null;Right(clickFind);}
        if(test){clickTest=B(L("clicks.test"),clickRun,"Primary","ClickTest");clickTest.IsEnabled=job==null;Right(clickTest);}
    }
    void ClicksPage(){
        bool first=page=="clicks.buttons";Top(L(first?"page.clicks":"page.menus"),L(first?"page.clicks_help":"page.menus_help"));TabRow(ClickTabs);Put(clickPages[page]);
        var clear=B(L("clicks.reset"),clickClear);clear.IsEnabled=job==null;Left(clear);ClickActions(first,true);
    }
    void TimingPage(){
        Top(L("page.timing"),L("page.timing_help"));TabRow(ClickTabs);var fields=new Fields {Margin=new Thickness(0,0,0,12),IsEnabled=job==null};
        Action<string,string,int,int,int,Func<int>,Action<int>> number=delegate(string key,string help,int low,int high,int move,Func<int> get,Action<int> put){
            var box=Edit(get().ToString());var name=L("timing."+key);System.Windows.Automation.AutomationProperties.SetAutomationId(box,"Timing_"+key);System.Windows.Automation.AutomationProperties.SetHelpText(box,L(help));box.ToolTip=L(help);
            Action<int> change=delegate(int by){box.Text=Math.Max(low,Math.Min(high,get()+by)).ToString();box.SelectAll();};
            box.TextChanged+=delegate {int v;if(Int32.TryParse(box.Text.Trim(),out v) && v>=low && v<=high && v!=get()){put(v);SaveClickSettings();}};
            box.LostKeyboardFocus+=delegate {int v;if(box.Text!=get().ToString()){bool bad=!Int32.TryParse(box.Text.Trim(),out v) || v<low || v>high;box.Text=get().ToString();if(bad){noteLine.Text=String.Format(L("say.between"),name,low,high);noteLine.Visibility=foot.Visibility=Visibility.Visible;}}};
            box.PreviewKeyDown+=delegate(object s,KeyEventArgs e){if(e.Key==Key.Up || e.Key==Key.Down){change(e.Key==Key.Up?move:-move);e.Handled=true;}};
            var line=new DockPanel();foreach(var way in new[]{1,-1}){int by=way*move;var b=B(way>0?"+":"−",delegate {change(by);},"Plain",null,L(way>0?"clicks.more":"clicks.less")+", "+name);b.Padding=new Thickness(0);b.Width=44;b.Margin=new Thickness(6,0,0,0);DockPanel.SetDock(b,Dock.Right);line.Children.Add(b);}
            var whole=new StackPanel();var words=T(name,15,"Text",true);words.Margin=new Thickness(0,0,0,6);whole.Children.Add(words);line.Children.Add(box);whole.Children.Add(line);System.Windows.Automation.AutomationProperties.SetName(box,name);System.Windows.Automation.AutomationProperties.SetLabeledBy(box,words);fields.Children.Add(whole);
        };
        number("hold","clicks.hold_help",10,300,5,delegate {return clickSettings.hold;},delegate(int v){clickSettings.hold=v;});number("gap","clicks.gap_help",20,250,5,delegate {return clickSettings.gap;},delegate(int v){clickSettings.gap=v;});
        number("settle","clicks.settle_help",0,500,10,delegate {return clickSettings.settle;},delegate(int v){clickSettings.settle=v;});number("speed","clicks.speed_help",30,300,10,delegate {return clickSettings.speed;},delegate(int v){clickSettings.speed=v;});
        number("menu","clicks.menu_wait_help",500,6000,100,delegate {return clickSettings.menu;},delegate(int v){clickSettings.menu=v;});number("effect","clicks.effect_help",300,5000,100,delegate {return clickSettings.effect;},delegate(int v){clickSettings.effect=v;});Put(fields);
        var ring=Mark(L("clicks.ring"),clickSettings.ring,delegate(bool on){clickSettings.ring=on;SaveClickSettings();});ring.Margin=new Thickness(0,0,0,12);ring.IsEnabled=job==null;Put(ring);Put(Notice("info",L("say.adjust_value"),L("say.adjust_value_help")));
        var reset=B(L("btn.defaults"),delegate {if(!Sure(L("ask.timing"),L("page.timing")))return;clickSettings=new ClickSettings();SaveClickSettings();Say(L("clicks.defaults_done"));});reset.IsEnabled=job==null;Left(reset);ClickActions(true,false);
    }
    void OpenerPage(string head,params FrameworkElement[] rows){
        Top(L("page."+head),L("page."+head+"_help"));TabRow(PracticeTabs);StartWeb();Put(Group(rows));Put(Mark(L("practice.surprise"),Surprise.On,delegate(bool on){Surprise.On=on;},"Surprise"));Left(B(L("practice.start_over"),StartOver,"Plain","StartOver"));
    }
    // The name of the button begins with what is written on it. Its id is what the examination looks for.
    FrameworkElement Opener(string key,Action open){return Entry(L("do."+key),L("do."+key+"_help"),"",B(L("do."+key+"_open"),open,"Plain","Open_"+key));}
    void PracticeApps(){OpenerPage("practice_apps",Opener("studio",delegate {OpenPlace("studio",delegate {return new PracticeStudio(L,Note);});}),Opener("paint",delegate {OpenPlace("paint",delegate {return new PracticePaint(L,Note);});}),Opener("files",delegate {OpenPlace("files",delegate {return new PracticeFiles(L,Note);});}),
        Opener("document",delegate {OpenPlace("document",delegate {return new PracticeDocument(L,Note);});}),Opener("layers",delegate {OpenPlace("layers",delegate {return new PracticeLayers(L,Note);});}),Opener("command",delegate {OpenPlace("command",delegate {return new PracticeCommand(L,Note);});}));}
    void PracticeGames(){OpenerPage("practice_games",Opener("game",delegate {OpenPlace("game",delegate {return new PracticeGame(L,Note);});}),Opener("maze",delegate {OpenPlace("maze",delegate {return new PracticeMaze(L,Note);});}),Opener("reflex",delegate {OpenPlace("reflex",delegate {return new PracticeReflex(L,Note);});}),Opener("vision",delegate {OpenPlace("vision",delegate {return new PracticeVision(L,Note);});}));}
    void PracticeWeb(){OpenerPage("practice_web",Opener("web",delegate {OpenWeb("");}),Opener("second",delegate {OpenWeb("second");}),Opener("shop",delegate {OpenWeb("shop");}));}
    // A menu looks like the buttons beside it, so that it is seen as something to press.
    static Border MenuFrame(Menu menu){var b=new Border {Child=Rounded(menu),CornerRadius=new CornerRadius(7),BorderThickness=new Thickness(1),MinHeight=44};b.SetResourceReference(Border.BorderBrushProperty,"Edge");b.SetResourceReference(Border.BackgroundProperty,"Head");return b;}
    FrameworkElement quickPanel;
    void PracticeQuick(){Top(L("page.practice_quick"),L("page.practice_quick_help"));TabRow(PracticeTabs);StartWeb();if(quickPanel==null)quickPanel=Practice();Put(quickPanel);Left(B(L("practice.start_over"),StartOver,"Plain","StartOver"));}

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
                Content=new System.Windows.Shapes.Ellipse {Stroke=Ink("Pointer"),StrokeThickness=5,Margin=new Thickness(2)}};
            // Transparent for the mouse, no activation, no entry in the window switcher.
            var handle=new WindowInteropHelper(ring).EnsureHandle();SetStyleBits(handle,-20,StyleBits(handle,-20)|0x20|0x80|0x8000000);
            ringTimer=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(700)};ringTimer.Tick+=delegate {ringTimer.Stop();ring.Hide();};
        }
        ring.Show();Place(new WindowInteropHelper(ring).Handle,new IntPtr(-1),at.X-size/2,at.Y-size/2,size,size,0x10);ringTimer.Stop();ringTimer.Start();
    }
    static string PartName(DependencyObject part){
        for(var at=part;at!=null;at=at is Visual?VisualTreeHelper.GetParent(at):LogicalTreeHelper.GetParent(at)){
            var item=at as MenuItem;if(item!=null)return String.Format(L("part.menu"),item.Header);
            var button=at as ButtonBase;if(button!=null)return String.Format(L("part.button"),button.Content is string?button.Content:System.Windows.Automation.AutomationProperties.GetName(button));
            var row=at as ListBoxItem;if(row!=null)return String.Format(L("part.row"),row.Content);
            var tab=at as TabItem;if(tab!=null)return String.Format(L("part.tab"),tab.Header);
            if(at is TextBox)return L("part.field");if(at is Canvas)return L("part.drawing");
        }
        return L("part.empty");
    }
    PracticePage web;readonly Dictionary<string,System.Windows.Forms.Form> places=new Dictionary<string,System.Windows.Forms.Form>();
    // Each program runs on a thread of its own, as programs do. A question in it does not stop the calibration.
    // Everything on the practice page as it was at first. What one task leaves behind would do a part of the next one.
    void StartOver(){
        System.Windows.Forms.Form[] open;lock(places)open=places.Values.ToArray();
        foreach(var form in open)try{form.BeginInvoke(new Action(System.Windows.Forms.Application.ExitThread));}catch(InvalidOperationException){}
        Surprise.On=false;quickPanel=null;if(page.StartsWith("practice."))Draw();
    }
    void OpenPlace(string name,Func<System.Windows.Forms.Form> make){
        System.Windows.Forms.Form open;lock(places)places.TryGetValue(name,out open);
        if(open!=null){try{open.BeginInvoke(new Action(delegate {open.WindowState=System.Windows.Forms.FormWindowState.Normal;open.Activate();}));}catch(InvalidOperationException){}return;}
        var thread=new System.Threading.Thread(delegate(){
            System.Windows.Forms.Application.EnableVisualStyles();var form=make();lock(places)places[name]=form;
            var presses=new PressFilter(Note,L);System.Windows.Forms.Application.AddMessageFilter(presses);
            try{System.Windows.Forms.Application.Run(form);}finally{lock(places)places.Remove(name);}
        });
        thread.SetApartmentState(System.Threading.ApartmentState.STA);thread.IsBackground=true;thread.Start();
    }
    void StartWeb(){if(web==null)try{web=new PracticePage(L,Note);}catch(System.Net.Sockets.SocketException ex){Note("error",ex.GetType().Name);}}
    void OpenWeb(string path){if(web!=null)try{Process.Start(web.Address+path);}catch(Exception ex){Note("error",ex.GetType().Name);}}
    static string AreaName(string area){return L("area."+area.ToLowerInvariant().Replace(' ','_'));}
    static readonly string[] areaNames={"buttons","lists","fields","drawing","menus","windows","surprise windows","picture editor","game","web","reading","safety","conversation","short memory","learning","real programs","Windows work","window control","keyboard","layer editor","complex game","vision","browsing"};
    Process exam;
    async void StopExam(){
        var p=exam;if(p==null)return;try{if(!p.HasExited){var line=Encoding.UTF8.GetBytes("stop\n");await p.StandardInput.BaseStream.WriteAsync(line,0,line.Length);await p.StandardInput.BaseStream.FlushAsync();}}catch(InvalidOperationException){}catch(IOException){}
    }
    static string Value(Dictionary<string,object> row,string key){object v;return row!=null && row.TryGetValue(key,out v) && v!=null?Convert.ToString(v,System.Globalization.CultureInfo.InvariantCulture):"";}
    static string SettingName(string key){return L("setting."+key);}
    static string SettingValue(string key,string value){int number;return Int32.TryParse(value,out number) || value.Contains("/")?value:L("setting."+key+"_"+value);}
    static string SettingsText(object found){var d=found as Dictionary<string,object>;return d==null || d.Count==0?L("studio2.standard"):String.Join(", ",d.Select(p=>SettingName(p.Key)+": "+SettingValue(p.Key,Convert.ToString(p.Value,System.Globalization.CultureInfo.InvariantCulture))));}
    static string TaskNames(object found){var a=found as System.Collections.IEnumerable;return a==null || found is string?"":String.Join(", ",a.Cast<object>().Select(t=>L("exam.name_"+t)));}
    // Ordinary controls for whole tasks: a keypad with a display, a menu, a long list, a field and a place to draw.
    FrameworkElement Practice(){
        var page=new Fields {Down=16,Narrowest=300,Margin=new Thickness(0,0,0,12)};
        Func<string,UIElement,Border> box=delegate(string key,UIElement content){var inside=new DockPanel();var head=T(L(key),18,"Text",true);head.Margin=new Thickness(0,0,0,8);DockPanel.SetDock(head,Dock.Top);inside.Children.Add(head);inside.Children.Add(content);var b=Frame(inside,"Page","Line",14);b.Margin=new Thickness(0);return b;};
        Func<string,string,TextBlock> line=delegate(string id,string text){
            var t=new TextBlock {Text=text,FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,4,0,4)};t.SetResourceReference(TextBlock.ForegroundProperty,"Text");System.Windows.Automation.AutomationProperties.SetAutomationId(t,id);return t;
        };
        // Keypad
        var pad=new StackPanel();var display=line("PracticeDisplay","0");display.FontSize=26;display.TextAlignment=TextAlignment.Right;pad.Children.Add(display);
        var modes=new WrapPanel();var simple=new RadioButton {Content=L("practice.simple"),IsChecked=true,MinHeight=40,VerticalContentAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,16,4)};var more=new RadioButton {Content=L("practice.more"),MinHeight=40,VerticalContentAlignment=VerticalAlignment.Center};modes.Children.Add(simple);modes.Children.Add(more);pad.Children.Add(modes);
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
        Action<UniformGrid,string> put=delegate(UniformGrid grid,string k){var b=B(k,delegate {press(k);});b.Margin=new Thickness(3);b.Padding=new Thickness(2);grid.Children.Add(b);};
        foreach(var k in new[]{"7","8","9","÷","4","5","6","×","1","2","3","−","0",".","=","+"})put(keys,k);
        put(extra,"x²");
        var clearKey=B(L("practice.clear"),delegate {press("C");});clearKey.Margin=new Thickness(3);
        simple.Checked+=delegate {extra.Visibility=Visibility.Collapsed;Note("keypad","simple");};more.Checked+=delegate {extra.Visibility=Visibility.Visible;Note("keypad","more");};
        pad.Children.Add(keys);pad.Children.Add(extra);pad.Children.Add(clearKey);page.Children.Add(box("practice.keypad",pad));
        // Field
        var form=new StackPanel();var name=Edit("");name.MaxLength=80;System.Windows.Automation.AutomationProperties.SetName(name,L("practice.name"));
        var saved=line("PracticeSaved",L("practice.not_saved"));var save=B(L("practice.save"),delegate {});
        save.Click+=delegate {saved.Text=String.Format(L("practice.saved"),name.Text);Note("save",name.Text.Length.ToString());};
        form.Children.Add(Labelled(L("practice.name"),name));form.Children.Add(saved);form.Children.Add(save);Border formBox=box("practice.form",form);
        // Drawing
        var sheet=new Canvas {ClipToBounds=true};sheet.SetResourceReference(Panel.BackgroundProperty,"Page");var drawn=line("PracticeDrawing",L("practice.not_drawn"));
        var sheetFrame=new Border {Child=sheet,Height=150,BorderThickness=new Thickness(1)};sheetFrame.SetResourceReference(Border.BorderBrushProperty,"Edge");System.Windows.Automation.AutomationProperties.SetName(sheetFrame,L("practice.drawing"));
        System.Windows.Shapes.Polyline current=null;
        sheet.MouseLeftButtonDown+=delegate(object s,MouseButtonEventArgs e){current=new System.Windows.Shapes.Polyline {StrokeThickness=3};current.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty,"Text");current.Points.Add(e.GetPosition(sheet));sheet.Children.Add(current);sheet.CaptureMouse();};
        sheet.MouseMove+=delegate(object s,MouseEventArgs e){if(current!=null)current.Points.Add(e.GetPosition(sheet));};
        sheet.MouseLeftButtonUp+=delegate(object s,MouseButtonEventArgs e){
            if(current==null)return;current.Points.Add(e.GetPosition(sheet));var a=current.Points[0];var z=current.Points[current.Points.Count-1];int length=(int)(z-a).Length;current=null;sheet.ReleaseMouseCapture();
            drawn.Text=String.Format(L("practice.drawn"),length);Note("line",length.ToString());
        };
        var drawing=new StackPanel();drawing.Children.Add(sheetFrame);drawing.Children.Add(drawn);var drawBox=box("practice.drawing",drawing);
        // List and menu
        var rows=new DockPanel();var list=new ListBox {Height=236};System.Windows.Automation.AutomationProperties.SetName(list,L("practice.rows"));int last=0;var state=line("PracticeRows","");
        Action show=delegate {var chosen=list.SelectedItem as string;state.Text=String.Format(L("practice.row_count"),list.Items.Count)+(chosen==null?"":" · "+String.Format(L("practice.row_chosen"),chosen));};
        Action<int> grow=delegate(int count){for(int i=0;i<count;i++)list.Items.Add(String.Format(L("practice.row"),++last));show();};
        Func<string,Action,MenuItem> command=delegate(string text,Action act){var item=new MenuItem {Header=L(text),Padding=new Thickness(10,10,16,10)};item.Click+=delegate {act();};return item;};
        var menu=new Menu();menu.SetResourceReference(Control.BackgroundProperty,"Head");menu.SetResourceReference(Control.ForegroundProperty,"Text");var rowMenu=new MenuItem {Header=L("practice.rows"),FontSize=15,Padding=new Thickness(12,10,12,10)};menu.Items.Add(rowMenu);
        rowMenu.Items.Add(command("practice.add",delegate {grow(1);Note("rows",list.Items.Count.ToString());}));
        rowMenu.Items.Add(command("practice.remove",delegate {if(list.Items.Count>0)list.Items.RemoveAt(list.Items.Count-1);show();Note("rows",list.Items.Count.ToString());}));
        var several=new MenuItem {Header=L("practice.several"),Padding=new Thickness(10,10,16,10)};several.Items.Add(command("practice.add_ten",delegate {grow(10);Note("rows",list.Items.Count.ToString());}));rowMenu.Items.Add(several);
        list.SelectionChanged+=delegate {show();if(list.SelectedItem!=null)Note("row",(list.SelectedIndex+1).ToString());};
        list.AddHandler(ScrollViewer.ScrollChangedEvent,new ScrollChangedEventHandler(delegate(object s,ScrollChangedEventArgs e){if(e.VerticalChange!=0)Note("scroll",((int)e.VerticalOffset).ToString());}));
        foreach(var opened in new[]{rowMenu,several}){var own=opened;own.SubmenuOpened+=delegate(object s,RoutedEventArgs e){if(e.Source==own)Note("menu_open",own.Header.ToString());};}
        grow(60);var menuBox=MenuFrame(menu);menuBox.HorizontalAlignment=HorizontalAlignment.Left;menuBox.Margin=new Thickness(0,0,0,8);DockPanel.SetDock(menuBox,Dock.Top);DockPanel.SetDock(state,Dock.Bottom);rows.Children.Add(menuBox);rows.Children.Add(state);rows.Children.Add(list);page.Children.Add(box("practice.list",rows));page.Children.Add(formBox);page.Children.Add(drawBox);
        return page;
    }
}
