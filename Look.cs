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
    enum Role {Primary,Second,Quiet,Danger,Soft}
    static T Dress<T>(T button,Role role) where T:Button {
        bool full=role==Role.Primary || role==Role.Danger;
        button.Background=full?Ink(role==Role.Primary?Teal:Red):role==Role.Quiet?Brushes.Transparent:Ink("Page");
        button.ClearValue(Control.ForegroundProperty);button.Style=Lettering(full?"OnAccent":role==Role.Quiet?Teal:InkMain);
        button.BorderBrush=role==Role.Second?Ink(Edge):Brushes.Transparent;button.BorderThickness=new Thickness(role==Role.Second?1:0);
        button.FontWeight=role==Role.Soft?FontWeights.Normal:FontWeights.SemiBold;button.FontSize=role==Role.Soft?16:15;button.MinHeight=44;button.MinWidth=44;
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
        var ring=new FrameworkElementFactory(typeof(Border),"ring");ring.SetValue(FrameworkElement.MarginProperty,new Thickness(-3));ring.SetValue(Border.CornerRadiusProperty,new CornerRadius(17));ring.SetValue(Border.BorderThicknessProperty,new Thickness(3));ring.SetValue(UIElement.IsHitTestVisibleProperty,false);
        var box=new FrameworkElementFactory(typeof(Border),"box");box.SetValue(Border.CornerRadiusProperty,new CornerRadius(14));
        box.SetValue(Border.BackgroundProperty,new TemplateBindingExtension(Control.BackgroundProperty));box.SetValue(Border.BorderBrushProperty,new TemplateBindingExtension(Control.BorderBrushProperty));box.SetValue(Border.BorderThicknessProperty,new TemplateBindingExtension(Control.BorderThicknessProperty));
        var shade=new FrameworkElementFactory(typeof(Border),"shade");shade.SetValue(Border.CornerRadiusProperty,new CornerRadius(14));shade.SetResourceReference(Border.BackgroundProperty,"Text");shade.SetValue(UIElement.OpacityProperty,0.0);shade.SetValue(UIElement.IsHitTestVisibleProperty,false);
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
    // A sign with its name under it, so that nobody has to guess what a picture means.
    static void NamedSign(Button button,string glyph,string word,string hint){
        Sign(button,glyph,hint);button.Width=Double.NaN;button.Height=52;button.MinWidth=56;button.Padding=new Thickness(4,0,4,0);
        var inside=new StackPanel();var picture=(TextBlock)button.Content;button.Content=null;picture.FontSize=18;picture.HorizontalAlignment=HorizontalAlignment.Center;inside.Children.Add(picture);
        inside.Children.Add(new TextBlock {Text=L(word),FontSize=12,Margin=new Thickness(0,3,0,0),HorizontalAlignment=HorizontalAlignment.Center});button.Content=inside;
    }
    static Image Portrait(ImageSource source,double height){
        var image=new Image {Source=source,Height=height,Stretch=Stretch.Uniform,IsHitTestVisible=false};RenderOptions.SetBitmapScalingMode(image,BitmapScalingMode.HighQuality);return image;
    }
    static TextBlock Words(string text,double size,string color,bool bold=false){
        var line=new TextBlock {Text=Tongues.Tidy(text),FontSize=size,Foreground=Ink(color),TextWrapping=TextWrapping.Wrap,FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal};AutoDirection(line);return line;
    }
    static void Say(TextBlock line){System.Windows.Automation.AutomationProperties.SetLiveSetting(line,System.Windows.Automation.AutomationLiveSetting.Polite);}

    // ---- the line under the name: where Yak thinks, and what it may do without asking ----
    Button strip,missing;TextBlock headLine;
    void BuildHead(StackPanel top,DockPanel head){
        strip=new ShownButton {HorizontalContentAlignment=HorizontalAlignment.Left,HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Center};Dress(strip,Role.Quiet);strip.Padding=new Thickness(8,4,8,5);strip.FontWeight=FontWeights.Normal;
        var name=new StackPanel();name.Children.Add(Words(L("app.name"),20,InkMain,true));headLine=Words("",14,InkSoft);name.Children.Add(headLine);strip.Content=name;
        strip.Click+=delegate {ShowSettings();OpenSettingsPage("settings.safety");};head.Children.Add(strip);
        missing=new ShownButton {HorizontalContentAlignment=HorizontalAlignment.Left,Margin=new Thickness(16,0,16,6)};Dress(missing,Role.Quiet);missing.Background=Ink(AmberPale);missing.Style=Lettering(Amber);missing.Padding=new Thickness(14,10,14,10);
        missing.Content=new TextBlock {Text=L("connection.missing"),TextWrapping=TextWrapping.Wrap};System.Windows.Automation.AutomationProperties.SetName(missing,L("connection.missing"));missing.Click+=delegate {ShowSetup();};top.Children.Add(missing);
    }
    void RefreshStrip(){
        if(strip==null)return;
        bool absent=!OutsideBrain && (provider.SelectedIndex>0 && secret.Password.Length==0 || model.Text.Trim().Length==0);
        bool free=readOnlyMode.IsChecked!=true && developerMode.IsChecked==true;
        string place=OutsideBrain?L("outside_brain.connection"):L(provider.SelectedIndex>0?"head.online":"head.here");
        string now=L(mood==Mood.Ask?"head.ask":mood==Mood.Listen?"head.listen":child!=null?"head.working":readOnlyMode.IsChecked==true?"head.look":free?"head.free":"head.ready");
        headLine.Text=String.Format(L("head.line"),Char.ToUpper(now[0])+now.Substring(1),place);headLine.Foreground=Ink(free && child==null?Amber:InkSoft);
        missing.Visibility=absent?Visibility.Visible:Visibility.Collapsed;
        string rule=L(readOnlyMode.IsChecked==true?"strip.look":free?"strip.free":autoApproveActions.IsChecked==true?"strip.risky":"strip.each");
        strip.ToolTip=rule+" · "+provider.SelectedItem+" · "+model.Text;
        System.Windows.Automation.AutomationProperties.SetName(strip,L("app.name")+". "+headLine.Text+". "+rule);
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
            var b=Press(sheetBody,(string)lines[i],Role.Soft,delegate {CloseSheet();action();});b.Margin=new Thickness(0,i==0?12:0,0,10);b.MinHeight=52;Forward(b);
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
        ShowSheet("sheet.menu","chat.new",(Action)NewChat,"runs.menu",(Action)delegate {ShowRuns();},"ui.settings",(Action)ShowSettings,"sheet.window",(Action)CaptureWindow,"sheet.plan",(Action)OpenPlan,"costs.title",(Action)ShowUsage,"colors.title",(Action)ShowColors,"chat.save_file",(Action)ExportConversation,"timing.open",(Action)ShowTaskTiming,"diag.support",(Action)delegate {ExportReport(true);},"review.check",(Action)delegate {if(child==null)Execute("review");},"sheet.help",(Action)delegate {ShowSettings();OpenSettingsPage("settings.advanced");});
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
    Border writeBox;readonly StackPanel stopBox=new StackPanel {Visibility=Visibility.Collapsed};
    void BuildWriting(Grid writing){
        controls.Children.Clear();writing.Margin=new Thickness(2,0,8,0);writing.VerticalAlignment=VerticalAlignment.Center;
        plus=new ShownButton();Sign(plus,"glyph.new","sheet.add");plus.Click+=delegate {PlusSheet();};
        foreach(var width in new[]{GridLength.Auto,new GridLength(1,GridUnitType.Star),GridLength.Auto})writeButtons.ColumnDefinitions.Add(new ColumnDefinition {Width=width});
        int column=0;foreach(var one in new FrameworkElement[]{plus,writing,mic,send}){writeButtons.Children.Add(one);Grid.SetColumn(one,Math.Min(2,column++));}
        pane.Children.Add(itemBar);
        writeBox=new Border {Child=writeButtons,Background=Ink("Page"),CornerRadius=new CornerRadius(22),Padding=new Thickness(8),Margin=new Thickness(0,6,0,0)};pane.Children.Add(writeBox);
        Dress(stop,Role.Danger);stop.FontSize=17;stop.MinHeight=56;stop.Margin=new Thickness(0,6,0,0);stop.HorizontalAlignment=HorizontalAlignment.Stretch;stopBox.Children.Add(stop);
        var keys=Words(L("stop.keys"),14,InkSoft);keys.HorizontalAlignment=HorizontalAlignment.Center;keys.Margin=new Thickness(0,6,0,0);stopBox.Children.Add(keys);pane.Children.Add(stopBox);
        RefreshWriting();
    }
    // One thing to do at a time: write or talk when Yak is free, stop while it works, and only the answer while it asks.
    void RefreshWriting(){
        if(plus==null)return;
        bool written=input.Text.Trim().Length>0,asks=mood==Mood.Ask && reviewToken==null && child!=null;
        plus.IsEnabled=send.IsEnabled && child==null;foreach(var one in new[]{mic,send}){Dress(one,Role.Primary);one.Background=Ink("Flag");one.Style=Lettering("OnFlag");}
        foreach(var one in new[]{mic,send}){one.MinHeight=48;one.Padding=new Thickness(16,8,18,8);one.Margin=new Thickness(0);one.VerticalAlignment=VerticalAlignment.Bottom;}
        plus.Height=48;plus.VerticalAlignment=VerticalAlignment.Bottom;
        mic.Visibility=written?Visibility.Collapsed:Visibility.Visible;send.Visibility=written?Visibility.Visible:Visibility.Collapsed;
        writeBox.Visibility=send.IsEnabled && !asks?Visibility.Visible:Visibility.Collapsed;stopBox.Visibility=stop.IsEnabled && !asks?Visibility.Visible:Visibility.Collapsed;
    }

    // ---- the conversation ----
    Border Notice(string title,string text,string color,string back){
        var inside=new StackPanel();if(title.Length>0)inside.Children.Add(Words(title,16,color,true));
        if(text.Length>0)inside.Children.Add(Words(text,15,InkMain));
        return new Border {Background=Ink(back),CornerRadius=new CornerRadius(16),Padding=new Thickness(18,14,18,14),Margin=new Thickness(0,8,0,8),Child=inside};
    }
    static StackPanel HolderOf(TextBlock line){return line==null?null:line.Tag as StackPanel;}
    TextBlock Turn(string name,string text,bool user,string again=null){
        var line=Words(DisplayMessage(text),16,InkMain);line.LineHeight=23;
        if(user){
            var bubbleButton=new ShownButton {HorizontalAlignment=HorizontalAlignment.Right,HorizontalContentAlignment=HorizontalAlignment.Left,MaxWidth=330,Margin=new Thickness(0,10,0,8),ToolTip=L("message.actions")};
            Dress(bubbleButton,Role.Quiet);bubbleButton.Background=Ink(TealPale);bubbleButton.FontWeight=FontWeights.Normal;bubbleButton.Padding=new Thickness(16,11,16,11);bubbleButton.Content=line;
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
        bool large=text.Length<=48 && text.IndexOf('\n')<0;
        if(large && text.Length>1 && Char.IsLower(text[0]) && Char.IsLower(text[1]))line.Text=DisplayMessage(Char.ToUpper(text[0])+text.Substring(1));line.FontSize=large?24:16;line.FontWeight=large?FontWeights.SemiBold:FontWeights.Normal;line.LineHeight=large?32:23;
    }

    // ---- what happens now ----
    // state: 0 going on, 1 done, 2 did not work
    sealed class Step {public string text,place="";public DateTime at;public double seconds=-1;public int state,times=1;public bool look;}
    readonly List<Step> steps=new List<Step>();
    readonly DispatcherTimer liveClock=new DispatcherTimer {Interval=TimeSpan.FromSeconds(1)};
    StackPanel live,liveSteps;TextBlock liveTitle,liveWhere,liveSub;ProgressBar liveBar;Border liveCard;
    DateTime taskStart,lastChange;bool waitingNow,loadingNow,allSteps;
    void BeginLive(){
        steps.Clear();waitingNow=true;loadingNow=allSteps=false;taskStart=lastChange=DateTime.UtcNow;
        var stack=HolderOf(pendingText);if(stack==null)return;
        pendingText.Visibility=Visibility.Collapsed;
        live=new StackPanel();liveTitle=Words(T("live.preparing"),22,InkMain,true);Say(liveTitle);liveWhere=Words("",16,InkSoft);liveWhere.Visibility=Visibility.Collapsed;
        var words=new StackPanel {VerticalAlignment=VerticalAlignment.Center};words.Children.Add(liveTitle);words.Children.Add(liveWhere);
        var head=new DockPanel {Margin=new Thickness(0,0,0,12)};var yak=Portrait(settingsYaks[5],112,Mood.Ask,false);yak.Margin=new Thickness(-10,0,12,0);DockPanel.SetDock(yak,Dock.Left);head.Children.Add(yak);head.Children.Add(words);
        liveBar=new ProgressBar {IsIndeterminate=quiet.IsChecked!=true,Height=4,BorderThickness=new Thickness(0),Background=Ink(TealPale),Foreground=Ink(Teal),Margin=new Thickness(0,0,0,12)};
        liveSteps=new StackPanel();liveCard=new Border {Child=liveSteps,Background=Ink("Page"),CornerRadius=new CornerRadius(18),Padding=new Thickness(18,10,18,10),Margin=new Thickness(0,0,0,10),Visibility=Visibility.Collapsed};
        liveSub=Words("",14,InkSoft);
        live.Children.Add(head);live.Children.Add(liveBar);live.Children.Add(liveCard);live.Children.Add(liveSub);stack.Children.Insert(0,live);
        liveClock.Tick-=LiveTick;liveClock.Tick+=LiveTick;liveClock.Start();LiveTick(null,null);feed.ScrollToEnd();
    }
    static string Seconds(double s){return s<60?String.Format(T("live.seconds"),Math.Max(0,(int)Math.Round(s))):String.Format(T("live.minutes"),(int)s/60,(int)s%60);}
    void LiveTick(object sender,EventArgs e){
        if(live==null){liveClock.Stop();return;}
        double quietFor=(DateTime.UtcNow-lastChange).TotalSeconds;
        string spent=LiveTokens();
        liveSub.Text=loadingNow?String.Format(L("load.time"),Seconds(quietFor)):Seconds((DateTime.UtcNow-taskStart).TotalSeconds);
        if(spent.Length>0)liveSub.Text+=" · "+spent;
    }
    UsageRow Used(){try{return usage.StartsWith("{")?json.Deserialize<UsageRow>(usage):null;}catch(Exception){return null;}}
    string LiveTokens(){var row=Used();return row==null || row.calls==0 || row.tokens_missing>=row.calls?"":String.Format(L("costs.tokens"),Number(row.input+row.output));}
    void LiveWords(string title,string where){liveTitle.Text=DisplayMessage(title);liveWhere.Text=DisplayMessage(where);liveWhere.Visibility=where.Length>0?Visibility.Visible:Visibility.Collapsed;}
    void ShowLoading(string note,bool begins){
        loadingNow=begins;lastChange=DateTime.UtcNow;
        if(live==null){status.Text=begins?note:"";return;}
        LiveWords(T(begins?"load.title":steps.Count>0?"live.waiting":"live.preparing"),"");liveBar.Visibility=begins || steps.Count==0?Visibility.Visible:Visibility.Collapsed;
        var old=live.Children.OfType<Border>().FirstOrDefault(x=>x!=liveCard);if(old!=null)live.Children.Remove(old);
        if(begins)live.Children.Add(Notice("",note,InkMain,"Page"));
        LiveTick(null,null);feed.ScrollToEnd();
    }
    /// <summary>One place shows what happens now and what has happened. A step is called done only after the worker said so. A look at the screen makes room for the next step, so that the list tells what was done.</summary>
    void ShowProgress(string now,string kind){
        if(pendingText==null || live==null)return;
        now=String.Join("\n",now.Split('\n').Select(PlainStep));
        var last=steps.Count==0?null:steps[steps.Count-1];waitingNow=kind=="wait" || kind=="done" || kind=="failed";
        if(kind=="wait"){LiveWords(T(steps.Count==0?"live.preparing":"live.waiting"),"");DrawSteps();LiveTick(null,null);return;}
        var lines=now.Split(new[]{'\n'},2);string what=lines[0],where=lines.Length>1?lines[1]:"";lastChange=DateTime.UtcNow;
        if(kind=="done" || kind=="failed"){
            if(last==null || last.state!=0)return;
            last.seconds=(DateTime.UtcNow-last.at).TotalSeconds;last.state=kind=="done"?1:2;
            if(last.state==1){last.text=what;last.place=where;}
            var before=steps.Count>1?steps[steps.Count-2]:null;
            if(before!=null && before.state==last.state && before.text==last.text && before.place==last.place){before.times++;before.seconds+=last.seconds;steps.Remove(last);}
        }else{
            if(kind=="named" && last!=null && last.state==0){last.text=what;last.place=where;}
            else{
                // A step that never started, and a look that led to this step, leave the list.
                if(last!=null && (last.state==0 || last.look))steps.Remove(last);
                steps.Add(new Step {text=what,place=where,look=kind=="look",at=DateTime.UtcNow});
            }
            LiveWords(what,where);
        }
        liveBar.Visibility=Visibility.Collapsed;DrawSteps();LiveTick(null,null);feed.ScrollToEnd();RefreshSmall();
    }
    void DrawSteps(){
        liveSteps.Children.Clear();int from=allSteps?0:Math.Max(0,steps.Count-5);
        if(from>0){var more=Press(liveSteps,"live.earlier",Role.Quiet,delegate {allSteps=true;DrawSteps();});((TextBlock)more.Content).Text=String.Format(L("live.earlier"),from);System.Windows.Automation.AutomationProperties.SetName(more,String.Format(L("live.earlier"),from));more.HorizontalAlignment=HorizontalAlignment.Left;more.Margin=new Thickness(-8,0,0,0);}
        for(int i=from;i<steps.Count;i++)liveSteps.Children.Add(StepLine(steps[i],false));
        liveCard.Visibility=steps.Count>0?Visibility.Visible:Visibility.Collapsed;
    }
    static UIElement StepLine(Step step,bool timed){
        var row=new Grid {MinHeight=36};
        foreach(var width in new[]{new GridLength(30),new GridLength(1,GridUnitType.Star),GridLength.Auto})row.ColumnDefinitions.Add(new ColumnDefinition {Width=width});
        bool now=step.state==0 && !timed;
        UIElement mark=step.state==0?(UIElement)new Border {Width=10,Height=10,CornerRadius=new CornerRadius(5),Background=Ink(now?Teal:Edge),Margin=new Thickness(3,0,0,0),HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Center}:
            new TextBlock {Text=L(step.state==2?"glyph.failed":"glyph.check"),FontFamily=new FontFamily(step.state==2?"Segoe UI":"Segoe MDL2 Assets"),FontSize=step.state==2?18:16,FontWeight=step.state==2?FontWeights.Bold:FontWeights.Normal,Foreground=Ink(step.state==2?Red:Teal),Margin=new Thickness(step.state==2?5:0,0,0,0),VerticalAlignment=VerticalAlignment.Center};
        row.Children.Add(mark);
        string said=step.times>1?String.Format(T("step.times"),step.text,step.times):step.text;if(step.state==2)said=String.Format(T("step.missed"),said);
        var text=Words(DisplayMessage(said),16,InkMain,now);text.VerticalAlignment=VerticalAlignment.Center;text.Margin=new Thickness(0,5,8,5);Grid.SetColumn(text,1);row.Children.Add(text);
        if(timed && step.seconds>=0){var time=new TextBlock {Text=Seconds(step.seconds),FontSize=14,Foreground=Ink(InkSoft),VerticalAlignment=VerticalAlignment.Center};Grid.SetColumn(time,2);row.Children.Add(time);}
        return row;
    }

    // ---- after the task: the answer first, everything else only when it is asked for ----
    public sealed class UsageTimes {public double total {get;set;} public double think {get;set;} public double look {get;set;} public double act {get;set;} public double gap {get;set;}}
    public sealed class UsageRow {public int calls {get;set;} public int local {get;set;} public long input {get;set;} public long output {get;set;} public double cost {get;set;} public int missing {get;set;} public int tokens_missing {get;set;} public UsageTimes timing {get;set;} public UsageMade[] made {get;set;}}
    public sealed class UsageMade {public string kind {get;set;} public string model {get;set;} public int calls {get;set;} public int local {get;set;} public double cost {get;set;} public int missing {get;set;}}
    static string Number(long n){return n.ToString("N0",CultureInfo.InvariantCulture);}
    static string Money(double cost){return "$"+cost.ToString(cost<.001?"0.000000":cost<1?"0.0000":"0.00",CultureInfo.InvariantCulture);}
    static string Price(UsageRow row){return row.calls>0 && row.local==row.calls?L("costs.free"):row.missing>=row.calls-row.local?L("costs.unknown"):row.missing>0?String.Format(L("costs.at_least"),Money(row.cost)):Money(row.cost);}
    /// <summary>What each thing cost: the conversation by itself, then every model that made pictures, drawings or videos.</summary>
    static void PriceParts(Panel facts,UsageRow row){
        if(row.made==null || row.made.Length==0)return;
        var talk=new UsageRow {calls=row.calls-row.made.Sum(m=>m.calls),local=row.local-row.made.Sum(m=>m.local),cost=Math.Max(0,row.cost-row.made.Sum(m=>m.cost)),missing=row.missing-row.made.Sum(m=>m.missing)};
        if(talk.calls>0)facts.Children.Add(Fact("costs.part_talk",Price(talk)));
        foreach(var one in row.made){string kind="costs.made_"+one.kind;facts.Children.Add(FactText(String.Format(L(labels.ContainsKey(kind)?kind:"costs.made_image"),one.calls)+" · "+one.model,Price(new UsageRow {calls=one.calls,local=one.local,cost=one.cost,missing=one.missing})));}
    }
    string DetailsFile {get{return Path.Combine(home,"answer-details.txt");}}
    static UIElement Fact(string key,string value){return FactText(L(key),value);}
    static UIElement FactText(string name,string value){
        var row=new DockPanel {Margin=new Thickness(0,3,0,3)};
        var right=new TextBlock {Text=value,FontSize=14,FontWeight=FontWeights.SemiBold,Foreground=Ink(InkMain),FlowDirection=FlowDirection.LeftToRight,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(12,0,0,0)};DockPanel.SetDock(right,Dock.Right);row.Children.Add(right);
        row.Children.Add(Words(name,14,InkSoft));return row;
    }
    /// <summary>Puts the last text of a task in its place and folds the steps and the numbers behind two buttons.</summary>
    // An answer is shown as a person lays it out: headings, points, bold words and bars of a share, not one long block.
    // Lines that begin with "#" are headings, "-", "*" or "1." are points, **words** are bold, and "[60%]" draws a bar.
    // An answer written mostly in Hebrew or Arabic reads from right to left as a whole, with its points and numbers on the right.
    // The direction is set from the words themselves, since the lines are built piece by piece and the text alone does not tell it.
    static bool RightToLeft(string text){
        int right=0,left=0;
        foreach(char c in text??""){if(c>='\u0590'&&c<='\u08FF'||c>='\uFB1D'&&c<='\uFEFC')right++;else if(c<'\u0250'&&Char.IsLetter(c))left++;}
        return right+left==0?Tongues.FromRight:right>0&&(right>=left||RightFirst(text));
    }
    // A Hebrew sentence stays one when it names many English words, and also when it begins with one.
    static bool RightFirst(string text){foreach(char c in text)if(Char.IsLetter(c))return c>='\u0590'&&c<='\u08FF'||c>='\uFB1D'&&c<='\uFEFC';return false;}
    static void Rich(TextBlock line,string text){
        line.Inlines.Clear();
        if(String.IsNullOrEmpty(text)){line.Text="";return;}
        BindingOperations.ClearBinding(line,FrameworkElement.FlowDirectionProperty);
        line.FlowDirection=RightToLeft(text)?FlowDirection.RightToLeft:FlowDirection.LeftToRight;line.TextAlignment=TextAlignment.Left;
        var rows=text.Replace("\r","").Split('\n');bool first=true;
        foreach(var raw in rows){
            var row=raw.TrimEnd();
            if(!first)line.Inlines.Add(new System.Windows.Documents.LineBreak());first=false;
            if(row.Trim().Length==0)continue;
            var t=row.TrimStart();bool head=false;string mark=null;
            if(t.StartsWith("#")){head=true;t=t.TrimStart('#').Trim();}
            else if(t.StartsWith("- ")||t.StartsWith("* ")||t.StartsWith("\u2022 ")){mark="\u2022  ";t=t.Substring(2).Trim();}
            else{var m=System.Text.RegularExpressions.Regex.Match(t,@"^(\d{1,2})[.)]\s+");if(m.Success){mark=m.Groups[1].Value+".  ";t=t.Substring(m.Length);}}
            if(mark!=null)line.Inlines.Add(new System.Windows.Documents.Run("   "+mark){Foreground=new SolidColorBrush(Color.FromRgb(0xFF,0x00,0x80)),FontWeight=FontWeights.Bold});
            var bar=System.Text.RegularExpressions.Regex.Match(t,@"\[(\d{1,3})%\]");
            string before=bar.Success?t.Substring(0,bar.Index):t,after=bar.Success?t.Substring(bar.Index+bar.Length):"";
            Spans(line,Tongues.Tidy(before),head);
            if(bar.Success){
                int p=Math.Max(0,Math.Min(100,int.Parse(bar.Groups[1].Value)));int full=(int)Math.Round(p/10.0);
                line.Inlines.Add(new System.Windows.Documents.Run(" "+new string('\u2588',full)){Foreground=new SolidColorBrush(Color.FromRgb(0xFF,0x00,0x80))});
                line.Inlines.Add(new System.Windows.Documents.Run(new string('\u2588',10-full)){Foreground=new SolidColorBrush(Color.FromArgb(0x40,0x80,0x80,0x80))});
                line.Inlines.Add(new System.Windows.Documents.Run(" "+p+"%"){FontWeight=FontWeights.Bold});
                Spans(line,Tongues.Tidy(after),head);
            }
        }
    }
    // An answer may carry pictures of what it says, as a chart or as cards, in blocks that the expert or the model writes:
    // ```chart Title``` with lines "label | number", drawn as bars; ```cards``` with lines "title | price | details", drawn as cards.
    // The words stay in the answer; the blocks become pictures under it.
    Tuple<string,List<UIElement>> Visuals(string text){
        // Lines "CHART: title", "BAR: label | number" and "CARD: title | price | details" become a chart and cards under the words.
        var made=new List<UIElement>();if(String.IsNullOrEmpty(text))return Tuple.Create(text??"",made);
        var pink=Color.FromRgb(0xFF,0x00,0x80);var words=new List<string>();var bars=new List<string[]>();var cards=new List<string[]>();string chartTitle="";
        var steps=new List<string>();var checks=new List<string>();var buttons=new List<string[]>();var images=new List<string>();
        foreach(var raw in text.Replace("\r","").Split('\n')){
            var r=raw.Trim();var m=System.Text.RegularExpressions.Regex.Match(r,@"^(CHART|BAR|CARD|STEP|CHECK|BUTTON|IMAGE)\s*:\s*(.*)$",System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            if(!m.Success){words.Add(raw);continue;}
            var kind=m.Groups[1].Value.ToUpperInvariant();var parts=m.Groups[2].Value.Split('|').Select(p=>p.Trim()).ToArray();
            if(kind=="CHART")chartTitle=m.Groups[2].Value.Trim();else if(kind=="BAR")bars.Add(parts);else if(kind=="CARD")cards.Add(parts);
            else if(kind=="STEP")steps.Add(m.Groups[2].Value.Trim());else if(kind=="CHECK")checks.Add(m.Groups[2].Value.Trim());
            else if(kind=="BUTTON")buttons.Add(parts);else images.Add(m.Groups[2].Value.Trim());
        }
        // Numbered steps: a pink circle with the number beside each step.
        if(steps.Count>0){
            var box=new StackPanel {Margin=new Thickness(0,10,0,4)};
            for(int i=0;i<steps.Count&&i<15;i++){
                var row=new DockPanel {Margin=new Thickness(0,3,0,3)};
                var dot=new Border {Width=26,Height=26,CornerRadius=new CornerRadius(13),Background=new SolidColorBrush(pink),Margin=new Thickness(0,0,10,0),VerticalAlignment=VerticalAlignment.Top,
                    Child=new TextBlock {Text=(i+1).ToString(),Foreground=Brushes.White,FontWeight=FontWeights.Bold,FontSize=13,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center}};
                DockPanel.SetDock(dot,Dock.Left);row.Children.Add(dot);
                var t=new TextBlock {FontSize=14,TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center};Rich(t,steps[i]);row.Children.Add(t);
                box.Children.Add(row);
            }
            made.Add(box);
        }
        // A checklist the person can tick.
        if(checks.Count>0){
            var box=new StackPanel {Margin=new Thickness(0,10,0,4)};
            foreach(var c in checks.Take(20)){
                bool on=c.StartsWith("[x]",StringComparison.OrdinalIgnoreCase);string item=System.Text.RegularExpressions.Regex.Replace(c,@"^\[[ xX]?\]\s*","");
                var tick=new CheckBox {IsChecked=on,Margin=new Thickness(0,3,0,3),FontSize=14,Content=new TextBlock {Text=item,TextWrapping=TextWrapping.Wrap}};
                box.Children.Add(tick);
            }
            made.Add(box);
        }
        // Pictures from the web, such as the photo of an item; one that cannot be loaded is left out.
        foreach(var address in images.Take(4)){
            Uri where;if(!Uri.TryCreate(address,UriKind.Absolute,out where) || where.Scheme!="https")continue;
            try{
                var picture=new System.Windows.Media.Imaging.BitmapImage();picture.BeginInit();picture.UriSource=where;picture.DecodePixelWidth=640;picture.EndInit();
                made.Add(new Border {CornerRadius=new CornerRadius(14),ClipToBounds=true,Margin=new Thickness(0,10,0,4),MaxWidth=420,HorizontalAlignment=HorizontalAlignment.Left,Child=new Image {Source=picture,Stretch=Stretch.Uniform}});
            }catch(Exception){}
        }
        // Buttons for what the person may want next: a press sends that request to Yak, as if it were said.
        if(buttons.Count>0){
            var wrap=new WrapPanel {Margin=new Thickness(0,10,0,4)};
            foreach(var p in buttons.Take(6)){
                string label=p[0],ask=p.Length>1&&p[1].Length>0?p[1]:p[0];
                var press=new Button {Content=label,Padding=new Thickness(16,8,16,8),Margin=new Thickness(0,0,8,8),FontSize=14,FontWeight=FontWeights.SemiBold,Cursor=System.Windows.Input.Cursors.Hand,
                    Foreground=new SolidColorBrush(pink),Background=new SolidColorBrush(Color.FromArgb(0x14,0xFF,0x00,0x80)),BorderBrush=new SolidColorBrush(pink),BorderThickness=new Thickness(1.5)};
                var template=new ControlTemplate(typeof(Button));var face=new FrameworkElementFactory(typeof(Border));
                face.SetValue(Border.CornerRadiusProperty,new CornerRadius(18));face.SetBinding(Border.BackgroundProperty,new System.Windows.Data.Binding("Background") {RelativeSource=System.Windows.Data.RelativeSource.TemplatedParent});
                face.SetBinding(Border.BorderBrushProperty,new System.Windows.Data.Binding("BorderBrush") {RelativeSource=System.Windows.Data.RelativeSource.TemplatedParent});
                face.SetBinding(Border.BorderThicknessProperty,new System.Windows.Data.Binding("BorderThickness") {RelativeSource=System.Windows.Data.RelativeSource.TemplatedParent});
                face.SetBinding(Border.PaddingProperty,new System.Windows.Data.Binding("Padding") {RelativeSource=System.Windows.Data.RelativeSource.TemplatedParent});
                var inner=new FrameworkElementFactory(typeof(ContentPresenter));inner.SetValue(ContentPresenter.HorizontalAlignmentProperty,HorizontalAlignment.Center);face.AppendChild(inner);template.VisualTree=face;press.Template=template;
                string said=ask;press.Click+=delegate {if(child!=null)return;input.Text=said;Execute("chat");};
                wrap.Children.Add(press);
            }
            made.Add(wrap);
        }
        if(cards.Count>0){
            var wrap=new WrapPanel {Margin=new Thickness(0,10,0,4)};
            foreach(var r in cards.Take(12)){
                var c=new StackPanel();
                var t=new TextBlock {Text=r[0],FontWeight=FontWeights.Bold,FontSize=14,TextWrapping=TextWrapping.Wrap};AutoDirection(t);c.Children.Add(t);
                if(r.Length>1){var p=new TextBlock {Text=r[1],FontWeight=FontWeights.Bold,FontSize=16,Foreground=new SolidColorBrush(pink),Margin=new Thickness(0,4,0,0)};AutoDirection(p);c.Children.Add(p);}
                if(r.Length>2){var d=new TextBlock {Text=String.Join(" \u00b7 ",r.Skip(2)),FontSize=12,Opacity=.75,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,4,0,0)};AutoDirection(d);c.Children.Add(d);}
                wrap.Children.Add(new Border {Child=c,Width=150,Margin=new Thickness(0,0,8,8),Padding=new Thickness(12,10,12,10),CornerRadius=new CornerRadius(14),Background=new SolidColorBrush(Color.FromArgb(0x18,0xFF,0x00,0x80)),BorderBrush=new SolidColorBrush(Color.FromArgb(0x55,0xFF,0x00,0x80)),BorderThickness=new Thickness(1)});
            }
            made.Add(wrap);
        }
        if(bars.Count>0){
            var box=new StackPanel {Margin=new Thickness(0,10,0,4)};
            if(chartTitle.Length>0){var head=new TextBlock {Text=chartTitle,FontWeight=FontWeights.Bold,FontSize=15,Margin=new Thickness(0,0,0,6),TextWrapping=TextWrapping.Wrap};AutoDirection(head);box.Children.Add(head);}
            double top=1;var values=new List<double>();
            foreach(var r in bars){double v=0;if(r.Length>1)Double.TryParse(System.Text.RegularExpressions.Regex.Replace(r[1],@"[^\d.]",""),NumberStyles.Any,CultureInfo.InvariantCulture,out v);values.Add(v);top=Math.Max(top,v);}
            for(int i=0;i<bars.Count&&i<12;i++){
                var g=new Grid {Margin=new Thickness(0,2,0,2)};
                g.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(110)});g.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(1,GridUnitType.Star)});
                var name=new TextBlock {Text=bars[i][0],FontSize=13,TextTrimming=TextTrimming.CharacterEllipsis,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,8,0)};AutoDirection(name);g.Children.Add(name);
                var track=new Grid();Grid.SetColumn(track,1);g.Children.Add(track);
                track.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(Math.Max(0.02,values[i]/top),GridUnitType.Star)});track.ColumnDefinitions.Add(new ColumnDefinition {Width=new GridLength(Math.Max(0.0001,1-values[i]/top),GridUnitType.Star)});
                track.Children.Add(new Border {Background=new SolidColorBrush(pink),CornerRadius=new CornerRadius(6),Height=20});
                var num=new TextBlock {Text=bars[i].Length>1?bars[i][1]:"",FontSize=12,FontWeight=FontWeights.Bold,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(6,0,0,0)};Grid.SetColumn(num,1);track.Children.Add(num);
                box.Children.Add(g);
            }
            made.Add(box);
        }
        // The pictures follow the direction of the answer, so that cards, steps and buttons start on the right in Hebrew.
        var way=RightToLeft(text)?FlowDirection.RightToLeft:FlowDirection.LeftToRight;foreach(var piece in made){var e=piece as FrameworkElement;if(e!=null)e.FlowDirection=way;}
        return Tuple.Create(String.Join("\n",words).Trim(),made);
    }
    static void Spans(TextBlock line,string t,bool head){
        var parts=t.Split(new[]{"**"},StringSplitOptions.None);
        for(int i=0;i<parts.Length;i++){
            if(parts[i].Length==0)continue;
            var run=new System.Windows.Documents.Run(parts[i]);
            if(head){run.FontWeight=FontWeights.Bold;run.FontSize=line.FontSize+3;}
            else if(i%2==1)run.FontWeight=FontWeights.Bold;
            line.Inlines.Add(run);
        }
    }

    void Conclude(string text,Mood mood){
        var line=pendingText;pendingText=null;if(line==null)return;
        var stack=HolderOf(line);liveClock.Stop();
        if(live!=null && stack!=null)stack.Children.Remove(live);live=null;
        if(steps.Count>0){var end=steps[steps.Count-1];if(end.seconds<0)end.seconds=(DateTime.UtcNow-end.at).TotalSeconds;if(end.state==0 && mood==Mood.Sigh)end.state=2;}
        line.Visibility=Visibility.Visible;var shown=Visuals(text);Rich(line,shown.Item1);
        if(shown.Item2.Count>0)Dispatcher.BeginInvoke(new Action(delegate {
            // Charts and cards stand under the words, wherever the answer was put.
            var holder=LogicalTreeHelper.GetParent(line) as Panel;if(holder==null)return;
            int at=holder.Children.IndexOf(line)+1;foreach(var v in shown.Item2)holder.Children.Insert(at++,v);
        }));
        if(stack!=null && (mood==Mood.Halt || mood==Mood.Sigh)){
            bool bad=mood==Mood.Sigh;stack.Children.Remove(line);string title=T(bad?"end.failed":text==L("ask.declined")?"end.declined":"end.stopped");
            // The heading says it already, so the same word does not stand under it again.
            if(text.StartsWith(title+". ",StringComparison.Ordinal)){text=text.Substring(title.Length+2);line.Text=DisplayMessage(text);}var parts=text.Split('\n');if(parts[0].Trim().TrimEnd('.')==title){text=String.Join("\n",parts.Skip(1)).Trim();line.Text=DisplayMessage(text);if(text.Length==0)line.Visibility=Visibility.Collapsed;}
            var inside=new StackPanel();inside.Children.Add(Words(title,20,bad?Red:InkMain,true));line.Margin=new Thickness(0,4,0,0);inside.Children.Add(line);
            stack.Children.Insert(0,new Border {Background=Ink(bad?RedPale:"Page"),CornerRadius=new CornerRadius(18),Padding=new Thickness(20,16,20,16),Child=inside});
        }else{
            AnswerSize(line,text);
            if(stack!=null && mood==Mood.Happy && line.FontSize>20 && text!=L("chat.interrupted")){
                stack.Children.Remove(line);var both=new DockPanel();var yak=Portrait(calmYak,104,Mood.Rest,false);yak.Margin=new Thickness(0,0,16,0);DockPanel.SetDock(yak,Dock.Left);both.Children.Add(yak);line.VerticalAlignment=VerticalAlignment.Center;both.Children.Add(line);stack.Children.Insert(0,both);
            }
        }
        if(stack!=null)Afterwards(stack,line);
        // What failed or was stopped can be judged too, also when the worker had no time left to say so.
        if(ratingTurn=="" && (mood==Mood.Halt || mood==Mood.Sigh))ratingTurn=begunTurn;
        begunTurn="";AskIfWorked(line);feed.ScrollToEnd();
    }
    void Afterwards(StackPanel stack,TextBlock line){
        var used=Used();usage="";
        double took=(DateTime.UtcNow-taskStart).TotalSeconds;var done=steps.ToArray();
        var row=new WrapPanel {Margin=new Thickness(-8,4,0,0)};stack.Children.Add(row);
        Action<Button,string> name=(b,text)=>{((TextBlock)b.Content).Text=text;System.Windows.Automation.AutomationProperties.SetName(b,text);};
        var rows=new StackPanel();var list=new Border {Child=rows,Background=Ink("Page"),CornerRadius=new CornerRadius(18),Padding=new Thickness(18,10,18,10),Visibility=Visibility.Collapsed,Margin=new Thickness(0,4,0,8)};
        if(done.Length>0){
            for(int i=0;i<done.Length;i++)rows.Children.Add(StepLine(done[i],true));
            string label=String.Format(L(done.Length==1?"live.one_step":"live.steps"),done.Length);Button open=null;
            Action<bool> set=on=>{list.Visibility=on?Visibility.Visible:Visibility.Collapsed;name(open,String.Format(L(on?"fold.close":"fold.open"),label));};
            open=Press(row,"live.steps",Role.Quiet,delegate {set(list.Visibility!=Visibility.Visible);});set(false);
        }
        var numbers=new Border {Background=Ink("Page"),CornerRadius=new CornerRadius(18),Padding=new Thickness(18,12,18,10),Margin=new Thickness(0,4,0,8)};
        if(used!=null && used.calls>0){
            bool here=used.local==used.calls;string label=here?(used.tokens_missing>=used.calls?L("costs.unknown_tokens"):String.Format(L("costs.tokens"),Number(used.input+used.output))):Price(used);label+=" · "+Seconds(took);
            var facts=new StackPanel();numbers.Child=facts;
            facts.Children.Add(Fact("costs.model",model.Text));facts.Children.Add(Fact("costs.calls",Number(used.calls-(used.made==null?0:used.made.Sum(m=>m.calls)))));
            facts.Children.Add(Fact("costs.input",used.tokens_missing>=used.calls?L("costs.unknown_tokens"):Number(used.input)));facts.Children.Add(Fact("costs.output",used.tokens_missing>=used.calls?L("costs.unknown_tokens"):Number(used.output)));
            if(!here){PriceParts(facts,used);facts.Children.Add(Fact(used.made!=null && used.made.Length>0?"costs.price_all":"costs.price",Price(used)));}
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
        string whole=ratingTurn!=""?ratingTurn:begunTurn;if(whole!="")Press(row,"runs.open",Role.Quiet,delegate {ShowRuns(whole);});
        foreach(var b in row.Children.OfType<Button>()){b.Margin=new Thickness(0,0,4,0);b.Style=Lettering(InkSoft);b.FontWeight=FontWeights.Normal;}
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
            if(book.month!=null && book.month.made!=null && book.month.made.Length>0){
                var head=Words(L("costs.parts_month"),15,InkMain,true);head.Margin=new Thickness(0,18,0,6);costsBody.Children.Add(head);PriceParts(costsBody,book.month);
            }
            if(book.all!=null && book.all.missing>0)costsBody.Children.Add(Notice("",L("costs.some_missing"),Amber,AmberPale));
            var note=Words(L("costs.note"),14,InkSoft);note.Margin=new Thickness(0,12,0,8);costsBody.Children.Add(note);
        }catch(Exception){costsBody.Children.Clear();costsBody.Children.Add(Words(L("costs.failed"),15,Red));}
        finally{showingSetup=false;CancelSetupJob();}
    }

    // ---- which configuration of a local model is loaded with it ----
    readonly StackPanel configsBody=new StackPanel();readonly ComboBox configsModel=new ComboBox {MinHeight=44};string configsFor="",configsShown="";bool configsBusy,configsFilling,configsAll;List<string> configsTried=new List<string>();
    async Task<Dictionary<string,object>> ModelTool(string arguments,string wanted,string tool="models.py"){
        string text=await Task.Run(()=>{
            var info=new System.Diagnostics.ProcessStartInfo(PythonPath(),"-I -X utf8 \""+Path.Combine(AppDomain.CurrentDomain.BaseDirectory,tool)+"\" "+arguments){UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,StandardOutputEncoding=System.Text.Encoding.UTF8};
            using(var p=System.Diagnostics.Process.Start(info)){var all=p.StandardOutput.ReadToEnd();p.WaitForExit(5000);return all;}
        });
        var reader=new System.Web.Script.Serialization.JavaScriptSerializer {MaxJsonLength=Int32.MaxValue};
        foreach(var line in text.Split('\n')){if(line.Trim().Length==0)continue;var row=reader.Deserialize<Dictionary<string,object>>(line);object kind;if(row.TryGetValue("event",out kind) && Object.Equals(kind,wanted))return row;}
        throw new InvalidOperationException("no_answer");
    }
    // Lists above are filled again when the provider changes. What the person has just used stays at its place on the screen meanwhile.
    ScrollViewer heldPage;FrameworkElement heldOne;double heldAt;bool heldMoving;
    double HeldNow(){return heldOne.TransformToAncestor(heldPage).Transform(new Point()).Y;}
    void Hold(FrameworkElement one){
        if(heldPage==null || !one.IsVisible || !heldPage.IsAncestorOf(one))return;
        heldOne=one;heldMoving=false;heldAt=HeldNow();
    }
    void HoldIn(ScrollViewer page){
        heldPage=page;
        page.ScrollChanged+=delegate(object from,ScrollChangedEventArgs e){
            if(e.OriginalSource!=page || heldOne==null)return;
            if(!heldOne.IsVisible || !page.IsAncestorOf(heldOne)){heldOne=null;return;}
            // The person scrolled: the new place is the right one.
            if(e.ExtentHeightChange==0){if(!heldMoving)heldAt=HeldNow();heldMoving=false;return;}
            double off=HeldNow()-heldAt;
            if(Math.Abs(off)>1){heldMoving=true;page.ScrollToVerticalOffset(page.VerticalOffset+off);}
        };
    }
    // ---- how long the model thinks before each step, kept for each model by itself ----
    readonly StackPanel depthBody=new StackPanel();readonly WrapPanel depthRow=new WrapPanel();readonly TextBlock depthFor=Words("",14,InkSoft),depthNote=Words("",14,InkSoft);bool depthBusy;
    static readonly string[] Depths={"auto","none","low","medium","high"};
    static bool PlainModel(string name){return System.Text.RegularExpressions.Regex.IsMatch(name,@"^[A-Za-z0-9_.:/~-]{1,180}$");}
    string DepthNow(string name){
        try{
            var all=json.Deserialize<Dictionary<string,Dictionary<string,object>>>(File.ReadAllText(Path.Combine(home,"model-profiles.json")));Dictionary<string,object> row;object v;
            if(all!=null && all.TryGetValue(name,out row) && !(row.TryGetValue("enabled",out v) && Object.Equals(v,false)) && row.TryGetValue("effort",out v) && Array.IndexOf(Depths,Convert.ToString(v))>0)return Convert.ToString(v);
        }catch(IOException){}catch(UnauthorizedAccessException){}catch(ArgumentException){}catch(InvalidOperationException){}
        return "auto";
    }
    void ShowDepth(){
        string name=model.Text.Trim();bool known=PlainModel(name);string now=known?DepthNow(name):"";
        depthFor.Text=known?String.Format(L("depth.for"),name):L("depth.no_model");
        foreach(var b in depthRow.Children.OfType<Button>()){bool on=(string)b.Tag==now;b.IsEnabled=known && !depthBusy;b.BorderBrush=Ink(on?"Accent":"Line");b.BorderThickness=new Thickness(on?2:1);System.Windows.Automation.AutomationProperties.SetItemStatus(b,on?L("depth.chosen"):"");}
    }
    async void SetDepth(string value){
        string name=model.Text.Trim();if(depthBusy || child!=null || !PlainModel(name))return;
        depthBusy=true;depthNote.Text=L("task.wait");ShowDepth();
        try{await ModelTool(value=="auto"?"--unset \""+name+"\" effort":"--set \""+name+"\" effort="+value,"profiles","studio.py");depthNote.Text=L("depth.saved");}
        catch(Exception ex){HostLog(ex.GetType().Name);depthNote.Text=L("ui.cannot_save_preferences");}
        finally{depthBusy=false;ShowDepth();}
    }
    void BuildDepth(StackPanel host){
        depthBody.Children.Add(Words(L("setting.effort"),16,InkMain,true));depthBody.Children.Add(depthFor);depthRow.Margin=new Thickness(0,8,0,0);depthBody.Children.Add(depthRow);
        foreach(var one in Depths){string value=one;var b=Press(depthRow,value=="auto"?"depth.auto":"setting.effort_"+value,Role.Second,delegate {SetDepth(value);});b.Tag=value;}
        depthBody.Children.Add(Words(L("depth.help"),14,InkSoft));Say(depthNote);depthBody.Children.Add(depthNote);
        host.Children.Add(new Border {Background=Ink("Page"),BorderBrush=Ink("Line"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(10),Padding=new Thickness(16),Margin=new Thickness(0,0,0,9),Child=depthBody});
        model.TextChanged+=delegate {if(depthBody.IsVisible){depthNote.Text="";ShowDepth();}};depthBody.IsVisibleChanged+=delegate {if(depthBody.IsVisible){depthNote.Text="";ShowDepth();}};ShowDepth();
    }
    void BuildConfigs(StackPanel host){
        installedList.Margin=new Thickness(0);installedList.IsVisibleChanged+=delegate {if(installedList.IsVisible)ListInstalled();};provider.SelectionChanged+=delegate {if(installedList.IsVisible)ListInstalled();};
        var here=new Border {Background=Ink("Page"),BorderBrush=Ink("Line"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(10),Padding=new Thickness(16),Margin=new Thickness(0,0,0,9),Child=installedList};host.Children.Add(here);
        var card=new Border {Background=Ink("Page"),BorderBrush=Ink("Line"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(10),Padding=new Thickness(16),Margin=new Thickness(0,0,0,9),Child=configsBody};host.Children.Add(card);
        configsModel.SelectionChanged+=delegate {
            var item=configsModel.SelectedItem as ComboBoxItem;if(configsFilling || configsBusy || item==null)return;configsShown=Convert.ToString(item.Tag);configsAll=false;FillConfigs();
        };
        configsBody.IsVisibleChanged+=delegate {if(configsBody.IsVisible){configsShown="";configsAll=false;FillConfigs();}};provider.SelectionChanged+=delegate {if(configsBody.IsVisible)FillConfigs();};model.LostFocus+=delegate {if(configsBody.IsVisible)FillConfigs();};
        card.SetBinding(UIElement.VisibilityProperty,new System.Windows.Data.Binding("Visibility"){Source=configsBody});
        // Only what belongs to the chosen provider is shown. The way back to this computer is the list of providers, so that part is open then.
        Action fit=delegate {bool local=provider.SelectedIndex==0;here.Visibility=configsBody.Visibility=local?Visibility.Visible:Visibility.Collapsed;if(!local && byHandPart!=null)byHandPart.IsExpanded=true;};
        fit();provider.SelectionChanged+=delegate {fit();};host.IsVisibleChanged+=delegate {if(host.IsVisible)fit();};
    }
    // ---- the model on this computer is chosen from a list, never written ----
    readonly StackPanel modelChoice=new StackPanel();readonly ComboBox localPick=new ComboBox {MinHeight=44};readonly TextBlock localNote=new TextBlock {TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,6,0,0)};bool localFilling,localBusy;Expander byHandPart;
    void BuildModelChoice(){
        localNote.Foreground=Ink("Soft");localPick.Margin=new Thickness(0,4,0,0);
        System.Windows.Automation.AutomationProperties.SetName(localPick,L("provider.model"));
        modelChoice.Children.Add(model);modelChoice.Children.Add(localPick);modelChoice.Children.Add(localNote);
        localPick.SelectionChanged+=delegate {
            var item=localPick.SelectedItem as ComboBoxItem;if(localFilling || item==null)return;
            model.Text=savedLocal=(string)item.Tag;configsShown="";managedSelected=false;llama.IsChecked=false;localNote.Text="";if(configsBody.IsVisible)FillConfigs();
        };
        modelChoice.IsVisibleChanged+=delegate {if(modelChoice.IsVisible)FillLocalModels();};
        provider.SelectionChanged+=delegate {if(modelChoice.IsVisible)FillLocalModels();};
    }
    async void FillLocalModels(){
        // A server that the person set up by hand has names of its own, which no list here knows.
        bool pick=provider.SelectedIndex==0 && llama.IsChecked!=true;
        model.Visibility=pick?Visibility.Collapsed:Visibility.Visible;localPick.Visibility=localNote.Visibility=pick?Visibility.Visible:Visibility.Collapsed;
        if(!pick || localBusy)return;
        localBusy=true;localPick.IsEnabled=false;localNote.Text=L("task.wait");
        try{
            var found=await ModelTool("--list","models");string now=model.Text.Trim();
            var rows=((System.Collections.IEnumerable)found["models"]).OfType<Dictionary<string,object>>().ToList();
            localFilling=true;localPick.Items.Clear();
            foreach(var r in rows){
                string name=Convert.ToString(r["name"]);object v;var says=new List<string> {name};
                if(r.TryGetValue("gb",out v) && v!=null)says.Add(Sizes.Of(r,L));
                if(r.TryGetValue("sees",out v) && Object.Equals(v,true))says.Add(L("local.sees"));
                localPick.Items.Add(new ComboBoxItem {Content=String.Join(" · ",says),Tag=name,IsSelected=name==now});
            }
            if(now.Length>0 && localPick.SelectedItem==null)localPick.Items.Insert(0,new ComboBoxItem {Content=String.Format(L("local.gone"),now),Tag=now,IsSelected=true});
            localNote.Text=rows.Count==0?L("local.no_models"):now.Length==0?L("local.choose"):"";
        }catch(Exception ex){HostLog(ex.GetType().Name);localNote.Text=L("local.unread");}
        finally{localFilling=false;localBusy=false;localPick.IsEnabled=true;}
    }
    // ---- every model on this computer, also while a model on the internet is in use ----
    readonly StackPanel installedList=new StackPanel {Margin=new Thickness(3,4,3,12)};bool installedBusy,installedAgain;
    async void ListInstalled(){
        if(installedBusy){installedAgain=true;return;}installedBusy=true;installedAgain=false;var wait=Words(L("task.wait"),15,InkSoft);
        // A list that is there already stays until the new one is ready.
        if(installedList.Children.Count<2){installedList.Children.Clear();installedList.Children.Add(Words(L("local.on_computer"),16,InkMain,true));wait.Text=L("local.looking");installedList.Children.Add(wait);installedList.Children.Add(Busy());}
        try{
            var found=await ModelTool("--list","models");var rows=((System.Collections.IEnumerable)found["models"]).OfType<Dictionary<string,object>>().ToList();
            installedList.Children.Clear();installedList.Children.Add(Words(L("local.on_computer"),16,InkMain,true));if(rows.Count==0)installedList.Children.Add(Words(L("local.no_models"),15,InkSoft));
            foreach(var r in rows){
                string name=Convert.ToString(r["name"]);object v;var says=new List<string>();
                if(r.TryGetValue("gb",out v) && v!=null)says.Add(Sizes.Of(r,L));
                if(r.TryGetValue("sees",out v) && Object.Equals(v,true))says.Add(L("local.sees"));
                // Whether the settings of this model were measured on this computer.
                int tried=r.TryGetValue("tried",out v) && v!=null?Convert.ToInt32(v,CultureInfo.InvariantCulture):0;says.Add(tried>0?String.Format(L("say.configs_measured"),tried):L("configs.none_short"));
                bool here=provider.SelectedIndex==0 && llama.IsChecked!=true && model.Text.Trim()==name;if(here)says.Add(L("local.in_use"));
                var row=new DockPanel {Margin=new Thickness(0,6,0,0)};
                var side=new WrapPanel {VerticalAlignment=VerticalAlignment.Center};DockPanel.SetDock(side,Dock.Right);
                Dictionary<string,object> chosenLayout=r.TryGetValue("best_layout",out v)?v as Dictionary<string,object>:null;var chosenPc=found.ContainsKey("pc")?found["pc"] as Dictionary<string,object>:null;
                if(!here){Button use=null;use=Press(side,"local.use",Role.Second,delegate {if(child!=null || switching!=null)return;use.IsEnabled=false;configsShown="";savedLocal=name;llama.IsChecked=false;managedSelected=false;provider.SelectedIndex=0;model.Text=name;HostLog("installed_chosen");
                    // The choice takes effect at once: it is saved, the old engine leaves the cards and the new one is loaded, and the person sees it happen.
                    Save(true);RetireWarmCore();ReadyModel(true);ShowSwitch(name,chosenLayout,chosenPc);});use.Margin=new Thickness(10,0,0,0);System.Windows.Automation.AutomationProperties.SetName(use,L("local.use")+" "+name);row.Children.Add(side);}
                var words=new StackPanel {VerticalAlignment=VerticalAlignment.Center};var title=Words(name,15,InkMain,here);title.FlowDirection=Tongues.Way;words.Children.Add(title);if(says.Count>0)words.Children.Add(Words(String.Join(" · ",says),14,here?Teal:InkSoft));
                Dictionary<string,object> layout=null;if(r.TryGetValue("best_layout",out v))layout=v as Dictionary<string,object>;
                if(layout!=null){var pcRow=found.ContainsKey("pc")?found["pc"] as Dictionary<string,object>:null;words.Children.Add(SetupLine(layout,r.TryGetValue("best_result",out v)?v as Dictionary<string,object>:null,pcRow));}
                row.Children.Add(words);installedList.Children.Add(new Border {Child=row,Background=Ink("Page"),BorderBrush=Ink(here?"Accent":"Line"),BorderThickness=new Thickness(here?2:1),CornerRadius=new CornerRadius(10),Padding=new Thickness(12,8,12,8),Margin=new Thickness(0,6,0,0)});
            }
            // A change that is being loaded stays in sight when the list is read again.
            if(switching!=null && switching.Parent==null)installedList.Children.Insert(Math.Min(1,installedList.Children.Count),switching);
        }catch(Exception ex){HostLog(ex.GetType().Name);wait.Text=L("local.unread");}
        finally{installedBusy=false;}
        if(installedAgain)ListInstalled();
    }
    // What choosing a model will start: the engine (a round sign of its own colour), small pictures of the cards and memory, where it runs and the settings it starts with.
    static readonly Dictionary<string,string> EngineColours=new Dictionary<string,string>{{"llama","#2F6FE0"},{"base","#2F6FE0"},{"ik","#1F8A9E"},{"strata","#7A3FD1"},{"kobold","#1E9E6A"},{"lmstudio","#D9822B"},{"ollama","#5F6B7A"},{"lemonade","#C9A400"},{"localmaxxer","#B0306A"}};
    FrameworkElement SetupLine(Dictionary<string,object> layout,Dictionary<string,object> result,Dictionary<string,object> pc){
        object v;string kind=layout.TryGetValue("engine",out v) && v!=null?Convert.ToString(v):"";if(kind=="")kind="base";string engineName=Configs.Motor(L,layout);
        var cards=new List<Dictionary<string,object>>();if(pc!=null && pc.TryGetValue("cards",out v) && v is System.Collections.IEnumerable)cards=((System.Collections.IEnumerable)v).OfType<Dictionary<string,object>>().ToList();
        Func<string,Dictionary<string,object>> card=id=>cards.FirstOrDefault(c=>c.TryGetValue("id",out v) && Convert.ToString(v)==id);
        Func<string,string> cardName=id=>{var c=card(id);return c==null?id:Configs.Card(Convert.ToString(c["name"]));};
        string colour;if(!EngineColours.TryGetValue(kind,out colour))colour="#5F6B7A";var brush=(SolidColorBrush)new BrushConverter().ConvertFromString(colour);
        var strip=new WrapPanel {Margin=new Thickness(0,6,0,0)};
        var dot=new Border {Width=20,Height=20,CornerRadius=new CornerRadius(10),Background=brush,VerticalAlignment=VerticalAlignment.Center,Child=new TextBlock {Text=engineName.Length>0?engineName.Substring(0,1).ToUpperInvariant():"?",Foreground=Brushes.White,FontWeight=FontWeights.Bold,FontSize=11,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center}};
        var sign=new StackPanel {Orientation=Orientation.Horizontal};sign.Children.Add(dot);sign.Children.Add(new TextBlock {Text=engineName,Margin=new Thickness(6,0,0,0),FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center,Foreground=Ink(InkMain)});
        var tag=new Border {CornerRadius=new CornerRadius(12),BorderBrush=brush,BorderThickness=new Thickness(1),Padding=new Thickness(3,2,10,2),Child=sign,VerticalAlignment=VerticalAlignment.Center};
        System.Windows.Automation.AutomationProperties.SetName(tag,String.Format(L("setup.engine_of"),engineName));strip.Children.Add(tag);
        var ids=(layout.TryGetValue("cards",out v) && v is System.Collections.IEnumerable && !(v is string)?((System.Collections.IEnumerable)v).Cast<object>().Select(x=>Convert.ToString(x)).Where(x=>x!="").ToList():new List<string>());
        double layers=layout.TryGetValue("layers",out v) && v!=null?Convert.ToDouble(v,CultureInfo.InvariantCulture):0,out_=layout.TryGetValue("experts_out",out v) && v!=null?Convert.ToDouble(v,CultureInfo.InvariantCulture):0;
        if(!Configs.Whole(kind) && kind!="ollama"){
            var devices=ids.Select(id=>{var c=card(id);string n=c==null?id:Convert.ToString(c["name"]);return new DeviceArt.Device {Id=id,Name=n,Vendor=c!=null && c.TryGetValue("vendor",out v)?Convert.ToString(v):"",Mb=c!=null && c.TryGetValue("total",out v)?Convert.ToDouble(v,CultureInfo.InvariantCulture):8192,Display=!System.Text.RegularExpressions.Regex.IsMatch(n,@"Tesla|Instinct|Data ?Center|\b[AHLB]\d{2,3}\b",System.Text.RegularExpressions.RegexOptions.IgnoreCase)};});
            strip.Children.Add(new Viewbox {Height=30,Stretch=Stretch.Uniform,Margin=new Thickness(10,0,0,0),VerticalAlignment=VerticalAlignment.Center,Child=DeviceArt.Picture(devices,ids.Count==0 || layers>0 && layers<999 || out_>0,ids.Count==0,L)});
        }
        strip.Children.Add(new TextBlock {Text=Configs.Place(L,layout,result,cardName),Margin=new Thickness(10,0,0,0),VerticalAlignment=VerticalAlignment.Center,TextWrapping=TextWrapping.Wrap,Foreground=Ink(InkSoft),FontSize=14});
        var box=new StackPanel();box.Children.Add(strip);
        string extras=Configs.Extras(L,layout,cardName);if(!String.IsNullOrEmpty(extras))box.Children.Add(Words(String.Format(L("local.starts_with"),extras),13,InkSoft));
        return box;
    }
    // A calm moving bar while something is prepared, so a person sees that Yak works and waits.
    static FrameworkElement Busy(){var bar=new ProgressBar {IsIndeterminate=true,Height=6,Margin=new Thickness(0,8,0,4),Foreground=new SolidColorBrush(Color.FromRgb(0xFF,0x00,0x80)),BorderThickness=new Thickness(0)};System.Windows.Automation.AutomationProperties.SetName(bar,L("task.wait"));return bar;}
    // ---- changing the model: the old engine leaves the cards, the new one comes, shown step by step ----
    Border switching;DispatcherTimer switchTimer;
    void ShowSwitch(string name,Dictionary<string,object> layout,Dictionary<string,object> pc){
        var box=new StackPanel();box.Children.Add(Words(String.Format(L("local.switching"),name),16,InkMain,true));
        if(layout!=null)box.Children.Add(SetupLine(layout,null,pc));else box.Children.Add(Words(L("local.switch_unmeasured"),14,InkSoft));
        var step=Words(L("local.switch_leaving"),14,InkSoft);box.Children.Add(step);var bar=(ProgressBar)Busy();box.Children.Add(bar);
        switching=new Border {Child=box,Background=Ink("Chosen"),BorderBrush=Ink("Accent"),BorderThickness=new Thickness(2),CornerRadius=new CornerRadius(12),Padding=new Thickness(14,10,14,10),Margin=new Thickness(0,6,0,6)};
        System.Windows.Automation.AutomationProperties.SetLiveSetting(step,System.Windows.Automation.AutomationLiveSetting.Polite);
        installedList.Children.Insert(Math.Min(1,installedList.Children.Count),switching);switching.BringIntoView();
        var home=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"HeyYak");var began=DateTime.UtcNow;
        if(switchTimer!=null)switchTimer.Stop();switchTimer=new DispatcherTimer {Interval=TimeSpan.FromSeconds(1)};
        switchTimer.Tick+=delegate {
            int seconds=(int)(DateTime.UtcNow-began).TotalSeconds;bool done=false,failed=false;string line="",why="",kind="";
            // The engine writes the outcome of this change when it is known: ready, or not, and why.
            try{
                var outcome=new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<Dictionary<string,object>>(File.ReadAllText(Path.Combine(home,"engine-ready.json")));object v;
                double at=outcome.TryGetValue("began",out v)?Convert.ToDouble(v,CultureInfo.InvariantCulture):0;
                if(Convert.ToString(outcome["model"])==name && at>=(began-new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc)).TotalSeconds-5){
                    if(Object.Equals(outcome["ok"],true))done=true;else failed=true;
                    why=outcome.TryGetValue("why",out v)?Convert.ToString(v):"";kind=outcome.TryGetValue("kind",out v)?Convert.ToString(v):"";
                }
            }catch(Exception){}
            try{using(var stream=new FileStream(Path.Combine(home,"Logs","Private","LocalAI","engine.log"),FileMode.Open,FileAccess.Read,FileShare.ReadWrite)){var back=Math.Min(stream.Length,4096);stream.Seek(-back,SeekOrigin.End);var tail=new StreamReader(stream).ReadToEnd().Split('\n').Select(x=>x.Trim()).Where(x=>x.Length>0 && x.Length<160).LastOrDefault();line=tail ?? "";}}catch(Exception){}
            if(done || failed || seconds>600){
                switchTimer.Stop();step.Text=done?L(kind=="ollama"?"local.switch_ready_ollama":"local.switch_ready"):why=="not_in_ollama"?L("local.switch_no_setup"):L("local.switch_failed");
                // The bar stops: full and green when the model is ready, empty and red when it did not start.
                bar.IsIndeterminate=false;bar.Value=done?bar.Maximum:0;bar.Foreground=new SolidColorBrush(done?Color.FromRgb(0x1E,0x9E,0x6A):Color.FromRgb(0xC6,0x28,0x28));step.Foreground=Ink(done?InkMain:Red);step.FontWeight=FontWeights.SemiBold;
                var finished=switching;switching=null;var later=new DispatcherTimer {Interval=TimeSpan.FromSeconds(done?2:6)};later.Tick+=delegate {later.Stop();installedList.Children.Remove(finished);ListInstalled();};later.Start();return;
            }
            step.Text=String.Format(L(seconds<4?"local.switch_leaving":"local.switch_loading"),seconds)+(line!="" && seconds>=4 && layout!=null?"\n"+line:"");
        };
        switchTimer.Start();
    }
    async void FillConfigs(){
        string name=configsShown.Length>0?configsShown:model.Text.Trim();if(configsBusy)return;
        if(provider.SelectedIndex!=0 && configsShown.Length==0 || !System.Text.RegularExpressions.Regex.IsMatch(name,@"^[A-Za-z0-9_.:/-]{1,180}$")){if(name.Length==0 && byHandPart!=null)byHandPart.IsExpanded=true;configsBody.Children.Clear();configsBody.Children.Add(Words(L(provider.SelectedIndex==0?"configs.no_model":"configs.local_only"),15,InkSoft));return;}
        configsBusy=true;configsBody.Children.Clear();configsBody.Children.Add(Words(L("configs.looking"),15,InkSoft));configsBody.Children.Add(Busy());
        try{ShowConfigs(await ModelTool("--tries \""+name+"\"","tries"),name);}catch(Exception ex){HostLog(ex.GetType().Name);configsBody.Children.Clear();configsBody.Children.Add(Words(L("configs.unread"),15,Red));}
        finally{configsBusy=false;}
    }
    void ShowConfigs(Dictionary<string,object> found,string name){
        Func<object,List<Dictionary<string,object>>> many=v=>v is System.Collections.IEnumerable?((System.Collections.IEnumerable)v).OfType<Dictionary<string,object>>().ToList():new List<Dictionary<string,object>>();
        Func<Dictionary<string,object>,string,double> number=(r,k)=>{object v;return r.TryGetValue(k,out v) && v!=null?Convert.ToDouble(v,System.Globalization.CultureInfo.InvariantCulture):0;};
        Func<Dictionary<string,object>,string,bool> yes=(r,k)=>{object v;return r.TryGetValue(k,out v) && Object.Equals(v,true);};
        var cards=many(found["cards"]).ToDictionary(c=>Convert.ToString(c["id"]),c=>Configs.Card(Convert.ToString(c["name"])));var rows=many(found["rows"]).ToList();
        object known;if(found.TryGetValue("models",out known) && known is System.Collections.IEnumerable)configsTried=((System.Collections.IEnumerable)known).Cast<object>().Select(Convert.ToString).ToList();
        configsFor=name;configsFilling=true;configsBody.Children.Clear();configsModel.Items.Clear();configsBody.Children.Add(Words(L("configs.title"),17,InkMain,true));
        // The list holds only models whose settings were measured. A model without any is named, with the way to measure it, and the list of the others follows below it.
        foreach(var m in configsTried)configsModel.Items.Add(new ComboBoxItem {Content=m,Tag=m,IsSelected=m==name});
        if(rows.Count==0){
            var named=Words(name,16,InkMain,true);named.FlowDirection=Tongues.Way;configsBody.Children.Add(named);
            configsBody.Children.Add(Words(L("configs.none_yet"),15,InkSoft));
            var go=new WrapPanel {Margin=new Thickness(0,8,0,12)};Press(go,"configs.measure",Role.Primary,delegate {OpenStudio("");});configsBody.Children.Add(go);
            if(configsTried.Count>0){configsBody.Children.Add(Words(L("configs.others"),14,InkSoft));configsModel.Margin=new Thickness(0,4,0,10);System.Windows.Automation.AutomationProperties.SetName(configsModel,L("configs.others"));configsBody.Children.Add(configsModel);}
            configsFilling=false;return;
        }
        configsBody.Children.Add(Words(L("configs.which"),14,InkSoft));configsModel.Margin=new Thickness(0,4,0,10);System.Windows.Automation.AutomationProperties.SetName(configsModel,L("configs.which"));configsBody.Children.Add(configsModel);configsFilling=false;
        if(rows.Count==0){configsBody.Children.Add(Words(L("configs.none"),15,InkSoft));return;}
        configsBody.Children.Add(Words(L("configs.pick_help"),14,InkSoft));int place=0;
        // Rows of the same way stand together, the quickest way first. Folded, only the best of each way and the one in use are shown.
        Func<Dictionary<string,object>,string> wayOf=r=>{object w;return r.TryGetValue("way",out w) && w!=null?Convert.ToString(w):"";};
        Func<Dictionary<string,object>,string,string> field=(r,k)=>r.ContainsKey(k)?Convert.ToString(r[k]):"";
        var motorsSeen=new HashSet<string>();
        rows=rows.GroupBy(r=>field(r,"arm")).SelectMany(g=>g).ToList();var headed=new HashSet<string>();int ways=rows.Select(r=>field(r,"arm")).Distinct().Count();
        foreach(var r in rows){
            bool now=yes(r,"star"),own=yes(r,"own");place++;string way=wayOf(r);string arm=field(r,"arm");bool first=!headed.Contains(arm);if(!configsAll && !first && !now)continue;
            var layout=(Dictionary<string,object>)r["layout"];string id=Convert.ToString(r["id"]);Func<string,string> card=c=>cards.ContainsKey(c)?cards[c]:c;object deep;
            if(first){headed.Add(arm);var title=Words(field(r,"build")+" · "+Configs.WayName(L,way,card),14,InkSoft,true);title.Margin=new Thickness(0,12,0,0);configsBody.Children.Add(title);
                var controls=new WrapPanel();string groupId="arm:"+field(r,"arm_id"),engineId="engine:"+field(r,"engine_id");
                Press(controls,"configs.delete_arm",Role.Soft,delegate {DropConfigs(name,groupId);});
                if(motorsSeen.Add(engineId))Press(controls,"configs.delete_engine",Role.Soft,delegate {DropConfigs(name,engineId);});
                configsBody.Children.Add(controls);
            }
            string right=r.TryGetValue("quality",out deep) && deep!=null?String.Format(L("configs.right_ten"),deep):String.Format(L("configs.right"),number(r,"right"));
            if(!yes(r,"ok"))right=L("layout.why_"+(field(r,"why")==""?"failed":field(r,"why")));
            string motor=String.Format(L("configs.motor"),Configs.Motor(L,layout));
            string head=String.Format(L("configs.row"),place,motor,right);
            string wait=number(r,"first_word")>0?String.Format(L("unit.seconds"),number(r,"first_word").ToString("0.0")):L("configs.no_time");
            if(yes(r,"estimated"))wait=String.Format(L("say.estimate"),wait);
            var words=new StackPanel();words.Children.Add(Words(head,16,InkMain,true));
            string tag=own?L("configs.own"):now?L("configs.in_use"):"";if(place==1 && yes(r,"ok"))tag=tag.Length==0?L("configs.best"):L("configs.best")+" · "+tag;if(tag.Length>0)words.Children.Add(Words(tag,14,Teal,true));
            words.Children.Add(Words(String.Format(L("say.rates"),number(r,"reading").ToString("#,0.#"),number(r,"writing").ToString("#,0.#"),wait),14,InkSoft));
            words.Children.Add(Words(String.Join(" · ",new[]{Configs.Place(L,layout,r,card),Configs.Extras(L,layout,card)}.Where(x=>x.Length>0)),13,InkSoft));
            var line=new DockPanel();
            if(!own && yes(r,"ok")){var side=new WrapPanel {VerticalAlignment=VerticalAlignment.Center};DockPanel.SetDock(side,Dock.Right);var take=Press(side,"configs.take",Role.Second,delegate {ChooseConfig(name,id);});take.Margin=new Thickness(10,0,0,0);System.Windows.Automation.AutomationProperties.SetName(take,L("configs.take")+": "+head+", "+motor);line.Children.Add(side);}
            {var drop=new WrapPanel {VerticalAlignment=VerticalAlignment.Center};DockPanel.SetDock(drop,Dock.Right);var bin=Press(drop,"configs.delete",Role.Soft,delegate {DropConfigs(name,id);});bin.Margin=new Thickness(8,0,0,0);System.Windows.Automation.AutomationProperties.SetName(bin,L("configs.delete")+" "+place);line.Children.Add(drop);}
            line.Children.Add(words);configsBody.Children.Add(new Border {Child=line,Background=Ink("Page"),BorderBrush=Ink(now?"Accent":"Line"),BorderThickness=new Thickness(now?2:1),CornerRadius=new CornerRadius(10),Padding=new Thickness(12,8,12,8),Margin=new Thickness(0,8,0,0)});
        }
        {var wipe=new WrapPanel {Margin=new Thickness(0,8,0,0)};Press(wipe,"configs.delete_all",Role.Danger,delegate {DropConfigs(name,"");});configsBody.Children.Add(wipe);}
        if(!configsAll && rows.Count>ways){var more=new WrapPanel {Margin=new Thickness(0,8,0,0)};var all=Press(more,"configs.all",Role.Second,delegate {configsAll=true;ShowConfigs(found,name);});var word=all.Content as TextBlock;string count=String.Format(L("configs.all"),rows.Count);if(word!=null)word.Text=count;else all.Content=count;System.Windows.Automation.AutomationProperties.SetName(all,count);configsBody.Children.Add(more);}
    }
    // Measured configurations go away after a question: one, or all of the model. What is in use now goes on working.
    async void DropConfigs(string name,string id){
        if(configsBusy)return;
        if(AskBox.Show(settingsWindow??(Window)this,id.Contains(":")?String.Format(L("configs.delete_confirm"),L(id.StartsWith("arm:")?"configs.delete_arm":"configs.delete_engine"),name):String.Format(L(id.Length>0?"configs.delete_one":"configs.delete_all_ask"),name),L("configs.delete"),MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
        configsBusy=true;configsBody.IsEnabled=false;
        try{ShowConfigs(await ModelTool("--drop \""+name+"\" --name "+(id.Length>0?id:"all"),"tries"),name);}catch(Exception ex){HostLog(ex.GetType().Name);configsBody.Children.Add(Words(L("configs.unread"),15,Red));}
        finally{configsBusy=false;configsBody.IsEnabled=true;}
    }
    async void ChooseConfig(string name,string id){
        if(configsBusy)return;configsBusy=true;configsBody.IsEnabled=false;
        try{ShowConfigs(await ModelTool("--star \""+name+"\" --name "+id,"star"),name);}catch(Exception ex){HostLog(ex.GetType().Name);configsBody.Children.Add(Words(L("configs.not_starred"),15,Red));}
        finally{configsBusy=false;configsBody.IsEnabled=true;}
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
    readonly Border askPanel=new Border {Visibility=Visibility.Collapsed,Background=Ink("Page"),CornerRadius=new CornerRadius(22),Padding=new Thickness(22,20,22,14),Margin=new Thickness(0,6,0,10)};
    readonly TextBlock askText=Words("",24,InkMain,true),askWhere=Words("",16,InkMain),askCall=Words("",13,InkSoft);
    Button refuse,askMore;ScrollViewer askCode;
    void BuildAsk(){
        var inside=new StackPanel();askPanel.Child=inside;Say(askText);inside.Children.Add(askText);
        askWhere.Margin=new Thickness(0,8,0,0);inside.Children.Add(new ScrollViewer {Content=askWhere,MaxHeight=150,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Margin=new Thickness(0,0,0,18)});
        refuse=new ShownButton();refuse.Click+=delegate {Decline();};
        Dress(accept,Role.Primary);Dress(refuse,Role.Second);accept.Content=L("ask.yes");refuse.Content=L("ask.stop");refuse.Background=Ink(TealPale);refuse.BorderThickness=new Thickness(0);
        System.Windows.Automation.AutomationProperties.SetName(accept,L("ask.yes"));System.Windows.Automation.AutomationProperties.SetName(refuse,L("ask.stop"));
        accept.MinHeight=refuse.MinHeight=56;accept.FontSize=refuse.FontSize=17;accept.Margin=new Thickness(0);refuse.Margin=new Thickness(0,10,0,6);inside.Children.Add(accept);inside.Children.Add(refuse);
        // The exact call stays reachable for who wants to read it, but nobody has to read code to decide.
        askMore=Press(inside,"ask.show",Role.Quiet,delegate {AskDetails(askCode.Visibility!=Visibility.Visible);});askMore.HorizontalAlignment=HorizontalAlignment.Center;askMore.Margin=new Thickness(0);
        askCode=new ScrollViewer {Content=askCall,MaxHeight=140,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Margin=new Thickness(0,4,0,8)};inside.Children.Add(askCode);
    }
    void AskDetails(bool on){askCode.Visibility=on?Visibility.Visible:Visibility.Collapsed;((TextBlock)askMore.Content).Text=L(on?"ask.hide":"ask.show");System.Windows.Automation.AutomationProperties.SetName(askMore,L(on?"ask.hide":"ask.show"));if(on)feed.ScrollToEnd();}
    // A question comes as: what will happen, where or with which words, and after a fixed heading the exact call.
    static string[] AskParts(string message){
        string mark="\n\n"+L("review.details")+"\n",text=message.Replace("\r\n","\n");int at=text.IndexOf(mark,StringComparison.Ordinal);
        string head=at<0?text:text.Substring(0,at),code=at<0?"":text.Substring(at+mark.Length);var lines=head.Split(new[]{'\n'},2);
        return new[]{lines[0],lines.Length>1?lines[1]:"",code};
    }
    void ShowAsk(string message){
        var part=AskParts(message);askText.Text=DisplayMessage(part[0]);askWhere.Text=DisplayMessage(part[1]);askWhere.Visibility=part[1].Length>0?Visibility.Visible:Visibility.Collapsed;askCall.Text=part[2];
        askMore.Visibility=part[2].Length>0?Visibility.Visible:Visibility.Collapsed;AskDetails(false);
        if(toolPage.Visibility==Visibility.Visible)ShowTools(false);if(sheetName.Length>0)CloseSheet();
        Dispatcher.BeginInvoke(new Action(delegate {feed.ScrollToEnd();}),DispatcherPriority.Background);
    }
    /// <summary>No means that this action is not done, in no other way either. The task ends and nothing was sent.</summary>
    void Decline(){
        if(child==null || mood!=Mood.Ask || pending==null)return;
        pending=null;HostLog("declined");StopWithReason(Mood.Halt,L("ask.declined"));
    }

    // ---- listening ----
    readonly StackPanel listening=new StackPanel {Visibility=Visibility.Collapsed,Margin=new Thickness(22,6,22,0)};
    readonly ProgressBar heardLevel=new ProgressBar {Minimum=0,Maximum=1,Height=12,BorderThickness=new Thickness(0),Background=Ink(TealPale),Foreground=Ink(Teal)};
    readonly TextBlock heardTime=Words("",16,Teal,true);
    readonly DispatcherTimer listenClock=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(500)};
    DateTime listenStart;bool finishSpeaking;
    void BuildListening(){
        listening.Children.Add(Portrait(listenYak,170,Mood.Listen,true));
        var title=Words(L("ui.listening"),26,InkMain,true);title.HorizontalAlignment=HorizontalAlignment.Center;title.Margin=new Thickness(0,10,0,0);Say(title);listening.Children.Add(title);
        var hint=Words(L("listen.hint"),15,InkSoft);hint.Margin=new Thickness(0,4,0,18);hint.TextAlignment=TextAlignment.Center;listening.Children.Add(hint);
        var inside=new StackPanel();inside.Children.Add(heardLevel);heardTime.Margin=new Thickness(0,14,0,0);heardTime.HorizontalAlignment=HorizontalAlignment.Center;inside.Children.Add(heardTime);
        heardLevel.SetBinding(System.Windows.Controls.Primitives.RangeBase.ValueProperty,new Binding("Value"){Source=microphoneLevel});
        listening.Children.Add(new Border {Background=Ink("Page"),CornerRadius=new CornerRadius(18),Padding=new Thickness(20,20,20,14),Margin=new Thickness(0,0,0,14),Child=inside});
        var finish=Press(listening,"listen.finish",Role.Primary,delegate {finishSpeaking=true;});finish.MinHeight=56;finish.FontSize=17;finish.Margin=new Thickness(0);
        listenClock.Tick+=delegate {var past=DateTime.UtcNow-listenStart;heardTime.Text=String.Format(L("listen.time"),((int)past.TotalMinutes).ToString("00"),past.Seconds.ToString("00"));};
        pages.Children.Add(listening);
    }
    void RefreshListening(){
        bool on=microphoneCancel!=null && (mood==Mood.Listen || child!=null && shortcutRecording);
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
