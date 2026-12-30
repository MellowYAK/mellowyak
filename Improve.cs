// User-facing text must use translation keys only, including English. Edit language resources first.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Data=System.Collections.Generic.Dictionary<string,object>;
// Making a good result faster: one setting after another, shown as a list that a person can follow, with a plain word on what each setting does and why the result came out so.
sealed partial class Calibration {
    List<Data> climb;Data climbPlan;readonly HashSet<string> climbOpen=new HashSet<string>();
    static string ClimbKey(Data r){return Value(r,"turn")+"|"+Value(r,"setting");}
    void StartImprove(string id){
        if(job!=null)return;if(SystemParameters.PowerLineStatus==PowerLineStatus.Offline && MessageBox.Show(window,L("budget.battery"),L("improve.go"),MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
        StartSpeed(" --improve "+id+" --no-checks"+(SystemParameters.PowerLineStatus==PowerLineStatus.Offline?" --battery":""),0,true);
    }
    bool ClimbEvent(Data r){
        string kind=Value(r,"event");
        if(kind=="speed_improve_plan"){climbPlan=r;return true;}
        if(kind!="speed_improve" || climb==null)return false;
        int at=climb.FindIndex(x=>ClimbKey(x)==ClimbKey(r));if(at<0)climb.Add(r);else climb[at]=r;return true;
    }
    // A setting without words of its own keeps the name that its engine gives it.
    string KnobName(string key){string text=L("knob."+key);return text.StartsWith("[")?String.Format(L("knob.other"),key):text;}
    string KnobHelp(string key){string text=L("knob."+key+"_help");return text.StartsWith("[")?L("knob.other_help"):text;}
    string KnobValue(string key,object value){
        if(value==null || Convert.ToString(value,CultureInfo.InvariantCulture)=="")return L("knob.untouched");
        var many=value as System.Collections.IEnumerable;
        if(many!=null && !(value is string)){
            var parts=many.Cast<object>().Select(x=>Convert.ToString(x,CultureInfo.InvariantCulture)).ToList();
            if(key!="split")return String.Join(", ",parts.Select(x=>CardName(advice ?? pc,x)));
            double all=parts.Sum(x=>Double.Parse(x,CultureInfo.InvariantCulture));
            // Each share with the name of its card, so "53 / 47" says which card carries what.
            var cards=Texts(Part(liveBest ?? liveStart,"layout"),"cards");
            return String.Join(" · ",parts.Select((x,i)=>(i<cards.Count?CardName(advice ?? pc,cards[i])+" ":"")+Math.Round(100*Double.Parse(x,CultureInfo.InvariantCulture)/Math.Max(.001,all))+"%"));
        }
        string plain=Convert.ToString(value,CultureInfo.InvariantCulture);if(key=="together")return String.Format(L("knob.mix"),plain);
        string text=L("knob.value_"+plain.Replace('-','_').Replace('+','_'));return text.StartsWith("[")?plain:text;
    }
    string ClimbState(Data r){
        string state=Value(r,"state");var all=Rows(r,"values");
        if(state=="helped"){var from=all.FirstOrDefault(v=>Value(v,"state")=="base");var to=all.FirstOrDefault(v=>Value(v,"state")=="best");string key=Value(r,"setting");
            return String.Format(L("improve.helped"),Number(r,"gain").ToString("0.#",CultureInfo.CurrentCulture))+(key=="together" || from==null || to==null?"":" · "+KnobValue(key,Raw(from,"value"))+" → "+KnobValue(key,Raw(to,"value")));}
        return L("improve."+state);
    }
    // One value of a setting: the value, the time of a step with it, and in words what came of it.
    double climbBase; // The step time of the base while one setting is shown.
    FrameworkElement ClimbValue(string key,Data v){
        string state=Value(v,"state"),name=KnobValue(key,Raw(v,"value")),time=Number(v,"step")>0?String.Format(L("report.seconds"),Number(v,"step").ToString("0.00",CultureInfo.CurrentCulture)):state=="now"?L("improve.now"):Why(state);
        string word=state=="base"?L("improve.base"):state=="best"?L("improve.best"):"";
        // Against the base: faster or slower, in plain words, so each value says whether it helped.
        double baseStep=Number(v,"base_step")>0?Number(v,"base_step"):climbBase;
        if(word=="" && Number(v,"step")>0 && baseStep>0){double change=100*(baseStep/Number(v,"step")-1);word=Math.Abs(change)<1?L("improve.same"):String.Format(L(change>0?"improve.faster":"improve.slower"),Math.Abs(change).ToString("0",CultureInfo.CurrentCulture));}
        var st=new StackPanel();foreach(var t in new[]{T(name,14,"Text",true),T(time,14,state=="best"?"Accent":"Soft",state=="best"),T(word==""?" ":word,12,state=="best"?"Accent":"Soft")}){t.TextAlignment=TextAlignment.Center;st.Children.Add(t);}
        var b=new Border {Child=st,CornerRadius=new CornerRadius(8),BorderThickness=new Thickness(state=="best" || state=="now"?2:1),Padding=new Thickness(10,6,10,5),Margin=new Thickness(0,0,8,8),MinWidth=92,MaxWidth=190};
        b.SetResourceReference(Border.BorderBrushProperty,state=="best" || state=="now"?"Accent":"Line");if(state=="best")b.SetResourceReference(Border.BackgroundProperty,"Chosen");return b;
    }
    // The settings one below the other. The one that is tested now stands open, a finished one opens with a click.
    void ShowClimb(StackPanel into,bool live){
        into.Children.Clear();if(climb==null)return;
        var seen=climb.Where(r=>Value(r,"state")!="nothing").ToList();var now=live?climb.LastOrDefault():null;string turn="";
        foreach(var r in seen){
            string key=Value(r,"setting"),id=ClimbKey(r),state=Value(r,"state");bool active=r==now && (state=="testing" || state=="again");
            if(Value(r,"turn")!=turn){turn=Value(r,"turn");if(turn!="1")into.Children.Add(T(L("improve.round"),15,"Text",true,6));}
            var head=new DockPanel {LastChildFill=true};var sign=T(state=="helped"?"✓":active?"●":"–",16,state=="helped" || active?"Accent":"Soft",true);sign.Width=24;head.Children.Add(sign);
            var words=new StackPanel();words.Children.Add(T(KnobName(key),15,"Text",true));words.Children.Add(T(ClimbState(r),14,state=="helped"?"Accent":"Soft"));head.Children.Add(words);
            var body=new StackPanel {Margin=new Thickness(24,6,0,4)};body.Children.Add(T(KnobHelp(key),14,"Soft",false,8));
            climbBase=Number(Rows(r,"values").FirstOrDefault(v=>Value(v,"state")=="base"),"step");
            if(active){var trying=Rows(r,"values").LastOrDefault(v=>Value(v,"state")=="now");body.Children.Add(T(String.Format(L("improve.now_says"),trying==null?"":KnobValue(key,Raw(trying,"value")),climbBase>0?climbBase.ToString("0.00",CultureInfo.CurrentCulture):"–"),15,"Text",true,6));}
            var chips=new WrapPanel();foreach(var v in Rows(r,"values"))chips.Children.Add(ClimbValue(key,v));body.Children.Add(chips);
            var open=new Expander {Header=head,Content=body,IsExpanded=active || climbOpen.Contains(id),Margin=new Thickness(0,0,0,6)};AutomationProperties.SetName(open,KnobName(key)+", "+ClimbState(r));
            open.Expanded+=delegate {climbOpen.Add(id);};open.Collapsed+=delegate {climbOpen.Remove(id);};into.Children.Add(open);
        }
        if(!live || climbPlan==null)return;
        var told=new HashSet<string>(climb.Where(r=>Value(r,"turn")==Value(climbPlan,"turn")).Select(r=>Value(r,"setting")));var next=Texts(climbPlan,"settings").Where(k=>!told.Contains(k)).ToList();
        if(next.Count>0)into.Children.Add(T(String.Format(L(next.Count>3?"improve.next_more":"improve.next"),String.Join(", ",next.Take(3).Select(KnobName)),next.Count-3),14,"Soft",false,8));
    }
    string ClimbCount(){
        var r=climb==null?null:climb.LastOrDefault();if(r==null)return L("improve.first");
        return String.Format(L("improve.at"),Value(r,"index"),Value(r,"of"),KnobName(Value(r,"setting")));
    }
    // What the last improvement brought, on the page of results.
    void ClimbReport(){
        if(climb==null || climb.Count==0)return;
        int helped=climb.Count(r=>Value(r,"state")=="helped");double from=Number(climb[0],"start"),to=Number(climb[climb.Count-1],"base");
        Put(Under(L("improve.title")));Put(T(helped==0?L(climb.Any(r=>Value(r,"state")=="stopped")?"improve.stopped_none":"improve.none"):String.Format(L("improve.sum"),helped,from.ToString("0.00",CultureInfo.CurrentCulture),to.ToString("0.00",CultureInfo.CurrentCulture)),15,"Text",false,8));
        var list=new StackPanel();ShowClimb(list,false);Put(Frame(list,"Page","Line",14));
    }
    // Why this place gives this speed. The words follow from what was measured here, whatever the devices are.
    string WhyPlace(Data winner,bool every){
        var why=Rows(Own,"why").FirstOrDefault(w=>Value(w,"way")==Value(winner,"way"));if(why==null)return "";string code=Value(why,"code");if(code=="card_better" && !every)code="card";
        var words=Texts(why,"args");if(Value(why,"card")!="")words.Add(CardName(advice ?? pc,Value(why,"card")));return String.Format(L("why."+code),words.ToArray());
    }
    void TestFile(bool save,bool all=false){
        if(save){
            var top=Rows(Own,"tries").FirstOrDefault(r=>Value(r,"id")==starring && Yes(r,"ok")) ?? Rows(Own,"tries").FirstOrDefault(r=>Yes(r,"ok"));if(top==null)return;
            var d=new Microsoft.Win32.SaveFileDialog {Title=L(all?"tests.save_all":"tests.save"),FileName=(all?"Yak-all-tests-":"Yak-test-")+Short(model),DefaultExt=".json",AddExtension=true,OverwritePrompt=true,Filter=L("seeds.filter").Replace('¦','|')};
            if(d.ShowDialog(window)==true)SeedsFile("--export-seeds \""+d.FileName+"\" --name "+(all?"all":Value(top,"id")));return;
        }
        var o=new Microsoft.Win32.OpenFileDialog {Title=L("tests.load"),CheckFileExists=true,Filter=L("seeds.filter").Replace('¦','|')};if(o.ShowDialog(window)==true)SeedsFile("--import-seeds \""+o.FileName+"\"");
    }
}
