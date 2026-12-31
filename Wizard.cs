// User-facing text must use translation keys only, including English. Edit language resources first.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using Data=System.Collections.Generic.Dictionary<string,object>;
// The five steps of the setup, from the first choice of a model to daily work, and the checks that belong to them.
sealed partial class Calibration {
    static readonly int[] Counts={10,20,30,40,60,100},PerWay={5,10,15,20,30,50,100,200,500,1200};
    // Internet models that did the same practice tasks on one evening: name, tasks done, all tasks, dollars for one task.
    static readonly string[][] Tried={new[]{"qwen/qwen4-35b-a3b","8","8","0.004"},new[]{"deepseek/deepseek-v4.1-flash-1214","8","8","0.009"},new[]{"anthropic/claude-haiku-5.5","8","8","0.011"}};
    string model="",pick="",netPick="",netWords="",findWords="",others="",spend="1.00";bool local,server=true,loaded,finding,searched,webTips=true,quickTune,freshTest;int most=10,asked=20;string starring="";
    Data map,speed,tuned,failed,pc=new Data(),stored=new Data();List<Data> mine=new List<Data>(),library=new List<Data>(),motors=new List<Data>(),compared=new List<Data>();List<string> catalog;
    // What Yak found on this computer for the chosen model (models.py --advise), what the person chose to compare, and how the ways stand during a search.
    Data advice,speedPlan;bool runDetailsOpen;string adviceFor="",runOrder="engine",resultKind="all",scope="auto",testMode="even",oneWay="";int perWay=10;bool adaptiveMode,advancedOpen;readonly HashSet<string> offCards=new HashSet<string>(),picked=new HashSet<string>();readonly Dictionary<string,Data> wayNow=new Dictionary<string,Data>();
    HashSet<string> rivals,fuels;string winner="",moreFor="",check="short";readonly HashSet<string> areas=new HashSet<string>(areaNames);

    static string CardName(Data pc,string id){var card=Rows(pc,"cards").FirstOrDefault(c=>Value(c,"id")==id);return card==null?id:PlainCard(Value(card,"name"));}
    static string PlainCard(string name){return name.Replace("NVIDIA ","").Replace("GeForce ","");}
    static List<string> Texts(Data row,string key){object v;var many=row!=null && row.TryGetValue(key,out v)?v as System.Collections.IEnumerable:null;return many==null || many is string?new List<string>():many.Cast<object>().Select(x=>Convert.ToString(x,CultureInfo.InvariantCulture)).ToList();}
    static double Number(Data row,string key){double v;return Double.TryParse(Value(row,key),NumberStyles.Float,CultureInfo.InvariantCulture,out v)?v:0;}
    static Data Part(Data row,string key){object v;return row!=null && row.TryGetValue(key,out v)?v as Data:null;}
    static List<Data> Rows(Data row,string key){object v;var many=row!=null && row.TryGetValue(key,out v)?v as System.Collections.IEnumerable:null;return many==null?new List<Data>():many.OfType<Data>().ToList();}
    static bool Yes(Data row,string key){return Value(row,key)=="True";}
    static object Raw(Data row,string key){object v;return row!=null && row.TryGetValue(key,out v)?v:null;}
    static bool Named(string name){return Regex.IsMatch(name,@"^[A-Za-z0-9_.:/-]{1,180}$");}

    // ---- what is known about the model in use ----
    Data Mine(string name){return mine.FirstOrDefault(m=>Value(m,"name")==name);}
    Data Own {get {return local?Mine(model):null;}}
    static string ChosenWay(Data own){return Value(Part(own,"layout"),"chosen");}
    static Data Way(Data own){return Part(Part(Part(own,"layout"),"profiles"),ChosenWay(own));}
    static string EngineOf(Data own){var way=Way(own);return way==null?"ollama":Value(Part(way,"layout"),"engine");}
    string Motor(string kind){var m=motors.FirstOrDefault(x=>Value(x,"name")==kind);return Engine(kind)+(m==null || Value(m,"version")==""?"":" "+Value(m,"version"));}
    string With(){return Nice(model)+(local?" "+String.Format(L("say.with"),Engine(EngineOf(Own))):" · "+L("say.online"));}
    // A layout in words: where the model lies.
    string Where(Data layout,Data result){return Configs.Place(L,layout,result,c=>CardName(pc,c));}
    string Extras(Data layout){return Configs.Extras(L,layout,c=>CardName(pc,c));}
    string Memory(Data result){
        var p=Part(result,"places");if(p==null || p.Count==0)return L("say.unknown");
        return String.Join(" + ",p.Keys.Select(k=>(k=="memory"?L("say.ram"):k=="cards"?L("strain.cards"):CardName(pc,k))+" "+String.Format(L("size.short"),(Number(p,k)/1024).ToString("0.0",CultureInfo.CurrentCulture))));
    }
    static string Rate(Data row,string key){
        return Number(row,key)>0?Number(row,key).ToString("#,0.#",CultureInfo.CurrentCulture):L("configs.no_time");
    }
    static string FirstWord(Data row){
        if(Number(row,"first_word")<=0)return L("results.no_first_word");
        string time=String.Format(L("unit.seconds"),Number(row,"first_word").ToString("0.0",CultureInfo.CurrentCulture));
        return Yes(row,"estimated")?String.Format(L("say.estimate"),time):time;
    }
    static string Rates(Data row){return Number(row,"first_word")>0?String.Format(L("say.rates"),Rate(row,"reading"),Rate(row,"writing"),FirstWord(row)):String.Format(L("say.rates_two"),Rate(row,"reading"),Rate(row,"writing"));}
    static string Why(string why){return L("layout.why_"+(why==""?"failed":why));}
    // The newest result of each task, and beside it the best whole run, so that a good run is not hidden by later tries.
    readonly HashSet<string> openDetails=new HashSet<string>();
    // A model of this PC by its readable name; an online one by its short id in words.
    static string Nice(string model){return String.IsNullOrEmpty(model)?"":model.Contains("/")?NetWords(Short(model)):Friendly(model);}
    static string NetWords(string id){return String.Join(" ",id.Split('-').Where(w=>w!="").Select(w=>Regex.IsMatch(w,@"^a?\d+b$")?w.ToUpperInvariant():Char.ToUpperInvariant(w[0])+w.Substring(1)));}
    static string Friendly(string model){
        string s=Short(model);int dot=s.IndexOf('.',Math.Max(0,s.LastIndexOf('-')));
        var q=Regex.Match(s,@"([.-](ud-)?(i?q\d[\w]*|bf16|f16|f32|mxfp4\w*))$",RegexOptions.IgnoreCase);string quant=q.Success?q.Groups[3].Value.ToUpperInvariant():"";if(q.Success)s=s.Substring(0,q.Index);s=Regex.Replace(s,@"[.-]i1$","",RegexOptions.IgnoreCase);
        var words=Regex.Split(s,@"[-_ :]+").Where(w=>w!="" && !Regex.IsMatch(w,@"^(instruct|chat|gguf|i1|it|latest)$",RegexOptions.IgnoreCase)).ToList();
        var size=new List<string>();var name=new List<string>();
        foreach(var w in words){if(Regex.IsMatch(w,@"^a?\d+(\.\d+)?[bm]$",RegexOptions.IgnoreCase))size.Add(w.ToUpperInvariant());else name.Add(Regex.IsMatch(w,@"^(gui|agw|moe|vl|ocr|llm|qat|gpt|oss)$",RegexOptions.IgnoreCase)?w.ToUpperInvariant():Char.ToUpperInvariant(w[0])+w.Substring(1));}
        string head=String.Join(" ",name).Replace("GUI Owl","GUI-Owl").Replace("GPT OSS","GPT-OSS");
        return name.Count==0?Short(model):head+(size.Count>0?" · "+String.Join("-",size):"")+(quant!=""?" · "+quant:"");
    }
    string Skilled(Data own){
        if(Number(own,"tasks")==0)return L("say.not_tested");
        string now=String.Format(L("say.completed"),Value(own,"done"),Value(own,"tasks"));
        if(Number(own,"best_tasks")>0 && (Value(own,"best_done")!=Value(own,"done") || Value(own,"best_tasks")!=Value(own,"tasks")))now+=" · "+String.Format(L("say.best_run"),Value(own,"best_done"),Value(own,"best_tasks"),Value(own,"best_time"));
        return now;
    }
    void ReadModels(Data row){
        pc=Part(row,"pc") ?? pc;if(Value(row,"event")=="no_server")server=false;if(Value(row,"event")!="models")return;server=Value(row,"ollama")!="False" && Value(row,"ollama")!="false";
        mine=Rows(row,"models");motors=Rows(row,"engines");if(!loaded || model==""){if(Value(row,"chosen")!="")model=Value(row,"chosen");local=Mine(model)!=null;}if(pick=="" || Mine(pick)==null)pick=local?model:"";
    }
    void ReadMap(Data row){if(Value(row,"event")=="map"){map=row;if(model==""){model=Value(row,"model");local=model!="" && !model.Contains("/");}}}
    void ReadProfiles(Data row){if(Value(row,"event")=="profiles")stored=Part(row,"profiles") ?? new Data();}
    bool rereading; // A check has ended and its result is being read. Until then nobody may be told that it was not tested.
    void Refresh(){rereading=true;Ask("models.py","--list",false,ReadModels,delegate {loaded=true;rereading=false;});}
    void RefreshMap(){Ask("studio.py","--map",false,ReadMap,delegate {});Ask("studio.py","--profiles",false,ReadProfiles,delegate {});}
    void Use(string name,bool here,string next){
        if(!Named(name)){Say(L("studio2.models_wrong"));return;}
        bool fine=false;Ask("models.py",(here?"--use":"--use-cloud")+" \""+name+"\"",true,delegate(Data row){fine=Value(row,"event")=="used";},delegate {
            if(!fine){note=L("wizard.not_used");return;}
            if(name!=model){map=speed=tuned=failed=null;Note("model_used",Nice(name));}model=pick=name;local=here;RefreshMap();Go(next);
        });
    }

    void SetupPages(){
        Add("model","model",ModelPage);Add("guide","model",GuidePage);Add("share","skills",SharePage);Add("online","model",OnlinePage);Add("compare","model",ComparePage);Add("compare.run","model",CompareRun);Add("compared","model",ComparedPage);
        Add("speed","speed",SpeedPage);Add("speed.run","speed",SpeedRun);Add("speed.results","speed",SpeedResults);Add("engines","speed",EnginesPage);Add("manual.cpu","speed",ManualPage);Add("manual.cards","speed",ManualPage);Add("manual.failed","speed",ManualFailed);
        Add("skills","skills",SkillsPage);Add("skills.choose","skills",ChooseSkills);Add("skills.run","skills",SkillsRun);Add("skills.results","skills",SkillsResults);Add("aiming.run","skills",AimingRun);
        Add("improve","improve",ImprovePage);Add("improve.run","improve",SkillsRun);Add("improve.results","improve",ChangePage);Add("profile","improve",ProfilePage);Add("profile.delete","improve",ProfileDelete);
        Add("colors","colors",ColorsPage);Add("summary","summary",SummaryPage);Add("sight","speed",SightPage);Add("sight.run","speed",SightRun);Add("sight.results","speed",SightResults);Add("skip.skills","skills",NotNeeded);Add("skip.improve","improve",NotNeeded);Add("abilities","abilities",AbilitiesPage);Add("diagnostics","diagnostics",DiagnosticsPage);Add("diagnostics.results","diagnostics",DiagnosticResults);Add("diagnostics.details","diagnostics",DiagnosticDetails);
    }
    bool Tuned {get {return speed!=null || Rows(Own,"tries").Count>0;}}
    // Where a place at the side leads: to its results when there are some, otherwise to its first page.
    void OpenPart(string key){
        if(job!=null && job.Page!="" && homes[job.Page]==key){Go(job.Page);return;}
        if(ForEyes){
            if(key=="speed"){sightSeek=sightModel!=model || sight==null;Go(sightModel==model && sight!=null && Rows(sight,"rows").Count>0 && Part(sight,"left")==null?"sight.results":"sight");return;}
            if(key=="skills" || key=="improve"){Go("skip."+key);return;}
        }
        Go(key=="speed" && local && Tuned?"speed.results":key=="skills" && Tested?"skills.results":key=="practice"?"practice.apps":key=="clicks"?"clicks.buttons":key=="results"?"results.tests":key);
    }
    bool Tested {get {return map!=null && Number(map,"tasks")>0;}}

    void ColorsPage(){Top(L("colors.title"),L("colors.help"));Put(new ColorsView(window).Body);Left(B(L("wizard.back"),delegate {Back("model");}));}
    // A part that stays folded until somebody wants it, and stays as it was left.
    readonly HashSet<string> folds=new HashSet<string>();
    Expander Fold(string title,string id,UIElement content){
        var inner=content as FrameworkElement;if(inner!=null)inner.Margin=new Thickness(0,10,0,4);
        var one=new Expander {Header=T(title,16,"Text",true),Content=content,IsExpanded=folds.Contains(id),Margin=new Thickness(0,8,0,8)};AutomationProperties.SetName(one,title);AutomationProperties.SetAutomationId(one,"Fold_"+id);
        one.Expanded+=delegate {folds.Add(id);};one.Collapsed+=delegate {folds.Remove(id);};return one;
    }

