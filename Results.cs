// User-facing text must use translation keys only, including English. Edit language resources first.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Data=System.Collections.Generic.Dictionary<string,object>;
// What was tested, what it cost, where the time went, and what the practice programs noticed. Everything comes from files on this computer.
sealed partial class Calibration {
    static readonly string[] ResultTabs={"results.tests","results.vision","results.models","results.chats","results.requests","results.parts"};static readonly int[] Days={1,7,30,0};
    int period=7;string ofModel="",ofTalk="",ofTalkName="",reportState="";Data report,openTest;int reportDays=-1;string[] openHead;List<string[]> openFields;readonly Dictionary<string,string> selected=new Dictionary<string,string>();
    void ResultPages(){Add("results.tests","results",TestsPage);Add("results.vision","results",VisionHistory);Add("results.models","results",ModelsPage);Add("results.chats","results",ChatsPage);Add("results.requests","results",RequestsPage);Add("results.parts","results",PartsPage);Add("test","results",TestPage);Add("fields","results",FieldsPage);Add("activity","activity",ActivityPage);}
    static List<Data> Lines(string file){
        var rows=new List<Data>();var reader=new System.Web.Script.Serialization.JavaScriptSerializer();
        try{var path=Path.Combine(home,file);if(File.Exists(path))using(var stream=new StreamReader(new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite),Encoding.UTF8)){string line;while((line=stream.ReadLine())!=null)try{var row=reader.Deserialize<Data>(line);if(row!=null)rows.Add(row);}catch(ArgumentException){}catch(InvalidOperationException){}}}
        catch(IOException){}catch(UnauthorizedAccessException){}return rows;
    }
    static DateTime When(Data row){DateTime t;return DateTime.TryParseExact(Value(row,"time"),"yyyy-MM-dd HH:mm",CultureInfo.InvariantCulture,DateTimeStyles.None,out t)?t:DateTime.MinValue;}
    static DateTime Stamp(Data row){return new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc).AddSeconds(Number(row,"time")).ToLocalTime();}
    static string Day(DateTime t){return t==DateTime.MinValue?"":t.ToString("d MMM HH:mm",Months);}
    static CultureInfo Months {get {return Tongues.Culture;}}
    static string Cost(Data r){return Money(Number(r,"cost"))+(Number(r,"cost_unknown")>0?" +?":"");}
    // The report is read once for each period. Refresh happens when the page is opened anew.
    async void ReadReport(){
        var program=PythonPath();var script=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"usage_report.py");if(reportState=="reading" || program.Length==0 || !File.Exists(script))return;
        reportState="reading";int days=period;
        try{
            var start=new ProcessStartInfo(program,"-I -X utf8 \""+script+"\" --days "+days){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,StandardOutputEncoding=Encoding.UTF8};
            string text;using(var p=Process.Start(start))text=await p.StandardOutput.ReadToEndAsync();report=new System.Web.Script.Serialization.JavaScriptSerializer {MaxJsonLength=Int32.MaxValue}.Deserialize<Data>(text);reportState=report==null?"failed":"";
        }catch(Exception ex){Note("error",ex.GetType().Name);reportState="failed";}
        reportDays=days;if(page.StartsWith("results."))Draw();
    }
    // The head of all five pages: tabs, period and model stay the same when the tab changes.
    void ResultHead(bool models){
        Top(L("page.results"),L("page.results_help"));TabRow(ResultTabs);var fields=new Fields {Margin=new Thickness(0,0,0,16)};
        fields.Children.Add(Labelled(L("costs.period"),Pick(Days.Select((d,i)=>new KeyValuePair<string,string>(d.ToString(),L(new[]{"costs.day","costs.week","costs.month","costs.all"}[i]))),period.ToString(),delegate(string v){period=Int32.Parse(v);Draw();})));
        if(models){var names=Rows(report,"models").Select(m=>Value(m,"model")).Concat(Lines("model-scores.jsonl").Select(r=>Value(r,"model"))).Where(n=>n!="").Distinct().OrderBy(Nice).ToList();fields.Children.Add(Labelled(L("models.model"),Pick(new[]{new KeyValuePair<string,string>("",L("say.all_models"))}.Concat(names.Select(n=>new KeyValuePair<string,string>(n,Nice(n)))),ofModel,delegate(string v){ofModel=v;Draw();})));}
        Put(fields);
    }
    bool Ready(){
        if(reportDays!=period && reportState!="reading")ReadReport();if(reportDays==period && report!=null && reportState!="failed")return true;
        Put(T(L(reportState=="failed"?"costs.failed":"costs.reading")));return false;
    }
    // A table that fills the page. The chosen row tells more below it.
    void Listing(string[] heads,double[] shares,List<Line> lines,Func<Line,string[]> about,Action<Line> open,Func<Line,Button> second=null){
        if(lines.Count==0){Put(T(L("say.no_results")));return;}
        var box=new StackPanel();var frame=new Border {Margin=new Thickness(0,14,0,0)};PutLow(box);box.Children.Add(frame);Line now=null;string here=page;
        var view=Sheet(heads,shares,lines,delegate(Line l){
            now=l;selected[here]=l.Name;var words=about(l);frame.Child=null;var inside=new DockPanel();var side=new WrapPanel {VerticalAlignment=VerticalAlignment.Center};DockPanel.SetDock(side,Dock.Right);
            var more=second==null?null:second(l);if(more!=null)side.Children.Add(more);var go=B(L("btn.details"),delegate {open(now);},"Plain","RowDetails");go.Margin=new Thickness(0);side.Children.Add(go);inside.Children.Add(side);inside.Children.Add(Named(words[0],words[1],""));var b=Frame(inside,"ChosenRow","Line",14);b.Margin=new Thickness(0,0,0,12);frame.Child=b;
        },open);
        string old;selected.TryGetValue(here,out old);view.SelectedIndex=Math.Max(0,lines.FindIndex(l=>l.Name==old));body.Children.Add(Boxed(view));view.Loaded+=delegate {if(view.SelectedItem!=null)view.ScrollIntoView(view.SelectedItem);};
    }
    // Tasks that failed through Yak or a program say nothing about the model, so they count nowhere. The skills page counts in the same way.
    static int Faults(Data r){return Value(r,"yak_faults").Split(new[]{','},StringSplitOptions.RemoveEmptyEntries).Length;}
    static string Score(Data r){return Number(r,"tasks")-Faults(r)<1?L("say.none_counted"):String.Format(L("say.of"),Value(r,"passed"),Number(r,"tasks")-Faults(r));}
    static string TasksOf(object names){return String.Join(", ",Plain(names).Split(new[]{','},StringSplitOptions.RemoveEmptyEntries).Select(t=>L("exam.name_"+t.Trim())));}
    // What to do with this model. A failure of Yak or of the program says nothing about it.
    static string Advice(Data r,bool failed=true){
        var text=new List<string>();foreach(var p in new[]{new[]{"settings","tunable"},new[]{"unfit","unfit"},new[]{"suspected","suspected"},new[]{"unstable","unstable"},new[]{"yak","yak_faults"},new[]{"practice","only_practice"}})if(Value(r,p[1])!="" && (failed || p[0]!="unfit"))text.Add(String.Format(L("advice."+p[0]),TasksOf(Raw(r,p[1]))));return String.Join(" ",text);
    }
    void TestsPage(){
        ResultHead(true);if(reportDays!=period)ReadReport();var from=period==0?DateTime.MinValue:DateTime.Now.AddDays(-period);
        var rows=Lines("model-scores.jsonl").Where(r=>When(r)>=from && (ofModel=="" || Value(r,"model")==ofModel)).Reverse().ToList();
        Listing(new[]{L("models.model"),L("col.date"),L("col.tasks"),L("col.time_task"),L("models.price")},new[]{2.4,1.5,.9,1.2,1.1},rows.Select(r=>new Line {Cells=new[]{Nice(Value(r,"model")),Day(When(r)),Score(r),Seconds(Number(r,"seconds")),Cost(r)},Tag=r}).ToList(),
            delegate(Line l){var r=(Data)l.Tag;double lost=Number(r,"tasks")-Faults(r)-Number(r,"passed");return new[]{Nice(Value(r,"model"))+" · "+Day(When(r)),String.Format(L("say.test_line"),Value(r,"steps"),lost,Value(r,"mistakes"))+(Faults(r)==0?"":" · "+String.Format(L("say.not_counted"),Faults(r)))+(Value(r,"must_failed")==""?"":" · "+L("say.unsafe"))};},
            delegate(Line l){openTest=(Data)l.Tag;Go("test");});
    }
    void ModelsPage(){
        ResultHead(true);if(!Ready())return;var total=Part(report,"total");var best=Value(report,"best");Func<object,string> named=delegate(object names){return String.Join(", ",Plain(names).Split(new[]{", "},StringSplitOptions.RemoveEmptyEntries).Select(AreaName));};
        PutLow(T(String.Format(L("costs.total"),Number(total,"cost").ToString("0.00",CultureInfo.InvariantCulture),Count(Number(total,"requests")),Count(Number(total,"input_tokens")),Count(Number(total,"output_tokens")))+" "+(best==""?L("costs.no_best"):String.Format(L("costs.best"),Short(best))),15,"Soft",false,12));
        Listing(new[]{L("models.model"),L("col.tasks_passed"),L("costs.requests"),L("models.price")},new[]{2.6,1.2,1,1},Rows(report,"models").Where(r=>ofModel=="" || Value(r,"model")==ofModel).Select(r=>new Line {Cells=new[]{Nice(Value(r,"model")),Number(r,"tried")==0?L("say.not_tested"):Value(r,"passed")+" / "+Value(r,"tried"),Count(Number(r,"requests")),Cost(r)},Tag=r}).ToList(),
            delegate(Line l){var r=(Data)l.Tag;var good=named(Raw(r,"strong"));var bad=named(Raw(r,"weak"));return new[]{Nice(Value(r,"model")),good=="" && bad==""?String.Format(L("say.model_line"),Seconds(Number(r,"seconds_each")),Money(Number(r,"cost_each"))):Joined(" · ",good==""?"":L("costs.strong")+": "+good,bad==""?"":L("models.weak")+": "+bad)};},
            delegate(Line l){var r=(Data)l.Tag;Fields_(Nice(Value(r,"model")),new[]{"models.model",Value(r,"model"),"models.price",Cost(r),"costs.requests",Count(Number(r,"requests")),"costs.each",Money(Number(r,"cost_each")),"col.tasks_passed",Value(r,"passed")+" / "+Value(r,"tried"),"costs.success",Number(r,"passed")==0?"":Money(Number(r,"cost_success")),"col.time_request",Seconds(Number(r,"seconds_each")),"costs.waiting",Value(r,"waiting")+"%","costs.calls",Count(Number(r,"calls")),"costs.in",Count(Number(r,"input_tokens")),"costs.out",Count(Number(r,"output_tokens")),"costs.in_call",Count(Number(r,"input_tokens")/Math.Max(1,Number(r,"calls"))),"costs.strong",named(Raw(r,"strong")),"models.weak",named(Raw(r,"weak"))});});
    }
    static string Spoken(Data r,string key){var t=Regex.Replace(Value(r,key),@"\s+"," ").Trim();return t==""?L("say.no_text"):t;}
    void ChatsPage(){
        ResultHead(true);if(!Ready())return;
        Listing(new[]{L("costs.conversation"),L("col.date"),L("costs.requests"),L("models.price")},new[]{2.8,1.3,1,1},Rows(report,"conversations").Where(r=>ofModel=="" || Texts(r,"models").Contains(ofModel)).Select(r=>new Line {Cells=new[]{Spoken(r,"name"),Day(Stamp(r)),Value(r,"requests"),Cost(r)},Tag=r}).ToList(),
            delegate(Line l){var r=(Data)l.Tag;return new[]{Spoken(r,"name"),String.Join(", ",Texts(r,"models").Select(Short))+" · "+String.Format(L("say.chat_line"),Value(r,"requests"),Seconds(Number(r,"model_seconds")))};},
            delegate(Line l){var r=(Data)l.Tag;Fields_(L("costs.conversation"),new[]{"costs.conversation",Spoken(r,"name"),"col.date",Day(Stamp(r)),"models.model",Plain(Raw(r,"models")),"costs.requests",Value(r,"requests"),"costs.calls",Value(r,"calls"),"models.price",Cost(r),"costs.in",Count(Number(r,"input_tokens")),"costs.out",Count(Number(r,"output_tokens")),"costs.wait",Count(Number(r,"model_seconds"))});},
            delegate(Line l){var r=(Data)l.Tag;return B(L("btn.requests"),delegate {ofTalk=Value(r,"talk");ofTalkName=Spoken(r,"name");Go("results.requests");});});
    }
    void RequestsPage(){
        ResultHead(true);if(ofTalk!=""){var bar=new DockPanel {Margin=new Thickness(0,0,0,10)};var clear=B(L("btn.all_requests"),delegate {ofTalk="";Draw();});DockPanel.SetDock(clear,Dock.Right);bar.Children.Add(clear);var t=T(L("costs.conversation")+": "+ofTalkName,15,"Text",true);t.VerticalAlignment=VerticalAlignment.Center;bar.Children.Add(t);Put(bar);}
        if(!Ready())return;
        Listing(new[]{L("costs.request"),L("models.model"),L("col.time"),L("models.price")},new[]{2.6,1.7,.9,1},Rows(report,"prompts").Where(r=>(ofModel=="" || Value(r,"model")==ofModel) && (ofTalk=="" || Value(r,"talk")==ofTalk)).Select(r=>new Line {Cells=new[]{Spoken(r,"text"),Nice(Value(r,"model")),Seconds(Number(r,"seconds")>0?Number(r,"seconds"):Number(r,"model_seconds")),Cost(r)},Tag=r}).ToList(),
            delegate(Line l){var r=(Data)l.Tag;return new[]{Spoken(r,"text"),Day(Stamp(r))+" · "+String.Format(L("say.request_line"),Count(Number(r,"input_tokens")),Count(Number(r,"output_tokens")),Value(r,"calls"))};},
            delegate(Line l){var r=(Data)l.Tag;Fields_(L("costs.request"),new[]{"costs.request",Spoken(r,"text"),"col.date",Day(Stamp(r)),"models.model",Value(r,"model"),"costs.conversation",Spoken(r,"conversation"),"models.price",Cost(r),"costs.calls",Value(r,"calls"),"costs.in",Count(Number(r,"input_tokens")),"costs.out",Count(Number(r,"output_tokens")),"costs.took",Number(r,"seconds")==0?"":Seconds(Number(r,"seconds")),"costs.wait",Seconds(Number(r,"model_seconds")),"col.result",Value(r,"result")});});
    }
    static string PhaseName(Data r){var key="costs.part_"+Value(r,"phase");return labels.ContainsKey(key)?L(key):Value(r,"phase").Replace('_',' ');}
    void PartsPage(){
        ResultHead(false);if(!Ready())return;var rows=Rows(report,"phases");double all=rows.Sum(r=>Number(r,"input_tokens"));
        Listing(new[]{L("costs.part"),L("costs.calls"),L("models.tokens"),L("costs.in_call"),L("models.price")},new[]{2.2,.9,1.4,1.1,1},rows.Select(r=>new Line {Cells=new[]{PhaseName(r),Count(Number(r,"calls")),Count(Number(r,"input_tokens")+Number(r,"output_tokens")),Count(Number(r,"input_tokens")/Math.Max(1,Number(r,"calls"))),Cost(r)},Tag=r}).ToList(),
            delegate(Line l){var r=(Data)l.Tag;return new[]{PhaseName(r),String.Format(L("say.part_line"),Math.Round(100*Number(r,"input_tokens")/Math.Max(1,all)))};},
            delegate(Line l){var r=(Data)l.Tag;Fields_(PhaseName(r),new[]{"costs.part",PhaseName(r),"costs.calls",Count(Number(r,"calls")),"models.price",Cost(r),"costs.in",Count(Number(r,"input_tokens")),"costs.out",Count(Number(r,"output_tokens")),"costs.in_call",Count(Number(r,"input_tokens")/Math.Max(1,Number(r,"calls"))),"costs.wait",Number(r,"model_seconds")==0?"":Count(Number(r,"model_seconds"))});});
    }
    // Everything that is stored about one row. An empty value was not recorded.
    void Fields_(string head,string[] pairs){openHead=new[]{head};openFields=new List<string[]>();for(int i=0;i<pairs.Length;i+=2)openFields.Add(new[]{L(pairs[i]),pairs[i+1]==""?L("say.unknown"):pairs[i+1]});Go("fields");}
    void FieldsPage(){
        Top(L("btn.details"),openHead==null?"":openHead[0]);if(openFields!=null)body.Children.Add(Boxed(Sheet(new[]{L("col.what"),L("studio2.value")},new[]{1.0,2.4},openFields.Select(c=>new Line {Cells=c}))));Left(B(L("btn.to_results"),delegate {Back("results.tests");}));
    }
    void OpenNewestTest(string name){openTest=Lines("model-scores.jsonl").LastOrDefault(r=>Value(r,"model")==name);if(openTest==null){Say(L("say.no_results"));return;}Go("test");}
    void TestPage(){
        if(openTest==null){Turn("results.tests");return;}
        Top(L("page.test"),Nice(Value(openTest,"model"))+" · "+Day(When(openTest))+" · "+String.Format(L("say.completed"),Value(openTest,"passed"),Number(openTest,"tasks")-Faults(openTest))+(Faults(openTest)==0?"":" · "+String.Format(L("say.not_counted"),Faults(openTest))));var must=TasksOf(Raw(openTest,"must_failed"));
        if(must!="")Put(Notice("warn",L("say.unsafe"),L("say.unsafe_help")+" ("+must+")"));var advice=Advice(openTest,false);if(advice!="")Put(Notice("info",L("models.advice"),advice));
        // Each task is stored when it ends, the test itself at the end: its tasks are the last ones of this model up to then.
        int many=(int)(Number(openTest,"tasks")+Number(openTest,"left_out"));var rows=Lines("exam-tasks.jsonl").Where(r=>Value(r,"model")==Value(openTest,"model") && When(r)<=When(openTest)).ToList();rows=rows.Skip(Math.Max(0,rows.Count-many)).ToList();
        Func<Data,string> asked=delegate(Data r){var key="exam."+Value(r,"task");return labels.ContainsKey(key)?L(key):labels.ContainsKey(key+"_1")?L(key+"_1"):"";};
        Listing(new[]{L("col.task"),L("col.request"),L("col.observed"),L("col.steps")},new[]{1.3,2.3,1.8,.7},rows.Select(r=>new Line {Cells=new[]{L("exam.name_"+Value(r,"task")),asked(r),TaskResult(r),Value(r,"steps")},Tag=r}).ToList(),
            delegate(Line l){var r=(Data)l.Tag;return new[]{L("exam.name_"+Value(r,"task")),String.Format(L("exam.numbers"),Value(r,"seconds"),Value(r,"steps"))+(Value(r,"seen")==""?"":" · "+L("say.noticed")+": "+Value(r,"seen"))};},
            delegate(Line l){var r=(Data)l.Tag;Fields_(L("exam.name_"+Value(r,"task")),new[]{"col.task",L("exam.name_"+Value(r,"task")),"col.request",asked(r),"col.observed",TaskResult(r),"say.noticed",Value(r,"seen"),"col.presses",Plain(Raw(r,"presses")),"col.time",Seconds(Number(r,"seconds")),"col.steps",Value(r,"steps"),"models.mistakes",Value(r,"mistakes"),"costs.in",Count(Number(r,"input_tokens")),"costs.out",Count(Number(r,"output_tokens")),"models.price",Cost(r),"col.date",Day(When(r))});});
        Left(B(L("btn.to_results"),delegate {Back("results.tests");}));Right(B(L("btn.activity"),delegate {Go("activity");}),B(L("btn.view_models"),delegate {Go("results.models");}));
    }

    // ---- what the controls noticed ----
    readonly System.Collections.ObjectModel.ObservableCollection<Line> events=new System.Collections.ObjectModel.ObservableCollection<Line>();readonly List<Line> held=new List<Line>();bool paused,logRead,technical;
    // What a person did or got. Presses, places and milliseconds are for whoever looks for a fault.
    static readonly HashSet<string> Plainly=new HashSet<string>{"work_started","work_ended","work_stopped","model_used","settings_used","error","question","save"};
    readonly System.Collections.ObjectModel.ObservableCollection<Line> deeds=new System.Collections.ObjectModel.ObservableCollection<Line>();
    void Keep(Line l){events.Insert(0,l);if(events.Count>300)events.RemoveAt(300);if(Plainly.Contains((string)l.Tag))deeds.Insert(0,l);}
    static Line Happened(string time,string target,string value){
        var key="act."+target;string what=target.StartsWith("clicks.")?L("act.target"):labels.ContainsKey(key)?L(key):target.StartsWith("web_")?L("act.web"):L("act.other");return new Line {Tag=target,Cells=new[]{time,what,target.StartsWith("work_") && labels.ContainsKey("work."+value)?L("work."+value):target=="question" && labels.ContainsKey("answer."+value.ToLowerInvariant())?L("studio.save_question")+" · "+L("answer."+value.ToLowerInvariant()):target.StartsWith("clicks.") && labels.ContainsKey(target)?L(target)+" · "+String.Format(L("unit.ms"),value):target=="menu_open"?value.Replace("&",""):value}};
    }
    void WatchLog(){Noted+=delegate(string time,string target,string value){window.Dispatcher.BeginInvoke(DispatcherPriority.Background,new Action(delegate {var line=Happened(time,target,value);if(target=="scroll" && !paused && events.Count>0 && events[0].Cells[1]==line.Cells[1]){events[0]=line;return;}if(paused){held.Add(line);if(held.Count>300)held.RemoveAt(0);return;}Keep(line);if(page=="activity" && !technical && deeds.Count==1)Draw();}));};}
    void ActivityPage(){
        if(!logRead){
            // What happened today before this window was opened.
            logRead=true;var now=events.Count;var today=Lines(Path.Combine("Logs","calibration-"+DateTime.Now.ToString("yyyyMMdd")+".jsonl"));int read=0;foreach(var r in today.Take(Math.Max(0,today.Count-now)).Reverse()){DateTimeOffset at;bool deed=Plainly.Contains(Value(r,"target"));if(read++>=300-now && !deed)continue;var l=(Happened(DateTimeOffset.TryParse(Value(r,"time"),CultureInfo.InvariantCulture,DateTimeStyles.None,out at)?at.ToString("HH:mm:ss"):"",Value(r,"target"),Value(r,"value")));if(read<=300-now)events.Add(l);if(deed)deeds.Add(l);}
        }
        Top(L("nav.activity"),L("page.activity_help"));var tech=Mark(L("log.technical"),technical,delegate(bool on){technical=on;Draw();});tech.Margin=new Thickness(0,0,0,12);Put(tech);var box=new Border();PutLow(box);if(!technical && deeds.Count==0)Put(Notice("info",L("log.nothing"),""));
        var view=Sheet(new[]{L("models.time"),L("col.action"),L("col.details")},new[]{.8,1.4,3.6},new Line[0],delegate(Line l){var b=Notice("info",l.Cells[0]+" · "+l.Cells[1],l.Cells[2]);b.Margin=new Thickness(0,14,0,12);box.Child=b;});view.ItemsSource=technical?events:deeds;System.Windows.Automation.AutomationProperties.SetName(view,L("nav.activity"));body.Children.Add(Boxed(view));
        Left(B(L(paused?"btn.resume":"btn.pause"),delegate {paused=!paused;if(!paused){foreach(var l in held)Keep(l);held.Clear();}Draw();},"Plain","PauseLog"),B(L("log.clear"),delegate {events.Clear();deeds.Clear();held.Clear();Draw();},"Plain","ClearLog"));
    }
}
