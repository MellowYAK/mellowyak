// User-facing text must use translation keys only, including English. Edit language resources first.
using System;
using System.IO;
using System.Text;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

sealed partial class Yak {
    sealed class CatalogError : Exception { public CatalogError(string text):base(text){} }
    bool showingSetup;
    bool openManagedSetup;
    void ShowManagedSetup(){
        if(showingSetup || child!=null || loading || speech!=null || openingMic)return;
        if(settingsWindow!=null)settingsWindow.Close();
        openManagedSetup=true;
        try{ShowSetup();}finally{openManagedSetup=false;}
    }
    Process setupProcess;
    void SetupEntry(){
        Add(settings,L("setup.open"),ShowSetup);
        Closed+=delegate {StopManaged();};
        Loaded+=delegate {
            if(showingSetup) return;
            try {
                var a=File.ReadAllLines(prefsFile);
                int engine,rank;
                if(a.Length>=14 && a[13]=="1" && Int32.TryParse(a[10],out engine) && engine>=0 && engine<provider.Items.Count){
                    provider.SelectedIndex=engine;
                    model.Text=a[11];managedSelected=a.Length>16 && a[16]=="managed-local-v1" && engine==0 && model.Text==ManagedAlias;DefaultRouter();
                    if(Int32.TryParse(a[12],out rank) && rank>=0 && rank<profile.Items.Count) profile.SelectedIndex=rank;
                    if(engine==0) return;
                    if(secret.Password.Length==0){Open(); ShowSettings(); status.Text=L("setup.session"); secret.Focus();}
                    return;
                }
            } catch(IOException) {} catch(UnauthorizedAccessException) {}
            ShowSetup();
        };
    }
    void CancelSetupJob(){
        if(installCancel!=null)installCancel.Cancel();
        if(managedStarting)StopManaged();
        var p=setupProcess; setupProcess=null;
        if(p!=null) try { if(!p.HasExited) p.Kill(); } catch(Exception) {}
    }
    async Task<string> SetupJob(string python,object payload,TextBlock report,bool probe=false){
        using(var p=new Process()){
            var start=p.StartInfo;
            start.FileName=python; start.Arguments="-I -B -u worker.py";
            start.WorkingDirectory=AppDomain.CurrentDomain.BaseDirectory;
            start.EnvironmentVariables.Remove(DeveloperModeEnv);
            // Setup checks the real provider, also while an outside agent answers the chat.
            start.EnvironmentVariables.Remove("HEY_YAK_BRAIN_URL");start.EnvironmentVariables.Remove("HEY_YAK_BRAIN_TOKEN");
            start.UseShellExecute=false; start.CreateNoWindow=true;
            start.RedirectStandardInput=true; start.RedirectStandardOutput=true;
            start.StandardOutputEncoding=Encoding.UTF8;
            setupProcess=p;
            try {
                p.Start(); await Write(p,payload);
                while(setupProcess==p){
                    var line=p.StandardOutput.ReadLineAsync();
                    if(probe){
                        var wait=Stopwatch.StartNew();
                        while(!line.IsCompleted){
                            if(setupProcess!=p)throw new CatalogError(L("ui.stopped"));
                            if(wait.Elapsed.TotalSeconds>=25)throw new CatalogError(L("probe.timeout"));
                            report.Text=String.Format(L("probe.wait"),(int)wait.Elapsed.TotalSeconds);
                            await Task.WhenAny(line,Task.Delay(500));
                        }
                    }else if(await Task.WhenAny(line,Task.Delay(150000))!=line) break;
                    var raw=await line;
                    if(setupProcess!=p)throw new CatalogError(L("ui.stopped"));
                    if(raw==null) break;
                    var ev=json.Deserialize<Event>(raw);
                    if(ev.kind=="utility") return ev.text;
                    if(ev.kind=="catalogError" && ev.text.Length>0)throw new CatalogError(ev.text);
                    if(ev.kind!="step") break;
                    report.Text=ev.text;
                }
                throw new InvalidOperationException();
            } finally { if(setupProcess==p) CancelSetupJob(); }
        }
    }
    // A role of the chosen colour theme, or a fixed colour for the figure of Yak and drawn scenes.
    static Brush Ink(string role){return role[0]=='#'?(Brush)new BrushConverter().ConvertFromString(role):Palette.Of(role);}
    static TextBlock Copy(string key,double size,string color){
        return new TextBlock {Text=L(key),FontSize=size,Foreground=Ink(color),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,5,0,7)};
    }
    void ShowSetup(){
        if(showingSetup || child!=null || loading || speech!=null || openingMic) return;
        StopWake();showingSetup=true;
        var win=new Window {Owner=this,Title=L("setup.open"),Width=Math.Min(560,SystemParameters.WorkArea.Width),
            Height=Math.Min(710,SystemParameters.WorkArea.Height),WindowStartupLocation=WindowStartupLocation.CenterScreen,
            Background=Ink("Side"),FontFamily=FontFamily,ResizeMode=ResizeMode.CanResize,Topmost=true};
        var page=new StackPanel {Margin=new Thickness(26)};
        win.Content=new ScrollViewer {Content=page,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        var hero=new DockPanel();
        var yak=new Image {Source=frames[0],Width=106,Height=106};
        DockPanel.SetDock(yak,Dock.Right); hero.Children.Add(yak);
        var title=new StackPanel();
        var stage=Copy("setup.start",13,"Danger");
        var heading=Copy("setup.welcome",29,"Text");heading.FontWeight=FontWeights.Bold;
        title.Children.Add(stage);title.Children.Add(heading);hero.Children.Add(title);page.Children.Add(hero);
        var intro=Copy("setup.intro",15,"Soft");page.Children.Add(intro);
        var body=new StackPanel();
        page.Children.Add(new Border {Background=Ink("Page"),CornerRadius=new CornerRadius(18),Padding=new Thickness(18),Child=body});
        var report=Copy("setup.tip",14,"Accent");page.Children.Add(report);
        var footer=Row();page.Children.Add(footer);
        var setupAutomatic=Option("setup.automatic_actions");setupAutomatic.IsChecked=autoApproveActions.IsChecked==true;
        setupAutomatic.Click+=delegate {
            try{
                Directory.CreateDirectory(home);var flag=Path.Combine(home,"auto-approve-actions.flag");
                if(setupAutomatic.IsChecked==true)File.WriteAllText(flag,"1");else File.Delete(flag);
                autoApproveActions.IsChecked=setupAutomatic.IsChecked;
            }catch(Exception){setupAutomatic.IsChecked=autoApproveActions.IsChecked;report.Text=L("ui.cannot_save_preferences");}
        };
        var engine=new ComboBox();
        for(int i=1;i<provider.Items.Count;i++) engine.Items.Add(provider.Items[i]);
        engine.SelectedIndex=Math.Max(0,provider.SelectedIndex-1);
        var key=new PasswordBox {MaxLength=512,Padding=new Thickness(7)};
        key.Password=provider.SelectedIndex>0?secret.Password:ReadKey(1);
        var backend=new ComboBox {ItemsSource=new[]{L("setup.ollama"),L("setup.llama")},SelectedIndex=llama.IsChecked==true?1:0};
        var rank=new ComboBox {ItemsSource=profile.ItemsSource,SelectedIndex=profile.SelectedIndex};
        var name=new ComboBox {IsEditable=true,Text=provider.SelectedIndex==0?model.Text:savedLocal??""};
        var cloudName=new ComboBox {IsEditable=true,IsTextSearchEnabled=false,MaxDropDownHeight=240,Text=provider.SelectedIndex>0?model.Text:"",Padding=new Thickness(7)};
        string[] wizardIds=null,localIds=null;
        bool wizardOpenAI=false;
        var cloudSearch=ModelSearchBox();
        var localSearch=ModelSearchBox();
        Action applyCloudSearch=delegate {
            if(wizardIds==null)return;
            int count=SearchModels(cloudName,wizardIds,cloudSearch.Text,wizardOpenAI,cloudName.Text);
            report.Text=String.Format(L("catalog.matches"),count,wizardIds.Length);
        };
        Action applyLocalSearch=delegate {
            if(localIds==null)return;
            int count=SearchModels(name,localIds,localSearch.Text,false,name.Text);
            report.Text=String.Format(L("catalog.matches"),count,localIds.Length);
        };
        cloudSearch.TextChanged+=delegate {applyCloudSearch();};
        localSearch.TextChanged+=delegate {applyLocalSearch();};
        var routerHint=Copy("router.hint",13,"warnText");
        var autoRow=Row();
        Add(autoRow,L("router.keys"),delegate {KeyPage(report);});
        Add(autoRow,L("router.openai"),delegate {wizardOpenAI=true;applyCloudSearch();});
        Add(autoRow,L("router.all"),delegate {wizardOpenAI=false;applyCloudSearch();});
        Add(autoRow,L("router.auto"),delegate {cloudName.SelectedIndex=-1;cloudName.Text=RouterAuto;});
        Action showAuto=delegate {routerHint.Visibility=autoRow.Visibility=engine.SelectedIndex==2?Visibility.Visible:Visibility.Collapsed;};
        showAuto();engine.SelectionChanged+=delegate {showAuto();};
        var ctx=new TextBox {Text=contextSize.Text,Padding=new Thickness(7)};
        var python=PythonPath();
        var path=Copy("setup.python",12,"Soft");
        Action pathText=delegate {path.Text=File.Exists(python)?python:L("setup.python");};
        pathText();
        engine.SelectionChanged+=delegate {wizardIds=null;wizardOpenAI=false;cloudSearch.Clear();key.Password=ReadKey(engine.SelectedIndex+1);cloudName.ItemsSource=null;cloudName.Text=engine.SelectedIndex==2?RouterAuto:"";};
        backend.SelectionChanged+=delegate {localIds=null;localSearch.Clear();name.ItemsSource=null;name.Text="";rank.Visibility=ctx.Visibility=backend.SelectedIndex==1?Visibility.Collapsed:Visibility.Visible;};
        bool cloud=false;
        Action<bool> busy=delegate(bool on){body.IsEnabled=!on;footer.IsEnabled=!on;};
        var cancel=Add(page,L("ui.stop"),CancelSetupJob);
        cancel.Visibility=Visibility.Collapsed;
        Action<string,Control> field=delegate(string label,Control c){
            var caption=Copy(label,13,"Soft");caption.SetBinding(VisibilityProperty,new System.Windows.Data.Binding("Visibility"){Source=c});
            body.Children.Add(caption);c.MinHeight=32;body.Children.Add(c);
        };
        bool fetching=false;
        Action loadCatalog=async delegate {
            if(fetching || !win.IsVisible || !cloud || !body.IsEnabled || !cloudName.IsVisible)return;
            if(engine.SelectedIndex<0 || String.IsNullOrWhiteSpace(key.Password)){report.Text=L("chat.manual");return;}
            if(!File.Exists(python)){report.Text=L("setup.python");return;}
            if(WrongRouterKey(engine.SelectedIndex+1,key.Password)){report.Text=L("router.wrong");return;}
            string previous=cloudName.Text.Trim();
            fetching=true;busy(true);cancel.Visibility=Visibility.Visible;report.Text=L("task.wait");
            bool loaded=false;
            try{
                string result=await SetupJob(python,new {strings=labels,mode="catalog",provider=engine.SelectedIndex+1,apiKey=engine.SelectedIndex==2?"":key.Password.Trim()},report);
                if(!win.IsVisible)return;
                var ids=json.Deserialize<string[]>(result);
                if(ids==null || ids.Length==0){report.Text=L("catalog.empty");return;}
                wizardIds=ids;cloudName.ItemsSource=ids;
                int index=Array.IndexOf(ids,previous);
                cloudName.SelectedIndex=index>=0?index:0;
                cloudName.Text=ids[cloudName.SelectedIndex];
                applyCloudSearch();loaded=true;
            }catch(CatalogError ex){report.Text=ex.Message;}
            catch(Exception){report.Text=L("setup.failed");}
            finally{busy(false);cancel.Visibility=Visibility.Collapsed;fetching=false;}
            if(loaded && win.IsVisible){cloudName.Focus();cloudName.IsDropDownOpen=true;}
        };
        key.PasswordChanged+=delegate {
            if(!fetching){string current=cloudName.Text;wizardIds=null;cloudName.ItemsSource=null;
                cloudName.Text=engine.SelectedIndex==2 && String.IsNullOrWhiteSpace(current)?RouterAuto:current;report.Text=L("setup.cloud_help");}
        };
        DataObject.AddPastingHandler(key,delegate(object sender,DataObjectPastingEventArgs e){
            if(!e.CommandCancelled)Dispatcher.BeginInvoke(DispatcherPriority.Background,loadCatalog);
        });
        key.KeyDown+=delegate(object sender,System.Windows.Input.KeyEventArgs e){
            if(e.Key==System.Windows.Input.Key.Enter){e.Handled=true;loadCatalog();}
        };
        cloudName.DropDownOpened+=delegate {
            if(wizardIds==null){
                cloudName.IsDropDownOpen=false;
                Dispatcher.BeginInvoke(DispatcherPriority.Background,loadCatalog);
            }
        };
        Action<int> draw=null;
        Action startManaged=delegate {
            busy(true);cancel.Visibility=Visibility.Visible;report.Text=L("task.wait");
            SetupManaged(win,report,delegate {draw(2);},delegate {busy(false);cancel.Visibility=Visibility.Collapsed;});
        };
        draw=delegate(int step){
            body.Children.Clear();footer.Children.Clear();
            heading.Text=L(step==0?"setup.welcome":step==2?"setup.done":cloud?"setup.cloud":"setup.local");
            stage.Text=String.Format(L("setup.stage"),step+1);
            yak.Source=frames[step==2?19:step==1?5:0];
            intro.Text=L(step==0?"setup.intro":step==2?"setup.saved":cloud?"setup.cloud_help":"setup.local_help");
            if(step==0){
                report.Text=L("setup.tip");
                body.Children.Add(Copy("setup.automatic_help",13,"Soft"));
                body.Children.Add(setupAutomatic);
                body.Children.Add(Copy("setup.api_note",14,"Soft"));
                for(int i=0;i<3;i++){
                    int pick=i;
                    var choice=Add(body,engine.Items[i].ToString(),delegate {cloud=true;engine.SelectedIndex=pick;draw(1);});
                    choice.Background=Ink(i==1?"Danger":"Accent");choice.FontSize=17;choice.Height=45;
                }
                var api=Add(body,L("provider.deepseek"),delegate {cloud=true;engine.SelectedIndex=4;draw(1);});
                api.Background=Ink("Accent");api.FontSize=17;api.Height=45;
                Add(body,L("provider.gemini"),delegate {cloud=true;engine.SelectedIndex=3;draw(1);});
                Add(body,L("setup.local"),delegate {cloud=false;draw(1);});
                Add(body,L("local.managed"),startManaged);
                body.Children.Add(Copy("setup.pc_note",13,"Soft"));
                Add(footer,L("setup.later"),delegate {win.Close();});return;
            }
            if(step==2){
                ((ScrollViewer)win.Content).ScrollToTop();
                body.Children.Add(Copy("setup.model",13,"Soft"));
                body.Children.Add(new TextBlock {Text=model.Text,FontSize=20,TextWrapping=TextWrapping.Wrap});
                Add(footer,L("setup.enter"),delegate {win.Close();Open();});return;
            }
            report.Text="";
            if(cloud){
                field("setup.provider",engine);field("provider.key",key);
                Add(body,L("chat.catalog"),loadCatalog);
                body.Children.Add(routerHint);body.Children.Add(autoRow);
                field("catalog.search",cloudSearch);field("provider.model",cloudName);
            } else {
                field("setup.engine",backend);field("catalog.search",localSearch);field("provider.model",name);
                Add(body,L("ui.models"),async delegate {
                    if(!File.Exists(python)){report.Text=L("setup.python");return;}
                    busy(true);report.Text=L("task.wait");
                    try {
                        var result=await SetupJob(python,new {strings=labels,mode="models",llama=backend.SelectedIndex==1},report);
                        var names=result.Split(new[]{(char)10},StringSplitOptions.RemoveEmptyEntries);
                        localIds=names;name.ItemsSource=names;if(names.Length>0)name.SelectedIndex=0;
                        applyLocalSearch();
                    }catch(Exception){report.Text=L("setup.failed");}finally{busy(false);}
                });
                field("setup.profile",rank);field("ui.context",ctx);
                rank.Visibility=ctx.Visibility=backend.SelectedIndex==1?Visibility.Collapsed:Visibility.Visible;
            }
            body.Children.Add(path);
            Add(body,L("ui.choose_trusted_python_3_12"),delegate {
                var file=new Microsoft.Win32.OpenFileDialog {Filter=L("file.python")+"|python.exe"};
                if(file.ShowDialog(win)==true && String.Equals(Path.GetFileName(file.FileName),"python.exe",StringComparison.OrdinalIgnoreCase)){
                    python=file.FileName;pathText();
                }
            });
            Add(footer,L("setup.back"),delegate {draw(0);});
            Action<bool> finishSetup=async delegate(bool skip) {
                string id=(cloud?cloudName.Text:name.Text).Trim();
                if(cloud && engine.SelectedIndex==2 && id.Length==0)id=RouterAuto;
                if(!File.Exists(python)){report.Text=L("setup.python");return;}
                if(id.Length==0 || id.Contains("\n") || id.Contains("\r") || (cloud && String.IsNullOrWhiteSpace(key.Password))){report.Text=L("setup.required");return;}
                if(cloud && WrongRouterKey(engine.SelectedIndex+1,key.Password)){report.Text=L("router.wrong");return;}
                int size;
                if(!cloud && backend.SelectedIndex==0 && (!Int32.TryParse(ctx.Text,out size)||size<512||size>131072)){report.Text=L("studio.range");return;}
                busy(true);cancel.Visibility=Visibility.Visible;report.Text=L("task.wait");
                try {
                    var result=skip?L("probe.skipped"):await SetupJob(python,new {strings=labels,mode=cloud?"probe":"tune",provider=cloud?engine.SelectedIndex+1:0,
                        apiKey=cloud?key.Password.Trim():"",model=id,llama=!cloud && backend.SelectedIndex==1,context=ctx.Text,profile=rank.SelectedIndex},report,cloud);
                    if(!win.IsVisible) return;
                    if(result==L("tune.failed")){report.Text=result;return;}
                    Directory.CreateDirectory(home);
                    if(!String.Equals(python,BundledPython,StringComparison.OrdinalIgnoreCase)){
                        File.WriteAllText(Path.Combine(home,"python-path.txt"),python);
                        selectedPython=python;
                    }
                    managedSelected=false;provider.SelectedIndex=cloud?engine.SelectedIndex+1:0;
                    secret.Password=cloud?key.Password.Trim():""; model.Text=id;
                    if(!cloud){llama.IsChecked=backend.SelectedIndex==1;profile.SelectedIndex=rank.SelectedIndex;if(backend.SelectedIndex==0)contextSize.Text=ctx.Text;}
                    Save();
                    if(!savedPreferences){report.Text=L("ui.cannot_save_preferences");return;}
                    if(cloud){
                        try{StoreProviderKey(provider.SelectedIndex,secret.Password);}
                        catch(Exception){report.Text=L("chat.keyError");return;}
                    }
                    report.Text=result;draw(2);
                }catch(CatalogError ex){report.Text=ex.Message;
                }catch(Exception){report.Text=L("setup.failed");}
                finally {busy(false);cancel.Visibility=Visibility.Collapsed;}
            };
            Add(footer,L(cloud?"setup.connect":"setup.optimize"),delegate {finishSetup(false);});
            if(cloud)Add(footer,L("probe.skip"),delegate {finishSetup(true);});
        };
        win.Closed+=delegate {CancelSetupJob();key.Clear();showingSetup=false;};
        if(openManagedSetup)win.ContentRendered+=delegate {startManaged();};
        draw(0);win.ShowDialog();
    }
}
