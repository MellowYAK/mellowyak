// User-facing text must use translation keys only, including English. Edit language resources first.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;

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
    /// <summary>A practice window, turned like the others. Its drawing areas keep their own places.</summary>
    public static T Turned<T>(T form) where T:System.Windows.Forms.Form {
        if(FromRight){form.RightToLeft=System.Windows.Forms.RightToLeft.Yes;form.RightToLeftLayout=true;Lists(form.Controls);}
        return form;
    }
    static void Lists(System.Windows.Forms.Control.ControlCollection all){foreach(System.Windows.Forms.Control one in all){var list=one as System.Windows.Forms.ListView;if(list!=null)list.RightToLeftLayout=true;Lists(one.Controls);}}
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
        // What is typed goes its own way: a path, a number or a colour from the left, words of the language from the right.
        if(FromRight){RoutedEventHandler turn=delegate(object box,RoutedEventArgs e){var field=(TextBox)box;var way=field.Text.Any(Char.IsLetterOrDigit) && !field.Text.Any(c=>c>='\u0590' && c<='\u08FF')?FlowDirection.LeftToRight:FlowDirection.RightToLeft;if(field.FlowDirection!=way)field.FlowDirection=way;};
            EventManager.RegisterClassHandler(typeof(TextBox),FrameworkElement.LoadedEvent,turn);EventManager.RegisterClassHandler(typeof(TextBox),TextBox.TextChangedEvent,new TextChangedEventHandler((box,e)=>turn(box,e)));}
        var all=Read();foreach(var one in all)labels[one.Key]=FromRight && one.Value[Language].Contains("{")?Whole(one.Value[Language]):FromRight?Next.Replace(one.Value[Language],"\u200F"):one.Value[Language];
        return all;
    }
    // Latin words inside a Hebrew or Arabic line keep their own order by themselves. Only a sign at the edge of such words, as the bracket in "Qwen3 (8B)", would jump to the other side.
    static readonly Regex Edge=new Regex(@"(?<=[(\[][^()\[\]\u0590-\u08FF\n]*)([)\]])(?![A-Za-z0-9])|(?<=[A-Za-z][^\u0590-\u08FF\n]*)([+%])(?![A-Za-z0-9])"),Start=new Regex(@"(?<![^\s(\[])([+\-~$])(?=\d)|(?<![^\s])([(\[])(?=[A-Za-z][^\u0590-\u08FF\n]*[)\]])");
    // A number and its sign or its Latin unit are one piece: 31% and 35.0 GB, not %31 and GB 35.0.
    static readonly Regex Amount=new Regex(@"(?<![\u200E\w.,\-+~{])[\-+~]?(?:\d[\d.,]*|\{\d+(?::[^}]*)?\})(?:%|\s?(?:[KMGT]i?B|[kMG]?Hz|px|MB/s|x)\b)");
    // 11 / 19 is read from the left also there, and a number that begins the next part of a line ("Qwen3 · 30 December") belongs to the words after it, not to the name before it.
    static readonly Regex Share=new Regex(@"(?<![\w./:])\d+ ?/ ?\d+(?![\w./:])"),Next=new Regex(@"(?<=[·:,;.–—] )(?=\d[\d.,:]*(?: \d[\d.,:]*)* [\u0590-\u08FF])");
    static string Whole(string text){return Amount.Replace(text,"\u200E$0\u200E");}
    /// <summary>The same text with invisible marks where a line from the right would tear a foreign word apart.</summary>
    public static string Tidy(string text){
        if(String.IsNullOrEmpty(text) || !FromRight && !text.Any(c=>c>='\u0590' && c<='\u08FF') || !text.Any(c=>c<'\u0250' && Char.IsLetterOrDigit(c)))return text;
        // A path or an address stays one piece.
        text=Regex.Replace(text,@"(?i)(?:https?://|[a-z]:\\|www\.)[^\s\u0590-\u08FF]*",m=>"\u200E"+m.Value+"\u200E");
        text=Next.Replace(Share.Replace(Whole(text),"\u200E$0\u200E"),"\u200F");
        text=Start.Replace(Edge.Replace(text,"$0\u200E"),"\u200E$0");
        // A sentence of another language keeps its full stop at its own end.
        return Regex.Replace(text,@"(?m)^[^\u0590-\u08FF\r\n]*[A-Za-z][^\u0590-\u08FF\r\n]*$","\u200E$0\u200E");
    }
}
/// <summary>Windows' own question box, turned for languages that are written from the right.</summary>
static class AskBox {
    public static System.Windows.Forms.DialogResult Practice(System.Windows.Forms.IWin32Window owner,string text,string title,System.Windows.Forms.MessageBoxButtons buttons=System.Windows.Forms.MessageBoxButtons.OK){return System.Windows.Forms.MessageBox.Show(owner,text,title,buttons,System.Windows.Forms.MessageBoxIcon.None,System.Windows.Forms.MessageBoxDefaultButton.Button1,Tongues.FromRight?System.Windows.Forms.MessageBoxOptions.RtlReading|System.Windows.Forms.MessageBoxOptions.RightAlign:0);}
    // The question of a practice program stands in front of every window, also when the program itself lies behind another one. Afterwards Yak Studio is in front again if it was before.
    public static System.Windows.Forms.DialogResult Front(System.Windows.Forms.Form owner,string text,string title,System.Windows.Forms.MessageBoxButtons buttons){
        var main=Application.Current==null || !Application.Current.Dispatcher.CheckAccess()?null:Application.Current.MainWindow;bool was=main!=null && main.IsActive,top=owner.TopMost;
        if(owner.WindowState==System.Windows.Forms.FormWindowState.Minimized)owner.WindowState=System.Windows.Forms.FormWindowState.Normal;owner.TopMost=true;owner.Activate();
        try{return Practice(owner,text,title,buttons);}finally{owner.TopMost=top;if(was)main.Dispatcher.BeginInvoke(new Action(delegate {main.Activate();}));}
    }
    static MessageBoxOptions Way {get {return Tongues.FromRight?MessageBoxOptions.RtlReading|MessageBoxOptions.RightAlign:MessageBoxOptions.None;}}
    static MessageBoxResult Usual(MessageBoxButton buttons){return buttons==MessageBoxButton.OK || buttons==MessageBoxButton.OKCancel?MessageBoxResult.OK:MessageBoxResult.Yes;}
    public static MessageBoxResult Show(Window owner,string text,string title,MessageBoxButton buttons,MessageBoxImage sign,MessageBoxResult first){return owner==null?Show(text,title,buttons,sign,first):MessageBox.Show(owner,text,title,buttons,sign,first,Way);}
    public static MessageBoxResult Show(Window owner,string text,string title,MessageBoxButton buttons=MessageBoxButton.OK,MessageBoxImage sign=MessageBoxImage.None){return Show(owner,text,title,buttons,sign,Usual(buttons));}
    public static MessageBoxResult Show(string text,string title,MessageBoxButton buttons,MessageBoxImage sign,MessageBoxResult first){return MessageBox.Show(text,title,buttons,sign,first,Way);}
    public static MessageBoxResult Show(string text,string title,MessageBoxButton buttons=MessageBoxButton.OK){return MessageBox.Show(text,title,buttons,MessageBoxImage.None,Usual(buttons),Way);}
}
