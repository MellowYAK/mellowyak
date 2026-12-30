// User-facing text must use translation keys only, including English. Edit language resources first.
using System;
using System.IO;
using System.Windows;

/// <summary>After an update, each program tells once what is new in the version that runs now.
/// The text of a version is the key whatsnew.N in languages.txt, where N is the alpha number; a version without such a key shows nothing.</summary>
static class WhatsNew {
    /// <summary>Shows the news of this version once per program. which names the program, so Yak and Studio each show it once.</summary>
    public static void Once(Window owner,string which,Func<string,string> say){
        try{
            string version;using(var reader=new StreamReader(typeof(WhatsNew).Assembly.GetManifestResourceStream("VERSION")))version=reader.ReadLine().Trim();
            var mark=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"HeyYak","seen-news-"+which+".txt");
            if(File.Exists(mark) && File.ReadAllText(mark).Trim()==version)return;
            Directory.CreateDirectory(Path.GetDirectoryName(mark));File.WriteAllText(mark,version);
            var number=version.Substring(version.LastIndexOf('.')+1);var key="whatsnew."+number;var text=say(key);
            if(text.StartsWith("["))return; // No news was written for this version.
            MessageBox.Show(owner,text,String.Format(say("whatsnew.title"),version),MessageBoxButton.OK,MessageBoxImage.Information);
        }catch(Exception){} // News never stops the program from starting.
    }
}
