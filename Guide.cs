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
    Data offers;bool offersAsked,wordsOpen,moreOffers;string wantPlace="pc",wantPace="balanced";
    void ReadOffers(){if(offersAsked)return;offersAsked=true;Ask("models.py","--model-list",false,delegate(Data r){ReadFolder(r);if(Value(r,"event")=="model_list")offers=r;},delegate {if(offers==null)offers=new Data();});}
    static string Gb(double n){return n.ToString("0.#",CultureInfo.CurrentCulture);}
    string FitWords(Data m){return L("guide.fit_"+(Value(m,"fit")==""?"card":Value(m,"fit")));}
    FrameworkElement Tiles(string group,string[] keys,string on,Action<string> chosen){
        var all=new StackPanel {Margin=new Thickness(0,0,0,14)};
        foreach(var one in keys){string k=one;var tile=Choice(group,L("guide."+k),L("guide."+k+"_help"),"",on==k,delegate {chosen(k);Draw();});tile.MinHeight=56;tile.Margin=new Thickness(0,0,0,8);AutomationProperties.SetAutomationId(tile,"Guide_"+k);all.Children.Add(tile);}
        return all;
    }
    // One offered model: get it, or use it when it is already here.
    Button OfferButton(Data m,string look){
        string have=Value(m,"have"),repo=Value(m,"repo");
        if(have!="")return B(L("btn.use_to_speed"),delegate {pick=have;if(local && model==have)Go("speed");else Use(have,true,"speed");},look,null,L("btn.use_to_speed")+" "+Value(m,"name"));
        var get=B(String.Format(L("guide.get"),Gb(Number(m,"gb"))),delegate {HubDownload(repo);},look,null,L("wizard.download")+" "+Value(m,"name"));get.IsEnabled=job==null;return get;
    }
    void GuidePage(){
        Top(L("page.guide"),L("page.guide_help"));ReadOffers();
        Left(B(L("wizard.back"),delegate {Back("model");}));
        if(offers==null || !loaded){Put(T(L("wizard.looking"),16,"Soft"));return;}
        var here=Part(offers,"pc") ?? new Data();var cards=Rows(here,"cards");
        string has=cards.Count==0?L("guide.no_card"):String.Join(" + ",cards.Select(c=>PlainCard(Value(c,"name"))+" "+Gb(Number(c,"gb"))+" GB"));
        Put(Notice("info",L("guide.your_pc"),String.Format(L("guide.pc_has"),has,Gb(Math.Round(Number(here,"ram_gb"))))));
        Put(Under(L("guide.where")));Put(Tiles("place",new[]{"pc","net"},wantPlace,delegate(string v){wantPlace=v;}));
        if(wantPlace=="net"){Put(WordsHelp());Right(B(L("guide.see_online"),delegate {Go("online");},"Primary","GuideOnline"));return;}
        Put(Under(L("guide.matters")));Put(Tiles("pace",new[]{"quick","balanced","smart"},wantPace,delegate(string v){wantPace=v;}));
        var all=Rows(offers,"models");var best=all.FirstOrDefault(m=>Value(m,"repo")==Value(Part(offers,"picks"),wantPace));
        if(best==null){Put(Notice("warn",L("guide.nothing"),L("guide.nothing_help")));Right(B(L("guide.see_online"),delegate {Go("online");},"Primary"));}
        else{
            var card=new StackPanel();card.Children.Add(T(L("guide.suggests"),14,"ChosenText",true,4));card.Children.Add(T(Value(best,"name"),25,"Text",true,4));
            card.Children.Add(T(L("guide.why_"+wantPace)+" "+FitWords(best)+(Yes(best,"moe")?" "+L("guide.moe_short"):""),16,"Text",false,8));
            card.Children.Add(T(Joined(" · ",String.Format(L("size.short"),Gb(Number(best,"gb"))),L(Yes(best,"sees")?"say.sees":"say.blind"),Value(best,"have")!=""?L("guide.have"):L("guide.not_measured")),14,"Soft"));
            Put(Frame(card,"Chosen","Accent",18));
            if(Value(best,"have")=="" && folder!=""){
                bool tight=Number(new Data{{"n",folderFree}},"n")<Number(best,"gb")+5;
                Put(Group(new[]{Entry(L("hub.folder"),folder+" · "+String.Format(L("hub.free"),folderFree)+(tight?" · "+L("guide.no_room"):""),"",B(L("hub.change"),PickFolder,"Plain","GuideFolder"))}));
            }
            Right(OfferButton(best,"Primary"));
        }
        // Everything else on the list stays free to choose.
        var others=new List<FrameworkElement>();
        foreach(var one in all.Where(m=>best==null || Value(m,"repo")!=Value(best,"repo"))){
            bool big=Value(one,"fit")=="too_big";
            others.Add(Entry(Value(one,"name"),Joined(" · ",String.Format(L("size.short"),Gb(Number(one,"gb"))),FitWords(one),Yes(one,"moe")?L("guide.moe_tag"):""),Value(one,"have")!=""?L("guide.have"):"",big?null:OfferButton(one,"Plain")));
        }
        var list=new StackPanel {Margin=new Thickness(0,10,0,0)};if(others.Count>0)list.Children.Add(Group(others));
        list.Children.Add(T(String.Format(L(Value(offers,"source")=="online"?"guide.list_online":"guide.list_bundled"),Value(offers,"updated")),13,"Soft"));
        var more=new Expander {Header=T(L("guide.others"),16,"Text",true),Content=list,IsExpanded=moreOffers,Margin=new Thickness(0,0,0,12)};AutomationProperties.SetName(more,L("guide.others"));
        more.Expanded+=delegate {moreOffers=true;};more.Collapsed+=delegate {moreOffers=false;};Put(more);
        Put(WordsHelp());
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
