// User-facing text must use translation keys only, including English. Edit language resources first.
// What the person needs the model for, and the search for the best settings of a model that is only the eyes: it looks at a picture and points.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using Data=System.Collections.Generic.Dictionary<string,object>;

sealed partial class Calibration {
    // ---- the question that leads everything: work on the computer, or only find things on the screen ----
    string role="";
    static string RoleFile {get {return System.IO.Path.Combine(home,"studio-role.txt");}}
    bool ForEyes {get {if(role==""){role="work";try{if(System.IO.File.Exists(RoleFile) && System.IO.File.ReadAllText(RoleFile).Trim()=="eyes")role="eyes";}catch(System.IO.IOException){}catch(UnauthorizedAccessException){}}return role=="eyes";}}
    void SetRole(string to){role=to;try{System.IO.File.WriteAllText(RoleFile,to);}catch(System.IO.IOException){}catch(UnauthorizedAccessException){}}
    void RoleCards(){
        Put(Under(L("role.ask")));var all=new Fields {Most=2,Narrowest=250,Across=10,Down=8,Margin=new Thickness(0,0,0,16)};bool eyes=ForEyes;
        foreach(var one in new[]{"work","eyes"}){
            string k=one;var tile=Choice("role",L("role."+k),L("role."+k+"_help"),"",eyes==(k=="eyes"),delegate {if(ForEyes==(k=="eyes"))return;SetRole(k);Draw();});
            tile.MinHeight=64;tile.VerticalAlignment=VerticalAlignment.Stretch;var sign=TaskSign(k=="eyes"?"eyes":"windows");DockPanel.SetDock(sign,Dock.Left);((DockPanel)tile.Content).Children.Insert(0,sign);AutomationProperties.SetAutomationId(tile,"Role_"+k);all.Children.Add(tile);
        }
        Put(all);
    }
    // One quiet line that says what the page is for, and the way back to the question.
    void RoleLine(){
        var line=new WrapPanel {Margin=new Thickness(0,0,0,14)};var words=T(String.Format(L("role.line"),L("role."+(ForEyes?"eyes":"work"))),15,"Soft");words.VerticalAlignment=VerticalAlignment.Center;words.Margin=new Thickness(0,0,12,0);line.Children.Add(words);
        var change=B(L("role.change"),delegate {Go("model");},"Plain","RoleChange",L("role.ask"));change.Margin=new Thickness(0);line.Children.Add(change);Put(line);
    }
    // Steps that this use does not need stay in the menu, in grey, and say why.
    void NavWords(string key,Button place){
        var words=((DockPanel)place.Content).Children[1] as TextBlock;if(words==null)return;bool idle=ForEyes && (key=="skills" || key=="improve");
        words.Inlines.Clear();words.Inlines.Add(new Run(L("nav."+key)));
        if(idle){words.Inlines.Add(new LineBreak());words.Inlines.Add(new Run(L("role.not_needed")){FontSize=12});}
        place.Opacity=idle && homes[page]!=key?.62:1;AutomationProperties.SetName(place,L("nav."+key)+(idle?", "+L("role.not_needed"):""));
    }
    void NotNeeded(){
        string key=page.Substring(5);Top(L("nav."+key),"");Put(Notice("info",L("role.skip"),L("role.not_needed_help")));
        Left(B(L("wizard.back"),delegate {Back("speed");}));Right(B(L("role.anyway"),delegate {Go(key);},"Plain","AnywaySkills"),B(L("btn.to_summary"),delegate {Go("summary");},"Primary"));
    }
    // Everything that Studio can do on one page, in plain words, so that nobody has to guess that it exists.
    void AbilitiesPage(){
        Top(L("page.abilities"),L("abil.help"));
        Action<string,string[]> part=delegate(string head,string[] keys){
            Put(Under(L("abil."+head)));Put(Group(keys.Select(k=>{string to=k;return Entry(L("abil."+k),L("abil."+k+"_help"),"",B(L("abil.open"),delegate {OpenAbility(to);},"Plain","Ability_"+to,L("abil.open")+": "+L("abil."+to)));}).ToArray()));
        };
        part("find",new[]{"guide","download","compare"});part("tune",new[]{"fast","eyes","improve","engines","manual"});part("know",new[]{"skills","diagnostics","practice","results","share"});part("mine",new[]{"profile","colors"});
    }
    void OpenAbility(string key){
        if(key=="eyes"){SetRole("eyes");Go("sight");return;}
        if(key=="fast" || key=="skills" || key=="improve" || key=="profile")SetRole("work");
        if(key=="download"){finding=true;Go("model");FocusOn("TextBox|"+L("say.find_field"));return;}
        if(key=="fast"){Go("speed");return;}
        if(key=="manual"){Go("manual.cards");return;}
        if(key=="practice"){Go("practice.apps");return;}
        if(key=="results"){Go("results.tests");return;}
        Go(key);
    }

