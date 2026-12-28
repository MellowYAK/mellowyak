// User-facing text must use translation keys only, including English. Edit language resources first.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

// The expert team: which expert plans, looks, finds facts, writes and checks. The person chooses, and tries each one here.
sealed partial class Yak {
    // Each role, what can do it here, and the choice as long as the person made none. The worker has the same table in ROLE_EXPERTS.
    static readonly string[][] TeamRoles={
        new[]{"planner","auto","auto","google","chatgpt","local"},
        new[]{"navigator","auto","auto","google","chatgpt","local"},
        new[]{"eye","google","google","local"},
        new[]{"researcher","auto","auto","google","chatgpt","local"},
        new[]{"writer","auto","auto","chatgpt","google","local"},
        new[]{"checker","auto","auto","chatgpt","google","off"}};
    readonly CheckBox expertsOnly=Option("team.only"),expertTeacher=Option("team.teacher");
    readonly Dictionary<string,string> expertRoles=TeamRoles.ToDictionary(r=>r[0],r=>r[1]);
    bool teamTrying,teamFilling;
    string TeamFile {get {return Path.Combine(home,"expert-team.json");}}
    void LoadTeam(){
        try{
            if(!File.Exists(TeamFile))return;
            var kept=json.Deserialize<Dictionary<string,object>>(File.ReadAllText(TeamFile));if(kept==null)return;
            foreach(var role in TeamRoles){var chosen=Part(kept,role[0]);if(role.Skip(2).Contains(chosen))expertRoles[role[0]]=chosen;}
            object only;expertsOnly.IsChecked=kept.TryGetValue("only",out only) && only is bool && (bool)only;
            object taught;expertTeacher.IsChecked=!(kept.TryGetValue("teacher",out taught) && taught is bool && !(bool)taught);
        }catch(Exception ex){HostLog(ex.GetType().Name);}
    }
    bool SaveTeam(){
        try{
            var kept=expertRoles.ToDictionary(r=>r.Key,r=>(object)r.Value);kept["only"]=expertsOnly.IsChecked==true;kept["teacher"]=expertTeacher.IsChecked==true;
            Directory.CreateDirectory(home);File.WriteAllText(TeamFile,json.Serialize(kept));return true;
        }catch(Exception){status.Text=L("ui.cannot_save_preferences");return false;}
    }
    /// <summary>The model on this computer takes no part, so it is not loaded either.</summary>
    bool WithoutModel {get {return expertsOnly.IsChecked==true && provider.SelectedIndex==0 && !OutsideBrain;}}
    UIElement[] TeamSettings(){
        expertTeacher.IsChecked=true;LoadTeam();
        var parts=new List<UIElement> {Note("team.help"),expertsOnly,Note("team.only_help"),expertTeacher,Note("team.teacher_help")};
        AutomationProperties.SetHelpText(expertTeacher,L("team.teacher_help"));
        expertTeacher.Click+=delegate {if(!SaveTeam())expertTeacher.IsChecked=expertTeacher.IsChecked!=true;};
        AutomationProperties.SetHelpText(expertsOnly,L("team.only_help"));
        expertsOnly.Click+=delegate {if(!SaveTeam())expertsOnly.IsChecked=expertsOnly.IsChecked!=true;};
        foreach(var one in TeamRoles){
            var role=one[0];var name=L("team."+role);
            var pick=new ComboBox {MinHeight=44};AutomationProperties.SetName(pick,name);AutomationProperties.SetHelpText(pick,L("team."+role+"_help"));
            foreach(var value in one.Skip(2)){var item=new ComboBoxItem {Content=L("team.by_"+value),Tag=value,MinHeight=40};AutomationProperties.SetName(item,L("team.by_"+value));pick.Items.Add(item);if(value==expertRoles[role])pick.SelectedItem=item;}
            pick.SelectionChanged+=delegate {
                if(teamFilling)return;
                var before=expertRoles[role];expertRoles[role]=Picked(pick);
                if(SaveTeam())return;
                expertRoles[role]=before;teamFilling=true;foreach(ComboBoxItem item in pick.Items)if((string)item.Tag==before)pick.SelectedItem=item;teamFilling=false;
            };
            parts.Add(new TextBlock {Text=name,FontSize=15,FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap,Foreground=Ink("Text"),Margin=new Thickness(4,10,4,2)});parts.Add(pick);parts.Add(Note("team."+role+"_help"));
            var row=new WrapPanel();var told=Words("",14,InkSoft);told.Margin=new Thickness(4,4,0,4);told.Visibility=Visibility.Collapsed;Say(told);
            var press=Press(row,"team.try",Role.Quiet,delegate {TryExpert(role,told);});press.MinHeight=44;AutomationProperties.SetName(press,L("team.try")+": "+name);
            parts.Add(row);parts.Add(told);
        }
        return parts.ToArray();
    }
    async void TryExpert(string role,TextBlock told){
        Action<string> tell=delegate(string text){told.Text=text;told.Visibility=Visibility.Visible;};
        if(teamTrying || child!=null){tell(L("team.busy"));return;}
        if(askGoogle.IsChecked!=true){tell(L("team.switched_off"));return;}
        teamTrying=true;tell(L("team.trying"));
        try{
            using(var job=new Process()){
                var start=job.StartInfo;start.FileName=PythonPath();start.Arguments="-I -B -u worker.py";start.WorkingDirectory=AppDomain.CurrentDomain.BaseDirectory;
                start.EnvironmentVariables.Remove(DeveloperModeEnv);start.UseShellExecute=false;start.CreateNoWindow=true;start.RedirectStandardInput=true;start.RedirectStandardOutput=true;start.StandardOutputEncoding=Encoding.UTF8;
                job.Start();
                try{
                    await Write(job,new {strings=labels,mode="expertTry",role=role,expertRoles=expertRoles,googleAdvisor=true});
                    var end=Task.Delay(100000);string line;Dictionary<string,object> reply=null;
                    while(reply==null){
                        var next=job.StandardOutput.ReadLineAsync();
                        if(await Task.WhenAny(next,end)!=next)throw new TimeoutException();
                        line=await next;if(line==null)throw new IOException();
                        var ev=json.Deserialize<Event>(line);
                        if(ev.kind=="utility")reply=json.Deserialize<Dictionary<string,object>>(ev.text);
                        else if(ev.kind=="error" || ev.kind=="providerError" || ev.kind=="blocked" || ev.kind=="dependency")throw new InvalidOperationException();
                    }
                    var who=Part(reply,"expert");
                    tell(who.Length>0?String.Format(L("team.tried"),who,Part(reply,"seconds")):L("team.why_"+Part(reply,"why")));
                    // The worker still closes the page that it opened.
                    await Task.WhenAny(Task.Run(delegate {job.WaitForExit(6000);}),end);
                }finally{try{if(!job.HasExited)job.Kill();}catch(Exception){}}
            }
        }catch(Exception ex){HostLog(ex.GetType().Name);tell(L("team.why_none"));}
        finally{teamTrying=false;}
    }
}
