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
        public Rectangle Scan,Light;public Color Accent;public List<Rectangle> Vents=new List<Rectangle>();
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
        timer.Tick+=delegate {Frame();};
        Loaded+=delegate {timer.Start();};Unloaded+=delegate {timer.Stop();};
    }
    // A still picture for a tile: at most three cards, one behind the other, with memory or a processor beside them. No names in it.
    internal static FrameworkElement Picture(IEnumerable<Device> devices,bool memory,bool processor,Func<string,string> say){
        var a=new DeviceArt(devices.Take(3),say);var sheet=new Canvas();double w=0,h=0;int n=a.parts.Count;
        Action<Border,double,double,double,double> put=delegate(Border from,double x,double y,double wide,double high){
            var root=(Canvas)from.Child;from.Child=null;foreach(var t in root.Children.OfType<TextBlock>())t.Visibility=Visibility.Collapsed;
            At(root,x,y);sheet.Children.Add(root);w=Math.Max(w,x+wide);h=Math.Max(h,y+high);
        };
        for(int i=n-1;i>=0;i--)put(a.parts[i].Frame,i*70,(n-1-i)*44,a.parts[i].W+16,a.parts[i].H+20);
        if(memory)put(a.ram,n>0?w+10:0,n>0?Math.Max(0,h-70):0,148,64);
        if(processor)put(a.cpu,w>0?w+10:0,0,104,82);
        sheet.Width=Math.Max(1,w);sheet.Height=Math.Max(1,h);sheet.IsHitTestVisible=false;
        return new Viewbox {Child=sheet,Stretch=Stretch.Uniform,StretchDirection=StretchDirection.Both};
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
        var look=Style(d);
        var g=new Drawn {D=d,W=d.Integrated?150:210+140*look.Size,H=d.Integrated?90:96+46*look.Size,Accent=look.Accent};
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
                brand=look.Accent;double sw=g.W-4,sh=g.H-22;
                var shroud=new Rectangle {Width=sw,Height=sh,RadiusX=12,RadiusY=12,Fill=G(look.Top,look.Bottom)};At(shroud,10,8);g.Root.Children.Add(shroud);
                Pattern(g.Root,look,sw,sh);
                g.Light=new Rectangle {Width=g.W-40,Height=5,RadiusX=2,RadiusY=2,Fill=new SolidColorBrush(brand)};At(g.Light,28,look.Pattern=="glow"?8+sh-9:12);g.Root.Children.Add(g.Light);
                int fans=look.Fans;double size=Math.Min(g.H-36,(g.W-40)/fans-8),start=8+(g.W-fans*(size+8))/2+4;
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
    // Only the drawing reads the card's name: the series picks the cooler's colours and pattern, the tier its size and fans,
    // so cards look apart. A name the drawing does not know is drawn from its vendor and memory. Nothing else reads this.
    sealed class Look {public Color Top=Color.FromRgb(0x3A,0x3F,0x48),Bottom=Color.FromRgb(0x20,0x23,0x28),Accent;public string Pattern="stripes";public int Fans;public double Size;}
    static Look Style(Device d){
        string n=(d.Name ?? "").ToUpperInvariant();double mem=Math.Min(1,Math.Max(0,d.Mb/24576.0));
        var k=new Look {Accent=Of(d.Vendor),Fans=d.Mb<=4096?1:d.Mb>=16384?3:2,Size=mem};
        var m=System.Text.RegularExpressions.Regex.Match(n,@"\b(RTX|GTX|RX|ARC)\s*([AB])?\s*(\d{3,4})");
        if(!m.Success)return k;
        string line=m.Groups[1].Value,letter=m.Groups[2].Value;int num=int.Parse(m.Groups[3].Value);
        int gen,tier;
        if(line=="ARC"){gen=letter=="B"?2:1;tier=num/100;}
        else if(num>=1000){gen=num/1000;tier=0;}
        else {gen=num/100;tier=(num/10)%10;}
        if(num>=1000 && line!="ARC")tier=(num/10)%10;   // 5090 -> 9, 3050 -> 5, 7900 -> 0 (AMD: 7900 tier is 9)
        if(line=="RX" && num>=1000)tier=(num/100)%10;   // RX 7900 -> 9, RX 6600 -> 6
        if(line=="RX" && num<1000)tier=(num/10)%10;     // RX 580 -> 8
        double tierSize=tier>=9?1:tier>=8?.85:tier>=7?.68:tier>=6?.5:tier>=5?.32:.2;
        k.Size=Math.Min(1.15,.45*tierSize+.55*mem+(tier>=9?.1:0));   // memory weighs most: a 12 GB card is drawn bigger than an 8 GB one of the same tier
        k.Fans=tier>=8?3:tier==7?(d.Mb>=12288?3:2):tier==6?2:tier==5?(d.Mb>4096?2:1):1;
        Func<int,int,int,Color> C=(r,g,b)=>Color.FromRgb((byte)r,(byte)g,(byte)b);
        if(line=="RTX" || line=="GTX"){
            if(gen==5){k.Top=C(0x18,0x1A,0x1E);k.Bottom=C(0x08,0x09,0x0B);k.Accent=C(0x8C,0xE0,0x10);k.Pattern="glow";}
            else if(gen==4){k.Top=C(0x44,0x48,0x50);k.Bottom=C(0x26,0x29,0x2E);k.Accent=C(0xA4,0xD6,0x5E);k.Pattern="xribs";}
            else if(gen==3){k.Top=C(0x32,0x36,0x3C);k.Bottom=C(0x1A,0x1C,0x20);k.Accent=C(0x76,0xB9,0x00);k.Pattern="stripes";}
            else if(gen==2){k.Top=C(0x9A,0xA0,0xA8);k.Bottom=C(0x5E,0x64,0x6E);k.Accent=C(0x4E,0x8A,0x00);k.Pattern="frame";}
            else {k.Top=C(0x2A,0x2C,0x30);k.Bottom=C(0x12,0x13,0x15);k.Accent=C(0x5F,0x9E,0x00);k.Pattern="angles";}
        } else if(line=="RX"){
            if(gen==9){k.Top=C(0x1C,0x1C,0x20);k.Bottom=C(0x0A,0x0A,0x0C);k.Accent=C(0xFF,0x30,0x30);k.Pattern="glow";}
            else if(gen==7){k.Top=C(0x30,0x30,0x36);k.Bottom=C(0x16,0x16,0x1A);k.Accent=C(0xED,0x1C,0x24);k.Pattern="band";}
            else if(gen==6){k.Top=C(0xA8,0xAC,0xB2);k.Bottom=C(0x6A,0x6E,0x76);k.Accent=C(0xC8,0x10,0x2E);k.Pattern="stripes";}
            else {k.Top=C(0xA0,0x12,0x1A);k.Bottom=C(0x5C,0x08,0x10);k.Accent=C(0xFF,0x6A,0x6A);k.Pattern="angles";}
        } else {
            if(gen==2){k.Top=C(0xE8,0xEC,0xF2);k.Bottom=C(0xB4,0xBC,0xC8);k.Accent=C(0x2E,0x8B,0xFF);k.Pattern="glow";}
            else {k.Top=C(0x22,0x26,0x30);k.Bottom=C(0x10,0x12,0x18);k.Accent=C(0x00,0x71,0xC5);k.Pattern="band";}
        }
        return k;
    }
    static void Pattern(Canvas root,Look k,double w,double h){
        var a=k.Accent;
        switch(k.Pattern){
            case "stripes":for(int i=0;i<3;i++){var r=new Rectangle {Width=10,Height=h,Fill=new SolidColorBrush(Color.FromArgb(110,a.R,a.G,a.B)),RenderTransform=new SkewTransform(-25,0)};At(r,22+h*.5+i*16,8);root.Children.Add(r);}break;
            case "xribs":foreach(var pts in new[]{new[]{0.0,0.0,1.0,1.0},new[]{0.0,1.0,1.0,0.0}}){var l=new System.Windows.Shapes.Line {X1=14+pts[0]*(w-8),Y1=10+pts[1]*(h-4),X2=14+pts[2]*(w-8),Y2=10+pts[3]*(h-4),StrokeThickness=6,Stroke=new SolidColorBrush(Color.FromArgb(150,0xD8,0xDC,0xE2))};root.Children.Add(l);}
                {var bar=new Rectangle {Width=w*.3,Height=4,Fill=new SolidColorBrush(a)};At(bar,10+w*.35,8+h-6);root.Children.Add(bar);}break;
            case "frame":{var f=new Rectangle {Width=w-14,Height=h-12,RadiusX=9,RadiusY=9,Stroke=new SolidColorBrush(a),StrokeThickness=3};At(f,17,14);root.Children.Add(f);}break;
            case "glow":{var f=new Rectangle {Width=w,Height=h,RadiusX=12,RadiusY=12,Stroke=new SolidColorBrush(a),StrokeThickness=2,Effect=new System.Windows.Media.Effects.DropShadowEffect {Color=a,BlurRadius=14,ShadowDepth=0,Opacity=.9}};At(f,10,8);root.Children.Add(f);}break;
            case "band":{var b=new Rectangle {Width=w,Height=h*.28,Fill=new SolidColorBrush(Color.FromArgb(120,a.R,a.G,a.B))};At(b,10,8+h*.36);root.Children.Add(b);}break;
            case "angles":{var p=new Polygon {Points=new PointCollection{new Point(10,8),new Point(10+w*.28,8),new Point(10+w*.16,8+h),new Point(10,8+h)},Fill=new SolidColorBrush(Color.FromArgb(140,a.R,a.G,a.B))};root.Children.Add(p);
                var q=new Polygon {Points=new PointCollection{new Point(10+w*.84,8),new Point(10+w,8),new Point(10+w,8+h),new Point(10+w*.72,8+h)},Fill=new SolidColorBrush(Color.FromArgb(140,a.R,a.G,a.B))};root.Children.Add(q);}break;
        }
    }
    Border Ram(){
        var c=new Canvas {Width=176,Height=150};
        var stick=new Rectangle {Width=140,Height=40,RadiusX=4,RadiusY=4,Fill=G(Color.FromRgb(0x2A,0x7A,0x52),Color.FromRgb(0x1A,0x4F,0x35))};At(stick,4,14);c.Children.Add(stick);
        for(int i=0;i<7;i++){var chip=new Rectangle {Width=14,Height=22,RadiusX=2,RadiusY=2,Fill=S(0x22,0x24,0x28)};At(chip,12+i*18,23);c.Children.Add(chip);}
        for(double x=12;x<138;x+=5){var f=new Rectangle {Width=3,Height=6,Fill=S(0xD4,0xA5,0x3A)};At(f,x,54);c.Children.Add(f);}
        var t=Label(say("art.ram"),15,true);At(t,4,66);c.Children.Add(t);
        var why=new TextBlock {Text=say("art.ram_why"),FontSize=11,TextWrapping=TextWrapping.Wrap,Width=170,Opacity=.75};why.SetResourceReference(TextBlock.ForegroundProperty,"Text");At(why,4,86);c.Children.Add(why);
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
    // When the way changes, a device that joins slides up into place and grows in; one that leaves sinks and fades;
    // the ones that stay glide to their new place. So the person sees Yak take out another card or add the memory.
    readonly Dictionary<FrameworkElement,double> placed=new Dictionary<FrameworkElement,double>();
    void Arrange(){
        double x=6;bool any=active.Count>0;
        var wanted=new List<KeyValuePair<FrameworkElement,double>>();
        foreach(var g in parts){bool show=!any || active.Contains(g.D.Name);if(show){wanted.Add(new KeyValuePair<FrameworkElement,double>(g.Frame,x));x+=g.W+44;}else Leave(g.Frame);}
        if(useRam){wanted.Add(new KeyValuePair<FrameworkElement,double>(ram,x));x+=206;}else Leave(ram);
        if(useCpu){wanted.Add(new KeyValuePair<FrameworkElement,double>(cpu,x));x+=140;}else Leave(cpu);
        int joined=0;
        foreach(var w in wanted){
            var e=w.Key;double top=e==ram?14:e==cpu?24:4;Canvas.SetTop(e,top);
            if(!placed.ContainsKey(e)){Join(e,w.Value,joined++*0.18);}
            else if(Math.Abs(placed[e]-w.Value)>1)Glide(e,placed[e],w.Value);
            else Canvas.SetLeft(e,w.Value);
            placed[e]=w.Value;
        }
        lens.Opacity=useRam?1:0;
        At(sign,x-4,70);   // the sign stands on its own to the right of the devices, never on a frame
        Width=Math.Max(200,x+50);   // the page fits the drawing to its width
    }
    static System.Windows.Media.Animation.DoubleAnimation Move(double from,double to,double seconds,double delay=0){
        return new System.Windows.Media.Animation.DoubleAnimation(from,to,TimeSpan.FromSeconds(seconds)){BeginTime=TimeSpan.FromSeconds(delay),EasingFunction=new System.Windows.Media.Animation.BackEase {Amplitude=.35,EasingMode=System.Windows.Media.Animation.EasingMode.EaseOut}};
    }
    void Join(FrameworkElement e,double left,double delay){
        e.BeginAnimation(Canvas.LeftProperty,null);e.BeginAnimation(OpacityProperty,null);e.Visibility=Visibility.Visible;Canvas.SetLeft(e,left);
        if(still){e.Opacity=1;e.RenderTransform=null;return;}
        var lift=new TranslateTransform(0,70);var grow=new ScaleTransform(.6,.6,e.ActualWidth/2,e.ActualHeight/2);
        var both=new TransformGroup();both.Children.Add(grow);both.Children.Add(lift);e.RenderTransform=both;e.Opacity=0;
        lift.BeginAnimation(TranslateTransform.YProperty,Move(70,0,.6,delay));
        grow.BeginAnimation(ScaleTransform.ScaleXProperty,Move(.6,1,.6,delay));grow.BeginAnimation(ScaleTransform.ScaleYProperty,Move(.6,1,.6,delay));
        e.BeginAnimation(OpacityProperty,new System.Windows.Media.Animation.DoubleAnimation(0,1,TimeSpan.FromSeconds(.35)){BeginTime=TimeSpan.FromSeconds(delay)});
    }
    void Glide(FrameworkElement e,double from,double to){
        if(still){Canvas.SetLeft(e,to);return;}
        e.BeginAnimation(Canvas.LeftProperty,Move(from,to,.5));
    }
    void Leave(FrameworkElement e){
        if(!placed.ContainsKey(e)){e.Visibility=Visibility.Collapsed;return;}
        placed.Remove(e);
        if(still){e.Visibility=Visibility.Collapsed;return;}
        var sink=new TranslateTransform(0,0);e.RenderTransform=sink;
        sink.BeginAnimation(TranslateTransform.YProperty,new System.Windows.Media.Animation.DoubleAnimation(0,60,TimeSpan.FromSeconds(.4)));
        var fade=new System.Windows.Media.Animation.DoubleAnimation(1,0,TimeSpan.FromSeconds(.4));
        fade.Completed+=delegate {if(!placed.ContainsKey(e)){e.Visibility=Visibility.Collapsed;e.BeginAnimation(OpacityProperty,null);e.Opacity=1;}};
        e.BeginAnimation(OpacityProperty,fade);
    }
    public void Show(IEnumerable<string> names,string way,string now){
        active=new HashSet<string>(names ?? new string[0]);phase=now ?? "";
        useRam=way!=null && way.EndsWith("_ram");useCpu=way=="cpu";
        var inUse=parts.Where(g=>active.Contains(g.D.Name)).Select(g=>g.D.Name).ToList();
        if(useRam)inUse.Add(say("art.ram"));
        AutomationProperties.SetName(this,inUse.Count==0?say("art.idle"):String.Format(say("art.working"),String.Join(" + ",inUse)));
        foreach(var g in parts)if(active.Contains(g.D.Name))g.Frame.SetResourceReference(Border.BorderBrushProperty,"Accent");else g.Frame.BorderBrush=Brushes.Transparent;
        foreach(var b in new[]{ram,cpu})b.SetResourceReference(Border.BorderBrushProperty,"Accent");
        Arrange();Sign();if(still)Frame();
    }
    bool Busy {get {return phase=="reading" || phase=="step" || phase=="writing" || phase=="checking" || phase=="warming";}}
    // The sign above the devices says what happens now: an arrow in while loading, an eye while reading, a pen while writing,
    // a tick while answers are checked, a snowflake while cooling, an arrow out while unloading, an hourglass while waiting.
    void Sign(){
        sign.Children.Clear();
        Func<string,Shape> pen=data=>{var p=new Path {Data=Geometry.Parse(data),StrokeThickness=4,StrokeLineJoin=PenLineJoin.Round,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round};p.SetResourceReference(Shape.StrokeProperty,"Accent");return p;};
        string d=phase=="loading"?"M20,4 L20,30 M10,20 L20,30 L30,20":phase=="unloading"?"M20,30 L20,4 M10,14 L20,4 L30,14":
                 phase=="reading" || phase=="step"?"M4,18 Q20,2 36,18 Q20,34 4,18 M20,13 A5,5 0 1 1 19.9,13":phase=="writing"?"M8,32 L12,22 L30,4 L36,10 L18,28 Z":
                 phase=="checking"?"M6,18 L16,28 L34,6":phase=="cooling"?"M20,2 L20,34 M5,10 L35,26 M5,26 L35,10":
                 phase=="settling" || phase=="busy" || phase=="idle" || phase=="preparing"?"M8,4 L32,4 L20,18 L32,32 L8,32 L20,18 Z":"";
        if(d!=""){var mark=pen(d);if(phase=="cooling")mark.Stroke=new SolidColorBrush(Color.FromRgb(0x3A,0x9B,0xE0));sign.Children.Add(mark);}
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
            if(g.Scan!=null){g.Scan.Opacity=on && (phase=="reading" || phase=="step") && !still ? 0.9 : 0;if(on && (phase=="reading" || phase=="step"))Canvas.SetLeft(g.Scan,10+((t*150)%(g.W-30)));}
            // the light bar of a screen card changes colour while it works; the vents of a compute card glow warm
            if(g.Light!=null && on && Busy && !still && g.D.Display && !g.D.Integrated){var hue=(t*60)%360;g.Light.Fill=new SolidColorBrush(Hue(hue));}
            else if(g.Light!=null && g.D.Display && !g.D.Integrated)g.Light.Fill=new SolidColorBrush(g.Accent);
            for(int i=0;i<g.Vents.Count;i++)g.Vents[i].Fill=on && Busy?(Brush)S(0xFF,(byte)(0x8C+0x40*Math.Sin(t*5+i)),0x40):S(0x55,0x5C,0x66);
        }
        if(useRam && !still){double rx=Canvas.GetLeft(ram);Canvas.SetLeft(lens,rx+20+(Math.Sin(t*1.3)+1)*45);Canvas.SetTop(lens,40+Math.Cos(t*2)*8);}
        // moving marks over the sign: words rise while writing, air leaves the compute cards while they work
        // words leave the last device on the right (open space after it); air leaves a compute card through its end
        var shown=parts.Where(g=>active.Contains(g.D.Name) && g.Frame.Visibility==Visibility.Visible).ToList();
        var first=phase=="writing"?shown.LastOrDefault():shown.FirstOrDefault(g=>!g.D.Display && !g.D.Integrated);
        spawn+=.033;
        if(first!=null && !still && (phase=="writing" || Busy)){
            if(spawn>.12 && flying.Count<18){
                spawn=0;FrameworkElement mark;
                if(phase=="writing"){var e=new Ellipse {Width=7,Height=7};e.SetResourceReference(Shape.FillProperty,"Accent");mark=e;}
                else mark=new Rectangle {Width=14,Height=2,RadiusX=1,RadiusY=1,Fill=S(0xFF,0xB0,0x60,180)};
                mark.Tag=new double[]{t,Canvas.GetLeft(first.Frame)+first.W,20+((t*37)%(first.H-30))};fx.Children.Add(mark);flying.Add(mark);
            }
        }
        // cooling: blue ice cubes drift down over the cards in use and a cold wind blows across them
        if(phase=="cooling" && shown.Count>0 && !still && spawn>.1 && flying.Count<22){
            spawn=0;var on=shown[(int)(t*7)%shown.Count];double left=Canvas.GetLeft(on.Frame);
            FrameworkElement mark;
            if(((int)(t*10))%3==0){var wind=new Rectangle {Width=40,Height=3,RadiusX=1.5,RadiusY=1.5,Fill=new LinearGradientBrush(Color.FromArgb(0,0xBF,0xE9,0xFF),Color.FromArgb(220,0xBF,0xE9,0xFF),0),Tag=new double[]{t,left,14+((t*53)%(on.H-20)),2}};mark=wind;}
            else {
                var cube=new Border {Width=16,Height=16,CornerRadius=new CornerRadius(4),BorderThickness=new Thickness(1.5),BorderBrush=new SolidColorBrush(Color.FromArgb(230,255,255,255)),
                    Background=new LinearGradientBrush(Color.FromArgb(235,0xA8,0xE4,0xFF),Color.FromArgb(235,0x3A,0x9B,0xE0),45),RenderTransform=new RotateTransform(t*90%360,8,8),
                    Child=new Rectangle {Width=5,Height=3,Fill=new SolidColorBrush(Color.FromArgb(200,255,255,255)),HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(2)},
                    Tag=new double[]{t,left+20+((t*97)%Math.Max(20,on.W-40)),-10,1}};
                mark=cube;
            }
            fx.Children.Add(mark);flying.Add(mark);
        }
        foreach(var m in flying.ToList()){
            var c=m.Tag as double[];
            if(c!=null && c.Length==4){
                double cold=t-c[0];if(cold>2.2 || still || phase!="cooling"){fx.Children.Remove(m);flying.Remove(m);continue;}
                if(c[3]==1){At(m,c[1]+Math.Sin(cold*3)*4,c[2]+cold*55);((RotateTransform)m.RenderTransform).Angle+=3;m.Opacity=cold<1.6?1:(2.2-cold)/.6;}
                else {At(m,c[1]+cold*100,c[2]);m.Opacity=1-cold/2.2;}
                continue;
            }
            var s=(double[])m.Tag;double age=t-s[0];if(age>1.4 || still){fx.Children.Remove(m);flying.Remove(m);continue;}
            bool dot=m is Ellipse;At(m,s[1]+age*(dot?20:22),dot?s[2]-age*45+Math.Sin(age*7)*3:s[2]);m.Opacity=1-age/1.4;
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
