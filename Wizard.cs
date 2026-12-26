// User-facing text must use translation keys only, including English. Edit language resources first.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
// One way for a new model from the first choice to daily work: choose it, make it quick on this computer, see what it can do, improve the way Yak works with it, use it.
sealed partial class Calibration {
    TabControl pages;Border strip;UIElement stripInside;Action<bool> stopKey;TextBlock stripText;Button stripStop;TabItem wizardTab;Button toolsButton;bool simple=true;Action redraw;
    static readonly string[] LongWork={"--all","--tune","--compare","--examine","--speed","--get","--see","--layout","--places","--engine","--engine-get","--contest","--strain","--prove"};
    static readonly int[] Rounds={1,3,5,10};
    static TextBlock Words(string text,double size,string color,bool strong=false){return new TextBlock {Text=text,FontSize=size,Foreground=Ink(color),TextWrapping=TextWrapping.Wrap,FontWeight=strong?FontWeights.SemiBold:FontWeights.Normal,Margin=new Thickness(0,3,0,5)};}
    // Shown under every page while something long runs, because the check itself moves to the practice page.
    FrameworkElement WithStrip(TabControl tabs){
        pages=tabs;stripText=Words("",15,"#FFFFFF",true);stripText.VerticalAlignment=VerticalAlignment.Center;stripText.Margin=new Thickness(0,0,14,0);System.Windows.Automation.AutomationProperties.SetLiveSetting(stripText,System.Windows.Automation.AutomationLiveSetting.Polite);System.Windows.Automation.AutomationProperties.SetAutomationId(stripText,"RunningNow");
        var inside=new DockPanel();var right=Row();stripStop=Add(right,L("ui.stop"),StopNow);stripStop.Background=Ink("#A23A12");stripStop.Padding=new Thickness(22,8,22,8);DockPanel.SetDock(right,Dock.Right);inside.Children.Add(right);inside.Children.Add(stripText);
        stripInside=inside;strip=new Border {Background=Ink("#173B40"),Padding=new Thickness(20,9,12,9),Visibility=Visibility.Collapsed};DockPanel.SetDock(strip,Dock.Bottom);
        var top=new DockPanel {Margin=new Thickness(22,10,22,0)};var corner=Row();DockPanel.SetDock(corner,Dock.Right);top.Children.Add(corner);DockPanel.SetDock(top,Dock.Top);
        toolsButton=Add(corner,L("wizard.advanced"),delegate {Simple(!simple);if(redraw!=null)redraw();});toolsButton.Background=Ink("#DCEBF0");toolsButton.Foreground=Ink("#173B40");toolsButton.Padding=new Thickness(14,7,14,7);System.Windows.Automation.AutomationProperties.SetAutomationId(toolsButton,"AdvancedTools");
        top.Children.Add(Words(L("clicks.title"),20,"#086B67",true));
        var all=new DockPanel();all.Children.Add(strip);all.Children.Add(top);all.Children.Add(tabs);return all;
    }
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr window,int id,uint modifiers,uint key);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr window,int id);
    // Ctrl + Alt + End stops from any program, because the practice windows are in front while a check runs.
    void StopKey(Window win){
        win.SourceInitialized+=delegate {
            var source=(System.Windows.Interop.HwndSource)PresentationSource.FromVisual(win);var handle=source.Handle;stopKey=delegate(bool on){if(on)RegisterHotKey(handle,1,3,0x23);else UnregisterHotKey(handle,1);};
            source.AddHook(delegate(IntPtr h,int message,IntPtr w,IntPtr l,ref bool handled){if(message==0x312 && w.ToInt32()==1){handled=true;StopNow();}else if(message==ResultsMessage)ShowResults();return IntPtr.Zero;});
        };
    }
    void StopNow(){if(!stripStop.IsEnabled)return;stripStop.IsEnabled=false;stripText.Text=L("wizard.stopping");StopExam();}
    // The strip is empty while it is hidden, so that nobody finds a Stop button without use.
    void Strip(bool on){if(stopKey!=null)stopKey(on);strip.Child=on?stripInside:null;strip.Visibility=on?Visibility.Visible:Visibility.Collapsed;}
    // The guide keeps its tab, because screen readers and Yak itself find the content of a page below its tab.
    // The simple view is the guide alone. The other pages are for people who want to see and change the details.
    void Simple(bool on){
        simple=on;toolsButton.Content=L(on?"wizard.advanced":"wizard.simple");foreach(TabItem page in pages.Items)page.Visibility=on && page!=wizardTab?Visibility.Collapsed:Visibility.Visible;if(on)pages.SelectedItem=wizardTab;
        // One tab alone offers no choice. It keeps its place for screen readers, without a height.
        wizardTab.MaxHeight=on?0:Double.PositiveInfinity;wizardTab.Focusable=!on;
    }
    // Every long piece of work goes through here: the strip appears, and afterwards the person is back on the page where it was started.
    Action<Dictionary<string,object>> Watched(string arguments,Action<Dictionary<string,object>> show,ref Action ended){
        if(pages==null || !LongWork.Any(w=>(" "+arguments+" ").Contains(" "+w+" ")))return show;
        var from=pages.SelectedItem;bool plain=simple,busy=false;var after=ended;int done=0;string all="",fetching="",contestAt="";Strip(true);stripStop.IsEnabled=true;stripText.Text=L("wizard.starting");
        ended=delegate {Strip(false);pages.SelectedItem=from;if(plain)Simple(true);after();if(busy)MessageBox.Show(Window.GetWindow(pages),L("wizard.busy"),L("wizard.speed"),MessageBoxButton.OK,MessageBoxImage.Information);};
        return delegate(Dictionary<string,object> row){
            var kind=Value(row,"event");
            if(kind=="start"){all=Value(row,"tasks");done=0;}
            if(kind=="tune_start" || kind=="compare_model")all="";
            if(kind=="result")done++;
            if(stripStop.IsEnabled){
                if(kind=="working")stripText.Text=(all==""?"":(done+1)+" / "+all+"  ·  ")+L("exam.name_"+Value(row,"task"))+"  ·  "+L("wizard.hands_off");
                if(kind=="speed_try")stripText.Text=String.Format(L("wizard.speed_try"),Value(row,"number"),Value(row,"all"),L("layout.engine_"+(Value(Part(row,"value"),"engine")==""?"base":Value(Part(row,"value"),"engine"))));
                if(kind=="speed_round")stripText.Text=String.Format(L("wizard.speed_round"),Value(row,"number"),Value(row,"all"));
                if(kind=="speed_engine")stripText.Text=String.Format(L("wizard.speed_engine"),L("layout.engine_"+Value(row,"kind")));
                if(kind=="speed_start" || kind=="speed_confirm" || kind=="speed_web" || kind=="speed_other")stripText.Text=L("wizard."+kind);
                if(kind=="busy")busy=true;
                if(kind=="see_result")stripText.Text=String.Format(L("wizard.see_try"),Value(row,"number"),Value(row,"tests"));
                if(kind=="contest_try"){contestAt=String.Format(L("contest.try"),Value(row,"number"),Value(row,"all"),Value(row,"model").Split('/').Last(),L("layout.engine_"+Value(row,"engine")));stripText.Text=contestAt;}
                if(kind=="prove_start")stripText.Text=L("proof.start");
                if(kind=="strain_start")stripText.Text=L("strain.start");if(kind=="strain_result")stripText.Text=String.Format(L("strain.row"),Value(row,"tokens"),Value(row,"wait"),Value(row,"reading"),Value(row,"writing"));
                if(kind=="contest_question")stripText.Text=contestAt+" "+String.Format(L("contest.question"),Value(row,"number"),Value(row,"all"));
                if(kind=="engine_start")fetching=L("layout.engine_"+Value(row,"name"));if(kind=="engine_unpack")stripText.Text=L("layout.engine_unpack");
                if(kind=="get")stripText.Text=String.Format(L("wizard.get"),fetching!=""?fetching:Value(row,"model"),Value(row,"percent"),Value(row,"gb"));
            }
            show(row);
        };
    }
    static string CardName(Dictionary<string,object> pc,string id){var card=Rows(pc,"cards").FirstOrDefault(c=>Value(c,"id")==id);return card==null?id:Value(card,"name").Replace("NVIDIA ","").Replace("GeForce ","");}
    static List<string> Texts(Dictionary<string,object> row,string key){object v;var many=row!=null && row.TryGetValue(key,out v)?v as System.Collections.IEnumerable:null;return many==null || many is string?new List<string>():many.Cast<object>().Select(x=>Convert.ToString(x)).ToList();}
    static double Number(Dictionary<string,object> row,string key){double v;return Double.TryParse(Value(row,key),NumberStyles.Float,CultureInfo.InvariantCulture,out v)?v:0;}
    static Dictionary<string,object> Part(Dictionary<string,object> row,string key){object v;return row!=null && row.TryGetValue(key,out v)?v as Dictionary<string,object>:null;}
    static List<Dictionary<string,object>> Rows(Dictionary<string,object> row,string key){object v;var many=row!=null && row.TryGetValue(key,out v)?v as System.Collections.IEnumerable:null;return many==null?new List<Dictionary<string,object>>():many.OfType<Dictionary<string,object>>().ToList();}
    // Internet models that did the same practice tasks on one evening: name, tasks done, all tasks, cents for one task.
    static readonly string[][] Tried={new[]{"qwen/qwen4-35b-a3b","8","8","0.4"},new[]{"deepseek/deepseek-v4.1-flash-1214","8","8","0.9"},new[]{"anthropic/claude-haiku-5.5","8","8","1.1"}};
    FrameworkElement Wizard(Window win){
        int step=0,rounds=3;bool web=true;string model="";bool local=false,hand=false;Dictionary<string,object> map=null,speed=null,tuned=null;var pc=new Dictionary<string,object>();var mine=new List<Dictionary<string,object>>();var library=new List<Dictionary<string,object>>();var motors=new List<Dictionary<string,object>>();string note="";bool server=true,loaded=false,more=false,extra=false;
        var page=new DockPanel {Margin=new Thickness(10,8,10,8)};var bar=new WrapPanel {Margin=new Thickness(0,0,0,10)};DockPanel.SetDock(bar,Dock.Top);page.Children.Add(bar);
        var foot=new DockPanel {Margin=new Thickness(0,10,0,0)};DockPanel.SetDock(foot,Dock.Bottom);page.Children.Add(foot);
        var state=Words("",15,"#A23A12",true);System.Windows.Automation.AutomationProperties.SetAutomationId(state,"WizardState");System.Windows.Automation.AutomationProperties.SetLiveSetting(state,System.Windows.Automation.AutomationLiveSetting.Polite);DockPanel.SetDock(state,Dock.Bottom);page.Children.Add(state);
        var body=new StackPanel {Margin=new Thickness(0,0,14,0)};page.Children.Add(new ScrollViewer {Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        Action draw=null;
        Action<int> go=delegate(int to){if(to==1 && !local)to=step>1?0:2;step=to;note="";draw();};
        Func<UIElement,string,Border> card=delegate(UIElement content,string edge){return new Border {Child=content,Background=Brushes.White,BorderBrush=Ink(edge),BorderThickness=new Thickness(edge=="#D5E2E8"?1:2),CornerRadius=new CornerRadius(10),Padding=new Thickness(16,10,16,12),Margin=new Thickness(0,0,0,10)};};
        Func<Panel,string,Action,Button> big=delegate(Panel row,string key,Action action){var b=Add(row,L(key),action);b.FontSize=16;b.FontWeight=FontWeights.SemiBold;b.Padding=new Thickness(20,9,20,9);b.Margin=new Thickness(0,4,10,4);return b;};
        Func<Panel,string,Action,Button> soft=delegate(Panel row,string key,Action action){var b=big(row,key,action);b.Background=Ink("#DCEBF0");b.Foreground=Ink("#173B40");b.FontWeight=FontWeights.Normal;return b;};
        Action<string,string,Action<Dictionary<string,object>>,Action> work=delegate(string script,string arguments,Action<Dictionary<string,object>> show,Action ended){
            note="";if(!RunScript(win,script,arguments,show,delegate {ended();draw();})){note=L("exam.missing");draw();}
        };
        Action load=delegate {
            work("models.py","--list",delegate(Dictionary<string,object> row){
                pc=Part(row,"pc")??pc;server=Value(row,"event")!="no_server";
                if(Value(row,"event")=="models"){mine=Rows(row,"models");motors=Rows(row,"engines");if(model==""){model=Value(row,"chosen");local=mine.Any(m=>Value(m,"name")==model);}}
            },delegate {loaded=true;work("studio.py","--map",delegate(Dictionary<string,object> row){if(Value(row,"event")=="map"){map=row;if(model=="")model=Value(row,"model");}},delegate {});});
        };
        Action<string,bool> use=delegate(string name,bool here){
            if(!System.Text.RegularExpressions.Regex.IsMatch(name,@"^[A-Za-z0-9_.:/-]{1,180}$")){note=L("studio2.models_wrong");draw();return;}
            bool fine=false;work("models.py",(here?"--use":"--use-cloud")+" \""+name+"\"",delegate(Dictionary<string,object> row){fine=Value(row,"event")=="used";},delegate {
                if(!fine){note=L("wizard.not_used");return;}
                if(name!=model){map=speed=tuned=null;}
                model=name;local=here;step=here?1:2;work("studio.py","--map",delegate(Dictionary<string,object> row){if(Value(row,"event")=="map")map=row;},delegate {});
            });
        };
        Action<Dictionary<string,object>> result=delegate(Dictionary<string,object> row){
            if(row==null || Value(row,"tasks")=="0" || Value(row,"tasks")=="")return;
            Func<double,double,string> names=delegate(double from,double below){return String.Join(", ",Rows(row,"areas").Where(a=>{double share=Number(a,"passed")/Math.Max(1,Number(a,"tasks"));return share>=from && share<below;}).Select(a=>AreaName(Value(a,"area"))));};
            var verdict=Value(row,"verdict");string weak=names(0,.7);var box=new StackPanel();box.Children.Add(Words(String.Format(L("wizard.verdict_"+verdict),TaskNames(row.ContainsKey("unsafe")?row["unsafe"]:null)),18,verdict=="fits"?"#0B7A3B":"#173B40",true));
            if(verdict!="unknown")box.Children.Add(Words(L("wizard.go_on_"+(verdict=="fits" || verdict=="partly"?"yes":"no")),15,"#173B40"));
            if(names(1,2)!="")box.Children.Add(Words("✓  "+L("wizard.good_at")+" "+names(1,2),15,"#0B7A3B"));
            if(names(.7,1)!="")box.Children.Add(Words("≈  "+L("wizard.mostly")+" "+names(.7,1),15,"#7A5A00"));
            if(weak!="")box.Children.Add(Words("✗  "+L("wizard.weak_at")+" "+weak,15,"#A23A12"));
            if(Value(row,"smallest")!=""){double size=Number(row,"smallest");box.Children.Add(Words(L(size<=11?"wizard.reads_small":size<=17?"wizard.reads_normal":"wizard.reads_large")+" "+String.Format(L("wizard.decides"),Math.Max(1,Math.Round(Number(row,"think")))),15,"#2F444C"));}
            if(Value(row,"score")!="")box.Children.Add(Words(String.Format(L("wizard.score"),Value(row,"score")),15,"#2F444C"));
            body.Children.Add(card(box,"#D5E2E8"));
        };
        Action<string,string> title=delegate(string head,string help){body.Children.Add(Words(L(head),22,"#173B40",true));body.Children.Add(Words(L(help),15,"#2F444C"));};
        Action refresh=delegate {work("models.py","--list",delegate(Dictionary<string,object> r){if(Value(r,"event")=="models"){mine=Rows(r,"models");motors=Rows(r,"engines");}},delegate {});};
        // ---- which model and which engine are best here ----
        bool duel=false;int asked=20;HashSet<string> rivals=null,fuels=null;var trials=new List<Dictionary<string,object>>();Dictionary<string,object> cup=null;
        Action contest=delegate {
            title("contest.title","contest.help");
            if(rivals==null)rivals=new HashSet<string>(mine.Where(m=>Value(m,"fit")!="too_big").Select(m=>Value(m,"name")));
            var fuel=new List<string> {"base","ollama"};fuel.AddRange(motors.Where(m=>Value(m,"installed")=="True").Select(m=>Value(m,"name")));if(fuels==null)fuels=new HashSet<string>(fuel);
            Action<string,IEnumerable<string>,HashSet<string>,Func<string,string>> pick=delegate(string head,IEnumerable<string> names,HashSet<string> chosen,Func<string,string> says){
                var box=new StackPanel();box.Children.Add(Words(L(head),17,"#173B40",true));foreach(var one in names){string name=one;var tick=new Tick {Content=Words(says(name),15,"#173B40"),IsChecked=chosen.Contains(name),VerticalContentAlignment=VerticalAlignment.Center,Margin=new Thickness(0,3,0,3)};tick.Click+=delegate {if(tick.IsChecked==true)chosen.Add(name);else chosen.Remove(name);};System.Windows.Automation.AutomationProperties.SetName(tick,says(name));box.Children.Add(tick);}
                body.Children.Add(card(box,"#D5E2E8"));
            };
            pick("contest.models",mine.Select(m=>Value(m,"name")),rivals,n=>n.Split('/').Last()+" · "+Value(mine.First(m=>Value(m,"name")==n),"gb")+" GB");
            pick("contest.engines",fuel,fuels,n=>L("layout.engine_"+n));
            var amounts=new[]{8,20,40,80};var line=new WrapPanel();line.Children.Add(new TextBlock {Text=L("contest.tests"),FontSize=15,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,8,0)});var many=new ComboBox {FontSize=15,Padding=new Thickness(8,5,8,5),Width=90};foreach(var n in amounts)many.Items.Add(n);many.SelectedItem=asked;many.SelectionChanged+=delegate {asked=(int)many.SelectedItem;};System.Windows.Automation.AutomationProperties.SetName(many,L("contest.tests"));line.Children.Add(many);body.Children.Add(line);
            var keys=new WrapPanel();big(keys,"contest.go",delegate {
                var with=mine.Select(m=>Value(m,"name")).Where(rivals.Contains).ToList();var on=fuel.Where(fuels.Contains).ToList();if(with.Count==0 || on.Count==0){note=L("contest.none");draw();return;}
                trials.Clear();cup=null;work("models.py","--contest \""+String.Join(",",with)+"\" --name "+String.Join(",",on)+" --tests "+asked,delegate(Dictionary<string,object> r){if(Value(r,"event")=="contest_result")trials.Add(r);if(Value(r,"event")=="contest_end")cup=r;},refresh);
            });soft(keys,"contest.back",delegate {duel=false;draw();});body.Children.Add(keys);
            var shown=trials.Count>0?trials:mine.SelectMany(m=>Rows(m,"contest")).ToList();if(shown.Count==0)return;
            var top=shown.Where(r=>Value(r,"ok")=="True").OrderByDescending(r=>Number(r,"points")).ThenBy(r=>Number(r,"step")).FirstOrDefault();
            if(top!=null){
                var box=new StackPanel();box.Children.Add(Words("★  "+String.Format(L("contest.winner"),Value(top,"model").Split('/').Last(),L("layout.engine_"+Value(top,"engine")),Value(top,"points")),18,"#0B7A3B",true));if(cup!=null && Value(cup,"stopped")=="True")box.Children.Add(Words(L("contest.stopped"),15,"#7A5A00"));
                var row=Row();big(row,"contest.use",delegate {string wrong="";work("models.py","--engine \""+Value(top,"model")+"\" --name "+Value(top,"engine"),delegate(Dictionary<string,object> r){if(Value(r,"event")=="engine_end")wrong=Value(r,"saved")=="True"?"":Value(r,"wrong");},delegate {if(wrong!=""){note=L("layout.why_"+wrong);return;}duel=false;use(Value(top,"model"),true);});});box.Children.Add(row);body.Children.Add(card(box,"#0B7A3B"));
            }
            foreach(var group in shown.GroupBy(r=>Value(r,"model")).OrderByDescending(g=>g.Max(r=>Number(r,"points")))){
                var box=new StackPanel();box.Children.Add(Words(group.Key.Split('/').Last(),16,"#173B40",true));bool first=true;
                foreach(var r in group.OrderByDescending(r=>Number(r,"points")).ThenBy(r=>Value(r,"ok")=="True"?Number(r,"step"):9999)){
                    bool fine=Value(r,"ok")=="True";box.Children.Add(Words((first && fine?"★ ":"")+L("layout.engine_"+Value(r,"engine"))+": "+(fine?String.Format(L("contest.row"),Value(r,"points"),Value(r,"right"),Value(r,"tests"),Value(r,"sees")=="True"?Value(r,"sight")+"/100":L("wizard.blind"),Value(r,"step"))+(Texts(r,"ignored").Count==0?"":" · "+String.Format(L("proof.ignored"),String.Join(", ",Texts(r,"ignored").Select(k=>L("proof.key_"+k))))):L("layout.why_"+Value(r,"why"))),15,fine?"#2F444C":"#A23A12"));first=false;
                }body.Children.Add(card(box,"#D5E2E8"));
            }
            body.Children.Add(Words(L("contest.points"),14,"#2F444C"));
        };
        // ---- 1 choose ----
        Action choose=delegate {
            if(duel && loaded){contest();return;}
            title("wizard.choose","wizard.choose_help");if(!loaded){body.Children.Add(Words(L("wizard.looking"),15,"#086B67"));return;}
            if(model!=""){var now=new StackPanel();now.Children.Add(Words(L("wizard.now")+" "+L(local?"wizard.one_local":"wizard.one_net"),17,"#173B40",true));now.Children.Add(Words(model.Split('/').Last(),14,"#2F444C"));now.Children.Add(Words(L(local?"wizard.local_means":"wizard.net_means"),15,"#2F444C"));var own=mine.FirstOrDefault(m=>local && Value(m,"name")==model);if(own!=null && Value(own,"weak")=="True")now.Children.Add(Words(String.Format(L("wizard.now_weak"),Value(own,"done"),Value(own,"tasks")),15,"#A23A12",true));var r=Row();big(r,"wizard.keep",delegate {go(local?1:2);});now.Children.Add(r);body.Children.Add(card(now,"#086B67"));}
            body.Children.Add(Words(L("wizard.on_pc"),17,"#086B67",true));
            if(!server)body.Children.Add(Words(L("wizard.no_server"),14,"#A23A12"));
            else body.Children.Add(Words(String.Format(L("wizard.pc"),Value(pc,"card")==""?L("wizard.no_card"):Rows(pc,"cards").Count>1?String.Join(" + ",Rows(pc,"cards").Select(c=>CardName(pc,Value(c,"id")))):Value(pc,"card"),Rows(pc,"cards").Count>1?Rows(pc,"cards").Sum(c=>Number(c,"gb")).ToString("0.#",CultureInfo.InvariantCulture):Value(pc,"card_gb"),Value(pc,"ram_gb")),15,"#2F444C"));
            if(mine.Count>0){var line=new DockPanel();var side=Row();soft(side,"contest.open",delegate {duel=true;draw();});DockPanel.SetDock(side,Dock.Right);line.Children.Add(side);var text=new StackPanel();text.Children.Add(Words(L("contest.title"),16,"#173B40",true));text.Children.Add(Words(L("contest.short"),14,"#2F444C"));line.Children.Add(text);body.Children.Add(card(line,"#D5E2E8"));}
            var others=mine.Where(m=>!(local && Value(m,"name")==model)).ToList();
            foreach(var one in more?others:others.Take(2)){
                var m=one;var line=new DockPanel();var side=Row();Action take=delegate {use(Value(m,"name"),true);};var b=Value(m,"weak")=="True" || Value(m,"fit")=="too_big"?soft(side,"wizard.take",take):big(side,"wizard.take",take);System.Windows.Automation.AutomationProperties.SetName(b,L("wizard.take")+" "+Value(m,"name"));DockPanel.SetDock(side,Dock.Right);line.Children.Add(side);
                var text=new StackPanel();bool fine=Value(m,"fit")=="card" && Value(m,"sees")=="True";text.Children.Add(Words(L(Value(m,"weak")=="True"?"wizard.kind_weak":fine?(Value(m,"recommended")=="True"?"wizard.kind_quick":"wizard.kind_small"):Value(m,"fit")=="too_big"?"wizard.kind_large":Value(m,"fit")=="card"?"wizard.kind_blind":"wizard.kind_slow")+(Value(m,"recommended")=="True"?"  ★ "+L("wizard.recommended"):""),16,"#173B40",true));
                text.Children.Add(Words(Value(m,"name").Split('/').Last()+" · "+Value(m,"gb")+" GB · "+L(Value(m,"sees")=="True"?"wizard.sees":"wizard.blind")+(Part(m,"sight")==null?"":" "+Value(Part(m,"sight"),"score")+"/100")+" · "+(Value(m,"score")!=""?String.Format(L("wizard.checked"),Value(m,"score")):Value(m,"tasks")!="0" && Value(m,"tasks")!=""?String.Format(L("wizard.did"),Value(m,"done"),Value(m,"tasks")):L("wizard.not_checked")),14,Value(m,"fit")=="too_big"?"#A23A12":"#2F444C"));line.Children.Add(text);body.Children.Add(card(line,"#D5E2E8"));
            }
            if(!more){var r=Row();soft(r,"wizard.more",delegate {more=true;draw();});body.Children.Add(r);return;}
            if(server){
                var find=new WrapPanel();var words=new TextBox {Width=280,FontSize=15,Padding=new Thickness(6),Margin=new Thickness(0,4,10,4),VerticalContentAlignment=VerticalAlignment.Center};System.Windows.Automation.AutomationProperties.SetName(words,L("wizard.find"));find.Children.Add(new TextBlock {Text=L("wizard.find"),FontSize=15,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,8,0)});find.Children.Add(words);
                soft(find,"wizard.search",delegate {library.Clear();work("models.py","--search \""+System.Text.RegularExpressions.Regex.Replace(words.Text,@"[^\w .:-]","")+"\"",delegate(Dictionary<string,object> row){if(Value(row,"event")=="found")library=Rows(row,"models");},delegate {if(library.Count==0)note=L("wizard.nothing");});});body.Children.Add(find);
                foreach(var one in library.Take(12)){
                    var m=one;var line=new DockPanel();var name=Value(m,"best");
                    if(name!=""){var side=Row();var b=soft(side,"wizard.download",delegate {bool ok=false;work("models.py","--get \""+name+"\"",delegate(Dictionary<string,object> row){if(Value(row,"event")=="get_end")ok=Value(row,"ok")=="True";},delegate {note=L(ok?"wizard.got":"wizard.not_got");library.Clear();load();});});System.Windows.Automation.AutomationProperties.SetName(b,L("wizard.download")+" "+name);DockPanel.SetDock(side,Dock.Right);line.Children.Add(side);}
                    var text=new StackPanel();text.Children.Add(Words(name==""?Value(m,"name"):name,15,"#173B40",true));text.Children.Add(Words((Value(m,"sees")=="True"?L("wizard.sees")+" · ":"")+(name==""?L("wizard.fit_too_big"):Value(m,"about")),13,"#2F444C"));line.Children.Add(text);body.Children.Add(card(line,"#D5E2E8"));
                }
            }
            body.Children.Add(Words(L("wizard.on_net"),17,"#086B67",true));body.Children.Add(Words(L("wizard.net_help"),15,"#2F444C"));
            foreach(var one in Tried.Where(t=>local || t[0]!=model)){
                var t=one;var line=new DockPanel();var side=Row();var b=big(side,"wizard.take",delegate {use(t[0],false);});System.Windows.Automation.AutomationProperties.SetName(b,L("wizard.take")+" "+t[0]);DockPanel.SetDock(side,Dock.Right);line.Children.Add(side);
                var text=new StackPanel();text.Children.Add(Words(t[0].Split('/').Last(),16,"#173B40",true));text.Children.Add(Words(String.Format(L("wizard.tried"),t[1],t[2],t[3]),14,"#2F444C"));line.Children.Add(text);body.Children.Add(card(line,"#D5E2E8"));
            }
            body.Children.Add(Words(L("wizard.net_other"),15,"#2F444C"));
            var cloud=new WrapPanel();var id=new TextBox {Width=380,FontSize=15,Padding=new Thickness(6),Margin=new Thickness(0,4,10,4),Text=local?"":model};System.Windows.Automation.AutomationProperties.SetName(id,L("wizard.on_net"));cloud.Children.Add(id);big(cloud,"wizard.take",delegate {use(id.Text.Trim(),false);});body.Children.Add(cloud);
        };
        // ---- 2 speed ----
        // For people who know these numbers. Everybody else never needs to open it.
        Action byHand=delegate {
            if(simple)return; // Shown together with the other advanced tools.
            if(!hand){var open=Row();soft(open,"wizard.hand",delegate {hand=true;draw();});body.Children.Add(open);return;}
            var set=Part(mine.FirstOrDefault(m=>Value(m,"name")==model),"settings");var box=new StackPanel();box.Children.Add(Words(L("wizard.hand"),17,"#173B40",true));box.Children.Add(Words(L("wizard.hand_help"),15,"#2F444C"));var fields=new Dictionary<string,TextBox>();
            foreach(var key in new[]{"num_ctx","num_gpu","num_batch","num_thread","temperature"}){
                var line=new DockPanel {Margin=new Thickness(0,4,0,4)};var field=new TextBox {Width=120,FontSize=15,Padding=new Thickness(6),Text=set==null?"":Value(set,key)};System.Windows.Automation.AutomationProperties.SetName(field,L("wizard.hand_"+key));DockPanel.SetDock(field,Dock.Right);line.Children.Add(field);line.Children.Add(Words(L("wizard.hand_"+key),15,"#173B40"));fields[key]=field;box.Children.Add(line);
            }
            var row=Row();big(row,"wizard.hand_save",delegate {
                var typed=String.Join(",",fields.Select(f=>f.Key+"="+System.Text.RegularExpressions.Regex.Replace(f.Value.Text.Replace(',','.'),@"[^0-9.\-]","")));string wrong="";bool saved=false;Dictionary<string,object> now=null;
                work("models.py","--set \""+model+"\" --values \""+typed+"\"",delegate(Dictionary<string,object> r){if(Value(r,"event")=="by_hand"){saved=Value(r,"saved")=="True";wrong=Value(r,"wrong");now=Part(r,"settings");}},delegate {
                    if(saved){var own=mine.FirstOrDefault(m=>Value(m,"name")==model);if(own!=null)own["settings"]=now;speed=null;note=L("wizard.hand_saved");}else note=wrong==""?L("wizard.not_got_set"):String.Format(L("wizard.hand_wrong"),L("wizard.hand_"+wrong));
                });
            });box.Children.Add(row);body.Children.Add(card(box,"#D5E2E8"));
        };
        Func<string,string> motor=delegate(string kind){var m=motors.FirstOrDefault(x=>Value(x,"name")==kind);return L("layout.engine_"+(kind==""?"base":kind))+(m==null || Value(m,"version")==""?"":" "+Value(m,"version"));};
        // A layout in words: where the model lies, and how quickly it reads and writes there.
        Func<Dictionary<string,object>,Dictionary<string,object>,string> place=delegate(Dictionary<string,object> layout,Dictionary<string,object> r){
            object v;var cards=layout!=null && layout.TryGetValue("cards",out v)?((System.Collections.IEnumerable)v).Cast<object>().Select(c=>CardName(pc,Convert.ToString(c))).ToList():new List<string>();
            var split=layout!=null && layout.TryGetValue("split",out v)?((System.Collections.IEnumerable)v).Cast<object>().Select(x=>Convert.ToDouble(x,CultureInfo.InvariantCulture)).ToList():null;double all=split==null?0:split.Sum();
            var text=cards.Count==0?L("layout.memory"):split!=null && split.Count==cards.Count && all>0?String.Join(" + ",cards.Select((c,i)=>c+" "+Math.Round(100*split[i]/all)+"%")):String.Join(" + ",cards);
            if(cards.Count>0 && (Number(layout,"layers")>0 && Number(layout,"layers")<999 || Number(layout,"experts_out")>0))text+=" + "+L("layout.memory")+(Number(layout,"experts_out")>0?" ("+L("layout.experts")+")":Value(r,"on_cards")==""?"":" "+(100-Number(r,"on_cards"))+"%");
            foreach(var key in new[]{"batch","threads","threads_batch","keep"})if(Value(layout,key)!="" && !(key=="batch" && Value(layout,key)=="512"))text+=", "+L("layout."+key)+" "+Value(layout,key);
            foreach(var key in new[]{"talk","pack","guess","eyes","lock"})if(Value(layout,key)!="")text+=", "+L("layout."+key);if(Number(layout,"prio")>0)text+=", "+L("layout.pick_prio")+": "+L("layout.prio_"+Value(layout,"prio"));
            if(Value(layout,"flash")!="")text+=", "+L("layout.flash_"+Value(layout,"flash"));if(Value(layout,"way")=="row")text+=", "+L("layout.way");
            return text;
        };
        Func<Dictionary<string,object>,string> pace=delegate(Dictionary<string,object> r){return Value(r,"ok")=="True"?String.Format(L("layout.wait"),Math.Max(1,Math.Round(Number(r,"step"))))+(simple?"":" ("+String.Format(L("layout.pace"),Value(r,"reading"),Value(r,"writing"))+")"):L("layout.why_"+(Value(r,"why")==""?"failed":Value(r,"why")));};
        // What the search changed, in numbers.
        Func<Dictionary<string,object>,Dictionary<string,object>,UIElement> changes=delegate(Dictionary<string,object> was,Dictionary<string,object> now){
            var grid=new Grid {Margin=new Thickness(0,6,0,6)};for(int c=0;c<3;c++)grid.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(c==0?2:1,GridUnitType.Star)});
            Func<Dictionary<string,object>,string> memory=delegate(Dictionary<string,object> r){var p=Part(r,"places");return p==null || p.Count==0?"-":String.Join(", ",p.Keys.Select(k=>(k=="memory"?L("layout.memory"):k=="cards"?L("strain.cards"):CardName(pc,k))+" "+(Number(p,k)/1024).ToString("0.0",CultureInfo.InvariantCulture)+" GB"));};
            var lines=new List<string[]> {new[]{"",L("strain.before"),L("strain.after")},new[]{L("strain.step"),Value(was,"step"),Value(now,"step")},new[]{L("strain.reading"),Value(was,"reading"),Value(now,"reading")},new[]{L("strain.writing"),Value(was,"writing"),Value(now,"writing")},new[]{L("strain.memory"),memory(was),memory(now)}};
            for(int i=0;i<lines.Count;i++){grid.RowDefinitions.Add(new RowDefinition());for(int c=0;c<3;c++){var t=Words(lines[i][c],15,c==2?"#0B7A3B":"#173B40",i==0 || c==2);Grid.SetRow(t,i);Grid.SetColumn(t,c);grid.Children.Add(t);}}
            return grid;
        };
        Func<string,string> setting=delegate(string key){return L("proof.key_"+key);};
        Action proving=delegate {
            var own=mine.FirstOrDefault(m=>Value(m,"name")==model);if(own==null)return;var p=Part(own,"proof");var box=new StackPanel();box.Children.Add(Words(L("proof.title"),17,"#173B40",true));box.Children.Add(Words(L("proof.help"),15,"#2F444C"));
            if(p!=null){
                var all=Rows(p,"rows");var missed=all.Where(r=>Value(r,"state")=="no").ToList();var motorRow=all.FirstOrDefault(r=>Value(r,"key")=="engine");
                box.Children.Add(Words(motorRow!=null && Value(motorRow,"state")=="no"?String.Format(L("proof.other"),L("layout.engine_"+Value(motorRow,"want"))):missed.Count>0?String.Format(L("proof.ignored"),String.Join(", ",missed.Select(r=>setting(Value(r,"key"))))):String.Format(L("proof.fine"),motor(Value(p,"kind")),Value(p,"time")),16,missed.Count==0?"#0B7A3B":"#A23A12",true));
                Func<Dictionary<string,object>,string,string> plain=delegate(Dictionary<string,object> r,string key){object v;if(!r.TryGetValue(key,out v) || v==null)return "";var many=v as System.Collections.IEnumerable;var words=v is string || many==null?new List<string>{Value(r,key)}:many.Cast<object>().Select(x=>Convert.ToString(x,CultureInfo.InvariantCulture)).ToList();return String.Join(" + ",words.Select(w=>Value(r,"key")=="cards"?CardName(pc,w):w));};
                if(!simple || missed.Count>0)foreach(var r in simple?missed:all)box.Children.Add(Words((Value(r,"state")=="yes"?"✓ ":Value(r,"state")=="no"?"✗ ":"· ")+setting(Value(r,"key"))+": "+plain(r,"want")+(Value(r,"state")=="yes"?"":Value(r,"state")=="no"?" → "+plain(r,"seen"):" ("+L("proof.told")+")"),14,Value(r,"state")=="no"?"#A23A12":"#2F444C"));
            }
            var row=Row();soft(row,"proof.go",delegate {work("models.py","--prove \""+model+"\"",delegate {},refresh);});box.Children.Add(row);body.Children.Add(card(box,"#D5E2E8"));
        };
        Action straining=delegate {
            var own=mine.FirstOrDefault(m=>Value(m,"name")==model);if(own==null)return;var s=Part(own,"strain");var box=new StackPanel();box.Children.Add(Words(L("strain.title"),17,"#173B40",true));box.Children.Add(Words(L("strain.help"),15,"#2F444C"));
            if(s!=null){
                box.Children.Add(Words(String.Format(L("strain.good"),Value(s,"good"))+" "+L("strain.ended_"+Value(s,"ended")),16,Number(s,"good")>=16000?"#0B7A3B":"#A23A12",true));
                foreach(var r in Rows(s,"rows"))box.Children.Add(Words((Value(r,"right")=="2"?"✓ ":"✗ ")+String.Format(L("strain.row"),Value(r,"tokens"),Value(r,"wait"),Value(r,"reading"),Value(r,"writing")),14,Value(r,"right")=="2"?"#2F444C":"#A23A12"));
            }
            var row=Row();soft(row,"strain.go",delegate {string why="";work("models.py","--strain \""+model+"\"",delegate(Dictionary<string,object> r){if(Value(r,"event")=="strain_end" && Value(r,"ok")!="True")why=Value(r,"why");},delegate {refresh();if(why!="")note=L("layout.why_"+why);});});box.Children.Add(row);body.Children.Add(card(box,"#D5E2E8"));
        };
        Action seeing=delegate {
            var own=mine.FirstOrDefault(m=>Value(m,"name")==model);if(own==null)return;var box=new StackPanel();box.Children.Add(Words(L("see.title"),17,"#173B40",true));
            if(Value(own,"sees")!="True"){box.Children.Add(Words(L("see.blind"),15,"#A23A12"));body.Children.Add(card(box,"#D5E2E8"));return;}
            var seen=Part(own,"sight");box.Children.Add(Words(L("see.help"),15,"#2F444C"));
            if(seen!=null){
                double score=Number(seen,"score");box.Children.Add(Words(String.Format(L("see.score"),Value(seen,"score"),Value(seen,"passed"),Value(seen,"tests"),Value(seen,"seconds")),16,score>=80?"#0B7A3B":score>=50?"#7A5A00":"#A23A12",true));
                box.Children.Add(Words(L("see."+(Value(seen,"smallest")=="0"?"no_letters":Number(seen,"smallest")<=10?"letters_tiny":Number(seen,"smallest")<=13?"letters_menu":"letters_large")),15,"#2F444C"));box.Children.Add(Words(L("see.points_"+Value(seen,"points")),15,"#2F444C"));
            }
            var row=Row();soft(row,"see.go",delegate {work("models.py","--see \""+model+"\"",delegate {},refresh);});box.Children.Add(row);body.Children.Add(card(box,"#D5E2E8"));
        };
        Action ways=delegate {
            var own=mine.FirstOrDefault(m=>Value(m,"name")==model);var kept=Part(own,"layout");var all=Part(kept,"profiles") ?? new Dictionary<string,object>();if(own==null)return;
            var box=new StackPanel();box.Children.Add(Words(L("layout.engine"),17,"#173B40",true));box.Children.Add(Words(L("layout.engine_help"),15,"#2F444C"));string now=Value(kept,"chosen");
            Action<string> with=delegate(string way){string wrong="";work("models.py","--engine \""+model+"\" --name "+way,delegate(Dictionary<string,object> r){if(Value(r,"event")=="engine_end")wrong=Value(r,"saved")=="True"?"":Value(r,"wrong");},delegate {if(wrong==""){work("models.py","--prove \""+model+"\"",delegate {},delegate {refresh();note=L("layout.engine_set");});return;}refresh();note=L("layout.why_"+wrong);});};
            // A stored way of an engine that was removed waits until the engine is back.
            Func<string,bool> present=delegate(string k){return k=="" || motors.Any(m=>Value(m,"name")==k && Value(m,"installed")=="True");};Func<string,string> runs=delegate(string k){return Value(Part(Part(all,k),"layout"),"engine");};
            foreach(var name in all.Keys.Where(k=>present(runs(k))).Concat(new[]{""})){
                string n=name;var one=n==""?null:Part(all,n);var line=new DockPanel {Margin=new Thickness(0,4,0,4)};var side=Row();DockPanel.SetDock(side,Dock.Right);string kind=Value(Part(one,"layout"),"engine");string says=n==""?L("layout.ollama"):motor(kind)+(n==kind?"":" · "+L(n=="own"?"layout.own":n=="start"?"layout.start":"layout.fast"));
                if(n!=now){var b=soft(side,"layout.use",delegate {if(n=="")with("ollama");else work("models.py","--choose \""+model+"\" --name "+n,delegate {},refresh);});System.Windows.Automation.AutomationProperties.SetName(b,L("layout.use")+" "+says);}
                // What is needed rarely waits behind one button, so that every row has one clear choice.
                if(n!=""){
                    var menu=new ContextMenu {FontSize=15};Button other=null;other=soft(side,"layout.row_more",delegate {menu.PlacementTarget=other;menu.Placement=System.Windows.Controls.Primitives.PlacementMode.Bottom;menu.IsOpen=true;});other.ContextMenu=menu;System.Windows.Automation.AutomationProperties.SetName(other,L("layout.row_more")+" "+says);
                    Action<string,Action> entry=delegate(string key,Action act){var item=new MenuItem {Header=L(key),Padding=new Thickness(8,10,16,10)};item.Click+=delegate {act();};System.Windows.Automation.AutomationProperties.SetName(item,L(key)+" "+says);menu.Items.Add(item);};
                    entry("layout.share",delegate {
                    var ask=new Microsoft.Win32.SaveFileDialog {FileName=System.Text.RegularExpressions.Regex.Replace(model.Split('/').Last(),@"[^\w.-]","-")+".yak-profile.json",Filter=L("layout.share_kind")+"|*.json"};if(ask.ShowDialog(win)!=true)return;string told="";
                    work("models.py","--share \""+model+"\" --name "+n+" --file \""+ask.FileName+"\"",delegate(Dictionary<string,object> r){if(Value(r,"event")=="share_end")told=L(Value(r,"done")=="True"?"layout.shared":"layout.share_failed");},delegate {note=told;draw();});
                    });
                    entry("layout.forget",delegate {work("models.py","--forget \""+model+"\" --name "+n,delegate {},refresh);});
                }
                line.Children.Add(side);var text=new StackPanel();text.Children.Add(Words((n==now?"✓  ":"")+says+(n==now?" · "+L("layout.now"):""),15,n==now?"#0B7A3B":"#173B40",true));text.Children.Add(Words(one==null?L("layout.ollama_help"):place(Part(one,"layout"),null)+" · "+pace(Part(one,"result")),14,"#2F444C"));line.Children.Add(text);box.Children.Add(line);
            }
            // The engines without a stored way for this model: to try, or to add first.
            var used=new HashSet<string>(all.Keys.Select(runs).Where(present));
            foreach(var name in new[]{""}.Concat(motors.Select(m=>Value(m,"name"))).Where(k=>!used.Contains(k))){
                string kind=name;var m=motors.FirstOrDefault(x=>Value(x,"name")==kind);bool there=m==null || Value(m,"installed")=="True";var line=new DockPanel {Margin=new Thickness(0,4,0,4)};var side=Row();DockPanel.SetDock(side,Dock.Right);
                var b=soft(side,there?"layout.use":"layout.engine_get",delegate {
                    if(there){with(kind==""?"base":kind);return;}
                    Dictionary<string,object> offer=null;work("models.py","--engine-offer "+kind,delegate(Dictionary<string,object> r){if(Value(r,"event")=="engine_offer")offer=r;},delegate {
                        if(Value(offer,"ok")!="True"){note=L("layout.engine_no_offer");return;}
                        if(MessageBox.Show(win,String.Format(L("layout.engine_ask"),L("layout.engine_"+kind)+" "+Value(offer,"version"),Value(offer,"mb"),Value(offer,"source"),Value(offer,"licence"),Value(offer,"folder"),Value(offer,"free_gb")),L("layout.engine"),MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes)return;
                        string why="failed";work("models.py","--engine-get "+kind,delegate(Dictionary<string,object> r){if(Value(r,"event")=="engine_got")why=Value(r,"ok")=="True"?"":Value(r,"why");},delegate {refresh();note=L(why==""?"layout.engine_got":"layout.engine_bad_"+why);});
                    });
                });System.Windows.Automation.AutomationProperties.SetName(b,L(there?"layout.use":"layout.engine_get")+" "+L("layout.engine_"+(kind==""?"base":kind)));
                line.Children.Add(side);var text=new StackPanel();text.Children.Add(Words(motor(kind),15,"#173B40",true));text.Children.Add(Words(L("layout.about_"+(kind==""?"base":kind))+(there?"":" "+String.Format(L("layout.engine_size"),Value(m,"about_mb"))),14,"#2F444C"));line.Children.Add(text);box.Children.Add(line);
            }
            if(!simple && motors.Any(m=>Value(m,"installed")=="True" && Value(m,"name")!="lmstudio")){
                var row=new WrapPanel {Margin=new Thickness(0,8,0,0)};foreach(var one in motors.Where(m=>Value(m,"installed")=="True" && Value(m,"name")!="lmstudio")){
                    string kind=Value(one,"name");var b=soft(row,"layout.engine_drop",delegate {if(MessageBox.Show(win,String.Format(L("layout.engine_drop_ask"),motor(kind)),L("layout.engine"),MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes)work("models.py","--engine-remove "+kind,delegate {},refresh);});b.Content=L("layout.engine_drop")+" "+motor(kind);System.Windows.Automation.AutomationProperties.SetName(b,L("layout.engine_drop")+" "+motor(kind));
                }box.Children.Add(row);
            }
            body.Children.Add(card(box,"#D5E2E8"));
        };
        // The same model on other computers, next to this one.
        Action abroad=delegate {
            var own=mine.FirstOrDefault(m=>Value(m,"name")==model);var box=new StackPanel();box.Children.Add(Words(L("others.title"),17,"#173B40",true));box.Children.Add(Words(L("others.help"),15,"#2F444C"));
            var kept=Part(own,"layout");var now=Part(Part(kept,"profiles"),Value(kept,"chosen"));var rows=new List<Tuple<double,string,bool>>();
            if(now!=null)rows.Add(Tuple.Create(Number(Part(now,"result"),"step"),L("others.mine")+" · "+place(Part(now,"layout"),null),true));
            foreach(var r in Rows(own,"shared")){
                var far=Part(r,"computer");var named=Rows(far,"cards").Select(c=>Value(c,"name").Replace("NVIDIA ","").Replace("GeForce ","")).ToList();if(named.Count==0)named.Add(Value(far,"processor"));
                rows.Add(Tuple.Create(Number(Part(r,"result"),"step"),String.Join(" + ",named),false));
            }
            if(rows.Count(r=>!r.Item3)==0)box.Children.Add(Words(L("others.none"),15,"#173B40"));
            var here=rows.FirstOrDefault(r=>r.Item3);var far1=rows.Where(r=>!r.Item3).OrderBy(r=>r.Item1).FirstOrDefault();
            if(here!=null && far1!=null)box.Children.Add(Words(String.Format(L(Math.Abs(here.Item1-far1.Item1)<.5?"others.same":far1.Item1<here.Item1?"others.quicker":"others.slower"),far1.Item2,Math.Max(1,Math.Round(Math.Abs(here.Item1-far1.Item1)))),16,"#173B40",true));
            foreach(var r in rows.OrderBy(r=>r.Item1))box.Children.Add(Words(r.Item2+" · "+String.Format(L("others.wait"),Math.Max(1,Math.Round(r.Item1))),14,r.Item3?"#0B7A3B":"#173B40",r.Item3));
            var row=Row();soft(row,"others.take",delegate {
                var ask=new Microsoft.Win32.OpenFileDialog {Filter=L("layout.share_kind")+"|*.json"};if(ask.ShowDialog(win)!=true)return;string told="";
                work("models.py","--take \""+ask.FileName+"\"",delegate(Dictionary<string,object> r){if(Value(r,"event")=="take_end")told=Value(r,"done")!="True"?L("others.wrong"):String.Format(L(Value(r,"installed")=="True"?"others.taken":"others.not_here"),Value(r,"model"));},delegate {refresh();note=told;});
            });box.Children.Add(row);body.Children.Add(card(box,"#D5E2E8"));
        };
        Dictionary<string,object> divided=null;
        Action divide=delegate {
            var box=new StackPanel();box.Children.Add(Words(L("places.title"),17,"#173B40",true));box.Children.Add(Words(L("places.help"),15,"#2F444C"));
            if(Value(divided,"model")==model){
                var top=Rows(divided,"rows").Where(r=>Value(r,"ok")=="True").OrderBy(r=>Number(r,"step")).FirstOrDefault();if(top!=null)box.Children.Add(Words(String.Format(L("places.best"),place(Part(top,"layout"),top)),16,"#0B7A3B",true));
                foreach(var r in Rows(divided,"rows").OrderBy(r=>Number(r,"step")))box.Children.Add(Words(place(Part(r,"layout"),r)+" · "+pace(r),14,Value(r,"ok")=="True"?"#173B40":"#A23A12"));
                if(Value(divided,"ended")=="engine")box.Children.Add(Words(L("layout.why_engine"),15,"#A23A12"));
            }
            var row=Row();soft(row,"places.go",delegate {work("models.py","--places \""+model+"\"",delegate(Dictionary<string,object> r){if(Value(r,"event")=="places_end")divided=r;},delegate {});});box.Children.Add(row);body.Children.Add(card(box,"#D5E2E8"));
        };
        Action layoutHand=delegate {
            if(simple || !hand)return;var box=new StackPanel();box.Children.Add(Words(L("layout.hand"),17,"#173B40",true));box.Children.Add(Words(L("layout.hand_help")+" "+String.Join(", ",Rows(pc,"cards").Select(c=>Value(c,"name"))),15,"#2F444C"));
            var kept=Part(mine.FirstOrDefault(m=>Value(m,"name")==model),"layout");var start=Part(Part(Part(kept,"profiles"),Value(kept,"chosen")),"layout");var fields=new Dictionary<string,TextBox>();var ticks=new Dictionary<string,CheckBox>();
            var picks=new Dictionary<string,ComboBox>();
            foreach(var key in new[]{"shares","layers","experts_out","context","batch","threads","threads_batch","keep"}){
                var line=new DockPanel {Margin=new Thickness(0,4,0,4)};var field=new TextBox {Width=120,FontSize=15,Padding=new Thickness(6),Text=start==null?"":Value(start,key)};System.Windows.Automation.AutomationProperties.SetName(field,L("layout.hand_"+key));DockPanel.SetDock(field,Dock.Right);line.Children.Add(field);line.Children.Add(Words(L("layout.hand_"+key),15,"#173B40"));fields[key]=field;box.Children.Add(line);
            }
            // The first entry leaves the decision to the engine.
            foreach(var pick in new[]{new[]{"flash","on","off"},new[]{"way","row"},new[]{"pack","q8_0","q4_0"},new[]{"guess","ngram-mod","ngram-simple","ngram-map-k","ngram-cache"},new[]{"prio","1","2"}}){
                var line=new DockPanel {Margin=new Thickness(0,4,0,4)};var list=new ComboBox {Width=220,FontSize=15,Padding=new Thickness(6)};System.Windows.Automation.AutomationProperties.SetName(list,L("layout.pick_"+pick[0]));string old=start==null?"":Value(start,pick[0]);
                list.Items.Add(new ComboBoxItem {Content=L("layout.pick_none"),Tag=""});foreach(var v in pick.Skip(1))list.Items.Add(new ComboBoxItem {Content=pick[0]=="guess"?v:L("layout."+pick[0]+"_"+v),Tag=v});
                int at=Array.IndexOf(pick,old);list.SelectedIndex=at>0?at:pick[0]=="guess" && old!=""?1:0;DockPanel.SetDock(list,Dock.Right);line.Children.Add(list);line.Children.Add(Words(L("layout.pick_"+pick[0]),15,"#173B40"));picks[pick[0]]=list;box.Children.Add(line);
            }
            foreach(var key in new[]{"talk","lock"}){var tick=new Tick {Content=Words(L("layout."+key),15,"#173B40"),IsChecked=start!=null && Value(start,key)!="",Margin=new Thickness(0,4,0,4),VerticalContentAlignment=VerticalAlignment.Center};System.Windows.Automation.AutomationProperties.SetName(tick,L("layout."+key));ticks[key]=tick;box.Children.Add(tick);}
            var row=Row();soft(row,"layout.hand_go",delegate {
                var typed=String.Join(",",fields.Select(f=>f.Key+"="+System.Text.RegularExpressions.Regex.Replace(f.Value.Text,@"[^0-9./]","")).Concat(picks.Select(p=>p.Key+"="+(string)((ComboBoxItem)p.Value.SelectedItem).Tag)).Concat(ticks.Select(t=>t.Key+"="+(t.Value.IsChecked==true?"1":"0"))));string said="";
                work("models.py","--layout \""+model+"\" --values \""+typed+"\"",delegate(Dictionary<string,object> r){if(Value(r,"event")=="layout_end"){var wrong=Value(r,"wrong");said=Value(r,"saved")=="True"?L("layout.hand_saved")+" "+pace(Part(r,"after")):fields.ContainsKey(wrong)?String.Format(L("wizard.hand_wrong"),L("layout.hand_"+wrong)):L("layout.why_"+wrong);}},delegate {refresh();note=said;});
            });box.Children.Add(row);body.Children.Add(card(box,"#D5E2E8"));
        };
        Action further=delegate {
            if(simple && !extra){var r=Row();soft(r,"wizard.extra",delegate {extra=true;draw();});body.Children.Add(r);return;}
            abroad();straining();seeing();divide();
        };
        Action quick=delegate {
            title("wizard.speed","wizard.speed_help");var mineNow=mine.FirstOrDefault(m=>Value(m,"name")==model);var stored=Part(mineNow,"settings");bool direct=Value(Part(mineNow,"layout"),"chosen")!="";body.Children.Add(Words(String.Format(L((stored==null || stored.Count==0) && !direct?"wizard.speed_is_standard":"wizard.speed_is_own"),direct?motor(Value(Part(Part(Part(Part(mineNow,"layout"),"profiles"),Value(Part(mineNow,"layout"),"chosen")),"layout"),"engine")):L("layout.ollama")),15,"#173B40"));
            var extent=new WrapPanel {Margin=new Thickness(0,6,0,2)};extent.Children.Add(new TextBlock {Text=L("wizard.rounds"),FontSize=15,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,8,0)});
            var many=new ComboBox {FontSize=15,Padding=new Thickness(8,5,8,5),Width=300,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,16,0)};foreach(var n in Rounds)many.Items.Add(new ComboBoxItem {Content=String.Format(L("wizard.rounds_"+n),n),Tag=n});many.SelectedIndex=Array.IndexOf(Rounds,rounds);many.SelectionChanged+=delegate {rounds=Rounds[many.SelectedIndex];};System.Windows.Automation.AutomationProperties.SetName(many,L("wizard.rounds"));extent.Children.Add(many);
            var tips=new Tick {Content=Words(L("wizard.web"),15,"#173B40"),IsChecked=web,VerticalContentAlignment=VerticalAlignment.Center};tips.Click+=delegate {web=tips.IsChecked==true;};System.Windows.Automation.AutomationProperties.SetName(tips,L("wizard.web"));extent.Children.Add(tips);body.Children.Add(extent);
            var row=new WrapPanel();big(row,"wizard.speed_go",delegate {work("models.py","--speed \""+model+"\" --rounds "+rounds+(web?" --web":""),delegate(Dictionary<string,object> r){if(Value(r,"event")=="speed_end")speed=r;},refresh);});soft(row,"wizard.speed_back",delegate {speed=null;work("models.py","--standard \""+model+"\"",delegate {},delegate {refresh();note=L("wizard.standard");});});body.Children.Add(row);
            var before=Part(speed,"before");var after=Part(speed,"after");if(before==null || after==null){var kept=Part(Part(Part(Part(mine.FirstOrDefault(m=>Value(m,"name")==model),"layout"),"profiles"),Value(Part(mine.FirstOrDefault(m=>Value(m,"name")==model),"layout"),"chosen")),"result");if(Part(kept,"before")!=null){var was=new StackPanel();was.Children.Add(Words(String.Format(L("strain.tuned"),Value(kept,"tries")),17,"#173B40",true));was.Children.Add(changes(Part(kept,"before"),kept));body.Children.Add(card(was,"#D5E2E8"));}
                ways();proving();further();byHand();layoutHand();return;}
            var box=new StackPanel();box.Children.Add(Words(L("wizard.suits_"+Value(speed,"suits")),18,Value(speed,"suits")=="yes"?"#0B7A3B":"#A23A12",true));
            box.Children.Add(Words(String.Format(L("wizard.speed_result"),Value(before,"step"),Value(after,"step"))+(simple?"":" "+String.Format(L("wizard.speed_numbers"),Value(before,"writing"),Value(after,"writing"),Value(before,"reading"),Value(after,"reading"))),15,"#173B40"));
            box.Children.Add(changes(before,after));box.Children.Add(Words(L(Value(speed,"saved")=="True"?"wizard.speed_saved":"wizard.speed_kept"),15,"#2F444C"));if(Number(speed,"pages")>0)box.Children.Add(Words(String.Format(L(Rows(speed,"rows").Any(r=>Value(r,"setting")=="tip")?"wizard.web_used":"wizard.web_none"),Value(speed,"pages")),15,"#2F444C"));
            var rows=Rows(speed,"rows").OrderBy(r=>Number(r,"step")).ToList();if(rows.Count>0){box.Children.Add(Words(L("layout.tried"),15,"#173B40",true));foreach(var r in rows.Take(simple?4:99))box.Children.Add(Words((Value(r,"setting")=="tip"?L("wizard.tip")+" ":Value(r,"setting")=="shared"?L("wizard.from_other")+" ":"")+motor(Value(Part(r,"layout"),"engine"))+" · "+place(Part(r,"layout"),r)+" · "+pace(r),14,"#2F444C"));}
            body.Children.Add(card(box,"#D5E2E8"));ways();proving();further();byHand();layoutHand();
        };
        // ---- 3 what it can do ----
        Action check=delegate {
            title("wizard.check","wizard.check_help");var row=new WrapPanel();Action<Dictionary<string,object>> seen=delegate(Dictionary<string,object> r){if(Value(r,"event")=="map")map=r;};
            body.Children.Add(Words(L("wizard.stop_help")+" "+L(local?"wizard.free":"wizard.check_cost"),15,"#2F444C"));big(row,"wizard.check_quick",delegate {work("studio.py","--examine --quick",seen,delegate {});});soft(row,"wizard.check_full",delegate {work("studio.py","--examine",seen,delegate {});});body.Children.Add(row);result(map);
        };
        // ---- 4 improve ----
        Action improve=delegate {
            title("wizard.improve",local?"wizard.improve_help_free":"wizard.improve_help");var row=new WrapPanel();var budget=new TextBox {Text="1",Width=50,FontSize=15,Padding=new Thickness(6),Margin=new Thickness(6,4,12,4)};System.Windows.Automation.AutomationProperties.SetName(budget,L("studio2.budget"));
            body.Children.Add(Words(L(local?"wizard.free":"wizard.improve_cost")+" "+L("wizard.stop_help"),15,"#2F444C"));if(!local){row.Children.Add(new TextBlock {Text=L("studio2.budget"),FontSize=15,VerticalAlignment=VerticalAlignment.Center});row.Children.Add(budget);}
            big(row,"wizard.improve_go",delegate {
                double most;if(!Double.TryParse(budget.Text.Replace(',','.'),NumberStyles.Float,CultureInfo.InvariantCulture,out most) || most<=0 || most>100){note=L("studio2.budget_wrong");draw();return;}
                work("studio.py","--tune --quick --minutes 45 --budget "+most.ToString("0.##",CultureInfo.InvariantCulture),delegate(Dictionary<string,object> r){if(Value(r,"event")=="tune_end")tuned=r;},delegate {work("studio.py","--map",delegate(Dictionary<string,object> r){if(Value(r,"event")=="map")map=r;},delegate {});});
            });body.Children.Add(row);
            if(tuned==null)return;
            var box=new StackPanel();box.Children.Add(Words(L(Value(tuned,"saved")=="True"?"studio2.saved":"studio2.kept"),18,"#173B40",true));box.Children.Add(Words(L("studio2.before")+" "+TotalText(Part(tuned,"before")),15,"#2F444C"));box.Children.Add(Words(L("studio2.after")+" "+TotalText(Part(tuned,"after")),15,"#2F444C"));
            box.Children.Add(Words(L("studio2.profile")+" "+SettingsText(Part(tuned,"settings")),14,"#173B40"));body.Children.Add(card(box,"#D5E2E8"));
        };
        // ---- 5 done ----
        Action finish=delegate {
            title("wizard.done","wizard.done_help");var box=new StackPanel();box.Children.Add(Words(L("wizard.now")+" "+L(local?"wizard.one_local":"wizard.one_net"),17,"#173B40",true));box.Children.Add(Words(model.Split('/').Last(),14,"#2F444C"));box.Children.Add(Words(L(local?"wizard.local_means":"wizard.net_short"),15,"#2F444C"));var fitted=Part(map,"profile");box.Children.Add(Words(L(fitted==null || fitted.Count==0?"wizard.not_fitted":"wizard.fitted"),15,"#2F444C"));var own=mine.FirstOrDefault(m=>local && Value(m,"name")==model);if(own!=null && Value(own,"weak")=="True")box.Children.Add(Words(String.Format(L("wizard.now_weak"),Value(own,"done"),Value(own,"tasks")),15,"#A23A12",true));body.Children.Add(card(box,"#086B67"));bool partly=map==null || Value(map,"tasks")=="0" || Value(map,"verdict")=="unknown";if(partly){body.Children.Add(Words(L("wizard.partly_checked"),17,"#173B40",true));var more1=Row();soft(more1,"wizard.check_quick",delegate {step=2;work("studio.py","--examine --quick",delegate(Dictionary<string,object> r){if(Value(r,"event")=="map")map=r;},delegate {});});body.Children.Add(more1);}else result(map);body.Children.Add(Words(L("wizard.first_words"),17,"#173B40",true));
            var row=new WrapPanel();big(row,"wizard.start_yak",delegate {StartYak();});soft(row,"wizard.again",delegate {go(0);});body.Children.Add(row);
        };
        var parts=new[]{choose,quick,check,improve,finish};var heads=new[]{"wizard.step_choose","wizard.step_speed","wizard.step_check","wizard.step_improve","wizard.step_done"};
        draw=delegate {
            bar.Children.Clear();for(int i=0;i<heads.Length;i++){
                int to=i;var b=Add(bar,(i+1)+"  "+L(heads[i]),delegate {go(to);});b.Padding=new Thickness(14,7,14,7);b.Margin=new Thickness(0,0,6,4);b.IsEnabled=(loaded || i==0) && (local || i!=1);
                if(!b.IsEnabled)b.Background=Ink("#EEF2F4");else if(i!=step){b.Background=Ink("#DCEBF0");b.Foreground=Ink("#173B40");}else b.FontWeight=FontWeights.SemiBold;
                if(i==step)System.Windows.Automation.AutomationProperties.SetItemStatus(b,L("wizard.here"));
            }
            body.Children.Clear();parts[step]();state.Text=note;foot.Children.Clear();var left=Row();var right=Row();DockPanel.SetDock(right,Dock.Right);foot.Children.Add(right);foot.Children.Add(left);
            if(step>0)soft(left,"wizard.back",delegate {go(step-1);});
            if(step>0 && step<heads.Length-1){bool done=step==0 || step==1 && speed!=null || step==2 && map!=null && Value(map,"verdict")!="unknown" || step==3 && tuned!=null;if(done)big(right,"wizard.next",delegate {go(step+1);});else soft(right,"wizard.skip",delegate {go(step+1);});}
        };
        redraw=draw;draw();page.IsVisibleChanged+=delegate {if(page.IsVisible && !loaded && exam==null)load();};return page;
    }
    static void StartYak(){
        var file=System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"HeyYak.exe");
        try{if(System.IO.File.Exists(file))System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(file){WorkingDirectory=AppDomain.CurrentDomain.BaseDirectory,UseShellExecute=false});}catch(System.ComponentModel.Win32Exception){}
    }
}