    // ---- the results of looking ----
    readonly HashSet<string> sightOff=new HashSet<string>();int sightPasses=10,sightNumber,sightTotal;double sightEach;bool sightNew,sightFresh,sightSeek,sightAsked,sightAllAsked;string sightModel="",sightStage="",sightJust="";Data sight,sightNow,sightTry,sightEnd,sightAll;List<Data> sightRows=new List<Data>();
    void TakeSight(Data r,string asked){if(Value(r,"event")!="eyes" || asked!=model)return;sight=r;if(sightSeek && page=="sight" && Rows(r,"rows").Count>0 && Part(r,"left")==null)Go("sight.results");sightSeek=false;}
    void ReadSight(){sightAsked=true;sightModel=model;string asked=model;Ask("models.py","--eyes-list \""+model+"\"",false,delegate(Data r){TakeSight(r,asked);},delegate {});}
    void NeedSight(){if(sightModel!=model || !sightAsked){sight=null;ReadSight();}}
    void ReadAllSight(){if(sightAllAsked)return;sightAllAsked=true;Ask("models.py","--eyes-all",false,delegate(Data r){if(Value(r,"event")=="eyes_all")sightAll=r;},delegate {});}
    string SightOf(string name){var best=Part(Part(sightAll,"best"),name);return best==null?L("eyes.not_yet"):SightLine(best);}
    string SightLine(Data r){return String.Format(L("eyes.best_line"),SightShareFound(r),SightTime(Number(r,"seconds")));}
    static string SightShareFound(Data r){double of=Number(r,"asked");return (of<=0?0:Math.Floor(1000*Number(r,"hits")/of+1e-6)/10).ToString("0.#",CultureInfo.CurrentCulture)+"%";}
    // The same count everywhere: every single look, in all rounds.
    static string SightCount(Data r){double n=Math.Max(1,Number(r,"passes"));return String.Format(L("say.of"),Math.Round(Number(r,"hits")*n),Math.Round(Number(r,"asked")*n));}
    static string SightTime(double s){return String.Format(L("unit.seconds"),s.ToString("0.00",CultureInfo.CurrentCulture));}
    static string SightLong(double seconds){int m=(int)Math.Max(1,Math.Round(seconds/60));return m<60?String.Format(L("eyes.minutes"),m):m%60<5?String.Format(L("eyes.whole_hours"),m/60):String.Format(L("eyes.hours"),m/60,m%60/5*5);}
    static double SightRuns(Data r){return Number(r,"seconds")*Number(r,"asked")*Math.Max(1,Number(r,"passes"))+45;}
    List<string> SightPlaces(){var cards=Rows(pc,"cards").Select(c=>Value(c,"id")).Where(x=>x!="").ToList();if(cards.Count>1)cards.Add(String.Join("+",cards));return cards;}
    string SightPlace(string setup){var names=setup.Split('+').Select(c=>CardName(pc,c)).ToList();return names.Count==1?names[0]:String.Join(" + ",names);}
    // What was changed, in plain words. The exact value stands in the details.
    string SightChange(Data change,string stage){
        if(change==null || change.Count==0)return L("eyes.default");
        return String.Join(" + ",change.Select(p=>L("eyes.did_"+p.Key+(p.Key=="pack" || p.Key=="flash"?"_"+Plain(p.Value):""))+(p.Key=="pack" || p.Key=="flash"?"":" · "+(p.Key=="side"?String.Format(L("eyes.pixels"),Plain(p.Value)):p.Key=="context"?String.Format(L("eyes.tokens"),Number(change,p.Key).ToString("N0",CultureInfo.CurrentCulture)):Number(change,p.Key).ToString("N0",CultureInfo.CurrentCulture)))).Distinct());
    }
    string SightExact(Data change){return change==null || change.Count==0?"":String.Join(" · ",change.Select(p=>String.Format(L("eyes.set_"+p.Key),Plain(p.Value)=="on" || Plain(p.Value)=="off"?L("eyes."+Plain(p.Value)):Plain(p.Value))));}
    string SightMemory(Data r){var m=Part(r,"memory");return m==null?"":String.Join(" + ",m.Where(p=>Number(m,p.Key)>=300).Select(p=>CardName(pc,p.Key)+" "+String.Format(L("size.short"),(Number(m,p.Key)/1024).ToString("0.0",CultureInfo.CurrentCulture))));}
    string SightWhy(Data r){return L(Value(r,"why")=="no_room"?"eyes.no_room":"eyes.failed");}
    // How much was gained against the same model as it comes, on the best of the places.
    string SightGain(Data best,List<Data> rows){
        var plain=rows.Where(r=>Yes(r,"ok") && (Part(r,"change")==null || Part(r,"change").Count==0)).OrderBy(r=>Value(r,"setup")==Value(best,"setup")?0:1).ThenBy(r=>Number(r,"seconds")).FirstOrDefault();
        if(plain==null || Value(plain,"key")==Value(best,"key"))return "";double less=1-Number(best,"seconds")/Number(plain,"seconds");return less<.02?"":String.Format(L("eyes.gain"),Math.Round(less*100),SightTime(Number(plain,"seconds")));
    }

