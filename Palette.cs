// User-facing text must use translation keys only, including English. Edit language resources first.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

// The colours of Yak and Yak Studio. The code only names a role such as Accent. The colours stand in themes.json, and what the person changes or saves stands in colors.json beside the other settings, for both programs.
static class Palette {
    public sealed class Book {public string chosen {get;set;} public Dictionary<string,Dictionary<string,string>> own {get;set;}}
    static readonly JavaScriptSerializer json=new JavaScriptSerializer();
    static readonly Dictionary<string,SolidColorBrush> live=new Dictionary<string,SolidColorBrush>();
    internal static readonly Dictionary<string,Dictionary<string,string>> Shipped=new Dictionary<string,Dictionary<string,string>>();
    internal static Func<string,string> Word=key=>key;
    internal static Action<Button> Shape=button=>{};
    internal static Book Mine=new Book();
    static string first="";static DateTime seen;static DispatcherTimer watch;
    internal static readonly string[] Roles={"Flag","OnFlag","Night","OnNight","Accent","OnAccent","Chosen","Page","Side","Text","Soft","Line","Edge","Focus","infoText","info","warnText","warn","Danger","bad","goodText","good","Off","OffText","Pointer"};
    static string Store {get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"HeyYak","colors.json");}}
    // Ordinary windows are drawn without the graphics card: after the screen was off or changed, the card can leave them empty, and its memory is better kept for a model.
    internal static void DrawSafely(){
        EventManager.RegisterClassHandler(typeof(Window),FrameworkElement.LoadedEvent,new RoutedEventHandler(delegate(object sender,RoutedEventArgs args){
            var win=sender as Window;if(win==null || win.AllowsTransparency)return;
            var source=PresentationSource.FromVisual(win) as System.Windows.Interop.HwndSource;
            if(source!=null && source.CompositionTarget!=null)source.CompositionTarget.RenderMode=System.Windows.Interop.RenderMode.SoftwareOnly;
        }));
    }
    static Palette(){
        using(var stream=typeof(Palette).Assembly.GetManifestResourceStream("themes.json"))using(var reader=new StreamReader(stream)){
            var all=json.Deserialize<Dictionary<string,object>>(reader.ReadToEnd());first=(string)all["default"];
            foreach(var one in (Dictionary<string,object>)all["themes"])Shipped[one.Key]=((Dictionary<string,object>)one.Value).ToDictionary(x=>x.Key,x=>(string)x.Value);
        }
        Read();Paint(Current());
    }
    static void Read(){
        try{seen=File.GetLastWriteTimeUtc(Store);Mine=File.Exists(Store)?json.Deserialize<Book>(File.ReadAllText(Store)):null;}catch(Exception){Mine=null;}
        if(Mine==null)Mine=new Book();
        if(Mine.own==null)Mine.own=new Dictionary<string,Dictionary<string,string>>();
        // A theme saved before a role existed takes that colour from the first theme.
        foreach(var own in Mine.own.Values)foreach(var role in Roles)if(!own.ContainsKey(role) || !Valid(own[role]))own[role]=Shipped[first][role];
        if(String.IsNullOrEmpty(Mine.chosen) || !Shipped.ContainsKey(Mine.chosen) && !Mine.own.ContainsKey(Mine.chosen))Mine.chosen=first;
    }
    internal static bool Keep(){
        try{Directory.CreateDirectory(Path.GetDirectoryName(Store));File.WriteAllText(Store,json.Serialize(Mine));seen=File.GetLastWriteTimeUtc(Store);return true;}
        catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}
    }
    internal static Dictionary<string,string> Current(){return Mine.own.ContainsKey(Mine.chosen)?Mine.own[Mine.chosen]:Shipped[Mine.chosen];}
    internal static string Title(string name){return Shipped.ContainsKey(name)?Word(name):name;}
    internal static bool Valid(string color){return color!=null && Regex.IsMatch(color,"^#[0-9A-Fa-f]{6}$");}
    internal static Color Parse(string color){return (Color)ColorConverter.ConvertFromString(color);}
    static Color Mix(Color a,Color b,double share){return Color.FromRgb((byte)(a.R+(b.R-a.R)*share),(byte)(a.G+(b.G-a.G)*share),(byte)(a.B+(b.B-a.B)*share));}
    static double Light(Color c){Func<byte,double> part=v=>{double x=v/255.0;return x<=.03928?x/12.92:Math.Pow((x+.055)/1.055,2.4);};return .2126*part(c.R)+.7152*part(c.G)+.0722*part(c.B);}
    internal static double Contrast(string a,string b){double x=Light(Parse(a)),y=Light(Parse(b));return (Math.Max(x,y)+.05)/(Math.Min(x,y)+.05);}
    // The pairs that stand on each other as text and background.
    static readonly string[][] Pairs={new[]{"Text","Page"},new[]{"Text","Side"},new[]{"Soft","Page"},new[]{"Soft","Side"},new[]{"OnAccent","Accent"},new[]{"Accent","Page"},new[]{"Accent","Chosen"},new[]{"OffText","Off"},new[]{"infoText","info"},new[]{"warnText","warn"},new[]{"Danger","bad"},new[]{"goodText","good"},new[]{"OnAccent","Danger"},new[]{"OnFlag","Flag"},new[]{"OnNight","Night"}};
    internal static List<string[]> Unreadable(Dictionary<string,string> colors){return Pairs.Where(p=>Contrast(colors[p[0]],colors[p[1]])<4.5).ToList();}
    /// <summary>A brush that changes its colour by itself when another theme is chosen.</summary>
    internal static SolidColorBrush Of(string role){
        SolidColorBrush brush;if(live.TryGetValue(role,out brush))return brush;
        throw new ArgumentException(role);
    }
    static void Put(string role,Color color){
        if(SystemParameters.HighContrast)color=Contrasting(role);
        if(live.ContainsKey(role) && !live[role].IsFrozen)live[role].Color=color;else live[role]=new SolidColorBrush(color);
        // Styles and templates freeze what they are given, so they look the role up instead.
        if(Application.Current!=null)Application.Current.Resources[role]=new SolidColorBrush(color);
    }
    // Who asked Windows for strong contrast gets the colours of Windows, whatever theme is chosen here.
    static Color Contrasting(string role){
        if(role.StartsWith("Accent"))return SystemColors.HighlightColor;if(role=="OnAccent" || role=="OnFlag")return SystemColors.HighlightTextColor;if(role=="Pointer" || role=="Flag")return SystemColors.HighlightColor;
        return Array.IndexOf(new[]{"Page","Night","Side","Head","Chosen","ChosenRow","Off","Strip","good","warn","bad","info"},role)>=0?SystemColors.WindowColor:SystemColors.WindowTextColor;
    }
    internal static void Paint(Dictionary<string,string> given){
        var c=new Dictionary<string,Color>();
        foreach(var role in Roles)c[role]=Parse(given.ContainsKey(role) && Valid(given[role])?given[role]:Shipped[first][role]);
        foreach(var one in c)Put(one.Key,one.Value);
        Put("AccentOver",Mix(c["Accent"],Colors.Black,.14));Put("AccentDown",Mix(c["Accent"],Colors.Black,.3));Put("ChosenRow",Mix(c["Chosen"],c["Page"],.6));Put("ChosenText",Mix(c["Accent"],Colors.Black,.1));
        Put("Head",c["Side"]);Put("Strip",c["Text"]);Put("OnStrip",c["Page"]);Put("badText",Mix(c["Danger"],Colors.Black,.12));
        foreach(var kind in new[]{"good","warn","info"})Put(kind+"Edge",Mix(c[kind],c[kind+"Text"],.35));Put("badEdge",Mix(c["bad"],c["Danger"],.35));
    }
    /// <summary>Called when the program has its resources. From then on a change made in the other program shows here too.</summary>
    internal static void Begin(Func<string,string> words){
        Word=words;Paint(Current());
        if(watch!=null)return;
        watch=new DispatcherTimer {Interval=TimeSpan.FromSeconds(2)};
        watch.Tick+=delegate {try{if(File.GetLastWriteTimeUtc(Store)!=seen){Read();Paint(Current());}}catch(Exception){}};
        watch.Start();
    }
    internal static void Export(string file,string name){File.WriteAllText(file,json.Serialize(new Dictionary<string,object> {{"name",Title(name)},{"colors",Current()}}));}
    internal static string Import(string file){
        if(new FileInfo(file).Length>65536)throw new InvalidDataException();
        var all=json.Deserialize<Dictionary<string,object>>(File.ReadAllText(file));var colors=all["colors"] as Dictionary<string,object>;var ready=new Dictionary<string,string>(Shipped[first]);int found=0;
        foreach(var role in Roles)if(colors!=null && colors.ContainsKey(role) && Valid(colors[role] as string)){ready[role]=(string)colors[role];found++;}
        if(found==0)throw new InvalidDataException();
        var name=Free(all.ContainsKey("name") && all["name"] is string?(string)all["name"]:Path.GetFileNameWithoutExtension(file));Mine.own[name]=ready;return name;
    }
    internal static string Free(string name){
        name=name.Trim();if(name.Length==0)name=Word("theme.own");if(name.Length>40)name=name.Substring(0,40);
        string ready=name;for(int n=2;Shipped.ContainsKey(ready) || Mine.own.ContainsKey(ready);n++)ready=name+" "+n;return ready;
    }
}

