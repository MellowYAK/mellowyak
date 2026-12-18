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
    readonly CheckBox llama=Option("llama.cpp :8080"), speak=Option("Speak replies"),
        vision=Option("Include window image"), memory=Option("Remember chat"),
        browser=Option("Browser controls");
    readonly TextBox port=new TextBox { Text="8000", Width=65, Margin=new Thickness(4) };
    SpeechSynthesizer speaker;
    IntPtr hookWindow;
    static CheckBox Option(string text) {return new CheckBox { Content=L(text), Margin=new Thickness(4) };}
    IntPtr HotKey(IntPtr h,int msg,IntPtr w,IntPtr l,ref bool handled){
        if(msg==0x312 && w.ToInt32()==41){handled=true; Stop();}
        return IntPtr.Zero;
    }
    void Silence(){
        if(speaker!=null) try { speaker.SpeakAsyncCancelAll(); } catch(Exception) {}
    }
    void Reply(string text){
        if(speak.IsChecked!=true) return;
        try {
            if(speaker==null){ speaker=new SpeechSynthesizer(); speaker.VisemeReached+=delegate { Dispatcher.BeginInvoke(new Action(delegate { if(child==null && speech==null && speaker.State==SynthesizerState.Speaking && quiet.IsChecked!=true && SystemParameters.ClientAreaAnimation){ mood=Mood.Listen; Draw(); stop.IsEnabled=true; } })); }; speaker.SpeakCompleted+=delegate { Dispatcher.BeginInvoke(new Action(delegate { if(child==null && speech==null && !openingMic && speaker.State==SynthesizerState.Ready){ mood=Mood.Rest; Draw(); stop.IsEnabled=false; } })); }; }
            speaker.SpeakAsync(text); stop.IsEnabled=true;
        } catch(Exception) { status.Text+="\n"+L("Voice unavailable"); }
    }
    readonly ComboBox routines=new ComboBox { Width=190, Margin=new Thickness(4) };
    string selectedPython="";
    void Studio(){
        try {
            string path=Path.Combine(home,"python-path.txt");
            if(File.Exists(path)) selectedPython=File.ReadAllText(path).Trim();
        } catch(Exception) {}
        Add(settings,L("Choose trusted Python 3.12"),delegate {
            var file=new Microsoft.Win32.OpenFileDialog { Filter="Python|python.exe" };
            if(file.ShowDialog(this)!=true || !String.Equals(Path.GetFileName(file.FileName),"python.exe",StringComparison.OrdinalIgnoreCase)) return;
            try {
                Directory.CreateDirectory(home);
                File.WriteAllText(Path.Combine(home,"python-path.txt"),file.FileName);
                selectedPython=file.FileName; status.Text="Python ✓";
            } catch(Exception){status.Text=L("Cannot save preferences.");}
        });
        var reuse=Row();
        Add(reuse,L("Reuse request"),delegate { Execute("reuse"); });
        routines.SelectionChanged+=delegate {
            if(routines.SelectedItem!=null && child==null) {
                input.Text=routines.SelectedItem.ToString(); settings.Visibility=Visibility.Collapsed;
            }
        };
        reuse.Children.Add(routines); settings.Children.Add(reuse);
        SourceInitialized+=delegate {
            hookWindow=new WindowInteropHelper(this).Handle;
            HwndSource.FromHwnd(hookWindow).AddHook(HotKey);
            if(!RegisterHotKey(hookWindow,41,0x4003,0x1B)) status.Text+= "\n"+L("Stop shortcut unavailable");
        };
        Closed+=delegate { UnregisterHotKey(hookWindow,41); if(speaker!=null) speaker.Dispose(); };
        var models=Row(); models.Children.Add(llama);
        Add(models,L("Models"),delegate { Execute("models"); });
        Add(models,"AutoTune",delegate { if(llama.IsChecked!=true) Execute("tune"); else status.Text=L("Ollama only"); });
        Add(models,L("Reset"),delegate { Execute("reset"); });
        settings.Children.Add(models); NativePanel();
        var features=Row(); features.Children.Add(speak); features.Children.Add(memory);
        Add(features,L("History"),delegate { Execute("history"); });
        Add(features,L("Clear"),delegate {
            if(MessageBox.Show(L("Erase local history?"),Title,MessageBoxButton.YesNo)==MessageBoxResult.Yes) Execute("clear");
        });
        settings.Children.Add(features);
        var tools=Row(); tools.Children.Add(new TextBlock { Text="MCP 127.0.0.1:", VerticalAlignment=VerticalAlignment.Center });
        tools.Children.Add(port);
        Add(tools,L("Tools"),delegate { Execute("tools"); });
        Add(tools,L("Call"),delegate { Execute("call"); });
        settings.Children.Add(tools);
        var modes=Row(); modes.Children.Add(vision); modes.Children.Add(browser);
        pane.Children.Add(modes);
        settings.Children.Add(new TextBlock {Text="Ctrl + Alt + Esc  ·  "+L("Stop"),Margin=new Thickness(5)});
        vision.ToolTip=L("Image may include private data");
        try {
            var a=File.ReadAllLines(prefsFile);
            if(a.Length>=8){ llama.IsChecked=a[4]=="True"; speak.IsChecked=a[5]=="True"; memory.IsChecked=a[6]=="True"; port.Text=a[7]; }
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
    }
}
