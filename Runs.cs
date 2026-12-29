// User-facing text must use translation keys only, including English. Edit language resources first.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

// The record of every request: one of them from start to end, two of them side by side, and what the answer of the person changed in the memory.
public sealed partial class Yak {
    Window runsWindow;Action<string> runsOpen;
    static object RunRaw(object row,string key){object v=null;var r=row as Dictionary<string,object>;if(r!=null)r.TryGetValue(key,out v);return v;}
    static string RunText(object row,string key){var v=RunRaw(row,key);var many=v as IEnumerable;return v==null?"":v is string?(string)v:many!=null?String.Join(", ",many.Cast<object>().Select(x=>Convert.ToString(x,CultureInfo.InvariantCulture))):Convert.ToString(v,CultureInfo.InvariantCulture);}
    static double RunNumber(object row,string key){double n;return Double.TryParse(RunText(row,key),NumberStyles.Any,CultureInfo.InvariantCulture,out n)?n:0;}
    static List<Dictionary<string,object>> RunRows(object row,string key){var v=RunRaw(row,key) as IEnumerable;return v==null || v is string?new List<Dictionary<string,object>>():v.OfType<Dictionary<string,object>>().ToList();}
    static string RunSeconds(double s){return s<60?String.Format(L("runs.seconds"),s.ToString(s<10?"0.0":"0",CultureInfo.InvariantCulture)):Seconds(s);}
    static string RunName(string start,string key){return labels.ContainsKey(start+key)?L(start+key):key.Replace('_',' ');}
    static string RunModel(object row){var name=RunText(row,"model");return name==""?L("runs.no_model"):name.Substring(name.LastIndexOf('/')+1);}
    static string RunWhen(object row){return new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc).AddSeconds(RunNumber(row,"stamp")).ToLocalTime().ToString("d.M HH:mm",CultureInfo.InvariantCulture);}
    async Task<Dictionary<string,object>> RunTool(string arguments){
        string python=PythonPath(),script=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"runs.py");
        string text=await Task.Run(()=>{
            var info=new System.Diagnostics.ProcessStartInfo(python,"-I -X utf8 \""+script+"\" "+arguments){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,StandardOutputEncoding=System.Text.Encoding.UTF8};
            using(var p=System.Diagnostics.Process.Start(info)){var all=p.StandardOutput.ReadToEnd();p.WaitForExit(5000);return all;}
        });
        var row=new System.Web.Script.Serialization.JavaScriptSerializer {MaxJsonLength=Int32.MaxValue,RecursionLimit=1000}.Deserialize<Dictionary<string,object>>(text);
        if(row==null || row.ContainsKey("problem") || row.ContainsKey("missing"))throw new InvalidOperationException("no_record");return row;
    }
    // The verdict in one word and one colour. What was stopped or has no answer looks different from what failed.
    static Border RunBadge(object row){
        var worked=RunRaw(row,"worked");string result=RunText(row,"result");bool unclear=worked==null;
        string text=!unclear?L((bool)worked?"runs.yes":"runs.no"):RunRaw(row,"running")!=null?L("runs.running"):RunName("runs.result.",result);
        string back=unclear?"Side":(bool)worked?"good":"bad",fore=unclear?InkSoft:(bool)worked?"goodText":"badText";
        return new Border {Background=Ink(back),CornerRadius=new CornerRadius(10),Padding=new Thickness(10,3,10,3),VerticalAlignment=VerticalAlignment.Center,Child=new TextBlock {Text=text,FontSize=13,FontWeight=FontWeights.SemiBold,Foreground=Ink(fore)}};
    }
    static string RunLine(object row){
        var parts=new List<string> {RunModel(row),RunSeconds(RunNumber(row,"seconds")),String.Format(L("runs.steps"),RunText(row,"steps"))};
        if(RunNumber(row,"cost")>0)parts.Add(Money(RunNumber(row,"cost")));return String.Join(" · ",parts);
    }
    static Border RunCard(UIElement inside,string back="Page"){return new Border {Background=Ink(back),BorderBrush=Ink(Hairline),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(16),Padding=new Thickness(20,16,20,16),Margin=new Thickness(0,0,0,14),Child=inside};}
    static TextBlock RunPlain(string text,double size,string color,double above=0){var t=Words(text,size,color);t.Margin=new Thickness(0,above,0,0);return t;}
    static Button RunHead(Panel where,UIElement inside,string name,Action action){
        var b=new ShownButton {Content=inside,HorizontalContentAlignment=HorizontalAlignment.Stretch,HorizontalAlignment=HorizontalAlignment.Stretch};Dress(b,Role.Quiet);b.FontWeight=FontWeights.Normal;b.Padding=new Thickness(10,8,10,8);b.MinHeight=44;
        AutomationProperties.SetName(b,name);b.Click+=delegate {action();};where.Children.Add(b);return b;
    }
    static void RunPicture(Panel where,string file,string name,double height){
        if(!File.Exists(file))return;
        try{
            var source=new BitmapImage();source.BeginInit();source.CacheOption=BitmapCacheOption.OnLoad;source.DecodePixelWidth=1100;source.UriSource=new Uri(file);source.EndInit();
            var picture=new Image {Source=source,Stretch=Stretch.Uniform,StretchDirection=StretchDirection.DownOnly,MaxHeight=height,HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(0,8,10,0)};
            var open=new ShownButton {Content=picture,HorizontalAlignment=HorizontalAlignment.Left,ToolTip=L("runs.picture_open")};Dress(open,Role.Quiet);open.Padding=new Thickness(0);AutomationProperties.SetName(open,name);open.Click+=delegate {try{System.Diagnostics.Process.Start(file);}catch(Exception){}};where.Children.Add(open);
        }catch(Exception){}
    }
    void ShowRuns(string turn=null){
        if(runsWindow!=null){if(runsWindow.WindowState==WindowState.Minimized)runsWindow.WindowState=WindowState.Normal;runsWindow.Activate();if(!String.IsNullOrEmpty(turn))runsOpen(turn);return;}
        var win=new Window {Title=L("runs.title"),Width=Math.Min(1160,SystemParameters.WorkArea.Width-20),Height=Math.Min(800,SystemParameters.WorkArea.Height-20),MinWidth=760,MinHeight=480,WindowStartupLocation=WindowStartupLocation.CenterScreen,Background=Ink(Side),FontFamily=new FontFamily("Segoe UI"),FontSize=15,Topmost=Topmost};
        runsWindow=win;string open=turn??"",filter="all";List<Dictionary<string,object>> all=new List<Dictionary<string,object>>();DateTime read=DateTime.MinValue;int most=40,asked=0;bool reading=false;
        var root=new Grid();root.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(350)});root.ColumnDefinitions.Add(new ColumnDefinition());win.Content=root;
        var left=new DockPanel {Margin=new Thickness(18,18,0,14)};root.Children.Add(left);
        var top=new StackPanel {Margin=new Thickness(0,0,14,0)};DockPanel.SetDock(top,Dock.Top);left.Children.Add(top);top.Children.Add(Words(L("runs.title"),24,InkMain,true));top.Children.Add(RunPlain(L("runs.help"),14,InkSoft,2));
        var find=new TextBox {FontSize=15,Padding=new Thickness(10,8,10,8),MinHeight=44,VerticalContentAlignment=VerticalAlignment.Center,Margin=new Thickness(0,3,0,8),Background=Ink("Page"),Foreground=Ink(InkMain),BorderBrush=Ink(Edge)};AutomationProperties.SetName(find,L("runs.find"));
        top.Children.Add(RunPlain(L("runs.find"),14,InkSoft,12));top.Children.Add(find);var filters=new WrapPanel();top.Children.Add(filters);
        var foot=new StackPanel {Margin=new Thickness(0,10,14,0)};DockPanel.SetDock(foot,Dock.Bottom);left.Children.Add(foot);
        var list=new StackPanel {Margin=new Thickness(0,0,8,0)};left.Children.Add(new ScrollViewer {Content=list,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        var body=new StackPanel {Margin=new Thickness(8,18,24,20)};var scroll=new ScrollViewer {Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};Grid.SetColumn(scroll,1);root.Children.Add(scroll);
        var room=RunPlain("",13,InkSoft,4);Say(room);Action draw=null;Action<string,string> compare=null;
        Action<string> tell=text=>{room.Text=text;};
        Action<string> save=async command=>{
            bool training=command=="--training";
            var dialog=new Microsoft.Win32.SaveFileDialog {Title=L(training?"runs.training":"runs.save"),FileName=training?"HeyYak-Training":"HeyYak-Record",Filter=L(training?"runs.training_files":"runs.files").Replace('¦','|'),AddExtension=true,OverwritePrompt=true};
            if(dialog.ShowDialog(win)!=true)return;tell(L("task.wait"));
            try{
                string[] words=command.Split(' ');var done=await RunTool(words[0]+" \""+dialog.FileName+"\" "+String.Join(" ",words.Skip(1)));
                tell(training?String.Format(L("runs.training_saved"),RunText(done,"lines"),RunText(done,"worked"),dialog.FileName):String.Format(L("runs.saved"),dialog.FileName));
            }catch(Exception){tell(L("runs.not_saved"));}
        };
        var teach=Press(foot,"runs.training",Role.Second,delegate {save("--training");});teach.HorizontalAlignment=HorizontalAlignment.Stretch;teach.Margin=new Thickness(0);teach.ToolTip=L("runs.training_help");foot.Children.Add(room);
        // ---- one request ----
        Func<string,Dictionary<string,object>,string,UIElement> happened=(id,one,folder)=>{
            string kind=RunText(one,"kind");bool think=kind=="think",failed=RunText(one,"state")=="failed" || RunText(one,"problem")!="";
            var box=new StackPanel();var line=new Grid();foreach(var w in new[]{66d,104d,0d})line.ColumnDefinitions.Add(new ColumnDefinition {Width=w==0?new GridLength(1,GridUnitType.Star):new GridLength(w)});
            var at=new TextBlock {Text=RunSeconds(RunNumber(one,"at")),FontSize=14,Foreground=Ink(InkSoft),Margin=new Thickness(0,3,0,0)};line.Children.Add(at);
            var sign=MemoryBadge(L("runs.kind."+kind),think?"Chosen":kind=="fix"||failed?"warn":kind=="act"?"info":"Side",think?"Accent":kind=="fix"||failed?"warnText":kind=="act"?"infoText":InkSoft);sign.HorizontalAlignment=HorizontalAlignment.Left;sign.VerticalAlignment=VerticalAlignment.Top;((TextBlock)sign.Child).FontSize=13;Grid.SetColumn(sign,1);line.Children.Add(sign);
            var words=new StackPanel();Grid.SetColumn(words,2);line.Children.Add(words);
            string title=think?RunText(one,"said"):RunText(one,"title"),state=RunText(one,"thinking_state");if(title=="")title=L("runs.nothing_said");
            words.Children.Add(Words(title,15,InkMain,kind=="act"));string about=think?RunText(one,"thought"):RunText(one,"place");if(about!="")words.Children.Add(RunPlain(about,14,InkSoft,2));
            var facts=new List<string>();if(think){facts.Add(RunText(one,"model"));if(RunNumber(one,"output_tokens")>0)facts.Add(String.Format(L("runs.tokens"),Number((long)RunNumber(one,"input_tokens")),Number((long)RunNumber(one,"output_tokens"))));if(RunRaw(one,"first")!=null)facts.Add(String.Format(L("runs.first"),RunSeconds(RunNumber(one,"first"))));if(state!="kept")facts.Add(L("runs.thinking."+state));}
            else if(kind!="fix"){facts.Add(L("runs.way."+RunText(one,"way")));if(failed)facts.Add(L("runs.step_failed"));}
            if(RunRaw(one,"seconds")!=null)facts.Insert(0,RunSeconds(RunNumber(one,"seconds")));if(RunText(one,"problem")!="")facts.Add(RunText(one,"problem"));
            if(facts.Count>0)words.Children.Add(RunPlain(String.Join(" · ",facts),13,InkSoft,2));
            var more=new StackPanel {Visibility=Visibility.Collapsed,Margin=new Thickness(180,0,10,12)};bool made=false;
            RunHead(box,line,L("runs.kind."+kind)+". "+title,delegate {
                more.Visibility=more.Visibility==Visibility.Visible?Visibility.Collapsed:Visibility.Visible;if(made)return;made=true;
                var parts=new WrapPanel();more.Children.Add(parts);var text=new TextBox {IsReadOnly=true,TextWrapping=TextWrapping.Wrap,AcceptsReturn=true,FontSize=13,MaxHeight=380,Padding=new Thickness(12),Background=Ink(Side),Foreground=Ink(InkMain),BorderBrush=Ink(Hairline),VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Visibility=Visibility.Collapsed};more.Children.Add(text);
                foreach(var name in RunText(one,"parts").Split(new[]{", "},StringSplitOptions.RemoveEmptyEntries)){
                    string part=name;var b=Press(parts,"runs.part."+part,Role.Soft,async delegate {
                        text.Visibility=Visibility.Visible;text.Text=L("task.wait");
                        try{var got=await RunTool("--part "+id+" "+RunText(one,"id")+" "+part);text.Text=RunText(got,"text");if(text.Text=="")text.Text=L("runs.empty_part");}catch(Exception){text.Text=L("runs.not_read");}
                        text.FlowDirection=RightToLeft(text.Text)?FlowDirection.RightToLeft:FlowDirection.LeftToRight;AutomationProperties.SetName(text,L("runs.part."+part));text.ScrollToHome();
                    });b.FontSize=14;b.MinHeight=40;
                }
                foreach(string name in RunText(one,"pictures").Split(new[]{", "},StringSplitOptions.RemoveEmptyEntries))RunPicture(more,Path.Combine(folder,name),L("runs.picture"),420);
                if(RunNumber(one,"pictures_lost")>0)more.Children.Add(RunPlain(L("runs.pictures_lost"),13,InkSoft,6));
            });
            box.Children.Add(more);return box;
        };
        Func<Dictionary<string,object>,UIElement> lesson=one=>{
            var box=new StackPanel {Margin=new Thickness(0,12,0,0)};string kind=RunText(one,"kind"),status=RunText(one,"status");
            box.Children.Add(Words(String.Format(L("runs.learned."+kind),RunText(one,"title")),16,InkMain,true));
            if(RunText(one,"text")!=""){var t=RunPlain(RunText(one,"text"),14,InkSoft,2);box.Children.Add(t);}
            if(RunText(one,"field")!="")box.Children.Add(RunPlain(String.Format(L("runs.learned.field"),RunText(one,"field")),14,InkSoft,2));
            box.Children.Add(RunPlain(L(status=="active" || status=="learned"?"runs.learned.on":"runs.learned.off")+" · "+String.Format(L("memory.counts"),RunText(one,"ok"),RunText(one,"fail")),14,InkMain,4));
            var uses=RunRows(one,"uses");box.Children.Add(RunPlain(uses.Count==0?L("runs.learned.unused"):String.Format(L("runs.learned.used"),uses.Count),14,uses.Count==0?InkSoft:"Accent",4));
            foreach(var use in uses){var u=use;var inside=new DockPanel();var b=RunBadge(u);DockPanel.SetDock(b,Dock.Right);inside.Children.Add(b);var text=new StackPanel();text.Children.Add(Words(RunText(u,"request"),14,InkMain));text.Children.Add(RunPlain(RunWhen(u)+" · "+RunModel(u),13,InkSoft));inside.Children.Add(text);RunHead(box,inside,RunText(u,"request"),delegate {runsOpen(RunText(u,"turn"));}).Margin=new Thickness(-10,2,0,0);}
            return box;
        };
        Action<Dictionary<string,object>> showOne=data=>{
            var run=RunRaw(data,"run") as Dictionary<string,object>;string id=RunText(run,"turn"),folder=RunText(data,"folder");body.Children.Clear();scroll.ScrollToTop();
            var head=new StackPanel();var title=Words(RunText(run,"request"),22,InkMain,true);var row=new DockPanel();var mark=RunBadge(run);mark.VerticalAlignment=VerticalAlignment.Top;mark.Margin=new Thickness(12,5,0,0);DockPanel.SetDock(mark,Dock.Right);row.Children.Add(mark);row.Children.Add(title);head.Children.Add(row);
            head.Children.Add(RunPlain(RunWhen(run)+" · "+L((RunRaw(run,"spoken") as bool?)==true?"runs.spoken":"runs.typed")+" · "+RunName("runs.result.",RunText(run,"result")),14,InkSoft,4));
            if(RunText(run,"note")!="" || RunText(run,"kinds")!="")head.Children.Add(RunPlain(L("runs.you_said")+" "+String.Join(" · ",RunText(run,"kinds").Split(new[]{", "},StringSplitOptions.RemoveEmptyEntries).Select(k=>L("rate.kind."+k)).Concat(new[]{RunText(run,"note")}).Where(x=>x!="")),14,InkMain,6));
            foreach(string which in new[]{"given","shown"}){
                var files=RunText(data,which).Split(new[]{", "},StringSplitOptions.RemoveEmptyEntries);if(files.Length==0)continue;
                head.Children.Add(RunPlain(L("runs.pictures_"+which),14,InkSoft,8));var beside=new WrapPanel();head.Children.Add(beside);foreach(var name in files)RunPicture(beside,Path.Combine(folder,name),L("runs.pictures_"+which),150);
            }
            if(RunText(run,"answer")!=""){var said=RunPlain(DisplayMessage(RunText(run,"answer")),15,InkMain,10);said.MaxHeight=130;said.TextTrimming=TextTrimming.CharacterEllipsis;head.Children.Add(said);}
            var buttons=new WrapPanel {Margin=new Thickness(0,12,0,-8)};head.Children.Add(buttons);
            if(RunRaw(run,"worked")==null && RunRaw(run,"running")==null){
                var ask=Words(L("rate.question"),15,InkMain,true);ask.VerticalAlignment=VerticalAlignment.Center;ask.Margin=new Thickness(0,0,10,8);buttons.Children.Add(ask);
                foreach(bool good in new[]{true,false}){bool worked=good;Press(buttons,good?"rate.yes":"rate.no",Role.Soft,async delegate {
                    if(setupProcess!=null || child!=null){tell(L("task.wait"));return;}string result="";try{result=await SetupJob(PythonPath(),new {strings=labels,apiKey="",mode="taskFeedback",turn=id,worked=worked},new TextBlock());}catch(Exception){}
                    if(result!="saved"){tell(L("rate.not_saved"));return;}read=DateTime.MinValue;draw();runsOpen(id);
                });}
            }
            Press(buttons,"runs.save",Role.Second,delegate {save("--export "+id);});body.Children.Add(RunCard(head));
            // The model stands out: it is what differs most often between two tries.
            var model=new StackPanel();model.Children.Add(Words(L("runs.model"),14,InkSoft));model.Children.Add(Words(RunText(run,"model")==""?L("runs.no_model"):RunText(run,"model"),20,InkMain,true));
            var from=new[]{RunText(run,"provider"),RunText(run,"upstream"),RunText(run,"engine"),RunText(run,"number_type"),RunText(run,"file"),RunText(run,"effort")==""?"":String.Format(L("runs.effort"),RunText(run,"effort"))}.Where(x=>x!="").Distinct();if(from.Any())model.Children.Add(RunPlain(String.Join(" · ",from),14,InkSoft,2));
            var numbers=new WrapPanel {Margin=new Thickness(0,12,0,0)};model.Children.Add(numbers);
            Action<string,string> number=(key,value)=>{var c=new StackPanel {Margin=new Thickness(0,0,34,4)};c.Children.Add(Words(value,20,InkMain,true));c.Children.Add(Words(L(key),13,InkSoft));numbers.Children.Add(c);};
            number("runs.fact.seconds",RunSeconds(RunNumber(run,"seconds")));number("runs.fact.calls",RunText(run,"calls"));number("runs.fact.steps",RunText(run,"steps"));if(RunNumber(run,"failed")>0)number("runs.fact.failed",RunText(run,"failed"));if(RunNumber(run,"fixes")>0)number("runs.fact.fixes",RunText(run,"fixes"));
            number("runs.fact.input",Number((long)RunNumber(run,"input")));number("runs.fact.output",Number((long)RunNumber(run,"output")));if(RunNumber(run,"cost")>0)number("runs.fact.cost",Money(RunNumber(run,"cost")));
            var folds=new WrapPanel {Margin=new Thickness(-14,6,0,-8)};var shown=new TextBox {IsReadOnly=true,TextWrapping=TextWrapping.Wrap,FontSize=13,MaxHeight=320,Padding=new Thickness(12),Background=Ink(Side),Foreground=Ink(InkMain),BorderBrush=Ink(Hairline),VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Visibility=Visibility.Collapsed,Margin=new Thickness(0,8,0,0)};string now="";
            foreach(string key in new[]{"settings","situation","engine"}){string what=key;if(RunText(data,what)=="")continue;Press(folds,"runs."+what,Role.Quiet,delegate {now=now==what?"":what;shown.Text=now==""?"":RunText(data,now);AutomationProperties.SetName(shown,L("runs."+what));shown.Visibility=now==""?Visibility.Collapsed:Visibility.Visible;});}
            model.Children.Add(folds);model.Children.Add(shown);body.Children.Add(RunCard(model));
            var learned=RunRows(data,"learned");var lessons=new StackPanel();lessons.Children.Add(Words(L("runs.learned"),18,InkMain,true));
            if(learned.Count==0)lessons.Children.Add(RunPlain(L(RunRaw(run,"worked")==null?"runs.learned.no_answer":"runs.learned.nothing"),14,InkSoft,4));foreach(var one in learned)lessons.Children.Add(lesson(one));
            var known=RunRows(data,"remembered");if(known.Count>0){
                var h=Words(L("runs.remembered"),16,InkMain,true);h.Margin=new Thickness(0,16,0,2);lessons.Children.Add(h);var rest=new StackPanel();int n=0;
                foreach(var one in known){var t=RunPlain(RunName("runs.from.",RunText(one,"kind"))+": "+RunText(one,"title")+(RunText(one,"text")==""?"":"\n"+RunText(one,"text")),14,InkSoft,4);t.MaxHeight=66;t.TextTrimming=TextTrimming.CharacterEllipsis;(n++<4?lessons:rest).Children.Add(t);}
                if(n>4){rest.Visibility=Visibility.Collapsed;Button b=null;b=Press(lessons,"mem.more",Role.Quiet,delegate {rest.Visibility=Visibility.Visible;b.Visibility=Visibility.Collapsed;});b.HorizontalAlignment=HorizontalAlignment.Left;b.Margin=new Thickness(-14,4,0,0);lessons.Children.Add(rest);}
            }
            body.Children.Add(RunCard(lessons));
            var alike=RunRows(data,"alike");if(alike.Count>0){
                var others=new StackPanel();others.Children.Add(Words(L("runs.alike"),18,InkMain,true));others.Children.Add(RunPlain(L("runs.alike_help"),14,InkSoft,2));int n=0;
                foreach(var one in alike.Take(8)){var other=one;var line=new DockPanel {Margin=new Thickness(0,n++==0?10:6,0,0)};var b=new WrapPanel {VerticalAlignment=VerticalAlignment.Center};Press(b,"runs.compare",Role.Soft,delegate {compare(id,RunText(other,"turn"));}).Margin=new Thickness(10,0,0,0);DockPanel.SetDock(b,Dock.Right);line.Children.Add(b);var m=RunBadge(other);DockPanel.SetDock(m,Dock.Right);line.Children.Add(m);
                    var text=new StackPanel();text.Children.Add(Words(RunModel(other),15,InkMain,true));text.Children.Add(RunPlain(RunWhen(other)+" · "+RunSeconds(RunNumber(other,"seconds"))+" · "+String.Format(L("runs.steps"),RunText(other,"steps"))+((RunRaw(other,"same") as bool?)==true?"":" · "+RunText(other,"request")),13,InkSoft));line.Children.Add(text);others.Children.Add(line);}
                body.Children.Add(RunCard(others));
            }
            var story=new StackPanel();story.Children.Add(Words(L("runs.story"),18,InkMain,true));var help=RunPlain(L("runs.story_help"),14,InkSoft,2);help.Margin=new Thickness(0,2,0,8);story.Children.Add(help);
            foreach(var one in RunRows(data,"timeline")){var item=(FrameworkElement)happened(id,one,folder);item.Margin=new Thickness(-10,0,-10,0);story.Children.Add(item);}body.Children.Add(RunCard(story));
        };
        // ---- two requests side by side ----
        Func<string,string,string> valued=(key,raw)=>raw==""?L("runs.unknown"):key=="worked"?L(raw=="True"?"runs.yes":"runs.no"):key=="result"?RunName("runs.result.",raw):key=="seconds" || key=="first"?RunSeconds(Double.Parse(raw,CultureInfo.InvariantCulture)):key=="cost"?Money(Double.Parse(raw,CultureInfo.InvariantCulture)):key=="spoken"?L(raw=="True"?"runs.spoken":"runs.typed"):key=="thinking"?RunName("runs.thinking.",raw):raw;
        Action<Grid,string,string,string,bool,bool> pair=(table,name,a,b,same,strong)=>{
            int at=table.RowDefinitions.Count;table.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
            if(!same){var back=new Border {Background=Ink("warn"),CornerRadius=new CornerRadius(8),Margin=new Thickness(-8,1,-8,1)};Grid.SetRow(back,at);Grid.SetColumnSpan(back,3);table.Children.Add(back);}
            int c=0;foreach(var text in new[]{name,a,b}){var t=Words(text,c==0?14:15,c==0?InkSoft:InkMain,strong && c>0);t.Margin=new Thickness(0,6,14,6);Grid.SetRow(t,at);Grid.SetColumn(t,c++);table.Children.Add(t);}
        };
        Func<double,Grid> tableOf=first=>{var g=new Grid {Margin=new Thickness(0,10,0,0)};foreach(var w in new[]{first,0d,0d})g.ColumnDefinitions.Add(new ColumnDefinition {Width=w>0?new GridLength(w):new GridLength(1,GridUnitType.Star)});return g;};
        compare=async (one,two)=>{
            int mine=++asked;body.Children.Clear();body.Children.Add(RunPlain(L("task.wait"),15,InkSoft));Dictionary<string,object> data;
            try{data=await RunTool("--compare "+one+" "+two);}catch(Exception){if(mine==asked){body.Children.Clear();body.Children.Add(RunPlain(L("runs.not_read"),15,InkSoft));}return;}
            if(mine!=asked)return;body.Children.Clear();scroll.ScrollToTop();var a=RunRaw(data,"a");var b=RunRaw(data,"b");
            var bar=new WrapPanel();Press(bar,"runs.back",Role.Second,delegate {runsOpen(one);});Press(bar,"runs.save_both",Role.Second,delegate {save("--export "+one+" "+two);});body.Children.Add(bar);
            var head=new StackPanel();head.Children.Add(Words(L("runs.compared"),22,InkMain,true));var parted=RunNumber(data,"parted");head.Children.Add(RunPlain(parted>0?String.Format(L("runs.parted"),parted):L("runs.not_parted"),16,InkMain,6));
            var names=tableOf(150);pair(names,"",RunModel(a),RunModel(b),true,true);pair(names,L("runs.fact.stamp"),RunWhen(a),RunWhen(b),true,false);head.Children.Add(names);
            foreach(var f in RunRows(data,"facts").Where(x=>(RunRaw(x,"same") as bool?)!=true)){string key=RunText(f,"key");if(key!="model")pair(names,L("runs.fact."+key),valued(key,RunText(f,"a")),valued(key,RunText(f,"b")),false,key=="worked");}
            if((RunRaw(data,"rules_same") as bool?)!=true)pair(names,L("runs.fact.rules"),"",L("runs.rules_differ"),false,false);body.Children.Add(RunCard(head));
            var story=new StackPanel();story.Children.Add(Words(L("runs.steps_beside"),18,InkMain,true));var table=tableOf(50);int n=0;
            foreach(var p in RunRows(data,"steps")){n++;Func<object,string> step=s=>s==null?L("runs.no_step"):RunText(s,"title")+(RunText(s,"place")==""?"":"\n"+RunText(s,"place"))+"\n"+L("runs.way."+RunText(s,"way"))+" · "+RunSeconds(RunNumber(s,"seconds"))+((RunRaw(s,"failed") as bool?)==true?" · "+L("runs.step_failed"):"");pair(table,n.ToString(),step(RunRaw(p,"a")),step(RunRaw(p,"b")),(RunRaw(p,"same") as bool?)==true,false);}
            story.Children.Add(n==0?(UIElement)RunPlain(L("runs.no_steps"),14,InkSoft,6):table);body.Children.Add(RunCard(story));
            var switches=RunRows(data,"switches");if(switches.Count>0){var more=new StackPanel();more.Children.Add(Words(L("runs.switches"),18,InkMain,true));var grid=tableOf(200);foreach(var s in switches)pair(grid,RunText(s,"name"),RunText(s,"a")=="null"?L("runs.unknown"):RunText(s,"a"),RunText(s,"b")=="null"?L("runs.unknown"):RunText(s,"b"),true,false);more.Children.Add(grid);body.Children.Add(RunCard(more));}
        };
        runsOpen=async id=>{
            int mine=++asked;open=id;draw();if(body.Children.Count==0)body.Children.Add(RunPlain(L("task.wait"),15,InkSoft));
            try{var data=await RunTool("--view "+id);if(mine==asked)showOne(data);}catch(Exception){status.Text=L("runs.not_read");if(mine==asked){body.Children.Clear();body.Children.Add(RunPlain(L("runs.not_read"),15,InkSoft));}}
        };
        // ---- the list ----
        Action cards=()=>{
            list.Children.Clear();filters.Children.Clear();
            foreach(string key in new[]{"all","yes","no","stopped"}){string kind=key;var b=Press(filters,"runs.filter."+kind,filter==kind?Role.Primary:Role.Soft,delegate {filter=kind;most=40;draw();});b.MinHeight=40;b.FontSize=14;b.Padding=new Thickness(12,4,12,4);b.Margin=new Thickness(0,0,6,8);}
            var words=find.Text.Split(new[]{' '},StringSplitOptions.RemoveEmptyEntries);
            var found=all.Where(r=>(filter=="all" || filter=="stopped" && RunText(r,"result")=="stopped" || filter==(RunText(r,"worked")=="True"?"yes":RunText(r,"worked")=="False"?"no":"")) && words.All(w=>(RunText(r,"request")+" "+RunText(r,"model")+" "+RunText(r,"note")).IndexOf(w,StringComparison.OrdinalIgnoreCase)>=0)).ToList();
            if(found.Count==0)list.Children.Add(RunPlain(L(reading?"task.wait":"runs.none"),15,InkSoft,8));
            foreach(var r in found.Take(most)){
                var row=r;string id=RunText(row,"turn");var inside=new StackPanel();var line=new DockPanel();var mark=RunBadge(row);DockPanel.SetDock(mark,Dock.Right);line.Children.Add(mark);line.Children.Add(new TextBlock {Text=RunWhen(row),FontSize=13,Foreground=Ink(InkSoft),VerticalAlignment=VerticalAlignment.Center});inside.Children.Add(line);
                var text=Words(RunText(row,"request")==""?L("runs.no_words"):RunText(row,"request"),15,InkMain,true);text.MaxHeight=42;text.TextTrimming=TextTrimming.CharacterEllipsis;text.Margin=new Thickness(0,5,0,3);inside.Children.Add(text);inside.Children.Add(Words(RunLine(row),13,InkSoft));
                var b=RunHead(list,inside,RunText(row,"request")+". "+RunModel(row)+". "+((TextBlock)mark.Child).Text,delegate {runsOpen(id);});b.Background=Ink(id==open?"Chosen":"Page");b.Padding=new Thickness(14,10,14,10);b.Margin=new Thickness(3,0,3,8);
            }
            if(found.Count>most)Press(list,"runs.more",Role.Quiet,delegate {most+=40;draw();});
        };
        draw=async ()=>{
            cards();if(reading || (DateTime.UtcNow-read).TotalSeconds<4)return;reading=true;read=DateTime.UtcNow;if(all.Count==0)cards();
            try{var data=await RunTool("--list");all=RunRows(data,"runs");tell(String.Format(L("runs.room"),(RunNumber(data,"bytes")/1e6).ToString("0",CultureInfo.InvariantCulture)));}catch(Exception){status.Text=L("runs.not_read");tell(L("runs.not_read"));}
            reading=false;cards();if(open=="" && all.Count>0 && runsWindow!=null)runsOpen(RunText(all[0],"turn"));
        };
        find.TextChanged+=delegate {most=40;cards();};win.Activated+=delegate {if(all.Count>0)draw();};win.PreviewKeyDown+=(o,e)=>{if(e.Key==Key.Escape)win.Close();};
        win.Closed+=delegate {runsWindow=null;runsOpen=null;asked++;};win.Show();draw();if(open!="")runsOpen(open);
    }
}
