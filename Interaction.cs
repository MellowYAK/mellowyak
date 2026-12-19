// User-facing text must use translation keys only, including English. Edit language resources first.
using System;
using System.Windows;
using System.Windows.Controls;

sealed partial class Yak {
    readonly ComboBox provider=new ComboBox { ItemsSource=new[]{L("provider.local"),L("provider.openai"),L("provider.anthropic"),L("provider.router"),L("provider.gemini"),L("provider.deepseek")},SelectedIndex=0 };
    readonly PasswordBox secret=new PasswordBox { MaxLength=512 };
    readonly StackPanel credentials=new StackPanel { Visibility=Visibility.Collapsed };
    readonly ComboBox inputMode=new ComboBox { ItemsSource=new[]{L("mode.silent"),L("mode.active")},SelectedIndex=0 };
    bool shortcut;
    string savedLocal;
    static bool WrongRouterKey(int id,string value){
        return id!=3 && value.Trim().StartsWith("sk-or-",StringComparison.OrdinalIgnoreCase);
    }
    static void KeyPage(TextBlock report){
        try{System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("https://openrouter.ai/settings/keys"){UseShellExecute=true});}
        catch(Exception){report.Text=L("router.hint");}
    }
    static void FilterModels(ComboBox list,string[] ids,bool openAI,TextBlock report){
        if(ids==null || ids.Length<2){report.Text=L("router.first");return;}
        var choices=openAI?Array.FindAll(ids,delegate(string id){return id.StartsWith("openai/",StringComparison.OrdinalIgnoreCase);}):ids;
        if(choices.Length==0){report.Text=L("catalog.empty");return;}
        string previous=list.Text;
        list.ItemsSource=choices;
        list.SelectedIndex=Array.IndexOf(choices,previous);
        if(list.IsEditable && list.SelectedIndex<0)list.Text=previous;
        list.Focus();list.IsDropDownOpen=true;
    }
    string[] routerIds;
    const string RouterAuto="openrouter/auto";
    readonly StackPanel routerBox=new StackPanel {Visibility=Visibility.Collapsed};
    readonly ComboBox routerList=new ComboBox {MaxDropDownHeight=235,IsTextSearchEnabled=true,MinHeight=28};
    readonly TextBlock routerNote=new TextBlock {TextWrapping=TextWrapping.Wrap,Margin=new Thickness(2)};
    System.Diagnostics.Process routerJob;
    void DefaultRouter(){
        if(provider.SelectedIndex==3 && String.IsNullOrWhiteSpace(model.Text))model.Text=RouterAuto;
    }
    void StopRouterList(){
        var old=routerJob;routerJob=null;
        if(old!=null)try{if(!old.HasExited)old.Kill();}catch(Exception){}
    }
    async void LoadRouterList(){
        int selected=provider.SelectedIndex;
        if(selected<=0 || routerJob!=null || !routerBox.IsVisible)return;
        if(WrongRouterKey(selected,secret.Password)){routerNote.Text=L("router.wrong");return;}
        if(selected!=3 && String.IsNullOrWhiteSpace(secret.Password)){routerNote.Text=L("chat.manual");return;}
        routerNote.Text=L(selected==3?"router.loading":"task.wait");
        using(var job=new System.Diagnostics.Process()){
            routerJob=job;
            try{
                var start=job.StartInfo;
                start.FileName=PythonPath();start.Arguments="-I -B -u worker.py";
                start.WorkingDirectory=AppDomain.CurrentDomain.BaseDirectory;
                start.UseShellExecute=false;start.CreateNoWindow=true;
                start.RedirectStandardInput=true;start.RedirectStandardOutput=true;
                start.StandardOutputEncoding=System.Text.Encoding.UTF8;
                job.Start();
                await Write(job,new {strings=labels,mode="catalog",provider=selected,apiKey=selected==3?"":secret.Password.Trim()});
                var line=job.StandardOutput.ReadLineAsync();
                if(await System.Threading.Tasks.Task.WhenAny(line,System.Threading.Tasks.Task.Delay(30000))!=line)throw new TimeoutException();
                if(routerJob!=job)return;
                var reply=json.Deserialize<Event>(await line);
                if(reply.kind=="catalogError"){routerNote.Text=reply.text;return;}
                if(reply.kind!="utility")throw new InvalidOperationException();
                var ids=json.Deserialize<string[]>(reply.text);
                if(ids.Length==0){routerNote.Text=L("catalog.empty");return;}
                routerIds=ids;routerList.ItemsSource=ids;
                routerList.SelectedIndex=Array.IndexOf(ids,model.Text.Trim());
                routerNote.Text=selected==3?String.Format(L("router.loaded"),ids.Length-1):String.Format(L("catalog.count"),ids.Length);
            }catch(Exception){
                if(routerJob==job)routerNote.Text=L(selected==3?"router.failed":"setup.failed");
            }finally{if(routerJob==job)StopRouterList();}
        }
    }
    void RouterSettings(){
        var buttons=Row();
        var autoButton=Add(buttons,L("router.auto"),delegate {model.Text=RouterAuto;routerList.SelectedItem=RouterAuto;});
        Add(buttons,L("router.reload"),LoadRouterList);
        var links=Row();
        Add(links,L("router.keys"),delegate {KeyPage(routerNote);});
        Add(links,L("router.openai"),delegate {FilterModels(routerList,routerIds,true,routerNote);});
        Add(links,L("router.all"),delegate {FilterModels(routerList,routerIds,false,routerNote);});
        var hint=new TextBlock {Text=L("router.hint"),TextWrapping=TextWrapping.Wrap};
        routerBox.Children.Add(hint);
        provider.SelectionChanged+=delegate {
            hint.Visibility=links.Visibility=autoButton.Visibility=provider.SelectedIndex==3?Visibility.Visible:Visibility.Collapsed;
        };
        secret.PasswordChanged+=delegate {
            if(provider.SelectedIndex!=3){StopRouterList();routerIds=null;routerList.ItemsSource=null;routerNote.Text=L("router.first");}
        };
        DataObject.AddPastingHandler(secret,delegate(object sender,DataObjectPastingEventArgs e){
            if(provider.SelectedIndex>0 && provider.SelectedIndex!=3 && !e.CommandCancelled)
                Dispatcher.BeginInvoke(new Action(LoadRouterList));
        });
        routerBox.Children.Add(links);
        routerBox.Children.Add(buttons);
        routerBox.Children.Add(routerList);
        routerBox.Children.Add(routerNote);
        Add(routerBox,L("router.continue"),delegate {
            DefaultRouter();
            if(String.IsNullOrWhiteSpace(secret.Password)){routerNote.Text=L("chat.manual");secret.Focus();return;}
            if(WrongRouterKey(provider.SelectedIndex,secret.Password)){routerNote.Text=L("router.wrong");return;}
            if(String.IsNullOrWhiteSpace(model.Text)){routerNote.Text=L("provider.model");return;}
            Save();
            if(savedPreferences){
                try{StoreProviderKey(provider.SelectedIndex,secret.Password);status.Text=L("chat.stored");input.Focus();}
                catch(Exception){routerNote.Text=L("chat.keyError");status.Text=routerNote.Text;}
            }
        });
        credentials.Children.Add(routerBox);
        routerList.SelectionChanged+=delegate {
            var value=routerList.SelectedItem as string;
            if(value!=null && provider.SelectedIndex>0 && child==null && model.Text!=value)model.Text=value;
        };
        model.TextChanged+=delegate {
            if(provider.SelectedIndex>0 && (routerList.SelectedItem as string)!=model.Text)
                routerList.SelectedIndex=routerList.Items.IndexOf(model.Text);
        };
        routerBox.IsVisibleChanged+=delegate {
            if(routerBox.IsVisible && routerList.Items.Count<=1)LoadRouterList();
        };
        Closed+=delegate {StopRouterList();};
    }
    readonly CheckBox askActions=Option("agent.ask"),agentTools=Option("agent.tools"),directTools=Option("agent.direct");
    readonly CheckBox askCloud=Option("cloud.ask");
    void Interaction(){
        var flag=System.IO.Path.Combine(home,"confirm-cloud.flag");
        askCloud.IsChecked=System.IO.File.Exists(flag);
        askCloud.Click+=delegate {
            try{
                System.IO.Directory.CreateDirectory(home);
                if(askCloud.IsChecked==true)System.IO.File.WriteAllText(flag,"1");
                else System.IO.File.Delete(flag);
            }catch(Exception){askCloud.IsChecked=System.IO.File.Exists(flag);status.Text=L("ui.cannot_save_preferences");}
        };
        var actionFlag=System.IO.Path.Combine(home,"confirm-actions.flag");
        askActions.IsChecked=System.IO.File.Exists(actionFlag);
        askActions.Click+=delegate {
            try{
                System.IO.Directory.CreateDirectory(home);
                if(askActions.IsChecked==true)System.IO.File.WriteAllText(actionFlag,"1");
                else System.IO.File.Delete(actionFlag);
            }catch(Exception){askActions.IsChecked=System.IO.File.Exists(actionFlag);status.Text=L("ui.cannot_save_preferences");}
        };
        settings.Children.Insert(0,directTools);
        settings.Children.Insert(0,agentTools);
        settings.Children.Insert(0,askActions);
        settings.Children.Insert(0,askCloud);
        settings.Children.Insert(1,new TextBlock {Text=L("cloud.notice"),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4)});
        settings.Children.Insert(0,provider);
        credentials.Children.Add(new TextBlock{Text=L("provider.key")});
        credentials.Children.Add(secret);
        settings.Children.Insert(1,credentials);
        RouterSettings();
        provider.SelectionChanged+=delegate {
            StopRouterList();routerIds=null;routerBox.Visibility=Visibility.Collapsed;routerList.ItemsSource=null;
            secret.Password=ReadKey(provider.SelectedIndex);
            if(provider.SelectedIndex==0){
                credentials.Visibility=Visibility.Collapsed; model.Text=savedLocal??"";
            }else{
                if(credentials.Visibility!=Visibility.Visible) savedLocal=model.Text;
                credentials.Visibility=Visibility.Visible; model.Clear();
            }
            if(provider.SelectedIndex==3){
                DefaultRouter();routerList.ItemsSource=new[]{RouterAuto};routerList.SelectedIndex=0;
            }
            if(provider.SelectedIndex>0)routerBox.Visibility=Visibility.Visible;
            llama.IsEnabled=provider.SelectedIndex==0;
        };
        targetPanel.Children.Add(inputMode);
    }
    bool ConfirmCloud(string mode){
        if(provider.SelectedIndex==0) return true;
        if(mode=="models" || mode=="reset" || mode=="tune" || mode=="results" || mode=="rollback"){status.Text=L("provider.local_only");return false;}
        if(mode!="task" && mode!="chat") return true;
        if(WrongRouterKey(provider.SelectedIndex,secret.Password)){status.Text=L("router.wrong");return false;}
        if(secret.Password.Length==0 || String.IsNullOrWhiteSpace(model.Text)){status.Text=L("provider.key")+" / "+L("provider.model");return false;}
        if(askCloud.IsChecked!=true)return true;
        string fields=L("provider.goal");
        if(mode=="chat" && fileLabel.Text.Length>0)fields+=", "+L("chat.fileContent")+" "+fileLabel.Text;
        if(mode=="task" || (mode=="chat" && linkedWindow!=0 && fileLabel.Text.Length==0 && readOnlyMode.IsChecked!=true)) fields+=", "+L("provider.controls");
        if(mode=="task" && vision.IsChecked==true) fields+=", "+L("provider.image");
        if(mode=="chat" && fileLabel.Text.Length==0 && readOnlyMode.IsChecked!=true && (recentGoals.Count>0 || lastTarget.Length>0))fields+=", "+L("desk.recent");
        if(mode=="chat" && agentTools.IsChecked==true)fields+=", "+L("agent.schemas");
        if(memory.IsChecked==true) fields+=", "+L("provider.context");
        return MessageBox.Show(this,String.Format(L("provider.confirm"),provider.SelectedItem,fields),Title,MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)==MessageBoxResult.Yes;
    }
}
