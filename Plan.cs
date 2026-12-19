// User-facing text must use translation keys only, including English. Edit language resources first.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;

sealed partial class Yak {
    public sealed class PlanStep {
        public string Id {get;set;}
        public string Goal {get;set;}
        public string Expected {get;set;}
        public string App {get;set;}
        public bool Safe {get;set;}
        public bool Review {get;set;}
    }
    public sealed class PlanData {
        public string Revision {get;set;}
        public int Completed {get;set;}
        public List<PlanStep> Steps {get;set;}
    }
    Button pauseStep;
    readonly Expander planPanel=new Expander {Header=L("plan.title"),Margin=new Thickness(4)};
    readonly TextBlock planInfo=new TextBlock {TextWrapping=TextWrapping.Wrap,MaxHeight=76};
    readonly StackPanel planCommands=Row(),planReview=Row();
    PlanData plan;
    string executingStep;
    FileStream planLease;
    void ReleasePlan(){
        if(planLease!=null){planLease.Dispose();planLease=null;}
        executingStep=null;
    }
    bool BeginStep(){
        if(!requestingStep)return true;
        if(plan.Steps.Count==0 || plan.Steps[0].Review || TargetApp()!=plan.Steps[0].App)return false;
        try {
            planLease=new FileStream(PlanPath+".run",FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
            if(!UpdatePlan(delegate(PlanData d){d.Steps[0].Review=true;})){ReleasePlan();return false;}
            executingStep=plan.Steps[0].Id;
            return true;
        }catch(Exception){ReleasePlan();status.Text=L("plan.error");return false;}
    }
    bool requestingStep;
    string PlanPath {get {return Path.Combine(home,"plan.bin");}}
    PlanData ReadPlan(){
        if(!File.Exists(PlanPath))return new PlanData {Steps=new List<PlanStep>()};
        var bytes=ProtectedData.Unprotect(File.ReadAllBytes(PlanPath),null,DataProtectionScope.CurrentUser);
        var data=json.Deserialize<PlanData>(Encoding.UTF8.GetString(bytes));
        if(data==null || data.Steps==null || data.Steps.Count>40 || data.Completed<0) throw new InvalidDataException();
        return data;
    }
    void ShowPlan(){
        bool any=plan.Steps.Count>0;
        bool review=any && plan.Steps[0].Review;
        planPanel.Header=String.Format(L("plan.count"),plan.Completed,plan.Steps.Count);
        planCommands.Visibility=any && !review?Visibility.Visible:Visibility.Collapsed;
        planReview.Visibility=review?Visibility.Visible:Visibility.Collapsed;
        planInfo.Text=any?String.Format(L(review?"plan.review":"plan.next"),plan.Steps[0].App,plan.Steps[0].Goal):L("plan.help");
        planInfo.ToolTip=planInfo.Text;
    }
    bool UpdatePlan(Action<PlanData> edit){
        try {
            Directory.CreateDirectory(home);
            using(var idle=planLease==null?new FileStream(PlanPath+".run",FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None):null)
            using(var gate=new FileStream(PlanPath+".lock",FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None)){
                var current=ReadPlan();
                if(plan==null || current.Revision!=plan.Revision){
                    plan=current;ShowPlan();status.Text=L("plan.refresh");return false;
                }
                edit(current);
                current.Revision=Guid.NewGuid().ToString("N");
                var payload=ProtectedData.Protect(Encoding.UTF8.GetBytes(json.Serialize(current)),null,DataProtectionScope.CurrentUser);
                string tmp=PlanPath+".new";
                using(var stream=new FileStream(tmp,FileMode.Create,FileAccess.Write,FileShare.None)){
                    stream.Write(payload,0,payload.Length);stream.Flush(true);
                }
                if(File.Exists(PlanPath)) File.Replace(tmp,PlanPath,null);
                else File.Move(tmp,PlanPath);
                plan=current;
            }
            ShowPlan();return true;
        } catch(Exception){ status.Text=L("plan.error");return false; }
    }
    string TargetApp(){
        var item=windows.SelectedItem as ComboBoxItem;
        if(item==null)return null;
        var target=(Tuple<long,int,string,long>)item.Tag;
        try {
            using(var proc=System.Diagnostics.Process.GetProcessById(target.Item2)){
                if(proc.MainWindowHandle.ToInt64()!=target.Item1 || proc.MainWindowTitle!=target.Item3 || proc.StartTime.ToFileTimeUtc()!=target.Item4)return null;
                return proc.ProcessName;
            }
        }catch(Exception){return null;}
    }
    void QueueStep(){
        var app=TargetApp();
        if(app==null || String.IsNullOrWhiteSpace(input.Text)){status.Text=L("plan.select");return;}
        if(plan.Steps.Count>=40){status.Text=L("plan.full");return;}
        var step=new PlanStep{Id=Guid.NewGuid().ToString("N"),App=app,Goal=input.Text,Expected=criterion.Text,Safe=readOnlyMode.IsChecked==true};
        if(UpdatePlan(delegate(PlanData d){d.Steps.Add(step);})){
            input.Clear();criterion.Clear();windows.SelectedIndex=-1;status.Text=L("plan.added");
        }
    }
    void RunNext(){
        if(plan.Steps.Count==0 || plan.Steps[0].Review || child!=null)return;
        var step=plan.Steps[0];
        if(TargetApp()!=step.App){status.Text=String.Format(L("plan.target"),step.App);return;}
        var item=(ComboBoxItem)windows.SelectedItem;
        if(autoApproveActions.IsChecked!=true && askActions.IsChecked==true && MessageBox.Show(this,String.Format(L("plan.confirm"),item.Content,step.Goal,step.Expected),Title,
            MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
        if(TargetApp()!=step.App || windows.SelectedItem!=item)return;
        if(step.Safe)readOnlyMode.IsChecked=true;
        input.Text=step.Goal;criterion.Text=step.Expected;
        requestingStep=true;
        try {Execute("task");} finally {requestingStep=false;}
    }
    void ResolveStep(bool complete){
        if(plan.Steps.Count==0 || !plan.Steps[0].Review)return;
        if(MessageBox.Show(this,L(complete?"plan.verified":"plan.replace"),Title,MessageBoxButton.YesNo,
            MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
        var old=plan.Steps[0];
        string app=TargetApp();
        if(!complete && (String.IsNullOrWhiteSpace(input.Text) || input.Text.Trim()==old.Goal.Trim() || app==null)){
            status.Text=L("plan.edit");return;
        }
        if(!UpdatePlan(delegate(PlanData d){if(complete){d.Steps.RemoveAt(0);d.Completed++;}
            else d.Steps[0]=new PlanStep {Id=Guid.NewGuid().ToString("N"),Goal=input.Text,App=app,Expected=criterion.Text,Safe=old.Safe || readOnlyMode.IsChecked==true};}))return;
        windows.SelectedIndex=-1;input.Clear();criterion.Clear();
        if(!complete)status.Text=L("plan.added");
        else status.Text=L("plan.recorded");
        RefreshTargets();
    }
    void InitPlan(){
        var content=new StackPanel();planPanel.Content=content;
        var bar=Row();content.Children.Add(bar);
        Add(bar,L("plan.add"),QueueStep);
        Add(bar,L("plan.list"),delegate {
            try {plan=ReadPlan();ShowPlan();} catch(Exception){status.Text=L("plan.error");return;}
            var listing=new StringBuilder();
            foreach(var step in plan.Steps)listing.AppendLine(String.Format(L("plan.item"),step.App,step.Goal,step.Expected));
            status.Text=listing.Length==0?L("plan.help"):listing.ToString();
        });
        Add(bar,L("plan.clear"),delegate {
            if(MessageBox.Show(this,L("plan.erase"),Title,MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)==MessageBoxResult.Yes)
                if(UpdatePlan(delegate(PlanData d){d.Completed=0;d.Steps.Clear();}))status.Text=L("plan.help");
        });
        Add(content,L("plan.evidence"),delegate {
            if(plan.Steps.Count>0)Execute("stepHistory");
        });
        content.Children.Add(planInfo);content.Children.Add(planCommands);content.Children.Add(planReview);
        Add(planCommands,L("plan.run"),RunNext);
        Add(planReview,L("plan.done"),delegate {ResolveStep(true);});
        Add(planReview,L("plan.remaining"),delegate {ResolveStep(false);});
        workTools.Children.Add(planPanel);
        pauseStep=Add(pane,L("plan.pause"),Stop);
        pauseStep.Visibility=Visibility.Collapsed;
        try {plan=ReadPlan();ShowPlan();planPanel.IsExpanded=plan.Steps.Count>0;}
        catch(Exception){planInfo.Text=L("plan.error");planPanel.IsEnabled=false;}
    }
}
