// User-facing text must use translation keys only, including English. Edit language resources first.
using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

sealed partial class Yak {
    readonly Stopwatch motionTime=Stopwatch.StartNew();
    readonly RotateTransform lean=new RotateTransform();
    readonly TranslateTransform lift=new TranslateTransform();
    readonly TranslateTransform stroll=new TranslateTransform();
    long frameChangedAt;
    readonly Canvas desk=new Canvas {Width=136,Height=40,VerticalAlignment=VerticalAlignment.Bottom,
        IsHitTestVisible=false,Visibility=Visibility.Collapsed};
    readonly Rectangle[] caps=new Rectangle[18];
    readonly Ellipse[] beats=new Ellipse[3];
    readonly Brush shell=Ink("#173B40"), ivory=Ink("#FFF0D0"), amber=Ink("#FFB353"), fur=Ink("#C87636");
    Rectangle leftPaw,rightPaw,pointer;
    Ellipse shadow;
    bool trackPointer;
    long keyAt=-1000,clickAt=-1000,syllableAt=-1000;
    int stroke;
    double gazeX,gazeY;
    static void Place(UIElement item,double x,double y){
        Canvas.SetLeft(item,x); Canvas.SetTop(item,y);
    }
    Rectangle Part(double x,double y,double w,double h,double radius,Brush fill){
        var shape=new Rectangle {Width=w,Height=h,RadiusX=radius,RadiusY=radius,Fill=fill};
        Place(shape,x,y);desk.Children.Add(shape);return shape;
    }
    Grid Stage(){
        var stage=new Grid {Width=160,Height=176,RenderTransform=stroll};
        var group=new TransformGroup();
        group.Children.Add(breath);group.Children.Add(lean);group.Children.Add(lift);
        pet.RenderTransform=group;
        petPrevious.RenderTransform=group;
        petPrevious.RenderTransformOrigin=pet.RenderTransformOrigin;
        shadow=new Ellipse {Width=88,Height=10,Fill=Brushes.Black,Opacity=.19,
            VerticalAlignment=VerticalAlignment.Bottom,Margin=new Thickness(0,0,0,6),IsHitTestVisible=false};
        stage.Children.Add(shadow);BuildRig();
        rig.RenderTransformOrigin=new Point(.5,1);rig.RenderTransform=group;
        rig.Visibility=Visibility.Collapsed;stage.Children.Add(rig);stage.Children.Add(petPrevious);stage.Children.Add(pet);
        stage.LayoutTransform=zoom;
        var accents=new Canvas {IsHitTestVisible=false};
        for(int i=0;i<3;i++){
            beats[i]=new Ellipse {Width=8,Height=8,Fill=amber,Stroke=shell,StrokeThickness=1.5};
            accents.Children.Add(beats[i]);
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
        pet.MouseEnter+=delegate {Wake();};
        pet.MouseLeave+=delegate {Wake();};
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
    void Draw(){
        clock.Stop();
        if(!IsVisible)return;
        long now=motionTime.ElapsedMilliseconds,ms=elapsed.ElapsedMilliseconds;
        bool reduced=quiet.IsChecked==true || !SystemParameters.ClientAreaAnimation;
        bool terminal=mood==Mood.Happy || mood==Mood.Sigh || mood==Mood.Halt;
        if(terminal && ms>=2100){
            mood=Mood.Rest;elapsed.Restart();ms=0;terminal=false;
        }
        bool rest=mood==Mood.Rest;
        bool asleep=rest && ms>=60000 && !pet.IsMouseOver;
        bool working=trackPointer && child!=null && !reduced;
        desk.Visibility=working && classic.IsChecked==true?Visibility.Visible:Visibility.Collapsed;
        if(working && classic.IsChecked==true)PlayDesk(now);
        int[] seq=poses[(int)mood];
        int interval=mood==Mood.Work?145:mood==Mood.Listen?190:300;
        int index=seq[reduced?0:(int)(ms/interval%seq.Length)];
        double angle=0,rise=0,wave=0;
        if(!reduced){
            wave=Math.Sin(now*(asleep ? 0.0015 : 0.0025));
            if(rest){
                long cycle=ms%27300;
                if(asleep)index=16;
                else if(pet.IsMouseOver){index=5;angle=-5;rise=2;}
                else if(cycle>=21100 && cycle<23000){
                    index=cycle<21400?1:cycle<22600?2:3;
                    angle=4*Math.Sin(Math.PI*(cycle-21100)/1900);
                }else if(cycle%5100>=4900 || (cycle>=5300 && cycle<5460))index=1;
            }else if(speakingNow){
                double beat=Math.Max(0,1-(now-syllableAt)/165.0);
                index=beat>.65?6:beat>.2?5:4;
                rise=beat*2.4;angle=2*Math.Sin(ms*.004);
            }else if(mood==Mood.Happy){
                rise=10*Math.Max(0,Math.Sin(ms*.011))*Math.Exp(-ms/550.0);
                if(ms>1700)index=0;
            }else if(mood==Mood.Think)angle=-3+2*Math.Sin(ms*.003);
            else if(mood==Mood.Listen)angle=4+1.5*wave;
            else if(mood==Mood.Ask)rise=2+2*wave;
            else if(mood==Mood.Sigh)angle=4*Math.Sin(ms*.014)*Math.Exp(-ms/750.0);
            if(working){angle=6*gazeX;rise=11-3*gazeY;}
        }
        bool wandering=rest && !asleep && !reduced && !dragging && !pet.IsMouseOver;
        long wanderPhase=ms%24000;
        if(wandering && wanderPhase<6000){stroll.X=-42.0*wanderPhase/6000;index=new[]{0,2,0,3}[(int)(ms/700)%4];rise=2*Math.Abs(Math.Sin(ms*.008));angle=1.5*Math.Sin(ms*.008);}
        else if(wandering && wanderPhase<12000){stroll.X=-42;}
        else if(wandering && wanderPhase<18000){stroll.X=-42+42.0*(wanderPhase-12000)/6000;index=new[]{0,3,0,2}[(int)(ms/700)%4];rise=2*Math.Abs(Math.Sin(ms*.008));angle=1.5*Math.Sin(ms*.008);}
        else stroll.X=0;
        BitmapSource art=desktopYakFrames[0];
        if(asleep)art=desktopYakFrames[7];
        else if(rest)art=desktopYakFrames[index==2 || index==3?index:now%4700<500?1:0];
        else if(speakingNow || mood==Mood.Listen)art=desktopYakFrames[4];
        else if(mood==Mood.Work)art=desktopYakFrames[5];
        else if(mood==Mood.Think || mood==Mood.Ask)art=desktopYakFrames[5];
        else if(mood==Mood.Happy)art=desktopYakFrames[4];
        else if(mood==Mood.Sigh)art=desktopYakFrames[6];
        else if(mood==Mood.Halt)art=desktopYakFrames[7];
        var next=classic.IsChecked==true?frames[index]:art;
        if(pet.Source!=next){petPrevious.Source=pet.Source;pet.Source=next;frameChangedAt=now;}
        double fade=reduced || petPrevious.Source==null?1:Math.Min(1,(now-frameChangedAt)/260.0);
        pet.Opacity=fade;petPrevious.Opacity=1-fade;
        lean.Angle=angle;lift.Y=-rise;
        breath.ScaleY=1+.018*wave;breath.ScaleX=1-.006*wave;
        shadow.Opacity=working?0:.19-.008*rise;
        for(int i=0;i<beats.Length;i++){
            bool show=!reduced && (mood==Mood.Think || speakingNow || asleep);
            beats[i].Visibility=show?Visibility.Visible:Visibility.Collapsed;
            if(!show)continue;
            double phase=(now/1300.0+i/3.0)%1;
            beats[i].Opacity=.3+.7*Math.Sin(Math.PI*phase);
            Place(beats[i],9+i*11,asleep?32-27*phase:14-6*Math.Sin(phase*2*Math.PI));
        }
        UpdateBadge(asleep);
        if(reduced && !terminal)return;
        clock.Interval=TimeSpan.FromMilliseconds(reduced ? 2200 : (working || speakingNow || terminal) ? 33 : rest ? 90 : 60);
        clock.Start();
    }
}
