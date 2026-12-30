// User-facing text must use translation keys only, including English. Edit language resources first.
// The eyes of a model alone: how well and how quickly it finds a place on a real screen, and with which settings it does that best.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Data=System.Collections.Generic.Dictionary<string,object>;

sealed partial class Calibration {
    readonly HashSet<string> sightOff=new HashSet<string>();int sightPasses=10;bool sightNew,sightAsked;string sightModel="";Data sight,sightNow,sightEnd;string sightStage="";readonly List<Data> sightRows=new List<Data>();

    void ReadSight(){sightAsked=true;sightModel=model;string asked=model;Ask("models.py","--eyes-list \""+model+"\"",false,delegate(Data r){if(Value(r,"event")=="eyes" && asked==model)sight=r;},delegate {});}
    List<string> SightPlaces(){
        var cards=Rows(pc,"cards").Select(c=>Value(c,"id")).Where(x=>x!="").ToList();if(cards.Count>1)cards.Add(String.Join("+",cards));return cards;
    }
    string SightPlace(string setup){
        var names=setup.Split('+').Select(c=>CardName(pc,c)).ToList();return names.Count==1?String.Format(L("eyes.only"),names[0]):String.Format(L("eyes.split"),String.Join(" + ",names));
    }
    string SightShare(Data row){
        var split=Strings(Part(row,"layout"),"split").ToList();return SightPlace(Value(row,"setup"))+(split.Count>1?" "+String.Join("/",split):"");
    }
    // What was changed, in words. Nothing changed means the engine as it comes.
    string SightChange(Data change,string stage){
        if(change==null || change.Count==0)return L(stage=="box"?"eyes.stage_box":"eyes.base");
        return String.Join(" · ",change.Select(p=>String.Format(L("eyes.set_"+p.Key),Plain(p.Value)=="on" || Plain(p.Value)=="off"?L("eyes."+Plain(p.Value)):Plain(p.Value))));
    }
    static string Sharp(double n){return n.ToString("0.#",CultureInfo.CurrentCulture);}
    string SightFound(Data r){return String.Format(L("say.of"),Sharp(Number(r,"hits")),Value(r,"asked"));}
    string SightTime(double s){return String.Format(L("unit.seconds"),s.ToString("0.00",CultureInfo.CurrentCulture));}
    string SightMemory(Data r){
        var m=Part(r,"memory");if(m==null)return "";return String.Join(" + ",m.Where(p=>Number(m,p.Key)>=100).Select(p=>CardName(pc,p.Key)+" "+String.Format(L("size.short"),(Number(m,p.Key)/1024).ToString("0.0",CultureInfo.CurrentCulture))));
    }
    string SightWhy(Data r){return L(Value(r,"why")=="no_room"?"eyes.no_room":"eyes.failed");}