    // ---- 2: the start ----
    void SightPage(){
        Top(L("eyes.title"),L("eyes.help"));if(!loaded){Put(T(L("wizard.looking")));return;}RoleLine();
        bool sees=local && Yes(Own,"sees");Put(Group(new[]{Entry(Nice(model),L(sees?"eyes.model_sees":local?"see.blind":"eyes.local_only"),"",B(L("btn.change_model"),delegate {Go("model");},"Plain","SightModel"))}));
        if(!sees){Left(B(L("wizard.back"),delegate {Back("model");}));Right(B(L("btn.change_model"),delegate {Go("model");},"Primary"));return;}
        NeedSight();if(sight==null){Put(T(L("say.reading_result"),16,"Soft"));Left(B(L("wizard.back"),delegate {Back("model");}));return;}
        var rows=Rows(sight,"rows");var rest=sightFresh?null:Part(sight,"left");if(rest!=null)Put(Notice("info",L("eyes.unfinished"),String.Format(L("eyes.unfinished_help"),Value(rest,"done"),Value(rest,"rounds"),Value(rest,"passes"))));
        var best=rows.FirstOrDefault(r=>Value(r,"place")=="1");if(best!=null)Put(Notice("good",String.Format(L("eyes.best_so_far"),SightLine(best)),SightPlace(Value(best,"setup"))+" · "+SightChange(Part(best,"change"),"")));
        if(rest==null){Put(Under(L("eyes.where")));foreach(var one in SightPlaces()){string id=one;Put(Mark(id.Contains("+")?String.Format(L("eyes.split"),SightPlace(id)):String.Format(L("eyes.only"),SightPlace(id)),!sightOff.Contains(id),delegate(bool on){if(on)sightOff.Remove(id);else sightOff.Add(id);Draw();},"Sight_"+id.Replace("+","_")));}}
        var chosen=SightPlaces().Where(p=>!sightOff.Contains(p)).ToList();var plains=rows.Where(r=>Yes(r,"ok") && Part(r,"change")!=null && Part(r,"change").Count==0).Select(r=>Number(r,"seconds")).ToList();
        double first=plains.Count>0?plains.Average():4.5,each=plains.Count>0?plains.Min():4;int targets=(int)Math.Max(1,Number(sight,"targets"));
        var facts=T(String.Format(L("eyes.facts"),targets,sightPasses,SightLong(sightPasses*targets*(chosen.Count*first+11*each)+45*(chosen.Count+11))),17,"Text",true,4);facts.Margin=new Thickness(0,14,0,4);if(rest==null){Put(facts);Put(T(L("eyes.facts_help"),15,"Soft",false,14));}
        if(rest==null || rows.Count==0)Put(Notice("info",L("eyes.windows"),L("eyes.windows_help")));
        var more=new StackPanel();foreach(var k in new[]{"eyes.plan_1","eyes.plan_2","eyes.plan_3"})more.Children.Add(T(L(k),15,"Text",false,4));
        var times=Pick(new[]{1,3,10}.Select(n=>new KeyValuePair<string,string>(n.ToString(),String.Format(L("eyes.passes"),n))),sightPasses.ToString(),delegate(string v){sightPasses=Int32.Parse(v);Draw();});times.HorizontalAlignment=HorizontalAlignment.Left;times.MinWidth=260;AutomationProperties.SetName(times,L("eyes.times"));AutomationProperties.SetAutomationId(times,"SightPasses");more.Children.Add(Labelled(L("eyes.times"),times));
        if(rows.Count>0)more.Children.Add(Mark(L("eyes.new_pictures"),sightNew,delegate(bool on){sightNew=on;},"SightNew"));if(rest==null)Put(Fold(L("eyes.advanced"),"sight.more",more));
        Left(B(L("wizard.back"),delegate {Back("model");}));if(rows.Count>0)Right(B(L("eyes.results"),delegate {Go("sight.results");},"Plain","SightResults"));
        var go=B(L(rest!=null?"eyes.start_over":"eyes.start"),delegate {if(rest!=null){sightFresh=true;Draw();return;}StartSight(chosen,false);},rest!=null?"Plain":"Primary","SightStart");go.IsEnabled=job==null && chosen.Count>0;Right(go);
        if(rest!=null){var on=B(L("eyes.continue"),delegate {StartSight(Strings(rest,"setups").ToList(),true);},"Primary","SightContinue");on.IsEnabled=job==null;Right(on);}
    }

