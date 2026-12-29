// User-facing text must use translation keys only, including English. Edit language resources first.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Row=System.Collections.Generic.Dictionary<string,object>;

// One configuration of a local model in words, the same in Yak and in Yak Studio.
static class Configs {
    static string Value(Row row,string key){object v;return row!=null && row.TryGetValue(key,out v) && v!=null?Convert.ToString(v,CultureInfo.InvariantCulture):"";}
    static double Number(Row row,string key){double v;return Double.TryParse(Value(row,key),NumberStyles.Float,CultureInfo.InvariantCulture,out v)?v:0;}
    static List<string> Texts(Row row,string key){object v;var many=row!=null && row.TryGetValue(key,out v)?v as System.Collections.IEnumerable:null;return many==null || many is string?new List<string>():many.Cast<object>().Select(x=>Convert.ToString(x,CultureInfo.InvariantCulture)).ToList();}
    internal static string Card(string name){return name.Replace("NVIDIA ","").Replace("GeForce ","");}
    // The way a configuration divides the model (models.py tuner.way), in words from the way.* keys.
    internal static string WayName(Func<string,string> say,string way,Func<string,string> card){
        if(String.IsNullOrEmpty(way))return "";int at=way.IndexOf(':');string kind=at<0?way:way.Substring(0,at);
        if(at<0 && kind!="stock" && kind!="ollama" && kind!="cpu")return say("way.localmaxxer"); // An engine that places the model by itself.
        if(kind=="stock")return say("way.stock");if(kind=="ollama")return say("layout.engine_ollama");if(kind=="cpu")return say("way.cpu");
        var names=String.Join(" + ",way.Substring(at+1).Split('+').Select(i=>i=="auto"?say("say.automatic"):card(i)));
        return String.Format(say("way."+kind),names);
    }
    static readonly string[] placed={"","base","llama","ik","lemonade","kobold","mistral","ollama","lmstudio","strata"};
    // True for an engine that places the model by itself, also one that the person described.
    internal static bool Whole(string kind){return !placed.Contains(kind);}
    // The name of an engine. One that the person described keeps the name from the description.
    internal static string Named(Func<string,string> say,string key,string kind){string text=say(key);return text.StartsWith("[")?kind:text;}
    internal static string Motor(Func<string,string> say,Row layout){var kind=Value(layout,"engine");return Named(say,kind==""?"configs.engine_base":"layout.engine_"+kind,kind);}
    internal static string Place(Func<string,string> say,Row layout,Row result,Func<string,string> card){
        if(Whole(Value(layout,"engine")))return say("way.localmaxxer");
        if(Value(layout,"stock")=="True")return say("way.stock");
        if(Value(layout,"engine")=="ollama")return say("configs.ollama");
        var cards=Texts(layout,"cards").Select(card).ToList();var split=Texts(layout,"split").Select(x=>Double.Parse(x,CultureInfo.InvariantCulture)).ToList();double all=split.Sum();
        var text=cards.Count==0?say("layout.memory"):split.Count==cards.Count && all>0?String.Join(" + ",cards.Select((c,i)=>c+" "+Math.Round(100*split[i]/all)+"%")):String.Join(" + ",cards);
        if(cards.Count>0 && (Number(layout,"layers")>0 && Number(layout,"layers")<999 || Number(layout,"experts_out")>0))text+=" + "+say("layout.memory")+(Number(layout,"experts_out")>0?" ("+say("layout.experts")+")":Value(result,"on_cards")==""?"":" "+(100-Number(result,"on_cards"))+"%");
        return text;
    }
    static readonly string[] Told={"layers","experts_out","batch","threads","threads_batch","keep","cache","ahead","dense","talk","pack","eyes","lock","guesser","draft","guess","prio","flash","way","context","engine","build","backend","cards","split","zero","zero_way","stock","probe","think","draft_min","draft_p"};
    internal static string Extras(Func<string,string> say,Row layout,Func<string,string> card){
        var text=new List<string>();foreach(var key in new[]{"layers","experts_out"})if(Number(layout,key)>0 && Number(layout,key)<999)text.Add(say("configs."+key)+" "+Value(layout,key));
        foreach(var key in new[]{"batch","threads","threads_batch","keep","cache","ahead","dense"})if(Value(layout,key)!="" && !(key=="batch" && Value(layout,key)=="512"))text.Add(say("layout."+key)+" "+Value(layout,key));
        foreach(var key in new[]{"talk","pack","eyes","lock"})if(Value(layout,key)!="")text.Add(say("layout."+key));var guesser=Value(layout,"guesser");if(guesser!="")text.Add(guesser=="built"?say("configs.guess_built")+(Value(layout,"draft")==""?"":" ("+card(Value(layout,"draft"))+")"):String.Format(say("configs.guess_card"),guesser.StartsWith("beside")?say("configs.guess_"+guesser):guesser.Substring(guesser.LastIndexOf('/')+1),card(Value(layout,"draft"))));if(Value(layout,"guess")!="")text.Add(say("layout.guess")+" ("+Value(layout,"guess")+")");
        if(Number(layout,"prio")>0)text.Add(say("layout.pick_prio")+": "+say("layout.prio_"+Value(layout,"prio")));
        if(Value(layout,"flash")!="")text.Add(say("layout.flash_"+(Value(layout,"flash")=="1"?"on":Value(layout,"flash")=="0"?"off":Value(layout,"flash"))));if(Value(layout,"way")=="row")text.Add(say("layout.way"));
        // Two different settings never read the same. What has no words of its own is named by its technical name.
        var rest=layout.Where(p=>Array.IndexOf(Told,p.Key)<0 && Value(layout,p.Key)!="").Select(p=>p.Value is System.Collections.IEnumerable && !(p.Value is string) || Value(layout,p.Key).Length>16?p.Key:p.Key+" "+Value(layout,p.Key)).ToArray();
        if(rest.Length>0)text.Add(String.Format(say("layout.fine"),String.Join(", ",rest)));return String.Join(", ",text);
    }
}
