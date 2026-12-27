// User-facing text must use translation keys only, including English. Edit language resources first.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

// One file that holds what Yak learnt and what the person chose, and the guides that explain each part.
sealed partial class Yak {
    bool savingBackup;
    // A drive other than that of Windows is offered first: a backup beside Windows is lost together with it.
    static string BackupFolder(){
        var system=Path.GetPathRoot(Environment.SystemDirectory);
        try{foreach(var drive in DriveInfo.GetDrives())if(drive.DriveType==DriveType.Fixed && drive.IsReady && drive.AvailableFreeSpace>2000000000L && !String.Equals(drive.Name,system,StringComparison.OrdinalIgnoreCase))return drive.Name;}catch(Exception){}
        return Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
    }
    Process BackupJob(string what,string file,string more){
        var start=new ProcessStartInfo(PythonPath(),"-I -B -X utf8 \""+Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"backup.py")+"\" "+what+" \""+file+"\""+more){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=more=="",WorkingDirectory=AppDomain.CurrentDomain.BaseDirectory};
        if(more=="")start.StandardOutputEncoding=Encoding.UTF8;return Process.Start(start);
    }
    async Task<Dictionary<string,object>> BackupAnswer(string what,string file){
        using(var job=BackupJob(what,file,"")){
            var text=await job.StandardOutput.ReadToEndAsync();
            return json.Deserialize<Dictionary<string,object>>(text.Trim());
        }
    }
    static string Part(Dictionary<string,object> from,string name){object value;return from!=null && from.TryGetValue(name,out value) && value!=null?Convert.ToString(value,System.Globalization.CultureInfo.InvariantCulture):"";}
    UIElement[] BackupSettings(){
        var said=Note("backup.help");var row=new WrapPanel();var told=Words("",14,InkSoft);told.Margin=new Thickness(4,4,0,4);told.Visibility=Visibility.Collapsed;Say(told);
        Action<string> tell=delegate(string text){told.Text=text;told.Visibility=Visibility.Visible;};
        Press(row,"backup.save",Role.Primary,async delegate {
            if(savingBackup)return;
            var dialog=new Microsoft.Win32.SaveFileDialog {Title=L("backup.save"),FileName="HeyYak-Backup-"+DateTime.Now.ToString("yyyy-MM-dd"),DefaultExt=".zip",AddExtension=true,OverwritePrompt=true,InitialDirectory=BackupFolder(),Filter=L("backup.filter").Replace('¦','|')};
            if(dialog.ShowDialog(OwnerNow())!=true)return;
            savingBackup=true;tell(L("backup.saving"));
            try{
                var got=await BackupAnswer("save",dialog.FileName);
                if(Part(got,"event")!="saved")tell(L("backup.failed"));
                else{
                    var same=String.Equals(Path.GetPathRoot(dialog.FileName),Path.GetPathRoot(Environment.SystemDirectory),StringComparison.OrdinalIgnoreCase);
                    tell(String.Format(L("backup.saved"),dialog.FileName,Part(got,"mb"))+(same?" "+L("backup.same_drive"):""));
                }
            }catch(Exception){tell(L("backup.failed"));}
            finally{savingBackup=false;}
        });
        Press(row,"backup.restore",Role.Quiet,async delegate {
            if(savingBackup)return;
            if(child!=null || showingSetup || loading || openingMic || speech!=null){tell(L("backup.busy"));return;}
            var dialog=new Microsoft.Win32.OpenFileDialog {Title=L("backup.restore"),CheckFileExists=true,InitialDirectory=BackupFolder(),Filter=L("backup.filter").Replace('¦','|')};
            if(dialog.ShowDialog(OwnerNow())!=true)return;
            savingBackup=true;tell(L("backup.checking"));
            try{
                var got=await BackupAnswer("look",dialog.FileName);
                if(Part(got,"event")!="looked"){tell(L("backup.not_one"));return;}
                if(MessageBox.Show(OwnerNow(),String.Format(L("backup.sure"),Part(got,"day"),Part(got,"files")),L("backup.restore"),MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes){told.Visibility=Visibility.Collapsed;return;}
                if(child!=null || speech!=null || openingMic){tell(L("backup.busy"));return;}
                using(BackupJob("restore",dialog.FileName," --wait "+Process.GetCurrentProcess().Id+" --open \""+typeof(Yak).Assembly.Location+"\"")){}
                Close();
            }catch(Exception){tell(L("backup.failed"));}
            finally{savingBackup=false;}
        });
        Press(row,"guide.open",Role.Quiet,delegate {ShowGuide("backup");});
        return new UIElement[]{said,row,told};
    }
    Window OwnerNow(){return settingsWindow!=null?settingsWindow:this;}
    // After a restore Yak says how it went, once.
    void TellRestored(){
        var file=Path.Combine(home,"restore-result.json");if(!File.Exists(file))return;
        try{
            var got=json.Deserialize<Dictionary<string,object>>(File.ReadAllText(file));File.Delete(file);
            var fine=Part(got,"event")=="restored";var text=L(fine?"backup.restored":"backup.restore_failed");
            object lost;var gone=fine && got.TryGetValue("missing",out lost)?lost as System.Collections.IEnumerable:null;var names=gone==null?"":String.Join(", ",gone.Cast<object>());
            if(names!="")text+="\n\n"+String.Format(L("backup.models_missing"),names);
            MessageBox.Show(this,text,L("app.name"),MessageBoxButton.OK,fine?MessageBoxImage.Information:MessageBoxImage.Warning);
        }catch(Exception){}
    }

    // ---- guides: every part explains itself, also without the internet ----
    Window guideWindow;
    internal static List<string[]> GuideParts(string topic){
        var parts=new List<string[]>();
        for(int n=1;labels.ContainsKey("guide."+topic+".h"+n);n++)parts.Add(new[]{L("guide."+topic+".h"+n),L("guide."+topic+".t"+n)});
        return parts;
    }
    void ShowGuide(string topic){
        if(guideWindow!=null)guideWindow.Close();
        var page=new StackPanel {Margin=new Thickness(32,24,32,32),MaxWidth=680};page.Children.Add(Words(L("guide."+topic+".title"),24,InkMain,true));
        foreach(var part in GuideParts(topic)){
            var head=Words(part[0],17,InkMain,true);head.Margin=new Thickness(0,22,0,6);page.Children.Add(head);
            var text=Words(part[1],15,InkMain);text.LineHeight=23;page.Children.Add(text);
        }
        guideWindow=new Window {Owner=OwnerNow(),Title=L("guide."+topic+".title"),Width=660,Height=680,MinWidth=380,MinHeight=320,WindowStartupLocation=WindowStartupLocation.CenterOwner,Background=Ink("Page"),Content=new ScrollViewer {VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Focusable=true,Content=page}};
        guideWindow.PreviewKeyDown+=delegate(object s,System.Windows.Input.KeyEventArgs e){if(e.Key==System.Windows.Input.Key.Escape)((Window)s).Close();};
        guideWindow.Closed+=delegate(object s,EventArgs e){if(guideWindow==s)guideWindow=null;};guideWindow.Show();
    }
}