    // ---- while it runs ----
    void StartSight(List<string> places,bool on){RunSight("--eyes-places "+String.Join(",",places)+" --passes "+sightPasses+(on?" --eyes-continue":sightNew?" --eyes-new":""));}
    void RunSight(string how){
        sightRows=new List<Data>();sightNow=sightTry=sightEnd=null;sightStage=sightJust="";sightFresh=false;sightNumber=sightTotal=0;sightEach=0;var one=new Job {Kind="see",Page="sight.run",Title=L("eyes.running")};
        bool begun=Run(one,"models.py","--eyes \""+model+"\" "+how,delegate(Data r){
            string kind=Value(r,"event");
            if(kind=="eyes_pictures")sightStage=L("eyes.taking");
            if(kind=="eyes_set")sightRows=Rows(r,"rows");
            if(kind=="eyes_rest"){sightStage=String.Format(L("eyes.resting"),Value(r,"seconds"));one.Total=one.Done=0;sightNow=sightTry=null;}
            if(kind=="eyes_try"){sightTry=r;sightNow=null;one.Total=(int)Number(r,"tests");one.Done=0;sightNumber=(int)Number(r,"number");sightTotal=(int)Number(r,"total");sightEach=Number(r,"each");
                string stage=Value(r,"stage");sightStage=stage=="box"?L("eyes.now_box"):stage=="final"?L("eyes.now_final"):stage=="again"?L("eyes.now_again"):stage=="room"?L("eyes.now_room"):String.Format(L("eyes.now_change"),SightChange(Part(r,"change"),""));}
            if(kind=="eyes_answer"){sightNow=r;one.Done=(int)Number(r,"number");}
            if(kind=="eyes_result"){
                var row=Part(r,"row");var was=sightRows.FirstOrDefault(x=>Value(x,"place")=="1" && Value(x,"key")!=Value(row,"key"));sightRows=Rows(r,"rows");var now=sightRows.FirstOrDefault(x=>Value(x,"key")==Value(row,"key"));
                sightJust=!Yes(row,"ok")?SightWhy(row):SightLine(row)+" · "+(was==null?L("eyes.first_one"):Value(now,"place")!="1"?Number(row,"hits")<Number(was,"hits")-.3?L("eyes.kept_accuracy"):String.Format(L("eyes.kept_time"),SightTime(Number(row,"seconds")-Number(was,"seconds"))):Number(row,"seconds")>Number(was,"seconds")*.99 && Math.Abs(Number(row,"hits")-Number(was,"hits"))<=.3?L("eyes.same"):L("eyes.new_best"));
            }
            if(kind=="eyes_end")sightEnd=r;
            one.Detail=Joined(" · ",sightStage,sightTry==null?"":SightPlace(Value(sightTry,"setup")));
        },delegate {sightNew=false;sightAllAsked=false;ReadSight();string why=Value(sightEnd,"ended");if(!elsewhere)Go(why=="done" || why.StartsWith("again_",StringComparison.Ordinal)?"sight.results":"sight");if(why!="done")note=L("eyes.end_"+(why==""?"failed":why));});
        if(!begun)Draw();
    }
    void SightRun(){
        Top(L("eyes.running"),Nice(model));if(job==null){Left(B(L("wizard.back"),delegate {Turn("speed");}));return;}
        var best=sightRows.FirstOrDefault(r=>Value(r,"place")=="1");
        if(best!=null){
            var top=new StackPanel();top.Children.Add(T(L("eyes.best_now"),15,"Soft",true,2));top.Children.Add(T(SightLine(best),22,"Text",true,4));top.Children.Add(SetupStrip(Part(best,"layout"),best));
            var gain=SightGain(best,sightRows);top.Children.Add(T(SightChange(Part(best,"change"),"")+(gain==""?"":" · "+gain),15,"Text",false,0));var card=Frame(top,"Page","Accent",16);card.BorderThickness=new Thickness(2);Put(card);
        }
        var box=new StackPanel();box.Children.Add(T(L("run.now_testing"),15,"Soft",true,2));var stage=T(sightStage==""?L("wizard.starting"):sightStage,20,"Text",true,6);AutomationProperties.SetLiveSetting(stage,AutomationLiveSetting.Polite);box.Children.Add(stage);
        if(sightTry!=null){
            box.Children.Add(SetupStrip(Part(sightTry,"layout"),sightTry));
            var bar=new ProgressBar {Height=9,Minimum=0,Maximum=Math.Max(1,job.Total),Value=job.Done,Margin=new Thickness(0,12,0,8)};bar.SetResourceReference(Control.ForegroundProperty,"Accent");AutomationProperties.SetName(bar,L("run.progress"));box.Children.Add(bar);
            double pace=sightNow==null?0:Number(sightNow,"seconds");
            box.Children.Add(T(sightNow==null?L("eyes.loading"):String.Format(L("eyes.live"),Value(sightNow,"turn"),Value(sightNow,"turns"),job.Done,job.Total),15,"Text",false,2));
            if(sightNow!=null){
                double asked=Number(sightNow,"asked"),hits=Number(sightNow,"hits");string so="";
                if(best!=null && asked>=20){double share=hits/asked,top=Number(best,"hits")/Math.Max(1,Number(best,"asked")),d=1-pace/Number(best,"seconds");so=share<top-.015?L("eyes.so_misses"):Math.Abs(d)<.02?L("eyes.so_same"):String.Format(L(d>0?"eyes.so_quicker":"eyes.so_slower"),Math.Round(Math.Abs(d)*100));}
                box.Children.Add(T(String.Format(L("eyes.live_found"),String.Format(L("say.of"),hits,asked),SightTime(pace)),15,"Text",false,2));if(so!="")box.Children.Add(T(so,15,so==L("eyes.so_misses")?"Danger":"Text",true,2));
            }
            if(sightTotal>1){double left=Math.Max(0,sightTotal-sightNumber)*sightEach+(job.Total-job.Done)*(pace>0?pace:sightEach/Math.Max(1,job.Total));box.Children.Add(T(String.Format(L("eyes.whole"),sightNumber,sightTotal,SightLong(left)),15,"Soft",false,0));}
        }
        Put(Frame(box,"Page","Line",16));
        if(sightJust!=""){var just=new StackPanel();just.Children.Add(T(L("eyes.last_one"),15,"Soft",true,2));just.Children.Add(T(sightJust,16,"Text"));Put(Frame(just,"Page","Line",14));}
        if(sightRows.Count>0){Put(Under(L("eyes.so_far")));Put(SightTable(sightRows));}
    }

