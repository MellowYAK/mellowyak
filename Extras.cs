// User-facing text must use translation keys only, including English. Edit language resources first.
using System;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Collections.Generic;

// WPF reports buttons that are not shown to screen readers and other assistive tools. A person who relies on them
// would hear "Approve" with nothing to approve, so a button takes part only while it is shown.
sealed class ShownButton : System.Windows.Controls.Button {
    public ShownButton(){
        IsVisibleChanged+=delegate {
            var peer=System.Windows.Automation.Peers.UIElementAutomationPeer.FromElement(this);
            if(peer==null)return;
            peer.InvalidatePeer();
            var parent=peer.GetParent();
            if(parent!=null)parent.InvalidatePeer();
        };
    }
    protected override System.Windows.Automation.Peers.AutomationPeer OnCreateAutomationPeer(){return new Peer(this);}
    sealed class Peer : System.Windows.Automation.Peers.ButtonAutomationPeer {
        public Peer(System.Windows.Controls.Button owner):base(owner){}
        protected override bool IsControlElementCore(){return Owner.IsVisible && base.IsControlElementCore();}
        protected override bool IsContentElementCore(){return Owner.IsVisible && base.IsContentElementCore();}
        protected override System.Collections.Generic.List<System.Windows.Automation.Peers.AutomationPeer> GetChildrenCore(){return Owner.IsVisible?base.GetChildrenCore():null;}
    }
}
sealed partial class Yak {
    // A ring around the pointer shows where Yak acts. It takes no clicks or focus and is left out of screen pictures.
    System.Windows.Window actionRing;
    System.Windows.Threading.DispatcherTimer actionRingTimer;
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool SetWindowDisplayAffinity(IntPtr window,uint affinity);
    [System.Runtime.InteropServices.DllImport("user32.dll",EntryPoint="SetWindowPos")]
    static extern bool PlaceActionRing(IntPtr window,IntPtr after,int x,int y,int width,int height,uint flags);
    // The calibration is a program of its own, so that Yak can also practise on it like on any other program.
    void ShowClickLab(){OpenStudio("");}
    // Studio waits for this sign and ends itself with everything that it started.
    static void CloseStudio(){
        try{using(var leaving=System.Threading.EventWaitHandle.OpenExisting("Local\\HeyYak-Leaving"))leaving.Set();}
        catch(System.Threading.WaitHandleCannotBeOpenedException){}catch(UnauthorizedAccessException){}catch(System.IO.IOException){}
    }
    void OpenStudio(string page){
        // The settings stay above every window, so they would hide the one that opens now.
        if(settingsWindow!=null)settingsWindow.Close();
        var program=System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"YakCalibration.exe");
        // Windows lets a program come to the front only when the one in front allows it.
        AllowSetForegroundWindow(-1);
        try{System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(program,"\""+PythonPath()+"\""+(page.Length>0?" "+page:"")){UseShellExecute=false,WorkingDirectory=AppDomain.CurrentDomain.BaseDirectory}).Dispose();}
        catch(Exception ex){HostLog(ex.GetType().Name);status.Text=L("clicks.failed");}
    }
    public sealed class RingChoice {public bool ring {get;set;} public RingChoice(){ring=true;}}
    bool RingWanted(){
        try{var path=System.IO.Path.Combine(home,"click-settings.json");return !System.IO.File.Exists(path) || json.Deserialize<RingChoice>(System.IO.File.ReadAllText(path)).ring;}catch(Exception){return true;}
    }
    void ShowActionRing(){
        if(!RingWanted())return;
        try{
            const int size=56;
            var at=System.Windows.Forms.Cursor.Position;
            if(actionRing==null){
                var ring=new System.Windows.Window {WindowStyle=System.Windows.WindowStyle.None,AllowsTransparency=true,Background=System.Windows.Media.Brushes.Transparent,
                    ShowInTaskbar=false,ShowActivated=false,Topmost=true,Focusable=false,IsHitTestVisible=false,Width=size,Height=size,Left=-4000,Top=-4000,ResizeMode=System.Windows.ResizeMode.NoResize,
                    Content=new System.Windows.Shapes.Ellipse {Stroke=Ink("Pointer"),StrokeThickness=5,Margin=new System.Windows.Thickness(2)}};
                var handle=new System.Windows.Interop.WindowInteropHelper(ring).EnsureHandle();
                // Transparent for the mouse, no activation, no entry in the window switcher.
                SetWindowStyleBits(handle,-20,WindowStyleBits(handle,-20)|0x20|0x80|0x8000000);
                // Without this the ring would hide part of the next picture, so it is not shown at all then.
                if(!SetWindowDisplayAffinity(handle,0x11)){ring.Close();return;}
                actionRing=ring;
                actionRingTimer=new System.Windows.Threading.DispatcherTimer {Interval=TimeSpan.FromMilliseconds(700)};
                actionRingTimer.Tick+=delegate {actionRingTimer.Stop();actionRing.Hide();};
                Closed+=delegate {actionRing.Close();};
            }
            actionRing.Show();
            PlaceActionRing(new System.Windows.Interop.WindowInteropHelper(actionRing).Handle,new IntPtr(-1),at.X-size/2,at.Y-size/2,size,size,0x10);
            actionRingTimer.Stop();actionRingTimer.Start();
        }catch(Exception ex){HostLog(ex.GetType().Name);}
    }
    // How Yak sees: a frame around every element that Yak finds, with its id, its kind and its name. It takes no clicks and is left out of the pictures that Yak takes.
    System.Windows.Window seenWindow;System.Windows.Controls.Canvas seenCanvas,liveCanvas;System.Windows.Threading.DispatcherTimer seenTimer;System.Diagnostics.Process seenWatch;
    bool SeenOn(){return !System.IO.File.Exists(System.IO.Path.Combine(home,"show-seen-off.flag"));} // On until the person turns it off.
    bool SeenInShots(){return System.IO.File.Exists(System.IO.Path.Combine(home,"seen-in-shots.flag"));} // The person wants to capture the frames, for example to send them on.
    IntPtr seenHandle;
    bool PlanOn(){return !System.IO.File.Exists(System.IO.Path.Combine(home,"show-plan-off.flag"));}
    void ShowSeen(string text){ShowSeen(text,false);}
    /// <summary>live: what the reader of all open windows found now. Otherwise: what Yak found while working, with the ids he uses, for 30 s.</summary>
    void ShowSeen(string text,bool live){
        bool forPlan=text=="[]" && !live && PlanOn(); // The War Room view needs the same window, also when the frames are off.
        if(!SeenOn() && !forPlan){
            // The switch is off: the reader stops, and old frames and an old War Room do not stay on the screen.
            if(seenWatch!=null){try{seenWatch.Kill();}catch(Exception){}seenWatch=null;}
            if(liveCanvas!=null)liveCanvas.Children.Clear();
            if(!PlanOn() && planCanvas!=null)planCanvas.Children.Clear();
            if(seenWindow!=null && (planCanvas==null || planCanvas.Children.Count==0))seenWindow.Hide();return;}
        try{
            var all=json.DeserializeObject(text??"[]") as object[];if(all==null)return;
            if(seenWindow==null){
                seenCanvas=new System.Windows.Controls.Canvas();liveCanvas=new System.Windows.Controls.Canvas();
                var layers=new System.Windows.Controls.Grid();layers.Children.Add(liveCanvas);layers.Children.Add(seenCanvas);
                var made=new System.Windows.Window {WindowStyle=System.Windows.WindowStyle.None,AllowsTransparency=true,Background=System.Windows.Media.Brushes.Transparent,
                    ShowInTaskbar=false,ShowActivated=false,Topmost=true,Focusable=false,IsHitTestVisible=false,ResizeMode=System.Windows.ResizeMode.NoResize,Content=layers};
                var handle=new System.Windows.Interop.WindowInteropHelper(made).EnsureHandle();
                SetWindowStyleBits(handle,-20,WindowStyleBits(handle,-20)|0x20|0x80|0x8000000);
                if(!SetWindowDisplayAffinity(handle,SeenInShots()?0u:0x11u)){made.Close();return;}
                seenWindow=made;seenHandle=handle;
                seenTimer=new System.Windows.Threading.DispatcherTimer {Interval=TimeSpan.FromSeconds(30)};
                seenTimer.Tick+=delegate {seenTimer.Stop();seenCanvas.Children.Clear();if(seenWatch==null)seenWindow.Hide();};
                Closed+=delegate {StopSeenWatch();seenWindow.Close();};
            }
            seenWindow.Left=SystemParameters.VirtualScreenLeft;seenWindow.Top=SystemParameters.VirtualScreenTop;seenWindow.Width=SystemParameters.VirtualScreenWidth;seenWindow.Height=SystemParameters.VirtualScreenHeight;
            SetWindowDisplayAffinity(seenHandle,SeenInShots()?0u:0x11u); // The switch takes effect at once.
            var canvas=live?liveCanvas:seenCanvas;canvas.Visibility=Visibility.Visible;
            canvas.Children.Clear();var units=Units();double ox=SystemParameters.VirtualScreenLeft,oy=SystemParameters.VirtualScreenTop;
            var pink=new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb((byte)(live?150:220),0x4F,0xC3,0xF7)); // Calm sky blue: seen at once, easy on the eyes.
            var under=new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb((byte)(live?190:220),0x1E,0x2A,0x3A));
            var placed=new List<Rect>();
            foreach(object one in all){
                var row=one as object[];if(row==null || row.Length<7)continue;
                var a=units.Transform(new Point(Convert.ToDouble(row[0]),Convert.ToDouble(row[1])));var b=units.Transform(new Point(Convert.ToDouble(row[2]),Convert.ToDouble(row[3])));
                int family=KindFamily(Convert.ToString(row[4]));var stroke=KindBrush(family,live?170:230);
                var box=new System.Windows.Shapes.Rectangle {Width=Math.Max(2,b.X-a.X),Height=Math.Max(2,b.Y-a.Y),Stroke=stroke,StrokeThickness=family==4?1:live?1.2:1.6};
                if(family==4)box.StrokeDashArray=new System.Windows.Media.DoubleCollection(new double[]{4,3}); // Groups and areas are dashed, so that what lies inside them stands out.
                System.Windows.Controls.Canvas.SetLeft(box,a.X-ox);System.Windows.Controls.Canvas.SetTop(box,a.Y-oy);canvas.Children.Add(box);
                string name=Convert.ToString(row[5]),id=Convert.ToString(row[6]);
                if(live && name.Length==0 && id.Length==0)continue; // A frame alone says enough for a part without name or id.
                // A label is only written where no other label stands already: one over the other nobody can read.
                double width=Math.Min(live?150:240,Math.Max(40,b.X-a.X));var spot=new Rect(a.X-ox,Math.Max(0,a.Y-oy-13),width,13);
                if(placed.Exists(p=>p.IntersectsWith(spot)))continue;placed.Add(spot);
                var tag=new System.Windows.Controls.TextBlock {Text=live?(id.Length>0?"#"+id+" ":"")+name:(id.Length>0?id+" ":"")+Convert.ToString(row[4])+(name.Length>0?": "+name:""),FontSize=live?10:11,
                    Foreground=System.Windows.Media.Brushes.White,Background=under,Padding=new Thickness(2,0,2,0),MaxWidth=width,TextTrimming=TextTrimming.CharacterEllipsis};
                System.Windows.Controls.Canvas.SetLeft(tag,spot.X);System.Windows.Controls.Canvas.SetTop(tag,spot.Y);canvas.Children.Add(tag);
            }
            if(live){
                // Which colour is which kind of thing.
                var legend=new StackPanel {Background=under};legend.Children.Add(new System.Windows.Controls.TextBlock {Text=L("seen.legend"),Foreground=System.Windows.Media.Brushes.White,FontSize=11,FontWeight=FontWeights.Bold,Margin=new Thickness(6,4,6,2)});
                for(int f=0;f<6;f++){var entry=new StackPanel {Orientation=Orientation.Horizontal,Margin=new Thickness(6,1,6,f==5?4:0)};entry.Children.Add(new System.Windows.Shapes.Rectangle {Width=14,Height=10,Stroke=KindBrush(f,255),StrokeThickness=2,Margin=new Thickness(0,0,6,0)});entry.Children.Add(new System.Windows.Controls.TextBlock {Text=L("seen.kind"+f),Foreground=KindBrush(f,255),FontSize=11});legend.Children.Add(entry);}
                System.Windows.Controls.Canvas.SetLeft(legend,seenWindow.Width-200);System.Windows.Controls.Canvas.SetTop(legend,8);canvas.Children.Add(legend);
            }
            seenWindow.Show();if(!live){seenTimer.Stop();seenTimer.Start();}
        }catch(Exception ex){HostLog(ex.GetType().Name);}
    }
    /// <summary>Kinds of things in families that each have their own calm colour: 0 buttons, 1 fields, 2 links, 3 choices, 4 groups and areas, 5 text and the rest.</summary>
    static int KindFamily(string kind){
        switch(kind){
            case "Button":case "SplitButton":case "MenuItem":case "TabItem":return 0;
            case "Edit":case "ComboBox":case "Spinner":case "Slider":return 1;
            case "Hyperlink":return 2;
            case "CheckBox":case "RadioButton":case "ListItem":case "TreeItem":case "DataItem":return 3;
            case "Group":case "Pane":case "Document":case "Window":case "List":case "Custom":case "ToolBar":case "Menu":case "MenuBar":case "Tab":case "Tree":case "DataGrid":case "Table":case "TitleBar":case "StatusBar":return 4;
            default:return 5;
        }
    }
    static System.Windows.Media.SolidColorBrush KindBrush(int family,int alpha){
        byte[][] colours={new byte[]{0x4F,0xC3,0xF7},new byte[]{0x66,0xD9,0xA0},new byte[]{0xB3,0x9D,0xDB},new byte[]{0xFF,0xC1,0x07},new byte[]{0x9E,0xA7,0xB3},new byte[]{0xE0,0xE4,0xE8}};
        var c=colours[Math.Max(0,Math.Min(5,family))];return new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb((byte)alpha,c[0],c[1],c[2]));
    }
    /// <summary>The reader of every open window runs while the switch is on, and ends with Yak.</summary>
    void StartSeenWatch(){
        if(!SeenOn() || seenWatch!=null)return;
        try{
            var script=System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"seen.py");
            if(!System.IO.File.Exists(script) || !System.IO.File.Exists(PythonPath()))return;
            var p=new System.Diagnostics.Process {StartInfo=new System.Diagnostics.ProcessStartInfo(PythonPath(),"-I -B -X utf8 \""+script+"\" "+System.Diagnostics.Process.GetCurrentProcess().Id)
                {UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,StandardOutputEncoding=Encoding.UTF8,WorkingDirectory=AppDomain.CurrentDomain.BaseDirectory}};
            p.OutputDataReceived+=(s,e)=>{
                if(e.Data=="stale")Dispatcher.BeginInvoke(new Action(()=>{if(seenWatch==p && liveCanvas!=null)liveCanvas.Visibility=Visibility.Hidden;})); // It moves right now: no old frames over a new picture.
                else if(e.Data!=null && e.Data.StartsWith("["))Dispatcher.BeginInvoke(new Action(()=>{if(seenWatch==p)ShowSeen(e.Data,true);}));};
            p.EnableRaisingEvents=true;p.Exited+=(s,e)=>Dispatcher.BeginInvoke(new Action(()=>{if(seenWatch==p){seenWatch=null;if(liveCanvas!=null)liveCanvas.Children.Clear();}}));
            p.Start();p.BeginOutputReadLine();seenWatch=p;HostLog("seen_watch");
        }catch(Exception ex){HostLog(ex.GetType().Name);seenWatch=null;}
    }
    System.Windows.Controls.Canvas planCanvas;
    /// <summary>The War Room view: what the expert said with the numbers on the page, how Yak turned it into names, and what was pressed, by id or blindly by place.</summary>
    void ShowPlan(string text){
        if(!PlanOn()){if(planCanvas!=null){planCanvas.Children.Clear();if(!SeenOn() && seenWindow!=null)seenWindow.Hide();}return;}
        try{
            var view=json.DeserializeObject(text??"{}") as Dictionary<string,object>;if(view==null)return;
            if(seenWindow==null)ShowSeen("[]",false);if(seenWindow==null)return;
            if(planCanvas==null){planCanvas=new System.Windows.Controls.Canvas();((System.Windows.Controls.Grid)seenWindow.Content).Children.Add(planCanvas);}
            planCanvas.Children.Clear();var units=Units();double ox=SystemParameters.VirtualScreenLeft,oy=SystemParameters.VirtualScreenTop;
            var pink=new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0xFF,0xB0,0x40));var green=new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x10,0xA0,0x50));
            var red=new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0xE0,0x20,0x20));
            var list=new StackPanel {Background=new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(230,0x1F,0x26,0x30)),MaxWidth=460};
            Action<string,System.Windows.Media.Brush,bool> line=(words,colour,bold)=>list.Children.Add(new TextBlock {Text=words,Foreground=colour,FontSize=bold?14:12,FontWeight=bold?FontWeights.Bold:FontWeights.Normal,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(10,bold?8:2,10,2)});
            line(L("war.title"),System.Windows.Media.Brushes.White,true);
            var expert=view.ContainsKey("expert")?view["expert"] as object[]:null;var done=view.ContainsKey("done")?view["done"] as object[]:null;
            line(L("war.expert"),pink,true);
            if(expert==null || expert.Length==0)line(L("war.none"),System.Windows.Media.Brushes.LightGray,false);
            int step=0;
            foreach(object one in expert??new object[0]){
                var s=one as Dictionary<string,object>;if(s==null)continue;step++;
                string state=Convert.ToString(s["state"]);
                line(step+". "+Convert.ToString(s["said"])+"  \u2192  "+Convert.ToString(s["does"])+(state=="done"?"  \u2713":""),state=="done"?green:state=="fail"?red:System.Windows.Media.Brushes.White,false);
                var box=s.ContainsKey("box")?s["box"] as object[]:null;
                if(box!=null && box.Length==4){
                    var a=units.Transform(new Point(Convert.ToDouble(box[0]),Convert.ToDouble(box[1])));var b=units.Transform(new Point(Convert.ToDouble(box[2]),Convert.ToDouble(box[3])));
                    var frame=new System.Windows.Shapes.Rectangle {Width=Math.Max(4,b.X-a.X),Height=Math.Max(4,b.Y-a.Y),Stroke=state=="done"?green:pink,StrokeThickness=3};
                    System.Windows.Controls.Canvas.SetLeft(frame,a.X-ox);System.Windows.Controls.Canvas.SetTop(frame,a.Y-oy);planCanvas.Children.Add(frame);
                    var badge=new Border {Background=state=="done"?green:pink,CornerRadius=new CornerRadius(11),MinWidth=22,Height=22,Child=new TextBlock {Text=step.ToString(),Foreground=System.Windows.Media.Brushes.White,FontWeight=FontWeights.Bold,FontSize=13,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(5,0,5,0)}};
                    System.Windows.Controls.Canvas.SetLeft(badge,a.X-ox-11);System.Windows.Controls.Canvas.SetTop(badge,a.Y-oy-11);planCanvas.Children.Add(badge);
                }
            }
            var own=view.ContainsKey("own")?view["own"] as object[]:null;
            if(own!=null && own.Length>0){line(L("war.own"),System.Windows.Media.Brushes.Orange,true);int k=0;foreach(object o in own){k++;line(k+". "+Convert.ToString(o),System.Windows.Media.Brushes.White,false);}}
            line(L("war.done"),pink,true);
            foreach(object one in done??new object[0]){
                var d=one as Dictionary<string,object>;if(d==null)continue;bool blind=Convert.ToString(d["how"])=="blind";
                int by=d.ContainsKey("by")?Convert.ToInt32(d["by"]):0;
                line((by>0?L("war.by_step").Replace("{0}",by.ToString())+" ":blind?L("war.blind")+" ":L("war.by_itself")+" ")+(d.ContainsKey("id")?"#"+Convert.ToString(d["id"])+" ":"")+Convert.ToString(d["op"])+" "+Convert.ToString(d["kind"])+" "+Convert.ToString(d["name"]),blind?red:by>0?green:System.Windows.Media.Brushes.Orange,false);
            }
            var top=units.Transform(new Point(0,0));
            System.Windows.Controls.Canvas.SetLeft(list,20+0*top.X);System.Windows.Controls.Canvas.SetTop(list,SystemParameters.WorkArea.Bottom-oy-20);planCanvas.Children.Add(list);
            list.Loaded+=delegate {System.Windows.Controls.Canvas.SetTop(list,Math.Max(0,SystemParameters.WorkArea.Bottom-oy-list.ActualHeight-20));System.Windows.Controls.Canvas.SetLeft(list,SystemParameters.WorkArea.Left-ox+20);};
            seenWindow.Show();
        }catch(Exception ex){HostLog(ex.GetType().Name);}
    }
    void StopSeenWatch(){
        var p=seenWatch;seenWatch=null;
        try{if(p!=null && !p.HasExited)p.Kill();}catch(Exception){}
        if(liveCanvas!=null)liveCanvas.Children.Clear();if(seenCanvas!=null)seenCanvas.Children.Clear();if(seenWindow!=null && (planCanvas==null || planCanvas.Children.Count==0))seenWindow.Hide();
    }
    readonly CheckBox autoRest=Option("chat.rest");
    readonly DispatcherTimer presence=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(950)};
    bool resting,closing;
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [StructLayout(LayoutKind.Sequential)] struct Bounds {public int Left,Top,Right,Bottom;}
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd,out Bounds rect);
    bool Fullscreen(){
        var h=GetForegroundWindow();
        Bounds a;
        if(h==IntPtr.Zero || h==hookWindow || !GetWindowRect(h,out a))return false;
        var b=System.Windows.Forms.Screen.FromHandle(h).Bounds;
        if(!System.Windows.Forms.Screen.FromHandle(hookWindow).Bounds.Equals(b))return false;
        return a.Left==b.Left && a.Top==b.Top && a.Right==b.Right && a.Bottom==b.Bottom;
    }
    void Presence(){
        if(closing)return;
        bool idle=child==null && !openingMic && speech==null && !speakingNow && !showingSetup && !loading && !dragging;
        bool sleep=autoRest.IsChecked==true && idle && !card.IsVisible && Fullscreen();
        if(sleep && IsVisible){resting=true;Hide();}
        else if(!sleep && resting){resting=false;Show();Anchor();}
        WakeTick(idle);
    }
    void Extras(){
        settings.Children.Add(autoRest);BuildWake();
        presence.Tick+=delegate {Presence();};presence.Start();
        Closed+=delegate {closing=true;presence.Stop();StopWake();};
        var names=new ComboBox {IsEditable=true,MaxDropDownHeight=160};
        var panel=new StackPanel();
        panel.Children.Add(new TextBlock {Text=L("chat.name")});panel.Children.Add(names);
        var buttons=Row();panel.Children.Add(buttons);
        var file=Path.Combine(home,"instructions.bin");
        var library=new SortedDictionary<string,string>();
        try{
            if(File.Exists(file)){
                var bytes=ProtectedData.Unprotect(File.ReadAllBytes(file),null,DataProtectionScope.CurrentUser);
                var stored=json.Deserialize<Dictionary<string,string>>(Encoding.UTF8.GetString(bytes));
                foreach(var entry in stored)library.Add(entry.Key,entry.Value);
            }
        }catch(Exception){buttons.IsEnabled=false;panel.Children.Add(new TextBlock {Text=L("chat.failed")});}
        names.ItemsSource=new List<string>(library.Keys);
        Action<bool> update=delegate(bool erase){
            string name=names.Text.Trim();
            if(name.Length==0 || name.Length>64 || (!erase && String.IsNullOrWhiteSpace(input.Text))){status.Text=L("chat.failed");return;}
            try{
                var copy=new SortedDictionary<string,string>(library);
                if(erase){if(!copy.Remove(name))return;}else copy[name]=input.Text;
                Directory.CreateDirectory(home);
                var data=ProtectedData.Protect(Encoding.UTF8.GetBytes(json.Serialize(new Dictionary<string,string>(copy))),null,DataProtectionScope.CurrentUser);
                string temp=file+"."+Guid.NewGuid().ToString("N");
                File.WriteAllBytes(temp,data);
                if(File.Exists(file))File.Replace(temp,file,null);else File.Move(temp,file);
                library=copy;names.ItemsSource=new List<string>(library.Keys);status.Text=L("chat.saved");
            }catch(Exception){status.Text=L("chat.failed");}
        };
        Add(buttons,L("ui.save"),delegate {update(false);});
        Add(buttons,L("chat.recall"),delegate {
            string text;
            if(library.TryGetValue(names.Text.Trim(),out text)){input.Text=text;settings.Visibility=Visibility.Collapsed;input.Focus();}
        });
        Add(buttons,L("chat.delete"),delegate {update(true);});
        settings.Children.Add(new Expander {Header=L("chat.skills"),Content=panel});
    }
}
