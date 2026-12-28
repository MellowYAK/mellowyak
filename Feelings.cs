// User-facing text must use translation keys only, including English. Edit language resources first.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows.Controls;

// The character has feelings. It is hurt or angry when it is insulted, and disappointed when a task fails. It decides by itself how long that lasts, it grows less with time and with a pleasant talk, and it always ends.
// Feelings change only the face, the movements and a few words of its own. Every request is carried out exactly as before.
partial class Yak {
    public sealed class Temper {public double hurt {get;set;} public bool angry {get;set;} public DateTime since {get;set;} public DateTime until {get;set;} public DateTime last {get;set;} public int insults {get;set;} public int sorry {get;set;}}
    Temper temper=new Temper();string feelingAnswer="",sighAct="";
    readonly CheckBox feelings=Option("feel.setting");
    string TemperFile {get{return System.IO.Path.Combine(home,"personality.json");}}
    bool Hurt {get{return feelings.IsChecked==true && temper.until>DateTime.UtcNow;}}
    static readonly string[] SourWhims={"sulk","offended","angry_look","look_around","sulk"},Letdowns={"mood_sigh","disappointed","annoyed","facepalm"};
    void BuildFeelings(){
        string off=System.IO.Path.Combine(home,"feelings-off.flag");feelings.IsChecked=!File.Exists(off);
        feelings.Click+=delegate {try{Directory.CreateDirectory(home);if(feelings.IsChecked==true)File.Delete(off);else File.WriteAllText(off,"1");}catch(Exception ex){HostLog(ex.GetType().Name);}};
        try{if(File.Exists(TemperFile))temper=new JavaScriptSerializer().Deserialize<Temper>(File.ReadAllText(TemperFile))??new Temper();}catch(Exception ex){HostLog(ex.GetType().Name);temper=new Temper();}
        // No feeling outlasts two days, whatever the file says.
        if(temper.until>DateTime.UtcNow.AddDays(2))temper.until=DateTime.UtcNow.AddDays(2);
    }
    void KeepTemper(){try{Directory.CreateDirectory(home);File.WriteAllText(TemperFile,new JavaScriptSerializer().Serialize(temper));}catch(Exception ex){HostLog(ex.GetType().Name);}}
    static bool Holds(string said,string kind){
        foreach(var language in new[]{"he","en","ru"}){object found;if(Spoken.TryGetValue("feelings."+language+"."+kind,out found) && ((object[])found).Any(x=>said.Contains(" "+(string)x+" ")))return true;}
        return false;
    }
    string InTongue(string key,string text){string own="he."+key;return Regex.IsMatch(text,"[\u0590-\u05FF]") && labels.ContainsKey(own)?L(own):L(key);}
    /// <summary>What the person's message does to the character. Only words that are meant for it count: a longer message, a quotation or a request to write something is a task.</summary>
    void Feel(string text){
        feelingAnswer="";if(feelings.IsChecked!=true || text.Length>160)return;
        int words=Regex.Matches(text,@"\w+").Count;string said=" "+String.Join(" ",Regex.Matches(text.ToLowerInvariant(),@"\w+").Cast<Match>().Select(m=>m.Value))+" ";
        bool quoted=Regex.IsMatch(text,"[\"\u201C\u201D\u00AB]") || Holds(said,"task"),strong=Holds(said,"strong"),mild=Holds(said,"mild"),alone=words<=6;DateTime now=DateTime.UtcNow;
        if(!quoted && words<=12 && (strong || mild) && !Holds(said,"not")){
            bool before=Hurt;if((now-temper.last).TotalHours>24)temper.insults=0;
            temper.insults++;temper.hurt=(before?temper.hurt:0)+(strong?1:.35)*(1+.25*Math.Min(4,temper.insults-1));temper.last=now;if(!before){temper.since=now;temper.sorry=0;}
            // It decides by itself: from a few minutes for a small word up to two days for many hard ones.
            double low=temper.hurt<.5?4:temper.hurt<1.3?15:temper.hurt<2.4?120:720,high=temper.hurt<.5?15:temper.hurt<1.3?90:temper.hurt<2.4?600:2880;
            var end=now.AddMinutes(low+(high-low)*chance.NextDouble()*chance.NextDouble());if(!before || end>temper.until)temper.until=end;
            temper.angry=temper.hurt>=.5 && chance.Next(2)==0;KeepTemper();HostLog("feeling_hurt");Perform(temper.angry?"angry_look":"offended");
            if(alone)feelingAnswer=InTongue((temper.angry?"feel.angry":"feel.hurt")+(1+chance.Next(3)),text);
        }
        else if(!quoted && Hurt && Holds(said,"sorry")){
            temper.sorry++;
            // After something heavy that was only just said, the first apology may not be enough yet.
            if(temper.hurt>=2.4 && temper.sorry==1 && (now-temper.last).TotalMinutes<3){temper.until=now.AddMinutes(3+chance.Next(8));KeepTemper();if(alone)feelingAnswer=InTongue("feel.moment",text);return;}
            Forgive();if(alone)feelingAnswer=InTongue("feel.forgive"+(1+chance.Next(3)),text);
        }
        else if(Hurt && Holds(said,"kind"))Soften(.35);
    }
    void Soften(double left){temper.until=DateTime.UtcNow.AddMinutes((temper.until-DateTime.UtcNow).TotalMinutes*left);temper.hurt*=left;KeepTemper();}
    void Forgive(){temper.until=DateTime.UtcNow;temper.hurt=0;temper.angry=false;KeepTemper();HostLog("feeling_forgiven");Perform("shy");}
    // A task that went well mends a little. A task that failed is a disappointment, each time shown in another way.
    void FeelResult(Mood next){
        if(next==Mood.Sigh)sighAct=feelings.IsChecked==true?Letdowns[chance.Next(Letdowns.Length)]:"";
        else if(next==Mood.Happy && Hurt && feelingAnswer.Length==0)Soften(.8);
    }
    void FeelTick(){
        if(temper.hurt<=0 || temper.until>DateTime.UtcNow || child!=null)return;
        bool recent=(DateTime.UtcNow-temper.until).TotalMinutes<10;Forgive();if(recent && feelings.IsChecked==true && !card.IsVisible)BuildBubble(L("app.name"),L("feel.over"),"",false);
    }
}
