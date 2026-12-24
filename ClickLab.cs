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
// Click calibration: real targets, a visible result for every press, and the press settings that the worker reads before each click.
sealed partial class Yak {
    public sealed class ClickSettings {
        public int hold {get;set;} public int gap {get;set;} public int settle {get;set;} public int speed {get;set;} public bool ring {get;set;}
        public ClickSettings(){hold=50;gap=50;settle=0;speed=100;ring=true;}
    }
    public sealed class ClickReply {public string status {get;set;}}
    sealed class ClickStep {public Func<FrameworkElement> Place;public string Operation;}
    sealed class ClickTarget {public string Key;public TextBlock Result;public Border Row;public readonly List<ClickStep> Steps=new List<ClickStep>();public bool Done;public int Passed,Tried;}
    [System.Runtime.InteropServices.DllImport("user32.dll",EntryPoint="GetAsyncKeyState")] static extern short ClickKeyState(int key);
    string ClickSettingsPath {get {return Path.Combine(home,"click-settings.json");}}
    ClickSettings clickSettings;
    Window clickLab;
    ClickSettings ReadClickSettings(){
        if(clickSettings!=null)return clickSettings;
        try{if(File.Exists(ClickSettingsPath))clickSettings=json.Deserialize<ClickSettings>(File.ReadAllText(ClickSettingsPath));}catch(Exception ex){HostLog(ex.GetType().Name);}
        return clickSettings=clickSettings??new ClickSettings();
    }
    void SaveClickSettings(){
        try{Directory.CreateDirectory(home);File.WriteAllText(ClickSettingsPath,json.Serialize(clickSettings));}catch(Exception){status.Text=L("ui.cannot_save_preferences");}
    }
    void ShowClickLab(){
        if(clickLab!=null){clickLab.Activate();return;}
        var saved=ReadClickSettings();var targets=new List<ClickTarget>();
        var win=new Window {Title=L("clicks.title"),Width=980,Height=Math.Min(700,SystemParameters.WorkArea.Height-24),MinWidth=860,MinHeight=520,WindowStartupLocation=WindowStartupLocation.CenterScreen,Background=Ink("#F5FAFD"),FontFamily=new FontFamily("Segoe UI"),FontSize=14,Topmost=true};
        clickLab=win;
        var page=new DockPanel {Margin=new Thickness(20)};win.Content=page;
        var intro=Copy("clicks.help",14,"#40545C");DockPanel.SetDock(intro,Dock.Top);page.Children.Add(intro);
        var bottom=new StackPanel {Margin=new Thickness(0,12,0,0)};DockPanel.SetDock(bottom,Dock.Bottom);page.Children.Add(bottom);
        var report=new TextBlock {Text=L("clicks.ready"),FontSize=15,FontWeight=FontWeights.SemiBold,Foreground=Ink("#173B40"),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(2,0,0,8)};
        System.Windows.Automation.AutomationProperties.SetLiveSetting(report,System.Windows.Automation.AutomationLiveSetting.Polite);
        bottom.Children.Add(report);var actions=Row();bottom.Children.Add(actions);
        var columns=new Grid();columns.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(1,GridUnitType.Star)});columns.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(300)});page.Children.Add(columns);
        var list=new StackPanel();var scroll=new ScrollViewer {Content=list,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Margin=new Thickness(0,6,16,0)};columns.Children.Add(scroll);

        // Every press is timed for the whole window, so that a press which reaches no control is visible as well.
        var clock=Stopwatch.StartNew();double downAt=0,held=0;
        Action pressed=delegate {downAt=clock.Elapsed.TotalMilliseconds;};
        Action released=delegate {held=clock.Elapsed.TotalMilliseconds-downAt;};
        Action<UIElement> watch=delegate(UIElement part){
            part.AddHandler(UIElement.PreviewMouseDownEvent,new MouseButtonEventHandler(delegate {pressed();}),true);
            part.AddHandler(UIElement.PreviewMouseUpEvent,new MouseButtonEventHandler(delegate {released();}),true);
        };
        watch(win);
        Action<string> group=delegate(string key){list.Children.Add(new TextBlock {Text=L(key),FontSize=15,FontWeight=FontWeights.SemiBold,Foreground=Ink("#086B67"),Margin=new Thickness(2,list.Children.Count==0?0:14,0,4)});};
        Action<ClickTarget> clear=delegate(ClickTarget t){t.Done=false;t.Result.Text=L("clicks.waiting");t.Result.Foreground=Ink("#7A8B92");t.Row.Background=Brushes.White;};
        Action<ClickTarget> registered=delegate(ClickTarget t){
            // A click is raised before the release has been timed, therefore the result is written a moment later.
            win.Dispatcher.BeginInvoke(DispatcherPriority.Background,new Action(delegate {
                t.Done=true;t.Result.Text=String.Format(L("clicks.registered"),(int)Math.Round(Math.Max(0,held)));t.Result.Foreground=Ink("#0B7A3B");t.Row.Background=Ink("#E9F8EE");}));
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
        var small=new Button {Width=16,Height=16,ToolTip=L("clicks.small")};var smallRow=target("clicks.small",small);small.Click+=delegate {registered(smallRow);};step(smallRow,"click",delegate {return small;});
        var twice=button("clicks.press_twice");var twiceRow=target("clicks.double",twice);twice.MouseDoubleClick+=delegate {registered(twiceRow);};step(twiceRow,"double",delegate {return twice;});
        var check=new CheckBox {Content=L("clicks.mark")};var checkRow=target("clicks.checkbox",check);check.Click+=delegate {registered(checkRow);};step(checkRow,"click",delegate {return check;});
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
        watch(confirm);opener.Click+=delegate {popup.IsOpen=!popup.IsOpen;};
        var popupRow=target("clicks.popup",opener);confirm.Click+=delegate {popup.IsOpen=false;registered(popupRow);};step(popupRow,"click",delegate {return opener;});step(popupRow,"click",delegate {return confirm;});

        // Settings
        var side=new StackPanel();var sideFrame=new Border {Background=Brushes.White,BorderBrush=Ink("#D5E2E8"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(10),Padding=new Thickness(16),VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(0,6,0,0),
            Child=new ScrollViewer {Content=side,VerticalScrollBarVisibility=ScrollBarVisibility.Auto}};
        Grid.SetColumn(sideFrame,1);columns.Children.Add(sideFrame);
        side.Children.Add(new TextBlock {Text=L("clicks.settings"),FontSize=15,FontWeight=FontWeights.SemiBold,Foreground=Ink("#086B67"),Margin=new Thickness(0,0,0,8)});
        var loadSettings=new List<Action>();bool filling=false;
        Action<string,string,int,int,int,Func<int>,Action<int>> slider=delegate(string key,string help,int low,int high,int tick,Func<int> get,Action<int> put){
            var caption=new TextBlock {FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,6,0,0)};
            var bar1=new Slider {Minimum=low,Maximum=high,TickFrequency=tick,IsSnapToTickEnabled=true,SmallChange=tick,LargeChange=tick*5,ToolTip=L(help)};
            System.Windows.Automation.AutomationProperties.SetName(bar1,String.Format(L(key),""));
            var note=new TextBlock {Text=L(help),FontSize=12,Foreground=Ink("#7A8B92"),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,6)};
            Action show=delegate {caption.Text=String.Format(L(key),(int)bar1.Value);};
            bar1.ValueChanged+=delegate {show();if(!filling){put((int)bar1.Value);SaveClickSettings();}};
            loadSettings.Add(delegate {bar1.Value=get();show();});
            side.Children.Add(caption);side.Children.Add(bar1);side.Children.Add(note);
        };
        slider("clicks.hold","clicks.hold_help",10,300,5,delegate {return clickSettings.hold;},delegate(int v){clickSettings.hold=v;});
        slider("clicks.gap","clicks.gap_help",20,250,5,delegate {return clickSettings.gap;},delegate(int v){clickSettings.gap=v;});
        slider("clicks.settle","clicks.settle_help",0,500,10,delegate {return clickSettings.settle;},delegate(int v){clickSettings.settle=v;});
        slider("clicks.speed","clicks.speed_help",30,300,10,delegate {return clickSettings.speed;},delegate(int v){clickSettings.speed=v;});
        var ring=Option("clicks.ring");ring.Click+=delegate {clickSettings.ring=ring.IsChecked==true;SaveClickSettings();};side.Children.Add(ring);loadSettings.Add(delegate {ring.IsChecked=clickSettings.ring;});
        Action fill=delegate {filling=true;foreach(var load in loadSettings)load();filling=false;};fill();

        // Yak presses the targets with the same input as in a real task.
        Process hand=null;bool running=false,stop=false;Button all=null,best=null,reset=null,defaults=null,halt=null;
        Action<bool> busy=delegate(bool on){running=on;all.IsEnabled=best.IsEnabled=reset.IsEnabled=defaults.IsEnabled=!on;halt.IsEnabled=on;sideFrame.IsEnabled=!on;};
        Action closeHand=delegate {var p=hand;hand=null;if(p!=null)try{p.StandardInput.Close();if(!p.WaitForExit(1500))p.Kill();p.Dispose();}catch(Exception){}};
        Func<object,Task<string>> ask=async delegate(object payload){
            await Write(hand,payload);
            while(true){
                var line=hand.StandardOutput.ReadLineAsync();
                if(await Task.WhenAny(line,Task.Delay(15000))!=line)return "timeout";
                var raw=await line;if(raw==null)return "ended";
                var ev=json.Deserialize<Event>(raw);
                if(ev.kind=="mouse"){ShowActionRing();continue;}
                if(ev.kind=="clickTest")return json.Deserialize<ClickReply>(ev.text).status??"";
                if(ev.kind=="error" || ev.kind=="blocked" || ev.kind=="providerError")return "ended";
            }
        };
        Func<Task<bool>> begin=async delegate {
            if(!File.Exists(PythonPath()))return false;
            var start=new ProcessStartInfo(PythonPath(),"-I -B -u worker.py"){WorkingDirectory=AppDomain.CurrentDomain.BaseDirectory,UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,StandardOutputEncoding=Encoding.UTF8};
            start.EnvironmentVariables.Remove(DeveloperModeEnv);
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
            if(child!=null){report.Text=L("clicks.busy");return;}
            stop=false;busy(true);
            try{
                win.Activate();report.Text=L("clicks.starting");
                if(!await begin())report.Text=L("clicks.failed");else await work();
            }catch(Exception ex){HostLog(ex.GetType().Name);report.Text=L("clicks.failed");}
            finally{closeHand();if(clickLab==win)busy(false);}
        };
        all=Add(actions,L("clicks.test"),async delegate {await guarded(async delegate {
            int good=0,done=0;foreach(var t in targets)clear(t);
            foreach(var t in targets){if(stop)break;report.Text=String.Format(L("clicks.testing"),done+1,targets.Count);var answer=await run(t,clickSettings.hold);if(answer=="ended"||answer=="timeout"){report.Text=L("clicks.failed");return;}if(stop)break;done++;if(answer=="ok")good++;}
            report.Text=stop?L("clicks.stopped"):String.Format(L("clicks.result"),good,targets.Count);
            HostLog("click_test_"+good+"_of_"+done);
        });});
        best=Add(actions,L("clicks.find"),async delegate {await guarded(async delegate {
            // The shortest press that every target notices in all rounds. Longer presses can mean something else in some programs.
            var values=new[]{10,30,50,80,120};int found=0;
            foreach(var hold in values){
                bool clean=true;
                for(int round=0;round<3 && clean && !stop;round++)foreach(var t in targets){
                    if(stop)break;report.Text=String.Format(L("clicks.trying"),hold,round+1);
                    var answer=await run(t,hold);
                    if(answer=="ended"||answer=="timeout"){report.Text=L("clicks.failed");return;}
                    if(answer!="ok"){clean=false;break;}
                }
                if(stop)break;
                if(clean){found=hold;break;}
            }
            if(stop){report.Text=L("clicks.stopped");return;}
            if(found==0){report.Text=L("clicks.none");return;}
            // Some distance to the limit, because other programs may be a little slower than this window.
            clickSettings.hold=Math.Min(300,Math.Max(found+20,50));SaveClickSettings();fill();
            report.Text=String.Format(L("clicks.found"),found,clickSettings.hold);HostLog("click_hold_"+found);
        });});
        halt=Add(actions,L("clicks.stop"),delegate {stop=true;});
        reset=Add(actions,L("clicks.reset"),delegate {foreach(var t in targets)clear(t);popup.IsOpen=false;check.IsChecked=false;report.Text=L("clicks.ready");});
        defaults=Add(actions,L("clicks.defaults"),delegate {clickSettings=new ClickSettings();SaveClickSettings();fill();report.Text=L("clicks.defaults_done");});
        foreach(Button b in actions.Children){b.Padding=new Thickness(14,8,14,8);b.Margin=new Thickness(0,0,8,0);}
        reset.Background=defaults.Background=halt.Background=Ink("#5B7480");
        busy(false);
        win.PreviewKeyDown+=delegate(object sender,KeyEventArgs e){if(e.Key==Key.Escape && running){stop=true;e.Handled=true;}};
        win.Closed+=delegate {stop=true;poll.Stop();popup.IsOpen=false;closeHand();clickLab=null;};
        win.Show();
    }
}
