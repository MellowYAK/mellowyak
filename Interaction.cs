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
        if(provider.SelectedIndex!=3 || routerJob!=null || !routerBox.IsVisible)return;
        routerNote.Text=L("router.loading");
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
                await Write(job,new {strings=labels,mode="catalog",provider=3,apiKey=""});
                var line=job.StandardOutput.ReadLineAsync();
                if(await System.Threading.Tasks.Task.WhenAny(line,System.Threading.Tasks.Task.Delay(30000))!=line)throw new TimeoutException();
                if(routerJob!=job)return;
                var reply=json.Deserialize<Event>(await line);
                if(reply.kind!="utility")throw new InvalidOperationException();
                var ids=json.Deserialize<string[]>(reply.text);
                if(ids.Length<2)throw new InvalidOperationException();
                routerList.ItemsSource=ids;
                routerList.SelectedIndex=Array.IndexOf(ids,model.Text.Trim());
                routerNote.Text=String.Format(L("router.loaded"),ids.Length-1);
            }catch(Exception){
                if(routerJob==job)routerNote.Text=L("router.failed");
            }finally{if(routerJob==job)StopRouterList();}
        }
    }
    void RouterSettings(){
        var buttons=Row();
        Add(buttons,L("router.auto"),delegate {model.Text=RouterAuto;routerList.SelectedItem=RouterAuto;});
        Add(buttons,L("router.reload"),LoadRouterList);
        routerBox.Children.Add(buttons);
        routerBox.Children.Add(routerList);
        routerBox.Children.Add(routerNote);
        Add(routerBox,L("router.continue"),delegate {
            DefaultRouter();
            if(String.IsNullOrWhiteSpace(secret.Password)){routerNote.Text=L("chat.manual");secret.Focus();return;}
            Save();
            if(savedPreferences){status.Text=L("desktop.prompt");input.Focus();}
        });
        credentials.Children.Add(routerBox);
        routerList.SelectionChanged+=delegate {
            var value=routerList.SelectedItem as string;
            if(value!=null && provider.SelectedIndex==3 && child==null && model.Text!=value)model.Text=value;
        };
        model.TextChanged+=delegate {
            if(provider.SelectedIndex==3 && (routerList.SelectedItem as string)!=model.Text)
                routerList.SelectedIndex=routerList.Items.IndexOf(model.Text);
        };
        routerBox.IsVisibleChanged+=delegate {
            if(routerBox.IsVisible && routerList.Items.Count<=1)LoadRouterList();
        };
        Closed+=delegate {StopRouterList();};
    }
    void Interaction(){
        settings.Children.Insert(0,provider);
        credentials.Children.Add(new TextBlock{Text=L("provider.key")});
        credentials.Children.Add(secret);
        settings.Children.Insert(1,credentials);
        RouterSettings();
        provider.SelectionChanged+=delegate {
            StopRouterList();routerBox.Visibility=Visibility.Collapsed;routerList.ItemsSource=null;
            secret.Password=ReadKey(provider.SelectedIndex);
            if(provider.SelectedIndex==0){
                credentials.Visibility=Visibility.Collapsed; model.Text=savedLocal??"";
            }else{
                if(credentials.Visibility!=Visibility.Visible) savedLocal=model.Text;
                credentials.Visibility=Visibility.Visible; model.Clear();
            }
            if(provider.SelectedIndex==3){
                DefaultRouter();routerList.ItemsSource=new[]{RouterAuto};routerList.SelectedIndex=0;
                routerBox.Visibility=Visibility.Visible;
            }
            llama.IsEnabled=provider.SelectedIndex==0;
        };
        targetPanel.Children.Add(inputMode);
    }
    bool ConfirmCloud(string mode){
        if(provider.SelectedIndex==0) return true;
        if(mode=="models" || mode=="reset" || mode=="tune" || mode=="results" || mode=="rollback"){status.Text=L("provider.local_only");return false;}
        if(mode!="task" && mode!="chat") return true;
        if(secret.Password.Length==0 || String.IsNullOrWhiteSpace(model.Text)){status.Text=L("provider.key")+" / "+L("provider.model");return false;}
        string fields=L("provider.goal");
        if(mode=="chat" && fileLabel.Text.Length>0)fields+=", "+L("chat.fileContent")+" "+fileLabel.Text;
        if(mode=="task") fields+=", "+L("provider.controls");
        if(mode=="task" && vision.IsChecked==true) fields+=", "+L("provider.image");
        if(memory.IsChecked==true) fields+=", "+L("provider.context");
        return MessageBox.Show(this,String.Format(L("provider.confirm"),provider.SelectedItem,fields),Title,MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)==MessageBoxResult.Yes;
    }
}