    // ---- 1 model ----
    void ModelPage(){
        ReadOffers();Top(L("page.model"),"");RoleCards();TabRow("model","online");
        if(!loaded){Put(T(L("wizard.looking")));return;}
        if(!server)Put(Notice("warn",L("say.no_server"),L("wizard.no_server")));
        {var line=new DockPanel {Margin=new Thickness(0,0,0,10)};var help=B(L("guide.start"),delegate {Go("guide");},mine.Count==0 || !local && model==""?"Primary":"Plain","GuideStart",L("guide.card")+" "+L("guide.start"));DockPanel.SetDock(help,Dock.Right);line.Children.Add(help);var yours=Under(L("guide.yours"));yours.Margin=new Thickness(0);yours.VerticalAlignment=VerticalAlignment.Center;line.Children.Add(yours);Put(line);}
        if(ForEyes)ReadAllSight();
        var rows=new List<FrameworkElement>();
        foreach(var one in mine.Where(m=>!ForEyes || Yes(m,"sees")).OrderByDescending(m=>arrived!="" && Value(m,"name").Split(new[]{":latest"},StringSplitOptions.None)[0]==arrived).ThenByDescending(m=>local && Value(m,"name")==model)){
            var m=one;string name=Value(m,"name");bool now=local && name==model;
            // One short line a person can compare at a glance; sizes, tokens/s and counts are under Settings and details.
            var best=Part(m,"best_result");string fit=Value(m,"fit");
            var text=Joined(" · ",L(Yes(m,"sees")?"say.sees":"say.blind"),L("fit."+(fit==""?"card":fit=="card" && Number(m,"table_gb")>0?"card_memory":fit)),String.Format(L("size.short"),Number(m,"gb").ToString("0.0",CultureInfo.CurrentCulture)))+"\n"+
                Joined(" · ",Number(m,"tasks")==0?L("say.skills_not_tested"):String.Format(L("say.completed"),Value(m,"done"),Value(m,"tasks")),Number(m,"in_use_step")>0?String.Format(L(now?"say.in_use_step":"say.saved_step"),String.Format(L("report.seconds"),Number(m,"in_use_step").ToString("0.0",CultureInfo.CurrentCulture))):"",
                    Number(m,"fastest_step")>0 && (Number(m,"in_use_step")<=0 || Number(m,"fastest_step")<Number(m,"in_use_step")*.97 && Number(m,"fastest_step").ToString("0.0")!=Number(m,"in_use_step").ToString("0.0"))?String.Format(L("say.fastest_known"),String.Format(L("report.seconds"),Number(m,"fastest_step").ToString("0.0",CultureInfo.CurrentCulture))):"");
            if(ForEyes)text=text.Split('\n')[0]+"\n"+SightOf(name);
            var more=Sizes.Of(m,L)+" · "+L(Yes(m,"sees")?"say.sees":"say.blind")+" · "+Skilled(m)+(Number(m,"tried")>0?" · "+String.Format(L("say.configs_measured"),Value(m,"tried")):"")+(Number(m,"best_writing")>0?"\n"+String.Format(L("say.best_speed"),Value(m,"best_reading"),Value(m,"best_writing"),FirstWord(m))+(Value(m,"best_quality")!=""?" · "+String.Format(L("say.best_quality"),Value(m,"best_quality")):" · "+String.Format(L("say.best_right"),Value(m,"best_right"),Value(m,"best_of"))):"")+(Value(m,"fit")=="too_big"?" · "+L("say.too_big"):Value(m,"fit")!="card"?" · "+L("say.slow_here"):"");
            var used=Part(m,"best_layout");if(ForEyes)used=Part(Part(Part(sightAll,"best"),name),"layout");
            var below=new StackPanel();if(used!=null)below.Children.Add(SetupStrip(used,ForEyes?null:Part(m,"best_result")));
            var moreText=T(Short(name)+"\n"+more,13,"Soft");moreText.TextWrapping=TextWrapping.Wrap;moreText.Margin=new Thickness(0,4,0,0);
            // A plain button inside the row opens the details in place: it does not choose the row or draw the page again.
            bool isOpen=openDetails.Contains(name);moreText.Visibility=isOpen?Visibility.Visible:Visibility.Collapsed;
            var head=T((isOpen?"▴ ":"▾ ")+L("say.details"),13,"Soft",true);
            var link=new Button {Template=new ControlTemplate(typeof(Button)){VisualTree=new FrameworkElementFactory(typeof(ContentPresenter))},Content=head,Cursor=Cursors.Hand,HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(0,4,0,0),FocusVisualStyle=Look("Ring")};
            AutomationProperties.SetName(link,L("say.details")+", "+Friendly(name));AutomationProperties.SetAutomationId(link,"ModelDetails");
            link.Click+=delegate {bool o=!openDetails.Contains(name);if(o)openDetails.Add(name);else openDetails.Remove(name);moreText.Visibility=o?Visibility.Visible:Visibility.Collapsed;head.Text=(o?"▴ ":"▾ ")+L("say.details");};
            below.Children.Add(link);below.Children.Add(moreText);
            rows.Add(Marked(name,Choice("models",Friendly(name),text,now?L("say.current"):pick==name?L("say.selected"):!ForEyes && Yes(m,"recommended")?L("say.recommended"):"",pick==name,delegate {pick=name;Draw();},null,below)));
        }
        if(rows.Count>0)Put(Group(rows));else if(ForEyes && mine.Count>0)Put(Notice("info",L("role.none_see"),L("role.none_see_help")));else if(server)Put(Notice("info",L("say.no_models"),L("say.no_models_help")));
        var chosen=Mine(pick);
        // A model that cannot see is the wrong one for work on the screen. That comes before how well it did.
        bool blind=chosen!=null && !Yes(chosen,"sees");
        {int hidden=ForEyes?mine.Count(m=>!Yes(m,"sees")):0;if(hidden>0)Put(T(String.Format(L("role.hidden"),hidden),15,"Soft",false,12));}
        if(chosen!=null && !blind && !ForEyes && Yes(chosen,"weak"))Put(Notice("warn",L("say.stay_near"),Number(chosen,"tasks")<4?L("say.stay_near_answers"):String.Format(L("say.stay_near_help"),Value(chosen,"done"),Value(chosen,"tasks"))));
        else if(blind)Put(Notice(Goal()=="text"?"info":"warn",L("say.text_only"),L("say.text_only_help")));
        if(!local && model!="")Put(Notice("info",String.Format(L("say.online_now"),Short(model)),L("say.online_now_help")));
        Put(Buttons(mine.Count>0?B(L("btn.compare"),delegate {Go("compare");}):null,B(L("btn.find"),delegate {finding=!finding;Draw();if(finding)FocusOn("TextBox|"+L("say.find_field"));}),B(L("btn.add_file"),AddFile)));
        if(finding)FindModels();
        if(chosen!=null)Right(B(L(ForEyes?"role.go_eyes":local && pick==model?"btn.to_speed":"btn.use_to_speed"),delegate {if(local && pick==model)Go("speed");else Use(pick,true,"speed");},blind && Goal()!="text"?"Plain":"Primary"));
        else if(!local && model!="")Right(B(L("btn.to_skills"),delegate {Go("skills");},"Primary"));
    }
    bool folderAsked;
    void FindModels(){
        // The folder of the downloads is shown at once, so that Hugging Face can be searched without anything else first.
        if(folder=="" && !folderAsked){folderAsked=true;Ask("models.py","--folder \"?\"",false,ReadFolder,delegate {Draw();});}
        var words=Edit(findWords);words.TextChanged+=delegate {findWords=words.Text;};
        Action search=delegate {searched=true;library.Clear();Ask("models.py","--search \""+Regex.Replace(findWords,@"[^\w .:-]","")+"\"",false,delegate(Data row){if(Value(row,"event")=="found")library=Rows(row,"models");},delegate {searched=false;note=library.Count==0 && hub.Count==0?L("wizard.nothing"):"";});string plain=Regex.Replace(findWords,@"[^\w .:-]","").Trim();hub=new List<Data>();if(plain!="")Ask("models.py","--hub \""+plain+"\"",false,delegate(Data row){ReadFolder(row);if(Value(row,"event")=="hub")hub=Rows(row,"models");},delegate {if(hub.Count>0)note="";Draw();});Draw();};
        words.KeyDown+=delegate(object s,System.Windows.Input.KeyEventArgs e){if(e.Key==System.Windows.Input.Key.Enter)search();};
        Put(Under(L("btn.find")));Put(Labelled(L("say.find_field"),words));var go=Buttons(B(L("wizard.search"),search));go.Margin=new Thickness(0,12,0,8);Put(go);if(searched)Put(T(L("wizard.looking")));
        var rows=new List<FrameworkElement>();
        foreach(var one in library.Take(12)){
            string name=Value(one,"best"),head=name==""?Value(one,"name"):name;var text=(Yes(one,"known")?String.Format(L("size.short"),Value(one,"gb"))+" · ":"")+(Yes(one,"sees")?L("say.sees")+" · ":"")+(!Yes(one,"known")?L("say.size_unknown"):name==""?L("say.too_big"):Value(one,"fit")=="shared"?L("say.divided")+" · "+Value(one,"about"):Value(one,"about"));
            rows.Add(Marked(head,Entry(head,text,"",name==""?null:B(L("wizard.download"),delegate {Download(name);},"Plain",null,L("wizard.download")+" "+name))));
        }
        if(rows.Count>0){Put(Under(L("from.ollama_title")));Put(Group(rows));}
        // Files from Hugging Face go into a folder that the person chooses.
        if(hub.Count==0 && folder=="")return;
        Put(Under(L("hub.title")));
        Put(Group(new[]{Entry(L("hub.folder"),folder+" · "+String.Format(L("hub.free"),folderFree),"",B(L("hub.change"),PickFolder,"Plain","HubFolder"))}));
        var files=new List<FrameworkElement>();foreach(var one in hub){string name=Value(one,"name");files.Add(Marked(name,Entry(name,String.Format(L("size.short"),Value(one,"gb"))+" · "+L(Yes(one,"sees")?"say.sees":"say.blind")+(Value(one,"fit")=="card"?"":" · "+L("say.divided")),"",B(L("wizard.download"),delegate {HubDownload(name);},"Plain",null,L("wizard.download")+" "+name))));}
        if(files.Count>0)Put(Group(files));
    }
    List<Data> hub=new List<Data>();string folder="",folderFree="",roomyDrive="",roomyFree="";
    void ReadFolder(Data r){if(Value(r,"event")=="folder"){folder=Value(r,"folder");folderFree=Value(r,"free_gb");roomyDrive=Value(r,"roomy");roomyFree=Value(r,"roomy_gb");}}
    void PickFolder(){
        using(var ask=new System.Windows.Forms.FolderBrowserDialog()){ask.Description=L("hub.folder");ask.ShowNewFolderButton=true;ask.SelectedPath=folder;if(ask.ShowDialog()!=System.Windows.Forms.DialogResult.OK)return;
            Ask("models.py","--folder \""+ask.SelectedPath.TrimEnd('\\')+(ask.SelectedPath.Length<4?"/":"")+"\"",true,ReadFolder,delegate {Draw();});}
    }
    // A model that was just downloaded stands first, chosen, with the button that uses it.
    string arrived="";
    void Arrived(string name){string found=note;pick=arrived=name;offers=null;offersAsked=false;Ask("models.py","--folder \"?\"",false,ReadFolder,delegate {});if(page=="guide"){Turn("model");note=found;}}
    void HubDownload(string name,string from="hf"){
        bool ok=false;string why="",got="";Run(new Job {Kind="get",Title=L("run.download")},"models.py","--hub-get \""+name+"\" --source "+from,delegate(Data row){ReadFolder(row);if(Value(row,"event")=="get_end"){ok=Yes(row,"ok");why=Value(row,"why");got=Value(row,"model");}},delegate {note=L(ok?"wizard.got":why=="space"?"hub.space":why=="damaged"?"hub.damaged":"wizard.not_got");if(ok){library.Clear();hub.Clear();finding=false;Arrived(got);}Refresh();});
    }
    void AddFile(){
        var ask=new Microsoft.Win32.OpenFileDialog {Filter=L("say.model_file")+"|*.gguf"};if(ask.ShowDialog(window)!=true)return;string added="";
        Ask("models.py","--add-file \""+ask.FileName+"\"",true,delegate(Data r){if(Value(r,"event")=="added" && Yes(r,"ok"))added=Value(r,"model");},delegate {note=added==""?L("say.file_not_added"):String.Format(L("say.file_added"),added);if(added!="")pick=added;Refresh();});
    }
    void Download(string name){
        bool ok=false;string why="";Run(new Job {Kind="get",Title=L("run.download")},"models.py","--get \""+name+"\"",delegate(Data row){if(Value(row,"event")=="get_end"){ok=Yes(row,"ok");why=Value(row,"why");}},delegate {note=L(ok?"wizard.got":why=="old_server"?"wizard.old_server":"wizard.not_got");if(ok){library.Clear();finding=false;Arrived(name);}Refresh();});
    }
    // The list of the provider is public. No key and nothing about the person is sent for it.
    void ReadCatalog(){
        var program=PythonPath();if(catalog!=null || searched || program.Length==0)return;searched=true;Draw();
        var p=new System.Diagnostics.Process {StartInfo=new System.Diagnostics.ProcessStartInfo(program,"-I -B -u worker.py"){WorkingDirectory=AppDomain.CurrentDomain.BaseDirectory,UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,StandardOutputEncoding=System.Text.Encoding.UTF8}};
        var strings=labels;System.Threading.Tasks.Task.Run(async delegate {
            List<string> names=null;
            try{
                p.Start();await Write(p,new {strings=strings,mode="catalog",provider=3,apiKey="",role=""});string line;
                while((line=await p.StandardOutput.ReadLineAsync())!=null){var ev=new System.Web.Script.Serialization.JavaScriptSerializer {MaxJsonLength=Int32.MaxValue}.Deserialize<Event>(line);if(ev.kind=="utility"){names=new System.Web.Script.Serialization.JavaScriptSerializer {MaxJsonLength=Int32.MaxValue}.Deserialize<string[]>(ev.text).ToList();break;}if(ev.kind=="catalogError")break;}
            }catch(Exception){}
            finally{try{if(!p.HasExited)p.Kill();}catch(Exception){}p.Dispose();}
            var ignored=window.Dispatcher.BeginInvoke(new Action(delegate {searched=false;catalog=names;note=names==null?L("catalog.network"):"";Draw();}));
        });
    }
    // The provider's whole list, found by what a model can do, how well it did in Yak's tests and what it costs.
    List<Data> netModels;bool netLoading,netSees=true,netFree,netTested,netNew,netAll;string netCap="any",netPrice="any",netSort="recommended";
    static List<string> Strings(Data r,string k){object v;if(r==null || !r.TryGetValue(k,out v) || v==null || v is string)return new List<string>();var many=v as System.Collections.IEnumerable;return many==null?new List<string>():many.Cast<object>().Select(x=>Convert.ToString(x,CultureInfo.InvariantCulture)).ToList();}
    void ReadNet(){
        if(netModels!=null || netLoading)return;netLoading=true;List<Data> got=null;
        Ask("models.py","--net-list",false,delegate(Data r){if(Value(r,"event")=="net_list")got=Rows(r,"models");},delegate {netLoading=false;netModels=got??new List<Data>();});
    }
    // Dollars for 100 Yak tasks: measured for tested models, else estimated from the token prices of a typical task (screens included).
    static double NetCost(Data m,out bool measured){
        var t=Tried.FirstOrDefault(x=>x[0]==Value(m,"id"));measured=t!=null;
        if(t!=null)return Double.Parse(t[3],CultureInfo.InvariantCulture)*100;
        if(Value(m,"input")=="" || Value(m,"output")=="")return -1;
        return Number(m,"input")*5+Number(m,"output")*0.3;
    }
    static readonly string[] MakerColours={"#3B6FD8","#D9480F","#2B8A3E","#7048E8","#C2255C","#0B7285","#E67700","#5C677D","#9C36B5","#1971C2"};
    static FrameworkElement MakerMark(string id,string name){
        string maker=id.Contains("/")?id.Substring(0,id.IndexOf('/')).TrimStart('~'):id;string shown=name.Contains(":")?name.Substring(0,name.IndexOf(':')):maker;
        var parts=Regex.Split(shown.Trim(),@"[\s\-_.]+").Where(p=>p!="").ToList();string letters=parts.Count>1?""+parts[0][0]+parts[1][0]:shown.Length>1?shown.Substring(0,2):shown;
        int h=0;foreach(char c in maker.ToLowerInvariant())h=(h*31+c)&0x7fffffff;
        var back=(System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(MakerColours[h%MakerColours.Length]);
        var t=new TextBlock {Text=letters.ToUpperInvariant(),FontSize=13,FontWeight=FontWeights.Bold,Foreground=System.Windows.Media.Brushes.White,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
        return new Border {Width=38,Height=38,CornerRadius=new CornerRadius(19),Background=new System.Windows.Media.SolidColorBrush(back),Child=t,Margin=new Thickness(0,0,14,0),VerticalAlignment=VerticalAlignment.Center,ToolTip=shown};
    }
    static string NetName(Data m){string n=Value(m,"name");return n.Contains(":")?n.Substring(n.IndexOf(':')+1).Trim():n==""?Short(Value(m,"id")):n;}
    void OnlinePage(){
        Top(L("page.model"),model==""?"":String.Format(L(local?"say.now_local":"say.now_online"),local?Friendly(model):Short(model)));TabRow("model","online");
        Put(Notice("warn",L("say.costs_money"),L("say.costs_money_help")));
        ReadNet();
        var words=Edit(netWords,false,L("net.search_hint"));AutomationProperties.SetAutomationId(words,"OnlineSearch");AutomationProperties.SetName(words,L("net.search_hint"));
        var fields=new Fields {Margin=new Thickness(0,0,0,10)};fields.Children.Add(Labelled(L("net.search"),words));fields.Children.Add(Labelled(L("say.provider"),Edit("OpenRouter",true)));Put(fields);
        var count=T("",14,"Soft",false,0);var list=new StackPanel();
        Button use=B(L("btn.use_online"),delegate {if(netPick=="")return;if(!local && netPick==model)Go("skills");else Use(netPick,false,"skills");},"Primary","UseOnline");
        Action pickChanged=delegate {use.IsEnabled=netPick!="";var chosen=netModels==null?null:netModels.FirstOrDefault(m=>Value(m,"id")==netPick);
            use.Content=!local && netPick==model && netPick!=""?L("btn.to_skills"):netPick==""?L("btn.use_online"):String.Format(L("net.use_named"),chosen==null?Short(netPick):NetName(chosen));};
        Action fill=null;
        var chips=new WrapPanel {Margin=new Thickness(0,0,0,6)};
        Func<string,bool,Action<bool>,Tick> chip=delegate(string key,bool on,Action<bool> set){var c=Mark(L(key),on,delegate(bool v){set(v);netAll=false;fill();});c.Margin=new Thickness(0,0,18,6);return c;};
        chips.Children.Add(chip("net.sees",netSees,delegate(bool v){netSees=v;}));chips.Children.Add(chip("net.free",netFree,delegate(bool v){netFree=v;}));
        chips.Children.Add(chip("net.tested",netTested,delegate(bool v){netTested=v;}));chips.Children.Add(chip("net.new",netNew,delegate(bool v){netNew=v;}));Put(chips);
        var drops=new WrapPanel {Margin=new Thickness(0,0,0,10)};
        Func<string[],string,Action<string>,string,ComboBox> drop=delegate(string[] keys,string on,Action<string> set,string name){var d=Pick(keys.Select(k=>new KeyValuePair<string,string>(k,L("net."+name+"_"+k))),on,delegate(string v){set(v);netAll=false;fill();});d.MinWidth=170;d.Margin=new Thickness(0,0,10,0);AutomationProperties.SetName(d,L("net."+name));return d;};
        drops.Children.Add(drop(new[]{"any","see","make","audio","files"},netCap,delegate(string v){netCap=v;},"cap"));
        drops.Children.Add(drop(new[]{"any","free","low","mid","high"},netPrice,delegate(string v){netPrice=v;},"price"));
        drops.Children.Add(drop(new[]{"recommended","cheap","new","name"},netSort,delegate(string v){netSort=v;},"sort"));
        Put(drops);
        var countRow=new DockPanel {Margin=new Thickness(0,0,0,8)};var reset=B(L("net.reset"),delegate {netSees=true;netFree=netTested=netNew=netAll=false;netCap=netPrice="any";netSort="recommended";netWords="";Draw();},"Plain","NetReset");DockPanel.SetDock(reset,Dock.Right);countRow.Children.Add(reset);countRow.Children.Add(count);count.VerticalAlignment=VerticalAlignment.Center;Put(countRow);
        Put(list);
        fill=delegate {
            list.Children.Clear();
            if(netModels==null){count.Text=L("net.loading");return;}
            string typed=netWords.Trim();double now=(DateTime.UtcNow-new DateTime(1970,1,1)).TotalSeconds;
            var all=netModels.Where(m=>Value(m,"id")!="").ToList();
            if(typed.Contains("/") && Named(typed) && !all.Any(m=>Value(m,"id")==typed))all.Add(new Data {{"id",typed},{"name",typed}});
            Func<Data,bool> sees=m=>Strings(m,"ins").Contains("image") || Value(m,"name")==Value(m,"id");
            var shown=all.Where(m=>{
                bool measured;double cost=NetCost(m,out measured);var ins=Strings(m,"ins");var outs=Strings(m,"outs");
                if(typed!="" && (Value(m,"id")+" "+Value(m,"name")).IndexOf(typed,StringComparison.OrdinalIgnoreCase)<0)return false;
                if(netSees && !sees(m))return false;if(netFree && cost!=0)return false;if(netTested && !measured)return false;
                if(netNew && now-Number(m,"created")>90*86400)return false;
                if(netCap=="see" && !ins.Contains("image"))return false;if(netCap=="make" && !outs.Contains("image"))return false;
                if(netCap=="audio" && !ins.Contains("audio") && !outs.Contains("audio"))return false;if(netCap=="files" && !ins.Contains("file"))return false;
                if(netPrice=="free" && cost!=0)return false;if(netPrice=="low" && !(cost>0 && cost<1))return false;if(netPrice=="mid" && !(cost>=1 && cost<5))return false;if(netPrice=="high" && cost<5)return false;
                return true;}).ToList();
            Func<Data,double> costOf=m=>{bool x;double c=NetCost(m,out x);return c<0?1e9:c;};
            Func<Data,bool> tested=m=>Tried.Any(x=>x[0]==Value(m,"id"));
            if(netSort=="cheap")shown=shown.OrderBy(costOf).ToList();
            else if(netSort=="new")shown=shown.OrderByDescending(m=>Number(m,"created")).ToList();
            else if(netSort=="name")shown=shown.OrderBy(m=>NetName(m),StringComparer.OrdinalIgnoreCase).ToList();
            else shown=shown.OrderByDescending(m=>!local && Value(m,"id")==model).ThenByDescending(tested).ThenBy(m=>tested(m)?costOf(m):0).ThenByDescending(m=>sees(m)).ThenByDescending(m=>Number(m,"created")).ToList();
            count.Text=String.Format(L("net.count"),shown.Count,netModels.Count);
            if(shown.Count==0){list.Children.Add(T(L("net.none"),15,"Soft",false,8));if(netPick!="" && !all.Any(m=>Value(m,"id")==netPick)){netPick="";}pickChanged();return;}
            var rows=new List<FrameworkElement>();
            foreach(var one in shown.Take(netAll?shown.Count:60)){
                var m=one;string id=Value(m,"id");bool measured;double cost=NetCost(m,out measured);bool can=sees(m);
                var t=Tried.FirstOrDefault(x=>x[0]==id);
                var inside=new DockPanel();inside.Children.Add(MakerMark(id,Value(m,"name")));DockPanel.SetDock(inside.Children[0],Dock.Left);
                var price=new StackPanel {VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(12,0,0,0),MinWidth=130};
                string big=cost<0?L("net.unknown"):cost==0?L("net.free_price"):String.Format(L("net.per100"),(measured?"":"~")+"$"+cost.ToString(cost<10?"0.00":"0",CultureInfo.InvariantCulture));
                var bigT=T(big,15,"Text",true,0);bigT.HorizontalAlignment=HorizontalAlignment.Right;price.Children.Add(bigT);
                if(cost>0){var small=T(L(measured?"net.measured":"net.estimated"),13,"Soft",false,0);small.HorizontalAlignment=HorizontalAlignment.Right;price.Children.Add(small);}
                DockPanel.SetDock(price,Dock.Right);inside.Children.Add(price);
                bool recommended=t!=null && t[1]==t[2] && Tried.Where(x=>x[1]==x[2]).OrderBy(x=>Double.Parse(x[3],CultureInfo.InvariantCulture)).First()[0]==id;
                string line=String.Join(" · ",new[]{L(can?"net.sees":"net.cannot_see"),t!=null?String.Format(L("net.passed"),t[1],t[2]):L("net.not_tested")});
                var named=Named(NetName(m),line,!local && id==model?L("say.current"):recommended?L("net.recommended"):"");
                named.ToolTip=id+(Value(m,"about")==""?"":"\n\n"+Value(m,"about"));inside.Children.Add(named);
                var r=new RadioButton {Style=Look("Choice"),GroupName="net",Content=inside,IsChecked=netPick==id,HorizontalContentAlignment=HorizontalAlignment.Stretch,IsEnabled=can};
                AutomationProperties.SetName(r,NetName(m)+", "+big+", "+line);
                r.Checked+=delegate {netPick=id;pickChanged();};rows.Add(r);
            }
            list.Children.Add(Group(rows));
            if(!netAll && shown.Count>60){var more=B(String.Format(L("net.more"),shown.Count),delegate {netAll=true;fill();},"Plain","NetMore");more.HorizontalAlignment=HorizontalAlignment.Left;more.Margin=new Thickness(0,10,0,0);list.Children.Add(more);}
            pickChanged();
        };
        words.TextChanged+=delegate {netWords=words.Text;netAll=false;fill();};
        if(netPick=="" && !local)netPick=model;
        fill();
        if(netModels==null){var wait=new System.Windows.Threading.DispatcherTimer {Interval=TimeSpan.FromMilliseconds(400)};wait.Tick+=delegate {if(netModels!=null || page!="online"){wait.Stop();if(page=="online")fill();}};wait.Start();}
        Left(B(L("tab.model"),delegate {Turn("model");}));Right(use);pickChanged();
    }
    List<string> Fuels(){var all=new List<string>{"base","ollama"};all.AddRange(motors.Where(m=>Yes(m,"installed")).Select(m=>Value(m,"name")));return all;}
    void ComparePage(){
        Top(L("page.compare"),L("page.compare_help"));if(!loaded){Put(T(L("wizard.looking")));return;}
        if(rivals==null){ // A full comparison of everything takes many hours. It begins with the model in use and the next one that was measured here.
            rivals=new HashSet<string>(mine.Where(m=>Value(m,"fit")!="too_big").OrderByDescending(m=>Value(m,"name")==model).ThenByDescending(m=>Rows(m,"tries").Any(r=>Yes(r,"ok"))).Take(2).Select(m=>Value(m,"name")));}if(fuels==null)fuels=new HashSet<string>(Fuels().Where(f=>mine.Any(m=>rivals.Contains(Value(m,"name")) && (EngineOf(m)==""?"base":EngineOf(m))==f)));if(fuels.Count==0)fuels=new HashSet<string>(Fuels());
        Action<string,IEnumerable<string>,HashSet<string>,Func<string,string>> choose=delegate(string head,IEnumerable<string> names,HashSet<string> chosen,Func<string,string> says){
            Put(Under(head));var grid=new Fields {Down=2,Margin=new Thickness(0,0,0,12)};foreach(var one in names){string name=one;grid.Children.Add(Mark(says(name),chosen.Contains(name),delegate(bool on){if(on)chosen.Add(name);else chosen.Remove(name);}));}Put(grid);
        };
        choose(L("contest.models"),mine.Select(m=>Value(m,"name")),rivals,Nice);choose(L("contest.engines"),Fuels(),fuels,Motor);
        var more=Edit(others,false,L("hint.ids"));more.TextChanged+=delegate {others=more.Text;};var fields=new Fields {Margin=new Thickness(0,0,0,16)};
        fields.Children.Add(Labelled(L("say.questions"),Pick(new[]{8,20,40,80}.Select(n=>new KeyValuePair<string,string>(n.ToString(),n.ToString())),asked.ToString(),delegate(string v){asked=Int32.Parse(v);})));fields.Children.Add(Labelled(L("say.other_ids"),more));Put(fields);
        Put(Notice("info",L("say.scoring"),L("contest.points")+" "+L("say.other_ids_help")));
        Left(B(L("wizard.back"),delegate {Back("model");}));if(ContestRows().Count>0 || compared.Count>0)Right(B(L("btn.last_results"),delegate {Go("compared");}));Right(B(L("btn.start_compare"),StartCompare,"Primary"));
    }
    List<Data> trials=new List<Data>();
    List<Data> ContestRows(){return trials.Count>0?trials:mine.SelectMany(m=>Rows(m,"contest")).ToList();}
    void StartCompare(){
        var with=mine.Select(m=>Value(m,"name")).Where(rivals.Contains).ToList();var on=Fuels().Where(fuels.Contains).ToList();var far=others.Split(',').Select(x=>x.Trim()).Where(x=>x.Length>0).ToArray();
        if(far.Any(x=>!Named(x))){Say(L("studio2.models_wrong"));return;}
        if((with.Count==0 || on.Count==0) && far.Length==0){Say(L("contest.none"));return;}
        if(far.Length>0 && !Sure(String.Format(L("ask.compare_online"),String.Join(", ",far)),L("page.compare")))return;
        Action online=delegate {if(far.Length>0)Run(new Job {Kind="compare",Page="compare.run",Title=L("run.compare")},"studio.py","--compare \""+String.Join(",",far)+"\" --budget 1",delegate(Data r){if(Value(r,"event")=="compare_result")compared.Add(r);},delegate {Turn("compared");});};
        compared.Clear();if(with.Count==0 || on.Count==0){online();return;}
        trials.Clear();winner="";bool cut=false;Run(new Job {Kind="contest",Page="compare.run",Title=L("run.compare")},"models.py","--contest \""+String.Join(",",with)+"\" --name "+String.Join(",",on)+" --tests "+asked,
            delegate(Data r){if(Value(r,"event")=="contest_result")trials.Add(r);if(Value(r,"event")=="contest_end")cut=Yes(r,"stopped");},delegate {Turn("compared");if(cut)note=L("contest.stopped");else online();Refresh();});
    }
    string[] ContestCells(Data r){
        bool fine=Yes(r,"ok");return new[]{Nice(Value(r,"model")),Engine(Value(r,"engine")),fine?Value(r,"right")+"/"+Value(r,"tests"):Why(Value(r,"why")),fine?Yes(r,"sees")?Value(r,"sight"):L("say.none"):"",Rate(r,"reading"),Rate(r,"writing"),FirstWord(r),fine?Value(r,"points"):""};
    }
    string[] ContestHeads(){return new[]{L("models.model"),L("col.engine"),L("col.correct"),L("col.vision"),L("col.reading"),L("col.writing"),L("col.first_word"),L("col.score")};}
    static readonly double[] ContestShares={2.4,1.6,1.4,1,1.3,1.3,1.2,.9};
    void CompareRun(){
        Top(L("page.compare_run"),L("contest.help"));if(job==null){Left(B(L("wizard.back"),delegate {Turn("compare");}));return;}
        RunningCard(job.Detail==""?L("wizard.starting"):job.Detail,"");if(job.Kind=="compare"){OnlineTable(compared);return;}
        if(trials.Count>0)Put(Boxed(Sheet(ContestHeads(),ContestShares,trials.Select(r=>new Line {Cells=ContestCells(r),Tag=r}))));
    }
    void OnlineTable(List<Data> rows){
        if(rows.Count==0)return;Put(Under(L("say.online_compared")));Put(Boxed(Sheet(new[]{L("models.model"),L("models.result"),L("col.time"),L("models.price")},new[]{3.0,1,1,1},rows.Select(r=>new Line {Cells=new[]{Nice(Value(r,"model")),Value(r,"passed")+" / "+Value(r,"tasks"),Seconds(Number(r,"seconds")),Money(Number(r,"cost"))}}))));
    }
    void ComparedPage(){
        var shown=ContestRows().OrderByDescending(r=>Yes(r,"ok")).ThenByDescending(r=>Number(r,"points")).ThenBy(r=>Number(r,"step")).ToList();Top(L("page.compared"),shown.Count==0?"":String.Format(L("page.compared_help"),shown.Max(r=>(int)Number(r,"tests"))));
        Func<Data,string> key=delegate(Data r){return Value(r,"model")+"|"+Value(r,"engine");};var best=shown.FirstOrDefault(r=>Yes(r,"ok"));Data chosen=null;
        if(best!=null){
            if(!shown.Any(r=>key(r)==winner && Yes(r,"ok")))winner=key(best);chosen=shown.First(r=>key(r)==winner);var tied=shown.Where(r=>r!=best && Yes(r,"ok") && Number(r,"points")==Number(best,"points")).ToList();
            Put(Notice(2*Number(best,"right")<Number(best,"tests")?"warn":"good",String.Format(L("say.best_score"),Value(best,"points")),Nice(Value(best,"model"))+" "+String.Format(L("say.with"),Engine(Value(best,"engine")))+(tied.Count==0?"":". "+String.Format(L("say.tied"),String.Join(", ",tied.Select(r=>Short(Value(r,"model"))+" "+String.Format(L("say.with"),Engine(Value(r,"engine")))))))));
            var view=Sheet(ContestHeads(),ContestShares,shown.Select(r=>new Line {Cells=ContestCells(r),Tag=r}),delegate(Line l){if(Yes((Data)l.Tag,"ok"))winner=key((Data)l.Tag);});view.SelectedIndex=shown.IndexOf(chosen);Put(Boxed(view));
            var lost=shown.Where(r=>Texts(r,"ignored").Count>0).Select(r=>Nice(Value(r,"model"))+", "+Engine(Value(r,"engine"))+": "+String.Join(", ",Texts(r,"ignored").Select(k=>L("proof.key_"+k)))).ToList();if(lost.Count>0)Put(Notice("warn",L("say.ignored"),String.Join("\n",lost)));
            if(shown.Any(r=>Yes(r,"ok") && !Yes(r,"sees")))Put(Notice("info",L("say.sight_matters"),L("say.text_only_help")));
        }else if(compared.Count==0)Put(T(L("say.no_results")));
        OnlineTable(compared);Left(B(L("btn.edit_compare"),delegate {Go("compare");}));
        if(best!=null)Right(B(L("btn.use_pair"),delegate {var r=shown.First(x=>key(x)==winner);SetEngine(Value(r,"model"),Value(r,"engine"),delegate {Use(Value(r,"model"),true,"speed");});},"Primary"));
    }

    // ---- 2 speed ----
    bool NeedsLocal(){
        if(local)return false;Put(Notice("info",L("say.no_speed"),L("say.no_speed_help")));Left(B(L("wizard.back"),delegate {Back("model");}));Right(B(L("btn.local"),delegate {Go("model");}),B(L("btn.to_skills"),delegate {Go("skills");},"Primary"));return true;
    }
    // The speed page leads step by step: how to test, which ways, how many tries. Every choice says in words what will happen.
    List<Data> availableArms=new List<Data>();
    readonly HashSet<string> selectedBuilds=new HashSet<string>();
    bool experimental,retryEngines,planning,settleEngine;
    string armsFor="",selectedFor="";
    void ReadArms(){
        if(planning || armsFor==model || job!=null)return;
        planning=true;string target=model;
        Ask("models.py","--arms \""+target+"\" --experimental",false,delegate(Data r){
            if(Value(r,"event")!="arms" || target!=model)return;
            availableArms=Rows(r,"arms");builds=Rows(r,"builds");buildsFor=target;
            if(selectedFor!=model){selectedFor=model;selectedBuilds.Clear();}
            settleEngine=true;
        },delegate {planning=false;armsFor=target;});
    }
    List<string> ShownEngines(){return availableArms.Where(x=>experimental || !Yes(x,"experimental")).Select(x=>Value(x,"build")).Distinct().ToList();}
    // One engine is always ticked when the page opens: the one of the setup in use, then a recommended one, then any that can run a ticked setup.
    void PickEngine(){
        var shown=ShownEngines();selectedBuilds.IntersectWith(shown);if(SelectedArms().Count>0 || shown.Count==0)return;
        string own=Yes(Own,"own")?"llama":"base",used=Value(Rows(Own,"tries").FirstOrDefault(x=>Yes(x,"star")),"build");
        var order=shown.OrderByDescending(id=>id==used).ThenByDescending(id=>Yes(builds.FirstOrDefault(x=>Value(x,"build")==id),"recommended")).ThenByDescending(id=>id.StartsWith(own+"@")).ToList();
        foreach(string id in order){selectedBuilds.Clear();selectedBuilds.Add(id);if(SelectedArms().Count>0)return;}
        selectedBuilds.Clear();selectedBuilds.Add(order[0]);
    }
    // The part without which nothing can start, as a text key, and the section where it is chosen. Empty when the test can start.
    string Missing(out string part){
        part="engines";var shown=ShownEngines();if(shown.Count==0)return "arm.no_engine";
        if(!shown.Any(selectedBuilds.Contains))return "arm.pick_engine";
        if(SelectedArms().Count==0){if(Rows(advice,"possible").Any(w=>Yes(w,"fits") && picked.Contains(Value(w,"way"))))return "arm.no_match";part="ways";return "arm.pick_way";}
        part="budget";if(testMode=="fastest")return "";
        if(budgetUnit=="until" && !ValidTime())return "budget.pick_time";
        return OpenBudget || perWay>0?"":"budget.pick_number";
    }
    List<Data> SelectedArms(){
        return availableArms.Where(r=>selectedBuilds.Contains(Value(r,"build")) && (experimental || !Yes(r,"experimental")) &&
            (retryEngines || (Value(r,"state")!="refused" && Value(r,"state")!="not_compatible")) &&
            (Value(r,"way")=="ollama" || (!Value(r,"way").Contains(":") && Value(r,"way")!="cpu" && Configs.Whole(Value(r,"way"))) || (picked.Contains(Value(r,"requested")) && Rows(advice,"possible").Any(w=>Value(w,"way")==Value(r,"requested") && Yes(w,"fits"))))).ToList();
    }
    void ArmChoices(Action update,FrameworkElement heading){
        Put(heading);
        Put(Mark(L("mode.experimental"),experimental,delegate(bool on){experimental=on;Draw();}));
        Put(T(L("mode.experimental_help"),14,"Soft",false,8));
        if(availableArms.Any(x=>Value(x,"state")=="not_compatible" || Value(x,"state")=="refused"))
            Put(Mark(L("arm.try_again"),retryEngines,delegate(bool on){retryEngines=on;update();}));
        foreach(var group in availableArms.Where(x=>experimental || !Yes(x,"experimental")).GroupBy(x=>Value(x,"build"))){
            var row=group.First();string id=group.Key;
            var source=builds.FirstOrDefault(x=>Value(x,"build")==id);
            string title=Joined(" · ",PlainBuild(id),Yes(source,"recommended") && !Rows(Own,"tries").Any(r=>Yes(r,"ok") && Number(r,"step")>0)?L("advice.recommended"):"",Yes(row,"experimental")?L("arm.not_declared"):"");
            var choice=Mark(title,selectedBuilds.Contains(id),delegate(bool on){int before=SelectedArms().Select(x=>Value(x,"build")).Distinct().Count();if(on)selectedBuilds.Add(id);else selectedBuilds.Remove(id);if((before>1)!=(SelectedArms().Select(x=>Value(x,"build")).Distinct().Count()>1))Draw();else update();});
            AutomationProperties.SetName(choice,title);{var words=choice.Content as FrameworkElement;choice.Content=null;choice.Content=WithSign(Value(row,"engine"),words);}Put(choice);
            Put(new Expander {Header=L("eng.build_details"),Content=T(id,14,"Soft",false,4)});
            Put(T(L("eng.note_"+Value(row,"engine")),14,"Soft",false,6));
            // How this engine did with this model here, against the quickest engine: a rating from measuring, not from opinion.
            {string kind=Value(row,"engine");Func<Data,bool> timed=r=>Yes(r,"ok") && Number(r,"step")>0;Func<string,bool> same=e=>e==kind || (e=="" || e=="base") && (kind=="" || kind=="base");
             var its=Rows(Own,"tries").Where(r=>timed(r) && same(Value(Part(r,"layout"),"engine"))).Select(r=>Number(r,"step")).ToList();var any=Rows(Own,"tries").Where(timed).Select(r=>Number(r,"step")).ToList();
             Put(T(its.Count==0?L("engine.rate_none"):its.Min()<=any.Min()*1.01?String.Format(L("engine.rate_best"),its.Min().ToString("0.0",CultureInfo.CurrentCulture)):String.Format(L("engine.rate_slower"),its.Min().ToString("0.0",CultureInfo.CurrentCulture),Math.Round((its.Min()/any.Min()-1)*100)),14,its.Count>0 && its.Min()<=any.Min()*1.01?"goodText":"Soft",its.Count>0,8));}
            foreach(var failed in group.Where(x=>Value(x,"error")!=""))Put(T(L("arm."+Value(failed,"state"))+" · "+String.Format(L("eng.failure"),Value(failed,"error")),14));
        }
        Put(Buttons(B(L("arm.install"),delegate {Go("engines");},"Plain")));
    }
    // How long one try takes on this computer with this model: the middle time between tries stored one after another, else a minute.
    double TrySeconds(){
        var at=new List<DateTime>();foreach(var r in Rows(Own,"tries")){DateTime d;if(DateTime.TryParse(Value(r,"time"),CultureInfo.InvariantCulture,DateTimeStyles.None,out d))at.Add(d);}
        at.Sort();var gaps=new List<double>();for(int i=1;i<at.Count;i++){double g=(at[i]-at[i-1]).TotalSeconds;if(g>=15 && g<=600)gaps.Add(g);}
        gaps.Sort();return gaps.Count<3?60:gaps[gaps.Count/2];
    }
    bool alreadyFastest;
    void SpeedPage(){
        Top(L("page.speed"),local?String.Format(L("say.on_pc"),Friendly(model)):Friendly(model));if(!loaded){Put(T(L("wizard.looking")));return;}RoleLine();if(NeedsLocal())return;
        var known=local?Rows(Own,"tries").FirstOrDefault(r=>Yes(r,"ok") && Value(r,"way")!="ollama" && Value(r,"way")!="stock"):null;
        {var inUse=Rows(Own,"tries").FirstOrDefault(r=>Yes(r,"star") && Yes(r,"ok"));var fastest=Rows(Own,"tries").FirstOrDefault(r=>Yes(r,"ok"));
         alreadyFastest=fastest!=null && inUse!=null && Number(inUse,"step")<=Number(fastest,"step")*1.01;
         if(alreadyFastest)Put(T(String.Format(L("speed.already_fastest"),StepOf(inUse)),16,"goodText",true,6));
         else if(fastest!=null)Put(T(Joined("   ·   ",inUse==null?"":String.Format(L("speed.in_use"),StepOf(inUse)),String.Format(L("speed.fastest_known"),StepOf(fastest))),16,"Text",true,6));
         if(fastest!=null && !Yes(fastest,"star") && !Yes(fastest,"session_only") && (inUse==null || Number(inUse,"step")>Number(fastest,"step")*1.01)){string fid=Value(fastest,"id");var use=B(L("res.use"),delegate {starring=fid;Star();},"Primary","UseFastestNow");use.HorizontalAlignment=HorizontalAlignment.Left;use.Margin=new Thickness(0,0,0,12);use.IsEnabled=job==null;Put(use);}}
        if(known==null)speedGoal="find";
        if(known!=null){
            Put(Under(L("speed.what")));var goals=new StackPanel {Margin=new Thickness(0,0,0,12)};
            foreach(var one in new[]{"find","improve"}){string g=one;var tile=Choice("goal",L("speed.goal_"+g),L("speed.goal_"+g+"_help"),g=="find" && !alreadyFastest?L("advice.recommended"):"",speedGoal==g,delegate {speedGoal=g;Draw();});tile.MinHeight=56;tile.Margin=new Thickness(0,0,0,8);goals.Children.Add(tile);}
            Put(goals);
            if(speedGoal=="improve"){
                string id=Value(known,"id");var card=new StackPanel();card.Children.Add(T(L("speed.start_from"),15,"Soft",true));card.Children.Add(T(String.Format(L("res.per_step"),Number(known,"step").ToString("0.0",CultureInfo.CurrentCulture)),22,"Text",true));
                card.Children.Add(T(Joined(" · ",WayName(Value(known,"way")),Engine(Value(Part(known,"layout"),"engine"))),15,"Text"));card.Children.Add(T(L("speed.improve_how"),14,"Soft",false,8));
                // About fifty tries: the settings of an engine with the few values that each usually needs, as the worker itself counts what is left.
                card.Children.Add(T(String.Format(L("speed.improve_time"),Math.Max(10,Math.Round(TrySeconds()*50/300)*5)),15,"Text",false,0));Put(Frame(card,"Page","Line",16));
                Left(B(L("wizard.back"),delegate {Back("model");}));var go=B(L("improve.start"),delegate {StartImprove(id);},"Primary","ImproveBest");go.IsEnabled=job==null;Right(B(String.Format(L("btn.configs"),Rows(Own,"tries").Count),delegate {Go("speed.results");}),B(L("btn.to_skills"),delegate {Go("skills");}),go);return;
            }
        }
        Advise();ReadArms();Action back=delegate {Back("model");};
        if(advice==null || armsFor!=model){Put(T(L("speed.loading"),16,"Soft"));Left(B(L("wizard.back"),back));return;}
        if(settleEngine){settleEngine=false;PickEngine();}
        var cards=Rows(advice,"cards");var cpu=Part(advice,"cpu");string gb=(Number(advice,"ram_total_mb")/1024).ToString("0",CultureInfo.CurrentCulture);
        string found=cards.Count==0?String.Format(L("advice.found_none"),gb):String.Format(L("advice.found_cards"),cards.Count,String.Join(", ",cards.Select(c=>PlainCard(Value(c,"name"))+" "+String.Format(L("size.short"),(Number(c,"total")/1024).ToString("0",CultureInfo.CurrentCulture)))),gb);
        string fits=PlainCard(Value(cards.FirstOrDefault(c=>Yes(c,"fits")),"name"));
        var hwPanel=new StackPanel();
        if(picksOpen)Put(T(fits!=""?String.Format(L("advice.short_fits"),fits)+(cards.Count>1?" "+L("advice.short_split"):""):String.Format(L("advice.short_need"),(Number(advice,"need_mb")/1024).ToString("0.#",CultureInfo.CurrentCulture)),15,"Soft",false,10));
        hwPanel.Children.Add(Notice("info",L("advice.title"),Joined(" ",found,String.Format(L("advice.cpu_found"),Value(cpu,"cores"),Value(cpu,"threads")),String.Format(L("advice.need"),(Number(advice,"need_mb")/1024).ToString("0.#",CultureInfo.CurrentCulture)),String.Format(L("advice.case."+Value(advice,"case")),fits),L("advice.even"))));
        var hardware=Part(advice,"hardware");
        if(hardware!=null){
            var processor=Part(hardware,"cpu");var ram=Part(hardware,"ram");var graphics=Rows(hardware,"gpus");

            hwPanel.Children.Add(T(String.Format(L("hw.cpu"),Value(processor,"name"),Value(processor,"physical"),Value(processor,"logical")),15));
            hwPanel.Children.Add(T(String.Format(L("hw.ram"),gb,(Number(ram,"free_mb")/1024).ToString("0.#")),15));
            foreach(var gpu in graphics){
                bool shared=Yes(gpu,"integrated");
                hwPanel.Children.Add(T(String.Format(L(shared?"hw.gpu_integrated":"hw.gpu"),Value(gpu,"name"),(Number(gpu,shared?"shared_mb":"dedicated_mb")/1024).ToString("0.#")),15));
            }
            foreach(var npu in Rows(hardware,"npus"))hwPanel.Children.Add(T(String.Format(L("hw.npu"),Value(npu,"name"))+" · "+L("hw.npu_note"),15));
            if(graphics.Count==0)hwPanel.Children.Add(T(L("hw.none"),15));
            if(cards.Count==0)hwPanel.Children.Add(T(L("advice.cpu_only_hint"),15,"Soft",false,8));
            if(graphics.Any(g=>Yes(g,"integrated")))hwPanel.Children.Add(T(L("advice.shares_memory"),15,"Soft",false,8));
        }
        var summary=T("",15,"Text");summary.Margin=new Thickness(2,4,0,14);AutomationProperties.SetLiveSetting(summary,AutomationLiveSetting.Polite);
        var parts=new Dictionary<string,FrameworkElement> {{"engines",Under(L("arm.selection"))},{"ways",Under(L("mode.which_ways"))},{"budget",Under(L("budget.title"))}};
        // While something is missing, Start names it and leads there. A button that only stands grey explains nothing.
        Action lead=delegate {
            string part;if(Missing(out part)=="")return;if(part!="budget" && !picksOpen){picksOpen=true;Draw();return;}var head=parts[part];double at=head.TransformToAncestor(body).Transform(new Point(0,0)).Y;scroller.ScrollToVerticalOffset(Math.Max(0,at-12));
            head.Focusable=true;head.Focus();head.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next));
        };
        Button start=B("",delegate {string part;if(Missing(out part)=="")FindFastest();else lead();},"Primary","StartSpeed"),show=B("",lead,"Plain","ShowMissing");show.HorizontalAlignment=HorizontalAlignment.Left;
        Action update=delegate {
            int fresh;summary.Text=TestPlan(out fresh);string words=testMode=="fastest"?String.Format(L("mode.start_up_to"),most):String.Format(L("mode.start"),fresh);
            if(OpenBudget)words=budgetUnit=="forever"?L("budget.start_forever"):String.Format(L("budget.start_until"),untilTime);
            string part,missing=Missing(out part);if(missing!=""){summary.Text=L(missing);words=L("missing."+part);}
            show.Visibility=missing==""?Visibility.Collapsed:Visibility.Visible;((TextBlock)show.Content).Text=words;AutomationProperties.SetName(show,words);
            ((TextBlock)start.Content).Text=words;AutomationProperties.SetName(start,words);start.IsEnabled=true;
        };
        var picks=new StackPanel();var outerBody=body;bool outerFilling=filling;body=picks;filling=false;
        ArmChoices(update,parts["engines"]);
        {
            // Step 2: every way there is on this computer, with a tick. Yak's recommendation is ticked already.
            Put(parts["ways"]);Put(T(L("mode.which_help"),15,"Soft",false,8));
            var recommended=new HashSet<string>(Rows(advice,"ways").Select(w=>Value(w,"way")));var possible=Rows(advice,"possible");
            Put(Buttons(B(L("mode.pick_yak"),delegate {picked.Clear();picked.UnionWith(recommended);PickEngine();Draw();},"Plain"),
                B(L("mode.pick_cards"),delegate {picked.Clear();picked.UnionWith(possible.Where(w=>Yes(w,"fits") && (Value(w,"way").StartsWith("card:") || Value(w,"way").StartsWith("cards:"))).Select(w=>Value(w,"way")));Draw();},"Plain"),
                B(L("mode.pick_all"),delegate {picked.Clear();picked.UnionWith(possible.Where(w=>Yes(w,"fits")).Select(w=>Value(w,"way")));Draw();},"Plain")));
            var ticks=new StackPanel {Margin=new Thickness(0,0,0,12)};
            foreach(var w in possible){
                string way=Value(w,"way");bool fit=Yes(w,"fits");string text=Joined(" · ",WayName(way),fit?HadText(way):L("mode.too_small"),recommended.Contains(way)?L("advice.recommended"):"");
                var tick=Mark(text,fit && picked.Contains(way),delegate(bool on){if(on)picked.Add(way);else picked.Remove(way);update();});tick.IsEnabled=fit;tick.Margin=new Thickness(0,0,0,8);ticks.Children.Add(tick);
            }
            Put(ticks);
        }
        body=outerBody;filling=outerFilling;
        {var arms=SelectedArms();var lines=new StackPanel {Margin=new Thickness(0,0,0,6)};lines.Children.Add(T(L("speed.will_test"),16,"Text",true,4));
         foreach(var w in arms.Select(a=>Value(a,"requested")).Distinct())lines.Children.Add(T("✓ "+WayName(w),15));
         var engines=arms.Select(a=>Engine(Value(a,"engine"))).Distinct().ToList();if(engines.Count>0)lines.Children.Add(T(String.Format(L("speed.engines_line"),String.Join(", ",engines)),15,"Soft"));
         // Two ways to choose: Yak's advice with its reason, or everything by hand. Nothing is ever hidden from someone who wants to choose.
         var who=new StackPanel {Margin=new Thickness(0,0,0,10)};
         var willTest=arms.Select(a=>WayName(Value(a,"requested"))).Distinct().ToList();var yak=Choice("who",L("who.yak"),willTest.Count==0?String.Format(L("advice.case."+Value(advice,"case")),fits):String.Format(L(willTest.Count==1?"who.yak_one":"who.yak_tests"),String.Join(", ",willTest)),L("advice.recommended"),!picksOpen,delegate {picksOpen=false;picked.Clear();picked.UnionWith(Rows(advice,"ways").Select(w=>Value(w,"way")));PickEngine();Draw();});yak.MinHeight=56;yak.Margin=new Thickness(0,0,0,8);who.Children.Add(yak);
         var me=Choice("who",L("who.me"),L("who.me_help"),"",picksOpen,delegate {picksOpen=true;Draw();});me.MinHeight=56;who.Children.Add(me);
         Put(Under(L("who.title")));Put(who);if(picksOpen){Put(picks);Put(lines);}
         parts["engines"]=picksOpen?parts["engines"]:who;parts["ways"]=picksOpen?parts["ways"]:who;}
        // Step 3: how many tries.
        if(testMode!="fastest" && SelectedArms().Select(x=>Value(x,"build")).Distinct().Count()>1){
            Put(Under(L("order.title")));
            Put(Group(new[]{"engine","way"}.Select(v=>(FrameworkElement)Mark(L("order."+v),runOrder==v,delegate(bool on){if(on && runOrder!=v){runOrder=v;Draw();}})).ToList()));
        }
        Put(parts["budget"]);var fields=new Fields {Margin=new Thickness(0,0,0,6)};
        if(testMode!="fastest"){var row=new WrapPanel {Margin=new Thickness(0,0,0,8)};
            foreach(var one in new[]{"quick","standard","thorough","custom"}){string v=one;var b=B(L("length."+v),delegate {lengthPreset=v;if(v!="custom"){budgetUnit="per_way";perWay=v=="quick"?5:v=="standard"?10:25;}Draw();},lengthPreset==v?"Primary":"Plain","Length_"+v);b.Margin=new Thickness(0,0,8,0);row.Children.Add(b);}
            Put(row);}
        if(testMode=="fastest")fields.Children.Add(HowMany(update));
        else if(lengthPreset=="custom"){
            fields.Children.Add(Labelled(L("budget.unit_label"),Pick(new[]{"per_way","per_engine","total","until","forever"}.Select(v=>new KeyValuePair<string,string>(v,L("budget."+v))),budgetUnit,delegate(string v){if(v!=budgetUnit){budgetUnit=v;Draw();}})));
            if(budgetUnit=="until"){
                var time=Edit(untilTime,false,L("budget.time"));AutomationProperties.SetName(time,L("budget.time"));
                time.TextChanged+=delegate {untilTime=time.Text.Trim();update();};fields.Children.Add(Labelled(L("budget.time"),time));
            }else if(!OpenBudget){
                var own=Edit(perWay.ToString(),false,L("budget.number"));AutomationProperties.SetName(own,L("budget.number"));
                own.TextChanged+=delegate {int n;perWay=Int32.TryParse(own.Text.Trim(),out n) && n>0?n:0;update();};
                fields.Children.Add(Labelled(L("budget.number"),own));
            }
        }
        Put(fields);Put(summary);Put(show);update();
        // Advanced, folded away: which cards may be used, advice from the internet, manual settings and the engines.
        var inside=new StackPanel {Margin=new Thickness(0,8,0,0)};
        var modePanel=new StackPanel();
        // Step 1: how to test. Two plain choices.
        var modes=new StackPanel {Margin=new Thickness(0,0,0,12)};
        foreach(var one in new[]{"even","fastest"}){string m=one;var tile=Choice("mode",L("mode."+m),L("mode."+m+"_help"),m=="even"?L("advice.recommended"):"",testMode==m,delegate {testMode=m;Draw();});tile.MinHeight=56;tile.Margin=new Thickness(0,0,0,8);modes.Children.Add(tile);}
        modePanel.Children.Add(modes);if(testMode!="fastest")testMode="even";
        // Four groups: how Yak tests, while it tests, help from the internet, engines and manual settings; then this computer.
        inside.Children.Add(Under(L("adv.group_how")));inside.Children.Add(T(L("speed.first_plain"),15,"Soft",false,10));
        inside.Children.Add(modePanel);
        inside.Children.Add(Labelled(L("budget.objective"),Pick(new[]{"balanced","writing","start"}.Select(v=>new KeyValuePair<string,string>(v,L("budget."+(v=="start"?"start_fast":v)))),objective,delegate(string v){objective=v;})));
        inside.Children.Add(T(L("budget.objective_help"),14,"Soft",false,8));
        inside.Children.Add(Mark(L("budget.checks"),recheck,delegate(bool on){recheck=on;}));
        inside.Children.Add(T(L("budget.checks_help"),14,"Soft",false,10));
        inside.Children.Add(Under(L("adv.group_while")));
        inside.Children.Add(Mark(L("budget.pause_work"),pauseWork??OpenBudget,delegate(bool on){pauseWork=on;}));
        inside.Children.Add(Under(L("adv.group_web")));
        var tips=Mark(L("say.web_tips"),webTips,delegate(bool on){webTips=on;});tips.Margin=new Thickness(0,0,0,2);inside.Children.Add(tips);inside.Children.Add(T(L("say.web_tips_help"),14,"Soft",false,10));
        inside.Children.Add(Under(L("adv.group_engines")));
        inside.Children.Add(Group(new[]{Entry(L("page.manual"),"","",B(L("page.manual"),delegate {draft=null;Go("manual.cpu");},"Plain")),Entry(L("say.engines_settings"),L("say.engines_settings_help"),"",B(L("btn.manage"),delegate {Go("engines");},"Plain",null,L("btn.manage")+", "+L("say.engines_settings"))),Entry(L("say.performance"),L("say.performance_help"),"",B(L("nav.diagnostics"),delegate {Go("diagnostics");},"Plain","OpenDiagnostics"))}));
        inside.Children.Add(EnginePreferences());
        inside.Children.Add(Under(L("hw.title")));inside.Children.Add(hwPanel);
        {var reset=B(L("adv.restore"),delegate {testMode="even";objective="balanced";recheck=true;webTips=true;pauseWork=null;lengthPreset="standard";budgetUnit="per_way";perWay=10;Draw();},"Plain","RestoreRecommended");reset.HorizontalAlignment=HorizontalAlignment.Left;reset.Margin=new Thickness(0,12,0,0);inside.Children.Add(reset);}
        var more=new Expander {Header=T(L("advice.advanced"),16,"Text",true),Content=inside,IsExpanded=advancedOpen,Margin=new Thickness(0,0,0,12)};AutomationProperties.SetName(more,L("advice.advanced"));
        more.Expanded+=delegate {advancedOpen=true;};more.Collapsed+=delegate {advancedOpen=false;};Put(more);
        Left(B(L("wizard.back"),back));if(known==null && local)Left(B(L("tests.load"),delegate {TestFile(false);},"Plain","TestLoad"));if(Tuned)Right(B(String.Format(L("btn.configs"),Rows(Own,"tries").Count),delegate {Go("speed.results");}));Right(B(L("btn.to_skills"),delegate {Go("skills");}),start);
    }
    // How many tries a way already has on this computer.
    string budgetUnit="per_way",untilTime="07:00",speedGoal="find",lengthPreset="standard";bool picksOpen;
    FrameworkElement EnginePreferences(){
        var tabs=new StackPanel();
        foreach(string id in availableArms.Select(a=>Value(a,"build")).Concat(builds.Where(a=>Yes(a,"installed")).Select(a=>Value(a,"build"))).Where(a=>a!="").Distinct()){
            string build=id;
            var panel=new StackPanel();
            var page=new Expander {Header=T(PlainBuild(build),16,"Text",true),Content=panel};
            AutomationProperties.SetName(page,PlainBuild(build));
            page.Expanded+=delegate {
                if(panel.Children.Count!=0)return;
                panel.Children.Add(T(L("task.wait")));
                Data result=null;
                Ask("models.py","--space \""+build+"\"",false,delegate(Data d){if(Value(d,"event")=="space")result=d;},delegate {
                    panel.Children.Clear();
                    try{RenderPreferences(panel,build,Rows(result,"settings"));}
                    catch(Exception){panel.Children.Add(T(L("adv.failed")));}
                });
            };
            tabs.Children.Add(page);
        }
        if(tabs.Children.Count==0)tabs.Children.Add(T(L("adv.empty")));
        return new Expander {Header=T(L("adv.engine_settings"),16,"Text",true),Content=tabs};
    }
    void RenderPreferences(StackPanel panel,string build,List<Data> settings){
        if(settings.Count==0){panel.Children.Add(T(L("adv.empty")));return;}
        string path=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"HeyYak","tuner-settings.json");
        var json=new System.Web.Script.Serialization.JavaScriptSerializer {MaxJsonLength=Int32.MaxValue};
        Func<Data> read=()=>File.Exists(path)?json.Deserialize<Data>(File.ReadAllText(path)):new Data();
        var state=Part(read(),build)??new Data();
        var edits=new List<Func<bool>>();
        panel.Children.Add(T(L("adv.reference"),14,"Soft",false,8));
        panel.Children.Add(Mark(L("adv.try_unknown"),Yes(state,"unknown"),delegate(bool v){state["unknown"]=v;}));
        var other=new StackPanel();
        var manual=new HashSet<string>("batch threads threads_batch keep guess prio layers experts_out flash way pack talk lock cache ahead eyes".Split(' '));
        var names=new HashSet<string>("logical_batch poll main_gpu load_mode repack host offload reuse swa draft_min draft_p see_min see_max".Split(' '));
        foreach(var item in settings){
            string key=Value(item,"setting"),flag=Value(item,"flag");
            var dest=Value(item,"stage")=="unknown"?other:panel;
            var vals=Texts(item,"search");
            string label=manual.Contains(key)?L("manual."+key):names.Contains(key)?L("adv."+key):flag;
            var group=new StackPanel();
            group.Children.Add(T(Joined(" · ",L("adv.engine_help"),Value(item,"help"),L("tune.default"),Value(item,"default")),14,"Soft",false,5));
            if(vals.Count>0){
                var old=Part(state,key);
                string mode=old==null?"yak_decides":Value(old,"mode");
                var input=Edit(String.Join("; ",Texts(old,"values")));
                group.Children.Add(T(L("adv.values")+" · "+String.Join("; ",vals),14,"Soft",false,5));
                group.Children.Add(Labelled(label,Pick(new[]{"yak_decides","keep_value","never_change","search_values"}.Select(v=>new KeyValuePair<string,string>(v,L("adv."+v))),mode,delegate(string v){mode=v;input.IsEnabled=v=="keep_value" || v=="search_values";})));
                input.IsEnabled=mode=="keep_value" || mode=="search_values";
                group.Children.Add(Labelled(L("adv.values"),input));
                edits.Add(delegate {
                    if(mode=="yak_decides"){state.Remove(key);return true;}
                    var values=input.Text.Split(';').Select(v=>v.Trim()).Where(v=>v!="").Distinct().ToArray();
                    if(mode!="never_change" && (values.Length==0 || mode=="keep_value" && values.Length!=1 || values.Any(v=>!vals.Contains(v)))){
                        AskBox.Show(window,L("adv.invalid"),label);return false;
                    }
                    state[key]=new Data{{"mode",mode},{"values",values}};
                    return true;
                });
            }
            dest.Children.Add(new Expander {Header=T(label==flag?flag:label+" · "+flag,15,"Text",false),Content=group});
        }
        if(other.Children.Count>0)panel.Children.Add(new Expander {Header=T(L("adv.other_settings")),Content=other});
        panel.Children.Add(B(L("adv.save"),delegate {
            if(edits.Any(validate=>!validate()))return;
            try{
                var all=read();all[build]=state;
                string pending=path+".new";
                File.WriteAllText(pending,json.Serialize(all),new System.Text.UTF8Encoding(false));
                if(File.Exists(path))File.Replace(pending,path,null);else File.Move(pending,path);
                Say(L("adv.saved"));
            }catch(Exception){Say(L("adv.failed"));}
        }));
    }
    string objective="balanced";
    bool? pauseWork=null;
    bool recheck=true;
    bool OpenBudget {get{return testMode!="fastest" && (budgetUnit=="forever" || budgetUnit=="until");}}
    bool ValidTime(){DateTime at;return DateTime.TryParseExact(untilTime,"HH:mm",CultureInfo.InvariantCulture,DateTimeStyles.None,out at);}
    int Had(string way){return (int)Number(Rows(Own,"budget_ways").FirstOrDefault(x=>Value(x,"way")==way),"tries");}
    string HadText(string way){int n=Had(way);var w=Rows(Own,"budget_ways").FirstOrDefault(x=>Value(x,"way")==way);return n==0?L("results.not_measured"):Joined(" · ",String.Format(L(n==1?"mode.had_one":"mode.had"),n),Value(w,"best_step")==""?"":String.Format(L("way.best_step"),Number(w,"best_step").ToString("0.0",CultureInfo.InvariantCulture)));}
    // Every way that can be measured here: the advised ones, those with cards and memory, the processor, and those measured before.
    List<string> AllWays(){
        var list=Rows(advice,"ways").Select(w=>Value(w,"way")).Concat(ScopeWays("cards_ram")).Concat(new[]{"cpu"}).Concat(Rows(Own,"ways").Select(w=>Value(w,"way")).Where(w=>w!="ollama")).Distinct().ToList();
        return offCards.Count==0?list:list.Where(w=>w=="cpu" || !w.Substring(w.IndexOf(':')+1).Split('+').Any(offCards.Contains)).ToList();
    }
    // What the chosen test will do, in words, and how many new tries that is.
    string TestPlan(out int fresh){
        if(testMode=="fastest"){fresh=most;return String.Format(L("mode.fastest_plan"),most,most*2);}
        var arms=SelectedArms();fresh=0;
        if(arms.Count==0)return L("arm.none");
        if(OpenBudget)return L("budget.rounds");
        long sum=0,done=0;
        foreach(var arm in arms){
            int divisor=budgetUnit=="per_way"?1:budgetUnit=="total"?arms.Count:arms.Count(x=>Value(x,"engine")==Value(arm,"engine"));
            long target=(long)Math.Ceiling((double)perWay/divisor);
            long had=(long)Number(arm,"tries_done");sum+=had+target;done+=had;
        }
        fresh=(int)Math.Min(Int32.MaxValue-2,sum-done);
        long minutes=(long)Math.Max(1,Math.Ceiling(((sum-done)*TrySeconds()+arms.Count*30)/60));
        return String.Format(L("arm.counts"),arms.Count,sum,done,sum-done,minutes);

    }
    // Reads the hardware and the model once for each model; no model is loaded for this.
    void Advise(){
        if(adviceFor==model)return;adviceFor=model;advice=null;Data got=null;
        Ask("models.py","--advise \""+model+"\"",false,delegate(Data r){if(Value(r,"event")=="advice" && Value(r,"case")!="")got=r;},delegate {
            if(got==null || adviceFor!=model)return;advice=got;perWay=(int)Math.Max(1,Number(got,"per_way"));int tries=(int)Number(got,"recommended_tries");if(Counts.Contains(tries))most=tries;scope=Value(got,"recommended_scope")==""?"auto":Value(got,"recommended_scope");offCards.Clear();picked.Clear();picked.UnionWith(Rows(got,"ways").Select(w=>Value(w,"way")));
        });
    }
    // The ways one choice compares, as models.py scope_ways() lists them, without the cards the person switched off.
    List<string> ScopeWays(string s){
        var cards=Rows(advice,"cards");var adv=Rows(advice,"ways").Select(w=>Value(w,"way")).ToList();Func<string,string> kind=w=>w.Split(':')[0];
        var fit=cards.Where(c=>Yes(c,"fits")).Select(c=>"card:"+Value(c,"id")).ToList();string ids=String.Join("+",cards.Select(c=>Value(c,"id")).OrderBy(x=>x,StringComparer.Ordinal));
        var onCards=fit.Concat(adv.Where(w=>kind(w)=="cards")).ToList();IEnumerable<string> ways;
        if(s=="one_card")ways=fit;else if(s=="cards")ways=onCards;else if(s=="cpu")ways=new[]{"cpu"};
        else if(s=="cards_ram")ways=onCards.Concat(adv.Where(w=>kind(w)=="card_ram" || kind(w)=="cards_ram")).Concat(cards.Select(c=>"card_ram:"+Value(c,"id"))).Concat(cards.Count>1?new[]{"cards_ram:"+ids}:new string[0]);
        else ways=adv;
        var list=ways.Distinct().ToList();if(list.Count==0)list=adv;
        if(offCards.Count>0)list=list.Where(w=>w=="cpu" || !w.Substring(w.IndexOf(':')+1).Split('+').Any(offCards.Contains)).ToList();
        return list.Count==0?new List<string>{"cpu"}:list;
    }
    // The person counts new tries: try 1 of 3 in this way, with the tries kept from before said apart.
    string NewTryText(double number,double of,Data group){
        double had=Math.Min(Number(group,"tries_done"),Math.Max(0,number-1));
        string text=String.Format(L("run.try_of"),number-had,of-had)+(of-number>0?" · "+String.Format(L("run.tries_left"),of-number):"");
        return text; // the tries kept from earlier searches are told on the setup page and in the details
    }
    // A plain sentence that says why the best is better than the start: which of reading and writing moved, and that
    // Yak reads much more than it writes (the screen and tools), so the time of a whole step decides.
    static string[] Args(Data row){return Texts(row,"args").ToArray();}
    string Finding(Data f){return String.Format(L("health."+Value(f,"code")),Args(f));}
    // One result: the seconds of a step in large, the two speeds under it, and where it was measured.
    Border StepBox(string head,double step,string body,bool strong){
        var b=new Border {CornerRadius=new CornerRadius(10),BorderThickness=new Thickness(strong?2:1),Padding=new Thickness(16,12,16,14),Margin=new Thickness(0,0,10,10)};
        b.SetResourceReference(Border.BorderBrushProperty,strong?"Accent":"Edge");
        var st=new StackPanel();st.Children.Add(T(head,15,strong?"Accent":"Soft",true,2));
        st.Children.Add(T(step>0?String.Format(L("report.seconds"),step.ToString("0.0",CultureInfo.CurrentCulture)):"–",26,strong?"Accent":"Text",true,4));
        st.Children.Add(T(body,14,"Soft"));b.Child=st;return b;
    }
    // What the search was worth: the gain in one sentence, the times side by side, what was broken, and what the computer still allows.
    void SpeedReport(){
        Data before=Part(speed,"start_point"),top=Part(speed,"champion"),plain=Part(speed,"plain"),report=Part(speed,"report");
        Func<Data,string> wayOf=r=>{string arm=Value(r,"arm");return arm.Contains("|")?Joined(" · ",PlainBuild(arm.Substring(0,arm.IndexOf('|'))),WayName(arm.Substring(arm.LastIndexOf('|')+1))):"";};
        double raw=Number(plain,"step"),now=Number(top,"step"),was=Number(before,"step"),gain=Number(report,"gain"),repair=Number(report,"repair"),tuning=Number(report,"tuning");
        if(raw>0){
            bool sure=Yes(report,"sure"),guess=Yes(report,"older") && gain>1;string split=sure && repair>1.01 && tuning>1.01?String.Format(L("report.split"),repair.ToString("0.0#"),tuning.ToString("0.0#")):sure && repair>1.01?L("report.all_repair"):"";
            Put(T(sure?String.Format(L("report.gain"),gain.ToString("0.0#")):guess?L("report.gain_guess"):gain>0 && gain<1-Number(report,"least")/100?L("report.plain_quicker"):String.Format(L("report.no_gain"),Value(report,"least")),19,"Text",true,split==""?10:2));
            if(split!="")Put(T(split,15,"Soft",false,10));
        }else Put(T(L("report.no_plain"),15,"Soft",false,10));
        var boxes=new List<Border>();
        if(raw>0)boxes.Add(StepBox(L("run.out_of_box"),raw,Joined("\n",Rates(plain),wayOf(plain)),false));
        if(was>0 && Value(before,"key")!=Value(plain,"key") && Value(before,"key")!=Value(top,"key"))boxes.Add(StepBox(L("run.before_search"),was,Joined("\n",Rates(before),wayOf(before)),false));
        boxes.Add(StepBox(climb==null && Value(before,"key")!="" && Value(before,"key")==Value(top,"key")?L("report.best_same"):L("report.best"),now,Joined("\n",Rates(top),wayOf(top)),true));
        if(Number(report,"limit_step")>0)boxes.Add(StepBox(L("report.limit"),Number(report,"limit_step"),String.Format(L("report.limit_help"),Number(report,"limit").ToString("0")),false));
        var pair=new System.Windows.Controls.Primitives.UniformGrid {Columns=boxes.Count==3?3:2};foreach(var b in boxes)pair.Children.Add(b);Put(pair);
        Put(T(L("report.step_means"),13,"Soft",false,10));
        var wrong=Rows(report,"plain_health");if(wrong.Count>0)Put(Notice("warn",L("report.was_wrong"),String.Join("\n",wrong.Select(Finding))));
        var still=Rows(report,"health");if(still.Count>0)Put(Notice("warn",L("report.still_wrong"),String.Join("\n",still.Select(Finding))));
        double used=Number(report,"used");
        if(used>0)Put(Notice("info",String.Format(L("report.used"),used.ToString("0")),used>=85?L("report.at_limit"):Number(report,"reads")>=60?String.Format(L("report.reading"),Value(report,"reads")):L("report.room")));
        var more=new StackPanel();string why=Explain(raw>0?plain:before,top).Trim();if(why!="")more.Children.Add(T(why,14,"Text",false,6));more.Children.Add(T(L("explain.numbers"),14,"Soft",false,6));
        if(Value(plain,"cached")!="")more.Children.Add(T(String.Format(L("report.cached"),Math.Round(100*Number(plain,"cached")),Math.Round(100*Number(top,"cached"))),14,"Soft",false,6));
        more.Children.Add(T(String.Format(L("report.noise"),Value(report,"least")),14,"Soft",false,6));
        Put(new Expander {Header=T(L("report.details"),15,"Text",true),Content=more,Margin=new Thickness(0,0,0,12)});
    }
    string Explain(Data from,Data to){
        double r0=Number(from,"reading"),r1=Number(to,"reading"),w0=Number(from,"writing"),w1=Number(to,"writing");
        if(r0<=0 || w0<=0 || r1<=0 || w1<=0 || Value(from,"key")!="" && Value(from,"key")==Value(to,"key"))return "";
        int dr=(int)Math.Round((r1/r0-1)*100),dw=(int)Math.Round((w1/w0-1)*100);
        string key=dr>=3 && dw<=-3?"explain.read_up":dr<=-3 && dw>=3?"explain.write_up":dr>=3 && dw>=3?"explain.both_up":"";
        return key==""?"":"\n"+String.Format(L(key),Math.Abs(dr),Math.Abs(dw));
    }
    Border Box(string head,string body,bool strong){
        var b=new Border {CornerRadius=new CornerRadius(10),BorderThickness=new Thickness(strong?2:1),Padding=new Thickness(14,10,14,12)};
        b.SetResourceReference(Border.BorderBrushProperty,strong?"Accent":"Edge");
        var st=new StackPanel();st.Children.Add(T(head,16,strong?"Accent":"Text",true,4));st.Children.Add(T(body,14));b.Child=st;return b;
    }
    // Whether a card drives a screen: the probe lists the screens it is connected to.
    static bool Drives(Data h){object v;if(!h.TryGetValue("display_luids",out v) || v==null)return false;var e=v as System.Collections.IEnumerable;if(e==null || v is string)return true;foreach(var x in e)return true;return false;}
    void SeedsFile(string what){
        Data got=null;
        Ask("models.py",what+" --of \""+model+"\"",true,delegate(Data d){if(Value(d,"event")=="seeds")got=d;},delegate {
            Say(!Yes(got,"ok")?L("seeds.failed"):String.Format(L((Yes(got,"test")?"tests.":"seeds.")+(Value(got,"way")=="export"?"exported":"imported")),Value(got,"count")));
            if(Yes(got,"test") && Value(got,"way")=="import")Refresh();
        });
    }
    string WayName(string way){return Configs.WayName(L,way,id=>CardName(advice ?? pc,id));}
    string WayState(Data now){
        if(now==null || Value(now,"state")=="waiting")return L("way.waiting");string state=Value(now,"state");
        if(state=="not_compatible" || state=="refused" || state=="exhausted")return Joined(" · ",L("arm."+state),Value(now,"error")==""?"":String.Format(L("eng.failure"),Value(now,"error")));
        if(state=="flat" || state=="ceiling")return L("way."+state);if(state=="slower")return String.Format(L("way.slower"),Value(now,"percent"));if(state=="no_room")return L("way.no_room");if(state=="slow")return String.Format(L("way.slow"),Value(now,"tries"));if(state=="no_more")return String.Format(L("way.no_more"),Value(now,"tries"));if(state=="failed")return Why("failed");
        return state=="leader"?L("way.leader"):state=="done"?L("run.done"):L("way.measuring");
    }
    FrameworkElement HowMany(Action changed=null){int advised=advice==null?0:(int)Number(advice,"recommended_tries");return Labelled(L("say.how_many"),Pick(Counts.Select(n=>new KeyValuePair<string,string>(n.ToString(),String.Format(L(n==advised?"say.up_to_recommended":"say.up_to"),n,n*2))),most.ToString(),delegate(string v){most=Int32.Parse(v);if(changed!=null)changed();}));}
    void FindFastest(){
        var cards=Rows(advice,"cards").Select(c=>Value(c,"id")).ToList();bool none=cards.Count>0 && cards.All(offCards.Contains);var on=cards.Where(c=>!offCards.Contains(c)).ToList();
        string limit=!none && offCards.Count>0?" --cards "+String.Join(",",on):"";int fresh=most;string how;
        if(advice==null)how=" --most "+most+" --minutes "+most*2;
        else if(testMode=="fastest")how=" --greedy --most "+most+" --minutes "+most*2+limit;
        // Tries of one way: the earlier tries of that way count, so the target is what it has plus the new ones.
        else {TestPlan(out fresh);how=" --ways "+String.Join(",",SelectedArms().Select(x=>Value(x,"requested")).Distinct())+(OpenBudget?(budgetUnit=="until"?" --until "+untilTime:" --forever"):" --budget "+perWay+" --unit "+(budgetUnit=="total"?"total":budgetUnit=="per_engine"?"engine":"way"));}
        var selected=SelectedArms();
        if(selected.Count==0)return;
        if(testMode=="fastest")how+=" --ways "+String.Join(",",selected.Select(x=>Value(x,"requested")).Distinct());
        how+=" --engines "+String.Join(",",selected.Select(x=>Value(x,"build")).Distinct())+" --order "+runOrder;
        if(experimental)how+=" --experimental";
        if(retryEngines)how+=" --retry-engines";
        how+=" --objective "+objective;
        if(pauseWork??OpenBudget)how+=" --pause-work";
        if(SystemParameters.PowerLineStatus==PowerLineStatus.Offline){
            if(AskBox.Show(window,L("budget.battery"),L("run.speed"),MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
            how+=" --battery";
        }
        if(!recheck)how+=" --no-checks";
        StartSpeed(how+(webTips?" --web":""),fresh,false);
    }
    void StartSpeed(string how,int fresh,bool climbing){
        climb=climbing?new List<Data>():null;climbPlan=null;climbOpen.Clear();
        string workerError="";Data end=null;speed=null;speedPlan=livePhase=liveChange=liveEta=liveStart=liveBest=null;wayNow.Clear();liveRevision=0;
        // Only what this search runs is shown: the chosen engines on the chosen setups, never the best of another setup.
        var chosen=new HashSet<string>(SelectedArms().Select(x=>Value(x,"arm")));
        var history=Rows(Own,"tries").Where(r=>Yes(r,"ok") && (climbing || chosen.Count==0 || chosen.Contains(Value(r,"arm")))).ToList();
        liveStart=history.FirstOrDefault(r=>Yes(r,"star"));
        liveBest=history.FirstOrDefault(); // The list comes with the best first (bench.order). No second rule here.
        Run(new Job {Kind="speed",Page="speed.run",Title=L("run.speed"),Total=fresh},"models.py","--speed \""+model+"\""+how,delegate(Data r){
                if(ClimbEvent(r))liveRevision++;
                string kind=Value(r,"event");if(kind=="speed_end")end=r;
                if(kind=="speed_error")workerError=String.Format(L("run.worker_error"),Value(r,"location"),Value(r,"error"));
                if(kind=="speed_plan"){speedPlan=r;if(job!=null)job.Total=(int)Number(r,"most");}
                if(kind=="speed_way"){wayNow[Value(r,"arm")]=r;liveRevision++;}
                if(kind=="speed_phase")livePhase=r;
                if(kind=="speed_start_point"){liveStart=r;liveRevision++;}
                if(kind=="speed_best" && Value(r,"scope")=="champion"){if(Value(liveBest,"key")!=Value(r,"key") || Rates(liveBest)!=Rates(r))liveBest=r;liveRevision++;}
                if(kind=="speed_change")liveChange=r;
                if(kind=="speed_eta"){liveEta=r;etaAt=DateTime.UtcNow;}
                if(kind=="speed_plan")liveRevision++;
                if(kind=="speed_base" || kind=="speed_result")liveRevision++;
            },
            delegate {armsFor="";starring="";
                // A search that ran no try is no result: it says why and adds nothing to the results.
                if(end!=null && !climbing && Value(end,"ended")!="stopped" && Number(end,"tried")==0){Turn("speed");note=workerError!=""?workerError:String.Format(L("run.nothing_tried"),String.Join(" · ",wayNow.Values.Select(w=>WayName(Value(w,"way"))+": "+WayState(w))));Refresh();return;}
                if(end!=null && (Part(end,"before")!=null || Tuned)){speed=end;Turn("speed.results");if(Value(end,"ended")=="stopped")note=L("say.stopped_kept");}else {Turn("speed");note=workerError!=""?workerError:L(end==null?"say.ended_early":"say.stopped_kept");}Refresh();});
    }
    DateTime etaAt; // The time left runs down between two reports of the search.
    Data livePhase,liveChange,liveEta,liveStart,liveBest;
    int liveRevision;
    string ChangeText(){
        string key=Value(liveChange,"setting");
        if(liveChange==null)return "";
        if(Value(liveChange,"why_key")!="run.changing")return L(Value(liveChange,"why_key"));
        string stage=Value(liveChange,"stage");
        var known=" batch layers experts_out cards split threads threads_batch flash keep pack guess guesser draft eyes ahead cache prio way lock talk context ";
        Func<string,string> format=delegate(string side){
            string v=Value(liveChange,side);int n;
            if(v=="")return L("run.default");
            return Int32.TryParse(v,out n) || v.Contains("/")?SettingValue(key,v):v;
        };
        return Joined("\n",stage=="place" || stage=="screen" || stage=="refine"?L("run.stage_"+stage):"",String.Format(L("run.changing"),known.Contains(" "+key+" ")?SettingName(key):L("run.setting")+" "+key,format("new"),format("old")));
    }
    void SpeedRun(){
        Top(L("page.speed_run"),String.Format(L("say.on_pc"),Friendly(model)));
        if(job==null){Left(B(L("wizard.back"),delegate {Turn("speed");}));return;}
        // One sentence on top that answers the questions a person has: was something faster found, by how much, and did the last try help.
        var headline=T(L(climb!=null?"run.head_wait_improve":"run.head_wait"),19,"Text",true,10);headline.TextWrapping=TextWrapping.Wrap;AutomationProperties.SetLiveSetting(headline,AutomationLiveSetting.Polite);Put(headline);
        var justNow=T("",15,"Soft",true,10);justNow.TextWrapping=TextWrapping.Wrap;justNow.Visibility=Visibility.Collapsed;AutomationProperties.SetLiveSetting(justNow,AutomationLiveSetting.Polite);Put(justNow);
        var box=new StackPanel();var title=T(L("run.now_testing"),16,"Soft",true);var device=T("",18,"Text",true);
        var counts=T("");var phase=T("");var change=T("",15,"Soft");var eta=T("",15,"Soft");
        // The card says only what is needed at a glance: what runs, how far it is, what happens now and how long is left. The rest is under Show details.
        var progress=new ProgressBar {Height=8,Minimum=0,Maximum=1,Margin=new Thickness(0,8,0,8)};AutomationProperties.SetName(progress,L("run.progress"));
        // A drawing of this computer's devices, built from what the probe found; the ones in use light up and move with the phase.
        var gpus=Rows(Part(advice,"hardware"),"gpus");
        // Only the cards of the setups that this search runs are drawn.
        var inUse=new HashSet<string>(SelectedArms().SelectMany(x=>Rows(x,"devices")).Select(d=>Value(d,"id")));
        var art=new DeviceArt(Rows(advice,"cards").Where(c=>inUse.Count==0 || inUse.Contains(Value(c,"id"))).Select(c=>{var h=gpus.FirstOrDefault(x=>Value(x,"name")==Value(c,"name"));
            return new DeviceArt.Device {Id=Value(c,"id"),Name=Value(c,"name"),Vendor=Value(c,"vendor"),Mb=Number(c,"total"),Integrated=Yes(c,"integrated"),Display=h==null || Drives(h)};}),L);
        var artFit=new Viewbox {Stretch=System.Windows.Media.Stretch.Uniform,StretchDirection=StretchDirection.DownOnly,HorizontalAlignment=HorizontalAlignment.Left,MaxHeight=72,Margin=new Thickness(0,8,0,4),Child=art};
        // The engine of the try sits beside its name, as everywhere in Studio.
        var head=new DockPanel();var signHolder=new ContentControl {VerticalAlignment=VerticalAlignment.Center,Focusable=false};DockPanel.SetDock(signHolder,Dock.Left);head.Children.Add(signHolder);head.Children.Add(device);string signFor=null;
        // A setup or engine that could not run is said plainly, in red, and not passed over as if it had worked.
        var failNote=T("",15,"Danger",true,4);failNote.Visibility=Visibility.Collapsed;
        foreach(var t in new FrameworkElement[]{title,head,artFit,counts,progress,phase,eta,failNote})box.Children.Add(t);
        Put(Frame(box,"Page","Line",16));
        // Four numbers that say where the search stands: the first run without settings, the best before this search, the best of all, and the try that just ended.
        var pair=new System.Windows.Controls.Primitives.UniformGrid {Columns=2};
        var first=new Border();var start=new Border();var best=new Border();var now=new Border();var reason=T("",15,"Soft",false,8);foreach(var b in new[]{first,start,best,now})pair.Children.Add(b);
        // The setups side by side: the first run without settings of each, its best, and how much the search gained there; the three quickest get a medal.
        var compare=new StackPanel();Put(compare);
        Put(T(L("run.step_means"),14,"Soft",false,8));
        var ladder=new StackPanel();if(climb!=null){Put(Under(L("improve.title")));Put(T(L("improve.how"),15,"Soft",false,8));Put(Frame(ladder,"Page","Line",14));}
        var inside=new StackPanel();
        var numbers=new StackPanel();inside.Children.Add(numbers);inside.Children.Add(T(L("explain.numbers"),13,"Soft",false,8));   // what reading, writing and the step time mean
        inside.Children.Add(reason);inside.Children.Add(change);
        var chart=new Canvas {Height=145,ClipToBounds=true,Focusable=true};inside.Children.Add(chart);
        var legend=T(L("run.legend"),14,"Soft",false,12);inside.Children.Add(legend);chart.Tag=legend;
        var tables=new StackPanel();inside.Children.Add(tables);
        var details=new Expander {Header=T(L("run.details"),16,"Text",true),Content=inside,IsExpanded=runDetailsOpen,Margin=new Thickness(0,12,0,0)};
        details.Expanded+=delegate {runDetailsOpen=true;SpeedChart(chart);};details.Collapsed+=delegate {runDetailsOpen=false;};
        AutomationProperties.SetName(details,L("run.details"));Put(details);
        int revision=-1;string said="",tableArm="";Data announced=null;string lastArm="";double lastNumber=0,lastOf=0;
        chart.SizeChanged+=delegate {if(job!=null && page=="speed.run")SpeedChart(chart);};
        tickJob=delegate {
            var p=livePhase;string name=Value(p,"phase"),w=Value(p,"way");
            string action=Yes(p,"first")?L("results.config_zero")+" · "+L("run.phase_"+(name==""?"preparing":name)):Yes(p,"check")?L("run.recheck")+" · "+L("run.phase_"+name):name==""?L("wizard.starting"):L("run.phase_"+name);
            var group=Rows(speedPlan,"ways").FirstOrDefault(x=>Value(x,"arm")==Value(p,"arm"));
            device.Text=w==""?job.Detail:Joined(" · ",WayName(group==null?w:Value(group,"requested")),Engine(group==null?Value(p,"engine"):Value(group,"engine")),Yes(group,"experimental")?L("arm.not_declared"):"");
            {string kindSign=group!=null?Value(group,"engine"):Value(p,"engine");if(kindSign!=signFor){signFor=kindSign;signHolder.Content=kindSign==""?null:EngineDot(kindSign);}}
            {var bad=wayNow.Values.Where(x=>new[]{"not_compatible","refused","failed","exhausted","no_room"}.Contains(Value(x,"state"))).Select(x=>{var g2=Rows(speedPlan,"ways").FirstOrDefault(y=>Value(y,"arm")==Value(x,"arm"));return String.Format(L("run.setup_failed"),g2==null?Value(x,"arm"):Joined(" · ",PlainBuild(Value(g2,"build")),WayName(Value(g2,"requested"))),WayState(x));}).ToList();
             failNote.Text=String.Join("\n",bad);failNote.Visibility=bad.Count>0?Visibility.Visible:Visibility.Collapsed;}
            var order=Rows(speedPlan,"ways");
            int position=order.FindIndex(x=>Value(x,"arm")==Value(p,"arm"))+1;
            // Keep the try count of this way on screen between tries (cool-down, loading) and while the best is checked again.
            if(Value(p,"arm")!=lastArm){lastArm=Value(p,"arm");lastNumber=0;lastOf=0;}
            if(!Yes(p,"check") && Number(p,"number")>0){lastNumber=Number(p,"number");lastOf=Number(p,"of");}
            double shownNumber=Yes(p,"check") || Number(p,"number")<=0?lastNumber:Number(p,"number"),shownOf=Number(p,"of")>0 && !Yes(p,"check")?Number(p,"of"):lastOf;
            counts.Text=Yes(p,"check")?(shownNumber>0?String.Format(L("run.check_after"),shownNumber,shownOf):""):
                Number(p,"overall")>0 && Number(p,"total")>0?String.Format(L("run.try_short"),Value(p,"overall"),Value(p,"total")):
                shownNumber>0 && shownOf>0?String.Format(L("run.try_short"),shownNumber,shownOf):"";
            if(climb!=null){counts.Text=ClimbCount();var last=climb.LastOrDefault();progress.Maximum=Math.Max(1,Number(last,"of"));progress.Value=Math.Max(0,Number(last,"index")-1);}
            if(name=="busy")action+=" · "+String.Format(L("run.load_reason"),Value(p,"cpu"),Value(p,"gpu"));
            if(name=="preparing_engine" && Value(p,"detail")!="")action+=" · "+Value(p,"detail"); // The engine's own progress words, as data.
            if(name=="idle")action+=" · "+String.Format(L("run.input_reason"),Value(p,"input_age"));
            {var cur=Rows(speedPlan,"ways").FirstOrDefault(x=>Value(x,"arm")==Value(p,"arm"));
             var used=cur!=null?Rows(cur,"devices").Select(d=>Value(d,"name")).ToList():new List<string>();
             string kindNow=w==""?"":(w.IndexOf(':')<0?w:w.Substring(0,w.IndexOf(':')));art.Show(used,kindNow,name);}
            if(Number(p,"total")>0 && Number(p,"overall")>0){progress.Maximum=Number(p,"total");progress.Value=Number(p,"overall")-1;}
            phase.Text=action+" · "+Seconds(Number(p,"seconds"))+(Number(p,"of_seconds")>0?" / "+Seconds(Number(p,"of_seconds")):"");
            Func<string,string> armName=a=>{var g=Rows(speedPlan,"ways").FirstOrDefault(x=>Value(x,"arm")==a);return g==null?"":Joined(" · ",PlainBuild(Value(g,"build")),WayName(Value(g,"requested")));};
            change.Text=(name=="unloading" || name=="settling") && Value(p,"done_arm")!=""?String.Format(L("run.way_finished"),armName(Value(p,"done_arm")),armName(Value(p,"next_arm"))):name=="loading"?L("run.reload_why"):Yes(p,"check") || name=="settling"?"":ChangeText();
            eta.Text=liveEta==null?"":String.Format(L("run.time_left"),Math.Max(1,Math.Ceiling((Number(liveEta,"seconds_left")-(DateTime.UtcNow-etaAt).TotalSeconds)/60)));
            if(said!=action || announced!=liveBest){
                job.Detail=Joined(" · ",action,w==""?"":WayName(w),announced!=liveBest?L("run.best_so_far")+" "+Rates(liveBest):"");
                said=action;announced=liveBest;ShowStrip();
            }
            if(Value(p,"arm")!=tableArm){tableArm=Value(p,"arm");revision=-1;}
            if(revision==liveRevision)return;
            revision=liveRevision;if(climb!=null)ShowClimb(ladder,true);
            double score=Number(liveBest,"step"),ratio=score>0?Number(liveStart,"step")/score:0;
            string startArm=Value(liveStart,"arm"),startWay=startArm.Contains("|")?startArm.Substring(startArm.LastIndexOf('|')+1):"";
            start.Child=StepBox(L("run.before_search"),Number(liveStart,"step"),Joined("\n",startWay==""?"":WayName(startWay),Rates(liveStart)),false);
            {var results=job.Rows.Where(r=>Value(r,"event")=="speed_result" || Value(r,"event")=="speed_zero" || Value(r,"event")=="speed_stock").ToList();
             var zero=results.LastOrDefault(r=>Value(r,"event")=="speed_zero" && Yes(r,"ok")) ?? results.LastOrDefault(r=>Value(r,"event")=="speed_stock" && Yes(r,"ok"));
             string zeroArm=Value(zero,"arm"),zeroWay=zeroArm.Contains("|")?zeroArm.Substring(zeroArm.LastIndexOf('|')+1):"";
             double storedFirst=0;{Data st0;if(zero==null && wayNow.TryGetValue(Value(liveBest,"arm"),out st0))storedFirst=Number(st0,"first_step");}
             if(zero==null && storedFirst>0)first.Child=StepBox(L("run.first_plain"),storedFirst,L("run.first_stored"),false);else
             first.Child=StepBox(L("run.first_plain"),Number(zero,"step"),zero==null?L("run.first_plain_wait"):Joined("\n",zeroWay==""?L("way.stock"):WayName(zeroWay),Rates(zero)),false);
             var last=results.LastOrDefault(r=>Value(r,"event")=="speed_result");
             if(last==null)now.Child=StepBox(L("run.this_try"),0,L("run.this_try_wait"),false);
             else if(!Yes(last,"ok")){var box2=StepBox(L("run.this_try"),0,String.Format(L("run.this_try_failed"),Why(Value(last,"why"))),false);box2.SetResourceReference(Border.BorderBrushProperty,"Danger");now.Child=box2;}
             else now.Child=StepBox(L("run.this_try"),Number(last,"step"),Joined("\n",Value(last,"setting")==""?"":String.Format(L("run.this_try_setting"),Value(last,"setting")),Rates(last)),false);}
            string bestArm=Value(liveBest,"arm"),bestWay=bestArm.Contains("|")?bestArm.Substring(bestArm.LastIndexOf('|')+1):"";
            {// One compact table of where the search stands: each row a moment, each column one measure.
             var rs=job.Rows.Where(r=>new[]{"speed_result","speed_zero","speed_stock"}.Contains(Value(r,"event"))).ToList();
             var z0=rs.LastOrDefault(r=>Value(r,"event")=="speed_zero" && Yes(r,"ok")) ?? rs.LastOrDefault(r=>Value(r,"event")=="speed_stock" && Yes(r,"ok"));var l0=rs.LastOrDefault(r=>Value(r,"event")=="speed_result");
             Func<Data,string> place=r=>{string a=Value(r,"arm");string wy=a.Contains("|")?a.Substring(a.LastIndexOf('|')+1):"";return wy==""?"":WayName(wy);};
             Func<Data,string> fw=r=>Number(r,"first_word")>0?FirstWord(r):"–";
             var lines=new List<Line>();
             Action<string,Data> add=(label,r)=>{if(r==null)return;bool ok=Number(r,"step")>0 && (Value(r,"ok")=="" || Yes(r,"ok"));
                 lines.Add(new Line {Cells=new[]{label,ok?StepOf(r):L("run.failed_short"),place(r),ok?Rate(r,"reading"):"–",ok?Rate(r,"writing"):"–",ok?fw(r):"–"}});};
             add(L("run.first_plain"),z0);add(L("run.before_search"),liveStart);var top0=rs.Where(r=>Value(r,"event")=="speed_result" && Yes(r,"ok") && Number(r,"step")>0).OrderBy(r=>Number(r,"step")).FirstOrDefault();
             if(top0!=null)add(L("run.best_this_search"),top0);
             var champ=top0==null || Number(liveStart,"step")>0 && Number(liveStart,"step")<Number(top0,"step")?liveStart:top0;
             string lastLabel=L("run.this_try");
             if(l0!=null && champ!=null && Yes(l0,"ok") && Number(l0,"step")>0 && Number(champ,"step")>0){double gap=Number(l0,"step")-Number(champ,"step");
                 lastLabel+="\n"+(gap>0.05?String.Format(L("run.slower_not_kept"),gap.ToString("0.0",CultureInfo.InvariantCulture)):L("run.kept"));}
             add(lastLabel,l0);
             numbers.Children.Clear();
             if(lines.Count>0)numbers.Children.Add(LiveTable(new[]{"",L("col.step_time"),L("col.way"),L("col.reading"),L("col.writing"),L("col.first_word")},new[]{1.8,1.0,2.2,1.1,1.1,1.0},lines));}
            best.Child=StepBox(L("run.best_found"),score,Joined("\n",ratio>1.01?String.Format(L("run.times_before"),ratio.ToString("0.##")):"",bestWay==""?"":WayName(bestWay),Rates(liveBest)),true);
            reason.Text=Number(liveStart,"step")>0 && Number(liveBest,"step")>0 && Number(liveBest,"step")<Number(liveStart,"step")*0.995?Explain(liveStart,liveBest).Trim():"";
            {var all=job.Rows.Where(r=>new[]{"speed_result","speed_zero","speed_stock"}.Contains(Value(r,"event"))).ToList();
             // The first run without settings of a setup: its own stock run, or the engine's zero run when that ran on this setup.
             Func<string,Data> zeroOf=a=>all.LastOrDefault(r=>Value(r,"event")=="speed_stock" && Yes(r,"ok") && Value(r,"arm")==a) ?? all.LastOrDefault(r=>Value(r,"event")=="speed_zero" && Yes(r,"ok") && Value(r,"arm")==a);
             Func<string,Data> bestOf=a=>all.Where(r=>Yes(r,"ok") && Value(r,"arm")==a && Number(r,"step")>0).OrderBy(r=>Number(r,"step")).FirstOrDefault();
             Func<Data,double,string> gain=(r,b)=>r==null || b<=0?"":Math.Abs(100*(b/Number(r,"step")-1))<1?L("run.same_as_first"):String.Format(L(b>Number(r,"step")?"run.faster_pct":"run.slower_pct"),Math.Abs(100*(b/Number(r,"step")-1)).ToString("0",CultureInfo.CurrentCulture));
             Func<string,Data> wayOf=a=>wayNow.ContainsKey(a)?wayNow[a]:null;
             // A setup's first run and best come from the worker, which counts the stored tries too; this search's rows fill in until it says.
             Func<string,double> firstStep=a=>{var st=wayOf(a);if(st!=null && Number(st,"first_step")>0)return Number(st,"first_step");var zr=zeroOf(a);return zr==null?0:Number(zr,"step");};
             Func<string,double> bestStep=a=>{var st=wayOf(a);double b1=st==null?0:Number(st,"best_step");var br=bestOf(a);double b2=br==null?0:Number(br,"step");return b1>0 && b2>0?Math.Min(b1,b2):Math.Max(b1,b2);};
             Func<double,string> secs=v=>String.Format(L("report.seconds"),v.ToString("0.0",CultureInfo.CurrentCulture));
             Func<double,double,string> less=(v,b)=>b<=0 || v<=0?"":Math.Abs(100*(1-v/b))<1?L("run.same_as_first"):v<b?String.Format(L("run.less_time"),(100*(1-v/b)).ToString("0",CultureInfo.CurrentCulture)):String.Format(L("run.times_as_long"),(v/b).ToString("0.0",CultureInfo.CurrentCulture));
             var ways=Rows(speedPlan,"ways");
             Func<string,string> setupName=a=>{var g=ways.FirstOrDefault(x=>Value(x,"arm")==a);return g==null?"":WayName(Value(g,"requested"));};
             var ranked=ways.Select(x=>Value(x,"arm")).Where(a=>bestStep(a)>0).OrderBy(a=>bestStep(a)).ToList();
             string lead=ranked.FirstOrDefault()??"";
             string top;
             if(lead==""){top=L(climb!=null?"run.head_wait_improve":"run.head_wait");}
             else{double bs=bestStep(lead),fs=firstStep(lead);
                 bool fresh=all.Any(r=>Value(r,"event")=="speed_result" && Yes(r,"ok") && Value(r,"arm")==lead && Number(r,"step")<=bs+.001);
                 top=String.Format(L(fresh?"run.head_fastest":"run.head_known"),secs(bs),setupName(lead))+(fs>0 && bs<fs*.99?"\n"+String.Format(L("run.head_vs_first"),less(bs,fs),secs(fs)):fs>0?"\n"+L("run.head_not_yet"):"");}
             var lastTry=all.LastOrDefault(r=>Value(r,"event")=="speed_result");
             string just="";
             if(lastTry!=null){string a=Value(lastTry,"arm");double v=Number(lastTry,"step"),b=bestStep(a);
                 just=!Yes(lastTry,"ok")?String.Format(L("run.just_failed"),setupName(a),Why(Value(lastTry,"why"))):v<=b+.001?String.Format(L("run.just_better"),setupName(a),secs(v)):String.Format(L("run.just_worse"),setupName(a),secs(v),less(v,b));}
             headline.Text=top;justNow.Text=just;justNow.Visibility=just==""?Visibility.Collapsed:Visibility.Visible;
             justNow.Foreground=Ink(lastTry!=null && Yes(lastTry,"ok") && Number(lastTry,"step")<=bestStep(Value(lastTry,"arm"))+.001?"goodText":lastTry!=null && !Yes(lastTry,"ok")?"Danger":"Soft");
             compare.Children.Clear();
             if(ways.Count>0){
                 compare.Children.Add(Under(L("run.compare_title")));
                 var grid=new Grid {Margin=new Thickness(0,4,0,4)};
                 foreach(double share in new[]{2.8,1.2,1.2,1.5,1.4})grid.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(share,GridUnitType.Star)});
                 var heads=new[]{L("col.way"),L("run.col_first"),L("run.col_best"),L("run.col_gain"),L("col.state")};
                 grid.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
                 for(int c=0;c<heads.Length;c++){var h=T(heads[c],14,"Text",true);h.Margin=new Thickness(6,6,6,6);h.TextWrapping=TextWrapping.Wrap;Grid.SetColumn(h,c);grid.Children.Add(h);}
                 foreach(var wy in ways){string a=Value(wy,"arm");var st=wayOf(a);double fs=firstStep(a),bs=bestStep(a);int place=ranked.IndexOf(a)+1;
                     int row=grid.RowDefinitions.Count;grid.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
                     bool testing=Value(livePhase,"arm")==a && !new[]{"done","finished"}.Contains(Value(st,"state"));
                     var cells=new[]{Joined(" · ",WayName(Value(wy,"requested")),Engine(Value(wy,"engine"))),fs>0?secs(fs):"–",bs>0?secs(bs):"–",fs>0 && bs>0?less(bs,fs):"–",testing?L("way.testing"):st==null?L("way.waiting"):WayState(st)};
                     for(int c=0;c<cells.Length;c++){var t=T(cells[c],14,"Text",place==1 && c==2);t.Margin=new Thickness(6,6,6,6);t.TextWrapping=TextWrapping.Wrap;
                         if(c==0 && place==1){var cell=new StackPanel();cell.Children.Add(t);var tag=T(L("run.fastest_tag"),13,"goodText",true);tag.Margin=new Thickness(6,-4,6,6);cell.Children.Add(tag);Grid.SetRow(cell,row);Grid.SetColumn(cell,c);grid.Children.Add(cell);continue;}
                         Grid.SetRow(t,row);Grid.SetColumn(t,c);grid.Children.Add(t);}
                     AutomationProperties.SetName(grid,L("run.compare_title"));}
                 compare.Children.Add(Frame(grid,"Page","Line",8));
             }}
            SpeedChart(chart);tables.Children.Clear();SpeedTables(tables);
        };
        tickJob();
    }
    void SpeedChart(Canvas chart){
        chart.Children.Clear();
        var samples=job.Rows.Where(r=>Value(r,"event")=="speed_result").ToList();
        var rows=samples.Where(r=>Yes(r,"ok")).ToList();
        var key=chart.Tag as FrameworkElement;var show=rows.Count>=2?Visibility.Visible:Visibility.Collapsed;chart.Visibility=show;if(key!=null)key.Visibility=show;
        if(rows.Count<2 || chart.ActualWidth<20)return;
        var arms=rows.Select(r=>Value(r,"arm")).Distinct().ToList();
        var colours=new[]{System.Windows.Media.Brushes.DeepPink,System.Windows.Media.Brushes.DarkCyan,System.Windows.Media.Brushes.DodgerBlue,System.Windows.Media.Brushes.DarkOrange,System.Windows.Media.Brushes.MediumPurple};
        foreach(string metric in new[]{"reading","writing"}){
            var line=new System.Windows.Shapes.Polyline {StrokeThickness=1.6};
            line.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty,metric=="writing"?"Accent":"Soft");
            if(metric=="reading")line.StrokeDashArray=new System.Windows.Media.DoubleCollection {4,3};
            var stairs=new System.Windows.Shapes.Polyline {StrokeThickness=2};
            stairs.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty,"Text");
            chart.Children.Add(line);if(metric=="writing")chart.Children.Add(stairs);
            double low=rows.Min(r=>Number(r,metric)),peak=rows.Max(r=>Number(r,metric)),high=0;
            double margin=Math.Max(.05,(peak-low)*.08);
            double scale=peak-low+2*margin;
            Func<double,double> vertical=v=>138-(v-low+margin)*130/scale;
            for(int i=0;i<samples.Count;i++){
                var r=samples[i];if(!Yes(r,"ok"))continue;
                double x=6+i*(chart.ActualWidth-12)/Math.Max(1,samples.Count-1),y=vertical(Number(r,metric));
                line.Points.Add(new Point(x,y));
                if(high>0)stairs.Points.Add(new Point(x,vertical(high)));
                high=Math.Max(high,Number(r,metric));stairs.Points.Add(new Point(x,vertical(high)));
                var dot=new System.Windows.Shapes.Ellipse {Width=7,Height=7,Fill=colours[arms.IndexOf(Value(r,"arm"))%colours.Length],ToolTip=WayName(Value(r,"way"))+" · "+Rates(r)};
                Canvas.SetLeft(dot,x-3.5);Canvas.SetTop(dot,y-3.5);chart.Children.Add(dot);
            }
        }
        // Which colour is which setup: a small key under the lines.
        double keyX=6;foreach(var a in arms){var g3=Rows(speedPlan,"ways").FirstOrDefault(y=>Value(y,"arm")==a);string label=g3==null?a:WayName(Value(g3,"requested"));
            var dotKey=new System.Windows.Shapes.Ellipse {Width=8,Height=8,Fill=colours[arms.IndexOf(a)%colours.Length]};Canvas.SetLeft(dotKey,keyX);Canvas.SetTop(dotKey,2);chart.Children.Add(dotKey);
            var word=T(label,12,"Soft");Canvas.SetLeft(word,keyX+12);Canvas.SetTop(word,-3);chart.Children.Add(word);keyX+=24+label.Length*6.5;}
        AutomationProperties.SetName(chart,String.Format(L("run.chart_summary"),Rate(rows[0],"writing"),rows.Max(r=>Number(r,"writing")),samples.Count));
    }
    // A small gold, silver or bronze medal with its place number, for the three quickest setups.
    FrameworkElement Medal(int place){
        string[] fill={"#D4A017","#A7ADB4","#B87333"};
        var g=new Grid {Width=22,Height=22,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(2,4,2,4)};
        g.Children.Add(new System.Windows.Shapes.Ellipse {Fill=new System.Windows.Media.SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(fill[place-1]))});
        g.Children.Add(new TextBlock {Text=place.ToString(CultureInfo.CurrentCulture),Foreground=System.Windows.Media.Brushes.White,FontWeight=FontWeights.Bold,FontSize=12,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center});
        AutomationProperties.SetName(g,L("run.place_"+place));return g;
    }
    // Read-only live rows have no selection, row indices or automatically generated column peers.
    FrameworkElement LiveTable(string[] heads,double[] shares,IEnumerable<Line> lines){
        var grid=new Grid();
        foreach(double share in shares)grid.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(share,GridUnitType.Star)});
        foreach(var cells in new[]{heads}.Concat(lines.Select(l=>l.Cells))){
            int row=grid.RowDefinitions.Count;
            grid.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
            for(int column=0;column<cells.Length;column++){
                var text=T(cells[column],14,row==0?"Accent":"Text",row==0);
                text.Margin=new Thickness(6,7,6,7);
                Grid.SetRow(text,row);Grid.SetColumn(text,column);grid.Children.Add(text);
            }
        }
        return Frame(grid);
    }
    void SpeedTables(StackPanel tables){
        var lines=new List<Line>();
        foreach(var g in job.Rows.Where(r=>Value(r,"event")=="speed_result").GroupBy(r=>Value(Part(r,"value"),"engine"))){
            var good=g.Where(r=>Yes(r,"ok")).OrderBy(r=>Number(r,"step")).FirstOrDefault();lines.Add(new Line {Cells=new[]{Motor(g.Key),Rate(good,"reading"),Rate(good,"writing"),FirstWord(good),Yes(g.Last(),"ok")?L("say.passed"):Why(Value(g.Last(),"why")),g.Count().ToString()}});
        }
        if(lines.Count>0)tables.Children.Add(LiveTable(new[]{L("col.engine"),L("col.reading"),L("col.writing"),L("col.first_word"),L("col.answers"),L("col.tries")},new[]{1.6,1.3,1.3,1.2,2.3,.8},lines));
        if(speedPlan!=null && Rows(speedPlan,"ways").Count>0){
            tables.Children.Add(Under(L("way.title")));
            tables.Children.Add(LiveTable(new[]{L("col.way"),L("col.state"),L("col.step_time"),L("col.reading"),L("col.writing"),L("col.first_word"),L("col.tries")},new[]{2.6,1.5,1.0,1.2,1.2,1.1,.7},Rows(speedPlan,"ways").Select(w=>{Data now;wayNow.TryGetValue(Value(w,"arm"),out now);return new Line {Cells=new[]{PlainBuild(Value(w,"build"))+" · "+WayName(Value(w,"requested")),Value(livePhase,"arm")==Value(w,"arm") && Value(livePhase,"arm")!=""?L("way.testing"):WayState(now),now==null || Number(now,"best_step")<=0?"–":String.Format(L("report.seconds"),Number(now,"best_step").ToString("0.0",CultureInfo.CurrentCulture)),Rate(now,"reading"),Rate(now,"writing"),FirstWord(now),now==null?"0":Value(now,"tries")}};})));
            var left=Texts(speedPlan,"skipped");if(left.Count>0)tables.Children.Add(T(String.Format(L("way.skipped"),String.Join(" · ",left.Select(WayName))),15,"Soft"));
        }
    }
    // ---- the results: choose where the model ran, and see only the tests of that place, the winner always first ----
    string resultSort="best";
    // Each card has a tile of its own, and so has each card together with the memory. A page never mixes one card with another.
    static string SetupOf(Data r){
        string way=Value(r,"way"),kind=way.Contains(":")?way.Substring(0,way.IndexOf(':')):way;
        return kind=="card" || kind=="card_ram"?way:kind=="cards" || kind=="cpu" || kind=="cards_ram"?kind:"own";
    }
    static List<string> CardsOf(Data r){string way=Value(r,"way");return way.Contains(":")?way.Substring(way.IndexOf(':')+1).Split('+').Where(c=>c!="auto").ToList():new List<string>();}
    DeviceArt.Device Drawable(string id){
        var from=advice ?? pc;var c=Rows(from,"cards").FirstOrDefault(x=>Value(x,"id")==id);
        var gpus=Rows(Part(from,"hardware"),"gpus");var h=c==null?null:gpus.FirstOrDefault(x=>Value(x,"name")==Value(c,"name"));
        return new DeviceArt.Device {Id=id,Name=c==null?id:Value(c,"name"),Vendor=Value(c,"vendor"),Mb=c==null?8192:Number(c,"total"),Integrated=Yes(c,"integrated"),Display=h!=null?Drives(h):!Regex.IsMatch(c==null?id:Value(c,"name"),@"Tesla|Instinct|Data ?Center|\b[AHLB]\d{2,3}\b",RegexOptions.IgnoreCase)};
    } // Without the hardware probe, a card for servers (no screen outputs) is told by its name, so it is drawn as it looks.
    FrameworkElement SetupPicture(string setup,List<Data> rows,double height){
        var ids=rows.SelectMany(CardsOf).Distinct().ToList();
        if(setup=="own" || ids.Count==0 && setup!="cpu"){var sign=T("\u2699",height*.7,"Soft");sign.FontFamily=new System.Windows.Media.FontFamily("Segoe UI Symbol");sign.HorizontalAlignment=HorizontalAlignment.Center;sign.Height=height;return sign;}
        bool memory=setup.Contains("_ram");
        var art=DeviceArt.Picture((setup=="cpu"?new List<string>():ids).Select(Drawable),memory || setup=="cpu",setup=="cpu",L);
        art.Height=height;art.HorizontalAlignment=HorizontalAlignment.Center;return art;
    }
    // Up to three cards are named. A computer with more says only how many.
    string SetupName(string setup){
        int cut=setup.IndexOf(':');if(cut>0){string one=CardName(advice ?? pc,setup.Substring(cut+1));return setup.StartsWith("card_ram")?String.Format(L("setup.ram_one"),one):one;}
        if(setup!="cards" && setup!="cards_ram")return L("setup."+setup);
        var names=Rows(Own,"tries").Where(r=>SetupOf(r)==setup).SelectMany(CardsOf).Distinct().OrderBy(x=>x,StringComparer.Ordinal).Select(c=>CardName(advice ?? pc,c)).ToList();
        string named=names.Count==0?L("setup.cards"):names.Count>3?String.Format(L("setup.cards_many"),names.Count):String.Join(" + ",names);
        return setup=="cards_ram"?String.Format(L("setup.ram_one"),named):named;
    }
    bool ringless;bool everyTest;
    Button Tile(string setup,List<Data> all,bool on){
        var rows=setup=="all"?all:all.Where(r=>SetupOf(r)==setup).ToList();var top=rows.FirstOrDefault(r=>Yes(r,"ok"));
        var st=new StackPanel();
        // All tests are no place, so they get their number and no drawing.
        if(setup=="all"){
            var count=T(rows.Count.ToString(CultureInfo.CurrentCulture),38,on?"Accent":"Text",true);count.HorizontalAlignment=HorizontalAlignment.Center;count.VerticalAlignment=VerticalAlignment.Center;count.Margin=new Thickness(0);st.Children.Add(new Grid {Height=64,Children={count}});
        }else st.Children.Add(SetupPicture(setup,rows,64));
        var name=T(SetupName(setup),15,on?"Accent":"Text",true);name.TextAlignment=TextAlignment.Center;name.Margin=new Thickness(0,8,0,0);st.Children.Add(name);
        string line=Joined(" · ",top==null?"":StepOf(top),setup=="all"?"":String.Format(L("setup.tests"),rows.Count));
        var small=T(line,13,"Soft");small.TextAlignment=TextAlignment.Center;st.Children.Add(small);
        var b=B("",delegate {if(resultKind==setup)return;ringless=System.Windows.Input.InputManager.Current.MostRecentInputDevice is System.Windows.Input.MouseDevice;everyTest=false;resultKind=setup;starring="";Draw();},"Plain","Setup_"+setup.Replace(':','_'),SetupName(setup)+", "+line+(on?", "+L("setup.shown"):""));
        b.Content=st;b.Width=162;b.HorizontalContentAlignment=HorizontalAlignment.Stretch;b.Padding=new Thickness(8,12,8,10);b.Margin=new Thickness(0,0,10,10);b.VerticalContentAlignment=VerticalAlignment.Top;
        // After a mouse click the chosen tile has one frame, not two. The ring comes back for the keyboard.
        if(on && ringless){var ring=b.FocusVisualStyle;b.FocusVisualStyle=null;b.LostKeyboardFocus+=delegate {b.FocusVisualStyle=ring;ringless=false;};}
        if(on){b.BorderThickness=new Thickness(2);b.SetResourceReference(Control.BorderBrushProperty,"Accent");b.SetResourceReference(Control.BackgroundProperty,"Chosen");}
        return b;
    }
    // What is special about one test, without what the page already says.
    string Special(Data r,bool place,bool builds){
        var layout=Part(r,"layout");bool stock=Yes(layout,"stock");
        string where=place || Texts(layout,"split").Count>0?(Texts(layout,"split").Count>0?Where(layout,r):WayName(Value(r,"way"))):"";
        string extra=stock?"":Yes(layout,"zero")?L("results.config_zero"):Extras(layout);
        return Joined(" · ",where,extra==""?(stock && place?"":stock?WayName("stock"):L("configs.usual")):extra,builds?PlainBuild(Value(r,"build")):"",!Yes(r,"ok")?Why(Value(r,"why")):Yes(r,"older")?L("setup.older_short"):Yes(r,"old_check")?L("results.old_check"):"");
    }
    static string StepOf(Data r){return String.Format(L("report.seconds"),Number(r,"step").ToString("0.0",CultureInfo.CurrentCulture));}
    // The first run in the place of this result: only the engine, the model and the place, nothing else set.
    static Data FirstRun(List<Data> all,Data r){
        if(Yes(Part(r,"layout"),"stock"))return r;
        return all.Where(x=>Yes(x,"ok") && Yes(Part(x,"layout"),"zero") && Value(x,"way")==Value(r,"way")).OrderBy(x=>Value(x,"build")!=Value(r,"build")).FirstOrDefault();
    }
    // The gain is said only when both were measured with the same test.
    static string Gained(Data from,Data to){
        if(Yes(from,"older")!=Yes(to,"older"))return L("setup.not_same");
        double times=Number(from,"step")/Math.Max(.01,Number(to,"step"));return times<1.03?L("setup.no_gain"):String.Format(L("run.faster"),times.ToString("0.0#",CultureInfo.CurrentCulture));
    }
    void SpeedResults(){
        Top(L("page.configs_short"),Friendly(model));if(!loaded){Put(T(L("wizard.looking")));return;}if(NeedsLocal())return;
        var allTries=Rows(Own,"tries");if(local)Advise();
        var setups=allTries.GroupBy(SetupOf).OrderBy(g=>g.Key.StartsWith("card:")?0:g.Key=="cards"?1:g.Key.Contains("_ram")?2:g.Key=="cpu"?3:4).ThenBy(g=>g.Where(r=>Yes(r,"ok")).Select(r=>Number(r,"step")).DefaultIfEmpty(9999).First()).Select(g=>g.Key).ToList();
        if(resultKind!="all" && !setups.Contains(resultKind))resultKind="all";
        bool every=resultKind=="all";
        winnerInUse=false;{var best=allTries.FirstOrDefault(r=>Yes(r,"ok"));if(best!=null)Answer(best,allTries);}
        // Every place side by side: its first run with nothing set and the best reached there.
        {var placesAll=allTries.Where(r=>Yes(r,"ok")).GroupBy(r=>Value(r,"way")).Select(g=>g.First()).ToList();
         if(placesAll.Count>1){
            Put(Under(L("res.compare")));
            var firsts=Sheet(new[]{L("col.way"),L("run.col_first"),L("res.best_time"),L("res.col_less")},new[]{4.4,1.3,1.3,2.0},placesAll.Select((r,i)=>{var f0=FirstRun(allTries,r);return new Line {Tag=r,Cells=new[]{WayName(Value(r,"way"))+(i==0?" · "+L("run.fastest_tag"):""),f0==null?"–":StepOf(f0),StepOf(r),f0==null || f0==r?"–":LessTime(Number(r,"step"),Number(f0,"step"))}};}).ToList(),delegate {},delegate {});
            AutomationProperties.SetName(firsts,L("res.compare"));Put(Boxed(firsts));
         }}
        // Every number and every test, for whoever wants them.
        var outerBody=body;var detailBody=new StackPanel();body=detailBody;bool outerFilling=filling;filling=false;
        if(every && speed!=null && Value(speed,"model")==model && Part(speed,"after")!=null){
            if(Yes(speed,"empty"))Put(T(L("say.everything_tried"),16,"Text",true));
            if(Part(speed,"start_point")!=null)SpeedReport();ClimbReport();
            string pages=Yes(speed,"online_read") && Number(speed,"pages")>0?" "+String.Format(L("configs.pages"),Value(speed,"pages")):"";string counted=String.Format(L("configs.counted"),Value(speed,"tried"),Value(speed,"known"))+pages;
            Put(Yes(speed,"moved")?Notice("good",L("configs.moved"),counted):Yes(speed,"quicker")?Notice("info",L("configs.quicker"),L("configs.quicker_help")+" "+counted):Notice("info",L("results.keep_"+(Value(speed,"keep_reason")==""?"none":Value(speed,"keep_reason"))),(Yes(speed,"empty")?L("configs.empty")+" ":"")+counted));
        }
        if(allTries.Count==0)Put(Notice("info",L("say.not_tested"),L("say.find_fastest_help")));
        if(setups.Count>1){
            Put(Under(L("setup.title")));var tiles=new WrapPanel {Margin=new Thickness(0,0,0,8)};
            foreach(var s in new[]{"all"}.Concat(setups))tiles.Children.Add(Tile(s,allTries,s==resultKind));
            Put(tiles);
        }
        var tries=every?allTries:allTries.Where(r=>SetupOf(r)==resultKind).ToList();
        if(tries.Count>0){
            var winner=tries.FirstOrDefault(r=>Yes(r,"ok"));Button use=null;
            // The winner stays first in the usual order. The person can also order by one number.
            var sorted=resultSort=="best"?tries:tries.OrderBy(r=>!Yes(r,"ok")).ThenBy(r=>resultSort=="first_word"?(Number(r,resultSort)>0?Number(r,resultSort):9999):-Number(r,resultSort)).ToList();
            // The list starts short. The chosen test is always in it.
            int shown=everyTest?sorted.Count:Math.Min(sorted.Count,Math.Max(12,sorted.FindIndex(r=>Value(r,"id")==starring)+1));
            var order=Labelled(String.Format(L(every?"setup.list_all":"setup.list"),tries.Count),Pick(new[]{"best","reading","writing","first_word"}.Select(k=>new KeyValuePair<string,string>(k,L("sort."+k))),resultSort,delegate(string v){if(v!=resultSort){resultSort=v;Draw();}}));order.Width=300;order.HorizontalAlignment=HorizontalAlignment.Left;order.Margin=new Thickness(0,14,0,10);Put(order);
            if(!sorted.Any(r=>Value(r,"id")==starring))starring=Value(sorted[0],"id");
            var about=T("",14,"Soft");about.Margin=new Thickness(2,0,0,12);
            Action show=delegate {
                var r=sorted.First(x=>Value(x,"id")==starring);bool fine=Yes(r,"ok");
                // The winner has its own card above. The line of details is for another row that the person chose.
                about.Visibility=winner!=null && Value(r,"id")==Value(winner,"id")?Visibility.Collapsed:Visibility.Visible;
                about.Text=!fine?Joined(" · ",Why(Value(r,"why")),Value(r,"error")==""?"":String.Format(L("eng.failure"),Value(r,"error"))):Joined(" · ",PlainBuild(Value(r,"build")),Special(r,true,false),Value(r,"quality")!=""?String.Format(L("configs.right_ten"),Value(r,"quality")):String.Format(L("configs.right"),Value(r,"right")),L("strain.memory")+": "+Memory(r),String.Format(L("configs.measured"),Math.Max(1,Number(r,"runs")),Value(r,"time")),Yes(r,"older")?L("setup.older"):"",Yes(r,"experimental")?L("arm.not_declared"):"",Yes(r,"session_only")?L("results.keep_session"):"");
                if(use!=null){use.Visibility=winner!=null && Value(r,"id")==Value(winner,"id")?Visibility.Collapsed:Visibility.Visible;use.IsEnabled=fine && !Yes(r,"session_only") && !Yes(r,"star") && job==null;}
            };
            bool builds=tries.Select(r=>Value(r,"build")).Distinct().Count()>1,place=every || tries.Select(r=>Value(r,"way")).Distinct().Count()>1;
            var view=Sheet(new[]{"",L("col.config"),L("col.step_time"),L("col.reading"),L("col.writing")},new[]{.5,4.9,1.1,1.25,1.25},sorted.Take(shown).Select((r,i)=>new Line {Tag=r,Cells=new[]{(i+1).ToString(),(Yes(r,"star")?L("say.current")+" · ":"")+Special(r,place,builds),Yes(r,"ok")?String.Format(L("report.seconds"),Number(r,"step").ToString("0.0",CultureInfo.CurrentCulture)):L("configs.no_time"),Rate(r,"reading"),Rate(r,"writing")}}),
                delegate(Line l){starring=Value((Data)l.Tag,"id");show();},delegate(Line l){if(!Yes((Data)l.Tag,"session_only")){starring=Value((Data)l.Tag,"id");Star();}});
            view.SelectedIndex=sorted.FindIndex(r=>Value(r,"id")==starring);AutomationProperties.SetName(view,L("page.configs_list"));
            use=B(L("btn.star"),Star,"Primary");show();Put(about);Put(Boxed(view));if(shown<sorted.Count)Put(Buttons(B(String.Format(L("setup.show_all"),sorted.Count),delegate {everyTest=true;Draw();},"Plain","ShowAllTests")));Right(B(L("btn.next_tests"),delegate {Go("speed");}));Right(use);
        }else Right(B(L("btn.next_tests"),delegate {Go("speed");},"Primary"));
        // Comparing places and engines belongs to the page of all tests, never to the page of one place.
        if(every)ResultsMore();
        body=outerBody;filling=outerFilling;
        if(detailBody.Children.Count>0){var all=new Expander {Header=T(String.Format(L("res.details"),allTries.Count),16,"Text",true),Content=detailBody,IsExpanded=resultsOpen,Margin=new Thickness(0,12,0,0)};
            all.Expanded+=delegate {resultsOpen=true;};all.Collapsed+=delegate {resultsOpen=false;};AutomationProperties.SetName(all,String.Format(L("res.details"),allTries.Count));Put(all);}
        Left(B(L("wizard.back"),delegate {Back("model");}));if(winnerInUse)Right(B(L("btn.to_skills"),delegate {Go("skills");},"Primary"));else Left(B(L("btn.to_skills"),delegate {Go("skills");}));
    }
    bool resultsOpen;
    static string LessTime(double v,double b){return b<=0 || v<=0?"":Math.Abs(100*(1-v/b))<1?L("run.same_as_first"):v<b?String.Format(L("run.less_time"),(100*(1-v/b)).ToString("0",CultureInfo.CurrentCulture)):String.Format(L("run.times_as_long"),(v/b).ToString("0.0",CultureInfo.CurrentCulture));}
    // The answer a person came for: the fastest setup, how much it saves, and what to do with it.
    bool winnerInUse;
    void Answer(Data winner,List<Data> all){
        var box=new StackPanel();bool used=Yes(winner,"star");winnerInUse=used;
        box.Children.Add(T(L("res.fastest"),15,"Soft",true));
        box.Children.Add(T(String.Format(L("res.per_step"),Number(winner,"step").ToString("0.0",CultureInfo.CurrentCulture)),28,"Text",true));
        var strip=SetupStrip(Part(winner,"layout"),winner);strip.Margin=new Thickness(0,6,0,6);box.Children.Add(strip);
        var bare=FirstRun(all,winner);
        if(bare!=null && bare!=winner && Number(bare,"step")>Number(winner,"step")*1.01)box.Children.Add(T(String.Format(L("res.vs_first"),LessTime(Number(winner,"step"),Number(bare,"step")),StepOf(bare)),15,"Text"));
        var now=all.FirstOrDefault(r=>Yes(r,"star"));
        if(!used && now!=null && Yes(now,"ok") && Number(now,"step")>Number(winner,"step"))
        {box.Children.Add(T(String.Format(L("res.in_use_now"),StepOf(now)),15,"Text",false,0));
            box.Children.Add(T(String.Format(L("res.saves"),String.Format(L("report.seconds"),(Number(now,"step")-Number(winner,"step")).ToString("0.0",CultureInfo.CurrentCulture))),16,"goodText",true,4));}
        var buttons=new WrapPanel {Margin=new Thickness(0,10,0,0)};
        if(used){var done=T(L("res.in_use"),15,"goodText",true);done.Margin=new Thickness(0,0,16,0);done.VerticalAlignment=VerticalAlignment.Center;buttons.Children.Add(done);}
        else if(!Yes(winner,"session_only")){string id=Value(winner,"id");var take=B(L("res.use"),delegate {starring=id;Star();},"Primary","UseWinner");take.Margin=new Thickness(0,0,10,0);take.IsEnabled=job==null;buttons.Children.Add(take);}
        if(local && Value(winner,"way")!="ollama" && Value(winner,"way")!="stock"){var more=B(L("res.improve"),delegate {speedGoal="improve";Go("speed");},"Plain","ImproveWinner");more.IsEnabled=job==null;buttons.Children.Add(more);}
        box.Children.Add(buttons);
        var card=Frame(box,"Page","Accent",18);card.BorderThickness=new Thickness(2);Put(card);
        string reason=WhyPlace(winner,true);{int dot=reason.IndexOf(". ");if(dot>0)reason=reason.Substring(0,dot+1);}
        if(reason!=""){Put(T(L("why.title"),15,"Text",true,2));var r=T(reason,14,"Soft",false,10);r.TextWrapping=TextWrapping.Wrap;Put(r);}
    }
    // What is needed only now and then, folded away.
    void ResultsMore(){
        var more=new StackPanel {Margin=new Thickness(0,8,0,0)};
        var ways=Rows(Own,"ways").Where(w=>Value(w,"way")!="ollama" && Value(w,"way")!="stock" && Value(w,"state")!="refused" && Value(w,"state")!="not_compatible").GroupBy(w=>Value(w,"way")).Select(x=>x.OrderByDescending(w=>Number(w,"tries")).First()).OrderBy(w=>Number(w,"tries")).ToList();
        // Said only on a real gap: the smaller way has under three quarters of the tries of the bigger one, or fewer than 10.
        if(ways.Count>1){
            var least=ways[0];var most_=ways[ways.Count-1];double a=Number(least,"tries"),b=Number(most_,"tries");
            if(b>a && (a<.75*b || a<10))more.Children.Add(Notice("info",L("results.unfair"),String.Format(L("results.unfair_help"),WayName(Value(most_,"way")),Value(most_,"tries"),WayName(Value(least,"way")),Value(least,"tries"))));
        }
        if(local)more.Children.Add(Buttons(B(L("tests.save"),delegate {TestFile(true);},"Plain","TestSave"),B(L("tests.save_all"),delegate {TestFile(true,true);},"Plain","TestSaveAll"),B(L("tests.load"),delegate {TestFile(false);},"Plain","TestLoad")));
        if(local)more.Children.Add(Buttons(B(L("seeds.export"),delegate {
                var d=new Microsoft.Win32.SaveFileDialog {Title=L("seeds.export"),FileName="Yak-speed-"+Short(model),DefaultExt=".json",AddExtension=true,OverwritePrompt=true,Filter=L("seeds.filter").Replace('¦','|')};
                if(d.ShowDialog(window)!=true)return;SeedsFile("--export-seeds \""+d.FileName+"\"");
            },"Plain","SeedsExport"),B(L("seeds.import"),delegate {
                var d=new Microsoft.Win32.OpenFileDialog {Title=L("seeds.import"),CheckFileExists=true,Filter=L("seeds.filter").Replace('¦','|')};
                if(d.ShowDialog(window)!=true)return;SeedsFile("--import-seeds \""+d.FileName+"\"");
            },"Plain","SeedsImport")));
        more.Children.Add(Buttons(B(L("page.manual"),delegate {draft=null;Go("manual.cpu");}),B(L("page.engines"),delegate {Go("engines");})));
        var p=Part(Own,"proof");more.Children.Add(Group(new[]{Entry(L("say.active"),p==null?L("say.active_help"):ProofText(p),"",B(L("proof.go"),delegate {Verify("speed.results");},"Plain","CheckActive"))}));
        Put(new Expander {Header=T(L("setup.more"),15,"Text",true),Content=more,Margin=new Thickness(0,0,0,12)});
    }
    void Star(){
        bool done=false;var row=Rows(Own,"tries").FirstOrDefault(r=>Value(r,"id")==starring);if(!Yes(row,"ok") || Yes(row,"star") || job!=null)return;
        Ask("models.py","--star \""+model+"\" --name "+starring,true,delegate(Data r){if(Value(r,"event")=="star")done=Yes(r,"done");},delegate {
            // The page shows the choice at once; the full list from the worker follows a few seconds later.
            if(done)foreach(var r in Rows(Own,"tries"))r["star"]=r==row;
            if(done)Note("settings_used",Nice(model));speed=null;note=L(done?"configs.starred":"configs.not_starred");Draw();Refresh();});
    }
    // The engine of a result as a small round sign of its own colour and its name, so a person sees at a glance which engine runs what.
    static readonly Dictionary<string,string> EngineColours=new Dictionary<string,string>{{"llama","#2F6FE0"},{"base","#2F6FE0"},{"ik","#1F8A9E"},{"strata","#7A3FD1"},{"kobold","#1E9E6A"},{"lmstudio","#D9822B"},{"ollama","#5F6B7A"},{"lemonade","#C9A400"},{"localmaxxer","#B0306A"}};
    // The round sign alone, beside a line that already names the engine.
    FrameworkElement EngineDot(string kind){var sign=(Border)EngineSign(new Data{{"engine",kind}});var dot=(FrameworkElement)((StackPanel)sign.Child).Children[0];((StackPanel)sign.Child).Children.Clear();dot.SetValue(FrameworkElement.MarginProperty,new Thickness(0,0,10,0));return dot;}
    FrameworkElement WithSign(string kind,FrameworkElement line,bool inGroup=false){var row=new DockPanel();var dot=EngineDot(kind);if(inGroup)dot.Margin=new Thickness(18,0,-6,0);DockPanel.SetDock(dot,Dock.Left);row.Children.Add(dot);row.Children.Add(line);return row;}
    FrameworkElement EngineSign(Data layout){
        string kind=Value(layout,"engine");if(kind=="")kind="base";string name=Configs.Motor(L,layout);
        string colour;if(!EngineColours.TryGetValue(kind,out colour))colour="#5F6B7A";var brush=(System.Windows.Media.SolidColorBrush)new System.Windows.Media.BrushConverter().ConvertFromString(colour);
        var dot=new Border {Width=22,Height=22,CornerRadius=new CornerRadius(11),Background=brush,VerticalAlignment=VerticalAlignment.Center,Child=new TextBlock {Text=name.Length>0?name.Substring(0,1).ToUpperInvariant():"?",Foreground=System.Windows.Media.Brushes.White,FontWeight=FontWeights.Bold,FontSize=12,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center}};
        var row=new StackPanel {Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};row.Children.Add(dot);
        row.Children.Add(new TextBlock {Text=name,Margin=new Thickness(6,0,0,0),FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center});
        var tag=new Border {CornerRadius=new CornerRadius(12),BorderBrush=brush,BorderThickness=new Thickness(1),Padding=new Thickness(3,2,10,2),Child=row,VerticalAlignment=VerticalAlignment.Center};
        AutomationProperties.SetName(tag,String.Format(L("setup.engine_of"),name));return tag;
    }
    // What a model runs on: its engine and small pictures of the cards and the computer memory it uses, then the place in words.
    FrameworkElement SetupStrip(Data layout,Data result){
        var strip=new WrapPanel {Orientation=Orientation.Horizontal};strip.Children.Add(EngineSign(layout));
        var cards=Texts(layout,"cards").Where(c=>c!="").ToList();bool memory=cards.Count==0 || Number(layout,"layers")>0 && Number(layout,"layers")<999 || Number(layout,"experts_out")>0;
        if(!Configs.Whole(Value(layout,"engine")) && Value(layout,"engine")!="ollama"){
            var art=DeviceArt.Picture(cards.Select(Drawable),memory,cards.Count==0,L);
            strip.Children.Add(new Viewbox {Height=34,Stretch=System.Windows.Media.Stretch.Uniform,Margin=new Thickness(12,0,0,0),VerticalAlignment=VerticalAlignment.Center,Child=art});
        }
        strip.Children.Add(new TextBlock {Text=Configs.Place(L,layout,result,id=>CardName(advice ?? pc,id)),Margin=new Thickness(10,0,0,0),VerticalAlignment=VerticalAlignment.Center,TextWrapping=TextWrapping.Wrap,Foreground=(System.Windows.Media.Brush)FindResourceSafe("Soft")});
        return strip;
    }
    static object FindResourceSafe(string key){return Application.Current.TryFindResource(key) ?? System.Windows.Media.Brushes.Gray;}
    string Starred(Data own){
        var all=Rows(own,"tries");var one=all.FirstOrDefault(r=>Yes(r,"star"));if(all.Count==0)return L("configs.none");
        return String.Format(L("configs.count"),all.Count)+(one==null?"":" · ★ "+Rates(one)+", "+Joined(" · ",Where(Part(one,"layout"),one),Configs.Motor(L,Part(one,"layout"))));
    }
    static string Joined(string between,params string[] parts){return String.Join(between,parts.Where(p=>!String.IsNullOrEmpty(p)));}
    string ProofText(Data p){
        var rows=Rows(p,"rows");var motor=rows.FirstOrDefault(r=>Value(r,"key")=="engine");var missed=rows.Where(r=>Value(r,"state")=="no").ToList();
        return motor!=null && Value(motor,"state")=="no"?String.Format(L("proof.other"),Engine(Value(motor,"want"))):missed.Count>0?String.Format(L("proof.ignored"),String.Join(", ",missed.Select(r=>L("proof.key_"+Value(r,"key"))))):String.Format(L("say.match_at"),Value(p,"time"));
    }
    void Verify(string from){Run(new Job {Kind="prove",Title=L("run.verify")},"models.py","--prove \""+model+"\"",delegate {},delegate {Refresh();if(from=="diagnostics"){shownCheck="prove";Go("diagnostics.results");}});}
    // A model that never ran in this engine is measured in it first, therefore this can take a minute.
    void SetEngine(string name,string way,Action then){
        string wrong="stopped";Run(new Job {Kind="engine",Title=String.Format(L("run.engine"),Engine(way))},"models.py","--engine \""+name+"\" --name "+way,delegate(Data r){if(Value(r,"event")=="engine_end")wrong=Yes(r,"saved")?"":Value(r,"wrong");},delegate {if(wrong!=""){note=Why(wrong);Refresh();}else then();});
    }
    List<Data> builds=new List<Data>();
    string buildsFor="",repository="";
    bool loadingBuilds;
    void ReadBuilds(bool refresh=false){
        if(loadingBuilds || job!=null)return;
        loadingBuilds=true;string target=model;
        string source=Regex.IsMatch(repository,@"^[\w.-]+/[\w.-]+$")?" --repository "+repository:"";
        Ask("models.py","--engines \""+model+"\""+(refresh?" --refresh-builds"+source:""),false,delegate(Data data){
            if(Value(data,"event")=="engines" && target==model){builds=Rows(data,"builds");buildsFor=target;}
        },delegate {
            loadingBuilds=false;if(!refresh || page!="engines")return;
            // A check always ends with an answer, also when nothing is new.
            var newer=builds.Where(b=>Yes(b,"installed") && Value(b,"latest")!="" && Value(b,"latest")!=Value(b,"version")).Select(b=>Engine(Value(b,"engine"))+" "+Value(b,"latest")).Distinct().ToList();
            note=buildsFor!=target || !builds.Any(b=>!Yes(b,"installed") && Value(b,"latest")!="")?L("eng.newer_failed"):newer.Count==0?L("eng.newer_none"):String.Format(L("eng.newer_some"),String.Join(", ",newer));
        });
    }
    static string PlainBuild(string id){
        if(String.IsNullOrEmpty(id))return "";
        string kind=id.Split('@')[0];
        string version=Regex.Replace(id.Contains("@")?id.Substring(id.IndexOf('@')+1).Split('/')[0]:"","-[0-9a-fA-F]{12}$","");
        string backend=id.Contains("/")?id.Substring(id.LastIndexOf('/')+1).ToUpperInvariant():"";
        return Joined(" · ",kind=="llama"?L("eng.llama_name"):Engine(kind),version=="local"?L("eng.local_version"):version,backend=="AUTO"?"":backend);
    }
    static string StepText(Data row){
        return Number(row,"step")>0?String.Format(L("run.whole_step"),Seconds(Number(row,"step"))):"";
    }
    string BuildName(Data row){
        return Joined(" · ",Engine(Value(row,"engine")),Value(row,"asset")==""?Value(row,"backend"):Value(row,"asset"),Value(row,"version"));
    }
    string BuildInfo(Data row){
        string why=Value(row,"reason"),latest=Value(row,"latest");
        return Joined(" · ",L("eng.status_"+Value(row,"status")),Yes(row,"installed")?L("eng.installed"):"",
            why!=""?String.Format(L("eng.not_here"),L("eng.not_here_reason_"+why)):Yes(row,"unavailable")?L("layout.engine_no_offer"):!Yes(row,"installed") && !Yes(row,"downloadable")?L("eng.local"):"",
            Number(row,"mb")>0?String.Format(L("eng.size_licence"),Value(row,"mb"),Value(row,"licence")):Value(row,"licence"),
            latest!="" && Yes(row,"installed") && latest!=Value(row,"version")?String.Format(L("eng.newer_found"),latest):"",
            String.Join(" + ",Rows(row,"devices").Select(d=>Value(d,"name"))),Value(row,"error")==""?"":String.Format(L("eng.failure"),Value(row,"error")));
    }
    void GetBuild(Data row,Action next=null){
        string kind=Value(row,"engine"),slug=Value(row,"slug"),repo="";
        if(kind=="ik" || kind=="mistral" || kind=="lemonade"){
            if(!Regex.IsMatch(repository,@"^[\w.-]+/[\w.-]+$")){Say(L("eng.repo_needed"));return;}
            repo=" --repository "+repository;
        }
        string target=model;Data offer=null;
        Ask("models.py","--build-offer "+slug+repo,true,delegate(Data data){if(Value(data,"event")=="build_offer")offer=data;},delegate {
            if(!Yes(offer,"ok")){note=L("layout.engine_no_offer");return;}
            string details=String.Format(L("eng.size_licence"),Value(offer,"mb"),Value(offer,"licence"));
            if(!Sure(String.Format(L("eng.confirm"),Value(offer,"build"),Value(offer,"source"),details,L("eng.status_"+Value(offer,"status"))),L("eng.download")))return;
            Data result=null;
            Run(new Job {Kind="get",Title=L("run.download"),Fetching=Engine(kind)},"models.py","--build-get "+slug+repo+" --token "+Value(offer,"token")+" --name \""+target+"\"",delegate(Data data){if(Value(data,"event")=="build_got")result=data;},delegate {
                armsFor=buildsFor="";note=Yes(result,"ok")?L("say.engine_got"):L("layout.engine_bad_"+(Value(result,"why")==""?"failed":Value(result,"why")));
                ReadBuilds();if(Yes(result,"ok") && next!=null)next();
            });
        });
    }
    // Asked once for each model, so that a failure is not asked again and again.
    string buildsAsked="";
    FrameworkElement BuildRow(Data row,bool sign){
        string name=BuildName(row),id=Value(row,"build"),kind=Value(row,"engine");Button get=null,drop=null,where=null;
        if(Yes(row,"downloadable") && (!Yes(row,"installed") || Value(row,"latest")!="" && Value(row,"latest")!=Value(row,"version")))get=B(L("eng.download"),delegate {GetBuild(row);},"Plain",null,L("eng.download")+" "+name);
        if(kind=="localmaxxer" && Value(row,"reason")=="")get=B(L("eng.local_key"),delegate {
            var bytes=new byte[32];
            using(var rng=System.Security.Cryptography.RandomNumberGenerator.Create())rng.GetBytes(bytes);
            var token=Convert.ToBase64String(bytes);
            Environment.SetEnvironmentVariable("YAK_LOCALMAXXER_KEY",token);
            AskBox.Show(window,L("eng.local_instructions")+Environment.NewLine+token,name);
            armsFor=buildsFor="";ReadBuilds();
        },"Plain");
        else if(Yes(row,"managed"))drop=B(L("btn.drop_engine"),delegate {
            if(Sure(String.Format(L("layout.engine_drop_ask"),name),L("btn.drop_engine")))Ask("models.py","--build-remove \""+id+"\"",true,delegate(Data d){if(!Yes(d,"ok"))note=L("layout.engine_bad_failed");},delegate {armsFor=buildsFor="";ReadBuilds();});
        },"Plain",null,L("btn.drop_engine")+" "+name);
        if(Yes(row,"installed") && (kind=="strata" || kind=="kobold" || kind=="llama"))where=B(L("eng.place"),delegate {PlaceEngine(kind,name);},"Plain",null,L("eng.place")+" "+name);
        // One recommendation at most. Five of them would recommend nothing.
        var first=builds.FirstOrDefault(b=>Yes(b,"recommended") && Yes(b,"installed")) ?? builds.FirstOrDefault(b=>Yes(b,"recommended"));
        var line=Entry(name,BuildInfo(row),row==first?L("advice.recommended"):"",get,drop,where,B(L("eng.read"),delegate {AskBox.Show(window,L("readme."+kind),name);},"Plain",null,L("eng.read")+" "+name));
        return sign?WithSign(kind,line,true):line;
    }
    // Where an engine lies, chosen by the person: its own folder, and for Strata the folder of its prepared copies. Nothing is moved.
    void PlaceEngine(string kind,string name){
        Data now=null;Ask("models.py","--engine-place "+kind,false,delegate(Data d){if(Value(d,"event")=="engine_place")now=d;},delegate {
            var parts=new List<string[]>{new[]{"program",L("eng.place_program"),Value(now,"folder")}};
            if(kind=="strata")parts.Add(new[]{"files",L("eng.place_files"),Value(now,"files")});
            foreach(var part in parts){
                if(AskBox.Show(window,String.Format(L("eng.place_ask"),part[1],part[2]==""?L("eng.place_none"):part[2]),name,MessageBoxButton.YesNo)!=MessageBoxResult.Yes)continue;
                using(var ask=new System.Windows.Forms.FolderBrowserDialog()){ask.Description=part[1];ask.ShowNewFolderButton=false;ask.SelectedPath=part[2];if(ask.ShowDialog()!=System.Windows.Forms.DialogResult.OK)continue;
                    bool ok=false;string what=part[0],picked=ask.SelectedPath.TrimEnd('\\');
                    Ask("models.py","--engine-place "+kind+" --place-what "+what+" --place-folder \""+picked+"\"",true,delegate(Data d){if(Value(d,"event")=="engine_place")ok=Yes(d,"ok");},delegate {note=L(ok?"eng.place_done":"eng.place_bad");armsFor=buildsFor="";ReadBuilds();Draw();});}
            }
        });
    }
    void EnginesPage(){
        Top(L("page.engines"),String.Format(L("page.engines_help"),Nice(model)));if(!loaded){Put(T(L("wizard.looking")));return;}if(NeedsLocal())return;
        Put(T(L("eng.what"),15,"Soft",false,12));if(buildsAsked!=model){buildsAsked=model;ReadBuilds();}
        var kept=Part(Part(Own,"layout"),"profiles") ?? new Data();string now=ChosenWay(Own);var rows=new List<FrameworkElement>();var entries=new List<string[]>();
        Func<string,bool> there=delegate(string k){return k=="" || motors.Any(m=>Value(m,"name")==k && Yes(m,"installed"));};
        foreach(var name in kept.Keys){var kind=Value(Part(Part(kept,name),"layout"),"engine");if(there(kind))entries.Add(new[]{name,kind});}
        // Of the ways that nobody typed or chose only the quickest of each engine is shown, so that one engine is one row.
        entries=entries.GroupBy(e=>e[1]).SelectMany(g=>{var keep=g.Where(e=>e[0]==now || e[0]=="own").ToList();if(keep.Count==0)keep.Add(g.OrderBy(e=>Number(Part(Part(kept,e[0]),"result"),"step")).First());return keep;}).OrderByDescending(e=>e[0]==now).ToList();
        var known=builds.Where(b=>buildsFor==model).ToList();
        Func<Data,bool> odd=b=>!Yes(b,"installed") && (Value(b,"reason")!="" || Yes(b,"unavailable") || Value(b,"status")=="experimental" || Value(b,"status")=="unofficial");
        Func<string,List<Data>> versions=k=>known.Where(b=>Value(b,"engine")==(k==""?"base":k) && !odd(b)).OrderByDescending(b=>Yes(b,"installed")).ToList();
        // What belongs to an engine opens right under it.
        Func<string,string,string,string,string,Button,Action<StackPanel>,FrameworkElement> unfold=delegate(string key,string kind,string head,string text,string badge,Button use,Action<StackPanel> fill){
            bool open=moreFor==key;string says=L(open?"eng.less":"eng.more");
            var line=WithSign(kind,Entry(head,text,badge,use,B(says,delegate {moreFor=open?"":key;Draw();},"Plain","EngineMore_"+key,says+", "+head)),true);if(!open)return line;
            var all=new StackPanel();all.Children.Add(line);var inside=new StackPanel {Margin=new Thickness(52,0,18,12)};fill(inside);all.Children.Add(inside);return all;
        };
        Action<StackPanel,string> builtOf=delegate(StackPanel box,string kind){var own=versions(kind);if(own.Count>0)box.Children.Add(Group(own.Select(b=>BuildRow(b,false)).ToList()));else if(loadingBuilds)box.Children.Add(T(L("wizard.looking"),14,"Soft"));};
        Func<string,Button> dropOf=delegate(string kind){return kind=="" || known.Any(b=>Value(b,"engine")==kind && Yes(b,"managed"))?null:B(L("btn.drop_engine"),delegate {if(Sure(String.Format(L("layout.engine_drop_ask"),Motor(kind)),L("btn.drop_engine")))Ask("models.py","--engine-remove "+kind,true,delegate {},delegate {moreFor="";Refresh();});},"Plain",null,L("btn.drop_engine")+" "+Engine(kind));};
        foreach(var one in entries){
            string way=one[0],kind=one[1];var p=Part(kept,way);var r=Part(p,"result");string says=Engine(kind)+(way=="own"?" · "+L("layout.own"):"");
            rows.Add(unfold(way,kind,says,!Yes(r,"ok")?Why(Value(r,"why")):Number(r,"step")>0?String.Format(L("res.per_step"),Number(r,"step").ToString("0.0",CultureInfo.CurrentCulture)):Rates(r),way==now?L("say.current"):"",
                way==now?null:B(L("btn.use"),delegate {Ask("models.py","--choose \""+model+"\" --name "+way,true,delegate {},delegate {speed=null;note=L("layout.engine_set");Refresh();});},"Plain",null,L("btn.use")+" "+says),delegate(StackPanel box){
                    box.Children.Add(T(L("layout.about_"+(kind==""?"base":kind)),15,"Soft",false,6));box.Children.Add(T(Joined(" · ",Yes(r,"ok")?Rates(r):"",Where(Part(p,"layout"),r)),15,"Text",false,10));builtOf(box,kind);
                    box.Children.Add(Buttons(B(L("btn.export"),delegate {Export(way);},"Plain",null,L("btn.export")+" "+says),B(L("btn.compare_file"),OpenShared),B(L("btn.forget"),delegate {if(Sure(String.Format(L("ask.forget"),Motor(kind),Nice(model)),L("btn.forget")))Ask("models.py","--forget \""+model+"\" --name "+way,true,delegate {},delegate {moreFor="";speed=null;Refresh();});},"Plain",null,L("btn.forget")+" "+says),dropOf(kind)));
                }));
        }
        rows.Insert(now==""?0:rows.Count,unfold("ollama","ollama",L("layout.ollama"),L("say.ollama_help"),now==""?L("say.current"):"",now==""?null:B(L("btn.use"),delegate {SetEngine(model,"ollama",delegate {speed=null;note=L("layout.engine_set");Refresh();});},"Plain",null,L("btn.use")+" "+L("layout.ollama")),delegate(StackPanel box){box.Children.Add(T(L("eng.note_ollama"),15,"Soft",false,10));builtOf(box,"ollama");}));
        var others=new List<FrameworkElement>();
        foreach(var name in new[]{""}.Concat(motors.Select(m=>Value(m,"name"))).Where(k=>entries.All(e=>e[1]!=k))){
            string kind=name;bool here=there(kind);var m=motors.FirstOrDefault(x=>Value(x,"name")==kind);string says=Engine(kind),about=L("layout.about_"+(kind==""?"base":kind));
            (here?rows:others).Add(unfold("?"+kind,kind,says,here?L("eng.untested"):about+" "+String.Format(L("layout.engine_size"),Value(m,"about_mb")),"",here?B(L("btn.use"),delegate {SetEngine(model,kind==""?"base":kind,delegate {speed=null;note=L("layout.engine_set");Refresh();});},"Plain",null,L("btn.use")+" "+says):B(L("layout.engine_get"),delegate {GetEngine(kind);},"Plain",null,L("layout.engine_get")+" "+says),delegate(StackPanel box){
                if(here)box.Children.Add(T(about,15,"Soft",false,10));builtOf(box,kind);if(here && kind!="")box.Children.Add(Buttons(dropOf(kind)));
            }));
        }
        Put(Group(rows));
        // Engines that this list does not name yet, and versions that are no ordinary choice, wait folded.
        var named=new HashSet<string>(motors.Select(m=>Value(m,"name")).Concat(new[]{"base","ollama"}));
        others.AddRange(known.Where(b=>!named.Contains(Value(b,"engine")) && !odd(b)).Select(b=>BuildRow(b,true)));
        if(others.Count>0)Put(Fold(L("eng.others")+" ("+others.Count+")","eng.others",Group(others)));
        var strange=known.Where(odd).Select(b=>BuildRow(b,true)).ToList();if(strange.Count>0)Put(Fold(L("eng.odd")+" ("+strange.Count+")","eng.odd",Group(strange)));
        if(loadingBuilds)Put(T(L("wizard.looking"),15,"Soft"));
        var advanced=new StackPanel {Margin=new Thickness(0,10,0,0)};var repo=Edit(repository,false,L("eng.repo"));AutomationProperties.SetName(repo,L("eng.repo"));repo.TextChanged+=delegate {repository=repo.Text.Trim();};
        var newer=B(L("eng.check_newer"),delegate {ReadBuilds(true);Say(L("eng.checking"));},"Plain","CheckNewer");newer.IsEnabled=!loadingBuilds;
        advanced.Children.Add(Labelled(L("eng.repo"),repo));advanced.Children.Add(Buttons(newer,B(L("page.manual"),delegate {draft=null;Go("manual.cpu");},"Plain","OpenManual")));Put(Fold(L("eng.advanced"),"eng.advanced",advanced));
        Left(B(L("wizard.back"),delegate {Back("speed");}));
    }
    void GetEngine(string kind){
        Data offer=null;Ask("models.py","--engine-offer "+kind,true,delegate(Data r){if(Value(r,"event")=="engine_offer")offer=r;},delegate {
            if(!Yes(offer,"ok")){note=L("layout.engine_no_offer");return;}
            if(!Sure(String.Format(L("layout.engine_ask"),Engine(kind)+" "+Value(offer,"version"),Value(offer,"mb"),Value(offer,"source"),Value(offer,"licence"),Value(offer,"folder"),Value(offer,"free_gb")),L("layout.engine")))return;
            string why="failed";Run(new Job {Kind="get",Title=L("run.download"),Fetching=Engine(kind)},"models.py","--engine-get "+kind,delegate(Data r){if(Value(r,"event")=="engine_got")why=Yes(r,"ok")?"":Value(r,"why");},delegate {note=L(why==""?"say.engine_got":"layout.engine_bad_"+why);Refresh();});
        });
    }
    void Export(string way){
        var ask=new Microsoft.Win32.SaveFileDialog {FileName=Regex.Replace(Short(model),@"[^\w.-]","-")+".yak-profile.json",Filter=L("layout.share_kind")+"|*.json"};if(ask.ShowDialog(window)!=true)return;string told=L("layout.share_failed");
        Ask("models.py","--share \""+model+"\" --name "+way+" --file \""+ask.FileName+"\"",true,delegate(Data r){if(Value(r,"event")=="share_end")told=L(Yes(r,"done")?"layout.shared":"layout.share_failed");},delegate {note=told;});
    }
    void OpenShared(){
        var ask=new Microsoft.Win32.OpenFileDialog {Filter=L("layout.share_kind")+"|*.json"};if(ask.ShowDialog(window)!=true)return;string told=L("others.wrong");
        Ask("models.py","--take \""+ask.FileName+"\"",true,delegate(Data r){if(Value(r,"event")=="take_end")told=!Yes(r,"done")?L("others.wrong"):String.Format(L(Yes(r,"installed")?"others.taken":"others.not_here"),Value(r,"model"));},delegate {if(told!=L("others.wrong"))Go("diagnostics.results");note=told;Refresh();});
    }
    // Both pages of exact values share one draft. It is stored only after the model worked with it.
    Dictionary<string,string> draft;
    static readonly string[] NumbersCpu={"context","batch","threads","threads_batch","temperature","keep"},NumbersCards={"layers","shares","experts_out","cache","ahead"};
    static readonly string[][] Picks={new[]{"guess","ngram-mod","ngram-simple","ngram-map-k","ngram-cache"},new[]{"prio","1","2"},new[]{"flash","on","off"},new[]{"way","row"},new[]{"pack","q8_0","q4_0"},new[]{"guesser","built","beside","beside2"}};
    void ManualPage(){
        Top(L("page.manual"),L("page.manual_help"));TabRow("manual.cpu","manual.cards");if(NeedsLocal())return;
        if(draft==null){
            draft=new Dictionary<string,string>();var start=Part(Way(Own),"layout");foreach(var k in NumbersCpu.Concat(NumbersCards))draft[k]=Value(start,k);foreach(var p in Picks)draft[p[0]]=p.Contains(Value(start,p[0]))?Value(start,p[0]):"";foreach(var k in new[]{"talk","lock"})draft[k]=Value(start,k)==""?"":"1";
            // The shares are always shown in the order of the cards of this computer, whatever order the layout has.
            var order=Texts(start,"cards").ToList();var parts=Texts(start,"split").ToList();draft["shares"]=parts.Count<2 || parts.Count!=order.Count?"":String.Join("/",Rows(pc,"cards").Select(c=>order.IndexOf(Value(c,"id"))).Select(i=>i<0?"0":parts[i]));
            draft["last"]=parts.Count>1 && order.Count>0?order.Last():"";draft["eyes"]=Value(start,"eyes");
            if(draft["layers"]=="999")draft["layers"]="";draft["temperature"]=Value(Part(Own,"settings"),"temperature");draft["draft"]=Value(start,"draft");
        }
        bool first=page=="manual.cpu";var fields=new Fields {Margin=new Thickness(0,0,0,12)};
        foreach(var one in first?NumbersCpu:NumbersCards){string k=one;var box=Edit(draft[k],false,L("say.automatic"));AutomationProperties.SetAutomationId(box,"Manual_"+k);AutomationProperties.SetHelpText(box,L("say.auto_blank"));box.TextChanged+=delegate {draft[k]=box.Text;};fields.Children.Add(Labelled(L("manual."+k),box));}
        foreach(var one in Picks.Where(p=>first==(p[0]=="guess" || p[0]=="prio"))){
            var p=one;var entries=new[]{new KeyValuePair<string,string>("",L("say.automatic"))}.Concat(p.Skip(1).Select(v=>new KeyValuePair<string,string>(v,p[0]=="guess"?v:L("layout."+p[0]+"_"+v))));fields.Children.Add(Labelled(L("manual."+p[0]),Pick(entries,draft[p[0]],delegate(string v){draft[p[0]]=v;})));
        }
        if(!first)foreach(var one in new[]{"draft","last","eyes"}){string k=one;fields.Children.Add(Labelled(L("manual."+k),Pick(new[]{new KeyValuePair<string,string>("",L("say.automatic"))}.Concat(Rows(pc,"cards").Select(c=>new KeyValuePair<string,string>(Value(c,"id"),PlainCard(Value(c,"name"))))),draft[k],delegate(string v){draft[k]=v;})));}
        Put(fields);if(!first){foreach(var one in new[]{"talk","lock"}){string k=one;Put(Mark(L("manual."+k),draft[k]=="1",delegate(bool on){draft[k]=on?"1":"";}));}Put(T(L("say.card_order")+" "+String.Join(", ",Rows(pc,"cards").Select(c=>PlainCard(Value(c,"name")))),15,"Soft"));}
        Left(B(L("btn.cancel"),delegate {draft=null;Back("engines");}));Right(B(L("layout.hand_go"),MeasureDraft,"Primary"));
    }
    void MeasureDraft(){
        double heat=0;var hot=draft["temperature"].Trim().Replace(',','.');if(hot!="" && (!Double.TryParse(hot,NumberStyles.Float,CultureInfo.InvariantCulture,out heat) || heat<0 || heat>1)){Say(String.Format(L("wizard.hand_wrong"),L("manual.temperature")));FocusOn("TextBox|Manual_temperature");return;}
        var typed=String.Join(",",draft.Where(d=>d.Key!="temperature").Select(d=>d.Key+"="+Regex.Replace(d.Value.Trim(),@"[^A-Za-z0-9_./-]","")));Data end=null;
        Run(new Job {Kind="layout",Title=L("run.measure")},"models.py","--layout \""+model+"\" --values \""+typed+"\"",delegate(Data r){if(Value(r,"event")=="layout_end")end=r;},delegate {
            var wrong=Value(end,"wrong");
            if(Yes(end,"saved")){
                var after=Part(end,"after");speed=null;draft=null;Action done=delegate {Refresh();Back("engines");note=L("layout.hand_saved")+" "+Rates(after);};
                if(hot==Value(Part(Own,"settings"),"temperature"))done();else Ask("models.py","--set \""+model+"\" --values \"temperature="+hot+"\"",true,delegate {},done);
            }else if(draft.ContainsKey(wrong)){Turn(NumbersCpu.Contains(wrong)?"manual.cpu":"manual.cards");note=String.Format(L("wizard.hand_wrong"),L("manual."+wrong));FocusOn("TextBox|Manual_"+wrong);}
            else {failed=end ?? new Data();Turn("manual.failed");}
        });
    }
    void ManualFailed(){
        Top(L("page.manual_failed"),With());var why=Value(failed,"wrong");var says=Why(why);Put(Notice("bad",Char.ToUpper(says[0])+says.Substring(1),L("say.previous_kept")+(why=="no_room"?" "+L("say.less_context"):"")));
        if(draft!=null && draft["context"].Trim()!=""){var last=Value(Part(Way(Own),"layout"),"context");Put(Group(new[]{Entry(L("manual.context"),String.Format(L("say.requested"),draft["context"])+(last==""?"":" · "+String.Format(L("say.last_good"),last)),"",B(L("btn.edit_value"),delegate {Turn("manual.cpu");FocusOn("TextBox|Manual_context");}))}));}
        else Put(Buttons(B(L("btn.edit_value"),delegate {Turn("manual.cpu");})));
        Put(Buttons(B(L("btn.activity"),delegate {Go("activity");})));Left(B(L("btn.cancel"),delegate {draft=null;Turn("engines");}));Right(B(L("btn.retry_auto"),delegate {if(draft==null)draft=new Dictionary<string,string>();foreach(var k in draft.Keys.ToList())draft[k]="";if(draft.Count==0){Turn("manual.cpu");return;}draft["temperature"]=Value(Part(Own,"settings"),"temperature");MeasureDraft();},"Primary"));
    }

    // ---- checks of one part ----
    string shownCheck="";Data divided;
    void DiagnosticsPage(){
        Top(L("nav.diagnostics"),L("page.diagnostics_help"));if(!loaded){Put(T(L("wizard.looking")));return;}
        var clicks=Entry(L("page.clicks"),L("page.clicks_help"),"",B(L("btn.open"),delegate {Go("clicks.buttons");},"Plain","OpenClicks",L("btn.open")+", "+L("page.clicks")));
        if(!local){Put(Notice("info",L("say.no_speed"),L("say.no_diagnostics_help")));Put(Group(new[]{clicks}));Right(B(L("btn.local"),delegate {Go("model");},"Primary"));return;}
        bool sees=Yes(Own,"sees");Put(Group(new[]{
            Entry(L("diag.prove"),L("diag.prove_help"),"",B(L("btn.verify"),delegate {Verify("diagnostics");})),Entry(L("diag.strain"),L("diag.strain_help"),"",B(L("btn.load"),Strain)),
            Entry(L("diag.see"),sees?L("diag.see_help"):L("see.blind"),"",sees?B(L("btn.sight"),See):null),sees?Entry(L("diag.clear"),L("diag.clear_help"),"",B(L("btn.clear"),Clear)):null,Entry(L("diag.places"),L("diag.places_help"),"",B(L("btn.hardware"),Places)),
            Entry(L("diag.others"),L("diag.others_help"),"",B(L("btn.open_file"),OpenShared)),clicks}.Where(x=>x!=null)));
        Left(B(L("wizard.back"),delegate {Back("speed");}));Right(B(L("btn.last_results"),delegate {Go("diagnostics.results");}),B(L("page.engines"),delegate {Go("engines");}));
    }
    void Strain(){string why="";Run(new Job {Kind="strain",Title=L("run.load")},"models.py","--strain \""+model+"\"",delegate(Data r){if(Value(r,"event")=="strain_end" && !Yes(r,"ok"))why=Value(r,"why");},delegate {shownCheck="strain";Go("diagnostics.results");if(why!="")note=Why(why);Refresh();});}
    void See(){Run(new Job {Kind="see",Title=L("run.sight")},"models.py","--see \""+model+"\"",delegate {},delegate {shownCheck="see";Go("diagnostics.results");Refresh();});}
    void Clear(){string end="say.clear_same";Run(new Job {Kind="see",Title=L("run.clear")},"models.py","--clear \""+model+"\"",delegate(Data r){if(Value(r,"event")=="clear_end")end=!Yes(r,"done")?"say.clear_none":Yes(r,"changed") || Value(r,"places")!=""?"say.clear_done":"say.clear_same";},delegate {shownCheck="see";Go("diagnostics.details");note=L(end);Refresh();});}
    void Places(){Run(new Job {Kind="places",Title=L("run.hardware")},"models.py","--places \""+model+"\"",delegate(Data r){if(Value(r,"event")=="places_end")divided=r;},delegate {shownCheck="places";Go("diagnostics.results");if(Value(divided,"ended")=="engine")note=Why("engine");});}
    void DiagnosticResults(){
        Top(L("page.diag_results"),With());if(!loaded){Put(T(L("wizard.looking")));return;}
        Func<string,string> untested=k=>L(rereading && shownCheck==k?"say.reading_result":"say.not_tested");var p=Part(Own,"proof");if(p!=null){bool fine=Rows(p,"rows").All(r=>Value(r,"state")!="no");Put(Notice(fine?"good":"bad",L(fine?"say.match":"say.no_match"),ProofText(p)));}
        var lines=new List<Line>();Action<string,string,string,string> row=delegate(string key,string head,string result,string more){lines.Add(new Line {Cells=new[]{head,result,more},Tag=key});};
        row("prove",L("diag.prove"),p==null?untested("prove"):L(Rows(p,"rows").All(r=>Value(r,"state")!="no")?"say.match":"say.no_match"),Value(p,"time"));
        var s=Part(Own,"strain");row("strain",L("diag.strain"),s==null?untested("strain"):String.Format(L("say.tokens"),Count(Number(s,"good"))),s==null?"":L("strain.ended_"+Value(s,"ended"))+" "+Value(s,"time"));
        var e=Part(Own,"sight");row("see",L("diag.see"),e==null?Yes(Own,"sees")?untested("see"):L("say.blind"):Value(e,"score")+" / 100",e==null?"":L("see."+Letters(e))+" "+Value(e,"time"));
        if(Value(divided,"model")!=model)row("places",L("diag.places"),untested("places"),"");
        else foreach(var r in Rows(divided,"rows").OrderBy(r=>Yes(r,"ok")?Number(r,"step"):9999))row("places",Where(Part(r,"layout"),r),Yes(r,"ok")?Rates(r):Why(Value(r,"why")),Yes(r,"ok")?L("say.passed"):"");
        foreach(var far in Rows(Own,"shared")){var pcs=Part(far,"computer");row("others",L("diag.others")+": "+Machine(pcs),Rates(Part(far,"result")),Against(Number(Part(far,"result"),"step"),Machine(pcs)));}
        var view=Sheet(new[]{L("col.check"),L("col.result"),L("col.details")},new[]{2.2,1.3,2.7},lines,delegate(Line l){shownCheck=(string)l.Tag;},delegate(Line l){shownCheck=(string)l.Tag;Go("diagnostics.details");});view.SelectedIndex=Math.Max(0,lines.FindIndex(l=>(string)l.Tag==shownCheck));Put(Boxed(view));
        Put(Buttons(B(L("btn.details"),delegate {Go("diagnostics.details");})));Left(B(L("btn.to_diagnostics"),delegate {Go("diagnostics");}));
        Right(B(L("btn.run_check"),delegate {if(shownCheck=="strain")Strain();else if(shownCheck=="see"){if(Yes(Own,"sees"))See();else Say(L("see.blind"));}else if(shownCheck=="places")Places();else if(shownCheck=="others")OpenShared();else Verify("diagnostics");},"Primary"));
    }
    static string Letters(Data e){return Value(e,"smallest")=="0"?"no_letters":Number(e,"smallest")<=10?"letters_tiny":Number(e,"smallest")<=13?"letters_menu":"letters_large";}
    static string Machine(Data far){var cards=Rows(far,"cards").Select(c=>PlainCard(Value(c,"name"))).ToList();return cards.Count==0?Value(far,"processor"):String.Join(" + ",cards);}
    string Against(double step,string who){double here=Number(Part(Way(Own),"result"),"step");return here<=0?"":String.Format(L(Math.Abs(here-step)<.5?"others.same":step<here?"others.quicker":"others.slower"),who,Math.Max(1,Math.Round(Math.Abs(here-step))));}
    void DiagnosticDetails(){
        string key=shownCheck==""?"prove":shownCheck;Top(L("diag."+key),With());var lines=new List<string[]>();string[] heads=null;double[] shares=null;
        Func<Data,string,string> plain=delegate(Data r,string k){var parts=Raw(r,k) is string || !(Raw(r,k) is System.Collections.IEnumerable)?new List<string>{Value(r,k)}:Texts(r,k);return String.Join(" + ",parts.Select(w=>Value(r,"key")=="cards"?CardName(pc,w):Value(r,"key")=="engine"?Engine(w=="base"?"":w):Value(r,"key")=="layers" && w=="999"?L("say.all"):w));};
        if(key=="prove"){heads=new[]{L("studio2.setting"),L("col.saved"),L("col.engine_says"),L("col.result")};shares=new[]{1.6,1.4,1.4,1.4};foreach(var r in Rows(Part(Own,"proof"),"rows"))lines.Add(new[]{L("proof.key_"+Value(r,"key")),plain(r,"want"),plain(r,"seen"),L(Value(r,"state")=="yes"?"say.matches":Value(r,"state")=="no"?"say.differs":"proof.told")});}
        else if(key=="strain"){heads=new[]{L("col.text"),L("col.wait"),L("col.input"),L("col.output"),L("col.result")};shares=new[]{1.2,1,1.4,1.4,1};foreach(var r in Rows(Part(Own,"strain"),"rows"))lines.Add(new[]{String.Format(L("say.tokens"),Count(Number(r,"tokens"))),Seconds(Number(r,"wait")),Value(r,"reading"),Value(r,"writing"),L(Value(r,"right")=="2"?"say.passed":"say.failed")});}
        else if(key=="see"){var e=Part(Own,"sight");if(e!=null){heads=new[]{L("col.measure"),L("col.result")};shares=new[]{1.0,2};lines.Add(new[]{L("col.score"),String.Format(L("see.score"),Value(e,"score"),Value(e,"passed"),Value(e,"tests"),Value(e,"seconds"))});lines.Add(new[]{L("col.letters"),L("see."+Letters(e))});if(Value(e,"points")!="")lines.Add(new[]{L("col.buttons"),L("see.points_"+Value(e,"points"))});
            foreach(var r in Rows(e,"sharp").Where(x=>Yes(x,"ok")).OrderByDescending(x=>Number(x,"right")))lines.Add(new[]{Value(Part(r,"way"),"see_min")==""?L("clear.usual"):String.Format(L("clear.at_least"),Value(Part(r,"way"),"see_min")),String.Format(L("clear.found"),Value(r,"sight"),Value(r,"grid"),Value(r,"pixels"),Value(r,"seconds"))+(Yes(r,"slow")?" "+L("clear.slow"):"")});}}
        else if(key=="places"){heads=new[]{L("col.place"),L("col.first_word"),L("col.reading"),L("col.writing")};shares=new[]{2.6,1,1.2,1.2};foreach(var r in Rows(Value(divided,"model")==model?divided:null,"rows"))lines.Add(new[]{Where(Part(r,"layout"),r),Yes(r,"ok")?FirstWord(r):Why(Value(r,"why")),Value(r,"reading"),Value(r,"writing")});}
        else {heads=new[]{L("col.computer"),L("col.place"),L("col.overall")};shares=new[]{1.6,2,1};var now=Way(Own);if(now!=null)lines.Add(new[]{L("others.mine"),Where(Part(now,"layout"),null),Rates(Part(now,"result"))});foreach(var far in Rows(Own,"shared"))lines.Add(new[]{Machine(Part(far,"computer")),Extras(Part(far,"layout")),Rates(Part(far,"result"))});}
        if(lines.Count==0)Put(T(L("say.not_tested")));else Put(Boxed(Sheet(heads,shares,lines.Select(c=>new Line {Cells=c}))));Left(B(L("wizard.back"),delegate {Back("diagnostics.results");}));
    }

    // ---- 3 skills ----
    void SkillsPage(){
        Top(L("page.skills"),String.Format(L("page.skills_help"),Nice(model)));Put(T(L("skills.why"),16,"Text",false,14));Action<string> choose=delegate(string v){check=v;Draw();};
        Put(Group(new FrameworkElement[]{Choice("check",L("check.short"),L("check.short_help"),"",check=="short",delegate {choose("short");}),Choice("check",L("check.full"),L("check.full_help"),"",check=="full",delegate {choose("full");}),
            Choice("check",L("check.custom"),L("check.custom_help"),"",check=="custom",delegate {choose("custom");})}));
        bool none=check=="custom" && areas.Count==0;
        if(check=="custom"){var row=new StackPanel {Orientation=Orientation.Horizontal,Margin=new Thickness(0,0,0,12)};row.Children.Add(B(L("btn.choose_skills"),delegate {Go("skills.choose");}));var count=T(none?L("check.none"):String.Format(L("check.custom_count"),areas.Count),15,none?"Danger":"Text");count.VerticalAlignment=VerticalAlignment.Center;count.Margin=new Thickness(12,0,0,0);row.Children.Add(count);Put(row);}
        Put(Notice("warn",L("say.give_control"),L("say.give_control_help")));if(!local)Put(T(L("wizard.check_cost"),15,"Soft",false,12));
        var start=B(L("btn.start_test"),StartTest,"Primary");start.IsEnabled=!none;
        Left(B(L("wizard.back"),delegate {Back(local?"speed":"model");}));if(Tested)Right(B(L("btn.last_results"),delegate {Go("skills.results");}));Right(B(L("btn.skip_test"),delegate {Go("improve");}),start);
        Put(Group(new[]{Entry(L("btn.real_aim"),L("aim.what"),"",B(L("aim.start"),StartAiming))}));
    }
    void ChooseSkills(){
        Top(L("page.choose_skills"),L("page.choose_skills_help"));Put(Buttons(B(L("btn.all"),delegate {foreach(var a in areaNames)areas.Add(a);Draw();}),B(L("btn.none"),delegate {areas.Clear();Draw();})));
        var grid=new Fields {Down=2,Margin=new Thickness(0,0,0,12)};foreach(var one in areaNames){string a=one;grid.Children.Add(Mark(AreaName(a),areas.Contains(a),delegate(bool on){if(on)areas.Add(a);else areas.Remove(a);Draw();}));}Put(grid);
        if(areas.Contains("real programs") || areas.Contains("Windows work"))Put(Notice("info",L("say.real_programs"),L("say.real_programs_help")));
        var use=B(areas.Count==0?L("exam.choose"):String.Format(L("btn.use_skills"),areas.Count),delegate {check="custom";Turn("skills");},"Primary","UseSkills");use.IsEnabled=areas.Count>0;Left(B(L("btn.cancel"),delegate {Back("skills");}));Right(use);
    }
    void StartTest(){
        if(check=="custom" && areas.Count==0){Say(L("exam.choose"));return;}
        bool cut=false,any=false,lost=false;Action<Data> seen=delegate(Data r){ReadMap(r);if(Value(r,"event")=="result")any=true;if(Value(r,"event")=="end"){cut=Yes(r,"stopped");lost=Yes(r,"unreached");}};
        // The first test of a model has its results before the list of results was read again.
        Action ended=delegate {mapComing=any;Turn(any || Tested && !lost?"skills.results":"skills");if(lost)note=L("ended.unreached");else if(cut)note=L("say.partly");Ask("studio.py","--map",false,ReadMap,delegate {mapComing=false;});Refresh();};var one=new Job {Kind="skills",Page="skills.run",Title=L("run.skills")};
        if(check=="custom")Run(one,"exam.py","--areas \""+String.Join(",",areaNames.Where(areas.Contains))+"\"",seen,ended);else Run(one,"studio.py","--examine"+(check=="short"?" --quick":""),seen,ended);
    }
    // How often the model is right about a real Windows program, which the practice screens cannot say. Windows gives the truth itself.
    List<Data> aimingRows=new List<Data>();Data aimingEnd;
    void StartAiming(){
        var fresh=new List<Data>();Data[] ending={null};
        if(Run(new Job {Kind="aiming",Page="aiming.run",Title=L("run.real_aim")},"exam.py","--real",
            delegate(Data r){if(Value(r,"event")=="real_app")fresh.Add(r);if(Value(r,"event")=="real")ending[0]=r;},
            delegate {aimingRows=fresh;aimingEnd=ending[0];Turn("aiming.run");})){aimingRows=fresh;aimingEnd=null;}
    }
    void AimingRun(){
        Top(L("page.aiming_run"),L("say.hands_off"));
        var rows=aimingRows.Where(r=>Value(r,"event")=="real_app").ToList();
        if(job!=null)RunningCard(job.Detail!=""?job.Detail:L(rows.Count==0?"wizard.starting":"aim.next"),"");
        if(rows.Count>0)Put(Boxed(Sheet(new[]{L("col.program"),L("col.found"),L("col.not_there")},new[]{1.4,1.0,1.2},
            rows.Select(r=>new Line {Cells=new[]{Value(r,"title")==""?Value(r,"app"):Value(r,"title"),
                Value(r,"of")=="0"?"-":Value(r,"present")+" / "+Value(r,"of"),
                Value(r,"of_absent")=="0"?"-":Value(r,"absent")+" / "+Value(r,"of_absent")}}))));
        if(aimingEnd!=null)Put(Notice(Number(aimingEnd,"of")>0 && Number(aimingEnd,"present")*2>=Number(aimingEnd,"of")?"good":"warn",
            String.Format(L("say.aiming_done"),Value(aimingEnd,"present"),Value(aimingEnd,"of"),Value(aimingEnd,"of_absent"),Value(aimingEnd,"absent")),L("say.aiming_help")));
        if(job==null){Left(B(L("wizard.back"),delegate {Turn("skills");}));Right(B(L("btn.run_test"),StartAiming,"Primary"));}
    }
    static string TaskResult(Data r){
        if(Yes(r,"passed"))return L("say.passed");var why=Value(r,"verdict")==""?Value(r,"cause").Split(' ')[0]:Value(r,"verdict");return L("say.failed")+(why==""?"":" · "+L("cause."+why))+(Value(r,"fact")==""?"":" · "+L("fact."+Value(r,"fact")));
    }
    void SkillsRun(){
        bool tune=page=="improve.run";Top(L(tune?"page.improve_run":"page.skills_run"),L("say.hands_off"));if(job==null){Left(B(L("wizard.back"),delegate {Turn(tune?"improve":"skills");}));return;}
        RunningCard(job.Task==""?L("wizard.starting"):L("exam.name_"+job.Task),tune || job.Detail!="" && job.Task!="" && job.Detail!=L("exam.name_"+job.Task)?job.Detail:"");
        var changes=job.Rows.Where(r=>Value(r,"event")=="tune_base" || Value(r,"event")=="tune_result").Reverse().ToList();if(changes.Count>0){Put(Under(L("say.changes")));Put(Boxed(Sheet(new[]{L("col.change"),L("models.result"),L("col.time"),L("col.result")},new[]{2.2,1,1,1.6},changes.Select(r=>new Line {Cells=new[]{Value(r,"setting")==""?L("say.start_point"):SettingName(Value(r,"setting"))+": "+SettingValue(Value(r,"setting"),Value(r,"value")),Value(r,"passed")+" / "+Value(r,"tasks"),Seconds(Number(r,"seconds")),Value(r,"event")=="tune_base"?"":L("better."+(Value(r,"better")==""?"no":Value(r,"better")))}}))));}
        var rows=job.Rows.Where(r=>Value(r,"event")=="result").Reverse().ToList();if(rows.Count>0)Put(Boxed(Sheet(new[]{L("col.task"),L("col.observed")},new[]{1.2,1.8},rows.Select(r=>new Line {Cells=new[]{L("exam.name_"+Value(r,"task")),TaskResult(r)}}))));
    }
    bool mapComing;
    void SkillsResults(){
        Top(L("page.skills_results"),map==null?Nice(model):String.Format(L("page.skills_results_help"),Nice(model),Value(map,"passed"),Value(map,"tasks")));
        if(!Tested && mapComing){Put(T(L("wizard.looking")));return;}
        if(!Tested){Put(Notice("info",L("say.not_tested"),L("say.not_tested_help")));Right(B(L("btn.run_test"),delegate {Go("skills");},"Primary"));return;}
        var verdict=Value(map,"verdict");var unsafeTasks=TaskNames(Raw(map,"unsafe"));
        if(unsafeTasks!="")Put(Notice("warn",L("say.unsafe"),L("say.unsafe_help")));else if(verdict=="unfit")Put(Notice("warn",L("suits.not_all"),SuitedWords()));else Put(Notice(verdict=="fits"?"good":"info",L("wizard.verdict_"+verdict),verdict=="unknown"?L("wizard.unknown_help"):L("wizard.go_on_yes")));
        SuitsCard();
        // The points, the skills one by one and the whole table say the same in more detail.
        var all=body;var inside=new StackPanel {Margin=new Thickness(0,10,0,0)};body=inside;
        if(Value(map,"score")!="")Put(T(String.Format(L("wizard.score"),Value(map,"score"))+(Value(map,"smallest")==""?"":" "+L(Number(map,"smallest")<=11?"wizard.reads_small":Number(map,"smallest")<=17?"wizard.reads_normal":"wizard.reads_large"))+(Value(map,"think")==""?"":" "+String.Format(L("wizard.decides"),Math.Max(1,Math.Round(Number(map,"think"))))),15,"Soft"));
        if(Rows(map,"areas").Count>2)Put(StrengthsPicture());
        Put(Boxed(Sheet(new[]{L("col.skill"),L("models.result"),L("col.finding")},new[]{1.6,.9,2.4},Rows(map,"areas").OrderBy(a=>Number(a,"passed")/Math.Max(1,Number(a,"tasks"))).Select(a=>new Line {Cells=new[]{AreaName(Value(a,"area")),String.Format(L("say.of"),Value(a,"passed"),Value(a,"tasks")),Value(a,"passed")==Value(a,"tasks")?L("say.all_passed"):L("say.failed")+": "+TaskNames(Raw(a,"failed"))}}))));
        Put(Buttons(B(L("btn.details"),delegate {OpenNewestTest(model);})));body=all;Put(Fold(L("skills.details"),"skills",inside));
        Put(Buttons(verdict=="unknown"?null:B(L("btn.another_test"),delegate {Go("skills");}),B(L("btn.another_model"),delegate {Go("model");})));NearCard();
        // With too few tasks to say anything, more tests are the next step and not improving.
        bool few=verdict=="unknown";if(few)Right(B(L("btn.to_improve"),delegate {Go("improve");}),B(L("skills.test_more"),delegate {check="short";Go("skills");},"Primary","TestMore"));else Right(B(L("btn.to_improve"),delegate {Go("improve");},"Primary"));
    }

    // ---- 4 improve ----
    void ImprovePage(){
        Top(L("page.improve"),String.Format(L("page.improve_help"),Nice(model),quickTune?30:45));Put(Notice("info",L("say.twice"),L("say.twice_help")));if(!Tested)freshTest=true;
        var last=Choice("tune",L("tune.last"),Tested?L("tune.last_help"):L("tune.last_none"),"",!freshTest,delegate {freshTest=false;Draw();});last.IsEnabled=Tested;Put(Group(new FrameworkElement[]{last,Choice("tune",L("tune.fresh"),L("tune.fresh_help"),"",freshTest,delegate {freshTest=true;Draw();})}));
        var fields=new Fields {Margin=new Thickness(0,0,0,12)};if(!local){var most=Edit(spend);AutomationProperties.SetAutomationId(most,"SpendingLimit");most.TextChanged+=delegate {spend=most.Text;};fields.Children.Add(Labelled(L("say.limit"),most));}var quick=Mark(L("studio2.quick"),quickTune,delegate(bool on){quickTune=on;Draw();});quick.VerticalAlignment=VerticalAlignment.Bottom;fields.Children.Add(quick);Put(fields);
        Put(Buttons(B(L("btn.profile"),delegate {Go("profile");})));Put(T(L("say.give_control_help"),15,"Soft"));
        Left(B(L("wizard.back"),delegate {Back("skills");}));Right(B(L("btn.skip_improve"),delegate {Go("summary");}),B(L("btn.start_improve"),StartImprove,"Primary"));
    }
    void StartImprove(){
        double most=1;if(!local && (!Double.TryParse(spend.Replace(',','.'),NumberStyles.Float,CultureInfo.InvariantCulture,out most) || most<=0 || most>100)){Say(L("studio2.budget_wrong"));FocusOn("TextBox|SpendingLimit");return;}
        Data end=null;Run(new Job {Kind="improve",Page="improve.run",Title=L("run.improve")},"studio.py",(freshTest?"--all":"--tune")+(quickTune?" --quick":"")+" --minutes "+(quickTune?30:45)+" --budget "+most.ToString("0.##",CultureInfo.InvariantCulture),delegate(Data r){ReadMap(r);if(Value(r,"event")=="tune_end")end=r;},
            delegate {if(end!=null)tuned=end;Turn(end==null?"improve":"improve.results");if(end==null)note=L("say.ended_early");RefreshMap();});
    }
    Data LastTuning(){
        if(tuned!=null)return tuned;try{var file=Path.Combine(home,"tuning.jsonl");if(File.Exists(file))foreach(var line in File.ReadAllLines(file).Reverse())if(line.Contains("\"saved\"")){var row=json.Deserialize<Data>(line);if(Value(row,"model")==model)return row;}}catch(IOException){}catch(ArgumentException){}return null;
    }
    void ChangePage(){
        var end=LastTuning();Top(L("page.change"),Nice(model)+(Value(end,"time")==""?"":" · "+Value(end,"time")));if(end==null){Put(T(L("say.no_results")));Left(B(L("wizard.back"),delegate {Back("improve");}));return;}
        bool saved=Yes(end,"saved");var cut=Value(end,"ended")=="done" || Value(end,"ended")==""?"":" "+L("ended."+Value(end,"ended"));
        var tried=Rows(end,"tried");bool compared=saved || tried.Count>0; // An early stop compared nothing, so nothing may be said about what helps.
        if(!compared)Put(Notice("info",L("say.change_none"),L("say.change_none_help")+cut));else Put(Notice(saved?"good":"warn",L(saved?"say.change_saved":"say.change_kept"),(saved?SettingsText(Raw(end,"settings")):L(Yes(end,"confirmed")?"say.second_no":"say.nothing_helped"))+cut));
        var a=Part(end,"before");var b=Part(end,"after");Func<Data,string> tasks=delegate(Data d){return Value(d,"passed")+" / "+Value(d,"tasks");};
        if(compared)Put(Boxed(Sheet(new[]{L("say.same_tasks"),L("strain.before"),L("strain.after")},new[]{1.6,1,1},new[]{new[]{L("say.done_tasks"),tasks(a),tasks(b)},new[]{L("col.time_task"),Seconds(Number(a,"seconds")),Seconds(Number(b,"seconds"))},new[]{L("models.tokens"),Count(Number(a,"tokens")),Count(Number(b,"tokens"))}}.Select(c=>new Line {Cells=c}))));
        if(tried.Count>0){Put(Under(L("say.changes")));Put(Boxed(Sheet(new[]{L("col.change"),L("models.result"),L("col.result")},new[]{2.0,1,1.4},tried.Select(r=>new Line {Cells=new[]{SettingName(Value(r,"setting"))+": "+SettingValue(Value(r,"setting"),Value(r,"value")),tasks(r),L("better."+(Value(r,"better")==""?"no":Value(r,"better")))}}))));}
        Put(Buttons(B(L("btn.activity"),delegate {Go("activity");}),B(L("btn.profile"),delegate {Go("profile");})));Left(B(L("btn.try_again"),delegate {Go("improve");}));Right(B(L("btn.to_summary"),delegate {Go("summary");},"Primary"));
    }
    static readonly Dictionary<string,string[]> Options=new Dictionary<string,string[]>{{"picture",new[]{"tiny","small","normal","large"}},{"quality",new[]{"low","normal","high"}},{"detail",new[]{"short","normal","long"}},{"style",new[]{"plain","controls","check","brief"}},{"effort",new[]{"none","low","medium","high"}},{"places",new[]{"pixels","grid"}},{"speed",new[]{"60","100","140","180","250"}},{"settle",new[]{"0","60","120","250"}},{"hold",new[]{"30","50","80","120"}},{"gap",new[]{"30","50","90","140"}},{"menu",new[]{"1000","1500","3000","5000"}},{"effect",new[]{"500","700","1500","3000"}}};
    static readonly HashSet<string> NotSettings=new HashSet<string>{"enabled","source","time","before","after","better","suite"};
    string setKey="picture",setValue="normal";bool editing;
    void ProfileChange(string arguments,string done){Ask("studio.py",arguments,true,ReadProfiles,delegate {note=L(done);Ask("studio.py","--map",false,ReadMap,delegate {});});}
    void ProfilePage(){
        Top(L("page.profile"),Nice(model));var p=Part(stored,model);bool on=p!=null && Value(p,"enabled")!="False";
        if(p==null)Put(Notice("info",L("say.no_profile"),L("say.no_profile_help")));else Put(Notice(on?"good":"info",L(on?"say.profile_on":"say.profile_off"),L(on?Value(p,"source")=="tuned"?"say.profile_tuned":"say.profile_manual":"say.profile_off_help")));
        if(p!=null){
            var rows=p.Where(x=>!NotSettings.Contains(x.Key)).Select(x=>Entry(SettingName(x.Key),SettingValue(x.Key,Plain(x.Value)),"")).ToList();if(rows.Count>0)Put(Group(rows));
            Put(Buttons(on?B(L("btn.profile_off"),delegate {ProfileChange("--disable \""+model+"\"","studio2.leave_done");}):B(L("btn.profile_on"),delegate {ProfileChange("--enable \""+model+"\"","studio2.use_done");}),B(L("btn.profile_delete"),delegate {Go("profile.delete");}),editing?null:B(L("btn.edit_settings"),delegate {editing=true;Draw();})));
        }
        if(p==null || editing){
            Put(Under(L("say.adjust")));var fields=new Fields {Margin=new Thickness(0,0,0,12)};fields.Children.Add(Labelled(L("studio2.setting"),Pick(Options.Keys.Select(k=>new KeyValuePair<string,string>(k,SettingName(k))),setKey,delegate(string v){setKey=v;setValue=v=="picture" || v=="quality" || v=="detail"?"normal":Options[v][0];Draw();})));
            fields.Children.Add(Labelled(L("studio2.value"),Pick(Options[setKey].Select(v=>new KeyValuePair<string,string>(v,SettingValue(setKey,v))),setValue,delegate(string v){setValue=v;})));Put(fields);
            Put(Buttons(B(L("btn.apply"),delegate {ProfileChange("--set \""+model+"\" "+setKey+"="+setValue,"studio2.set_done");})));
        }
        Put(Group(new[]{Entry(L("say.breakdown"),L("say.breakdown_help"),"",B(L("btn.view_results"),delegate {Go("skills.results");}))}));
        Left(B(L("wizard.back"),delegate {editing=false;Back("improve");}));Right(B(L("btn.run_improve"),delegate {Go("improve");},"Primary"));
    }
    void ProfileDelete(){
        Top(L("page.profile_delete"),Nice(model));Put(Notice("bad",L("say.delete"),L("say.delete_help")));Action leave=delegate {Back("profile");};
        var no=B(L("btn.cancel"),leave,"Plain","CancelDelete");no.IsCancel=true;Left(no);Right(B(L("btn.profile_delete"),delegate {Ask("studio.py","--remove \""+model+"\"",true,ReadProfiles,delegate {past.RemoveAll(x=>x.Key=="profile.delete");Turn("profile");note=L("studio2.forget_done");Ask("studio.py","--map",false,ReadMap,delegate {});});},"Halt","DeleteProfile"));FocusOn("Button|CancelDelete");
    }

    // ---- 5 summary ----
    void SummaryPage(){
        Top(L("page.summary"),ForEyes?"":L("page.summary_help"));if(!loaded){Put(T(L("wizard.looking")));return;}
        if(ForEyes){SightSummary();return;}
        var unsafeTasks=TaskNames(Raw(map,"unsafe"));bool weak=unsafeTasks!="" || local && Yes(Own,"weak") || Value(map,"verdict")=="unfit";
        if(weak)Put(Notice("warn",L(unsafeTasks!=""?"say.unsafe":"suits.not_all"),unsafeTasks!=""?L("say.unsafe_help"):SuitedWords()));else if(!Tested)Put(Notice("good",L("say.ready"),L("say.ready_help")));else if(Value(map,"verdict")=="unknown")Put(Notice("good",L("say.can_start"),L("say.can_start_help")+" "+L("wizard.first_words")));else Put(Notice(Value(map,"verdict")=="fits"?"good":"info",L("wizard.verdict_"+Value(map,"verdict")),L("wizard.first_words")));
        var star=local?Rows(Own,"tries").FirstOrDefault(x=>Yes(x,"star") && Yes(x,"ok")):null;
        var best=local?Rows(Own,"tries").FirstOrDefault(x=>Yes(x,"ok")):null; // The list comes with the best first.
        var r=Part(Way(Own),"result");var was=Part(r,"before");var p=Part(stored,model);bool on=p!=null && Value(p,"enabled")!="False";
        Put(Group(new[]{
            Entry(L("nav.model")+" · "+Nice(model),local?L("tab.model")+" · "+Regex.Replace(Motor(EngineOf(Own)),@"\s+(b\d+|v?\d[\w.\-]*)$",""):L("say.online_short"),"",B(L("btn.change_model"),delegate {Go("model");})),
            Entry(L("nav.speed")+" · "+(!local?L("say.by_provider"):star!=null?String.Format(L("res.per_step"),Number(star,"step").ToString("0.0",CultureInfo.CurrentCulture)):r==null?L("say.not_tested"):Rates(r)),star!=null?Joined(" · ",WayName(Value(star,"way")),best!=null && Number(star,"step")<=Number(best,"step")*1.01?L("say.fastest_in_use"):""):was==null?"":String.Format(L("say.previously"),Rates(was)),"",local?B(L("btn.view_speed"),delegate {OpenPart("speed");}):null),
            Entry(L("say.skills")+" · "+(Tested?String.Format(L("say.of_tasks"),Value(map,"passed"),Value(map,"tasks")):L("say.not_tested")),Joined(" · ",GoalWords(),""),"",B(L("btn.view_skills"),delegate {OpenPart("skills");})),
            Entry(L("say.how_works"),on?SettingsText(new Data(p.Where(x=>!NotSettings.Contains(x.Key)).ToDictionary(x=>x.Key,x=>x.Value))):L("say.default_settings"),"",B(L("nav.improve"),delegate {Go("improve");},"Plain","OpenImprove"))}));
        Left(B(L("btn.another_model"),delegate {Go("model");}));Right(B(L("wizard.start_yak"),StartYak,"Primary"));
    }
    static void StartYak(){
        var file=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"HeyYak.exe");
        try{if(File.Exists(file))System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(file){WorkingDirectory=AppDomain.CurrentDomain.BaseDirectory,UseShellExecute=false});}catch(System.ComponentModel.Win32Exception){}
    }
}