    void SightPage(){
        Top(L("nav.sight"),L("eyes.help"));if(!loaded){Put(T(L("wizard.looking")));return;}
        bool sees=local && Yes(Own,"sees");Put(Group(new[]{Entry(Nice(model),L(sees?"eyes.model_sees":local?"see.blind":"eyes.local_only"),"",B(L("btn.change_model"),delegate {Go("model");},"Plain","SightModel"))}));
        if(!sees){Right(B(L("btn.change_model"),delegate {Go("model");},"Primary"));return;}
        if(sightModel!=model || !sightAsked){sight=null;ReadSight();}
        var rest=Part(sight,"left");if(rest!=null)Put(Notice("info",L("eyes.unfinished"),String.Format(L("eyes.unfinished_help"),Value(rest,"done"),Value(rest,"rounds"),Value(rest,"passes"))));
        var best=Rows(sight,"rows").FirstOrDefault(r=>Value(r,"place")=="1");
        if(best!=null)Put(Notice("good",String.Format(L("eyes.best_so_far"),SightFound(best),SightTime(Number(best,"seconds"))),SightShare(best)+" · "+SightChange(Part(best,"change"),Value(best,"stage"))));
        Put(Under(L("eyes.where")));foreach(var one in SightPlaces()){string id=one;Put(Mark(SightPlace(id),!sightOff.Contains(id),delegate(bool on){if(on)sightOff.Remove(id);else sightOff.Add(id);Draw();},"Sight_"+id.Replace("+","_")));}
        Put(Under(L("eyes.times")));var times=Pick(new[]{1,3,10}.Select(n=>new KeyValuePair<string,string>(n.ToString(),String.Format(L("eyes.passes"),n))),sightPasses.ToString(),delegate(string v){sightPasses=Int32.Parse(v);Draw();});times.HorizontalAlignment=HorizontalAlignment.Left;times.MinWidth=260;System.Windows.Automation.AutomationProperties.SetName(times,L("eyes.times"));System.Windows.Automation.AutomationProperties.SetAutomationId(times,"SightPasses");Put(times);
        var chosen=SightPlaces().Where(p=>!sightOff.Contains(p)).ToList();double each=best!=null?Number(best,"seconds"):2.5;
        var plan=new StackPanel();plan.Children.Add(T(L("eyes.plan"),16,"Text",true,8));foreach(var k in new[]{"eyes.plan_1","eyes.plan_2","eyes.plan_3"})plan.Children.Add(T(L(k),15,"Text",false,4));
        plan.Children.Add(T(String.Format(L("eyes.plan_time"),Math.Max(5,Math.Round((chosen.Count+12)*(sightPasses*20*each+75)/300)*5)),15,"Soft",false,0));var card=Frame(plan,"Page","Line",18);card.Margin=new Thickness(0,18,0,16);Put(card);
        Put(Notice("info",L("eyes.windows"),L("eyes.windows_help")));
        if(Rows(sight,"rows").Count>0)Put(Mark(L("eyes.new_pictures"),sightNew,delegate(bool on){sightNew=on;},"SightNew"));
        if(Rows(sight,"rows").Count>0)Right(B(L("eyes.results"),delegate {Go("sight.results");},"Plain","SightResults"));
        var go=B(L(rest!=null?"eyes.start_over":"eyes.start"),delegate {StartSight(chosen,false);},rest!=null?"Plain":"Primary","SightStart");go.IsEnabled=job==null && chosen.Count>0;Right(go);
        if(rest!=null){var on=B(L("eyes.continue"),delegate {StartSight(Strings(rest,"setups").ToList(),true);},"Primary","SightContinue");on.IsEnabled=job==null;Right(on);}
    }
    void StartSight(List<string> places,bool on){
        sightRows.Clear();sightNow=null;sightEnd=null;sightStage="";var one=new Job {Kind="see",Page="sight.run",Title=L("eyes.running")};
        Run(one,"models.py","--eyes \""+model+"\" --eyes-places "+String.Join(",",places)+" --passes "+sightPasses+(on?" --eyes-continue":sightNew?" --eyes-new":""),delegate(Data r){
            string kind=Value(r,"event");
            if(kind=="eyes_pictures")sightStage=L("eyes.taking");
            if(kind=="eyes_rest"){sightStage=String.Format(L("eyes.resting"),Value(r,"seconds"));one.Total=one.Done=0;sightNow=null;}
            if(kind=="eyes_try"){sightStage=L("eyes.stage_"+Value(r,"stage"))+" · "+SightPlace(Value(r,"setup"))+(Part(r,"change")!=null && Part(r,"change").Count>0?" · "+SightChange(Part(r,"change"),""):"");one.Total=(int)Number(r,"tests");one.Done=0;sightNow=null;}
            if(kind=="eyes_answer"){sightNow=r;one.Done=(int)Number(r,"number");}
            if(kind=="eyes_result"){sightRows.RemoveAll(x=>Value(x,"key")==Value(Part(r,"row"),"key"));sightRows.Add(Part(r,"row"));}
            if(kind=="eyes_end")sightEnd=r;
            if(sightStage!="")one.Detail=sightStage;
        },delegate {sightNew=false;ReadSight();string why=Value(sightEnd,"ended");if(!elsewhere)Go(why=="done"?"sight.results":"sight");if(why!="done")note=L("eyes.end_"+(why==""?"failed":why));});
    }
    void SightRun(){
        Top(L("eyes.running"),Nice(model));if(job==null){Left(B(L("wizard.back"),delegate {Turn("sight");}));return;}
        RunningCard(sightStage==""?L("wizard.starting"):sightStage,sightNow==null?"":String.Format(L("eyes.live"),Value(sightNow,"turn"),Value(sightNow,"turns"),Value(sightNow,"hits"),Value(sightNow,"asked"),SightTime(Number(sightNow,"seconds"))));
        if(sightRows.Count>0){Put(Under(L("eyes.so_far")));Put(SightTable(SightOrder(sightRows)));}
    }
    // The same rule as the program that measures: time, made longer by what was missed.
    static List<Data> SightOrder(List<Data> rows){
        double most=rows.Where(r=>Yes(r,"ok")).Select(r=>Number(r,"hits")).DefaultIfEmpty(0).Max();
        return rows.OrderBy(r=>{if(!Yes(r,"ok"))return 1e9;double less=Math.Max(0,most-Number(r,"hits"));return Number(r,"seconds")*(1+.1*Math.Min(less,1)+.6*Math.Max(0,less-1));}).ToList();
    }
    FrameworkElement SightTable(List<Data> rows){
        int place=0;return LiveTable(new[]{"",L("eyes.col_where"),L("eyes.col_change"),L("eyes.col_found"),L("eyes.col_time"),L("eyes.col_worst"),L("eyes.col_off"),L("eyes.col_memory")},new[]{.35,1.7,2.0,.9,.9,.9,.9,1.9},
            rows.Select(r=>new Line {Cells=Yes(r,"ok")?new[]{(++place).ToString(),SightShare(r),SightChange(Part(r,"change"),Value(r,"stage")),SightFound(r),SightTime(Number(r,"seconds")),SightTime(Number(r,"worst")),Value(r,"off")==""?"-":String.Format(L("eyes.pixels"),Sharp(Math.Round(Number(r,"off")))),SightMemory(r)+(Yes(r,"spilled")?" · "+L("eyes.spilled"):"")}
                :new[]{"-",SightShare(r),SightChange(Part(r,"change"),Value(r,"stage")),SightWhy(r),"","","",""}}));
    }
    void SightResults(){
        Top(L("eyes.results"),Nice(model));if(sightModel!=model || !sightAsked)ReadSight();var rows=Rows(sight,"rows");
        if(rows.Count==0){Put(T(L(sight==null?"say.reading_result":"say.not_tested")));Left(B(L("wizard.back"),delegate {Turn("sight");}));return;}
        var best=rows.FirstOrDefault(r=>Value(r,"place")=="1");
        if(best!=null){
            var card=new StackPanel();var head=new WrapPanel();head.Children.Add(Medal(1));var name=T(L("eyes.best"),16,"Soft",true);name.Margin=new Thickness(8,4,0,4);head.Children.Add(name);card.Children.Add(head);
            card.Children.Add(T(String.Format(L("eyes.best_line"),SightFound(best),SightTime(Number(best,"seconds"))),24,"Text",true,6));
            card.Children.Add(T(SightShare(best)+" · "+SightChange(Part(best,"change"),Value(best,"stage")),16,"Text",false,4));
            card.Children.Add(T(L("eyes.memory")+": "+SightMemory(best)+" · "+L(Yes(best,"spilled")?"eyes.spilled":"eyes.on_cards"),15,"Soft",false,4));
            if(Yes(best,"confirmed"))card.Children.Add(T(String.Format(L("eyes.confirmed"),SightTime(Number(best,"first_seconds")),SightTime(Number(best,"seconds"))),15,"Soft",false,4));
            if(Value(sight,"command")!="")card.Children.Add(Buttons(B(L("eyes.copy"),delegate {try{Clipboard.SetText(Value(sight,"command"));Say(L("eyes.copied"));}catch(System.Runtime.InteropServices.ExternalException){Say(L("eyes.not_copied"));}},"Plain","SightCopy")));
            Put(Frame(card,"Page","Line",18));
        }
        Put(T(L("eyes.rule"),15,"Soft",false,12));Put(SightTable(rows));
        var kinds=new[]{"name","words","sign","none"};
        Put(Fold(L("eyes.by_kind"),"sight.kinds",LiveTable(new[]{L("eyes.col_where"),L("eyes.col_change")}.Concat(kinds.Select(k=>L("eyes.kind_"+k))).ToArray(),new[]{1.7,2.0,1.0,1.2,1.2,1.2},rows.Where(r=>Yes(r,"ok")).Select(r=>new Line {Cells=new[]{SightShare(r),SightChange(Part(r,"change"),Value(r,"stage"))}.Concat(kinds.Select(k=>{var n=Strings(Part(r,"groups"),k).ToList();return n.Count<2?"":String.Format(L("say.of"),n[0],n[1]);})).ToArray()}))));
        if(best!=null && Rows(best,"lost").Count>0)Put(Fold(L("eyes.lost"),"sight.lost",LiveTable(new[]{L("eyes.col_what"),L("eyes.col_answer"),L("eyes.col_missed")},new[]{2.6,1.2,.8},Rows(best,"lost").Select(r=>new Line {Cells=new[]{Value(r,"what"),Value(r,"reply"),String.Format(L("say.of"),Value(r,"times"),Value(best,"passes"))}}))));
        Left(B(L("wizard.back"),delegate {Turn("sight");}));Right(B(L("eyes.again"),delegate {Go("sight");},"Primary","SightAgain"));
    }
}