// One window for the colours, opened from Yak and from Yak Studio alike. Every choice shows at once in both.
sealed class ColorsWindow : Window {
    internal ColorsWindow(Window owner){
        Title=Palette.Word("colors.title");Owner=owner;Width=720;Height=Math.Min(760,SystemParameters.WorkArea.Height-24);MinWidth=560;MinHeight=420;WindowStartupLocation=WindowStartupLocation.CenterScreen;FontFamily=new FontFamily("Segoe UI");Background=Palette.Of("Page");Topmost=owner!=null && owner.Topmost;
        var all=new StackPanel {Margin=new Thickness(24,18,24,18)};all.Children.Add(ColorsView.Line(Title,26,"Text",true));var how=ColorsView.Line(Palette.Word("colors.help"),15,"Soft",false);how.Margin=new Thickness(0,4,0,16);all.Children.Add(how);
        all.Children.Add(new ColorsView(this).Body);Content=new ScrollViewer {VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Content=all};
        KeyDown+=delegate(object s,System.Windows.Input.KeyEventArgs e){if(e.Key==System.Windows.Input.Key.Escape){e.Handled=true;Close();}};
    }
}
sealed class ColorsView {
    readonly Window over;internal readonly StackPanel Body=new StackPanel();
    static string L(string key){return Palette.Word(key);}
    readonly StackPanel list=new StackPanel(),edit=new StackPanel();
    readonly TextBlock note=Line("",14,"Soft",false);
    internal static TextBlock Line(string text,double size,string role,bool bold){return new TextBlock {Text=text,FontSize=size,Foreground=Palette.Of(role),FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center};}
    static Button Press(Panel row,string key,Action action){
        var b=new Button {Content=L(key),MinHeight=44,Padding=new Thickness(14,6,14,6),Margin=new Thickness(0,0,8,8),FontSize=15,FontWeight=FontWeights.SemiBold,Background=Palette.Of("Page"),Foreground=Palette.Of("Text"),BorderBrush=Palette.Of("Edge")};
        System.Windows.Automation.AutomationProperties.SetAutomationId(b,key);Palette.Shape(b);b.Click+=delegate {action();};row.Children.Add(b);return b;
    }
    internal ColorsView(Window window){
        over=window;var body=Body;
        body.Children.Add(list);
        var files=new WrapPanel {Margin=new Thickness(0,12,0,4)};body.Children.Add(files);
        Press(files,"colors.save_as",SaveAs);Press(files,"colors.load",Load);Press(files,"colors.export",SaveFile);Press(files,"colors.delete",Delete);
        System.Windows.Automation.AutomationProperties.SetLiveSetting(note,System.Windows.Automation.AutomationLiveSetting.Polite);note.Margin=new Thickness(0,0,0,12);body.Children.Add(note);
        var single=new StackPanel();var each=Line(L("colors.each_help"),14,"Soft",false);each.Margin=new Thickness(0,2,0,10);single.Children.Add(each);single.Children.Add(edit);
        var fold=new Expander {Header=Line(L("colors.each"),18,"Text",true),Content=single,Margin=new Thickness(0,8,0,0)};System.Windows.Automation.AutomationProperties.SetName(fold,L("colors.each"));body.Children.Add(fold);
        DrawList();DrawEdit();
    }
    void Tell(string text){note.Text=text;}
    void Weak(){var bad=Palette.Unreadable(Palette.Current());Tell(bad.Count==0?"":String.Format(L("colors.weak"),String.Join(", ",bad.Select(p=>L("color."+p[0])+" / "+L("color."+p[1])).ToArray())));}
    void Use(string name){Palette.Mine.chosen=name;Palette.Paint(Palette.Current());bool kept=Palette.Keep();DrawEdit();Weak();if(!kept)Tell(L("colors.not_kept"));}
    void DrawList(){
        list.Children.Clear();
        foreach(var name in Palette.Shipped.Keys.Concat(Palette.Mine.own.Keys).ToArray()){
            string one=name;var colors=Palette.Shipped.ContainsKey(one)?Palette.Shipped[one]:Palette.Mine.own[one];
            var row=new DockPanel {MinHeight=40};var swatches=new StackPanel {Orientation=Orientation.Horizontal};DockPanel.SetDock(swatches,Dock.Right);row.Children.Add(swatches);
            foreach(var role in new[]{"Flag","Accent","Chosen","Side","Text","info"})swatches.Children.Add(new Border {Width=30,Height=30,CornerRadius=new CornerRadius(6),Margin=new Thickness(5,0,0,0),BorderThickness=new Thickness(1),BorderBrush=Palette.Of("Edge"),Background=new SolidColorBrush(Palette.Parse(colors[role]))});
            row.Children.Add(Line(Palette.Title(one),16,"Text",true));
            var pick=new Pick {GroupName="theme",Content=row,IsChecked=one==Palette.Mine.chosen,HorizontalContentAlignment=HorizontalAlignment.Stretch,VerticalContentAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,0,6),Padding=new Thickness(10,0,0,0),FontSize=16};
            // On a page of Yak Studio a theme is chosen in the same kind of row as everything else.
            var row_=Application.Current==null?null:Application.Current.TryFindResource("Choice") as Style;if(row_!=null){pick.ClearValue(Control.PaddingProperty);pick.Style=row_;swatches.Margin=new Thickness(0,0,8,0);}
            System.Windows.Automation.AutomationProperties.SetName(pick,Palette.Title(one));pick.Click+=delegate {Use(one);};list.Children.Add(pick);
        }
    }
    void Change(string role,string color){
        // A theme that came with Yak stays as it is. The first change makes an own copy of it.
        if(Palette.Shipped.ContainsKey(Palette.Mine.chosen)){string name=Palette.Free(String.Format(L("colors.copy"),Palette.Title(Palette.Mine.chosen)));Palette.Mine.own[name]=new Dictionary<string,string>(Palette.Current());Palette.Mine.chosen=name;}
        Palette.Current()[role]=color.ToUpperInvariant();Palette.Paint(Palette.Current());bool kept=Palette.Keep();DrawList();Weak();if(!kept)Tell(L("colors.not_kept"));
    }
    void DrawEdit(){
        edit.Children.Clear();var colors=Palette.Current();
        foreach(var one in Palette.Roles){
            string role=one;var row=new DockPanel {Margin=new Thickness(0,0,0,8)};
            var value=new TextBox {Text=colors[role],Width=104,FontSize=15,FontFamily=new FontFamily("Consolas"),VerticalContentAlignment=VerticalAlignment.Center,Padding=new Thickness(6),MinHeight=40,Background=Palette.Of("Page"),Foreground=Palette.Of("Text"),BorderBrush=Palette.Of("Edge")};
            System.Windows.Automation.AutomationProperties.SetName(value,L("color."+role));System.Windows.Automation.AutomationProperties.SetAutomationId(value,"value."+role);
            var show=new Border {Width=56,Height=32,CornerRadius=new CornerRadius(4),Background=Palette.Of(role)};
            var open=new Button {Content=show,MinWidth=72,MinHeight=44,Margin=new Thickness(10,0,0,0),Background=Palette.Of("Page"),BorderBrush=Palette.Of("Edge"),ToolTip=L("colors.pick")};System.Windows.Automation.AutomationProperties.SetName(open,L("colors.pick")+": "+L("color."+role));
            Palette.Shape(open);
            open.Click+=delegate {
                using(var dialog=new System.Windows.Forms.ColorDialog {FullOpen=true}){
                    var now=Palette.Parse(Palette.Current()[role]);dialog.Color=System.Drawing.Color.FromArgb(now.R,now.G,now.B);
                    if(dialog.ShowDialog()==System.Windows.Forms.DialogResult.OK){string picked="#"+dialog.Color.R.ToString("X2")+dialog.Color.G.ToString("X2")+dialog.Color.B.ToString("X2");value.Text=picked;}
                }
            };
            value.TextChanged+=delegate {string typed=value.Text.Trim();if(typed.Length==6 && typed[0]!='#')typed="#"+typed;if(Palette.Valid(typed) && !String.Equals(typed,Palette.Current()[role],StringComparison.OrdinalIgnoreCase))Change(role,typed);};
            DockPanel.SetDock(open,Dock.Right);DockPanel.SetDock(value,Dock.Right);row.Children.Add(open);row.Children.Add(value);row.Children.Add(Line(L("color."+role),15,"Text",false));edit.Children.Add(row);
        }
    }
    string AskName(string before){
        var ask=new Window {Owner=over,Title=L("colors.save_as"),SizeToContent=SizeToContent.Height,Width=420,WindowStartupLocation=WindowStartupLocation.CenterOwner,ResizeMode=ResizeMode.NoResize,FontFamily=over.FontFamily,Background=Palette.Of("Page"),Topmost=over.Topmost};
        var body=new StackPanel {Margin=new Thickness(20)};body.Children.Add(Line(L("colors.name"),16,"Text",true));
        var name=new TextBox {Text=before,FontSize=16,Padding=new Thickness(8),MinHeight=44,MaxLength=40,Margin=new Thickness(0,8,0,14)};System.Windows.Automation.AutomationProperties.SetName(name,L("colors.name"));body.Children.Add(name);
        var row=new WrapPanel();body.Children.Add(row);Press(row,"colors.keep",delegate {ask.DialogResult=true;}).IsDefault=true;Press(row,"colors.cancel",delegate {ask.DialogResult=false;}).IsCancel=true;
        ask.Content=body;ask.Loaded+=delegate {name.Focus();name.SelectAll();};return ask.ShowDialog()==true?name.Text:null;
    }
    void SaveAs(){
        var name=AskName(Palette.Free(String.Format(L("colors.copy"),Palette.Title(Palette.Mine.chosen))));if(name==null)return;
        name=Palette.Free(name);Palette.Mine.own[name]=new Dictionary<string,string>(Palette.Current());Use(name);DrawList();Tell(String.Format(L("colors.saved"),name));
    }
    void Load(){
        var pick=new Microsoft.Win32.OpenFileDialog {Filter=L("colors.file")+"|*.json"};if(pick.ShowDialog(over)!=true)return;
        try{var name=Palette.Import(pick.FileName);Use(name);DrawList();Tell(String.Format(L("colors.loaded"),name));}catch(Exception){Tell(L("colors.bad_file"));}
    }
    void SaveFile(){
        var pick=new Microsoft.Win32.SaveFileDialog {Filter=L("colors.file")+"|*.json",FileName=Palette.Title(Palette.Mine.chosen)+".json"};if(pick.ShowDialog(over)!=true)return;
        try{Palette.Export(pick.FileName,Palette.Mine.chosen);Tell(String.Format(L("colors.saved"),pick.FileName));}catch(Exception){Tell(L("colors.not_kept"));}
    }
    void Delete(){
        string name=Palette.Mine.chosen;if(Palette.Shipped.ContainsKey(name)){Tell(L("colors.shipped"));return;}
        if(AskBox.Show(over,String.Format(L("colors.delete_ask"),name),L("colors.title"),MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
        Palette.Mine.own.Remove(name);Use(Palette.Shipped.Keys.First());DrawList();
    }
}
