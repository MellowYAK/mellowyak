// User-facing text must use translation keys only, including English. Edit language resources first.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using System.Windows.Automation;

// Draws the devices of this computer while a speed search runs, from what the probe found (vendor, memory,
// whether the card drives a screen), never from a card's model name, so it works for any hardware.
// The devices in use light up; each phase has its own small motion so the person sees what happens now.
sealed class DeviceArt : Canvas {
    public sealed class Device {public string Id="",Name="",Vendor="",Kind="gpu";public double Mb;public bool Integrated,Display=true;}
    sealed class Drawn {public Device D;public Canvas Root;public List<Rectangle> Chips=new List<Rectangle>();public List<RotateTransform> Fans=new List<RotateTransform>();public Rectangle Scan;public Border Frame;public double X,W;}
    readonly List<Drawn> parts=new List<Drawn>();readonly Canvas fx=new Canvas();readonly List<Ellipse> dots=new List<Ellipse>();
    readonly DispatcherTimer timer=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(40)};readonly DateTime born=DateTime.Now;
    readonly bool still=!SystemParameters.ClientAreaAnimation;
    Canvas ram,cpu,lens;string phase="";HashSet<string> active=new HashSet<string>();bool useRam,useCpu;double fanSpeed;
    readonly Func<string,string> say;

    public DeviceArt(IEnumerable<Device> devices,Func<string,string> say){
        this.say=say;Height=150;ClipToBounds=true;
        var list=devices.ToList();
        foreach(var d in list.Where(x=>x.Kind=="gpu"))parts.Add(Card(d));
        ram=Ram();cpu=Cpu();lens=Lens();
        Children.Add(fx);
        SizeChanged+=delegate {Layout();};
        timer.Tick+=delegate {Frame();};
        Loaded+=delegate {timer.Start();};Unloaded+=delegate {timer.Stop();};
    }
    static Brush Vendor(string v){
        switch((v??"").ToLowerInvariant()){
            case "nvidia":return new SolidColorBrush(Color.FromRgb(0x76,0xB9,0x00));
            case "amd":return new SolidColorBrush(Color.FromRgb(0xED,0x1C,0x24));
            case "intel":return new SolidColorBrush(Color.FromRgb(0x00,0x71,0xC5));
            case "qualcomm":return new SolidColorBrush(Color.FromRgb(0x32,0x53,0xDC));
            case "apple":return new SolidColorBrush(Color.FromRgb(0xA0,0xA0,0xA0));
            default:return new SolidColorBrush(Color.FromRgb(0x8A,0x8F,0x98));
        }
    }
    static TextBlock Label(string text,double size,bool strong=false){
        var t=new TextBlock {Text=text,FontSize=size,FontWeight=strong?FontWeights.SemiBold:FontWeights.Normal,TextTrimming=TextTrimming.CharacterEllipsis};
        t.SetResourceReference(TextBlock.ForegroundProperty,"Text");return t;
    }
    // A graphics card: board, cooler, memory chips along the edge and the slot fingers. A card with no screen output
    // gets a closed heatsink with fins (as compute cards have); one that drives a screen gets fans, more of them with more memory.
    Drawn Card(Device d){
        var g=new Drawn {D=d,Root=new Canvas {Width=230,Height=120}};
        var board=new Rectangle {Width=210,Height=78,RadiusX=6,RadiusY=6,Fill=new SolidColorBrush(Color.FromRgb(0x2B,0x2F,0x36))};
        Canvas.SetLeft(board,10);Canvas.SetTop(board,8);g.Root.Children.Add(board);
        var stripe=new Rectangle {Width=210,Height=5,Fill=Vendor(d.Vendor)};Canvas.SetLeft(stripe,10);Canvas.SetTop(stripe,8);g.Root.Children.Add(stripe);
        if(d.Integrated){
            var chip=new Rectangle {Width=60,Height=44,RadiusX=4,RadiusY=4,Fill=new SolidColorBrush(Color.FromRgb(0x45,0x4B,0x55)),Stroke=Vendor(d.Vendor),StrokeThickness=2};
            Canvas.SetLeft(chip,85);Canvas.SetTop(chip,24);g.Root.Children.Add(chip);
        } else if(!d.Display){
            for(int i=0;i<18;i++){var fin=new Rectangle {Width=4,Height=48,Fill=new SolidColorBrush(Color.FromRgb(0x5A,0x61,0x6C))};Canvas.SetLeft(fin,28+i*10);Canvas.SetTop(fin,20);g.Root.Children.Add(fin);}
        } else {
            int fans=d.Mb<=4096?1:d.Mb>=16384?3:2;double size=fans==3?54:62,gap=(200-fans*size)/(fans+1);
            for(int i=0;i<fans;i++){
                var fan=new Canvas {Width=size,Height=size};
                var ring=new Ellipse {Width=size,Height=size,Fill=new SolidColorBrush(Color.FromRgb(0x1D,0x20,0x25)),Stroke=new SolidColorBrush(Color.FromRgb(0x5A,0x61,0x6C)),StrokeThickness=2};fan.Children.Add(ring);
                var blades=new Canvas {Width=size,Height=size};var spin=new RotateTransform(0,size/2,size/2);blades.RenderTransform=spin;
                for(int b=0;b<7;b++){var blade=new Ellipse {Width=size*.18,Height=size*.42,Fill=new SolidColorBrush(Color.FromRgb(0x6B,0x73,0x80)),RenderTransform=new RotateTransform(b*360.0/7,size*.09,size*.42)};Canvas.SetLeft(blade,size/2-size*.09);Canvas.SetTop(blade,size*.08);blades.Children.Add(blade);}
                fan.Children.Add(blades);var hub=new Ellipse {Width=size*.24,Height=size*.24,Fill=Vendor(d.Vendor)};Canvas.SetLeft(hub,size*.38);Canvas.SetTop(hub,size*.38);fan.Children.Add(hub);
                Canvas.SetLeft(fan,15+gap+i*(size+gap));Canvas.SetTop(fan,47-size/2);g.Root.Children.Add(fan);g.Fans.Add(spin);
            }
        }
        // Memory chips: one for each part of the card memory, so a bigger card shows more of them.
        int chips=Math.Max(2,Math.Min(12,(int)Math.Round(d.Mb/2048.0)));double cw=(196.0/chips)-3;
        for(int i=0;i<chips;i++){var c=new Rectangle {Width=cw,Height=7,RadiusX=1,RadiusY=1,Fill=new SolidColorBrush(Color.FromRgb(0x4A,0x50,0x5A))};Canvas.SetLeft(c,17+i*(cw+3));Canvas.SetTop(c,76);g.Root.Children.Add(c);g.Chips.Add(c);}
        for(int i=0;i<26;i++){var f=new Rectangle {Width=4,Height=8,Fill=new SolidColorBrush(Color.FromRgb(0xD4,0xA5,0x3A))};Canvas.SetLeft(f,40+i*6);Canvas.SetTop(f,86);g.Root.Children.Add(f);}
        g.Scan=new Rectangle {Width=26,Height=78,Opacity=0,Fill=new LinearGradientBrush(Color.FromArgb(0,255,255,255),Color.FromArgb(110,255,255,255),0)};Canvas.SetLeft(g.Scan,10);Canvas.SetTop(g.Scan,8);g.Root.Children.Add(g.Scan);
        var name=Label(d.Name,13,true);name.Width=220;Canvas.SetLeft(name,8);Canvas.SetTop(name,98);g.Root.Children.Add(name);
        var mem=Label(String.Format(say("art.memory"),(d.Mb/1024).ToString("0.#")),11);mem.Opacity=.75;Canvas.SetLeft(mem,150);Canvas.SetTop(mem,112);
        g.Frame=new Border {Width=230,Height=130,CornerRadius=new CornerRadius(10),BorderThickness=new Thickness(2),Child=g.Root};
        Children.Add(g.Frame);return g;
    }
    Canvas Ram(){
        var c=new Canvas {Width=120,Height=60,Opacity=0};
        var stick=new Rectangle {Width=110,Height=30,RadiusX=3,RadiusY=3,Fill=new SolidColorBrush(Color.FromRgb(0x1F,0x5F,0x3F))};Canvas.SetTop(stick,6);c.Children.Add(stick);
        for(int i=0;i<6;i++){var chip=new Rectangle {Width=13,Height=18,Fill=new SolidColorBrush(Color.FromRgb(0x22,0x24,0x28))};Canvas.SetLeft(chip,6+i*17);Canvas.SetTop(chip,12);c.Children.Add(chip);}
        var t=Label(say("art.ram"),11,true);Canvas.SetTop(t,40);c.Children.Add(t);Children.Add(c);return c;
    }
    Canvas Cpu(){
        var c=new Canvas {Width=70,Height=70,Opacity=0};
        var body=new Rectangle {Width=46,Height=46,RadiusX=4,RadiusY=4,Fill=new SolidColorBrush(Color.FromRgb(0x45,0x4B,0x55)),Stroke=new SolidColorBrush(Color.FromRgb(0xC0,0xC4,0xCC)),StrokeThickness=2};Canvas.SetLeft(body,12);Canvas.SetTop(body,4);c.Children.Add(body);
        var t=Label(say("art.cpu"),11,true);Canvas.SetTop(t,54);c.Children.Add(t);Children.Add(c);return c;
    }
    // A magnifier that moves over the computer memory when part of the model lies there.
    Canvas Lens(){
        var c=new Canvas {Width=34,Height=34,Opacity=0};
        var glass=new Ellipse {Width=24,Height=24,StrokeThickness=3,Fill=new SolidColorBrush(Color.FromArgb(50,255,255,255))};glass.SetResourceReference(Shape.StrokeProperty,"Accent");c.Children.Add(glass);
        var handle=new System.Windows.Shapes.Line {X1=20,Y1=20,X2=32,Y2=32,StrokeThickness=4};handle.SetResourceReference(Shape.StrokeProperty,"Accent");c.Children.Add(handle);
        Children.Add(c);return c;
    }
    void Layout(){
        double x=4;
        foreach(var g in parts){g.X=x;Canvas.SetLeft(g.Frame,x);Canvas.SetTop(g.Frame,6);x+=240;}
        Canvas.SetLeft(ram,x+6);Canvas.SetTop(ram,40);Canvas.SetLeft(cpu,x+30);Canvas.SetTop(cpu,40);
    }
    // names: the cards the try uses; way: the kind of way (card, cards, card_ram, cards_ram, cpu).
    public void Show(IEnumerable<string> names,string way,string now){
        active=new HashSet<string>(names ?? new string[0]);phase=now ?? "";
        useRam=way!=null && way.EndsWith("_ram");useCpu=way=="cpu";
        var inUse=parts.Where(g=>active.Contains(g.D.Name)).Select(g=>g.D.Name).ToList();
        AutomationProperties.SetName(this,inUse.Count==0?say("art.idle"):String.Format(say("art.working"),String.Join(" + ",inUse)));
        foreach(var g in parts){
            bool on=active.Contains(g.D.Name);g.Frame.Opacity=on || active.Count==0?1:.35;
            if(on)g.Frame.SetResourceReference(Border.BorderBrushProperty,"Accent");else g.Frame.BorderBrush=Brushes.Transparent;
        }
        ram.Opacity=useRam?1:0;cpu.Opacity=useCpu?1:0;lens.Opacity=useRam?1:0;
        if(useCpu){Canvas.SetLeft(cpu,4);}
        else Layout();
        if(still)Frame();
    }
    void Frame(){
        double t=(DateTime.Now-born).TotalSeconds;bool busy=phase=="reading" || phase=="writing" || phase=="checking" || phase=="warming";
        double want=phase=="cooling"?40:busy?720:phase=="loading"?260:0;fanSpeed+=(want-fanSpeed)*.08;
        foreach(var g in parts){
            bool on=active.Contains(g.D.Name);
            foreach(var f in g.Fans)if(on && !still)f.Angle=(f.Angle+fanSpeed*.04)%360;
            int n=g.Chips.Count;
            for(int i=0;i<n;i++){
                double lit=0;
                if(on && phase=="loading")lit=((t*1.6)%(n+2))>i?1:0;                  // the model is copied in, chip by chip
                else if(on && phase=="unloading")lit=((t*1.6)%(n+2))<n-i?1:0;         // and taken out again
                else if(on && busy)lit=.55+.45*Math.Sin(t*6+i*.7);                    // the memory is read while the card works
                else if(on)lit=.4;
                g.Chips[i].Fill=lit>.05?(Brush)new SolidColorBrush(Color.FromArgb((byte)(80+170*Math.Min(1,lit)),0x76,0xC7,0xFF)):new SolidColorBrush(Color.FromRgb(0x4A,0x50,0x5A));
            }
            g.Scan.Opacity=on && phase=="reading" && !still ? 0.9 : 0;
            if(on && phase=="reading")Canvas.SetLeft(g.Scan,10+((t*120)%190));
        }
        if(useRam && !still){double rx=Canvas.GetLeft(ram);Canvas.SetLeft(lens,rx+8+(Math.Sin(t*1.4)+1)*40);Canvas.SetTop(lens,30+Math.Cos(t*2.1)*6);}
        // Writing: words leave the card that works, as small dots rising to the right.
        var source=parts.FirstOrDefault(g=>active.Contains(g.D.Name));
        if(phase=="writing" && source!=null && !still){
            if(dots.Count<14 && Math.Abs((t*10)%1)<.25){var dot=new Ellipse {Width=6,Height=6,Tag=t};dot.SetResourceReference(Shape.FillProperty,"Accent");fx.Children.Add(dot);dots.Add(dot);}
            foreach(var dot in dots.ToList()){
                double age=t-(double)dot.Tag;if(age>1.6){fx.Children.Remove(dot);dots.Remove(dot);continue;}
                Canvas.SetLeft(dot,source.X+200+age*60);Canvas.SetTop(dot,40-age*22+Math.Sin(age*6)*3);dot.Opacity=1-age/1.6;
            }
        } else if(dots.Count>0){fx.Children.Clear();dots.Clear();}
        Opacity=phase=="settling" || phase=="busy" || phase=="idle" ? 0.65+.25*Math.Sin(t*1.5):1;
    }
}