    // Five things in a row: place, where, what was changed, what it found, how long it took. Everything else is in the details.
    FrameworkElement SightTable(List<Data> rows,bool play=false){
        int before=0;var grid=new Grid();foreach(double share in play?new[]{.45,1.75,2.1,1.35,.95,1.3}:new[]{.45,2.1,2.4,1.1,1.1})grid.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(share,GridUnitType.Star)});
        Action<int,FrameworkElement> cell=delegate(int column,FrameworkElement what){what.VerticalAlignment=VerticalAlignment.Center;Grid.SetRow(what,grid.RowDefinitions.Count-1);Grid.SetColumn(what,column);grid.Children.Add(what);};
        Func<string,string,bool,TextBlock> word=delegate(string text,string colour,bool strong){var t=T(text,15,colour,strong);t.Margin=new Thickness(6,8,6,8);return t;};
        grid.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});int at=0;foreach(var h in new[]{"","eyes.col_where","eyes.col_change","eyes.col_found","eyes.col_time"}.Concat(play?new[]{"eyes.play"}:new string[0]))cell(at++,word(h==""?"":L(h),"Accent",true));
        foreach(var r in rows){
            grid.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});int place=(int)Number(r,"place");bool ok=Yes(r,"ok");
            var line=new Border {Height=1,VerticalAlignment=VerticalAlignment.Top};line.SetResourceReference(Border.BackgroundProperty,"Line");Grid.SetRow(line,grid.RowDefinitions.Count-1);Grid.SetColumnSpan(line,play?6:5);grid.Children.Add(line);
            bool shared=place>0 && place==before;before=place;if(place>=1 && place<=3 && !shared)cell(0,Medal(place));else {var n=word(place>0?place.ToString():"–","Soft",false);n.HorizontalAlignment=HorizontalAlignment.Center;cell(0,n);}
            cell(1,word(SightPlace(Value(r,"setup")),"Text",place==1));cell(2,word(SightChange(Part(r,"change"),Value(r,"stage"))+(play && ok && Value(r,"key")==Value(sight,"saved")?"\n"+L("eyes.saved"):""),"Text",place==1));cell(3,word(ok?SightCount(r):SightWhy(r),ok?"Text":"Danger",place==1));cell(4,word(ok?SightTime(Number(r,"seconds")):"–","Text",place==1));
            if(play){string key=Value(r,"key"),long_=ok?SightLong(SightRuns(r)):"";var again=B("▶ "+long_,delegate {RunSight("--eyes-again "+key);},"Plain","SightPlay_"+key.Substring(0,Math.Min(6,key.Length)),L("eyes.play")+": "+SightPlace(Value(r,"setup"))+" · "+SightChange(Part(r,"change"),"")+(long_==""?"":", "+String.Format(L("eyes.takes"),long_)));again.IsEnabled=job==null;again.Margin=new Thickness(4,4,4,4);again.Padding=new Thickness(8,4,8,4);again.HorizontalAlignment=HorizontalAlignment.Left;cell(5,again);}
        }
        return Frame(grid);
    }

    // ---- the results ----
    void SightResults(){
        Top(L("eyes.results_title"),Nice(model));RoleLine();NeedSight();var rows=Rows(sight,"rows");Left(B(L("wizard.back"),delegate {Turn("speed");}));
        if(rows.Count==0){Put(T(L(sight==null?"say.reading_result":"say.not_tested")));return;}
        var best=rows.FirstOrDefault(r=>Value(r,"place")=="1");
        if(best!=null){
            var card=new StackPanel();var head=new WrapPanel();head.Children.Add(Medal(1));var name=T(L("eyes.best"),16,"Soft",true);name.Margin=new Thickness(8,4,0,4);head.Children.Add(name);card.Children.Add(head);
            card.Children.Add(T(SightLine(best),28,"Text",true,6));card.Children.Add(SetupStrip(Part(best,"layout"),best));card.Children.Add(T(SightChange(Part(best,"change"),""),16,"Text",true,2));
            card.Children.Add(T(Joined(" ",String.Format(L("eyes.found_all"),SightCount(best)),SightGain(best,rows)),15,"Text",false,10));
            if(Yes(best,"tight"))card.Children.Add(Notice("warn",L("eyes.tight"),L("eyes.tight_help")));
            var roomy=Value(sight,"roomy")==""?null:rows.FirstOrDefault(r=>Value(r,"key")==Value(sight,"roomy"));
            card.Children.Add(SightKeep(best,L("eyes.save"),roomy==null?"Primary":"Plain","SightSave"));
            var frame=Frame(card,"Page","Accent",18);frame.BorderThickness=new Thickness(2);Put(frame);
            if(roomy!=null){
                var other=new StackPanel();other.Children.Add(T(L("eyes.roomy"),16,"Soft",true,4));other.Children.Add(T(SightLine(roomy),20,"Text",true,6));other.Children.Add(SetupStrip(Part(roomy,"layout"),roomy));
                if(SightChange(Part(roomy,"change"),"")!="")other.Children.Add(T(SightChange(Part(roomy,"change"),""),16,"Text",true,2));
                other.Children.Add(T(L("eyes.roomy_help"),15,"Text",false,10));other.Children.Add(SightKeep(roomy,L("eyes.save_roomy"),"Primary","SightSaveRoomy"));Put(Frame(other,"Page","Line",18));
            }
        }
        if(Yes(sight,"more")){var further=B(L("eyes.more"),delegate {RunSight("--eyes-more");},"Plain","SightMore");further.IsEnabled=job==null;Put(Group(new[]{Entry(L("eyes.more_head"),L("eyes.more_help"),"",further)}));}
        Put(T(L("eyes.rule"),15,"Soft",false,12));Put(SightTable(rows,true));
        var good=rows.Where(r=>Yes(r,"ok")).ToList();var kinds=new[]{"name","words","sign","none"};var inside=new StackPanel();
        inside.Children.Add(LiveTable(new[]{L("eyes.col_where"),L("eyes.col_change"),L("eyes.col_worst"),L("eyes.col_off"),L("eyes.col_memory")},new[]{1.5,2.3,.9,.9,1.9},good.Select(r=>new Line {Cells=new[]{SightPlace(Value(r,"setup"))+(Strings(Part(r,"layout"),"split").Count()>1?" "+String.Join("/",Strings(Part(r,"layout"),"split")):""),SightExact(Part(r,"change"))==""?L("eyes.default"):SightExact(Part(r,"change")),SightTime(Number(r,"worst")),Value(r,"off")==""?"–":String.Format(L("eyes.pixels"),Math.Round(Number(r,"off"))),SightMemory(r)+(Yes(r,"spilled")?" · "+L("eyes.spilled"):"")}})));
        foreach(var r in good.Where(r=>Yes(r,"confirmed") || Yes(r,"early")))inside.Children.Add(T(SightPlace(Value(r,"setup"))+" · "+SightChange(Part(r,"change"),"")+": "+Joined(" ",Yes(r,"confirmed")?String.Format(L("eyes.confirmed"),SightTime(Number(r,"first_seconds")),SightTime(Number(r,"seconds"))):"",Yes(r,"early")?L("eyes.early"):""),15,"Text",false,8));
        inside.Children.Add(T(L("eyes.by_kind"),16,"Text",true,6));
        inside.Children.Add(LiveTable(new[]{L("eyes.col_where"),L("eyes.col_change")}.Concat(kinds.Select(k=>L("eyes.kind_"+k))).ToArray(),new[]{1.5,2.0,1.0,1.2,1.2,1.2},good.Select(r=>new Line {Cells=new[]{SightPlace(Value(r,"setup")),SightChange(Part(r,"change"),"")}.Concat(kinds.Select(k=>{var n=Strings(Part(r,"groups"),k).ToList();return n.Count<2?"":String.Format(L("say.of"),n[0],n[1]);})).ToArray()})));
        if(best!=null && Rows(best,"lost").Count>0){inside.Children.Add(T(L("eyes.lost"),16,"Text",true,6));inside.Children.Add(LiveTable(new[]{L("eyes.col_what"),L("eyes.col_answer"),L("eyes.col_missed")},new[]{2.6,1.2,.8},Rows(best,"lost").Select(r=>new Line {Cells=new[]{Value(r,"what"),Value(r,"reply"),String.Format(L("say.of"),Value(r,"times"),Value(best,"passes"))}})));}
        if(Value(sight,"command")!=""){var of=rows.FirstOrDefault(r=>Yes(r,"ok") && Value(r,"key")==Value(sight,"saved")) ?? best;if(of!=null)inside.Children.Add(T(String.Format(L("eyes.copy_of"),Joined(" · ",SightPlace(Value(of,"setup")),SightChange(Part(of,"change"),""))),15,"Soft",false,4));inside.Children.Add(Buttons(B(L("eyes.copy"),delegate {try{Clipboard.SetText(Value(sight,"command"));Say(L("eyes.copied"));}catch(System.Runtime.InteropServices.ExternalException){Say(L("eyes.not_copied"));}},"Plain","SightCopy")));}
        Put(Fold(L("eyes.details"),"sight.details",inside));
        Right(B(L("eyes.again"),delegate {Go("sight");},"Plain","SightAgain"),B(L("btn.to_summary"),delegate {Go("summary");},"Primary"));
    }
    // Says that a setting is the saved one, or offers to save it.
    FrameworkElement SightKeep(Data row,string words,string look,string id){
        string key=Value(row,"key");if(Value(sight,"saved")==key)return T(L("eyes.saved"),15,"goodText",true,0);
        return Buttons(B(words,delegate {string asked=model;Ask("models.py","--eyes-list \""+model+"\" --eyes-save "+key,false,delegate(Data r){sightAllAsked=false;TakeSight(r,asked);ReadAllSight();},delegate {});},look,id));
    }
    void SightSummary(){
        NeedSight();var saved=Rows(sight,"rows").FirstOrDefault(r=>Yes(r,"ok") && Value(r,"key")!="" && Value(r,"key")==Value(sight,"saved"));var best=saved ?? Rows(sight,"rows").FirstOrDefault(r=>Value(r,"place")=="1");bool ready=saved!=null;
        if(ready)Put(Notice("good",L("role.ready"),L("role.ready_help")));
        Put(Group(new[]{
            Entry(L("nav.model")+" · "+Nice(model),L("role.eyes"),L("role.only_eyes"),B(L("btn.change_model"),delegate {Go("model");})),
            Entry(L("nav.speed")+" · "+(best==null?L(sight==null?"say.reading_result":"eyes.not_yet"):SightLine(best)),best==null?"":Joined(" · ",SightPlace(Value(best,"setup")),SightChange(Part(best,"change"),""),Value(sight,"saved")==Value(best,"key")?L("eyes.saved"):""),"",B(L(best==null?"eyes.start_short":"eyes.results"),delegate {OpenPart("speed");},"Plain","OpenSight")),
            Entry(L("nav.skills"),L("role.not_needed_short"),"")}));
        Left(B(L("btn.another_model"),delegate {Go("model");}));if(best!=null)Right(B(L("role.finish"),delegate {window.Close();},"Primary","SightFinish"));
    }
    // Every search for eyes that was ever measured, next to the other results.
    void VisionHistory(){
        ReadAllSight();ResultHead(true);if(sightAll==null){Put(T(L("say.reading_result")));return;}
        var since=period==0?DateTime.MinValue:DateTime.Now.AddDays(-period);Func<Data,DateTime> when=delegate(Data r){DateTime t;string s=Value(r,"time");return DateTime.TryParseExact(s.Length>16?s.Substring(0,16):s,"yyyy-MM-dd HH:mm",CultureInfo.InvariantCulture,DateTimeStyles.None,out t)?t:DateTime.MinValue;};
        Listing(new[]{L("models.model"),L("col.date"),L("eyes.col_where"),L("eyes.col_change"),L("eyes.col_found"),L("eyes.col_time")},new[]{2.0,1.1,1.4,1.7,1.0,.9},Rows(sightAll,"rows").Where(r=>(ofModel=="" || Value(r,"model")==ofModel) && when(r)>=since).Select(r=>new Line {Tag=r,Cells=new[]{Nice(Value(r,"model")),Day(when(r)),SightPlace(Value(r,"setup")),SightChange(Part(r,"change"),""),Yes(r,"ok")?SightCount(r):SightWhy(r),Yes(r,"ok")?SightTime(Number(r,"seconds")):""}}).ToList(),
            delegate(Line l){var r=(Data)l.Tag;return new[]{Nice(Value(r,"model"))+" · "+Day(when(r)),Yes(r,"ok")?SightLine(r)+" · "+SightMemory(r):SightWhy(r)};},
            delegate(Line l){var r=(Data)l.Tag;Fields_(Nice(Value(r,"model")),new[]{"models.model",Value(r,"model"),"col.date",Value(r,"time"),"eyes.col_where",SightPlace(Value(r,"setup")),"eyes.col_change",Yes(r,"ok") && SightExact(Part(r,"change"))==""?L("eyes.default"):SightExact(Part(r,"change")),"eyes.col_found",SightCount(r),"eyes.col_time",SightTime(Number(r,"seconds")),"eyes.col_worst",SightTime(Number(r,"worst")),"eyes.col_memory",SightMemory(r)});});
    }
}
