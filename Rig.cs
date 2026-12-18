// User-facing text must use translation keys only, including English. Edit language resources first.
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

sealed partial class Yak {
    readonly Canvas rig=new Canvas {Width=136,Height=152,IsHitTestVisible=false};
    readonly Canvas headLayer=new Canvas();
    readonly RotateTransform nod=new RotateTransform(0,68,91);
    readonly Ellipse[] pupils=new Ellipse[2], whites=new Ellipse[2], paws=new Ellipse[2];
    readonly Line[] lids=new Line[2], brows=new Line[2];
    readonly ScaleTransform jaw=new ScaleTransform(1,1,68,85);
    readonly Path smile=new Path();
    long writingAt=-5000;
    static Ellipse Oval(Canvas parent,Brush fill,double x,double y,double w,double h){
        var item=new Ellipse {Width=w,Height=h,Fill=fill};
        Place(item,x,y);parent.Children.Add(item);return item;
    }
    static Path Patch(Canvas parent,Brush fill,string data){
        var item=new Path {Data=Geometry.Parse(data),Fill=fill};
        parent.Children.Add(item);return item;
    }
    Line StrokeLine(double x,double y,double width){
        var line=new Line {X1=x,X2=x+width,Y1=y,Y2=y,Stroke=shell,StrokeThickness=3,
            StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round};
        headLayer.Children.Add(line);return line;
    }
    void BuildRig(){
        var cocoa=Ink("#633728");
        var mane=Ink("#914728");
        var fleece=Ink("#EA9149");
        var scarf=Ink("#17A89A");
        Oval(rig,cocoa,31,81,74,59);
        Oval(rig,fur,38,89,60,47);
        Oval(rig,ivory,50,102,36,31);
        for(int i=0;i<2;i++)Oval(rig,shell,37+39*i,128,23,13);
        Patch(rig,scarf,"M42,95 Q68,110 94,95 L94,106 Q68,120 42,106 Z M81,107 L94,105 100,125 87,122 Z");
        rig.Children.Add(headLayer);headLayer.RenderTransform=nod;
        for(int i=0;i<2;i++){
            Oval(headLayer,cocoa,5+94*i,47,32,21);
            Oval(headLayer,fleece,10+94*i,51,22,11);
        }
        Patch(headLayer,ivory,"M37,50 Q4,49 10,13 Q19,33 40,29 Z M99,50 Q132,49 126,13 Q117,33 96,29 Z");
        Oval(headLayer,cocoa,18,29,100,73);
        Oval(headLayer,mane,21,26,94,72);
        Oval(headLayer,fur,28,37,80,58);
        for(int i=0;i<2;i++){
            int x=39+34*i;
            whites[i]=Oval(headLayer,Brushes.White,x,49,24,25);
            pupils[i]=Oval(headLayer,shell,x+5,54,14,16);
            lids[i]=StrokeLine(x+4,62,16);
            brows[i]=StrokeLine(x+5,46,14);
        }
        Patch(headLayer,fleece,"M26,46 Q29,23 56,25 L51,16 68,22 Q85,11 94,25 Q109,29 110,46 L89,37 92,46 70,36 58,48 58,37 Z");
        Oval(headLayer,ivory,39,69,58,30);
        for(int i=0;i<2;i++)Oval(headLayer,cocoa,54+21*i,76,7,5);
        smile.Data=Geometry.Parse("M58,85 Q68,91 78,85 Q68,96 58,85 Z");
        smile.Fill=cocoa;smile.RenderTransform=jaw;headLayer.Children.Add(smile);
        for(int i=0;i<2;i++){
            paws[i]=Oval(rig,fur,0,0,19,21);
            paws[i].Stroke=cocoa;paws[i].StrokeThickness=2;
        }
    }
    void Pose(long now,long ms,bool reduced,bool asleep,bool working){
        bool layered=classic.IsChecked!=true;
        pet.Opacity=layered?0:1;
        rig.Visibility=layered?Visibility.Visible:Visibility.Collapsed;
        if(!layered)return;
        bool rest=mood==Mood.Rest,think=mood==Mood.Think && !working;
        bool writing=rest && now-writingAt<1800;
        double look=0,up=0,stretch=0,scratch=0;
        bool blink=asleep;
        if(!reduced){
            if(working){look=gazeX;up=now-keyAt<200?1:gazeY;}
            else if(writing){look=-.65;up=-1;}
            else if(think){look=-.8;up=-.75;scratch=.5+.5*Math.Sin(ms*.018);}
            else if(rest && !pet.IsMouseOver && !asleep){
                look=.85*Math.Sin(ms*.00085);
                stretch=Math.Max(0,Math.Sin(Math.PI*((ms%27300)-21100)/1900));
                if(ms%27300<21100 || ms%27300>23000)stretch=0;
            }
            blink=blink || now%4700<155 || now%14100>13970;
        }
        double beat=speakingNow && !reduced?Math.Max(0,1-(now-syllableAt)/175.0):0;
        nod.Angle=reduced?0:asleep?10:mood==Mood.Sigh?-12:think?9:look*6+beat*4;
        Canvas.SetTop(headLayer,reduced?0:asleep?9:up*3-stretch*5);
        jaw.ScaleY=beat>0?1+beat*1.8:mood==Mood.Happy?1.55:mood==Mood.Sigh?-.65:.65;
        for(int i=0;i<2;i++){
            whites[i].Visibility=pupils[i].Visibility=blink?Visibility.Hidden:Visibility.Visible;
            lids[i].Visibility=blink?Visibility.Visible:Visibility.Hidden;
            Place(pupils[i],44+i*34+look*4,54+up*3);
            brows[i].Y1=46+(mood==Mood.Sigh || mood==Mood.Ask?(i==0?3:-4):0);
            paws[i].Visibility=working?Visibility.Hidden:Visibility.Visible;
            double reach=mood==Mood.Happy && !reduced?Math.Max(0,1-ms/1600.0):stretch;
            if(think && i==1)Place(paws[i],100+scratch*4,38+scratch*9);
            else Place(paws[i],26+i*65+(i==0?-14:14)*reach,99-reach*50);
        }
    }
}
