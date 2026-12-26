// User-facing text must use translation keys only, including English. Edit language resources first.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Threading;

// How the windows of Yak look: buttons, the conversation, the steps of a task and the question before an action.
sealed partial class Yak {
    const string InkMain="Text",InkSoft="Soft",Teal="Accent",TealPale="Chosen",Blue="infoText",BluePale="info",Red="Danger",RedPale="bad",Amber="warnText",AmberPale="warn",Edge="Edge",Hairline="Line",Side="Side",Off="Off",OffInk="OffText";
    enum Role {Primary,Second,Quiet,Danger}
    static T Dress<T>(T button,Role role) where T:Button {
        bool full=role==Role.Primary || role==Role.Danger;
        button.Background=full?Ink(role==Role.Primary?Teal:Red):role==Role.Quiet?Brushes.Transparent:Ink("Page");
        button.ClearValue(Control.ForegroundProperty);button.Style=Lettering(full?"OnAccent":role==Role.Quiet?Teal:InkMain);
        button.BorderBrush=role==Role.Second?Ink(Edge):Brushes.Transparent;button.BorderThickness=new Thickness(role==Role.Second?1:0);
        button.FontWeight=FontWeights.SemiBold;button.FontSize=15;button.MinHeight=44;button.MinWidth=44;
        button.Padding=role==Role.Quiet?new Thickness(8,6,8,6):new Thickness(14,8,14,8);
        RoundButton(button);return button;
    }
    static readonly Dictionary<string,Style> letters=new Dictionary<string,Style>();
    // The colour of the words comes from a style, so that a button which is switched off can show it.
    static Style Lettering(string color){
        Style style;if(letters.TryGetValue(color,out style))return style;
        style=new Style(typeof(Button));style.Setters.Add(new Setter(Control.ForegroundProperty,new DynamicResourceExtension(color)));
        var off=new Trigger {Property=UIElement.IsEnabledProperty,Value=false};off.Setters.Add(new Setter(Control.ForegroundProperty,new DynamicResourceExtension(OffInk)));style.Triggers.Add(off);
        return letters[color]=style;
    }
    static void RoundButton(Button button){
        button.Template=ButtonShape;button.FocusVisualStyle=null;button.Cursor=System.Windows.Input.Cursors.Hand;
    }
    static readonly ControlTemplate ButtonShape=MakeButtonShape();
    // Every state is told by colour that stays readable: under the pointer, pressed, chosen by the keyboard, and switched off.
    static ControlTemplate MakeButtonShape(){
        var root=new FrameworkElementFactory(typeof(Grid));
        var ring=new FrameworkElementFactory(typeof(Border),"ring");ring.SetValue(FrameworkElement.MarginProperty,new Thickness(-3));ring.SetValue(Border.CornerRadiusProperty,new CornerRadius(12));ring.SetValue(Border.BorderThicknessProperty,new Thickness(3));ring.SetValue(UIElement.IsHitTestVisibleProperty,false);
        var box=new FrameworkElementFactory(typeof(Border),"box");box.SetValue(Border.CornerRadiusProperty,new CornerRadius(9));
        box.SetValue(Border.BackgroundProperty,new TemplateBindingExtension(Control.BackgroundProperty));box.SetValue(Border.BorderBrushProperty,new TemplateBindingExtension(Control.BorderBrushProperty));box.SetValue(Border.BorderThicknessProperty,new TemplateBindingExtension(Control.BorderThicknessProperty));
        var shade=new FrameworkElementFactory(typeof(Border),"shade");shade.SetValue(Border.CornerRadiusProperty,new CornerRadius(9));shade.SetResourceReference(Border.BackgroundProperty,"Text");shade.SetValue(UIElement.OpacityProperty,0.0);shade.SetValue(UIElement.IsHitTestVisibleProperty,false);
        var words=new FrameworkElementFactory(typeof(ContentPresenter),"words");words.SetValue(FrameworkElement.MarginProperty,new TemplateBindingExtension(Control.PaddingProperty));words.SetValue(FrameworkElement.HorizontalAlignmentProperty,new TemplateBindingExtension(Control.HorizontalContentAlignmentProperty));words.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);
        root.AppendChild(box);root.AppendChild(shade);root.AppendChild(ring);root.AppendChild(words);
        var shape=new ControlTemplate(typeof(Button)){VisualTree=root};
        var over=new Trigger {Property=UIElement.IsMouseOverProperty,Value=true};over.Setters.Add(new Setter(UIElement.OpacityProperty,0.08,"shade"));
        var down=new Trigger {Property=System.Windows.Controls.Primitives.ButtonBase.IsPressedProperty,Value=true};down.Setters.Add(new Setter(UIElement.OpacityProperty,0.2,"shade"));
        var chosen=new Trigger {Property=UIElement.IsKeyboardFocusedProperty,Value=true};chosen.Setters.Add(new Setter(Border.BorderBrushProperty,new DynamicResourceExtension("Focus"),"ring"));
        var off=new Trigger {Property=UIElement.IsEnabledProperty,Value=false};off.Setters.Add(new Setter(Border.BackgroundProperty,new DynamicResourceExtension("Off"),"box"));off.Setters.Add(new Setter(Border.BorderBrushProperty,new DynamicResourceExtension("Edge"),"box"));
        foreach(var one in new[]{over,down,chosen,off})shape.Triggers.Add(one);
        return shape;
    }
    static Button Press(Panel row,string key,Role role,Action action){
        var b=Dress(new ShownButton {Content=new TextBlock {Text=L(key),TextWrapping=TextWrapping.Wrap,TextAlignment=TextAlignment.Center},Margin=new Thickness(0,0,8,8)},role);
        System.Windows.Automation.AutomationProperties.SetName(b,L(key));System.Windows.Automation.AutomationProperties.SetAutomationId(b,key);
        b.Click+=delegate {action();};row.Children.Add(b);return b;
    }
    static void Sign(Button button,string glyph,string hint){
        Dress(button,Role.Quiet);button.Style=Lettering(InkMain);button.Padding=new Thickness(0);button.Width=button.Height=44;button.FontWeight=FontWeights.Normal;
        button.Content=new TextBlock {Text=L(glyph),FontFamily=new FontFamily("Segoe MDL2 Assets"),FontSize=19};
        button.ToolTip=L(hint);System.Windows.Automation.AutomationProperties.SetName(button,L(hint));
    }
    static TextBlock Words(string text,double size,string color,bool bold=false){
        var line=new TextBlock {Text=text,FontSize=size,Foreground=Ink(color),TextWrapping=TextWrapping.Wrap,FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal};AutoDirection(line);return line;
    }
    static void Say(TextBlock line){System.Windows.Automation.AutomationProperties.SetLiveSetting(line,System.Windows.Automation.AutomationLiveSetting.Polite);}

    // ---- the line under the name: where Yak thinks, and what it may do without asking ----
    Button strip;
    void RefreshStrip(){
        if(strip==null)return;
        bool missing=!OutsideBrain && (provider.SelectedIndex>0 && secret.Password.Length==0 || model.Text.Trim().Length==0);
        bool free=readOnlyMode.IsChecked!=true && developerMode.IsChecked==true;
        string place=OutsideBrain?L("outside_brain.connection"):L(provider.SelectedIndex>0?"strip.online":"strip.here");
        string rule=L(readOnlyMode.IsChecked==true?"strip.look":free?"strip.free":autoApproveActions.IsChecked==true?"strip.risky":"strip.each");
        string text=missing?L("connection.missing"):String.Format(L("strip.line"),place,rule);
        var color=missing || free?Amber:InkSoft;
        var inside=new DockPanel {LastChildFill=true};
        var next=new TextBlock {Text=L("glyph.next"),FontFamily=new FontFamily("Segoe MDL2 Assets"),FontSize=13,VerticalAlignment=VerticalAlignment.Center,Foreground=Ink(color)};DockPanel.SetDock(next,Dock.Right);inside.Children.Add(next);
        inside.Children.Add(new TextBlock {Text=text,FontSize=14,FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap,Foreground=Ink(color)});
        strip.Content=inside;strip.Background=Ink(missing || free?AmberPale:Side);strip.ToolTip=provider.SelectedItem+" · "+model.Text;strip.Tag=missing;
        System.Windows.Automation.AutomationProperties.SetName(strip,text);
    }

    // ---- the lists that open over the conversation: the plus and the menu ----
    readonly StackPanel sheetBody=new StackPanel {Margin=new Thickness(22,14,22,14)};
    readonly ScrollViewer sheet=new ScrollViewer {VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Visibility=Visibility.Collapsed};
    string sheetName="";
    void CloseSheet(){sheetName="";sheet.Visibility=Visibility.Collapsed;RefreshPages();}
    void ShowSheet(string title,params object[] lines){
        if(sheetName==title){CloseSheet();return;}
        sheetName=title;sheetBody.Children.Clear();sheet.Content=sheetBody;sheetBody.Children.Add(Words(L(title),22,InkMain,true));
        for(int i=0;i+1<lines.Length;i+=2){
            var action=(Action)lines[i+1];
            var b=Press(sheetBody,(string)lines[i],Role.Second,delegate {CloseSheet();action();});b.Margin=new Thickness(0,i==0?12:0,0,10);b.MinHeight=48;Forward(b);
        }
        Press(sheetBody,"sheet.close",Role.Quiet,CloseSheet).HorizontalAlignment=HorizontalAlignment.Left;
        toolPage.Visibility=Visibility.Collapsed;sheet.Visibility=Visibility.Visible;RefreshPages();sheet.ScrollToTop();
        if(sheetBody.Children.Count>1)sheetBody.Children[1].Focus();
    }
    void PlusSheet(){
        if(child!=null || speech!=null || openingMic)return;
        ShowSheet("sheet.add","sheet.file",(Action)PickAttachment,"sheet.window",(Action)CaptureWindow,"sheet.media",(Action)PickGeneration,"desktop.tools",(Action)delegate {ShowTools(true);targetSection.IsExpanded=true;},"sheet.plan",(Action)OpenPlan);
    }
    void MenuSheet(){
        ShowSheet("sheet.menu","chat.new",(Action)NewChat,"sheet.window",(Action)CaptureWindow,"sheet.plan",(Action)OpenPlan,"costs.title",(Action)ShowUsage,"colors.title",(Action)ShowColors,"chat.save_file",(Action)ExportConversation,"timing.open",(Action)ShowTaskTiming,"diag.support",(Action)delegate {ExportReport(true);},"review.check",(Action)delegate {if(child==null)Execute("review");},"sheet.help",(Action)delegate {ShowSettings();OpenSettingsPage("settings.advanced");},"ui.settings",(Action)ShowSettings);
    }
    void PickAttachment(){
        if(child!=null)return;
        var pick=new Microsoft.Win32.OpenFileDialog {Filter=L("chat.files")+"|*.txt;*.md;*.csv;*.json;*.png;*.jpg;*.jpeg;*.wav;*.mp3;*.ogg;*.flac"};
        if(pick.ShowDialog(this)==true)Attach(pick.FileName);
    }
    void CaptureWindow(){Open();ShowTools(true);targetSection.IsExpanded=true;oneSnapshot=vision.IsChecked!=true;vision.IsChecked=true;status.Text=L("ui.image_may_include_private_data");}
    void OpenPlan(){Open();ShowTools(true);planPanel.IsExpanded=true;planPanel.BringIntoView();}

    // ---- where the person writes ----
    readonly Grid writeButtons=new Grid();
    Button plus;
    static void Labelling(Button button,string glyph,string word,string hint){
        var inside=new StackPanel {Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center};
        inside.Children.Add(new TextBlock {Text=L(glyph),FontFamily=new FontFamily("Segoe MDL2 Assets"),FontSize=17,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,8,0)});
        inside.Children.Add(new TextBlock {Text=L(word),VerticalAlignment=VerticalAlignment.Center});
        button.Content=inside;button.ToolTip=L(hint);System.Windows.Automation.AutomationProperties.SetName(button,L(hint));
    }
    void BuildWriting(){
        controls.Children.Clear();
        plus=new ShownButton();Sign(plus,"glyph.new","sheet.add");Dress(plus,Role.Second);plus.Padding=new Thickness(0);plus.Click+=delegate {PlusSheet();};
        foreach(var one in new[]{plus,mic,send,stop}){writeButtons.Children.Add(one);one.HorizontalAlignment=HorizontalAlignment.Stretch;}
        RefreshWriting();
    }
    void RefreshWriting(){
        if(plus==null)return;
        bool written=input.Text.Trim().Length>0,busy=stop.IsEnabled;
        plus.IsEnabled=send.IsEnabled;
        Dress(mic,written?Role.Second:Role.Primary);Dress(send,Role.Primary);Dress(stop,Role.Danger);
        if(!written && send.IsEnabled){send.Background=Ink(Off);send.Foreground=Ink(OffInk);send.BorderBrush=Ink(Edge);send.BorderThickness=new Thickness(1);}
        foreach(var one in new[]{mic,send,stop}){one.MinHeight=50;one.Padding=new Thickness(6,8,6,8);}
        writeButtons.ColumnDefinitions.Clear();writeButtons.ColumnDefinitions.Add(new ColumnDefinition {Width=GridLength.Auto});
        plus.MinHeight=50;plus.Height=Double.NaN;plus.Width=48;plus.Margin=new Thickness(0);
        int column=1;
        foreach(var one in new[]{mic,send,stop}){
            if(one==stop && !busy)continue;
            writeButtons.ColumnDefinitions.Add(new ColumnDefinition());Grid.SetColumn(one,column++);one.Margin=new Thickness(8,0,0,0);
        }
    }

    // ---- the conversation ----
    Border Notice(string title,string text,string color,string back){
        var inside=new StackPanel();if(title.Length>0)inside.Children.Add(Words(title,16,color,true));
        if(text.Length>0)inside.Children.Add(Words(text,15,InkMain));
        return new Border {Background=Ink(back),CornerRadius=new CornerRadius(8),Padding=new Thickness(16,12,16,12),Margin=new Thickness(0,8,0,8),Child=inside};
    }
    static StackPanel HolderOf(TextBlock line){return line==null?null:line.Tag as StackPanel;}
    TextBlock Turn(string name,string text,bool user,string again=null){
        var line=Words(DisplayMessage(text),16,InkMain);line.LineHeight=23;
        if(user){
            var bubbleButton=new ShownButton {HorizontalAlignment=HorizontalAlignment.Right,HorizontalContentAlignment=HorizontalAlignment.Left,MaxWidth=330,Margin=new Thickness(0,10,0,8),ToolTip=L("message.actions")};
            Dress(bubbleButton,Role.Quiet);bubbleButton.Background=Ink(BluePale);bubbleButton.FontWeight=FontWeights.Normal;bubbleButton.Padding=new Thickness(16,11,16,11);bubbleButton.Content=line;
            System.Windows.Automation.AutomationProperties.SetName(bubbleButton,name+": "+text);
            string request=again??text;var menu=new ContextMenu {FontSize=15};
            Action<string,Action> put=delegate(string key,Action action){var item=new MenuItem {Header=L(key),MinHeight=40,VerticalContentAlignment=VerticalAlignment.Center};item.Click+=delegate {action();};menu.Items.Add(item);};
            put("message.copy",delegate {try{Clipboard.SetText(request);status.Text=L("chat.copied");}catch(Exception){status.Text=L("chat.failed");}});
            put("message.edit",delegate {if(child!=null || speech!=null || openingMic)return;input.Text=request;input.CaretIndex=request.Length;input.Focus();});
            put("chat.save_file",ExportConversation);put("chat.new",NewChat);
            bubbleButton.ContextMenu=menu;bubbleButton.Click+=delegate {menu.PlacementTarget=bubbleButton;menu.IsOpen=true;};
            thread.Children.Add(bubbleButton);
        }else{
            var stack=new StackPanel {Margin=new Thickness(0,6,0,10)};stack.Children.Add(line);line.Tag=stack;Say(line);thread.Children.Add(stack);
        }
        while(thread.Children.Count>60)thread.Children.RemoveAt(0);
        feed.ScrollToEnd();return line;
    }
    void TurnAction(Panel row,string key,bool user,Action action){Press(row,key,Role.Second,action);}
    // A short answer is what the person waited for, so it is large. A long one is for reading.
    static void AnswerSize(TextBlock line,string text){
        bool large=text.Length<=48 && text.IndexOf('\n')<0;line.FontSize=large?24:16;line.FontWeight=large?FontWeights.SemiBold:FontWeights.Normal;line.LineHeight=large?32:23;
    }

    // ---- what happens now ----
    sealed class Step {public string key,text;public DateTime at;public double seconds=-1;public bool failed;}
    readonly List<Step> steps=new List<Step>();
    readonly DispatcherTimer liveClock=new DispatcherTimer {Interval=TimeSpan.FromSeconds(1)};
    StackPanel live,liveSteps;TextBlock liveTitle,liveSub;ProgressBar liveBar;
    DateTime taskStart,lastChange;bool waitingNow,loadingNow,allSteps;
    void BeginLive(){
        steps.Clear();waitingNow=true;loadingNow=allSteps=false;taskStart=lastChange=DateTime.UtcNow;
        var stack=HolderOf(pendingText);if(stack==null)return;
        pendingText.Visibility=Visibility.Collapsed;
        live=new StackPanel();liveTitle=Words(L("live.preparing"),22,InkMain,true);Say(liveTitle);liveSub=Words("",15,InkSoft);liveSub.Margin=new Thickness(0,4,0,10);
        liveBar=new ProgressBar {IsIndeterminate=quiet.IsChecked!=true,Height=4,BorderThickness=new Thickness(0),Background=Ink(BluePale),Foreground=Ink(Blue),Margin=new Thickness(0,0,0,12)};
        liveSteps=new StackPanel();
        live.Children.Add(liveTitle);live.Children.Add(liveSub);live.Children.Add(liveBar);live.Children.Add(liveSteps);stack.Children.Insert(0,live);
        liveClock.Tick-=LiveTick;liveClock.Tick+=LiveTick;liveClock.Start();LiveTick(null,null);feed.ScrollToEnd();
    }
    static string Seconds(double s){return s<60?String.Format(L("live.seconds"),Math.Max(0,(int)Math.Round(s))):String.Format(L("live.minutes"),(int)s/60,(int)s%60);}
    void LiveTick(object sender,EventArgs e){
        if(live==null){liveClock.Stop();return;}
        double quietFor=(DateTime.UtcNow-lastChange).TotalSeconds;
        string spent=LiveTokens();
        liveSub.Text=loadingNow?String.Format(L("load.time"),Seconds(quietFor)):waitingNow && steps.Count>0 && quietFor>=5?String.Format(L("live.quiet"),Seconds(quietFor)):steps.Count==0?String.Format(L("live.first"),Seconds(quietFor)):Seconds((DateTime.UtcNow-taskStart).TotalSeconds);
        if(spent.Length>0)liveSub.Text+=" · "+spent;
    }
    UsageRow Used(){try{return usage.StartsWith("{")?json.Deserialize<UsageRow>(usage):null;}catch(Exception){return null;}}
    string LiveTokens(){var row=Used();return row==null || row.calls==0 || row.tokens_missing>=row.calls?"":String.Format(L("costs.tokens"),Number(row.input+row.output));}
    void ShowLoading(string note,bool begins){
        loadingNow=begins;lastChange=DateTime.UtcNow;
        if(live==null){status.Text=begins?note:"";return;}
        liveTitle.Text=L(begins?"load.title":steps.Count>0?"live.waiting":"live.preparing");liveBar.Visibility=begins || steps.Count==0?Visibility.Visible:Visibility.Collapsed;
        var old=live.Children.OfType<Border>().FirstOrDefault();if(old!=null)live.Children.Remove(old);
        if(begins)live.Children.Add(Notice("",note,Blue,BluePale));
        LiveTick(null,null);feed.ScrollToEnd();
    }
    /// <summary>While a task runs, one place shows what happens now and the latest steps. Steps of the same kind in the same window are one line.</summary>
    void ShowProgress(string now,bool step){
        if(pendingText==null || live==null)return;
        waitingNow=!step;var before=steps.Count==0?null:steps[steps.Count-1];
        if(!step){liveTitle.Text=L(steps.Count==0?"live.preparing":"live.waiting");DrawSteps();LiveTick(null,null);return;}
        lastChange=DateTime.UtcNow;
        var parts=now.Split(new[]{" · "},StringSplitOptions.RemoveEmptyEntries);string row=parts.Length>2?parts[0]+" · "+parts[parts.Length-1]:now;
        if(before==null || before.key!=row){
            if(before!=null)before.seconds=(DateTime.UtcNow-before.at).TotalSeconds;
            steps.Add(new Step {key=row,text=row,at=DateTime.UtcNow});
        }
        liveBar.Visibility=Visibility.Collapsed;liveTitle.Text=DisplayMessage(now);DrawSteps();LiveTick(null,null);feed.ScrollToEnd();
    }
    void DrawSteps(){
        liveSteps.Children.Clear();int from=allSteps?0:Math.Max(0,steps.Count-4);
        if(from>0){var more=Press(liveSteps,"live.earlier",Role.Quiet,delegate {allSteps=true;DrawSteps();});((TextBlock)more.Content).Text=String.Format(L("live.earlier"),from);System.Windows.Automation.AutomationProperties.SetName(more,String.Format(L("live.earlier"),from));more.HorizontalAlignment=HorizontalAlignment.Left;}
        for(int i=from;i<steps.Count;i++)liveSteps.Children.Add(StepLine(steps[i],i==from,i==steps.Count-1,!waitingNow && i==steps.Count-1,false));
    }
    static UIElement StepLine(Step step,bool first,bool last,bool now,bool timed){
        var row=new Grid {MinHeight=36};
        foreach(var width in new[]{new GridLength(32),new GridLength(1,GridUnitType.Star),GridLength.Auto})row.ColumnDefinitions.Add(new ColumnDefinition {Width=width});
        var track=new Grid {Width=2,HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(11,0,0,0)};track.RowDefinitions.Add(new RowDefinition());track.RowDefinitions.Add(new RowDefinition());
        for(int half=0;half<2;half++)if(half==0?!first:!last){var bar=new Border {Background=Ink(Hairline)};Grid.SetRow(bar,half);track.Children.Add(bar);}
        row.Children.Add(track);
        UIElement mark=now?(UIElement)new Border {Width=8,Height=8,CornerRadius=new CornerRadius(4),Background=Ink("Page")}:step.failed?new TextBlock {Text=L("glyph.failed"),FontSize=15,FontWeight=FontWeights.Bold,Foreground=Ink("Page"),HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center}:new TextBlock {Text=L("glyph.check"),FontFamily=new FontFamily("Segoe MDL2 Assets"),FontSize=12,Foreground=Ink("Page"),HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
        row.Children.Add(new Border {Width=24,Height=24,CornerRadius=new CornerRadius(12),Background=Ink(now?Blue:step.failed?Red:Teal),HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Center,Child=mark});
        var text=Words(DisplayMessage(step.text),15,now?Blue:step.failed?Red:InkMain,now);text.VerticalAlignment=VerticalAlignment.Center;text.Margin=new Thickness(4,4,8,4);Grid.SetColumn(text,1);row.Children.Add(text);
        if(timed && step.seconds>=0){var time=new TextBlock {Text=Seconds(step.seconds),FontSize=14,Foreground=Ink(InkSoft),VerticalAlignment=VerticalAlignment.Center};Grid.SetColumn(time,2);row.Children.Add(time);}
        return row;
    }

    // ---- after the task: the answer first, everything else only when it is asked for ----
    public sealed class UsageTimes {public double total {get;set;} public double think {get;set;} public double look {get;set;} public double act {get;set;} public double gap {get;set;}}
    public sealed class UsageRow {public int calls {get;set;} public int local {get;set;} public long input {get;set;} public long output {get;set;} public double cost {get;set;} public int missing {get;set;} public int tokens_missing {get;set;} public UsageTimes timing {get;set;}}
    static string Number(long n){return n.ToString("N0",CultureInfo.InvariantCulture);}
    static string Money(double cost){return "$"+cost.ToString(cost<.001?"0.000000":cost<1?"0.0000":"0.00",CultureInfo.InvariantCulture);}
    static string Price(UsageRow row){return row.calls>0 && row.local==row.calls?L("costs.free"):row.missing>=row.calls-row.local?L("costs.unknown"):row.missing>0?String.Format(L("costs.at_least"),Money(row.cost)):Money(row.cost);}
    string DetailsFile {get{return Path.Combine(home,"answer-details.txt");}}
    static UIElement Fact(string key,string value){
        var row=new DockPanel {Margin=new Thickness(0,3,0,3)};
        var right=new TextBlock {Text=value,FontSize=14,FontWeight=FontWeights.SemiBold,Foreground=Ink(InkMain),FlowDirection=FlowDirection.LeftToRight,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(12,0,0,0)};DockPanel.SetDock(right,Dock.Right);row.Children.Add(right);
        row.Children.Add(Words(L(key),14,InkSoft));return row;
    }
    /// <summary>Puts the last text of a task in its place and folds the steps and the numbers behind two buttons.</summary>
    void Conclude(string text,Mood mood){
        var line=pendingText;pendingText=null;if(line==null)return;
        var stack=HolderOf(line);liveClock.Stop();
        if(live!=null && stack!=null)stack.Children.Remove(live);live=null;
        if(steps.Count>0){var end=steps[steps.Count-1];if(end.seconds<0)end.seconds=(DateTime.UtcNow-end.at).TotalSeconds;end.failed=mood==Mood.Sigh;}
        line.Visibility=Visibility.Visible;line.Text=DisplayMessage(text);
        if(stack!=null && (mood==Mood.Halt || mood==Mood.Sigh)){
            bool bad=mood==Mood.Sigh;stack.Children.Remove(line);line.FontSize=15;
            var inside=new StackPanel();inside.Children.Add(Words(L(bad?"end.failed":text==L("ask.declined")?"end.declined":"end.stopped"),16,bad?Red:Blue,true));inside.Children.Add(line);
            stack.Children.Insert(0,new Border {Background=Ink(bad?RedPale:BluePale),CornerRadius=new CornerRadius(8),Padding=new Thickness(16,12,16,12),Child=inside});
        }else AnswerSize(line,text);
        if(stack!=null)Afterwards(stack,line);
        AskIfWorked(line);feed.ScrollToEnd();
    }
    void Afterwards(StackPanel stack,TextBlock line){
        var used=Used();usage="";
        double took=(DateTime.UtcNow-taskStart).TotalSeconds;var done=steps.ToArray();
        var row=new WrapPanel {Margin=new Thickness(-8,4,0,0)};stack.Children.Add(row);
        Action<Button,string> name=(b,text)=>{((TextBlock)b.Content).Text=text;System.Windows.Automation.AutomationProperties.SetName(b,text);};
        var list=new StackPanel {Visibility=Visibility.Collapsed,Margin=new Thickness(0,4,0,8)};
        if(done.Length>0){
            for(int i=0;i<done.Length;i++)list.Children.Add(StepLine(done[i],i==0,i==done.Length-1,false,true));
            string label=String.Format(L(done.Length==1?"live.one_step":"live.steps"),done.Length);Button open=null;
            Action<bool> set=on=>{list.Visibility=on?Visibility.Visible:Visibility.Collapsed;name(open,String.Format(L(on?"fold.close":"fold.open"),label));};
            open=Press(row,"live.steps",Role.Quiet,delegate {set(list.Visibility!=Visibility.Visible);});set(false);
        }
        var numbers=new Border {Background=Ink(Side),CornerRadius=new CornerRadius(8),Padding=new Thickness(14,10,14,8),Margin=new Thickness(0,4,0,8)};
        if(used!=null && used.calls>0){
            bool here=used.local==used.calls;string label=here?(used.tokens_missing>=used.calls?L("costs.unknown_tokens"):String.Format(L("costs.tokens"),Number(used.input+used.output))):Price(used);label+=" · "+Seconds(took);
            var facts=new StackPanel();numbers.Child=facts;
            facts.Children.Add(Fact("costs.model",model.Text));facts.Children.Add(Fact("costs.calls",Number(used.calls)));
            facts.Children.Add(Fact("costs.input",used.tokens_missing>=used.calls?L("costs.unknown_tokens"):Number(used.input)));facts.Children.Add(Fact("costs.output",used.tokens_missing>=used.calls?L("costs.unknown_tokens"):Number(used.output)));
            if(!here)facts.Children.Add(Fact("costs.price",Price(used)));
            facts.Children.Add(Fact("costs.time",Seconds(took)));
            if(used.timing!=null && used.timing.total>0){facts.Children.Add(Fact("costs.think",Seconds(used.timing.think)));facts.Children.Add(Fact("costs.act",Seconds(used.timing.act+used.timing.look)));}
            var all=Press(facts,"costs.open",Role.Quiet,ShowUsage);all.HorizontalAlignment=HorizontalAlignment.Left;all.Margin=new Thickness(-8,2,0,0);
            Button open=null;
            Action<bool> set=on=>{numbers.Visibility=on?Visibility.Visible:Visibility.Collapsed;name(open,String.Format(L(on?"fold.close":"fold.open"),label));};
            // Open or closed stays as the person left it, also for the next answers and after a restart.
            open=Press(row,"costs.tokens",Role.Quiet,delegate {bool on=numbers.Visibility!=Visibility.Visible;set(on);try{File.WriteAllText(DetailsFile,on?"1":"0");}catch(Exception){}if(on)numbers.BringIntoView();});
            bool wanted=false;try{wanted=File.Exists(DetailsFile) && File.ReadAllText(DetailsFile).Trim()=="1";}catch(Exception){}set(wanted);
        }else{numbers.Visibility=Visibility.Collapsed;var time=Words(Seconds(took),15,InkSoft);time.VerticalAlignment=VerticalAlignment.Center;time.Margin=new Thickness(8,0,4,0);row.Children.Add(time);}
        Press(row,"chat.copy",Role.Quiet,delegate {try{Clipboard.SetText(line.Text);status.Text=L("chat.copied");}catch(Exception){status.Text=L("chat.failed");}});
        foreach(var b in row.Children.OfType<Button>())b.Margin=new Thickness(0,0,4,0);
        stack.Children.Add(list);stack.Children.Add(numbers);
    }

    void ShowColors(){Window over=settingsWindow;new ColorsWindow(over??this).ShowDialog();}
    public sealed class UsageBook {public UsageRow chat {get;set;} public UsageRow today {get;set;} public UsageRow month {get;set;} public UsageRow all {get;set;}}
    void ShowUsage(){ShowSettings();OpenSettingsPage("settings.costs");}
    readonly StackPanel costsBody=new StackPanel();
    async void FillCosts(){
        if(child!=null || showingSetup || loading || openingMic || speech!=null){costsBody.Children.Clear();costsBody.Children.Add(Words(L("costs.later"),15,InkSoft));return;}
        showingSetup=true;costsBody.Children.Clear();var wait=Words(L("task.wait"),15,InkSoft);costsBody.Children.Add(wait);
        try{
            var book=json.Deserialize<UsageBook>(await SetupJob(PythonPath(),new {strings=labels,mode="usageSummary",conversation=conversation},wait));costsBody.Children.Clear();
            var names=new[]{"costs.this_chat","costs.today","costs.this_month","costs.all"};var rows=new[]{book.chat,book.today,book.month,book.all};
            var numbers=new Grid();foreach(var width in new[]{1.4,.7,1.1,1.2,1.2})numbers.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(width,GridUnitType.Star)});
            Action<int,int,string,bool> cell=delegate(int line,int column,string text,bool strong){
                var words=Words(text,15,strong?InkMain:InkSoft,strong);if(column>0)words.TextAlignment=TextAlignment.Right;
                var box=new Border {Child=words,BorderBrush=Ink(Hairline),BorderThickness=new Thickness(0,0,0,1),Padding=new Thickness(0,11,0,11)};Grid.SetRow(box,line);Grid.SetColumn(box,column);numbers.Children.Add(box);
            };
            numbers.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
            var heads=new[]{" ",L("costs.calls"),L("costs.input"),L("costs.output"),L("costs.price")};for(int c=0;c<heads.Length;c++)cell(0,c,heads[c],false);
            for(int i=0;i<rows.Length;i++){
                var row=rows[i];if(row==null)continue;
                numbers.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
                var values=new[]{L(names[i]),Number(row.calls),Number(row.input),Number(row.output),row.calls==0?L("costs.none"):Price(row)};for(int c=0;c<values.Length;c++)cell(i+1,c,values[c],c==0 || c==4);
            }
            costsBody.Children.Add(numbers);
            if(book.all!=null && book.all.missing>0)costsBody.Children.Add(Notice("",L("costs.some_missing"),Amber,AmberPale));
            var note=Words(L("costs.note"),14,InkSoft);note.Margin=new Thickness(0,12,0,8);costsBody.Children.Add(note);
        }catch(Exception){costsBody.Children.Clear();costsBody.Children.Add(Words(L("costs.failed"),15,Red));}
        finally{showingSetup=false;CancelSetupJob();}
    }

    // ---- which configuration of a local model is loaded with it ----
    readonly StackPanel configsBody=new StackPanel();readonly ComboBox configsPick=new ComboBox {MinHeight=44};string configsFor="";bool configsBusy,configsFilling;
    async Task<Dictionary<string,object>> ModelTool(string arguments,string wanted){
        string text=await Task.Run(()=>{
            var info=new System.Diagnostics.ProcessStartInfo(PythonPath(),"-I -X utf8 \""+Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"models.py")+"\" "+arguments){UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,StandardOutputEncoding=System.Text.Encoding.UTF8};
            using(var p=System.Diagnostics.Process.Start(info)){var all=p.StandardOutput.ReadToEnd();p.WaitForExit(5000);return all;}
        });
        var reader=new System.Web.Script.Serialization.JavaScriptSerializer {MaxJsonLength=Int32.MaxValue};
        foreach(var line in text.Split('\n')){if(line.Trim().Length==0)continue;var row=reader.Deserialize<Dictionary<string,object>>(line);object kind;if(row.TryGetValue("event",out kind) && Object.Equals(kind,wanted))return row;}
        throw new InvalidOperationException("no_answer");
    }
    void BuildConfigs(StackPanel host){
        var card=new Border {Background=Ink("Page"),BorderBrush=Ink("Line"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(10),Padding=new Thickness(16),Margin=new Thickness(0,0,0,9),Child=configsBody};host.Children.Add(card);
        configsPick.SelectionChanged+=async delegate {
            var item=configsPick.SelectedItem as ComboBoxItem;if(configsFilling || configsBusy || item==null)return;string name=configsFor;configsBusy=true;configsPick.IsEnabled=false;
            try{ShowConfigs(await ModelTool("--star \""+name+"\" --name "+item.Tag,"star"),name);}catch(Exception ex){HostLog(ex.GetType().Name);configsBody.Children.Add(Words(L("configs.not_starred"),15,Red));}
            finally{configsBusy=false;configsPick.IsEnabled=true;}
        };
        configsBody.IsVisibleChanged+=delegate {if(configsBody.IsVisible)FillConfigs();};provider.SelectionChanged+=delegate {if(configsBody.IsVisible)FillConfigs();};model.LostFocus+=delegate {if(configsBody.IsVisible)FillConfigs();};
        card.SetBinding(UIElement.VisibilityProperty,new System.Windows.Data.Binding("Visibility"){Source=configsBody});
    }
    async void FillConfigs(){
        string name=model.Text.Trim();if(configsBusy)return;
        if(provider.SelectedIndex!=0 || !System.Text.RegularExpressions.Regex.IsMatch(name,@"^[A-Za-z0-9_.:/-]{1,180}$")){configsBody.Children.Clear();configsBody.Children.Add(Words(L("configs.local_only"),15,InkSoft));return;}
        configsBusy=true;configsBody.Children.Clear();configsBody.Children.Add(Words(L("task.wait"),15,InkSoft));
        try{ShowConfigs(await ModelTool("--tries \""+name+"\"","tries"),name);}catch(Exception ex){HostLog(ex.GetType().Name);configsBody.Children.Clear();configsBody.Children.Add(Words(L("configs.unread"),15,Red));}
        finally{configsBusy=false;}
    }
    void ShowConfigs(Dictionary<string,object> found,string name){
        Func<object,List<Dictionary<string,object>>> many=v=>v is System.Collections.IEnumerable?((System.Collections.IEnumerable)v).OfType<Dictionary<string,object>>().ToList():new List<Dictionary<string,object>>();
        Func<Dictionary<string,object>,string,double> number=(r,k)=>{object v;return r.TryGetValue(k,out v) && v!=null?Convert.ToDouble(v,System.Globalization.CultureInfo.InvariantCulture):0;};
        Func<Dictionary<string,object>,string,bool> yes=(r,k)=>{object v;return r.TryGetValue(k,out v) && Object.Equals(v,true);};
        var cards=many(found["cards"]).ToDictionary(c=>Convert.ToString(c["id"]),c=>Configs.Card(Convert.ToString(c["name"])));var rows=many(found["rows"]).Where(r=>yes(r,"ok")).ToList();
        configsFor=name;configsFilling=true;configsBody.Children.Clear();configsPick.Items.Clear();configsBody.Children.Add(Words(String.Format(L("page.configs"),name),17,InkMain,true));
        if(rows.Count==0)configsBody.Children.Add(Words(L("configs.none"),15,InkSoft));
        else {
            bool starred=rows.Any(r=>yes(r,"star"));if(!starred)configsPick.Items.Add(new ComboBoxItem {Content=String.Format(L("configs.starred_line"),L("configs.usual")),IsSelected=true,IsEnabled=false});
            foreach(var r in rows){
                var layout=(Dictionary<string,object>)r["layout"];
                var about=String.Join(" · ",new[]{Configs.Place(L,layout,r,c=>cards.ContainsKey(c)?cards[c]:c),Configs.Extras(L,layout),Configs.Motor(L,layout)}.Where(x=>x.Length>0));
                string line=String.Format(L("configs.line"),number(r,"step").ToString("0.0"),number(r,"reading").ToString("#,0"),number(r,"writing").ToString("#,0"),about);if(yes(r,"star"))line=String.Format(L("configs.starred_line"),line);
                configsPick.Items.Add(new ComboBoxItem {Content=line,Tag=r["id"],IsSelected=yes(r,"star"),ToolTip=line});
            }
            configsPick.Margin=new Thickness(0,10,0,8);System.Windows.Automation.AutomationProperties.SetName(configsPick,L("configs.title"));configsBody.Children.Add(configsPick);
        }
        var help=Words(L("configs.pick_help"),14,InkSoft);configsBody.Children.Add(help);configsFilling=false;
    }

    // ---- the settings: one line for each thing, its words left and its control right ----
    static void Mark(Button choice,bool here){
        string words=choice.Content as string??System.Windows.Automation.AutomationProperties.GetName(choice);
        Dress(choice,Role.Quiet);choice.Content=words;choice.HorizontalContentAlignment=HorizontalAlignment.Left;choice.Margin=new Thickness(8,0,8,4);choice.Padding=new Thickness(14,10,10,10);choice.MinHeight=48;
        choice.Style=Lettering(here?"ChosenText":InkMain);choice.Background=here?Ink("Chosen"):Brushes.Transparent;choice.BorderBrush=Ink("Accent");choice.BorderThickness=new Thickness(here?4:0,0,0,0);
    }
    // A line that opens something: its name left and an arrow right.
    static void Forward(Button button){
        string words=button.Content as string;var old=button.Content as TextBlock;if(old!=null)words=old.Text;if(words==null)return;
        var inside=new DockPanel();var next=new TextBlock {Text=L("glyph.next"),FontFamily=new FontFamily("Segoe MDL2 Assets"),FontSize=13,VerticalAlignment=VerticalAlignment.Center};DockPanel.SetDock(next,Dock.Right);inside.Children.Add(next);inside.Children.Add(new TextBlock {Text=words,TextWrapping=TextWrapping.Wrap});
        button.Content=inside;button.HorizontalAlignment=HorizontalAlignment.Stretch;button.HorizontalContentAlignment=HorizontalAlignment.Stretch;System.Windows.Automation.AutomationProperties.SetName(button,words);
    }
    static bool Answers(UIElement one){return one is ComboBox || one is Slider || one is TextBox || one is PasswordBox || one is ProgressBar;}
    /// <summary>Arranges what a page of the settings holds, whatever it is, into lines with a thin rule between them.</summary>
    static void Lay(StackPanel panel){
        var items=panel.Children.OfType<UIElement>().ToArray();panel.Children.Clear();
        for(int i=0;i<items.Length;i++){
            var item=items[i];FrameworkElement shown=item as FrameworkElement;var text=item as TextBlock;var next=i+1<items.Length?items[i+1]:null;
            var inner=item as StackPanel;var button=item as Button;
            if(inner!=null && inner.Orientation==Orientation.Horizontal && inner.Children.Count==1 && inner.Children[0] is Button){button=(Button)inner.Children[0];inner.Children.Clear();item=button;shown=button;inner=null;}
            if(inner!=null && inner.Orientation==Orientation.Horizontal && inner.Children.Count==2 && inner.Children[0] is TextBlock && Answers(inner.Children[1]))inner.Orientation=Orientation.Vertical;
            if(inner!=null && inner.Orientation==Orientation.Vertical){Lay(inner);panel.Children.Add(inner);continue;}
            if(text!=null && next!=null && Answers(next)){
                i++;var control=(FrameworkElement)next;var pair=new Grid();pair.ColumnDefinitions.Add(new ColumnDefinition());pair.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(290)});
                text.FontSize=15;text.FontWeight=FontWeights.SemiBold;text.Foreground=Ink(InkMain);text.TextWrapping=TextWrapping.Wrap;text.Margin=new Thickness(0,6,14,6);text.VerticalAlignment=VerticalAlignment.Center;
                control.ClearValue(FrameworkElement.WidthProperty);control.HorizontalAlignment=HorizontalAlignment.Stretch;control.VerticalAlignment=VerticalAlignment.Center;control.Margin=new Thickness(0,4,0,4);Grid.SetColumn(control,1);
                pair.Children.Add(text);pair.Children.Add(control);panel.Children.Add(Ruled(pair,control));continue;
            }
            if(text!=null){
                bool heading=text.FontSize>=15 && text.FontWeight==FontWeights.SemiBold;
                text.TextWrapping=TextWrapping.Wrap;text.FontSize=heading?17:14;text.Foreground=Ink(heading?InkMain:InkSoft);text.Margin=new Thickness(0,heading?8:0,0,heading?4:8);panel.Children.Add(text);continue;
            }
            if(button!=null){
                bool danger=Object.ReferenceEquals(button.Background,Ink("Danger"));
                Dress(button,Role.Quiet);button.Style=Lettering(danger?"Danger":InkMain);button.Margin=new Thickness(0);button.Padding=new Thickness(0,8,4,8);button.MinHeight=48;Forward(button);panel.Children.Add(Ruled(button,button));continue;
            }
            shown.Margin=new Thickness(0,item is RadioButton?0:2,0,item is RadioButton?0:2);
            if(item is CheckBox){((CheckBox)item).HorizontalAlignment=HorizontalAlignment.Stretch;panel.Children.Add(Ruled(shown,shown));}
            else panel.Children.Add(shown);
        }
    }
    // The rule goes away together with the control that it belongs to.
    static Border Ruled(UIElement inside,FrameworkElement follows){
        var line=new Border {Child=inside,BorderBrush=Ink(Hairline),BorderThickness=new Thickness(0,0,0,1),Padding=new Thickness(0,1,0,1)};
        line.SetBinding(UIElement.VisibilityProperty,new Binding("Visibility"){Source=follows});return line;
    }

    // ---- the question before an action ----
    readonly StackPanel askPanel=new StackPanel {Visibility=Visibility.Collapsed,Margin=new Thickness(0,0,0,10)};
    readonly TextBlock askText=Words("",18,InkMain,true);
    Button refuse;
    void BuildAsk(){
        Say(askText);askPanel.Children.Add(new ScrollViewer {Content=askText,MaxHeight=150,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Margin=new Thickness(0,0,0,10)});
        var two=new Grid();two.ColumnDefinitions.Add(new ColumnDefinition());two.ColumnDefinitions.Add(new ColumnDefinition());
        refuse=new ShownButton();refuse.Click+=delegate {Decline();};
        Dress(accept,Role.Primary);Dress(refuse,Role.Second);accept.Content=L("ask.yes");refuse.Content=L("ask.no");
        System.Windows.Automation.AutomationProperties.SetName(accept,L("ask.yes"));System.Windows.Automation.AutomationProperties.SetName(refuse,L("ask.no"));
        accept.MinHeight=refuse.MinHeight=58;accept.Margin=new Thickness(0);refuse.Margin=new Thickness(10,0,0,0);Grid.SetColumn(refuse,1);two.Children.Add(accept);two.Children.Add(refuse);askPanel.Children.Add(two);
    }
    /// <summary>No means that this action is not done, in no other way either. The task ends and nothing was sent.</summary>
    void Decline(){
        if(child==null || mood!=Mood.Ask || pending==null)return;
        pending=null;HostLog("declined");StopWithReason(Mood.Halt,L("ask.declined"));
    }

    // ---- listening ----
    readonly StackPanel listening=new StackPanel {Visibility=Visibility.Collapsed,Margin=new Thickness(22,20,22,0)};
    readonly ProgressBar heardLevel=new ProgressBar {Minimum=0,Maximum=1,Height=18,BorderThickness=new Thickness(0),Background=Ink("Page"),Foreground=Ink(Teal)};
    readonly TextBlock heardTime=Words("",16,Teal,true);
    readonly DispatcherTimer listenClock=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(500)};
    DateTime listenStart;bool finishSpeaking;
    void BuildListening(){
        var title=Words(L("ui.listening"),24,InkMain,true);Say(title);listening.Children.Add(title);
        var hint=Words(L("listen.hint"),15,InkSoft);hint.Margin=new Thickness(0,4,0,16);listening.Children.Add(hint);
        var inside=new StackPanel();inside.Children.Add(heardLevel);heardTime.Margin=new Thickness(0,14,0,0);heardTime.HorizontalAlignment=HorizontalAlignment.Center;inside.Children.Add(heardTime);
        heardLevel.SetBinding(System.Windows.Controls.Primitives.RangeBase.ValueProperty,new Binding("Value"){Source=microphoneLevel});
        listening.Children.Add(new Border {Background=Ink(TealPale),CornerRadius=new CornerRadius(8),Padding=new Thickness(20,26,20,18),Margin=new Thickness(0,0,0,18),Child=inside});
        Press(listening,"listen.finish",Role.Primary,delegate {finishSpeaking=true;}).HorizontalAlignment=HorizontalAlignment.Left;
        listenClock.Tick+=delegate {var past=DateTime.UtcNow-listenStart;heardTime.Text=String.Format(L("listen.time"),((int)past.TotalMinutes).ToString("00"),past.Seconds.ToString("00"));};
        pages.Children.Add(listening);
    }
    void RefreshListening(){
        bool on=mood==Mood.Listen && microphoneCancel!=null;
        if(on==(listening.Visibility==Visibility.Visible))return;
        listening.Visibility=on?Visibility.Visible:Visibility.Collapsed;
        if(on){listenStart=DateTime.UtcNow;heardTime.Text=String.Format(L("listen.time"),"00","00");listenClock.Start();if(sheetName.Length>0)CloseSheet();}else listenClock.Stop();
        RefreshPages();
    }

    // ---- the model leaves the memory together with Yak ----
    void FreeLocalModel(){
        // The own engine watches for the end of Yak by itself. Ollama is told, and only about a model that Yak loaded.
        var note=Path.Combine(home,"ollama-loaded.txt");
        try{
            if(!File.Exists(note))return;
            var name=File.ReadAllText(note).Trim();File.Delete(note);
            var call=(System.Net.HttpWebRequest)System.Net.WebRequest.Create("http://127.0.0.1:11434/api/generate");call.Method="POST";call.ContentType="application/json";call.Timeout=4000;call.Proxy=null;
            var body=System.Text.Encoding.UTF8.GetBytes(json.Serialize(new {model=name,keep_alive=0}));
            using(var stream=call.GetRequestStream())stream.Write(body,0,body.Length);
            using(call.GetResponse()){}
        }catch(Exception ex){HostLog(ex.GetType().Name);}
    }
}
