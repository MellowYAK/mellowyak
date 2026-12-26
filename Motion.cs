// User-facing text must use translation keys only, including English. Edit language resources first.
using System;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Forms=System.Windows.Forms;

sealed partial class Yak {
    readonly Stopwatch motionTime=Stopwatch.StartNew();
    readonly RotateTransform lean=new RotateTransform();
    readonly ScaleTransform facing=new ScaleTransform(1,1);
    readonly SkewTransform gazeTurn=new SkewTransform();
    readonly TranslateTransform lift=new TranslateTransform();
    readonly TranslateTransform stroll=new TranslateTransform();
    readonly Canvas gazeEyes=new Canvas {Width=160,Height=160,VerticalAlignment=VerticalAlignment.Bottom,Margin=new Thickness(0,0,0,-8),IsHitTestVisible=false};
    readonly Canvas wowMouth=new Canvas {Width=160,Height=160,VerticalAlignment=VerticalAlignment.Bottom,Margin=new Thickness(0,0,0,-8),IsHitTestVisible=false,Opacity=0};
    readonly TranslateTransform[] pupilShift={new TranslateTransform(),new TranslateTransform()};
    readonly ScaleTransform[] eyeBlink={new ScaleTransform(1,1),new ScaleTransform(1,1)};
    Window animationLab;
    Grid animationStage;
    ComboBox labPose;
    Slider labGaze,labGazeY;
    CheckBox labSleep,labMouth,labEyes;
    TextBlock labReadout;
    readonly CheckBox followCursor=Option("personality.follow"),turnHead=Option("personality.turn"),curiousFace=Option("personality.curious"),wakeOnClick=Option("personality.wake");
    readonly ComboBox sleepDelay=new ComboBox {Margin=new Thickness(4)};
    readonly ComboBox curiosityDelay=new ComboBox {Margin=new Thickness(4)};
    readonly ComboBox curiosityReturn=new ComboBox {Margin=new Thickness(4)};
    readonly Slider eyeSpeed=new Slider {Minimum=10,Maximum=100,Value=50,TickFrequency=10,IsSnapToTickEnabled=true,Margin=new Thickness(4)};
    readonly Slider bodySpeed=new Slider {Minimum=10,Maximum=100,Value=50,TickFrequency=10,IsSnapToTickEnabled=true,Margin=new Thickness(4)};
    readonly Slider idleEnergy=new Slider {Minimum=0,Maximum=100,Value=50,TickFrequency=10,IsSnapToTickEnabled=true,Margin=new Thickness(4)};
    string PersonalityPath {get{return System.IO.Path.Combine(home,"personality.txt");}}
    long SleepThreshold(){
        switch(sleepDelay.SelectedIndex){case 0:return Int64.MaxValue;case 2:return 120000;case 3:return 300000;case 4:return 600000;default:return 60000;}
    }
    long CuriosityThreshold(){return new long[]{500,1000,1500,2500}[Math.Max(0,Math.Min(3,curiosityDelay.SelectedIndex))];}
    long CuriosityReturn(){return new long[]{0,500,1000,1500}[Math.Max(0,Math.Min(3,curiosityReturn.SelectedIndex))];}
    void PersonalitySettings(){
        followCursor.IsChecked=turnHead.IsChecked=curiousFace.IsChecked=wakeOnClick.IsChecked=true;
        sleepDelay.ItemsSource=new[]{L("personality.never"),L("personality.one"),L("personality.two"),L("personality.five"),L("personality.ten")};sleepDelay.SelectedIndex=1;
        curiosityDelay.ItemsSource=new[]{L("personality.seconds_half"),L("personality.seconds_one"),L("personality.seconds_one_half"),L("personality.seconds_two_half")};curiosityDelay.SelectedIndex=1;
        curiosityReturn.ItemsSource=new[]{L("personality.immediate"),L("personality.seconds_half"),L("personality.seconds_one"),L("personality.seconds_one_half")};curiosityReturn.SelectedIndex=1;
        try {var lines=File.ReadAllLines(PersonalityPath);int n;
            if(lines.Length>=6){followCursor.IsChecked=lines[0]=="True";turnHead.IsChecked=lines[1]=="True";curiousFace.IsChecked=lines[2]=="True";wakeOnClick.IsChecked=lines[3]=="True";
                if(Int32.TryParse(lines[4],out n))sleepDelay.SelectedIndex=Math.Max(0,Math.Min(4,n));
                if(Int32.TryParse(lines[5],out n))idleEnergy.Value=Math.Max(0,Math.Min(100,n));}
            if(lines.Length>=8){if(Int32.TryParse(lines[6],out n))curiosityDelay.SelectedIndex=Math.Max(0,Math.Min(3,n));if(Int32.TryParse(lines[7],out n))curiosityReturn.SelectedIndex=Math.Max(0,Math.Min(3,n));}
            if(lines.Length>=10){if(Int32.TryParse(lines[8],out n))eyeSpeed.Value=Math.Max(10,Math.Min(100,n));if(Int32.TryParse(lines[9],out n))bodySpeed.Value=Math.Max(10,Math.Min(100,n));}
        }catch(IOException){}catch(UnauthorizedAccessException){}
        settings.Children.Add(followCursor);settings.Children.Add(turnHead);settings.Children.Add(curiousFace);settings.Children.Add(wakeOnClick);
        settings.Children.Add(new TextBlock {Text=L("personality.sleep"),Margin=new Thickness(5)});settings.Children.Add(sleepDelay);
        settings.Children.Add(new TextBlock {Text=L("personality.curious_delay"),Margin=new Thickness(5)});settings.Children.Add(curiosityDelay);
        settings.Children.Add(new TextBlock {Text=L("personality.curious_return"),Margin=new Thickness(5)});settings.Children.Add(curiosityReturn);
        settings.Children.Add(new TextBlock {Text=L("personality.eye_speed"),Margin=new Thickness(5)});settings.Children.Add(eyeSpeed);
        settings.Children.Add(new TextBlock {Text=L("personality.body_speed"),Margin=new Thickness(5)});settings.Children.Add(bodySpeed);
        settings.Children.Add(new TextBlock {Text=L("personality.energy"),Margin=new Thickness(5)});settings.Children.Add(idleEnergy);
        Add(settings,L("animation.lab"),OpenAnimationLab);
    }
    void OpenAnimationLab(){
        if(animationLab!=null){animationLab.Activate();return;}
        var win=new Window {Title=L("animation.lab"),Owner=this,Width=450,Height=690,WindowStartupLocation=WindowStartupLocation.CenterScreen,Background=Ink("Page")};
        animationLab=win;
        var body=new StackPanel {Margin=new Thickness(16)};win.Content=body;
        body.Children.Add(new TextBlock {Text=L("animation.help"),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,12)});
        var preview=new Border {Width=240,Height=220,Background=Brushes.White,BorderBrush=Ink("#D5E2E8"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(10),HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,0,0,12)};
        preview.Child=new Rectangle {Fill=new VisualBrush(animationStage){Stretch=Stretch.Uniform}};
        body.Children.Add(preview);
        labPose=new ComboBox {ItemsSource=new[]{L("animation.live"),L("animation.rest"),L("animation.listen"),L("animation.think"),L("animation.work"),L("animation.ask"),L("animation.happy"),L("animation.sigh"),L("animation.halt")},SelectedIndex=0,Margin=new Thickness(0,0,0,10)};
        body.Children.Add(labPose);
        body.Children.Add(new TextBlock {Text=L("animation.gaze")});
        labGaze=new Slider {Minimum=-1,Maximum=1,Value=0,TickFrequency=.25,IsEnabled=false,Margin=new Thickness(0,0,0,6)};body.Children.Add(labGaze);
        body.Children.Add(new TextBlock {Text=L("animation.gaze_vertical")});
        labGazeY=new Slider {Minimum=-1,Maximum=1,Value=0,TickFrequency=.25,IsEnabled=false,Margin=new Thickness(0,0,0,10)};body.Children.Add(labGazeY);
        labEyes=Option("animation.eyes");labEyes.IsChecked=true;body.Children.Add(labEyes);
        labMouth=Option("animation.mouth");body.Children.Add(labMouth);
        labSleep=Option("animation.sleep");body.Children.Add(labSleep);
        labReadout=new TextBlock {TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4,12,4,0)};body.Children.Add(labReadout);
        labPose.SelectionChanged+=delegate {labGaze.IsEnabled=labGazeY.IsEnabled=labPose.SelectedIndex>0;Draw();};labGaze.ValueChanged+=delegate {Draw();};labGazeY.ValueChanged+=delegate {Draw();};
        labEyes.Click+=delegate {Draw();};labMouth.Click+=delegate {Draw();};labSleep.Click+=delegate {Draw();};
        win.Closed+=delegate {animationLab=null;labPose=null;labGaze=labGazeY=null;labSleep=null;labMouth=null;labEyes=null;labReadout=null;Draw();};
        win.Show();Draw();
    }
    void SavePersonality(){
        File.WriteAllLines(PersonalityPath,new[]{followCursor.IsChecked.ToString(),turnHead.IsChecked.ToString(),curiousFace.IsChecked.ToString(),wakeOnClick.IsChecked.ToString(),sleepDelay.SelectedIndex.ToString(),((int)idleEnergy.Value).ToString(),curiosityDelay.SelectedIndex.ToString(),curiosityReturn.SelectedIndex.ToString(),((int)eyeSpeed.Value).ToString(),((int)bodySpeed.Value).ToString()});
    }
    readonly Canvas desk=new Canvas {Width=136,Height=40,VerticalAlignment=VerticalAlignment.Bottom,
        IsHitTestVisible=false,Visibility=Visibility.Collapsed};
    readonly Rectangle[] caps=new Rectangle[18];
    readonly Ellipse[] beats=new Ellipse[3];
    readonly System.Windows.Shapes.Path[] listeningWaves=new System.Windows.Shapes.Path[3];
    readonly Brush shell=Ink("#173B40"), ivory=Ink("#FFF0D0"), amber=Ink("#FFB353"), fur=Ink("#C87636");
    Rectangle leftPaw,rightPaw,pointer;
    Ellipse shadow;
    bool trackPointer;
    long keyAt=-1000,clickAt=-1000,syllableAt=-1000;
    int stroke;
    double gazeX,gazeY,bodyGazeX,gazeSeen,bodySeen;
    int facingSide=1;
    int lastPointerX=int.MinValue,lastPointerY=int.MinValue;
    long pointerMotionAt=-10000;
    long continuousMotionAt=-1,curiousBlockedUntil=-1;
    bool curiousActive;
    void ResetCuriosity(long now){continuousMotionAt=-1;pointerMotionAt=-10000;curiousActive=false;curiousBlockedUntil=now+500;}
    void MarkActive(){if(mood==Mood.Rest)elapsed.Restart();ResetCuriosity(motionTime.ElapsedMilliseconds);Draw();}
    bool PointerOver(FrameworkElement element,System.Drawing.Point cursor){
        if(!element.IsVisible || !element.IsLoaded)return false;
        var p=element.PointFromScreen(new Point(cursor.X,cursor.Y));
        return p.X>=0 && p.Y>=0 && p.X<element.ActualWidth && p.Y<element.ActualHeight;
    }
    static void Place(UIElement item,double x,double y){
        Canvas.SetLeft(item,x); Canvas.SetTop(item,y);
    }
    Rectangle Part(double x,double y,double w,double h,double radius,Brush fill){
        var shape=new Rectangle {Width=w,Height=h,RadiusX=radius,RadiusY=radius,Fill=fill};
        Place(shape,x,y);desk.Children.Add(shape);return shape;
    }
    Grid Stage(){
        var stage=new Grid {Width=160,Height=176,RenderTransform=stroll};
        animationStage=stage;
        var group=new TransformGroup();
        group.Children.Add(breath);group.Children.Add(facing);group.Children.Add(gazeTurn);group.Children.Add(lean);group.Children.Add(lift);
        pet.RenderTransform=group;
        petFace.RenderTransform=group;
        petFace.RenderTransformOrigin=pet.RenderTransformOrigin;
        petEyes.RenderTransform=group;petEyes.RenderTransformOrigin=pet.RenderTransformOrigin;
        petMouth.RenderTransform=group;petMouth.RenderTransformOrigin=pet.RenderTransformOrigin;
        petFace.Clip=new EllipseGeometry(new Rect(39,35,82,70));
        petEyes.Source=desktopYakFrames[1];petEyes.Clip=new EllipseGeometry(new Rect(42,43,76,31));
        petMouth.Source=desktopYakFrames[4];petMouth.Clip=new EllipseGeometry(new Rect(54,69,52,32));
        var faceMask=new RadialGradientBrush {Center=new Point(.5,.44),RadiusX=.30,RadiusY=.31};
        faceMask.GradientStops.Add(new GradientStop(Colors.White,0));
        faceMask.GradientStops.Add(new GradientStop(Colors.White,.54));
        faceMask.GradientStops.Add(new GradientStop(Colors.Transparent,1));
        petFace.OpacityMask=faceMask;
        petEyes.OpacityMask=faceMask;petMouth.OpacityMask=faceMask;
        wowMouth.RenderTransform=group;wowMouth.RenderTransformOrigin=pet.RenderTransformOrigin;
        var mouthCover=new Ellipse {Width=20,Height=16,Fill=new RadialGradientBrush((Color)ColorConverter.ConvertFromString("#F7D1A5"),Colors.Transparent){RadiusX=.5,RadiusY=.5}};
        Place(mouthCover,78,62);wowMouth.Children.Add(mouthCover);
        var mouthShape=new Ellipse {Width=9,Height=12,Fill=Ink("#49241F"),Stroke=Ink("#9D593F"),StrokeThickness=.8};
        Place(mouthShape,84,66);wowMouth.Children.Add(mouthShape);
        var tongue=new Ellipse {Width=5,Height=3,Fill=Ink("#F77E78")};Place(tongue,86,74);wowMouth.Children.Add(tongue);
        gazeEyes.RenderTransform=group;gazeEyes.RenderTransformOrigin=pet.RenderTransformOrigin;
        for(int i=0;i<2;i++){
            double x=i==0?68:95;
            var cover=new Ellipse {Width=19,Height=21,Fill=new RadialGradientBrush((Color)ColorConverter.ConvertFromString("#F8D4AA"),Colors.Transparent){RadiusX=.5,RadiusY=.5}};
            Place(cover,x-3,46);gazeEyes.Children.Add(cover);
            var eye=new Canvas {Width=13,Height=16,Clip=new EllipseGeometry(new Rect(0,0,13,16)),RenderTransform=eyeBlink[i],RenderTransformOrigin=new Point(.5,.5)};
            eye.Children.Add(new Ellipse {Width=13,Height=16,Fill=Ink("#FFFDF6"),Stroke=Ink("#5C3827"),StrokeThickness=1.1});
            var iris=new Ellipse {Width=7,Height=9,Fill=Ink("#74401F"),Stroke=Ink("#2A1C19"),StrokeThickness=.8,RenderTransform=pupilShift[i]};
            Place(iris,3,3);eye.Children.Add(iris);
            var shine=new Ellipse {Width=2.1,Height=2.1,Fill=Brushes.White,RenderTransform=pupilShift[i]};Place(shine,4.5,4.5);eye.Children.Add(shine);
            Place(eye,x,49);gazeEyes.Children.Add(eye);
        }
        shadow=new Ellipse {Width=88,Height=10,Fill=Brushes.Black,Opacity=.19,
            VerticalAlignment=VerticalAlignment.Bottom,Margin=new Thickness(0,0,0,6),IsHitTestVisible=false};
        stage.Children.Add(shadow);BuildRig();
        rig.RenderTransformOrigin=new Point(.5,1);rig.RenderTransform=group;
        rig.Visibility=Visibility.Collapsed;stage.Children.Add(rig);stage.Children.Add(pet);stage.Children.Add(petFace);stage.Children.Add(gazeEyes);stage.Children.Add(petEyes);stage.Children.Add(petMouth);stage.Children.Add(wowMouth);
        stage.LayoutTransform=zoom;
        var accents=new Canvas {IsHitTestVisible=false};
        for(int i=0;i<3;i++){
            beats[i]=new Ellipse {Width=8,Height=8,Fill=Ink("Flag")};
            accents.Children.Add(beats[i]);
        }
        for(int i=0;i<listeningWaves.Length;i++){
            double x=25-i*6,span=8+i*4;
            var geometry=new PathGeometry();var figure=new PathFigure {StartPoint=new Point(x,73-span),IsClosed=false};
            figure.Segments.Add(new QuadraticBezierSegment(new Point(x-5-i*2,73),new Point(x,73+span),true));geometry.Figures.Add(figure);
            listeningWaves[i]=new System.Windows.Shapes.Path {Data=geometry,Stroke=Ink("Flag"),StrokeThickness=2.5,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,Visibility=Visibility.Collapsed};
            accents.Children.Add(listeningWaves[i]);
        }
        stage.Children.Add(accents);
        Part(4,8,128,31,13,shell);
        Part(8,9,120,25,11,Ink("#31716B"));
        Part(13,10,74,22,5,shell);
        for(int i=0;i<caps.Length;i++)caps[i]=Part(17+i%6*11,13+i/6*6,9,4,1.4,ivory);
        pointer=Part(99,12,15,21,7,ivory);
        leftPaw=Part(23,1,18,16,8,fur);
        rightPaw=Part(98,1,18,16,8,fur);
        leftPaw.Stroke=rightPaw.Stroke=shell;
        leftPaw.StrokeThickness=rightPaw.StrokeThickness=2;
        stage.Children.Add(desk);
        input.TextChanged+=delegate {if(input.IsKeyboardFocused){writingAt=motionTime.ElapsedMilliseconds;Wake();}};
        return stage;
    }
    void Wake(){
        if(mood!=Mood.Rest || child!=null || speakingNow)return;
        elapsed.Restart();Draw();
    }
    void MotionChanged(object sender,System.ComponentModel.PropertyChangedEventArgs e){
        if(e.PropertyName=="WorkArea")Dispatcher.BeginInvoke(new Action(Anchor));
        if(e.PropertyName=="ClientAreaAnimation")Dispatcher.BeginInvoke(new Action(Draw));
    }
    void EndTracking(){
        trackPointer=false;gazeX=gazeY=0;keyAt=clickAt=-1000;
        desk.Visibility=Visibility.Collapsed;
    }
    void PlayDesk(long now){
        var pos=System.Windows.Forms.Cursor.Position;
        var q=pet.PointFromScreen(new Point(pos.X,pos.Y));
        gazeX+=.23*(Math.Tanh((q.X-68)/340)-gazeX);
        gazeY+=.23*(Math.Tanh((q.Y-68)/260)-gazeY);
        bool typing=now-keyAt<190;
        double press=Math.Max(0,1-(now-keyAt)/155.0);
        double click=Math.Max(0,1-(now-clickAt)/175.0);
        int key=(stroke*7)%18;
        for(int i=0;i<caps.Length;i++)caps[i].Fill=typing && i==key?amber:ivory;
        double x=100+10*gazeX,y=12+4*gazeY;
        Place(pointer,x,y+2*click);pointer.Fill=click>0?amber:ivory;
        bool left=key%6<3;
        double px=12+11*(key%6),py=1+6*(key/6)+4*press;
        Place(leftPaw,typing && left?px:25,typing && left?py:1);
        Place(rightPaw,typing?(left?57:px):x-2,typing?(left?1:py):y-11+5*click);
    }
    // While Yak moves, every picture of the screen gets a new pose. While he only breathes, thirty in a second are enough.
    bool flowing;long drawnAt;TimeSpan frameAt;
    void Flow(bool on){
        if(on==flowing)return;flowing=on;
        if(on)CompositionTarget.Rendering+=NextFrame;else CompositionTarget.Rendering-=NextFrame;
    }
    void NextFrame(object sender,EventArgs args){
        var at=((RenderingEventArgs)args).RenderingTime;if(at==frameAt)return;frameAt=at;Draw();
    }
    void Draw(){
        clock.Stop();
        if(!IsVisible){Flow(false);return;}
        long now=motionTime.ElapsedMilliseconds,ms=elapsed.ElapsedMilliseconds;
        double steps=Math.Max(0,Math.Min(8,(now-drawnAt)/33.0));drawnAt=now;
        bool reduced=quiet.IsChecked==true || !SystemParameters.ClientAreaAnimation;
        bool terminal=mood==Mood.Happy || mood==Mood.Sigh || mood==Mood.Halt;
        if(terminal && ms>=2100){
            mood=Mood.Rest;elapsed.Restart();ms=0;terminal=false;
        }
        Mood shownMood=animationLab!=null && labPose!=null && labPose.SelectedIndex>0?(Mood)(labPose.SelectedIndex-1):mood;
        bool rest=shownMood==Mood.Rest;
        bool asleep=rest && ms>=SleepThreshold() || animationLab!=null && labSleep!=null && labSleep.IsChecked==true;
        bool working=trackPointer && child!=null && !reduced;
        desk.Visibility=working && classic.IsChecked==true?Visibility.Visible:Visibility.Collapsed;
        if(working && classic.IsChecked==true)PlayDesk(now);
        int[] seq=poses[(int)shownMood];
        int interval=shownMood==Mood.Work?145:shownMood==Mood.Listen?190:300;
        int index=seq[reduced?0:(int)(ms/interval%seq.Length)];
        double angle=0,rise=0,wave=0;
        if(!reduced){
            wave=Math.Sin(now*(asleep ? 0.0015 : 0.0025));
            if(rest){
                long cycle=ms%27300;
                if(asleep)index=16;
                else if(cycle>=21100 && cycle<23000){
                    index=cycle<21400?1:cycle<22600?2:3;
                    angle=4*Math.Sin(Math.PI*(cycle-21100)/1900);
                }else if(cycle%5100>=4900 || (cycle>=5300 && cycle<5460))index=1;
            }else if(speakingNow){
                double beat=Math.Max(0,1-(now-syllableAt)/165.0);
                index=beat>.65?6:beat>.2?5:4;
                rise=beat*2.4;angle=2*Math.Sin(ms*.004);
            }else if(shownMood==Mood.Happy){
                rise=10*Math.Max(0,Math.Sin(ms*.011))*Math.Exp(-ms/550.0);
                if(ms>1700)index=0;
            }else if(shownMood==Mood.Think)angle=-3+2*Math.Sin(ms*.003);
            else if(shownMood==Mood.Listen){double settle=Math.Min(1,ms/350.0);angle=settle*(1.5*Math.Sin(ms*.004));rise=settle*(.5+.5*Math.Sin(ms*.004));}
            else if(shownMood==Mood.Ask)rise=2+2*wave;
            else if(shownMood==Mood.Sigh)angle=4*Math.Sin(ms*.014)*Math.Exp(-ms/750.0);
            if(working){angle=6*gazeX;rise=11-3*gazeY;}
        }
        stroll.X=0;
        bool manualGaze=animationLab!=null && labPose!=null && labPose.SelectedIndex>0;
        var cursor=Forms.Cursor.Position;
        bool overControls=PointerOver(pet,cursor) || PointerOver(card,cursor) || settingsWindow!=null && PointerOver(settingsWindow,cursor);
        if(overControls && !manualGaze)ResetCuriosity(now);
        bool gazeEnabled=(followCursor.IsChecked==true || manualGaze) && classic.IsChecked!=true && !asleep && pet.IsLoaded;
        bool wondering=false;
        if(gazeEnabled){
            bool moved=lastPointerX!=int.MinValue && (cursor.X!=lastPointerX || cursor.Y!=lastPointerY);
            if(moved && now>=curiousBlockedUntil){
                if(!manualGaze && rest)elapsed.Restart();
                if(now-pointerMotionAt>Math.Max(260,CuriosityReturn()))continuousMotionAt=now;
                pointerMotionAt=now;
                if(continuousMotionAt>=0 && now-continuousMotionAt>=CuriosityThreshold())curiousActive=true;
            }
            lastPointerX=cursor.X;lastPointerY=cursor.Y;
            if(now-pointerMotionAt>Math.Max(260,CuriosityReturn())){curiousActive=false;continuousMotionAt=-1;}
            var center=pet.PointToScreen(new Point(80,70));
            double dx=cursor.X-center.X,dy=cursor.Y-center.Y;
            double targetX=Math.Max(-1,Math.Min(1,dx/220));
            double targetY=Math.Max(-1,Math.Min(1,dy/170));
            double eyeRate=eyeSpeed.Value/100.0,bodyRate=bodySpeed.Value/100.0;
            eyeRate=1-Math.Pow(1-Math.Min(.99,eyeRate),steps);bodyRate=1-Math.Pow(1-Math.Min(.99,bodyRate),steps);gazeX+=eyeRate*(targetX-gazeX);gazeY+=eyeRate*(targetY-gazeY);bodyGazeX+=bodyRate*(targetX-bodyGazeX);
            wondering=!overControls && curiousActive && curiousFace.IsChecked==true && rest;
        }else{double fade=Math.Pow(.82,steps);gazeX*=fade;gazeY*=fade;bodyGazeX*=fade;lastPointerX=lastPointerY=int.MinValue;ResetCuriosity(now);}
        if(manualGaze && !asleep){gazeX=labGaze.Value;gazeY=labGazeY.Value;bodyGazeX=gazeX;}
        if(bodyGazeX<-.25)facingSide=-1;
        else if(bodyGazeX>.25)facingSide=1;
        bool attending=rest || manualGaze;
        facing.ScaleX=gazeEnabled && attending && turnHead.IsChecked==true?facingSide:1;
        for(int i=0;i<pupilShift.Length;i++){pupilShift[i].X=2.6*gazeX*facing.ScaleX;pupilShift[i].Y=2.5*gazeY;}
        gazeEyes.Visibility=gazeEnabled && rest && (animationLab==null || labEyes.IsChecked==true)?Visibility.Visible:Visibility.Collapsed;
        if(gazeEnabled && turnHead.IsChecked==true && !reduced && attending)angle+=5*bodyGazeX;
        gazeTurn.AngleX=gazeEnabled && turnHead.IsChecked==true && !reduced && attending?-4*bodyGazeX:0;
        if(wondering && !reduced)rise+=1.5;
        int illustratedPose=asleep?7:shownMood==Mood.Happy?4:shownMood==Mood.Think || shownMood==Mood.Work || shownMood==Mood.Ask?5:shownMood==Mood.Sigh || shownMood==Mood.Halt?6:0;
        pet.Source=classic.IsChecked==true?frames[index]:shownMood==Mood.Listen && !speakingNow?desktopYakListening:desktopYakFrames[illustratedPose];
        double syllable=speakingNow?Math.Max(0,1-(now-syllableAt)/190.0):0;
        long blinkPhase=now%5300;
        double closure=blinkPhase<180?Math.Sin(Math.PI*blinkPhase/180.0):blinkPhase>=270 && blinkPhase<390 && now/5300%3==1?Math.Sin(Math.PI*(blinkPhase-270)/120.0):0;
        bool blink=rest && !asleep && closure>.5;
        bool illustrated=classic.IsChecked!=true && !asleep;
        for(int i=0;i<eyeBlink.Length;i++)eyeBlink[i].ScaleY=1-.94*closure;
        petEyes.Opacity=illustrated && blink && gazeEyes.Visibility!=Visibility.Visible?1:0;
        bool surprised=illustrated && rest && (!manualGaze && wondering || manualGaze && labMouth!=null && labMouth.IsChecked==true);
        petMouth.Opacity=0;
        wowMouth.Opacity=surprised?1:0;
        petFace.Opacity=0;
        petFace.Source=shownMood==Mood.Sigh?desktopYakFrames[6]:desktopYakFrames[5];
        lean.Angle=angle;lift.Y=-rise;
        if(labReadout!=null)labReadout.Text=String.Format(L("animation.readout"),shownMood,gazeX.ToString("F2"),gazeY.ToString("F2"),asleep,surprised);
        double energy=idleEnergy.Value/50.0;
        breath.ScaleY=1+.018*energy*wave;breath.ScaleX=1-.006*energy*wave;
        shadow.Opacity=working?0:.19-.008*rise;
        if(puppet!=null){foreach(var one in new UIElement[]{pet,petFace,petEyes,petMouth,wowMouth})one.Opacity=0;gazeEyes.Visibility=desk.Visibility=Visibility.Collapsed;shadow.Opacity=.3;MovePuppet(now,shownMood,asleep,wondering,gazeEnabled,syllable,closure,energy,reduced);}
        else pet.Opacity=1;
        for(int i=0;i<beats.Length;i++){
            bool show=!reduced && (mood==Mood.Think || speakingNow || asleep);
            beats[i].Visibility=show?Visibility.Visible:Visibility.Collapsed;
            if(!show)continue;
            double phase=(now/1300.0+i/3.0)%1;
            beats[i].Opacity=.3+.7*Math.Sin(Math.PI*phase);
            Place(beats[i],9+i*11,asleep?32-27*phase:14-6*Math.Sin(phase*2*Math.PI));
        }
        for(int i=0;i<listeningWaves.Length;i++){
            bool listening=shownMood==Mood.Listen && !speakingNow && classic.IsChecked!=true;
            listeningWaves[i].Visibility=listening?Visibility.Visible:Visibility.Collapsed;
            if(listening)listeningWaves[i].Opacity=reduced?.8:.3+.7*(.5+.5*Math.Sin(now*.006-i*1.05));
        }
        UpdateBadge(asleep);
        if(reduced && !terminal){Flow(false);return;}
        bool lively=puppet!=null && !reduced && !asleep && (doing.Length>0 || !rest || speakingNow || now<greetUntil || now-shownSince<900 || Math.Abs(gazeX-gazeSeen)+Math.Abs(bodyGazeX-bodySeen)>.002);gazeSeen=gazeX;bodySeen=bodyGazeX;
        Flow(lively);if(lively)return;
        clock.Interval=puppet!=null && !reduced?TimeSpan.FromMilliseconds(asleep?60:30):TimeSpan.FromMilliseconds(reduced ? 2200 : (working || speakingNow || terminal || gazeEnabled && rest) ? 33 : rest ? 90 : 60);
        clock.Start();
    }
}
