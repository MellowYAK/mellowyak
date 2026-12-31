// User-facing text must use translation keys only, including English. Edit language resources first.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
// The frame of the studio: the places at the side, one page with one scroll bar, the actions below it, and the dark bar with Stop while something runs.
sealed class PageTab : RadioButton {
    protected override AutomationPeer OnCreateAutomationPeer(){return new PageTabPeer(this);}
}
// Looks and works as a tab, so it is announced as one.
sealed class PageTabPeer : RadioButtonAutomationPeer {
    public PageTabPeer(PageTab owner):base(owner){}
    protected override AutomationControlType GetAutomationControlTypeCore(){return AutomationControlType.TabItem;}
}
// Fields beside each other while there is room, and below each other when there is not.
sealed class Fields : Panel {
    public int Most=2;public double Narrowest=250,Across=24,Down=14;
    int Columns(double width){return Double.IsInfinity(width)?Most:Math.Max(1,Math.Min(Most,(int)((width+Across)/(Narrowest+Across))));}
    double Lay(Size size,bool place){
        int columns=Columns(size.Width);double width=Double.IsInfinity(size.Width)?Narrowest:(size.Width-Across*(columns-1))/columns,y=0;
        for(int i=0;i<InternalChildren.Count;i+=columns){
            double high=0;for(int c=0;c<columns && i+c<InternalChildren.Count;c++){var part=InternalChildren[i+c];if(!place)part.Measure(new Size(width,Double.PositiveInfinity));high=Math.Max(high,part.DesiredSize.Height);}
            if(place)for(int c=0;c<columns && i+c<InternalChildren.Count;c++)InternalChildren[i+c].Arrange(new Rect(c*(width+Across),y,width,high));
            y+=high+Down;
        }
        return Math.Max(0,y-Down);
    }
    protected override Size MeasureOverride(Size size){double high=Lay(size,false);return new Size(Double.IsInfinity(size.Width)?Narrowest*Most+Across*(Most-1):size.Width,high);}
    protected override Size ArrangeOverride(Size size){Lay(size,true);return size;}
}
sealed class Line {public string[] Cells {get;set;} public object Tag {get;set;} public string Name {get {return String.Join(", ",Cells.Where(c=>!String.IsNullOrEmpty(c)));}}}
sealed class Job {
    public string Kind="",Page="",Title="",Detail="",Task="",At="",Fetching="";public DateTime Began=DateTime.Now;public double Minutes,FirstPercent=-1;public DateTime FirstAt;public int Done,Total;public bool Stopping;public Action Halt;
    public List<Dictionary<string,object>> Rows=new List<Dictionary<string,object>>();
}
sealed partial class Calibration {
    // ---- small parts ----
    static Style Look(string key){return (Style)Application.Current.FindResource(key);}
    static TextBlock T(string text,double size=16,string color="Text",bool strong=false,double below=0){var t=new TextBlock {Margin=new Thickness(0,0,0,below),Text=Tongues.Tidy(text),FontSize=size,TextWrapping=TextWrapping.Wrap,FontWeight=strong?FontWeights.SemiBold:FontWeights.Normal};t.SetResourceReference(TextBlock.ForegroundProperty,color);return t;}
    static Button B(string text,Action action,string look="Plain",string id=null,string name=null){
        var b=new Button {Content=T(text,15,look=="Primary"?"OnAccent":look=="Halt"?"OnStrip":"Text",true),Style=Look(look),Margin=new Thickness(0,0,10,0)};var words=(TextBlock)b.Content;words.ClearValue(TextBlock.ForegroundProperty);words.TextAlignment=TextAlignment.Center;
        AutomationProperties.SetName(b,name ?? text);if(id!=null)AutomationProperties.SetAutomationId(b,id);b.Click+=delegate {action();};return b;
    }
    static Border Frame(UIElement inside,string back="Page",string edge="Line",double pad=0){var b=new Border {Child=inside,CornerRadius=new CornerRadius(8),BorderThickness=new Thickness(1),Padding=new Thickness(pad),Margin=new Thickness(0,0,0,16),SnapsToDevicePixels=true};b.SetResourceReference(Border.BackgroundProperty,back);b.SetResourceReference(Border.BorderBrushProperty,edge);return b;}
    // kind: good, warn, bad or info. The words say the same as the colour.
    static Border Notice(string kind,string head,string text){
        var inside=new StackPanel();inside.Children.Add(T(head,16,kind+"Text",true));if(!String.IsNullOrEmpty(text)){var t=T(text,15,kind+"Text");t.Margin=new Thickness(0,3,0,0);inside.Children.Add(t);}
        var b=Frame(inside,kind,kind+"Edge",16);AutomationProperties.SetLiveSetting(b,AutomationLiveSetting.Polite);return b;
    }
    static TextBlock Under(string text){var t=T(text,18,"Text",true);t.Margin=new Thickness(0,4,0,10);return t;}
    static StackPanel Labelled(string label,Control field){
        var box=new StackPanel();var words=T(label,15,"Text",true);words.Margin=new Thickness(0,0,0,6);box.Children.Add(words);box.Children.Add(field);AutomationProperties.SetName(field,label);AutomationProperties.SetLabeledBy(field,words);return box;
    }
    // The hint stands in an empty field and says what an empty field means.
    static TextBox Edit(string text,bool fixed_=false,string hint=""){return new TextBox {Text=text,Style=Look("Field"),IsReadOnly=fixed_,Tag=hint};}
    static ComboBox Pick(IEnumerable<KeyValuePair<string,string>> entries,string chosen,Action<string> change){
        var list=new ComboBox {Style=Look("Pick")};foreach(var e in entries){var item=new ComboBoxItem {Content=e.Value,Tag=e.Key};list.Items.Add(item);if(e.Key==chosen)list.SelectedItem=item;}
        if(list.SelectedIndex<0 && list.Items.Count>0)list.SelectedIndex=0;list.SelectionChanged+=delegate {var item=list.SelectedItem as ComboBoxItem;if(item!=null && change!=null)change((string)item.Tag);};return list;
    }
    static string Picked(ComboBox list){var item=list.SelectedItem as ComboBoxItem;return item==null?"":(string)item.Tag;}
    static Tick Mark(string text,bool on,Action<bool> change,string id=null){
        var words=T(text,16);words.ClearValue(TextBlock.ForegroundProperty);var t=new Tick {Content=words,IsChecked=on,Style=Look("Mark")};AutomationProperties.SetName(t,text);if(id!=null)AutomationProperties.SetAutomationId(t,id);t.Click+=delegate {if(change!=null)change(t.IsChecked==true);};return t;
    }
    // One line of a group: what it is, a short explanation, and what can be done with it.
    static FrameworkElement Entry(string head,string text,string badge,params Button[] actions){
        var row=new DockPanel {MinHeight=46};var side=new WrapPanel {VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(12,0,0,0)};foreach(var b in actions.Where(b=>b!=null)){b.Margin=new Thickness(side.Children.Count==0?0:8,0,0,0);side.Children.Add(b);}DockPanel.SetDock(side,Dock.Right);if(side.Children.Count>0)row.Children.Add(side);
        row.Children.Add(Named(head,text,badge));return new Border {Child=row,Padding=new Thickness(18,11,16,11)};
    }
    static StackPanel Named(string head,string text,string badge){
        var box=new StackPanel {VerticalAlignment=VerticalAlignment.Center};var first=new WrapPanel();first.Children.Add(T(head,16,"Text",true));
        if(!String.IsNullOrEmpty(badge)){var b=new Border {Child=T(badge,14,"ChosenText",true),CornerRadius=new CornerRadius(5),Padding=new Thickness(9,1,9,2),Margin=new Thickness(12,0,0,0)};b.SetResourceReference(Border.BackgroundProperty,"Chosen");first.Children.Add(b);}
        box.Children.Add(first);if(!String.IsNullOrEmpty(text)){var t=T(text,15,"Soft");t.Margin=new Thickness(0,3,0,0);box.Children.Add(t);}return box;
    }
    static Border Group(IEnumerable<FrameworkElement> rows){
        var all=new StackPanel();foreach(var row in rows){if(all.Children.Count>0){var line=new Border {Height=1};line.SetResourceReference(Border.BackgroundProperty,"Line");all.Children.Add(line);}all.Children.Add(row);}return Frame(Rounded(all));
    }
    static RadioButton Choice(string group,string head,string text,string badge,bool on,Action chosen,Button action=null,FrameworkElement below=null){
        var inside=new DockPanel();if(action!=null){action.Margin=new Thickness(12,0,0,0);DockPanel.SetDock(action,Dock.Right);inside.Children.Add(action);}
        var named=Named(head,text,badge);if(below!=null){below.Margin=new Thickness(0,8,0,0);named.Children.Add(below);}inside.Children.Add(named);
        var r=new RadioButton {Style=Look("Choice"),GroupName=group,Content=inside,IsChecked=on,HorizontalContentAlignment=HorizontalAlignment.Stretch};AutomationProperties.SetName(r,head+(String.IsNullOrEmpty(badge)?"":", "+badge));AutomationProperties.SetHelpText(r,text ?? "");r.Checked+=delegate {chosen();};return r;
    }
    static WrapPanel Buttons(params Button[] all){var w=new WrapPanel {Margin=new Thickness(0,0,0,12)};foreach(var b in all.Where(b=>b!=null)){b.Margin=new Thickness(0,0,10,8);w.Children.Add(b);}return w;}
    // Columns: title and share of the width. A chosen row tells more below the table, Enter opens its details.
    ListView Sheet(string[] titles,double[] shares,IEnumerable<Line> lines,Action<Line> chosen=null,Action<Line> opened=null){
        var grid=new GridView {AllowsColumnReorder=false,ColumnHeaderContainerStyle=Look("TableHead")};
        for(int i=0;i<titles.Length;i++){
            var cell=new FrameworkElementFactory(typeof(TextBlock));cell.SetBinding(TextBlock.TextProperty,new System.Windows.Data.Binding("Cells["+i+"]"));cell.SetValue(TextBlock.TextWrappingProperty,TextWrapping.Wrap);cell.SetValue(FrameworkElement.MarginProperty,new Thickness(6,8,4,8));cell.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);
            grid.Columns.Add(new GridViewColumn {Header=titles[i],CellTemplate=new DataTemplate {VisualTree=cell},Width=80});
        }
        var view=new ListView {View=grid,Style=Look("Table"),ItemsSource=lines.Select(l=>{if(Tongues.FromRight)for(int n=0;n<l.Cells.Length;n++)l.Cells[n]=Tongues.Tidy(l.Cells[n]);return l;}).ToList(),SelectionMode=SelectionMode.Single};double all=shares.Sum();
        view.SizeChanged+=delegate {double room=Math.Max(200,view.ActualWidth-20);for(int i=0;i<shares.Length;i++)grid.Columns[i].Width=Math.Floor(room*shares[i]/all);};
        view.SelectionChanged+=delegate {if(view.SelectedItem!=null && chosen!=null)chosen((Line)view.SelectedItem);};
        view.KeyDown+=delegate(object s,KeyEventArgs e){if(e.Key==Key.Enter && view.SelectedItem!=null && opened!=null){e.Handled=true;opened((Line)view.SelectedItem);}};
        view.MouseDoubleClick+=delegate {if(view.SelectedItem!=null && opened!=null)opened((Line)view.SelectedItem);};
        // The page scrolls, not the table in it, except where the table fills the page.
        view.PreviewMouseWheel+=delegate(object s,MouseWheelEventArgs e){if(filling)return;e.Handled=true;scroller.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice,e.Timestamp,e.Delta){RoutedEvent=UIElement.MouseWheelEvent});};
        return view;
    }
    static Border Boxed(ListView view){view.Margin=new Thickness(-1,-1,-1,-3);var inside=new Grid();inside.Children.Add(view);return Frame(Rounded(inside));}
    // Coloured rows end where the round corners of their frame begin.
    static FrameworkElement Rounded(FrameworkElement e){e.SizeChanged+=delegate {e.Clip=new RectangleGeometry(new Rect(0,0,e.ActualWidth,e.ActualHeight),7,7);};return e;}

    // ---- the window ----
    Window window;ScrollViewer scroller;StackPanel longBody;DockPanel fullBody;Panel body;bool filling;Grid host;StackPanel side;Border sideFrame,foot,strip;WrapPanel footLeft,footRight;TextBlock noteLine,stripTitle,stripHelp;Button stripStop,menuButton;TextBlock heading;
    string page="model",note="";Job job;bool narrow;readonly List<KeyValuePair<string,string>> past=new List<KeyValuePair<string,string>>();readonly Dictionary<string,Button> nav=new Dictionary<string,Button>();readonly Dictionary<string,Action> pages=new Dictionary<string,Action>();readonly Dictionary<string,string> homes=new Dictionary<string,string>();
    static readonly string[] Steps={"model","speed","skills","improve","summary"},Tools={"abilities","diagnostics","practice","results","activity","colors"};
    static readonly Dictionary<string,string> Pictures=new Dictionary<string,string>{{"colors","M4 4h7v7H4z M13 4h7v7h-7z M4 13h7v7H4z M13 13h7v7h-7z"},{"abilities","M4 6h.1 M8 6h12 M4 12h.1 M8 12h12 M4 18h.1 M8 18h12"},{"diagnostics","M3 5h18M3 12h18M3 19h18M8 2v6M16 9v6M10 16v6"},{"practice","M4 4h16v16H4z M4 10h16 M10 10v10"},{"clicks","M5 3l15 10-7 1-3 7z"},{"results","M4 20V9M11 20V4M18 20v-7"},{"activity","M2 12h5l3-8 4 16 3-8h5"}};
    static void Theme(){
        ResourceDictionary look;using(var stream=typeof(Calibration).Assembly.GetManifestResourceStream("StudioTheme.xaml"))look=(ResourceDictionary)System.Windows.Markup.XamlReader.Load(stream);
        Application.Current.Resources=look;Palette.Shape=button=>{button.Style=Look("Plain");};Palette.Begin(L);
    }
    // The version stands under the menu on every page, so that nobody wonders which one is open.
    static UIElement WithVersion(UIElement menu){
        string number="";try{number=(File.ReadLines(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"VERSION.txt")).FirstOrDefault() ?? "").Split(' ')[0];}catch(IOException){}catch(UnauthorizedAccessException){}
        var all=new DockPanel();if(number!=""){var line=T(String.Format(L("studio.version"),number),13,"Soft");line.Margin=new Thickness(24,8,12,14);AutomationProperties.SetAutomationId(line,"StudioVersion");DockPanel.SetDock(line,Dock.Bottom);all.Children.Add(line);}
        all.Children.Add(menu);return all;
    }
    void BuildShell(Window win){
        window=win;win.SetResourceReference(Control.BackgroundProperty,"Page");win.FontFamily=new FontFamily("Segoe UI Variable Text, Segoe UI");win.FontSize=16;win.UseLayoutRounding=true;
        var all=new Grid();all.ColumnDefinitions.Add(new ColumnDefinition {Width=GridLength.Auto});all.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(1,GridUnitType.Star)});win.Content=all;
        side=new StackPanel {Margin=new Thickness(12,14,12,14)};KeyboardNavigation.SetDirectionalNavigation(side,KeyboardNavigationMode.Cycle);sideFrame=new Border {Width=204,BorderThickness=new Thickness(0,0,1,0),Child=WithVersion(new ScrollViewer {Content=side,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Focusable=false})};sideFrame.SetResourceReference(Border.BackgroundProperty,"Side");sideFrame.SetResourceReference(Border.BorderBrushProperty,"Line");all.Children.Add(sideFrame);
        Action<string> part=delegate(string key){var t=T(L(key),13,"Soft",true);t.Margin=new Thickness(12,side.Children.Count==0?8:18,12,12);side.Children.Add(t);};
        Action<string,int> place=delegate(string key,int number){
            var line=new DockPanel();FrameworkElement sign;
            if(number>0){var digit=T(number.ToString(),14,"Text",true);digit.HorizontalAlignment=HorizontalAlignment.Center;digit.VerticalAlignment=VerticalAlignment.Center;var ring=new Border {Child=digit,Width=28,Height=28,CornerRadius=new CornerRadius(14),BorderThickness=new Thickness(1)};sign=ring;}
            else {var drawing=new System.Windows.Shapes.Path {Data=Geometry.Parse(Pictures[key]),StrokeThickness=1.8,StrokeLineJoin=PenLineJoin.Round,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,Width=24,Height=24};drawing.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty,"Text");sign=drawing;}
            sign.Margin=new Thickness(0,0,12,0);DockPanel.SetDock(sign,Dock.Left);line.Children.Add(sign);var words=T(L("nav."+key));words.ClearValue(TextBlock.ForegroundProperty);words.ClearValue(TextBlock.FontWeightProperty);words.VerticalAlignment=VerticalAlignment.Center;line.Children.Add(words);
            var b=new Button {Style=Look("Nav"),Content=line};AutomationProperties.SetName(b,L("nav."+key));AutomationProperties.SetAutomationId(b,"Nav_"+key);b.Click+=delegate {OpenPart(key);};nav[key]=b;side.Children.Add(b);
        };
        part("nav.setup");for(int i=0;i<Steps.Length;i++)place(Steps[i],i+1);part("nav.tools");foreach(var key in Tools)place(key,0);
        var right=new DockPanel();Grid.SetColumn(right,1);all.Children.Add(right);
        menuButton=B(L("nav.menu"),delegate {sideFrame.Visibility=sideFrame.Visibility==Visibility.Visible?Visibility.Collapsed:Visibility.Visible;},"Plain","Nav_menu");menuButton.HorizontalAlignment=HorizontalAlignment.Left;menuButton.Margin=new Thickness(20,12,0,0);menuButton.Visibility=Visibility.Collapsed;DockPanel.SetDock(menuButton,Dock.Top);right.Children.Add(menuButton);
        // The bar with Stop is empty while it is hidden, so that nobody finds a button without use.
        strip=new Border {Padding=new Thickness(22,14,22,14),MinHeight=82,Visibility=Visibility.Collapsed};strip.SetResourceReference(Border.BackgroundProperty,"Strip");DockPanel.SetDock(strip,Dock.Bottom);right.Children.Add(strip);
        stripTitle=T("",15,"OnStrip",true);AutomationProperties.SetAutomationId(stripTitle,"RunningNow");AutomationProperties.SetLiveSetting(stripTitle,AutomationLiveSetting.Polite);stripHelp=T(L("run.stop_help"),15,"OnStrip");stripStop=B(L("ui.stop"),StopNow,"Halt","StopRun");
        foot=new Border {BorderThickness=new Thickness(0,1,0,0),Padding=new Thickness(36,14,26,14),MinHeight=82};foot.SetResourceReference(Border.BorderBrushProperty,"Line");DockPanel.SetDock(foot,Dock.Bottom);right.Children.Add(foot);
        var below=new StackPanel {VerticalAlignment=VerticalAlignment.Center};foot.Child=below;noteLine=T("",15,"Text",true);noteLine.Margin=new Thickness(0,0,10,10);AutomationProperties.SetAutomationId(noteLine,"StudioNote");AutomationProperties.SetLiveSetting(noteLine,AutomationLiveSetting.Assertive);below.Children.Add(noteLine);
        var acts=new DockPanel();below.Children.Add(acts);footLeft=new WrapPanel();footRight=new WrapPanel {HorizontalAlignment=HorizontalAlignment.Right};DockPanel.SetDock(footLeft,Dock.Left);acts.Children.Add(footLeft);acts.Children.Add(footRight);
        host=new Grid();right.Children.Add(host);longBody=new StackPanel {Margin=new Thickness(36,30,36,12)};scroller=new ScrollViewer {Content=longBody,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Focusable=false};scroller.PreviewMouseWheel+=Wheel;fullBody=new DockPanel {Margin=new Thickness(36,30,36,4)};host.Children.Add(scroller);host.Children.Add(fullBody);
        win.SizeChanged+=delegate {bool now=win.ActualWidth<840;if(now==narrow)return;narrow=now;sideFrame.Visibility=now?Visibility.Collapsed:Visibility.Visible;menuButton.Visibility=now?Visibility.Visible:Visibility.Collapsed;longBody.Margin=fullBody.Margin=new Thickness(now?20:36,now?16:30,now?20:36,12);foot.Padding=new Thickness(now?20:36,14,now?10:26,14);};
        clock=new DispatcherTimer {Interval=TimeSpan.FromSeconds(1)};clock.Tick+=delegate {if(tickJob!=null)tickJob();};StopKey(win);
        win.KeyDown+=delegate(object s,KeyEventArgs e){if(e.Key==Key.Escape && page=="colors"){e.Handled=true;Back("model");}};
    }
    DispatcherTimer clock;Action tickJob;Action<bool> stopKey;
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr window,int id,uint modifiers,uint key);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr window,int id);
    // Ctrl + Alt + End stops from any program, because the practice windows are in front while a check runs.
    void StopKey(Window win){
        win.SourceInitialized+=delegate {
            var source=(System.Windows.Interop.HwndSource)PresentationSource.FromVisual(win);var handle=source.Handle;stopKey=delegate(bool on){if(on)RegisterHotKey(handle,1,3,0x23);else UnregisterHotKey(handle,1);};
            source.AddHook(delegate(IntPtr h,int message,IntPtr w,IntPtr l,ref bool handled){if(message==0x312 && w.ToInt32()==1){handled=true;StopNow();}else if(message==ResultsMessage)Go("results.tests");return IntPtr.Zero;});
        };
    }
    void StopNow(){if(job==null || job.Stopping)return;job.Stopping=true;ShowStrip();if(job.Halt!=null)job.Halt();else StopExam();if(page==job.Page)Draw();}
    void ShowStrip(){
        bool on=job!=null;if(!on){strip.Child=null;strip.Visibility=Visibility.Collapsed;return;}
        stripTitle.Text=job.Stopping?L("run.stopping"):job.Title+(job.Detail==""?"":"  ·  "+job.Detail);stripStop.IsEnabled=!job.Stopping;if(strip.Child!=null)return;
        var inside=new DockPanel();DockPanel.SetDock(stripStop,Dock.Right);var words=new StackPanel {VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,16,0)};foreach(var part in new FrameworkElement[]{stripStop,stripTitle,stripHelp}){var before=part.Parent as Panel;if(before!=null)before.Children.Remove(part);}
        words.Children.Add(stripTitle);words.Children.Add(stripHelp);stripStop.Margin=new Thickness(0);stripStop.VerticalAlignment=VerticalAlignment.Center;inside.Children.Add(stripStop);inside.Children.Add(words);strip.Child=inside;strip.Visibility=Visibility.Visible;
    }
    void Begin(Job one){job=one;note="";if(!String.IsNullOrEmpty(one.Kind))Note("work_started",one.Kind);if(stopKey!=null)stopKey(true);ShowStrip();clock.Interval=TimeSpan.FromMilliseconds(one.Page=="speed.run"?500:1000);clock.Start();if(one.Page!="")Go(one.Page);else Draw();}
    void Finish(){if(job!=null && !String.IsNullOrEmpty(job.Kind))Note(job.Stopping?"work_stopped":"work_ended",job.Kind);job=null;tickJob=null;clock.Stop();if(stopKey!=null)stopKey(false);ShowStrip();}

    // ---- pages ----
    void Add(string name,string part,Action draw){pages[name]=draw;homes[name]=part;}
    static string KeyOf(object part){var e=part as FrameworkElement;if(e==null)return "";var id=AutomationProperties.GetAutomationId(e);return e.GetType().Name+"|"+(id!=""?id:AutomationProperties.GetName(e));}
    static IEnumerable<DependencyObject> Inside(DependencyObject root){for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++){var c=VisualTreeHelper.GetChild(root,i);yield return c;foreach(var d in Inside(c))yield return d;}}
    void FocusOn(string key){
        if(String.IsNullOrEmpty(key) || key.EndsWith("|"))return;window.Dispatcher.BeginInvoke(DispatcherPriority.Input,new Action(delegate {if(!window.IsActive)return;var part=Inside((DependencyObject)window.Content).OfType<FrameworkElement>().FirstOrDefault(e=>e.Focusable && e.IsVisible && KeyOf(e)==key);if(part==null)return;part.Focus();var box=part as TextBox;if(box!=null)box.CaretIndex=box.Text.Length;}));
    }
    // Opening a page never starts or stores anything.
    void Go(string to){
        if(elsewhere)return;
        if(to==page){Draw();return;}
        // The engines are opened from several places. The menu keeps showing the one the person came from.
        if(to=="engines" || to.StartsWith("manual."))homes[to]=homes[page]=="diagnostics"?"diagnostics":"speed";
        if(page=="speed.results" && speed!=null && Value(speed,"keep_reason")=="stopped")speed=null; // That a search was stopped is news only once.
        past.Add(new KeyValuePair<string,string>(page,KeyOf(Keyboard.FocusedElement)));if(past.Count>40)past.RemoveAt(0);note="";Turn(to);
        if(heading!=null && window.IsActive)heading.Focus();
    }
    // One notch of the wheel moves the page by a visible step, wherever the pointer stands. A list that scrolls by itself keeps its own wheel.
    void Wheel(object s,MouseWheelEventArgs e){
        if(filling)return;
        for(var at=e.OriginalSource as DependencyObject;at!=null;at=at is Visual?VisualTreeHelper.GetParent(at):LogicalTreeHelper.GetParent(at)){
            var view=at as ScrollViewer;if(view==null)continue;
            if(view==scroller){scroller.ScrollToVerticalOffset(scroller.VerticalOffset-e.Delta);e.Handled=true;return;}
            if(view.ScrollableHeight>0)return;
        }
    }
    void Turn(string to){if(elsewhere)return;if(to=="speed" && ForEyes)to="sight";page=to;scroller.ScrollToTop();if(narrow)sideFrame.Visibility=Visibility.Collapsed;Draw();}
    // Back to where the person came from, with the focus on the button that led away.
    void Back(string otherwise){
        if(elsewhere)return;
        while(past.Count>0){var last=past[past.Count-1];past.RemoveAt(past.Count-1);if(last.Key==page || last.Key.EndsWith(".run"))continue;note="";Turn(last.Key);FocusOn(last.Value);return;}
        note="";Turn(otherwise);
    }
    void Put(UIElement part){if(filling)DockPanel.SetDock(part,Dock.Top);body.Children.Add(part);}
    void PutLow(UIElement part){if(filling)DockPanel.SetDock(part,Dock.Bottom);body.Children.Add(part);}
    void Top(string head,string help){
        heading=T(head,31,"Text",true);heading.FontFamily=new FontFamily("Segoe UI Variable Display, Segoe UI");heading.Focusable=true;heading.FocusVisualStyle=null;KeyboardNavigation.SetIsTabStop(heading,false);AutomationProperties.SetAutomationId(heading,"PageTitle");heading.Margin=new Thickness(0,0,0,6);Put(heading);
        if(!String.IsNullOrEmpty(help)){var t=T(help,16,"Soft");t.Margin=new Thickness(0,0,0,18);Put(t);}
    }
    void TabRow(params string[] names){
        var row=new WrapPanel();KeyboardNavigation.SetDirectionalNavigation(row,KeyboardNavigationMode.Cycle);
        foreach(var name in names){string to=name;var t=new PageTab {Style=Look("Tab"),Content=L("tab."+name),GroupName="tabs",IsChecked=name==page};AutomationProperties.SetAutomationId(t,"Tab_"+name);AutomationProperties.SetName(t,L("tab."+name));t.Checked+=delegate {if(page!=to){past.RemoveAll(p=>names.Contains(p.Key));note="";Turn(to);FocusOn("PageTab|Tab_"+to);}};row.Children.Add(t);}
        var line=new Border {Child=row,BorderThickness=new Thickness(0,0,0,1),Margin=new Thickness(0,0,0,18)};line.SetResourceReference(Border.BorderBrushProperty,"Line");Put(line);
    }
    void Left(params Button[] all){foreach(var b in all.Where(b=>b!=null))footLeft.Children.Add(b);}
    void Right(params Button[] all){foreach(var b in all.Where(b=>b!=null))footRight.Children.Add(b);}
    static readonly HashSet<string> Full=new HashSet<string>{"results.tests","results.vision","results.models","results.chats","results.requests","results.parts","test","fields","activity"};
    void Draw(){
        string focus=window.IsKeyboardFocusWithin?KeyOf(Keyboard.FocusedElement):"";bool inBody=focus!="" && (host.IsKeyboardFocusWithin || foot.IsKeyboardFocusWithin);tickJob=null;
        longBody.Children.Clear();fullBody.Children.Clear();footLeft.Children.Clear();footRight.Children.Clear();filling=Full.Contains(page);body=filling?(Panel)fullBody:longBody;scroller.Visibility=filling?Visibility.Collapsed:Visibility.Visible;fullBody.Visibility=filling?Visibility.Visible:Visibility.Collapsed;
        pages[page]();
        noteLine.Text=note;noteLine.Visibility=note==""?Visibility.Collapsed:Visibility.Visible;foot.Visibility=footLeft.Children.Count+footRight.Children.Count==0 && note==""?Visibility.Collapsed:Visibility.Visible;
        foreach(var one in nav){
            NavWords(one.Key,one.Value);bool here=homes[page]==one.Key;one.Value.Tag=here?"here":null;AutomationProperties.SetItemStatus(one.Value,here?L("wizard.here"):"");var line=(DockPanel)one.Value.Content;var ring=line.Children[0] as Border;
            if(ring!=null){ring.SetResourceReference(Border.BackgroundProperty,here?"Accent":"Page");ring.SetResourceReference(Border.BorderBrushProperty,here?"Accent":"Edge");((TextBlock)ring.Child).SetResourceReference(TextBlock.ForegroundProperty,here?"OnAccent":"Text");}
            else ((System.Windows.Shapes.Path)line.Children[0]).SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty,here?"ChosenText":"Text");
        }
        if(inBody)FocusOn(focus);
    }
    void Say(string text){note=text;Draw();}

    // ---- the scripts behind the pages ----
    // No script of this window outlives it. Each is asked to stop first, because it keeps what it measured; one that does not answer in time is ended, and its engine ends with it.
    void EndScripts(){
        var left=new List<Process>(helpers);if(exam!=null)left.Add(exam);var until=DateTime.UtcNow.AddSeconds(8);
        foreach(var p in left)try{if(!p.HasExited){p.StandardInput.Write("stop\n");p.StandardInput.Flush();}}catch(InvalidOperationException){}catch(IOException){}
        foreach(var p in left)try{if(!p.WaitForExit((int)Math.Max(0,(until-DateTime.UtcNow).TotalMilliseconds)))p.Kill();}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
    }
    readonly List<Process> helpers=new List<Process>();int waiting=0;bool elsewhere;
    Process Script(string name,string arguments,Action<Dictionary<string,object>> show,Action ended){
        var program=PythonPath();var script=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,name);if(program.Length==0 || !File.Exists(script))return null;
        var p=new Process {EnableRaisingEvents=true,StartInfo=new ProcessStartInfo(program,"-I -X utf8 \""+script+"\" --language "+language+" "+arguments){UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,StandardOutputEncoding=Encoding.UTF8}};
        var reader=new System.Web.Script.Serialization.JavaScriptSerializer {MaxJsonLength=Int32.MaxValue};
        // The last lines may still be on their way when the program ends, so the end is told after the last line.
        p.OutputDataReceived+=delegate(object s,DataReceivedEventArgs e){window.Dispatcher.BeginInvoke(new Action(delegate {if(e.Data==null){ended();return;}try{show(reader.Deserialize<Dictionary<string,object>>(e.Data));}catch(ArgumentException){}catch(InvalidOperationException){}}));};
        try{p.Start();p.BeginOutputReadLine();return p;}catch(System.ComponentModel.Win32Exception){return null;}
    }
    // Reads or changes something small. Nothing small is changed while a check runs.
    void Ask(string script,string arguments,bool changes,Action<Dictionary<string,object>> show,Action ended){
        if(changes && (job!=null || waiting>0)){Say(L("run.busy"));return;}
        Process p=null;if(changes){waiting++;Say(L("run.wait"));}
        p=Script(script,arguments,show,delegate {helpers.Remove(p);if(changes){waiting--;note="";}ended();Draw();});
        if(p==null){if(changes)waiting--;Say(L("exam.missing"));}else helpers.Add(p);
    }
    // Every long piece of work goes through here: the bar with Stop appears, and only one can run.
    bool Run(Job one,string script,string arguments,Action<Dictionary<string,object>> show,Action ended){
        if(job!=null || waiting>0){Say(L("run.busy"));return false;}bool taken=false;var from=page;
        var p=Script(script,arguments,delegate(Dictionary<string,object> row){if(Value(row,"event")=="busy")taken=true;Progress(one,row);show(row);if(job==one){
                if(one.Page=="speed.run"){if(Value(row,"event")=="speed_phase")return;ShowStrip();return;}
                ShowStrip();if(page==one.Page)Draw();
            }},delegate {
            // Someone who opened another page meanwhile stays there. The practice pages are opened by the examination itself.
            exam=null;Finish();elsewhere=page!=(one.Page==""?from:one.Page) && homes[page]!="practice";if(elsewhere)note="";try{ended();}finally{if(elsewhere && note=="" && job==null)note=String.Format(L("run.finished"),one.Title);elsewhere=false;}if(taken)note=L("wizard.busy");Draw();});
        if(p==null){Say(L("exam.missing"));return false;}
        exam=p;Begin(one);return true;
    }
    void Progress(Job one,Dictionary<string,object> row){
        var kind=Value(row,"event");
        if(kind=="start"){one.Total=(int)Number(row,"tasks");one.Done=0;}
        if(kind=="tune_start" || kind=="compare_model" || kind=="tune_try")one.Total=one.Done=0;
        if(kind=="compare_model")one.Detail=Nice(Value(row,"model"));
        if(kind=="working"){one.Task=Value(row,"task");if(one.Kind!="improve")one.Detail=L("exam.name_"+one.Task);}
        if(kind=="result"){one.Done++;one.Rows.Add(row);}
        if(kind=="again" || kind=="helped")one.Detail=String.Format(L("exam."+kind),L("exam.name_"+Value(row,"task")));
        if(kind=="tune_try")one.Detail=String.Format(L("studio2.try"),Value(row,"number"),Value(row,"all"),SettingName(Value(row,"setting")),SettingValue(Value(row,"setting"),Value(row,"value")));
        if(kind=="tune_confirm")one.Detail=L("studio2.confirm");
        if(kind=="speed_try" && one.Page!="speed.run")one.Detail=String.Format(L("wizard.speed_try"),Value(row,"number"),Value(row,"all"),Engine(Value(Part(row,"value"),"engine")));
        if(kind=="speed_try")one.Done=Math.Max(0,(int)Number(row,"number")-1);
        if(kind=="speed_round")one.Detail=String.Format(L("wizard.speed_round"),Value(row,"number"),Value(row,"all"));
        if(kind=="speed_engine")one.Detail=String.Format(L("wizard.speed_engine"),Engine(Value(row,"kind")));
        if(kind=="speed_start" || kind=="speed_confirm" || kind=="speed_web" || kind=="speed_other")one.Detail=L("wizard."+kind);
        if(kind=="see_result")one.Detail=String.Format(L("wizard.see_try"),Value(row,"number"),Value(row,"tests"));
        if(kind=="contest_try"){one.At=String.Format(L("contest.try"),Value(row,"number"),Value(row,"all"),Nice(Value(row,"model")),Engine(Value(row,"engine")));one.Detail=one.At;one.Total=(int)Number(row,"all");one.Done=(int)Number(row,"number")-1;}
        if(kind=="contest_question")one.Detail=one.At+" "+String.Format(L("contest.question"),Value(row,"number"),Value(row,"all"));
        if(kind=="prove_start")one.Detail=L("proof.start");if(kind=="strain_start")one.Detail=L("strain.start");
        if(kind=="strain_result")one.Detail=String.Format(L("strain.row"),Value(row,"tokens"),Value(row,"wait"),Value(row,"reading"),Value(row,"writing"));
        if(kind=="engine_start")one.Fetching=Engine(Value(row,"name"));if(kind=="engine_unpack")one.Detail=L("layout.engine_unpack");
        if(kind=="get"){
            one.Detail=String.Format(L("wizard.get"),one.Fetching!=""?one.Fetching:Nice(Value(row,"model")),Value(row,"percent"),Value(row,"gb"));
            // How long it still takes, from what came since this download began. The part that was here before does not count.
            double now=Number(row,"percent");if(one.FirstPercent<0 || now<one.FirstPercent){one.FirstPercent=now;one.FirstAt=DateTime.Now;}
            double took=(DateTime.Now-one.FirstAt).TotalSeconds,came=now-one.FirstPercent;if(took>=5 && came>=2 && now<100)one.Detail+=" · "+String.Format(L("get.left"),Math.Max(1,Math.Ceiling(took/came*(100-now)/60)));
        }
        if(kind=="speed_base" || kind=="speed_result" || kind=="contest_result" || kind=="tune_base" || kind=="tune_result" || kind=="compare_result")one.Rows.Add(row);
    }
    // How far it is. A bar appears only when the end is known.
    void RunningCard(string head,string text){
        var box=new StackPanel();box.Children.Add(T(head,18,"Text",true));if(!String.IsNullOrEmpty(text)){var t=T(text,16);t.Margin=new Thickness(0,6,0,0);box.Children.Add(t);}
        bool timed=job.Minutes>0,counted=job.Total>0 && !timed;var words=T("",15,"Text");words.Margin=new Thickness(0,8,0,0);Border fill=null;Grid bar=null;
        if(timed || counted){bar=new Grid {Height=9,Margin=new Thickness(0,14,0,2)};var back=new Border {CornerRadius=new CornerRadius(5)};back.SetResourceReference(Border.BackgroundProperty,"Line");fill=new Border {CornerRadius=new CornerRadius(5),HorizontalAlignment=HorizontalAlignment.Left};fill.SetResourceReference(Border.BackgroundProperty,"Accent");bar.Children.Add(back);bar.Children.Add(fill);box.Children.Add(bar);}
        box.Children.Add(words);var one=job;
        tickJob=delegate {
            double minutes=(DateTime.Now-one.Began).TotalMinutes;words.Text=counted?String.Format(L("run.tasks"),one.Done,one.Total):timed?String.Format(L("run.of_minutes"),(int)minutes,(int)one.Minutes):String.Format(L("run.minutes"),(int)minutes);
            if(bar!=null)fill.Width=bar.ActualWidth*Math.Max(0,Math.Min(1,counted?(double)one.Done/one.Total:minutes/one.Minutes));
        };if(bar!=null)bar.SizeChanged+=delegate {if(tickJob!=null && job==one)tickJob();};tickJob();Put(Frame(box,"Page","Line",18));
    }
    bool Sure(string text,string head){return AskBox.Show(window,text,head,MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes;}

    // ---- reading what the scripts tell ----
    static string Short(string model){var s=(model ?? "").Split('/').Last();return s.EndsWith(".gguf",StringComparison.OrdinalIgnoreCase)?s.Substring(s.LastIndexOf(':')+1,s.Length-s.LastIndexOf(':')-6):s;}
    static string Engine(string kind){return Configs.Named(L,"layout.engine_"+(String.IsNullOrEmpty(kind)?"base":kind),kind);}
    static string Seconds(double s){return String.Format(L("unit.seconds"),s.ToString("0.#",CultureInfo.CurrentCulture));}
    static string Money(double dollars){return "$"+dollars.ToString(dollars!=0 && dollars<.1?"0.0000":"0.00",CultureInfo.InvariantCulture);}
    static string Count(double n){return n.ToString("N0",CultureInfo.InvariantCulture);}
    static string Plain(object v){if(v==null)return "";var many=v as System.Collections.IEnumerable;return v is string || many==null?Convert.ToString(v,CultureInfo.InvariantCulture):String.Join(", ",many.Cast<object>().Select(Plain));}
}
