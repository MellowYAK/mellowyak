// User-facing text must use translation keys only, including English. Edit language resources first.
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Runtime.InteropServices;
using System.Speech.Synthesis;
using System.IO;

sealed partial class Yak {
    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr h,int id,uint mods,uint key);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h,int id);
    readonly CheckBox llama=Option("ui.llama_cpp_8080"), speak=Option("ui.speak_replies"),
        vision=Option("ui.include_window_image"), memory=Option("ui.remember_chat"),
        browser=Option("ui.browser_controls");
    readonly TextBox port=new TextBox { Text="8000", Width=65, Margin=new Thickness(4) };
    SpeechSynthesizer speaker;
    IntPtr hookWindow;
    static CheckBox Option(string text) {return new CheckBox { Content=L(text), Margin=new Thickness(4) };}
    IntPtr HotKey(IntPtr h,int msg,IntPtr w,IntPtr l,ref bool handled){
        if(msg==0x312 && w.ToInt32()==41){handled=true; Stop();}
        return IntPtr.Zero;
    }
    Prompt currentPrompt;
    void Silence(){
        if(speakingNow){mood=Mood.Rest;elapsed.Restart();stop.IsEnabled=false;}
        speakingNow=false; currentPrompt=null; syllableAt=-1000; Draw();
        if(speaker!=null) try { speaker.SpeakAsyncCancelAll(); } catch(Exception) {}
    }
    void Reply(string text){
        if(speak.IsChecked!=true) return;
        try {
            if(speaker==null){
                speaker=new SpeechSynthesizer();
                speaker.VisemeReached+=delegate(object sender,VisemeReachedEventArgs e){
                    Dispatcher.BeginInvoke(new Action(delegate {
                        if(speakingNow && e.Prompt==currentPrompt && e.Viseme!=0)
                            syllableAt=motionTime.ElapsedMilliseconds;
                    }));
                };
                speaker.SpeakCompleted+=delegate(object sender,SpeakCompletedEventArgs e){
                    Dispatcher.BeginInvoke(new Action(delegate {
                        if(!speakingNow || currentPrompt!=e.Prompt)return;
                        HostLog(e.Error!=null?"tts_failure":e.Cancelled?"tts_cancel":"tts_ok");
                        speakingNow=false; currentPrompt=null;
                        if(child==null && speech==null && !openingMic){
                            mood=Mood.Happy; elapsed.Restart(); stop.IsEnabled=false; Draw();
                        }
                    }));
                };
            }
            HostLog("tts_start");currentPrompt=speaker.SpeakAsync(text);
            speakingNow=true; mood=Mood.Listen; elapsed.Restart(); stop.IsEnabled=true; Draw();
        } catch(Exception) { HostLog("tts_failure");status.Text+="\n"+L("ui.voice_unavailable"); }
    }
    readonly ComboBox routines=new ComboBox { Width=190, Margin=new Thickness(4) };
    string selectedPython="";
    string BundledPython {get{return Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Python","python.exe");}}
    string PythonPath(){
        if(File.Exists(selectedPython))return selectedPython;
        if(File.Exists(BundledPython))return BundledPython;
        return Path.Combine(home,@"runtime\Scripts\python.exe");
    }
    readonly ComboBox profile=new ComboBox { ItemsSource=new[]{L("tune.balance"),L("tune.speed"),L("tune.quality"),L("tune.context"),L("tune.resources")},SelectedIndex=0 };
    void Studio(){
        Add(settings,L("speech.setup"),delegate {
            try {
                var python=PythonPath();
                // The embedded application Python is not a full venv-capable installation.
                if(!File.Exists(python) || File.Exists(Path.Combine(Path.GetDirectoryName(python),"python312._pth"))){
                    var picker=new Microsoft.Win32.OpenFileDialog {Title=L("speech.install.full_python"),FileName="python.exe"};
                    if(picker.ShowDialog()!=true)return;
                    python=picker.FileName;
                    if(!File.Exists(python) || !String.Equals(Path.GetFileName(python),"python.exe",StringComparison.OrdinalIgnoreCase)){
                        status.Text=L("speech.setup_failed");return;
                    }
                }
                var root=Path.Combine(home,"speech-installer");
                var script=Path.Combine(root,"setup_speech.py");
                // Explicit owner click; independent installer console retains progress and
                // the existing speech-location selection. No automatic background downloads.
                using(var folder=new System.Windows.Forms.FolderBrowserDialog()){
                    folder.Description=L("speech.folder");
                    folder.ShowNewFolderButton=true;
                    if(folder.ShowDialog()!=System.Windows.Forms.DialogResult.OK)return;
                    Directory.CreateDirectory(root);
                    foreach(var name in new[]{"setup_speech.py","speech_source_manifest.json","languages.txt"}){
                        using(var source=typeof(Yak).Assembly.GetManifestResourceStream(name)){
                            if(source==null)throw new IOException();
                            using(var output=File.Create(Path.Combine(root,name)))source.CopyTo(output);
                        }
                    }
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
                        python,"\""+script+"\" --root \""+folder.SelectedPath.TrimEnd('\\')+"\" --language "+(language==1?"ru":"en")){WorkingDirectory=root,UseShellExecute=true});
                }
                status.Text=L("speech.setup_started");
            }catch(Exception){status.Text=L("speech.setup_failed");}
        });
        var checks=Row();
        Add(checks,L("ready.check"),delegate { Execute("ready"); });
        settings.Children.Add(checks);
        try {
            string path=Path.Combine(home,"python-path.txt");
            if(File.Exists(path)) selectedPython=File.ReadAllText(path).Trim();
        } catch(Exception) {}
        Add(settings,L("ui.choose_trusted_python_3_12"),delegate {
            var file=new Microsoft.Win32.OpenFileDialog { Filter=L("file.python")+"|python.exe" };
            if(file.ShowDialog(this)!=true || !String.Equals(Path.GetFileName(file.FileName),"python.exe",StringComparison.OrdinalIgnoreCase)) return;
            try {
                Directory.CreateDirectory(home);
                File.WriteAllText(Path.Combine(home,"python-path.txt"),file.FileName);
                selectedPython=file.FileName; status.Text=L("studio.python");
            } catch(Exception){status.Text=L("ui.cannot_save_preferences");}
        });
        var reuse=Row();
        Add(reuse,L("ui.reuse_request"),delegate { Execute("reuse"); });
        routines.SelectionChanged+=delegate {
            if(routines.SelectedItem!=null && child==null) {
                input.Text=routines.SelectedItem.ToString(); settings.Visibility=Visibility.Collapsed;
            }
        };
        reuse.Children.Add(routines); settings.Children.Add(reuse);
        SourceInitialized+=delegate {
            hookWindow=new WindowInteropHelper(this).Handle;
            HwndSource.FromHwnd(hookWindow).AddHook(HotKey);
            shortcut=RegisterHotKey(hookWindow,41,0x4003,0x1B); if(!shortcut) status.Text+= "\n"+L("ui.stop_shortcut_unavailable");
        };
        Closed+=delegate { UnregisterHotKey(hookWindow,41); if(speaker!=null) speaker.Dispose(); };
        var results=Row();
        Add(results,L("lab.results"),delegate { Execute("results"); });
        Add(results,L("lab.rollback"),delegate { Execute("rollback"); });
        settings.Children.Add(results);
        Add(settings,L("memory.forget"),delegate {
            if(String.IsNullOrWhiteSpace(input.Text)){status.Text=L("memory.enter");return;}
            if(MessageBox.Show(this,L("memory.question"),Title,MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)==MessageBoxResult.Yes) Execute("forget");
        });
        var models=Row(); models.Children.Add(llama);
        Add(models,L("ui.models"),delegate { Execute("models"); });
        Add(models,L("studio.tune"),delegate { Execute("tune"); });
        Add(models,L("ui.reset"),delegate { Execute("reset"); });
        settings.Children.Add(profile); settings.Children.Add(models); NativePanel();
        var features=Row(); features.Children.Add(speak); features.Children.Add(memory);
        Add(features,L("ui.history"),delegate { Execute("history"); });
        Add(features,L("ui.clear"),delegate {
            if(MessageBox.Show(L("ui.erase_local_history"),Title,MessageBoxButton.YesNo)==MessageBoxResult.Yes) Execute("clear");
        });
        settings.Children.Add(features);
        var tools=Row(); tools.Children.Add(new TextBlock { Text=L("studio.mcp"), VerticalAlignment=VerticalAlignment.Center });
        tools.Children.Add(port);
        Add(tools,L("ui.tools"),delegate { Execute("tools"); });
        Add(tools,L("ui.call"),delegate { Execute("call"); });
        settings.Children.Add(tools);
        var modes=Row(); modes.Children.Add(vision); modes.Children.Add(browser);
        targetPanel.Children.Add(modes);
        settings.Children.Add(new TextBlock {Text=L("studio.hotkey")+L("ui.stop"),Margin=new Thickness(5)});
        vision.ToolTip=L("ui.image_may_include_private_data");
        try {
            var a=File.ReadAllLines(prefsFile);
            if(a.Length>=8){ llama.IsChecked=a[4]=="True"; speak.IsChecked=a[5]=="True"; memory.IsChecked=a[6]=="True"; port.Text=a[7]; }
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
    }
}
