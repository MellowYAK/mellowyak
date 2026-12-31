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
    // Filter the full cached catalog without changing a manually selected model ID.
    static bool FreeModel(string id){return id!=null && (id.EndsWith(":free",StringComparison.Ordinal) && !id.StartsWith("~") || id==RouterFree);}
    static int SearchModels(ComboBox list,string[] ids,string search,bool openAI,string selected,bool free=false){
        string query=(search??"").Trim();
        string[] matches=Array.FindAll(ids??new string[0],delegate(string id){
            return (!free || FreeModel(id)) && (!openAI || id.StartsWith("openai/",StringComparison.OrdinalIgnoreCase)) &&
                (query.Length==0 || id.IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0);
        });
        string previous=selected??list.Text;
        list.ItemsSource=matches;
        list.SelectedIndex=Array.IndexOf(matches,previous);
        if(list.IsEditable && list.SelectedIndex<0)list.Text=previous;
        return matches.Length;
    }
    static TextBox ModelSearchBox(){
        return new TextBox {MinHeight=28,Padding=new Thickness(5),Margin=new Thickness(0,2,0,4),
            ToolTip=L("catalog.search")};
    }
    static void ModelSearchCaption(Panel parent,TextBox box){
        parent.Children.Add(new TextBlock {Text=L("catalog.search"),TextWrapping=TextWrapping.Wrap});
        parent.Children.Add(box);
    }
    string[] routerIds;
    bool routerOpenAI,routerFree,routerFiltering;
    readonly TextBox routerSearch=ModelSearchBox();
    void ApplyRouterModelSearch(){
        if(routerIds==null)return;
        routerFiltering=true;
        try{
            int count=SearchModels(routerList,routerIds,routerSearch.Text,routerOpenAI,model.Text.Trim(),provider.SelectedIndex==3 && routerFree);
            routerNote.Text=freeReleased?L("free.released"):provider.SelectedIndex==3 && routerFree?String.Format(L("free.list"),count):String.Format(L("catalog.matches"),count,routerIds.Length);
            var free=Array.FindAll(routerIds,FreeModel);freePick.ItemsSource=free;freePick.SelectedItem=model.Text.Trim();freeNote.Text=String.Format(L("free.list"),free.Length);
        }finally{routerFiltering=false;}
    }
    const string RouterAuto="openrouter/auto",RouterFree="openrouter/free";
    readonly CheckBox freeOnly=Option("free.only");readonly ComboBox freePick=new ComboBox {MaxDropDownHeight=320,MinHeight=44,Margin=new Thickness(0,6,0,4)};
    // The list always holds every model. Choosing one that may cost money turns the free-only rule off in plain sight, a free one turns it on again. Kept with the settings.
    bool freeReleased;
    void ShowFreePart(){freePick.Visibility=freeNote.Visibility=freeOnly.IsChecked==true?Visibility.Visible:Visibility.Collapsed;}
    void KeepFreeOnly(){if(freeOnly.IsChecked==true)System.IO.File.WriteAllText(FreeOnlyPath,"1");else System.IO.File.Delete(FreeOnlyPath);freeReleased=false;}
    void FreeRule(){
        if(settings.Visibility!=Visibility.Visible)return;
        string id=model.Text.Trim();bool router=provider.SelectedIndex==3;
        if(router && id.Length>0 && !FreeModel(id) && freeOnly.IsChecked==true){Hold(routerList);freeReleased=true;freeOnly.IsChecked=false;ShowFreePart();routerNote.Text=L("free.released");}
        else if(freeReleased && (!router || FreeModel(id))){Hold(router?(FrameworkElement)routerList:provider);freeReleased=false;freeOnly.IsChecked=true;ShowFreePart();if(router)ApplyRouterModelSearch();}
    }
    readonly StackPanel freeBody=new StackPanel();readonly TextBlock freeNote=new TextBlock {TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4,0,4,4)};
    string FreeOnlyPath {get{return System.IO.Path.Combine(home,"free-only.flag");}}
    readonly StackPanel routerBox=new StackPanel {Visibility=Visibility.Collapsed};
    readonly ComboBox routerList=new ComboBox {MaxDropDownHeight=235,IsTextSearchEnabled=true,MinHeight=28};
    readonly TextBlock routerNote=new TextBlock {TextWrapping=TextWrapping.Wrap,Margin=new Thickness(2)};
    System.Diagnostics.Process routerJob;
    void DefaultRouter(){
        if(provider.SelectedIndex==3 && String.IsNullOrWhiteSpace(model.Text))model.Text=freeOnly.IsChecked==true?RouterFree:RouterAuto;
    }
    void StopRouterList(){
        var old=routerJob;routerJob=null;
        if(old!=null)try{if(!old.HasExited)old.Kill();}catch(Exception){}
    }
    async void LoadRouterList(){
        int selected=provider.SelectedIndex;
        if(selected<=0 || routerJob!=null || !routerBox.IsVisible && !freeBody.IsVisible)return;
        if(WrongRouterKey(selected,secret.Password)){routerNote.Text=L("router.wrong");return;}
        if(selected!=3 && String.IsNullOrWhiteSpace(secret.Password)){routerNote.Text=L("chat.manual");return;}
        routerNote.Text=L(selected==3?"router.loading":"task.wait");
        using(var job=new System.Diagnostics.Process()){
            routerJob=job;
            try{
                var start=job.StartInfo;
                start.FileName=PythonPath();start.Arguments="-I -B -u worker.py";
                start.WorkingDirectory=AppDomain.CurrentDomain.BaseDirectory;
                start.EnvironmentVariables.Remove(DeveloperModeEnv);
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
                routerIds=ids;ApplyRouterModelSearch();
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
        Button allShown=null,freeShown=null,openShown=null;
        Action marks=delegate {foreach(var b in new[]{allShown,freeShown,openShown}){bool on=b==(routerFree?freeShown:routerOpenAI?openShown:allShown);b.BorderBrush=Ink(on?"Accent":"Line");b.BorderThickness=new Thickness(on?2:1);b.FontWeight=on?FontWeights.Bold:FontWeights.Normal;System.Windows.Automation.AutomationProperties.SetItemStatus(b,on?L("router.shown"):"");}};
        Action<bool,bool> show=delegate(bool free,bool openAI){routerFree=free;routerOpenAI=openAI;marks();ApplyRouterModelSearch();routerList.IsDropDownOpen=routerIds!=null;};
        allShown=Add(links,L("router.all"),delegate {show(false,false);});
        freeShown=Add(links,L("router.free"),delegate {show(true,false);});
        openShown=Add(links,L("router.openai"),delegate {show(false,true);});marks();
        var hint=new TextBlock {Text=L("router.hint"),TextWrapping=TextWrapping.Wrap};
        routerBox.Children.Add(hint);
        var freeHelp=new TextBlock {Text=L("free.help"),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4,0,4,8)};
        freeOnly.IsChecked=System.IO.File.Exists(FreeOnlyPath);
        freeOnly.Click+=delegate {
            try{System.IO.Directory.CreateDirectory(home);if(freeOnly.IsChecked==true)System.IO.File.WriteAllText(FreeOnlyPath,"1");else System.IO.File.Delete(FreeOnlyPath);}catch(Exception){freeOnly.IsChecked=System.IO.File.Exists(FreeOnlyPath);status.Text=L("ui.cannot_save_preferences");return;}
            // A model that costs money is not used any more, so it does not stay in the field either.
            if(freeOnly.IsChecked==true && provider.SelectedIndex==3 && !FreeModel(model.Text.Trim()))model.Text=RouterFree;
            freeReleased=false;Hold(freeOnly);ShowFreePart();ApplyRouterModelSearch();
        };
        ShowFreePart();
        System.Windows.Automation.AutomationProperties.SetName(freePick,L("router.free"));freeNote.Text=L("router.loading");
        foreach(UIElement one in new UIElement[]{freeOnly,freeHelp,freePick,freeNote})freeBody.Children.Add(one);
        freePick.SelectionChanged+=delegate {var value=freePick.SelectedItem as string;if(!routerFiltering && value!=null && provider.SelectedIndex==3 && child==null && model.Text!=value)model.Text=value;};
        freeBody.IsVisibleChanged+=delegate {if(freeBody.IsVisible && routerIds==null)LoadRouterList();};
        freeBody.Visibility=provider.SelectedIndex==3?Visibility.Visible:Visibility.Collapsed;
        provider.SelectionChanged+=delegate {
            routerFree=routerOpenAI=false;marks();FreeRule();Hold(provider.IsKeyboardFocusWithin || provider.IsDropDownOpen?(FrameworkElement)provider:installedList);
            hint.Visibility=links.Visibility=autoButton.Visibility=freeBody.Visibility=provider.SelectedIndex==3?Visibility.Visible:Visibility.Collapsed;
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
        ModelSearchCaption(routerBox,routerSearch);
        routerSearch.TextChanged+=delegate {ApplyRouterModelSearch();};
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
            if(!routerFiltering && value!=null && provider.SelectedIndex>0 && child==null && model.Text!=value)model.Text=value;
        };
        model.TextChanged+=delegate {
            FreeRule();
            freePick.SelectedItem=model.Text;
            if(provider.SelectedIndex>0 && (routerList.SelectedItem as string)!=model.Text)
                routerList.SelectedIndex=routerList.Items.IndexOf(model.Text);
        };
        routerBox.IsVisibleChanged+=delegate {
            if(routerBox.IsVisible && routerIds==null)LoadRouterList();
        };
        Closed+=delegate {StopRouterList();};
    }
    readonly CheckBox askActions=Option("agent.ask"),agentTools=Option("agent.tools"),directTools=Option("agent.direct");
    readonly TextBlock agentToolsStatus=new TextBlock {Margin=new Thickness(5),TextWrapping=TextWrapping.Wrap};
    readonly StackPanel agentToolsPanel=new StackPanel();
    static string AgentToolsPath() {
        return System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"HeyYak","agent-tools.txt");
    }
    static bool AgentToolsEnabled() {
        try{return System.IO.File.ReadAllText(AgentToolsPath()).Trim()=="1";}
        catch(System.IO.IOException){return false;}
        catch(UnauthorizedAccessException){return false;}
    }
    void SyncAgentTools() {
        agentTools.IsChecked=AgentToolsEnabled();
        agentToolsStatus.Text=L(agentTools.IsChecked==true?"agent.tools_on":"agent.tools_off");
    }
    void AgentToolsSettings() {
        SyncAgentTools();
        agentTools.Click+=delegate {
            try {
                var path=AgentToolsPath();
                System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
                System.IO.File.WriteAllText(path,agentTools.IsChecked==true?"1":"0",System.Text.Encoding.ASCII);
                if(agentTools.IsChecked!=true && child!=null)Stop();
            } catch(Exception) {
                agentTools.IsChecked=AgentToolsEnabled();
                status.Text=L("ui.cannot_save_preferences");
            }
            SyncAgentTools();
        };
    }
    readonly CheckBox askCloud=Option("cloud.ask"),autoApproveActions=Option("agent.auto_approve");
    readonly CheckBox shareResults=Option("bridge.share"),askResultSharing=Option("bridge.ask_results");
    readonly CheckBox visualAssist=Option("visual.assist");
    readonly CheckBox readyModel=Option("load.ready");
    readonly CheckBox askGoogle=Option("google.switch"),googleFirst=Option("google.first"),googleSees=Option("google.sees"),closePopups=Option("popups.switch"),showSeen=Option("seen.switch"),showPlan=Option("war.switch"),planPause=Option("war.pause_switch"),shortWay=Option("short.switch"),expertShow=Option("war.expert_show_switch"),expertKeep=Option("war.expert_keep_switch"),seenShots=Option("seen.shots_switch");
    readonly CheckBox visualContext=Option("visual.context"),visualExternal=Option("visual.external");
    readonly CheckBox desktopInput=Option("mode.control");
    readonly CheckBox developerMode=new Tick {Content=L("developer.mode"),Margin=new Thickness(5),IsChecked=false};
    readonly CheckBox developerPersist=new Tick {Content=L("developer.persist"),Margin=new Thickness(5),IsChecked=true};
    readonly TextBlock developerWarning=new TextBlock {Text=L("developer.warning"),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(5),Foreground=Ink("warnText")};
    readonly TextBlock developerIndicator=new TextBlock {TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center,Text=L("developer.active"),Visibility=Visibility.Collapsed,Margin=new Thickness(4),FontWeight=FontWeights.SemiBold,Foreground=Ink("warnText")};
    bool appliedDeveloperMode;
    bool syncingDesktopSettings;
    static string DesktopPreferencePath(string name){
        return System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"HeyYak",name+".txt");
    }
    static bool ReadDesktopPreference(string name,bool fallback){
        try{var p=DesktopPreferencePath(name);return System.IO.File.Exists(p)?System.IO.File.ReadAllText(p).Trim()=="1":fallback;}
        catch(Exception){return false;}
    }
    void SaveDesktopPreference(string name,bool value){
        var p=DesktopPreferencePath(name);
        System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(p));
        System.IO.File.WriteAllText(p,value?"1":"0",System.Text.Encoding.ASCII);
    }
    void SyncDesktopSettings(){
        if(syncingDesktopSettings)return;
        syncingDesktopSettings=true;
        try{
            desktopInput.IsChecked=ReadDesktopPreference("desktop-input",false);
            inputMode.SelectedIndex=desktopInput.IsChecked==true?1:0;
            autoApproveActions.IsChecked=ReadDesktopPreference("automatic-actions",System.IO.File.Exists(System.IO.Path.Combine(home,"auto-approve-actions.flag")));
            askActions.IsChecked=autoApproveActions.IsChecked!=true;
            visualContext.IsChecked=ReadDesktopPreference("visual-context",true);
            agentTools.IsChecked=AgentToolsEnabled();
            agentToolsStatus.Text=L(agentTools.IsChecked==true?"agent.tools_on":"agent.tools_off");
        }finally{syncingDesktopSettings=false;}
        SyncAskChoice();
    }
    // One question instead of two boxes that sound alike: when does Yak ask? The two stored choices behind it stay the same.
    readonly RadioButton askEach=new Pick {VerticalContentAlignment=VerticalAlignment.Center,Content=L("ask.each"),Margin=new Thickness(5),Padding=new Thickness(6,2,6,2),FontSize=14,GroupName="ask"},
        askRisky=new Pick {VerticalContentAlignment=VerticalAlignment.Center,Content=L("ask.risky"),Margin=new Thickness(5),Padding=new Thickness(6,2,6,2),FontSize=14,GroupName="ask"},
        askNever=new Pick {VerticalContentAlignment=VerticalAlignment.Center,Content=L("ask.never"),Margin=new Thickness(5),Padding=new Thickness(6,2,6,2),FontSize=14,GroupName="ask"};
    void SyncAskChoice(){
        bool never=developerMode.IsChecked==true;
        (never?askNever:autoApproveActions.IsChecked==true?askRisky:askEach).IsChecked=true;
        developerPersist.Visibility=developerWarning.Visibility=never?Visibility.Visible:Visibility.Collapsed;RefreshStrip();
    }
    void ChooseAsking(bool automatic,bool never){
        Action<CheckBox,bool> press=(box,value)=>{if((box.IsChecked==true)==value)return;box.IsChecked=value;box.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));};
        press(developerMode,never);
        if(!never)press(autoApproveActions,automatic);
        SyncAskChoice();
    }
    void SyncDeveloperModeIndicator(){
        bool active=developerMode.IsChecked==true;SyncAskChoice();
        developerIndicator.Text=L(developerPersist.IsChecked==true?"developer.active_all":"developer.active");
        developerIndicator.Visibility=active?Visibility.Visible:Visibility.Collapsed;
        UpdateBadge(false);
    }
    // One owner-controlled record: "1" on for every session, "0" off, "session" not persisted.
    static string ReadDeveloperMode(){
        try{var p=DesktopPreferencePath("developer-mode");return System.IO.File.Exists(p)?System.IO.File.ReadAllText(p).Trim():"0";}
        catch(Exception){return "0";}
    }
    bool SaveDeveloperMode(){
        try{
            var p=DesktopPreferencePath("developer-mode");
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(p));
            System.IO.File.WriteAllText(p,developerPersist.IsChecked!=true?"session":developerMode.IsChecked==true?"1":"0",System.Text.Encoding.ASCII);
            return true;
        }catch(Exception){status.Text=L("ui.cannot_save_preferences");return false;}
    }
    bool ConfirmDeveloperMode(){
        return AskBox.Show(settingsWindow??this,L(developerPersist.IsChecked==true?"developer.confirm_all":"developer.confirm"),Title,MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)==MessageBoxResult.Yes;
    }
    void DeveloperModeSettings(){
        var stored=ReadDeveloperMode();
        developerPersist.IsChecked=stored!="session";
        developerMode.IsChecked=stored=="1";
        appliedDeveloperMode=developerMode.IsChecked==true;
        askEach.Click+=delegate {ChooseAsking(false,false);};askRisky.Click+=delegate {ChooseAsking(true,false);};askNever.Click+=delegate {ChooseAsking(true,true);};
        developerMode.Click+=delegate {
            bool requested=developerMode.IsChecked==true;
            if(requested && !ConfirmDeveloperMode()){
                developerMode.IsChecked=false;
                requested=false;
            }
            if(requested!=appliedDeveloperMode){
                appliedDeveloperMode=requested;
                if(!SaveDeveloperMode() && requested)developerPersist.IsChecked=false;
                SyncDeveloperModeIndicator();
                if(child!=null)Stop(); else RetireWarmCore();
            } else SyncDeveloperModeIndicator();
        };
        developerPersist.Click+=delegate {
            // Extending an active session to every session needs its own confirmation.
            if(developerPersist.IsChecked==true && developerMode.IsChecked==true && !ConfirmDeveloperMode())developerPersist.IsChecked=false;
            else if(!SaveDeveloperMode())developerPersist.IsChecked=developerPersist.IsChecked!=true;
            SyncDeveloperModeIndicator();
        };
        SyncDeveloperModeIndicator();
    }
    void DesktopSettings(){
        SyncDesktopSettings();
        desktopInput.Click+=delegate {
            try{SaveDesktopPreference("desktop-input",desktopInput.IsChecked==true);}
            catch(Exception){status.Text=L("ui.cannot_save_preferences");}
            SyncDesktopSettings();
            if(desktopInput.IsChecked!=true && child!=null)Stop();
        };
        inputMode.SelectionChanged+=delegate {
            if(syncingDesktopSettings || inputMode.SelectedIndex<0)return;
            desktopInput.IsChecked=inputMode.SelectedIndex==1;
            desktopInput.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        };
        Activated+=delegate {SyncDesktopSettings();};
        foreach(var source in new[]{agentTools,visualContext,autoApproveActions}){
            var mirror=new Tick {Content=source.Content,IsChecked=source.IsChecked,Margin=new Thickness(3)};
            source.Checked+=delegate {mirror.IsChecked=true;};
            source.Unchecked+=delegate {mirror.IsChecked=false;};
            mirror.Click+=delegate {
                source.IsChecked=mirror.IsChecked;
                source.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                mirror.IsChecked=source.IsChecked;
            };
            targetPanel.Children.Add(mirror);
        }
    }
    void VisualContextSettings(){
        var root=System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"HeyYak");
        foreach(var pair in new[]{Tuple.Create(visualContext,"visual-context.txt",true),Tuple.Create(visualExternal,"visual-context-external.txt",false)}){
            var box=pair.Item1;var path=System.IO.Path.Combine(root,pair.Item2);var fallback=pair.Item3;
            Action sync=delegate {try{box.IsChecked=System.IO.File.Exists(path)?System.IO.File.ReadAllText(path).Trim()=="1":fallback;}catch(Exception){box.IsChecked=false;}};
            sync();
            box.Click+=delegate {
                try{System.IO.Directory.CreateDirectory(root);System.IO.File.WriteAllText(path,box.IsChecked==true?"1":"0",System.Text.Encoding.ASCII);if(box.IsChecked!=true && child!=null)Stop();}
                catch(Exception){sync();status.Text=L("ui.cannot_save_preferences");}
            };
        }
    }
    readonly ComboBox browserMode=new ComboBox {ItemsSource=new[]{L("interaction.programmatic"),L("interaction.hybrid"),L("interaction.physical"),L("interaction.direct_visual")},SelectedIndex=1,Margin=new Thickness(3)};
    bool DirectVisualProfile {get {return browserMode.SelectedIndex==3;}}
    int DesktopMode {get {return browserMode.SelectedIndex==0?1:browserMode.SelectedIndex>=2?2:0;}}
    readonly System.Collections.Generic.HashSet<int> resultConsent=new System.Collections.Generic.HashSet<int>();
    readonly TextBox mediaServer=new TextBox {MaxLength=31,MinWidth=100,Margin=new Thickness(3)};
    string mediaData="",mediaMime="";
    void BridgeConfig(bool copy,bool desktop=false){
        try{
            var root=System.IO.Path.Combine(home,"MCP");
            System.IO.Directory.CreateDirectory(System.IO.Path.Combine(root,"Workspace"));
            var path=System.IO.Path.Combine(root,"servers.json");
            if(!System.IO.File.Exists(path))System.IO.File.WriteAllText(path,"{\"servers\":{},\"models\":{}}");
            if(copy){
                var python=PythonPath();
                if(!System.IO.File.Exists(python)){status.Text=L("ui.choose_trusted_python_3_12");return;}
                var script=System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"worker.py");
                Clipboard.SetText(json.Serialize(new {mcpServers=new {HeyYak=new {command=python,args=new[]{"-I","-B","-u",script,desktop?"--desktop-mcp":"--mcp"}}}}));
                status.Text=L("bridge.copied");
            }else{
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
                    System.IO.Path.Combine(Environment.SystemDirectory,"notepad.exe"),"\""+path+"\""){UseShellExecute=false});
            }
        }catch(Exception){status.Text=L("bridge.failed");}
    }
    void BridgeControls(){
        var controls=new StackPanel();
        var row=Row();
        Add(row,L("bridge.copy"),delegate {BridgeConfig(true);});
        Add(row,L("bridge.copy_desktop"),delegate {BridgeConfig(true,true);});
        Add(row,L("bridge.configure"),delegate {BridgeConfig(false);});
        controls.Children.Add(row);
        var sharingOff=System.IO.Path.Combine(home,"result-sharing-off.flag");
        var askSharing=System.IO.Path.Combine(home,"confirm-result-sharing.flag");
        var visualOff=System.IO.Path.Combine(home,"visual-assist-off.flag");
        var browserModeFile=System.IO.Path.Combine(home,"browser-interaction-mode.txt");
        try {if(System.IO.File.Exists(browserModeFile)){int selected;if(Int32.TryParse(System.IO.File.ReadAllText(browserModeFile),out selected) && selected>=0 && selected<=3)browserMode.SelectedIndex=selected==0?1:selected==1?0:selected;}}catch(Exception){status.Text=L("ui.cannot_save_preferences");}
        browserMode.SelectionChanged+=delegate {try{System.IO.Directory.CreateDirectory(home);System.IO.File.WriteAllText(browserModeFile,DirectVisualProfile?"3":DesktopMode.ToString());if(child!=null)Stop();}catch(Exception){status.Text=L("ui.cannot_save_preferences");}};
        visualAssist.IsChecked=!System.IO.File.Exists(visualOff);
        visualAssist.Click+=delegate {try{System.IO.Directory.CreateDirectory(home);if(visualAssist.IsChecked==true)System.IO.File.Delete(visualOff);else System.IO.File.WriteAllText(visualOff,"1");}catch(Exception){visualAssist.IsChecked=!System.IO.File.Exists(visualOff);status.Text=L("ui.cannot_save_preferences");}};
        var readyOff=System.IO.Path.Combine(home,"model-ready-off.flag");
        readyModel.IsChecked=!System.IO.File.Exists(readyOff);
        readyModel.Click+=delegate {try{System.IO.Directory.CreateDirectory(home);if(readyModel.IsChecked==true)System.IO.File.Delete(readyOff);else System.IO.File.WriteAllText(readyOff,"1");}catch(Exception){readyModel.IsChecked=!System.IO.File.Exists(readyOff);status.Text=L("ui.cannot_save_preferences");}};
        shareResults.IsChecked=!System.IO.File.Exists(sharingOff);
        askResultSharing.IsChecked=System.IO.File.Exists(askSharing);
        shareResults.Click+=delegate {try{System.IO.Directory.CreateDirectory(home);if(shareResults.IsChecked==true)System.IO.File.Delete(sharingOff);else System.IO.File.WriteAllText(sharingOff,"1");}catch(Exception){shareResults.IsChecked=!System.IO.File.Exists(sharingOff);status.Text=L("ui.cannot_save_preferences");}};
        askResultSharing.Click+=delegate {try{System.IO.Directory.CreateDirectory(home);if(askResultSharing.IsChecked==true)System.IO.File.WriteAllText(askSharing,"1");else System.IO.File.Delete(askSharing);}catch(Exception){askResultSharing.IsChecked=System.IO.File.Exists(askSharing);status.Text=L("ui.cannot_save_preferences");}};
        var googleOff=System.IO.Path.Combine(home,"google-advisor-off.flag");
        askGoogle.IsChecked=!System.IO.File.Exists(googleOff);askGoogle.ToolTip=L("google.help");
        askGoogle.Click+=delegate {try{System.IO.Directory.CreateDirectory(home);if(askGoogle.IsChecked==true)System.IO.File.Delete(googleOff);else System.IO.File.WriteAllText(googleOff,"1");}catch(Exception){askGoogle.IsChecked=!System.IO.File.Exists(googleOff);status.Text=L("ui.cannot_save_preferences");}};
        var googleFirstOn=System.IO.Path.Combine(home,"google-first.flag");
        googleFirst.IsChecked=System.IO.File.Exists(googleFirstOn);googleFirst.IsEnabled=askGoogle.IsChecked==true;askGoogle.Checked+=delegate {googleFirst.IsEnabled=true;};askGoogle.Unchecked+=delegate {googleFirst.IsEnabled=false;};
        googleFirst.Click+=delegate {try{System.IO.Directory.CreateDirectory(home);if(googleFirst.IsChecked==true)System.IO.File.WriteAllText(googleFirstOn,"1");else System.IO.File.Delete(googleFirstOn);}catch(Exception){googleFirst.IsChecked=System.IO.File.Exists(googleFirstOn);status.Text=L("ui.cannot_save_preferences");}};
        var googleSeesOn=System.IO.Path.Combine(home,"google-sees.flag");
        googleSees.IsChecked=System.IO.File.Exists(googleSeesOn);googleSees.IsEnabled=askGoogle.IsChecked==true;askGoogle.Checked+=delegate {googleSees.IsEnabled=true;};askGoogle.Unchecked+=delegate {googleSees.IsEnabled=false;};
        googleSees.Click+=delegate {try{System.IO.Directory.CreateDirectory(home);if(googleSees.IsChecked==true)System.IO.File.WriteAllText(googleSeesOn,"1");else System.IO.File.Delete(googleSeesOn);}catch(Exception){googleSees.IsChecked=System.IO.File.Exists(googleSeesOn);status.Text=L("ui.cannot_save_preferences");}};
        var popupsOff=System.IO.Path.Combine(home,"close-popups-off.flag");
        closePopups.IsChecked=!System.IO.File.Exists(popupsOff);
        closePopups.Click+=delegate {try{System.IO.Directory.CreateDirectory(home);if(closePopups.IsChecked==true)System.IO.File.Delete(popupsOff);else System.IO.File.WriteAllText(popupsOff,"1");}catch(Exception){closePopups.IsChecked=!System.IO.File.Exists(popupsOff);status.Text=L("ui.cannot_save_preferences");}};
        var seenOff=System.IO.Path.Combine(home,"show-seen-off.flag");
        showSeen.IsChecked=!System.IO.File.Exists(seenOff);showSeen.ToolTip=L("seen.help");
        showSeen.Click+=delegate {try{System.IO.Directory.CreateDirectory(home);if(showSeen.IsChecked==true){System.IO.File.Delete(seenOff);StartSeenWatch();}else{System.IO.File.WriteAllText(seenOff,"1");StopSeenWatch();}}catch(Exception){showSeen.IsChecked=!System.IO.File.Exists(seenOff);status.Text=L("ui.cannot_save_preferences");}};
        Dispatcher.BeginInvoke(new Action(StartSeenWatch),System.Windows.Threading.DispatcherPriority.ApplicationIdle); // On from the start, until the person turns it off.
        var pauseOff=System.IO.Path.Combine(home,"plan-pause-off.flag");
        planPause.IsChecked=!System.IO.File.Exists(pauseOff);planPause.ToolTip=L("war.pause_help");
        planPause.Click+=delegate {try{System.IO.Directory.CreateDirectory(home);if(planPause.IsChecked==true)System.IO.File.Delete(pauseOff);else System.IO.File.WriteAllText(pauseOff,"1");}catch(Exception){planPause.IsChecked=!System.IO.File.Exists(pauseOff);status.Text=L("ui.cannot_save_preferences");}};
        var shortOn=System.IO.Path.Combine(home,"short-way-on.flag");
        shortWay.IsChecked=System.IO.File.Exists(shortOn);shortWay.ToolTip=L("short.help");
        shortWay.Click+=delegate {try{System.IO.Directory.CreateDirectory(home);if(shortWay.IsChecked==true)System.IO.File.WriteAllText(shortOn,"1");else System.IO.File.Delete(shortOn);}catch(Exception){shortWay.IsChecked=System.IO.File.Exists(shortOn);status.Text=L("ui.cannot_save_preferences");}};
        var shotsOn=System.IO.Path.Combine(home,"seen-in-shots.flag");
        seenShots.IsChecked=System.IO.File.Exists(shotsOn);seenShots.ToolTip=L("seen.shots_help");
        seenShots.Click+=delegate {try{System.IO.Directory.CreateDirectory(home);if(seenShots.IsChecked==true)System.IO.File.WriteAllText(shotsOn,"1");else System.IO.File.Delete(shotsOn);}catch(Exception){seenShots.IsChecked=System.IO.File.Exists(shotsOn);status.Text=L("ui.cannot_save_preferences");}};
        var expertOn=System.IO.Path.Combine(home,"expert-show.flag");
        expertShow.IsChecked=System.IO.File.Exists(expertOn);expertShow.ToolTip=L("war.expert_show_help");
        expertShow.Click+=delegate {try{System.IO.Directory.CreateDirectory(home);if(expertShow.IsChecked==true)System.IO.File.WriteAllText(expertOn,"1");else System.IO.File.Delete(expertOn);}catch(Exception){expertShow.IsChecked=System.IO.File.Exists(expertOn);status.Text=L("ui.cannot_save_preferences");}};
        var keepOn=System.IO.Path.Combine(home,"expert-keep.flag");
        expertKeep.IsChecked=System.IO.File.Exists(keepOn);expertKeep.ToolTip=L("war.expert_keep_help");
        expertKeep.Click+=delegate {try{System.IO.Directory.CreateDirectory(home);if(expertKeep.IsChecked==true)System.IO.File.WriteAllText(keepOn,"1");else System.IO.File.Delete(keepOn);}catch(Exception){expertKeep.IsChecked=System.IO.File.Exists(keepOn);}};
        var planOff=System.IO.Path.Combine(home,"show-plan-off.flag");
        showPlan.IsChecked=!System.IO.File.Exists(planOff);showPlan.ToolTip=L("war.help");
        showPlan.Click+=delegate {try{System.IO.Directory.CreateDirectory(home);if(showPlan.IsChecked==true)System.IO.File.Delete(planOff);else{System.IO.File.WriteAllText(planOff,"1");if(planCanvas!=null)planCanvas.Children.Clear();}}catch(Exception){showPlan.IsChecked=!System.IO.File.Exists(planOff);status.Text=L("ui.cannot_save_preferences");}};
        controls.Children.Add(showSeen);
        controls.Children.Add(closePopups);controls.Children.Add(askGoogle);controls.Children.Add(googleFirst);controls.Children.Add(googleSees);
        controls.Children.Add(shareResults);controls.Children.Add(askResultSharing);controls.Children.Add(visualAssist);controls.Children.Add(readyModel);
        controls.Children.Add(new TextBlock {Text=L("bridge.route"),TextWrapping=TextWrapping.Wrap});
        controls.Children.Add(mediaServer);
        var sendRow=Row();
        Add(sendRow,L("bridge.send"),delegate {
            if(child!=null || readOnlyMode.IsChecked==true || mediaServer.Text.Trim().Length==0 ||
               (mediaData.Length==0 && photo.Length==0 && String.IsNullOrWhiteSpace(input.Text)) || document.Length>0){
                status.Text=L("bridge.required");return;
            }
            Execute("media");
        });
        Add(sendRow,L("bridge.folder"),delegate {
            try{
                var folder=System.IO.Path.Combine(home,"MCP","Workspace");
                System.IO.Directory.CreateDirectory(folder);
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(folder){UseShellExecute=true});
            }catch(Exception){status.Text=L("bridge.failed");}
        });
        controls.Children.Add(sendRow);
        settings.Children.Insert(0,new Expander {Header=L("bridge.title"),Content=controls});
    }
    bool ReviewCommand(string detail){
        var dialog=new Window {Owner=this,Title=L("bridge.review"),Width=650,Height=500,WindowStartupLocation=WindowStartupLocation.CenterScreen,Background=Ink("Side"),FontFamily=new System.Windows.Media.FontFamily("Segoe UI"),FontSize=15};
        var body=new DockPanel {Margin=new Thickness(24,18,24,20)};var part=AskParts(detail);bool said=part[2].Length>0;
        if(said){var asked=Words(part[0]+(part[1].Length>0?"\n"+part[1]:""),22,InkMain,true);asked.Margin=new Thickness(0,0,0,8);DockPanel.SetDock(asked,Dock.Top);body.Children.Add(asked);}
        var notice=new TextBlock {Text=L("bridge.notice"),TextWrapping=TextWrapping.Wrap,Foreground=Ink("Soft"),Margin=new Thickness(0,0,0,12)};
        DockPanel.SetDock(notice,Dock.Top);body.Children.Add(notice);
        var buttons=Row();DockPanel.SetDock(buttons,Dock.Bottom);body.Children.Add(buttons);
        var cancel=Add(buttons,L("bridge.cancel"),delegate {dialog.DialogResult=false;});
        var run=Add(buttons,L("bridge.run"),delegate {dialog.DialogResult=true;});buttons.Margin=new Thickness(0,14,0,0);
        Dress(cancel,Role.Second);Dress(run,Role.Primary);foreach(var one in new[]{cancel,run}){one.MinHeight=52;one.MinWidth=130;one.Margin=new Thickness(0,0,10,0);}
        body.Children.Add(new TextBox {Text=said?part[2]:detail,BorderThickness=new Thickness(0),Background=Ink("Page"),Foreground=Ink("Text"),Padding=new Thickness(12),IsReadOnly=true,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        // Start on Cancel so that keyboard-only users can reach both choices and never approve by accident.
        cancel.IsCancel=true;
        dialog.Loaded+=delegate {dialog.Activate();cancel.Focus();};
        dialog.Content=body;
        return dialog.ShowDialog()==true;
    }
    void Interaction(){
        VisualContextSettings();
        StartForegroundWatch();
        settings.Children.Insert(0,browserMode);
        settings.Children.Insert(0,new TextBlock {Text=L("interaction.mode"),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(3)});
        settings.Children.Insert(0,visualContext);
        settings.Children.Insert(0,visualExternal);
        BridgeControls();
        AgentToolsSettings();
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
        var autoFlag=System.IO.Path.Combine(home,"auto-approve-actions.flag");
        autoApproveActions.IsChecked=ReadDesktopPreference("automatic-actions",System.IO.File.Exists(autoFlag));
        autoApproveActions.Click+=delegate {
            try{SaveDesktopPreference("automatic-actions",autoApproveActions.IsChecked==true);}
            catch(Exception){status.Text=L("ui.cannot_save_preferences");}
            SyncDesktopSettings();
            if(child!=null)Stop();
        };
        settings.Children.Insert(0,developerWarning);
        settings.Children.Insert(0,developerPersist);
        settings.Children.Insert(0,developerMode);
        DeveloperModeSettings();
        settings.Children.Insert(0,autoApproveActions);
        settings.Children.Insert(0,desktopInput);
        settings.Children.Insert(0,directTools);
        agentToolsPanel.Children.Add(agentTools);
        agentToolsPanel.Children.Add(agentToolsStatus);
        settings.Children.Insert(0,agentToolsPanel);
        settings.Children.Insert(0,askCloud);
        settings.Children.Insert(1,new TextBlock {Text=L("cloud.notice"),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4)});
        settings.Children.Insert(0,provider);
        credentials.Children.Add(new TextBlock{Text=L("provider.key")});
        credentials.Children.Add(secret);
        settings.Children.Insert(1,credentials);
        RouterSettings();
        provider.SelectionChanged+=delegate {
            StopRouterList();routerIds=null;routerOpenAI=routerFree=false;routerSearch.Clear();routerBox.Visibility=Visibility.Collapsed;routerList.ItemsSource=null;
            secret.Password=ReadKey(provider.SelectedIndex);
            if(provider.SelectedIndex==0){
                credentials.Visibility=Visibility.Collapsed; model.Text=savedLocal??"";
            }else{
                if(credentials.Visibility!=Visibility.Visible && model.Text.Trim().Length>0) savedLocal=model.Text.Trim();
                credentials.Visibility=Visibility.Visible; model.Clear();
            }
            if(provider.SelectedIndex==3){
                DefaultRouter();routerList.ItemsSource=new[]{RouterAuto,RouterFree};routerList.SelectedItem=model.Text;
            }
            if(provider.SelectedIndex>0)routerBox.Visibility=Visibility.Visible;
            llama.IsEnabled=provider.SelectedIndex==0;
        };
        targetPanel.Children.Add(inputMode);
        DesktopSettings();
    }
    bool ConfirmCloud(string mode){
        if(provider.SelectedIndex==0) return true;
        if(mode=="models" || mode=="reset" || mode=="tune" || mode=="results" || mode=="rollback"){status.Text=L("provider.local_only");return false;}
        if(mode!="task" && mode!="chat") return true;
        if(!OutsideBrain && WrongRouterKey(provider.SelectedIndex,secret.Password)){status.Text=L("router.wrong");return false;}
        if(!OutsideBrain && (secret.Password.Length==0 || String.IsNullOrWhiteSpace(model.Text))){status.Text=L("provider.key")+" / "+L("provider.model");return false;}
        if((mode=="chat" || mode=="task") && shareResults.IsChecked==true && askResultSharing.IsChecked==true && !resultConsent.Contains(provider.SelectedIndex)){
            if(AskBox.Show(this,String.Format(L("agent.share_consent"),provider.SelectedItem),Title,MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.Yes)==MessageBoxResult.Yes)
                resultConsent.Add(provider.SelectedIndex);
            else shareResults.IsChecked=false;
        }
        if(askCloud.IsChecked!=true)return true;
        string fields=L("provider.goal");
        if(mode=="chat" && fileLabel.Text.Length>0)fields+=", "+L("chat.fileContent")+" "+fileLabel.Text;
        if(mode=="task" || (mode=="chat" && fileLabel.Text.Length==0 && readOnlyMode.IsChecked!=true)) fields+=", "+L("provider.controls");
        if(mode=="task" && vision.IsChecked==true) fields+=", "+L("provider.image");
        if(mode=="chat" && visualAssist.IsChecked==true && shareResults.IsChecked==true && readOnlyMode.IsChecked!=true) fields+=", "+L("provider.image");
        if(mode=="chat" && visualExternal.IsChecked==true && visionChoice.Length>0 && shareResults.IsChecked==true && readOnlyMode.IsChecked!=true)fields+=", "+L("visual.external_notice");
        if(mode=="chat" && fileLabel.Text.Length==0 && readOnlyMode.IsChecked!=true && (recentGoals.Count>0 || lastTarget.Length>0))fields+=", "+L("desk.recent");
        if(mode=="chat" && shareResults.IsChecked==true)fields+=", "+L("bridge.results");
        if(mode=="chat" && agentTools.IsChecked==true)fields+=", "+L("agent.schemas");
        if(memory.IsChecked==true || mode=="chat" || mode=="task") fields+=", "+L("provider.context");
        return AskBox.Show(this,String.Format(L("provider.confirm"),provider.SelectedItem,fields),Title,MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)==MessageBoxResult.Yes;
    }
}
