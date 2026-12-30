// User-facing text must use translation keys only, including English. Edit language resources first.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;

/// <summary>The languages of the interface, the same for Yak and Yak Studio. languages.txt holds English and Russian, languages.he.txt and languages.ar.txt one more language each.
/// A text that is missing there appears in English, and the build does not let that happen.</summary>
static class Tongues {
    /// <summary>In the order of the number that preferences.txt keeps.</summary>
    public static readonly string[] Codes={"en","ru","he","ar"};
    public static int Language;
    public static string Code {get {return Codes[Language];}}
    public static bool FromRight {get {return Language>1;}}
    public static FlowDirection Way {get {return FromRight?FlowDirection.RightToLeft:FlowDirection.LeftToRight;}}
    public static CultureInfo Culture {get {var c=(CultureInfo)CultureInfo.GetCultureInfo(new[]{"en-GB","ru-RU","he-IL","ar-EG"}[Language]).Clone();c.DateTimeFormat.Calendar=new GregorianCalendar();return c;}}
    /// <summary>Every text in every language, by key.</summary>
    public static Dictionary<string,string[]> Read(){
        var all=new Dictionary<string,string[]>();
        foreach(var part in Lines("languages.txt",3))all.Add(part[0],new[]{part[1],part[2],part[1],part[1]});
        for(int n=2;n<Codes.Length;n++)foreach(var part in Lines("languages."+Codes[n]+".txt",2)){string[] row;if(all.TryGetValue(part[0],out row))row[n]=part[1];}
        return all;
    }
    static IEnumerable<string[]> Lines(string name,int many){
        using(var reader=new StreamReader(typeof(Tongues).Assembly.GetManifestResourceStream(name))){string line;while((line=reader.ReadLine())!=null){if(line.Length==0 || line[0]=='#')continue;var part=line.Split('|');if(part.Length==many)yield return part;}}
    }
    /// <summary>Reads the chosen language and fills the texts. Windows of a language written from the right are turned as a whole.</summary>
    public static Dictionary<string,string[]> Load(string preferences,IDictionary<string,string> labels){
        try{var rows=File.ReadAllLines(preferences);int n;if(rows.Length>2 && Int32.TryParse(rows[2],out n) && n>=0 && n<Codes.Length)Language=n;}catch(IOException){}catch(UnauthorizedAccessException){}
        // The character and the marks on the screen lie at places of the screen, so their windows without a frame are not turned.
        if(FromRight)EventManager.RegisterClassHandler(typeof(Window),FrameworkElement.LoadedEvent,new RoutedEventHandler(delegate(object win,RoutedEventArgs e){if(((Window)win).WindowStyle!=WindowStyle.None)((Window)win).FlowDirection=FlowDirection.RightToLeft;}));
        var all=Read();foreach(var one in all)labels[one.Key]=one.Value[Language];
        return all;
    }
    // Latin words inside a Hebrew or Arabic line keep their own order by themselves. Only a sign at the edge of such words, as the bracket in "Qwen3 (8B)", would jump to the other side.
    static readonly Regex Edge=new Regex(@"(?<=[A-Za-z][^\u0590-\u08FF\n]*)([)\]+%])(?![A-Za-z0-9])"),Start=new Regex(@"(?<![^\s\u0590-\u08FF(\[])([+\-~$])(?=\d)|(?<![^\s])([(\[])(?=[A-Za-z][^\u0590-\u08FF\n]*[)\]])");
    /// <summary>The same text with invisible marks where a line from the right would tear a foreign word apart.</summary>
    public static string Tidy(string text){
        if(!FromRight || String.IsNullOrEmpty(text) || !text.Any(c=>c<'\u0250' && Char.IsLetterOrDigit(c)))return text;
        // A path or an address stays one piece.
        text=Regex.Replace(text,@"(?i)(?:https?://|[a-z]:\\|www\.)[^\s\u0590-\u08FF]*",m=>"\u200E"+m.Value+"\u200E");
        return Start.Replace(Edge.Replace(text,"$1\u200E"),"\u200E$0");
    }
}
/// <summary>Windows' own question box, turned for languages that are written from the right.</summary>
static class AskBox {
    static MessageBoxOptions Way {get {return Tongues.FromRight?MessageBoxOptions.RtlReading|MessageBoxOptions.RightAlign:MessageBoxOptions.None;}}
    static MessageBoxResult Usual(MessageBoxButton buttons){return buttons==MessageBoxButton.OK || buttons==MessageBoxButton.OKCancel?MessageBoxResult.OK:MessageBoxResult.Yes;}
    public static MessageBoxResult Show(Window owner,string text,string title,MessageBoxButton buttons,MessageBoxImage sign,MessageBoxResult first){return owner==null?Show(text,title,buttons,sign,first):MessageBox.Show(owner,text,title,buttons,sign,first,Way);}
    public static MessageBoxResult Show(Window owner,string text,string title,MessageBoxButton buttons=MessageBoxButton.OK,MessageBoxImage sign=MessageBoxImage.None){return Show(owner,text,title,buttons,sign,Usual(buttons));}
    public static MessageBoxResult Show(string text,string title,MessageBoxButton buttons,MessageBoxImage sign,MessageBoxResult first){return MessageBox.Show(text,title,buttons,sign,first,Way);}
    public static MessageBoxResult Show(string text,string title,MessageBoxButton buttons=MessageBoxButton.OK){return MessageBox.Show(text,title,buttons,MessageBoxImage.None,Usual(buttons),Way);}
}
