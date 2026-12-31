// User-facing text must use translation keys only, including English. Edit language resources first.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Data=System.Collections.Generic.Dictionary<string,object>;

// Help with the first step: which model suits this computer and this person. The list comes from the server and lies beside the program for a PC without a connection.
sealed partial class Calibration {
    Data offers;bool offersAsked,wordsOpen,moreOffers;string wantPlace="pc",wantPace="balanced",wantFrom="hf",wantTask="all";bool goalRead,downloadOpen;
    static string GoalFile {get {return System.IO.Path.Combine(home,"studio-goal.txt");}}
    // What the person wants Yak to do is kept, so that the results can answer it.
    string Goal(){if(!goalRead){goalRead=true;try{string g=System.IO.File.Exists(GoalFile)?System.IO.File.ReadAllText(GoalFile).Trim():"";if(g=="all" || Kinds.Contains(g))wantTask=g;}catch(System.IO.IOException){}}return wantTask;}
    void SetGoal(string g){wantTask=g;goalRead=true;try{System.IO.File.WriteAllText(GoalFile,g);}catch(System.IO.IOException){}catch(UnauthorizedAccessException){}}
    void ReadOffers(){if(offersAsked)return;offersAsked=true;Ask("models.py","--model-list",false,delegate(Data r){ReadFolder(r);if(Value(r,"event")=="model_list")offers=r;},delegate {if(offers==null)offers=new Data();});}
    static string Gb(double n){return n.ToString("0.#",CultureInfo.CurrentCulture);}
    string FitWords(Data m){return L("guide.fit_"+(Value(m,"fit")==""?"card":Value(m,"fit")));}
    FrameworkElement Tiles(string group,string[] keys,string on,Action<string> chosen){
        var all=new Fields {Most=Math.Min(3,keys.Length),Narrowest=195,Across=10,Down=8,Margin=new Thickness(0,0,0,16)};
        foreach(var one in keys){string k=one,words=group=="task"?"guide.task_"+k:"guide."+k;FrameworkElement drawn=group=="task"?TaskSign(k):null;var tile=Choice(group,L(words),L(words+"_help"),"",on==k,delegate {chosen(k);Draw();});tile.MinHeight=56;tile.VerticalAlignment=VerticalAlignment.Stretch;if(drawn!=null){DockPanel.SetDock(drawn,Dock.Left);((DockPanel)tile.Content).Children.Insert(0,drawn);}AutomationProperties.SetAutomationId(tile,"Guide_"+k);all.Children.Add(tile);}
        return all;
    }
    // One offered model: get it, or use it when it is already here.
    Button OfferButton(Data m,string look){
        string have=Value(m,"have"),repo=Value(m,"repo");
        if(have!="")return B(L("btn.use_to_speed"),delegate {pick=have;if(local && model==have)Go("speed");else Use(have,true,"speed");},look,null,L("btn.use_to_speed")+" "+Value(m,"name"));
        string from=FromFor(m);double size=from=="ollama"?Number(m,"ollama_gb"):Number(m,"gb");
        var get=B(look=="Primary"?String.Format(L("guide.get_named"),Value(m,"name"),Gb(size)):String.Format(L("guide.get"),Gb(size)),delegate {if(from=="ollama")Download(Value(m,"ollama"));else HubDownload(repo,from);},look,null,L("wizard.download")+" "+Value(m,"name"));get.IsEnabled=job==null;return get;
    }
    static readonly string[] Sources={"hf","ollama","ms"};
    static bool Offers(Data m,string from){return from=="hf" || (from=="ollama"?Value(m,"ollama")!="":Yes(m,"modelscope"));}
    string FromFor(Data m){return Offers(m,wantFrom)?wantFrom:"hf";}
    // A sign for each family of models, so that rows are told apart before they are read. These are Yak's own signs, not the makers' logos.
    static readonly string[][] Families={new[]{"gui-?owl","Ow","#862E9C"},new[]{"qwen","Q","#3B5BDB"},new[]{"gemma","G","#0B7285"},new[]{"gpt-?oss","GP","#495057"},new[]{"mistral|ministral","M","#C2410C"},new[]{"llama","L","#1971C2"},new[]{"deepseek","DS","#364FC7"},new[]{"glm","GL","#2B8A3E"},new[]{"phi","Ph","#862E4B"},new[]{"nemo","Ne","#5C940D"},new[]{"muse","Mu","#C2255C"}};
    static FrameworkElement ModelMark(string name){
        string n=(name.Contains("/")?name.Substring(name.LastIndexOf('/')+1):name).ToLowerInvariant();var f=Families.FirstOrDefault(x=>System.Text.RegularExpressions.Regex.IsMatch(n,x[0]));
        if(f==null)return MakerMark(n,n);
        var t=new TextBlock {Text=f[1],FontSize=15,FontWeight=FontWeights.Bold,Foreground=Brushes.White,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
        return new Border {Width=38,Height=38,CornerRadius=new CornerRadius(10),Background=new SolidColorBrush((Color)ColorConverter.ConvertFromString(f[2])),Child=t,Margin=new Thickness(0,0,14,0),VerticalAlignment=VerticalAlignment.Center};
    }
    static FrameworkElement Marked(string name,FrameworkElement row){
        var holder=row is ContentControl?((ContentControl)row).Content as DockPanel:row is Border?((Border)row).Child as DockPanel:null;if(holder==null)return row;
        var mark=ModelMark(name);DockPanel.SetDock(mark,Dock.Left);if(row is ContentControl){mark.VerticalAlignment=VerticalAlignment.Top;}holder.Children.Insert(0,mark);return row;
    }
    static string Called(Data m){return Yes(m,"mine")?Friendly(Value(m,"name")):Value(m,"name");}
    // Simple line drawings of the kinds of work. The words always stand beside them.
    static readonly Dictionary<string,string> TaskLines=new Dictionary<string,string> {
        {"eyes","M2,12 C6.5,4 17.5,4 22,12 C17.5,20 6.5,20 2,12 Z M12,8.6 A3.4,3.4 0 1 1 11.99,8.6 Z"},{"all","M4,4 H10 V10 H4 Z M14,4 H20 V10 H14 Z M4,14 H10 V20 H4 Z M14,14 H20 V20 H14 Z"},{"windows","M3,5 H21 V19 H3 Z M3,9 H21 M6,7 H6.1 M8.5,7 H8.6"},
        {"web","M12,3 A9,9 0 1 1 11.99,3 Z M3,12 H21 M12,3 C7,8 7,16 12,21 M12,3 C17,8 17,16 12,21"},{"text","M4,4 H20 V16 H11 L7,20 V16 H4 Z M8,8.5 H16 M8,12 H13"},{"pictures","M3,4 H21 V20 H3 Z M3,16 L9,10 L14,15 L17,12.5 L21,16 M16,8 A1.2,1.2 0 1 1 15.99,8 Z"}};
    static FrameworkElement TaskSign(string kind){var p=new System.Windows.Shapes.Path {Data=Geometry.Parse(TaskLines[kind]),StrokeThickness=1.7,StrokeLineJoin=PenLineJoin.Round,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,Width=24,Height=24,Margin=new Thickness(0,0,12,0),VerticalAlignment=VerticalAlignment.Center};p.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty,"ChosenText");return p;}
    // How much of the wanted work a model did, here or on similar PCs. Empty while too few tasks were tried to say anything.
    List<double> Did(Data m,out bool here){
        foreach(var where in new[]{"own","others"}){
            var suits=Part(Part(m,where),"suits");var n=wantTask=="all"?new List<double>{Kinds.Sum(k=>Pair(suits,k).FirstOrDefault()),Kinds.Sum(k=>Pair(suits,k).Skip(1).FirstOrDefault())}:Pair(suits,wantTask);
            here=where=="own";if(n.Count>1 && n[1]>=(wantTask=="all"?8:2))return n;
        }
        here=false;return new List<double>();
    }
    double Rate(Data m){bool here;var n=Did(m,out here);return n.Count<2?-1:n[0]/n[1];}
    // What a model really did counts first. Without such results its size and this computer decide, and a model that failed at this work is passed over.
    Data BestFor(List<Data> all,out bool proven){
        var good=all.Where(m=>Value(m,"fit")!="too_big" && Yes(m,"sees") && Rate(m)>=.8).ToList();proven=good.Count>0;
        if(proven)return wantPace=="quick"?good.OrderBy(m=>Number(Part(m,"own"),"step")>0?Number(Part(m,"own"),"step"):999).ThenBy(m=>Number(m,"gb")).First():good.OrderByDescending(m=>Rate(m)).ThenByDescending(m=>Value(m,"have")!="").First();
        var picks=Part(offers,"picks");foreach(var pace in new[]{wantPace,"balanced","smart","quick"}){var one=all.FirstOrDefault(m=>Value(m,"repo")==Value(picks,pace));double rate=one==null?0:Rate(one);if(one!=null && (rate<0 || rate>=.4))return one;}
        return all.FirstOrDefault(m=>Value(m,"repo")==Value(picks,wantPace));
    }
    string ProofWords(Data m){bool here;var n=Did(m,out here);return String.Format(L(here?"guide.proof_here":"guide.proof_near"),n[0],n[1]);}
    void GuidePage(){
        Top(L("page.guide"),L("page.guide_help"));ReadOffers();
        Left(B(L("wizard.back"),delegate {Back("model");}));
        if(offers==null || !loaded){Put(T(L("wizard.looking"),16,"Soft"));return;}
        var here=Part(offers,"pc") ?? new Data();var cards=Rows(here,"cards");
        string has=cards.Count==0?L("guide.no_card"):String.Join(" + ",cards.Select(c=>PlainCard(Value(c,"name"))+" "+String.Format(L("size.short"),Gb(Number(c,"gb")))));
        Put(Notice("info",L("guide.your_pc"),String.Format(L("guide.pc_has"),has,Gb(Math.Round(Number(here,"ram_gb"))))));
        Put(Under(L("guide.task")));Put(Tiles("task",new[]{"all","windows","web","text","pictures"},Goal(),SetGoal));
        Put(Under(L("guide.where")));Put(Tiles("place",new[]{"pc","net"},wantPlace,delegate(string v){wantPlace=v;}));
        if(wantPlace=="net"){Put(WordsHelp());Right(B(L("guide.see_online"),delegate {Go("online");},"Primary","GuideOnline"));return;}
        Put(Under(L("guide.matters")));Put(Tiles("pace",new[]{"quick","balanced","smart"},wantPace,delegate(string v){wantPace=v;}));
        var all=Rows(offers,"models");bool proven;var best=BestFor(all,out proven);
        if(best==null){Put(Notice("warn",L("guide.nothing"),L("guide.nothing_help")));Right(B(L("guide.see_online"),delegate {Go("online");},"Primary"));}
        else{
            var card=new StackPanel();card.Children.Add(T(L("guide.suggests"),14,"ChosenText",true,4));{var named=new DockPanel {Margin=new Thickness(0,2,0,6)};var mark=ModelMark(Value(best,"name"));DockPanel.SetDock(mark,Dock.Left);named.Children.Add(mark);var words=T(Called(best),25,"Text",true);words.VerticalAlignment=VerticalAlignment.Center;named.Children.Add(words);card.Children.Add(named);}
            card.Children.Add(T(String.Format(L(proven?"guide.for_sure":"guide.for"),L("goal."+wantTask)),17,"Text",true,3));card.Children.Add(T(proven?ProofWords(best):L("guide.fits_unseen"),16,"Text",false,8));{bool atHome;Did(best,out atHome);card.Children.Add(T(Joined(" · ",!proven?"":L(atHome?"guide.source_here":"guide.source_near"),FitWords(best).TrimEnd('.')),14,"Soft",false,4));}
            card.Children.Add(T(Joined(" · ",String.Format(L("size.short"),Gb(Number(best,"gb"))),L(Yes(best,"sees")?"say.sees":"say.blind"),Value(best,"have")!=""?L("guide.have"):""),14,"Soft"));
            {var own=Part(best,"own");var near_=Part(best,"others");if(own!=null && Kinds.Any(k=>Pair(Part(own,"suits"),k).Skip(1).FirstOrDefault()>0)){card.Children.Add(T(L("suits.title"),15,"Text",true,8));((TextBlock)card.Children[card.Children.Count-1]).Margin=new Thickness(0,14,0,8);card.Children.Add(SuitsPicture(Part(own,"suits")));}
             else if(Number(near_,"count")>0){var t=T(String.Format(L("near.count"),Number(near_,"count")),15,"Text",true,8);t.Margin=new Thickness(0,14,0,8);card.Children.Add(t);card.Children.Add(SuitsPicture(Part(near_,"suits")));}}
            Put(Frame(card,"Chosen","Accent",18));
            if(Value(best,"have")==""){
                var places=Sources.Where(x=>Offers(best,x)).Select(x=>new KeyValuePair<string,string>(x,L("from."+x)));
                var how=new StackPanel {Margin=new Thickness(0,10,0,0)};how.Children.Add(Labelled(L("from.title"),Pick(places,FromFor(best),delegate(string v){if(v!=wantFrom){wantFrom=v;Draw();}})));how.Children.Add(T(L("from."+FromFor(best)+"_help"),14,"Soft",false,12));
                if(folder!="" && FromFor(best)!="ollama")how.Children.Add(Group(new[]{Entry(L("hub.folder"),folder+" · "+String.Format(L("hub.free"),folderFree),"",B(L("hub.change"),PickFolder,"Plain","GuideFolder"))}));
                string where=L("from."+FromFor(best))+(folder!="" && FromFor(best)!="ollama"?" · "+folder:"");
                var options=new Expander {Header=T(L("from.options")+" · "+where,15,"Text",true),Content=how,IsExpanded=downloadOpen,Margin=new Thickness(0,0,0,12)};AutomationProperties.SetName(options,L("from.options"));options.Expanded+=delegate {downloadOpen=true;};options.Collapsed+=delegate {downloadOpen=false;};Put(options);
            }
            Button instead=null;bool tight=false;
            if(Value(best,"have")=="" && folder!="" && FromFor(best)!="ollama"){
                double roomy;Double.TryParse(folderFree,NumberStyles.Float,CultureInfo.InvariantCulture,out roomy);tight=roomy<Number(best,"gb")+5;
                if(tight){
                    // A person who does not know folders gets one press to a drive that has room.
                    double most;Double.TryParse(roomyFree,NumberStyles.Float,CultureInfo.InvariantCulture,out most);bool other=roomyDrive!="" && most>=Number(best,"gb")+5;
                    Put(Notice("warn",folder.Length>1 && folder[1]==':'?String.Format(L("guide.no_room_on"),folder.Substring(0,2)):L("guide.no_room"),L(other?"guide.no_room_other":"guide.no_room_help")));
                    if(other)instead=B(String.Format(L("guide.use_drive"),roomyDrive.Substring(0,2),roomyFree),delegate {Ask("models.py","--folder \""+roomyDrive+"\"",true,ReadFolder,delegate {});},"Primary","GuideDrive");
                }
            }
            // Nothing is downloaded to a place without room. The drive that has room is then the next step.
            var get=OfferButton(best,tight?"Plain":"Primary");if(tight){get.IsEnabled=false;get.Content=String.Format(L("guide.get_named"),Value(best,"name"),Gb(Number(best,"gb")));}Right(get,instead);
        }
        // Everything else on the list stays free to choose.
        var others=new List<FrameworkElement>();
        foreach(var one in all.Where(m=>best==null || Value(m,"repo")!=Value(best,"repo"))){
            bool big=Value(one,"fit")=="too_big";
            others.Add(Marked(Value(one,"name"),Entry(Called(one),Joined(" · ",Value(one,"have")=="" && !big?"":String.Format(L("size.short"),Gb(Number(one,"gb"))),FitWords(one),Yes(one,"moe")?L("guide.moe_tag"):""),Value(one,"have")!=""?L("guide.have"):"",big?null:OfferButton(one,"Plain"))));
        }
        var list=new StackPanel {Margin=new Thickness(0,10,0,0)};if(others.Count>0)list.Children.Add(Group(others));
        list.Children.Add(T(String.Format(L(Value(offers,"source")=="online"?"guide.list_online":"guide.list_bundled"),Value(offers,"updated")),13,"Soft"));
        var more=new Expander {Header=T(L("guide.others"),16,"Text",true),Content=list,IsExpanded=moreOffers,Margin=new Thickness(0,0,0,12)};AutomationProperties.SetName(more,L("guide.others"));
        more.Expanded+=delegate {moreOffers=true;};more.Collapsed+=delegate {moreOffers=false;};Put(more);
        Put(WordsHelp());
    }
    // Four kinds of work and how much of each was done. The words say the same as the bar.
    static string SuitLevel(List<double> n){return n.Count<2 || n[1]<1?"none":n[1]<2?"unknown":n[0]/n[1]>=.8?"good":n[0]/n[1]>=.4?"some":"bad";}
    // In words a part that worked is never called a plain failure, and a part that failed never a plain success.
    static string ShownLevel(List<double> n){string s=SuitLevel(n);return s=="good" && n[0]<n[1]?"most":s=="bad" && n[0]>0?"few":s;}
    static List<double> Pair(Data d,string k){object v;var many=d!=null && d.TryGetValue(k,out v)?v as System.Collections.IEnumerable:null;return many==null?new List<double>():many.Cast<object>().Select(x=>Convert.ToDouble(x,CultureInfo.InvariantCulture)).ToList();}
    static readonly string[] Kinds={"windows","web","text","pictures"};
    FrameworkElement SuitsPicture(Data suits){
        var all=new StackPanel();
        foreach(var kind in Kinds){
            var n=Pair(suits,kind);string level=SuitLevel(n);double part=n.Count>1 && n[1]>0?n[0]/n[1]:0;
            var row=new DockPanel {Margin=new Thickness(0,0,0,9),LastChildFill=true};
            bool wished=kind==Goal();var name=T(wished?String.Format(L("suits.choice"),L("suits."+kind)):L("suits."+kind),15,wished?"ChosenText":"Text",true);name.TextWrapping=TextWrapping.Wrap;name.Width=230;DockPanel.SetDock(name,Dock.Left);row.Children.Add(name);
            var says=T(L("suits.level_"+ShownLevel(n))+(n.Count>1 && n[1]>0?" · "+String.Format(L("say.of"),n[0],n[1]):""),15,level=="good"?"goodText":level=="bad"?"badText":level=="some"?"warnText":"Soft",true);says.Width=210;says.Margin=new Thickness(14,0,0,0);DockPanel.SetDock(says,Dock.Right);row.Children.Add(says);
            var bar=new Grid {Height=10,VerticalAlignment=VerticalAlignment.Center};bar.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(Math.Max(.0001,part),GridUnitType.Star)});bar.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(Math.Max(.0001,1-part),GridUnitType.Star)});
            var back=new Border {CornerRadius=new CornerRadius(5)};back.SetResourceReference(Border.BackgroundProperty,"Line");Grid.SetColumnSpan(back,2);bar.Children.Add(back);
            if(part>0){var fill=new Border {CornerRadius=new CornerRadius(5)};fill.SetResourceReference(Border.BackgroundProperty,level=="good"?"goodText":level=="bad"?"badText":level=="some"?"warnText":"Soft");bar.Children.Add(fill);}
            row.Children.Add(bar);all.Children.Add(row);
        }
        return all;
    }
    Data near;string nearFor="";
    void ReadNear(){if(nearFor==model)return;string asked=nearFor=model;near=null;Ask("models.py","--others \""+asked+"\"",false,delegate(Data r){if(Value(r,"event")=="others" && asked==model)near=r;},delegate {});}
    void SuitsCard(){
        var card=new StackPanel();card.Children.Add(T(L("suits.title"),18,"Text",true,10));card.Children.Add(SuitsPicture(Part(map,"suits")));Put(Frame(card,"Page","Line",18));
    }
    // A model that is weak in general can still be right for some work, and improving may help the rest.
    string SuitedWords(){var good=Kinds.Where(k=>SuitLevel(Pair(Part(map,"suits"),k))=="good").Select(k=>L("goal."+k)).ToList();return good.Count>0?String.Format(L("suits.good_for"),String.Join(", ",good)):L("suits.good_for_none");}
    string GoalWords(){if(Goal()=="all")return "";var n=Pair(Part(map,"suits"),Goal());return L("suits."+Goal())+": "+L("suits.level_"+ShownLevel(n))+(n.Count>1 && n[1]>0?" ("+String.Format(L("say.of"),n[0],n[1])+")":"");}
    void NearCard(){
        ReadNear();var other=new StackPanel();int count=(int)Number(near,"count");
        if(count>0){other.Children.Add(T(String.Format(L("near.count"),count),15,"Text",false,8));other.Children.Add(SuitsPicture(Part(near,"suits")));if(Number(near,"step")>0)other.Children.Add(T(String.Format(L("near.step"),Number(near,"step").ToString("0.0",CultureInfo.CurrentCulture)),15,"Soft"));Put(Under(L("near.title")));Put(Frame(other,"Page","Line",18));}
        Put(Group(new[]{Entry(L("share.title"),L("share.help"),"",B(L("share.open"),delegate {shareView=null;Go("share");},"Plain","ShareOpen"))}));
    }
    // Sharing is a choice, and everything that would be shared is shown first.
    Data shareView;bool shareAsked;
    void SharePage(){
        Top(L("page.share"),L("page.share_help"));Left(B(L("wizard.back"),delegate {Back("skills.results");}));
        if(shareView==null){if(!shareAsked){shareAsked=true;Ask("models.py","--share-result \""+model+"\"",false,delegate(Data r){if(Value(r,"event")=="share_result")shareView=Part(r,"result");},delegate {shareAsked=false;if(shareView==null)shareView=new Data();});}Put(T(L("wizard.looking"),16,"Soft"));return;}
        var inside=new StackPanel();inside.Children.Add(T(L("share.inside"),18,"Text",true,8));
        Action<string,string> line=delegate(string head,string text){if(text=="")return;var row=new DockPanel {Margin=new Thickness(0,0,0,6)};var h=T(head,15,"Soft");h.Width=190;DockPanel.SetDock(h,Dock.Left);row.Children.Add(h);row.Children.Add(T(text,15,"Text",true));inside.Children.Add(row);};
        line(L("share.model"),Value(shareView,"model"));line(L("share.cards"),String.Join(" + ",Strings(shareView,"cards").Select(PlainCard)));line(L("share.memory"),String.Format(L("size.short"),Value(shareView,"ram_gb")));
        line(L("share.engine"),Value(shareView,"engine")==""?"":Engine(Value(shareView,"engine")));line(L("share.step"),Number(shareView,"step")>0?String.Format(L("report.seconds"),Number(shareView,"step").ToString("0.0",CultureInfo.CurrentCulture)):"");
        line(L("share.yak"),Value(shareView,"yak"));line(L("share.day"),Value(shareView,"day"));inside.Children.Add(new Border {Height=8});inside.Children.Add(SuitsPicture(Part(shareView,"suits")));Put(Frame(inside,"Page","Line",18));
        Put(Notice("info",L("share.private"),L("share.private_help")));
        Right(B(L("share.save"),delegate {
            var ask=new Microsoft.Win32.SaveFileDialog {FileName="HeyYak-"+System.Text.RegularExpressions.Regex.Replace(Value(shareView,"model"),@"[^\w.-]","-"),DefaultExt=".json",Filter="JSON|*.json",AddExtension=true,OverwritePrompt=true};if(ask.ShowDialog(window)!=true)return;string told=L("share.failed");
            Ask("models.py","--share-result \""+model+"\" --file \""+ask.FileName+"\"",true,delegate(Data r){if(Value(r,"event")=="share_result" && Yes(r,"saved"))told=String.Format(L("share.saved"),System.IO.Path.GetDirectoryName(ask.FileName));},delegate {note=told;});
        },"Primary","ShareSave"));
    }
    // The words of this field in one plain sentence each.
    FrameworkElement WordsHelp(){
        var inside=new StackPanel {Margin=new Thickness(0,10,0,0)};
        foreach(var one in new[]{"model","size","quant","moe","sees","online"}){inside.Children.Add(T(L("word."+one),15,"Text",true,2));inside.Children.Add(T(L("word."+one+"_help"),15,"Soft",false,10));}
        var words=new Expander {Header=T(L("guide.words"),16,"Text",true),Content=inside,IsExpanded=wordsOpen,Margin=new Thickness(0,0,0,12)};AutomationProperties.SetName(words,L("guide.words"));
        words.Expanded+=delegate {wordsOpen=true;};words.Collapsed+=delegate {wordsOpen=false;};return words;
    }
    // What the model is good at and what it is not, at a glance. The table below says the same in full.
    FrameworkElement StrengthsPicture(){
        var rows=Rows(map,"areas").Where(a=>Number(a,"tasks")>0).ToList();var box=new Fields {Most=3,Narrowest=190,Margin=new Thickness(0,0,0,12)};
        foreach(var one in new[]{"good","warn","bad"}){
            string kind=one;var mine_=rows.Where(a=>{double s=Number(a,"passed")/Number(a,"tasks");return kind=="good"?s>=.999:kind=="bad"?s<=.001:s>.001 && s<.999;}).Select(a=>AreaName(Value(a,"area"))).ToList();if(mine_.Count==0)continue;
            var inside=new StackPanel();inside.Children.Add(T(L("strong."+kind)+" · "+mine_.Count,16,kind+"Text",true,6));foreach(var name in mine_)inside.Children.Add(T(name,15,kind+"Text",false,3));
            box.Children.Add(Frame(inside,kind,kind+"Edge",14));
        }
        var all=new StackPanel();all.Children.Add(box);
        if(rows.Count>0 && rows.Average(a=>Number(a,"tasks"))<3)all.Children.Add(T(L("strong.few"),14,"Soft",false,12));
        return all;
    }
}
