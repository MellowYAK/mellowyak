// User-facing text must use translation keys only, including English. Edit language resources first.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

// Draws the devices that the current try uses, from what the probe found (vendor, memory, whether the card drives
// a screen, integrated or not), never from a card's model name, so it works for any hardware.
// A card with more memory is drawn bigger. A card that drives no screen (a compute card) gets a closed metal body
// with a blower; a card that drives screens gets a coloured cooler with fans and a light bar; integrated graphics a chip.
// Fans turn only while the card works, and every phase has its own sign above the devices.
sealed class DeviceArt : Canvas {
    public sealed class Device {public string Id="",Name="",Vendor="",Kind="gpu";public double Mb;public bool Integrated,Display=true;}
    sealed class Drawn {
        public Device D;public Border Frame;public Canvas Root;public double W,H;
        public List<Rectangle> Chips=new List<Rectangle>();public List<RotateTransform> Fans=new List<RotateTransform>();
        public Rectangle Scan,Light;public List<Rectangle> Vents=new List<Rectangle>();
    }
    readonly List<Drawn> parts=new List<Drawn>();readonly Canvas fx=new Canvas();readonly List<FrameworkElement> flying=new List<FrameworkElement>();
    readonly DispatcherTimer timer=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(33)};readonly DateTime born=DateTime.Now;
    readonly bool still=!SystemParameters.ClientAreaAnimation;readonly Func<string,string> say;
    Border ram,cpu;Canvas lens,sign;string phase="";HashSet<string> active=new HashSet<string>();bool useRam,useCpu;double fanSpeed,spawn;

    public DeviceArt(IEnumerable<Device> devices,Func<string,string> say){
        this.say=say;Height=210;ClipToBounds=true;
        foreach(var d in devices.Where(x=>x.Kind=="gpu"))parts.Add(Card(d));
        ram=Ram();cpu=Cpu();lens=Lens();sign=new Canvas {Width=60,Height=44};
        Children.Add(fx);Children.Add(lens);Children.Add(sign);
        SizeChanged+=delegate {Arrange();};timer.Tick+=delegate {Frame();};
        Loaded+=delegate {timer.Start();};Unloaded+=delegate {timer.Stop();};
    }
    static Color Of(string v){
        switch((v??"").ToLowerInvariant()){
            case "nvidia":return Color.FromRgb(0x76,0xB9,0x00);
            case "amd":return Color.FromRgb(0xED,0x1C,0x24);
            case "intel":return Color.FromRgb(0x00,0x71,0xC5);
            case "qualcomm":return Color.FromRgb(0x32,0x53,0xDC);
            default:return Color.FromRgb(0x8A,0x8F,0x98);
        }
    }
    static SolidColorBrush S(byte r,byte g,byte b,byte a=255){return new SolidColorBrush(Color.FromArgb(a,r,g,b));}
    static LinearGradientBrush G(Color a,Color b,double angle=90){return new LinearGradientBrush(a,b,angle);}
    static void At(UIElement e,double x,double y){Canvas.SetLeft(e,x);Canvas.SetTop(e,y);}
    static TextBlock Label(string text,double size,bool strong=false){
        var t=new TextBlock {Text=text,FontSize=size,FontWeight=strong?FontWeights.SemiBold:FontWeights.Normal,TextTrimming=TextTrimming.CharacterEllipsis};
        t.SetResourceReference(TextBlock.ForegroundProperty,"Text");return t;
    }
    Drawn Card(Device d){
        double share=Math.Min(1,Math.Max(0,d.Mb/24576.0));
        var g=new Drawn {D=d,W=d.Integrated?150:210+110*share,H=d.Integrated?90:96+34*share};
        g.Root=new Canvas {Width=g.W+16,Height=g.H+52};
        Color brand=Of(d.Vendor);
        if(d.Integrated){
            var board=new Rectangle {Width=g.W,Height=g.H,RadiusX=6,RadiusY=6,Fill=G(Color.FromRgb(0x1F,0x4D,0x35),Color.FromRgb(0x16,0x36,0x26))};At(board,8,8);g.Root.Children.Add(board);
            var chip=new Rectangle {Width=56,Height=56,RadiusX=6,RadiusY=6,Fill=G(Color.FromRgb(0x5A,0x61,0x6C),Color.FromRgb(0x33,0x38,0x40)),Stroke=new SolidColorBrush(brand),StrokeThickness=3};At(chip,8+g.W/2-28,8+g.H/2-28);g.Root.Children.Add(chip);
            g.Light=chip;
        } else {
            // the board and the slot fingers under the cooler
            var board=new Rectangle {Width=g.W,Height=g.H,RadiusX=8,RadiusY=8,Fill=S(0x1B,0x1E,0x23)};At(board,8,8);g.Root.Children.Add(board);
            for(double x=8+g.W*.18;x<8+g.W*.78;x+=6){var f=new Rectangle {Width=4,Height=9,Fill=G(Color.FromRgb(0xF0,0xC4,0x5A),Color.FromRgb(0xB8,0x86,0x22))};At(f,x,8+g.H);g.Root.Children.Add(f);}
            int chipCount=Math.Max(2,Math.Min(12,(int)Math.Round(d.Mb/2048.0)));double cw=(g.W-24)/chipCount-3;
            for(int i=0;i<chipCount;i++){var c=new Rectangle {Width=cw,Height=8,RadiusX=2,RadiusY=2,Fill=S(0x4A,0x50,0x5A)};At(c,20+i*(cw+3),8+g.H-14);g.Root.Children.Add(c);g.Chips.Add(c);}
            if(!d.Display){
                // compute card: brushed metal body, a grille and a blower that pushes the air out of the end
                var body=new Rectangle {Width=g.W-4,Height=g.H-22,RadiusX=6,RadiusY=6,Fill=new LinearGradientBrush(new GradientStopCollection{new GradientStop(Color.FromRgb(0xE4,0xE7,0xEB),0),new GradientStop(Color.FromRgb(0xA9,0xAF,0xB8),.55),new GradientStop(Color.FromRgb(0xC9,0xCD,0xD3),1)},90)};At(body,10,8);g.Root.Children.Add(body);
                var badge=new Rectangle {Width=g.W*.22,Height=6,RadiusX=3,RadiusY=3,Fill=new SolidColorBrush(brand)};At(badge,24,16);g.Root.Children.Add(badge);
                for(double x=24;x<g.W-60;x+=9){var slot=new Rectangle {Width=4,Height=(g.H-22)*.48,RadiusX=2,RadiusY=2,Fill=S(0x3A,0x40,0x48)};At(slot,x,8+(g.H-22)*.34);g.Root.Children.Add(slot);}
                var cap=new Rectangle {Width=46,Height=g.H-22,RadiusX=6,RadiusY=6,Fill=S(0x2B,0x2F,0x36)};At(cap,g.W-38,8);g.Root.Children.Add(cap);
                for(int i=0;i<5;i++){var v=new Rectangle {Width=34,Height=4,RadiusX=2,RadiusY=2,Fill=S(0x55,0x5C,0x66)};At(v,g.W-32,16+i*((g.H-34)/5));g.Root.Children.Add(v);g.Vents.Add(v);}
            } else {
                // card that drives screens: a coloured cooler with fans, more fans on a bigger card, and a light bar
                var shroud=new Rectangle {Width=g.W-4,Height=g.H-22,RadiusX=12,RadiusY=12,Fill=G(Color.FromRgb(0x3A,0x3F,0x48),Color.FromRgb(0x20,0x23,0x28))};At(shroud,10,8);g.Root.Children.Add(shroud);
                for(int i=0;i<3;i++){var stripe=new Rectangle {Width=10,Height=g.H-22,Fill=new SolidColorBrush(Color.FromArgb(90,brand.R,brand.G,brand.B)),RenderTransform=new SkewTransform(-25,0)};At(stripe,22+i*16,8);g.Root.Children.Add(stripe);}
                g.Light=new Rectangle {Width=g.W-40,Height=5,RadiusX=2,RadiusY=2,Fill=new SolidColorBrush(brand)};At(g.Light,28,12);g.Root.Children.Add(g.Light);
                int fans=d.Mb<=4096?1:d.Mb>=16384?3:2;double size=Math.Min(g.H-36,(g.W-40)/fans-8),start=8+(g.W-fans*(size+8))/2+4;
                for(int i=0;i<fans;i++){
                    var fan=new Canvas {Width=size,Height=size};
                    fan.Children.Add(new Ellipse {Width=size,Height=size,Fill=S(0x14,0x16,0x19),Stroke=S(0x60,0x67,0x72),StrokeThickness=2});
                    var blades=new Canvas {Width=size,Height=size};var spin=new RotateTransform(i*20,size/2,size/2);blades.RenderTransform=spin;
                    for(int b=0;b<9;b++){var blade=new Ellipse {Width=size*.16,Height=size*.44,Fill=G(Color.FromRgb(0x7A,0x82,0x8F),Color.FromRgb(0x4B,0x51,0x5A)),RenderTransform=new RotateTransform(b*40,size*.08,size*.44)};At(blade,size/2-size*.08,size*.06);blades.Children.Add(blade);}
                    fan.Children.Add(blades);var hub=new Ellipse {Width=size*.26,Height=size*.26,Fill=new SolidColorBrush(brand)};At(hub,size*.37,size*.37);fan.Children.Add(hub);
                    At(fan,start+i*(size+8),8+(g.H-22-size)/2+2);g.Root.Children.Add(fan);g.Fans.Add(spin);
                }
            }
            g.Scan=new Rectangle {Width=30,Height=g.H-22,Opacity=0,Fill=new LinearGradientBrush(Color.FromArgb(0,255,255,255),Color.FromArgb(120,255,255,255),0)};At(g.Scan,10,8);g.Root.Children.Add(g.Scan);
        }
        var name=Label(d.Name,15,true);name.MaxWidth=g.W;At(name,8,g.H+20);g.Root.Children.Add(name);
        var mem=Label(String.Format(say("art.memory"),(d.Mb/1024).ToString("0.#")),12);mem.Opacity=.7;At(mem,8,g.H+38);g.Root.Children.Add(mem);
        g.Frame=new Border {CornerRadius=new CornerRadius(12),BorderThickness=new Thickness(2),Padding=new Thickness(4),Child=g.Root};
        Children.Add(g.Frame);return g;
    }
    Border Ram(){
        var c=new Canvas {Width=150,Height=110};
        var stick=new Rectangle {Width=140,Height=40,RadiusX=4,RadiusY=4,Fill=G(Color.FromRgb(0x2A,0x7A,0x52),Color.FromRgb(0x1A,0x4F,0x35))};At(stick,4,14);c.Children.Add(stick);
        for(int i=0;i<7;i++){var chip=new Rectangle {Width=14,Height=22,RadiusX=2,RadiusY=2,Fill=S(0x22,0x24,0x28)};At(chip,12+i*18,23);c.Children.Add(chip);}
        for(double x=12;x<138;x+=5){var f=new Rectangle {Width=3,Height=6,Fill=S(0xD4,0xA5,0x3A)};At(f,x,54);c.Children.Add(f);}
        var t=Label(say("art.ram"),15,true);At(t,4,68);c.Children.Add(t);
        var b=new Border {CornerRadius=new CornerRadius(12),BorderThickness=new Thickness(2),Padding=new Thickness(4),Child=c,Visibility=Visibility.Collapsed};Children.Add(b);return b;
    }
    Border Cpu(){
        var c=new Canvas {Width=110,Height=110};
        for(int i=0;i<6;i++){foreach(var p in new[]{new Rectangle {Width=3,Height=8},new Rectangle {Width=3,Height=8}}){p.Fill=S(0xC0,0xC4,0xCC);}
            var top=new Rectangle {Width=3,Height=8,Fill=S(0xC0,0xC4,0xCC)};At(top,28+i*9,6);c.Children.Add(top);
            var bottom=new Rectangle {Width=3,Height=8,Fill=S(0xC0,0xC4,0xCC)};At(bottom,28+i*9,70);c.Children.Add(bottom);}
        var body=new Rectangle {Width=64,Height=58,RadiusX=6,RadiusY=6,Fill=G(Color.FromRgb(0x5A,0x61,0x6C),Color.FromRgb(0x33,0x38,0x40)),Stroke=S(0xC0,0xC4,0xCC),StrokeThickness=2};At(body,20,12);c.Children.Add(body);
        var t=Label(say("art.cpu"),15,true);At(t,4,84);c.Children.Add(t);
        var b=new Border {CornerRadius=new CornerRadius(12),BorderThickness=new Thickness(2),Padding=new Thickness(4),Child=c,Visibility=Visibility.Collapsed};Children.Add(b);return b;
    }
    Canvas Lens(){
        var c=new Canvas {Width=40,Height=40,Opacity=0};
        var glass=new Ellipse {Width=28,Height=28,StrokeThickness=4,Fill=S(255,255,255,60)};glass.SetResourceReference(Shape.StrokeProperty,"Accent");c.Children.Add(glass);
        var handle=new System.Windows.Shapes.Line {X1=24,Y1=24,X2=38,Y2=38,StrokeThickness=5};handle.SetResourceReference(Shape.StrokeProperty,"Accent");c.Children.Add(handle);
        return c;
    }
    // Only what the try uses is shown; before the first try (nothing known yet) every card is shown.
    void Arrange(){
        double x=6;bool any=active.Count>0;
        foreach(var g in parts){
            bool show=!any || active.Contains(g.D.Name);g.Frame.Visibility=show?Visibility.Visible:Visibility.Collapsed;
            if(!show)continue;At(g.Frame,x,4);x+=g.W+40;
        }
        ram.Visibility=useRam?Visibility.Visible:Visibility.Collapsed;cpu.Visibility=useCpu?Visibility.Visible:Visibility.Collapsed;
        if(useRam){At(ram,x,24);x+=180;}
        if(useCpu){At(cpu,x,24);x+=140;}
        lens.Opacity=useRam?1:0;
        At(sign,Math.Max(6,Math.Min(ActualWidth-70,x-30)),2);
    }
    public void Show(IEnumerable<string> names,string way,string now){
        active=new HashSet<string>(names ?? new string[0]);phase=now ?? "";
        useRam=way!=null && way.EndsWith("_ram");useCpu=way=="cpu" || useRam;
        var inUse=parts.Where(g=>active.Contains(g.D.Name)).Select(g=>g.D.Name).ToList();
        if(useRam)inUse.Add(say("art.ram"));
        AutomationProperties.SetName(this,inUse.Count==0?say("art.idle"):String.Format(say("art.working"),String.Join(" + ",inUse)));
        foreach(var g in parts)if(active.Contains(g.D.Name))g.Frame.SetResourceReference(Border.BorderBrushProperty,"Accent");else g.Frame.BorderBrush=Brushes.Transparent;
        foreach(var b in new[]{ram,cpu})b.SetResourceReference(Border.BorderBrushProperty,"Accent");
        Arrange();Sign();if(still)Frame();
    }
    bool Busy {get {return phase=="reading" || phase=="writing" || phase=="checking" || phase=="warming";}}
    // The sign above the devices says what happens now: an arrow in while loading, an eye while reading, a pen while writing,
    // a tick while answers are checked, a snowflake while cooling, an arrow out while unloading, an hourglass while waiting.
    void Sign(){
        sign.Children.Clear();
        Func<string,Shape> pen=data=>{var p=new Path {Data=Geometry.Parse(data),StrokeThickness=4,StrokeLineJoin=PenLineJoin.Round,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round};p.SetResourceReference(Shape.StrokeProperty,"Accent");return p;};
        string d=phase=="loading"?"M20,4 L20,30 M10,20 L20,30 L30,20":phase=="unloading"?"M20,30 L20,4 M10,14 L20,4 L30,14":
                 phase=="reading"?"M4,18 Q20,2 36,18 Q20,34 4,18 M20,13 A5,5 0 1 1 19.9,13":phase=="writing"?"M8,32 L12,22 L30,4 L36,10 L18,28 Z":
                 phase=="checking"?"M6,18 L16,28 L34,6":phase=="cooling"?"M20,2 L20,34 M5,10 L35,26 M5,26 L35,10":
                 phase=="settling" || phase=="busy" || phase=="idle" || phase=="preparing"?"M8,4 L32,4 L20,18 L32,32 L8,32 L20,18 Z":"";
        if(d!="")sign.Children.Add(pen(d));
    }
    void Frame(){
        double t=(DateTime.Now-born).TotalSeconds;
        double want=phase=="cooling"?60:Busy?900:phase=="loading"?300:0;fanSpeed+=(want-fanSpeed)*.06;
        foreach(var g in parts){
            bool on=active.Contains(g.D.Name);
            foreach(var f in g.Fans)if(on && !still)f.Angle=(f.Angle+fanSpeed*.033)%360;
            int n=g.Chips.Count;
            for(int i=0;i<n;i++){
                double lit=0;
                if(on && phase=="loading")lit=((t*2)%(n+3))>i?1:0;
                else if(on && phase=="unloading")lit=((t*2)%(n+3))<n-i?1:0;
                else if(on && Busy)lit=.55+.45*Math.Sin(t*7+i*.8);
                else if(on)lit=.35;
                g.Chips[i].Fill=lit>.05?(Brush)S(0x76,0xC7,0xFF,(byte)(70+180*Math.Min(1,lit))):S(0x4A,0x50,0x5A);
            }
            if(g.Scan!=null){g.Scan.Opacity=on && phase=="reading" && !still ? 0.9 : 0;if(on && phase=="reading")Canvas.SetLeft(g.Scan,10+((t*150)%(g.W-30)));}
            // the light bar of a screen card changes colour while it works; the vents of a compute card glow warm
            if(g.Light!=null && on && Busy && !still && g.D.Display && !g.D.Integrated){var hue=(t*60)%360;g.Light.Fill=new SolidColorBrush(Hue(hue));}
            else if(g.Light!=null && g.D.Display && !g.D.Integrated)g.Light.Fill=new SolidColorBrush(Of(g.D.Vendor));
            for(int i=0;i<g.Vents.Count;i++)g.Vents[i].Fill=on && Busy?(Brush)S(0xFF,(byte)(0x8C+0x40*Math.Sin(t*5+i)),0x40):S(0x55,0x5C,0x66);
        }
        if(useRam && !still){double rx=Canvas.GetLeft(ram);Canvas.SetLeft(lens,rx+20+(Math.Sin(t*1.3)+1)*45);Canvas.SetTop(lens,40+Math.Cos(t*2)*8);}
        // moving marks over the sign: words rise while writing, air leaves the compute cards while they work
        var first=parts.FirstOrDefault(g=>active.Contains(g.D.Name) && g.Frame.Visibility==Visibility.Visible);
        spawn+=.033;
        if(first!=null && !still && (phase=="writing" || (Busy && parts.Any(g=>active.Contains(g.D.Name) && !g.D.Display)))){
            if(spawn>.12 && flying.Count<18){
                spawn=0;FrameworkElement mark;
                if(phase=="writing"){var e=new Ellipse {Width=7,Height=7};e.SetResourceReference(Shape.FillProperty,"Accent");mark=e;}
                else mark=new Rectangle {Width=14,Height=2,RadiusX=1,RadiusY=1,Fill=S(0xFF,0xB0,0x60,180)};
                mark.Tag=new double[]{t,Canvas.GetLeft(first.Frame)+first.W,20+((t*37)%(first.H-30))};fx.Children.Add(mark);flying.Add(mark);
            }
        }
        foreach(var m in flying.ToList()){
            var s=(double[])m.Tag;double age=t-s[0];if(age>1.4 || still){fx.Children.Remove(m);flying.Remove(m);continue;}
            bool dot=m is Ellipse;At(m,s[1]+age*(dot?50:80),dot?s[2]-age*30+Math.Sin(age*7)*3:s[2]);m.Opacity=1-age/1.4;
        }
        sign.Opacity=still?1:.7+.3*Math.Sin(t*4);
        if(phase=="cooling")sign.RenderTransform=new RotateTransform((t*40)%360,20,18);else sign.RenderTransform=null;
    }
    static Color Hue(double h){
        double x=1-Math.Abs((h/60)%2-1);double r=0,g=0,b=0;
        if(h<60){r=1;g=x;}else if(h<120){r=x;g=1;}else if(h<180){g=1;b=x;}else if(h<240){g=x;b=1;}else if(h<300){r=x;b=1;}else{r=1;b=x;}
        return Color.FromRgb((byte)(r*255),(byte)(g*255),(byte)(b*255));
    }
}
