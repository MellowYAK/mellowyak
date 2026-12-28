// User-facing text must use translation keys only, including English. Edit language resources first.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Forms=System.Windows.Forms;
using IoPath=System.IO.Path;

// A character is a folder: character.json with its places, and one picture for each part. No character needs code of its own.
// characters\NAME\ holds the parts, hands\ and props\ in it what the hands show and hold, views\SIDE\ the same from another side, characters\NAME\outfits\OUTFIT\ holds only the parts that look different, wear\head, wear\neck and wear\face what it can put on.
sealed partial class Yak {
    static readonly string[] PartOrder={"leg_left_upper","leg_left_lower","leg_right_upper","leg_right_lower","torso","arm_left_upper","arm_left_lower","arm_right_upper","arm_right_lower","hood","head","eyes","pupils","closed","brows","smile","talk","wow","sad","fringe","glasses"};
    static readonly string[] PartsNeeded=PartOrder.Where(p=>Array.IndexOf(new[]{"hood","brows","talk","wow","sad","fringe","glasses"},p)<0).ToArray();
    static readonly string[] FaceParts={"eyes","pupils","closed","brows","smile","talk","wow","sad","glasses"};
    const string Kid="kid",Older="older";
    static readonly string[] WearPlaces={"head","neck","face","hand"};
    string characterId="yak",outfitId="";readonly Dictionary<string,string> wearing=new Dictionary<string,string>();
    Puppet puppet;long greetUntil=-1;
    readonly ComboBox characterBox=new ComboBox {MinHeight=40},actBox=new ComboBox {MinHeight=40};readonly StackPanel moving=new StackPanel(),wearPanel=new StackPanel(),outfitPanel=new StackPanel();
    readonly TextBlock characterNote=new TextBlock {TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4,4,4,4)};
    readonly StackPanel dressing=new StackPanel();
    readonly List<Tuple<Image,ImageSource,Mood>> portraits=new List<Tuple<Image,ImageSource,Mood>>();
    bool fillingCharacters;
    string CharacterPath {get{return IoPath.Combine(home,"character.txt");}}
    static string unpacked;
    // The characters that come with the program travel inside it and are unpacked once for each version.
    static string Shipped(string name){
        if(unpacked==null){
            string root=IoPath.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"HeyYak","shipped");unpacked=root;
            try{using(var stream=typeof(Yak).Assembly.GetManifestResourceStream("characters.zip")){
                string mark=IoPath.Combine(root,"mark.txt"),now;using(var sum=System.Security.Cryptography.SHA256.Create())now=BitConverter.ToString(sum.ComputeHash(stream));stream.Position=0;
                if(!File.Exists(mark) || File.ReadAllText(mark)!=now){
                    if(Directory.Exists(root))Directory.Delete(root,true);
                    using(var zip=new ZipArchive(stream,ZipArchiveMode.Read))foreach(var e in zip.Entries){if(e.Name.Length==0)continue;string to=IoPath.Combine(root,e.FullName.Replace('/','\\'));Directory.CreateDirectory(IoPath.GetDirectoryName(to));File.WriteAllBytes(to,Bytes(e));}
                    File.WriteAllText(mark,now);
                }
            }}catch(IOException){}catch(UnauthorizedAccessException){}
        }
        return IoPath.Combine(unpacked,name);
    }

    // A value that moves to its goal softly and settles without shaking.
    sealed class Soft {
        public double At;double speed;
        public double To(double goal,double seconds,double pull){for(double left=seconds;left>1e-6;){double part=Math.Min(.008,left);left-=part;speed+=(pull*pull*(goal-At)-1.7*pull*speed)*part;At+=speed*part;}return At;}
        public void Jump(double goal){At=goal;speed=0;}
    }
    // What the body does, told in places and not in angles, so that every character can do it whatever its size. The list stands in actions.json.
    public sealed class Act {
        public double seconds {get;set;} public string left {get;set;} public string right {get;set;} public string left_shape {get;set;} public string right_shape {get;set;} public string prop {get;set;} public double prop_size {get;set;} public double[] prop_shift {get;set;} public bool prop_level {get;set;}
        // A laptop is no thing in one hand: it stands on its own before the body. desk is its place, desk_open how far the lid is up, desk_layer whether it is behind the body, under the hands or before them. sit bends the legs, ease below 1 makes the arms slower.
        public double[] desk {get;set;} public double desk_open {get;set;} public string desk_layer {get;set;} public double[] sit {get;set;} public double ease {get;set;} public bool left_over {get;set;}
        // Degrees by which the brows bend: above 0 inwards and down, angry; below 0 hurt.
        public double frown {get;set;}
        public double[] left_swing {get;set;} public double[] right_swing {get;set;} public double prop_turn {get;set;} public double nod {get;set;} public double nod_swing {get;set;} public double nod_speed {get;set;} public double drop {get;set;} public double turn {get;set;} public double turn_swing {get;set;}
        public double brow {get;set;} public double[] look {get;set;} public string mouth {get;set;} public double hop {get;set;} public double step {get;set;} public double sway {get;set;} public string view {get;set;} public bool hidden {get;set;} public Dictionary<string,string> name {get;set;}
    }
    sealed class Stance {public Act act;public long now,since;public double gazeX,gazeY,beat,closure,energy=1;public bool asleep,wondering,still,follows;public int sour;}

    sealed class Puppet : Canvas {
        const double Tall=174;const int Sharp=620;
        // One arm: two bones and a hand. The place of the hand decides how the bones lie.
        sealed class Arm {
            public readonly Canvas all=new Canvas(),grip=new Canvas();public Image hand,thing;public double side,upper,lower,upperRest,lowerRest;public Point shoulder,elbow,wrist;
            public readonly RotateTransform high=new RotateTransform(),low=new RotateTransform(),wristTurn=new RotateTransform();public readonly TranslateTransform lowShift=new TranslateTransform(),handShift=new TranslateTransform();
            public readonly Soft x=new Soft(),y=new Soft();public string shape="",prop="";public bool far;public double palm;public readonly Soft more=new Soft();
        }
        readonly string folder,outfit;readonly Func<string,string,string> thingFile;
        readonly Dictionary<string,Image> parts=new Dictionary<string,Image>();readonly Dictionary<string,ImageSource> small=new Dictionary<string,ImageSource>();
        readonly Dictionary<string,Point> spots=new Dictionary<string,Point>();readonly Arm[] arms=new Arm[2];readonly List<string> order=new List<string>();readonly bool sideways;
        readonly Canvas upper=new Canvas(),head=new Canvas(),face=new Canvas();
        readonly RotateTransform[] hips={new RotateTransform(),new RotateTransform()},knees={new RotateTransform(),new RotateTransform()};
        readonly ScaleTransform breathing=new ScaleTransform();readonly RotateTransform leaning=new RotateTransform(),nodding=new RotateTransform();
        readonly TranslateTransform hopping=new TranslateTransform(),headShift=new TranslateTransform(),faceShift=new TranslateTransform(),muzzleShift=new TranslateTransform(),mouthShift=new TranslateTransform(),hairShift=new TranslateTransform(),look=new TranslateTransform(),browShift=new TranslateTransform();
        readonly Soft nod=new Soft(),turn=new Soft(),drop=new Soft(),browUp=new Soft(),lean=new Soft(),stride=new Soft();
        ImageSource held;double heldSize;
        Canvas desk;Image table;readonly TranslateTransform tableShift=new TranslateTransform();readonly RotateTransform tableTurn=new RotateTransform();readonly Soft tableSeen=new Soft();readonly ScaleTransform lid=new ScaleTransform();readonly TranslateTransform deskShift=new TranslateTransform();readonly Soft deskX=new Soft(),deskY=new Soft(),deskOpen=new Soft(),deskSeen=new Soft();
        readonly ScaleTransform[] thighs={new ScaleTransform(),new ScaleTransform()},shins={new ScaleTransform(),new ScaleTransform()};readonly TranslateTransform[] shinShift={new TranslateTransform(),new TranslateTransform()};readonly Soft[] sitting={new Soft(),new Soft(),new Soft(),new Soft()};
        static readonly double[] Standing={0,1,0,1};
        readonly double k,travelX,travelY,handScale;double lidTop,lidBottom;long last=-1;
        static double Number(object value){return Convert.ToDouble(value,System.Globalization.CultureInfo.InvariantCulture);}
        static double[] Two(object value){return ((System.Collections.IEnumerable)value).Cast<object>().Take(2).Select(Number).ToArray();}
        internal static BitmapSource Load(string file,int height){
            var bitmap=new BitmapImage();using(var stream=new MemoryStream(File.ReadAllBytes(file))){bitmap.BeginInit();bitmap.CacheOption=BitmapCacheOption.OnLoad;if(height>0)bitmap.DecodePixelHeight=height;bitmap.StreamSource=stream;bitmap.EndInit();}
            bitmap.Freeze();return bitmap;
        }
        static Image Picture(ImageSource source,double w,double h){var image=new Image {Source=source,Width=w,Height=h,Stretch=Stretch.Fill};RenderOptions.SetBitmapScalingMode(image,BitmapScalingMode.HighQuality);return image;}
        internal Puppet(string folder,string outfit,Dictionary<string,string> wear,Func<string,string,string> thingFile){
            this.folder=folder;this.outfit=outfit;this.thingFile=thingFile;sideways=IoPath.GetFileName(folder)=="side";
            var plan=new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(File.ReadAllText(IoPath.Combine(folder,"character.json")));
            var size=Two(plan["canvas"]);k=Tall/size[1];Width=size[0]*k;Height=Tall;IsHitTestVisible=false;
            foreach(var one in (Dictionary<string,object>)plan["points"]){var at=Two(one.Value);spots[one.Key]=new Point(at[0]*k,at[1]*k);}
            var travel=Two(plan["eye_travel"]);travelX=travel[0]*k;travelY=travel[1]*k;handScale=k*(plan.ContainsKey("hand_scale")?Number(plan["hand_scale"]):1);
            if(plan.ContainsKey("draw_order"))order=((System.Collections.IEnumerable)plan["draw_order"]).Cast<object>().Select(Convert.ToString).ToList();
            foreach(var name in PartOrder.OrderBy(p=>p.StartsWith("leg_")?order.IndexOf(p):100)){
                string dressed=outfit.Length==0?"":IoPath.Combine(outfit,name+".png"),plain=IoPath.Combine(folder,name+".png"),file=dressed.Length>0 && File.Exists(dressed)?dressed:plain;
                if(!File.Exists(file)){if(PartsNeeded.Contains(name))throw new FileNotFoundException(name);continue;}
                var image=Picture(Load(file,Sharp),Width,Height);parts[name]=image;
                if(name.StartsWith("leg_"))Children.Add(image);
                else if(name.StartsWith("arm_")){}
                else if(name=="fringe"){head.Children.Add(face);head.Children.Add(image);}
                else if(name=="head"){head.Children.Add(image);if(!sideways && spots.ContainsKey("mouth") && (File.Exists(IoPath.Combine(folder,"smile.png"))))head.Children.Add(Muzzle(image.Source));}
                else if(name=="pupils"){var inside=new Canvas {Width=Width,Height=Height,OpacityMask=new ImageBrush(parts["eyes"].Source){Stretch=Stretch.Fill,ViewportUnits=BrushMappingMode.Absolute,Viewport=new Rect(0,0,Width,Height)}};inside.Children.Add(image);face.Children.Add(inside);}
                else if(FaceParts.Contains(name))face.Children.Add(image);
                else{upper.Children.Add(image);SetZIndex(image,name=="hood"?25:10);}
            }
            if(!head.Children.Contains(face))head.Children.Add(face);
            // Hair falls behind the glasses, so the glasses go on top of it.
            if(parts.ContainsKey("glasses") && parts.ContainsKey("fringe")){face.Children.Remove(parts["glasses"]);head.Children.Add(parts["glasses"]);parts["glasses"].RenderTransform=faceShift;}
            foreach(var one in wear)if(one.Key=="hand"){held=Load(one.Value,480);string wide=IoPath.ChangeExtension(one.Value,".txt");double points;heldSize=(File.Exists(wide) && Double.TryParse(File.ReadAllText(wide),out points)?points:1000)/400;}else Wear(one.Key,one.Value);
            for(int i=0;i<2;i++){Bones(i);Leg(i);}
            upper.Children.Add(head);SetZIndex(head,30);Children.Add(upper);
            Point feet=spots["feet"],neck=spots["neck"];leaning.CenterX=breathing.CenterX=feet.X;leaning.CenterY=breathing.CenterY=feet.Y;nodding.CenterX=neck.X;nodding.CenterY=neck.Y;
            Join(this,leaning,hopping);Join(upper,breathing);Join(head,nodding,headShift);face.RenderTransform=faceShift;
            if(parts.ContainsKey("fringe"))parts["fringe"].RenderTransform=hairShift;if(parts.ContainsKey("brows"))Brows();
            parts["pupils"].RenderTransform=look;if(!sideways)foreach(var one in new[]{"smile","talk","wow","sad"})if(parts.ContainsKey(one))parts[one].RenderTransform=mouthShift;Lids();
        }
        // Nose and muzzle are painted on the head. They get a layer of their own with a soft edge, so that they move with the face and, being nearest, a little further than it.
        Image Muzzle(ImageSource head){
            var image=Picture(head,Width,Height);Point mouth=spots["mouth"];var middle=new Point(mouth.X,mouth.Y-35*k);
            var soft=new RadialGradientBrush {MappingMode=BrushMappingMode.Absolute,Center=middle,GradientOrigin=middle,RadiusX=165*k,RadiusY=110*k};
            soft.GradientStops.Add(new GradientStop(Colors.Black,0));soft.GradientStops.Add(new GradientStop(Colors.Black,.64));soft.GradientStops.Add(new GradientStop(Colors.Transparent,1));soft.Freeze();
            image.OpacityMask=soft;image.RenderTransform=muzzleShift;return image;
        }
        // The brows are one picture. Each half turns about its own middle, so that they can look angry or hurt.
        readonly RotateTransform[] browTurn={new RotateTransform(),new RotateTransform()};readonly Soft frown=new Soft();
        void Brows(){
            var all=parts["brows"];double middle=spots["eyes"].X;var other=Picture(all.Source,Width,Height);((Panel)all.Parent).Children.Insert(((Panel)all.Parent).Children.IndexOf(all),other);
            all.Clip=new RectangleGeometry(new Rect(0,0,middle,Height));other.Clip=new RectangleGeometry(new Rect(middle,0,Width-middle,Height));
            for(int i=0;i<2;i++){browTurn[i].CenterX=middle+(i==0?-1:1)*76*k;browTurn[i].CenterY=354*k;Join(i==0?all:other,browTurn[i],browShift);}
        }
        static void Join(UIElement item,params Transform[] all){var group=new TransformGroup();foreach(var one in all)group.Children.Add(one);item.RenderTransform=group;}
        static double Angle(Point from,Point to){return Math.Atan2(to.Y-from.Y,to.X-from.X)*180/Math.PI;}
        void Bones(int i){
            string name=i==0?"left":"right";var a=arms[i]=new Arm {side=i==0?-1:1,shoulder=spots["shoulder_"+name],elbow=spots["elbow_"+name],wrist=spots["wrist_"+name]};
            a.upper=(a.elbow-a.shoulder).Length;a.lower=(a.wrist-a.elbow).Length;a.upperRest=Angle(a.shoulder,a.elbow);a.lowerRest=Angle(a.elbow,a.wrist);
            a.far=order.IndexOf("torso")>order.IndexOf("arm_"+name+"_upper") && order.Count>0;
            var high=parts["arm_"+name+"_upper"];var low=parts["arm_"+name+"_lower"];a.high.CenterX=a.shoulder.X;a.high.CenterY=a.shoulder.Y;high.RenderTransform=a.high;a.low.CenterX=a.elbow.X;a.low.CenterY=a.elbow.Y;Join(low,a.low,a.lowShift);
            // Hands and things are drawn once, for the hand on the left of the picture. The other hand is their mirror.
            double hand=400*handScale;a.palm=hand*.36;a.thing=Picture(null,hand,hand);a.hand=Picture(null,hand,hand);SetLeft(a.thing,-hand/2);SetTop(a.thing,-hand*.1);SetLeft(a.hand,-hand/2);SetTop(a.hand,-hand*.1);a.thing.RenderTransformOrigin=new Point(.5,.5);
            a.grip.Children.Add(a.hand);a.grip.Children.Add(a.thing);Join(a.grip,new ScaleTransform(i==0?1:-1,1),a.wristTurn,a.handShift);
            a.all.Children.Add(high);a.all.Children.Add(a.grip);a.all.Children.Add(low);upper.Children.Add(a.all);SetZIndex(a.all,20);
        }
        void Leg(int i){
            string name=i==0?"left":"right";Point hip=spots["hip_"+name],knee=spots["knee_"+name];hips[i].CenterX=hip.X;hips[i].CenterY=hip.Y;knees[i].CenterX=knee.X;knees[i].CenterY=knee.Y;
            thighs[i].CenterY=hip.Y;shins[i].CenterY=knee.Y;
            Join(parts["leg_"+name+"_upper"],thighs[i],hips[i]);Join(parts["leg_"+name+"_lower"],shins[i],knees[i],shinShift[i],hips[i]);
        }
        // Things to wear are drawn on the same canvas as the body, in the place where they sit, so they need no numbers.
        void Wear(string place,string file){
            var image=Picture(Load(file,Sharp),Width,Height);
            if(place=="neck"){
                // What goes around the neck lies over the clothes and behind the chin. What hangs in front, such as a tie, lies before everything.
                string layer=IoPath.ChangeExtension(file,".txt");bool around=File.Exists(layer) && File.ReadAllText(layer).Trim()=="around";
                image.RenderTransform=hairShift;upper.Children.Add(image);SetZIndex(image,around?27:34);
            }
            else if(place=="face"){image.RenderTransform=faceShift;if(Has("glasses"))parts["glasses"].Visibility=Visibility.Collapsed;head.Children.Add(image);}
            else{image.RenderTransform=hairShift;head.Children.Add(image);}
        }
        // Where the closed lids stand in their picture, so that they can come down over the eye instead of jumping.
        void Lids(){
            var plain=new FormatConvertedBitmap((BitmapSource)parts["closed"].Source,PixelFormats.Bgra32,null,0);int w=plain.PixelWidth,h=plain.PixelHeight,top=h,bottom=0;var data=new byte[w*4*h];plain.CopyPixels(data,w*4,0);
            for(int y=0;y<h;y++)for(int x=0;x<w;x++)if(data[(y*w+x)*4+3]>40){top=Math.Min(top,y);bottom=Math.Max(bottom,y);}
            if(top>bottom)top=bottom=0;lidTop=top*Height/h;lidBottom=(bottom+1)*Height/h;
        }
        bool Has(string part){return parts.ContainsKey(part);}
        ImageSource Small(string kind,string name){
            if(name.Length==0)return null;string key=kind+"/"+name;ImageSource ready;if(small.TryGetValue(key,out ready))return ready;
            string file=thingFile(kind,name);return small[key]=file==null?null:Load(file,240);
        }
        // Where a hand goes. Every place is counted from the character's own joints.
        Point Place(Arm a,string where){
            double s=a.side,all=a.upper+a.lower;Point neck=spots["neck"],mouth=spots["mouth"],o=a.shoulder;
            switch(where){
                case "behind":return new Point(neck.X+s*all*.1,o.Y+all*.5);
                case "pocket":return new Point(o.X+s*all*.06,o.Y+all*.86);
                case "carry":return new Point(o.X+s*all*.3,o.Y+all*.74);
                case "hip":return new Point(o.X+s*all*.08,o.Y+all*.7);
                case "mouth":return new Point(mouth.X+s*all*.16,mouth.Y+all*.12);
                case "chin":return new Point(mouth.X+s*all*.12,mouth.Y+all*.3);
                case "ear":return new Point(neck.X+s*all*.78,spots["eyes"].Y+all*.12);
                case "eyes":return new Point(spots["eyes"].X+s*all*.3,spots["eyes"].Y);
                case "head":return new Point(neck.X+s*all*.42,spots["hat"].Y);
                case "knock":return new Point(neck.X+s*all*.34,o.Y+all*.3);
                case "chest":return new Point(neck.X+s*all*.08,o.Y+all*.34);
                case "front":return new Point(neck.X+s*all*.24,o.Y+all*.56);
                case "up":return new Point(o.X+s*all*.56,o.Y-all*.72);
                case "side":return new Point(o.X+s*all*.96,o.Y-all*.06);
                default:return new Point(o.X+s*all*.2,o.Y+all*.95);
            }
        }
        void Reach(Arm a,Act act,string where,string shape,string prop,double propTurn,double[] swing,double t,double seconds,bool jump){
            // A thing that was given to it stays in the hand, unless the movement needs that hand.
            bool carries=held!=null && a.side<0 && String.IsNullOrEmpty(prop) && Array.IndexOf(Resting,where??"down")>=0;if(carries){where="carry";shape="hold";prop="*";}
            where=where??"down";if(outfit.Length>0 && shape=="none"){shape="fist";where=where=="pocket"?"hip":where;}double all=a.upper+a.lower,touch=Array.IndexOf(Touching,where)>=0?a.palm:0;if(jump)a.more.Jump(touch);else a.more.To(touch,seconds,11);double low=a.lower+a.more.At;Point goal=Place(a,where);
            if(swing!=null && swing.Length>2 && !jump){goal.X+=a.side*swing[0]*all*Math.Sin(t*swing[2]*Math.PI);goal.Y+=swing[1]*all*Math.Sin(t*swing[2]*Math.PI);}
            double quick=13*(act.ease>0?act.ease:1);if(jump){a.x.Jump(goal.X);a.y.Jump(goal.Y);}else{a.x.To(goal.X,seconds,quick);a.y.To(goal.Y,seconds,quick);}
            var hand=new Point(a.x.At,a.y.At);var way=hand-a.shoulder;double far=Math.Max(Math.Abs(a.upper-low)+.5,Math.Min((a.upper+low)*.998,way.Length)),basis=Math.Atan2(way.Y,way.X),inner=Math.Acos(Math.Max(-1,Math.Min(1,(a.upper*a.upper+far*far-low*low)/(2*a.upper*far))));
            // Of the two ways an elbow can bend, the one that points away from the body and down.
            Point elbow=new Point();double best=double.MinValue,first=0;foreach(var bend in new[]{basis+inner,basis-inner}){var p=new Point(a.shoulder.X+a.upper*Math.Cos(bend),a.shoulder.Y+a.upper*Math.Sin(bend));double worth=(sideways?1:a.side)*p.X+.8*p.Y;if(worth>best){best=worth;elbow=p;first=bend;}}
            var end=new Point(a.shoulder.X+far*Math.Cos(basis),a.shoulder.Y+far*Math.Sin(basis));double second=Angle(elbow,end);end=elbow+(end-elbow)*(a.lower/low);
            a.high.Angle=first*180/Math.PI-a.upperRest;a.low.Angle=second-a.lowerRest;a.lowShift.X=elbow.X-a.elbow.X;a.lowShift.Y=elbow.Y-a.elbow.Y;
            a.wristTurn.Angle=second-90;a.handShift.X=end.X;a.handShift.Y=end.Y;
            shape=shape??"relaxed";if(shape!=a.shape){a.shape=shape;a.hand.Source=shape=="none"?null:Small("hands",shape)??Small("hands","relaxed");}
            prop=prop??"";if(prop!=a.prop){a.prop=prop;a.thing.Source=prop=="*"?held:Small("props",prop);}
            double large=prop=="*"?heldSize:act.prop_size>0?act.prop_size:1.5;var shift=new TranslateTransform();
            if(prop!="*" && act.prop_shift!=null){double w=a.wristTurn.Angle*Math.PI/180,sx=-a.side*act.prop_shift[0]*all,sy=act.prop_shift[1]*all;shift.X=(sx*Math.Cos(w)+sy*Math.Sin(w))*(a.side>0?-1:1);shift.Y=-sx*Math.Sin(w)+sy*Math.Cos(w);}
            Join(a.thing,new ScaleTransform(large,large),new RotateTransform(prop=="*" || act.prop_level?a.side*a.wristTurn.Angle+propTurn:propTurn),shift);
            SetZIndex(a.all,where=="behind" || a.far?5:act.left_over && a.side<0?46:act.desk!=null?28:hand.Y<spots["neck"].Y+all*.12?40:28);
        }
        void Desk(Act act,double seconds,bool jump){
            bool shown=act.desk!=null;if(desk==null){if(!shown)return;double w=arms[1].upper+arms[1].lower;w*=1.72;desk=new Canvas();
                var top=Picture(Small("props","laptop_lid"),w,w);lid.CenterY=w*.735;top.RenderTransform=lid;desk.Children.Add(top);desk.Children.Add(Picture(Small("props","laptop_base"),w,w));SetLeft(desk,spots["neck"].X-w/2);SetTop(desk,arms[0].shoulder.Y-w*.3);desk.RenderTransform=deskShift;upper.Children.Add(desk);jump=true;}
            double all=arms[1].upper+arms[1].lower,ease=act.ease>0?act.ease:1;
            if(shown){
                bool fresh=jump || deskSeen.At<.05;
                foreach(var one in new[]{Tuple.Create(deskX,act.desk[0]*all),Tuple.Create(deskY,act.desk[1]*all),Tuple.Create(deskOpen,Math.Max(.07,act.desk_open))}){if(fresh)one.Item1.Jump(one.Item2);else one.Item1.To(one.Item2,seconds,9*ease);}
                SetZIndex(desk,act.desk_layer=="back"?4:act.desk_layer=="hand"?26:45);
            }
            if(jump)deskSeen.Jump(shown?1:0);else deskSeen.To(shown?1:0,seconds,14);
            deskShift.X=deskX.At;deskShift.Y=deskY.At;lid.ScaleY=deskOpen.At;desk.Opacity=Math.Max(0,Math.Min(1,deskSeen.At));
        }
        // He sits at a small table. Its front hides the legs, and it stays where it stands while he breathes and leans.
        void Table(Act act,double seconds,bool jump){
            bool wanted=act.sit!=null && act.desk!=null;if(table==null){if(!wanted)return;double w=1000*k;table=Picture(Small("props","table"),w,w*.33);SetLeft(table,spots["neck"].X-w/2);SetZIndex(table,44);tableTurn.CenterX=spots["feet"].X-spots["neck"].X+w/2;Join(table,tableShift,tableTurn);upper.Children.Add(table);jump=jump || last<0;}
            if(jump)tableSeen.Jump(wanted?1:0);else tableSeen.To(wanted?1:0,seconds,wanted?4.5:12);
            double floor=spots["feet"].Y+12*k-table.Height;SetTop(table,floor);tableTurn.CenterY=table.Height;
            tableShift.Y=-hopping.Y+(1-tableSeen.At)*26*k;tableTurn.Angle=-leaning.Angle;table.Opacity=Math.Max(0,Math.Min(1,tableSeen.At*1.6-.3));
        }
        static readonly string[] Resting={"down","pocket","hip","behind"};
        static readonly string[] Touching={"mouth","chin","ear","eyes","head","chest"};
        internal void Move(Stance p){
            var act=p.act;double seconds=last<0?0:Math.Min(.25,(p.now-last)/1000.0),t=p.now/1000.0;bool jump=last<0 || p.still;last=p.now;
            bool talking=p.beat>.18;double breath=p.still?0:Math.Sin(t*(p.asleep?1.1:1.9))*p.energy,s=p.since/1000.0;
            double x=p.follows || act.look==null?p.gazeX:act.look[0],y=p.follows || act.look==null?p.gazeY:act.look[1],closed=p.asleep?1:p.closure;
            double nodTo=act.nod+(p.still?0:act.nod_swing*Math.Sin(t*(act.nod_speed>0?act.nod_speed:1.4)))+(p.follows?3.2*p.gazeX:0),dropTo=act.drop+(p.follows?1.6*p.gazeY:0),turnTo=act.turn+(p.still?0:act.turn_swing*Math.Sin(s*2.6))+(p.follows?p.gazeX:0),browTo=act.brow,leanTo=(p.still?0:.7*Math.Sin(t*.62)*p.energy+act.sway*Math.Sin(t*4.2));
            string mouth=act.mouth??"smile";if(p.wondering){mouth="wow";browTo=-2.6;}if(talking){mouth="talk";browTo-=1.2*p.beat;}if(p.asleep){nodTo=7;dropTo=4;turnTo=leanTo=0;mouth="smile";}if(p.sour>0 && !talking && !p.asleep && act.frown==0){mouth="sad";browTo+=p.sour==2?1.6:-.6;}if(!Has(mouth))mouth="smile";
            double frownTo=act.frown!=0?act.frown:p.asleep?0:p.sour==2?15:p.sour==1?-13:0;if(jump)frown.Jump(frownTo);else frown.To(frownTo,seconds,12);browTurn[0].Angle=frown.At;browTurn[1].Angle=-frown.At;
            foreach(var one in new[]{Tuple.Create(nod,nodTo,10.0),Tuple.Create(turn,turnTo,11.0),Tuple.Create(drop,dropTo,11.0),Tuple.Create(browUp,browTo,16.0),Tuple.Create(lean,leanTo,9.0),Tuple.Create(stride,act.step,8.0)}){if(jump)one.Item1.Jump(one.Item2);else one.Item1.To(one.Item2,seconds,one.Item3);}
            breathing.ScaleY=1+.009*breath;breathing.ScaleX=1-.004*breath;leaning.Angle=lean.At;hopping.Y=p.still?0:-act.hop*Math.Abs(Math.Sin(s*5.5))*(act.seconds>0?1:Math.Exp(-s*1.6));
            nodding.Angle=nod.At;headShift.X=1.4*turn.At;headShift.Y=drop.At;
            // The face moves further than the head, and the hair less than the face: that is what makes a flat picture seem to turn.
            faceShift.X=2.6*turn.At;faceShift.Y=.5*drop.At;muzzleShift.X=4*turn.At;muzzleShift.Y=1.1*drop.At;mouthShift.X=muzzleShift.X-faceShift.X;mouthShift.Y=muzzleShift.Y-faceShift.Y;hairShift.X=1.5*turn.At;hairShift.Y=.2*drop.At;
            if(act.turn_swing!=0 && !p.still)x+=act.turn_swing*Math.Sin(s*2.6+.35);double far=Math.Max(1,Math.Sqrt(x*x+y*y));look.X=travelX*x/far;look.Y=travelY*y/far;browShift.Y=browUp.At;
            Reach(arms[0],act,act.left,act.left_shape,null,0,act.left_swing,t,seconds,jump);Reach(arms[1],act,act.right,act.right_shape,act.prop,act.prop_turn,act.right_swing,t,seconds,jump);
            Desk(act,seconds,jump);
            var sit=act.sit!=null && act.sit.Length>3 && !sideways?act.sit:Standing;for(int i=0;i<4;i++)if(jump)sitting[i].Jump(sit[i]);else sitting[i].To(sit[i],seconds,5);
            for(int i=0;i<2;i++){double phase=Math.Sin(t*6.5+(i==0?0:Math.PI));hips[i].Angle=stride.At*phase;knees[i].Angle=sideways?-stride.At*1.5*Math.Max(0,Math.Cos(t*6.5+(i==0?0:Math.PI))):stride.At*.9*Math.Max(0,-phase)*(i==0?-1:1);
                double thigh=(spots[i==0?"knee_left":"knee_right"].Y-hips[i].CenterY),shin=spots["feet"].Y-knees[i].CenterY,out_=i==0?1:-1;hips[i].Angle+=out_*sitting[0].At;knees[i].Angle-=out_*sitting[2].At;thighs[i].ScaleY=sitting[1].At;shins[i].ScaleY=sitting[3].At;shinShift[i].Y=thigh*(sitting[1].At-1);
                // The body comes down by as much as the bent legs are shorter, so the shoes stay on the ground.
                if(i==0)hopping.Y+=thigh+shin-thigh*sitting[1].At*Math.Cos(sitting[0].At*Math.PI/180)-shin*sitting[3].At*Math.Cos((sitting[0].At-sitting[2].At)*Math.PI/180);}
            Table(act,seconds,jump);
            foreach(var one in new[]{"smile","talk","wow","sad"})if(Has(one))parts[one].Opacity=one==mouth?1:0;
            var lids=parts["closed"];lids.Opacity=closed>.04?1:0;lids.Clip=new RectangleGeometry(new Rect(0,0,Width,lidTop+(lidBottom-lidTop)*Math.Min(1,closed)));
        }
        internal BitmapSource Still(Act act,double height){
            Move(new Stance {act=act,now=1,still=true});double scale=height*2/Tall;Measure(new Size(Width,Height));Arrange(new Rect(0,0,Width,Height));UpdateLayout();
            var picture=new RenderTargetBitmap((int)(Width*scale),(int)(Tall*scale),96*scale,96*scale,PixelFormats.Pbgra32);picture.Render(this);picture.Freeze();return picture;
        }
    }

    // ---- what it does ----
    static Dictionary<string,Act> acts;string doing="";long doingSince;string shownAct="";long shownSince;readonly Dictionary<string,Puppet> views=new Dictionary<string,Puppet>();
    static Dictionary<string,Act> Acts {get{
        if(acts==null)using(var reader=new StreamReader(typeof(Yak).Assembly.GetManifestResourceStream("actions.json")))acts=new JavaScriptSerializer().Deserialize<Dictionary<string,Act>>(reader.ReadToEnd());
        return acts;
    }}
    // Small things it does by itself while it waits, so that it never stands like a picture.
    static readonly string[] Whims={"look_around","shift_weight","hands_behind","hands_on_hips","scratch_head","fix_glasses","stretch"};readonly Random chance=new Random();long nextWhim;
    /// <summary>Starts a movement by its name, such as brush_teeth. An unknown name changes nothing and the answer is false.</summary>
    bool Perform(string name){if(puppet==null || !Acts.ContainsKey(name))return false;doing=name;doingSince=motionTime.ElapsedMilliseconds;if(mood==Mood.Rest)elapsed.Restart();Draw();return true;}
    // While he works he has something to do. The scenes stand in scenes.json: each is a row of movements, every one with the words he says to it. "reads" is for looking closely, "after" keeps a scene for tasks that take longer. A new scene needs no code.
    public sealed class Scene {public string name {get;set;} public string[][] steps {get;set;} public bool reads {get;set;} public double after {get;set;} public bool opens {get;set;}}
    static List<Scene> scenes;Scene scene;int sceneStep;readonly Queue<string> sceneLast=new Queue<string>();string busyAct="",busySays="";long busyUntil;
    static List<Scene> Scenes {get{
        if(scenes==null)using(var reader=new StreamReader(typeof(Yak).Assembly.GetManifestResourceStream("scenes.json")))scenes=new JavaScriptSerializer().Deserialize<List<Scene>>(reader.ReadToEnd());
        return scenes;
    }}
    void ForgetScene(){scene=null;busyAct=busySays="";busyUntil=0;}
    string BusyAct(long now,Mood shown){
        bool reads=steps.Count>0 && steps[steps.Count-1].look && steps[steps.Count-1].state==0;
        bool turns=scene!=null && reads && !scene.reads;
        if(scene!=null && !turns && now<busyUntil)return busyAct;
        if(scene==null || turns || ++sceneStep>=scene.steps.Length){
            double spent=(DateTime.UtcNow-taskStart).TotalSeconds;
            var fits=Scenes.Where(x=>spent>=x.after && (!reads || x.reads) && x.steps.All(y=>Acts.ContainsKey(y[0]))).ToList();
            // A task begins with the computer coming out: the pointer sets out when it is open.
            if(scene==null && !reads && fits.Any(x=>x.opens))fits=fits.Where(x=>x.opens).ToList();
            var fresh=fits.Where(x=>!sceneLast.Contains(x.name)).ToList();if(fresh.Count>0)fits=fresh;
            if(fits.Count==0)return busyAct=ActOf(shown);
            scene=fits[chance.Next(fits.Count)];sceneStep=0;sceneLast.Enqueue(scene.name);while(sceneLast.Count>4)sceneLast.Dequeue();
        }
        busyAct=scene.steps[sceneStep][0];busySays=scene.steps[sceneStep][1];double lasts=Acts[busyAct].seconds;busyUntil=now+(long)((lasts>0?lasts:4)*1000);return busyAct;
    }
    static string ActOf(Mood mood){return "mood_"+mood.ToString().ToLowerInvariant();}
    void MovePuppet(long now,Mood shown,bool asleep,bool wondering,bool follows,double beat,double closure,double energy,bool reduced){
        if(shown!=Mood.Rest || asleep || reduced || follows && curiousActive || nextWhim==0)nextWhim=now+9000+chance.Next(14000);
        else if(doing.Length==0 && now>nextWhim && idleEnergy.Value>0){var wishes=Hurt?SourWhims:Whims;string wish=wishes[chance.Next(wishes.Length)];doing=wish;doingSince=now;nextWhim=now+(long)((Acts[wish].seconds+12+chance.Next(22))*1000*50/Math.Max(15,idleEnergy.Value));}
        if(doing.Length>0 && now-doingSince>=Acts[doing].seconds*1000)doing="";
        string name=doing.Length>0 && (shown==Mood.Rest || shown==Mood.Happy)?doing:!reduced && (shown==Mood.Think || shown==Mood.Work) && child!=null?BusyAct(now,shown):now<greetUntil && shown==Mood.Rest && !Hurt?"wave":shown==Mood.Happy && Hurt?"grudging":shown==Mood.Sigh && Acts.ContainsKey(sighAct)?sighAct:ActOf(shown);
        if(name!=shownAct){shownAct=name;shownSince=now;}
        var act=Acts[name];var seen=View(act.view??"");
        foreach(var one in views.Values.Concat(new[]{puppet}))one.Visibility=one==seen?Visibility.Visible:Visibility.Collapsed;
        seen.Move(new Stance {act=act,now=now,since=now-shownSince,gazeX=gazeX,gazeY=gazeY,beat=beat,closure=closure,energy=energy,asleep=asleep && doing.Length==0,wondering=wondering && doing.Length==0,still=reduced,follows=follows && shown==Mood.Rest && act.look==null,sour=Hurt?temper.angry?2:1:0});
    }
    // The same character seen from another side, if its folder has that side. Otherwise it stays in front.
    Puppet View(string side){
        // Clothes and hats are drawn from the front only, so a dressed character does not turn.
        if(side.Length==0 || outfitId.Length>0 || wearing.Values.Any(v=>v.Length>0))return puppet;Puppet ready;if(views.TryGetValue(side,out ready))return ready;
        string folder=FolderOf(characterId),place=folder==null?"":IoPath.Combine(folder,"views",side);if(place.Length==0 || !File.Exists(IoPath.Combine(place,"character.json")))return puppet;
        try{ready=new Puppet(place,"",new Dictionary<string,string>(),(kind,name)=>{string own=IoPath.Combine(place,kind,name+".png");return File.Exists(own)?own:Thing(kind,name);});ready.HorizontalAlignment=HorizontalAlignment.Center;ready.VerticalAlignment=VerticalAlignment.Bottom;animationStage.Children.Insert(1,ready);return views[side]=ready;}catch(Exception){return views[side]=puppet;}
    }
    string Thing(string kind,string name){
        string folder=FolderOf(characterId);var places=new List<string>();if(folder!=null)places.Add(IoPath.Combine(folder,kind));places.AddRange(Places(kind));
        return places.Select(p=>IoPath.Combine(p,name+".png")).FirstOrDefault(File.Exists);
    }

    // ---- which character, and what it wears ----
    IEnumerable<string> Places(string kind){yield return IoPath.Combine(home,kind);yield return Shipped(kind);}
    string FolderOf(string id){return Places("characters").Select(p=>IoPath.Combine(p,id)).FirstOrDefault(p=>File.Exists(IoPath.Combine(p,"character.json")));}
    Dictionary<string,string> Known(){
        var all=new Dictionary<string,string>();all[Kid]=L("character.kid");
        foreach(var place in Places("characters"))if(Directory.Exists(place))foreach(var folder in Directory.GetDirectories(place)){
            string id=IoPath.GetFileName(folder),file=IoPath.Combine(folder,"character.json");if(all.ContainsKey(id) || !File.Exists(file))continue;
            try{var plan=new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(File.ReadAllText(file));var names=plan.ContainsKey("name")?plan["name"] as Dictionary<string,object>:null;string tongue=language==1?"ru":"en";all[id]=names!=null && names.ContainsKey(tongue)?Convert.ToString(names[tongue]):id;}
            catch(Exception){}
        }
        all[Older]=L("character.older");return all;
    }
    static string Plain(string id){return Char.ToUpper(id[0])+id.Substring(1).Replace('_',' ');}
    // What came with the character, and what was drawn for it later. The second stands apart, so that a new version of the character does not lose it.
    IEnumerable<string> Closets(){string folder=FolderOf(characterId);return folder==null?new string[0]:new[]{folder,IoPath.Combine(home,"wardrobe",characterId)};}
    /// <summary>Does what Yak was asked in words, in one go, and leaves the mark that tells the worker that it stands on the screen.</summary>
    void YakSelf(string text,string mark){
        try{
            var wish=new JavaScriptSerializer().Deserialize<Dictionary<string,string>>(text);string value;bool dress=false;
            if(wish.TryGetValue("character",out value)){characterId=IoPath.GetFileName(value);outfitId="";wearing.Clear();dress=true;}
            if(wish.TryGetValue("clothes",out value)){outfitId=IoPath.GetFileName(value);dress=true;}
            foreach(var place in WearPlaces)if(wish.TryGetValue(place,out value)){wearing[place]=IoPath.GetFileName(value);dress=true;}
            if(dress)WearCharacter(true);
            // The worker looks at this picture to see whether a new thing sits well.
            if(wish.ContainsKey("picture") && puppet!=null){var shot=new PngBitmapEncoder();shot.Frames.Add(BitmapFrame.Create(Make().Still(Acts["mood_rest"],720)));using(var file=File.Create(IoPath.Combine(home,"character-view.png")))shot.Save(file);}
            if(wish.TryGetValue("made",out value)){madeThing=value;if(ItemOfChat().Length>0)KeepItemChat(value,conversation);ShowItemBar();}
            bool done=characterNote.Text.Length==0;if(wish.TryGetValue("move",out value))done=Perform(value) && done;else if(dress)greetUntil=motionTime.ElapsedMilliseconds+2200;
            Draw();if(done)File.WriteAllText(IoPath.Combine(home,"character-done.txt"),mark);
        }catch(IOException){}catch(UnauthorizedAccessException){}catch(ArgumentException){}catch(InvalidOperationException){}
    }
    Dictionary<string,string> Wardrobe(string place){
        var all=new Dictionary<string,string>();all[""]=L("character.nothing");
        foreach(var from in Closets().Select(c=>IoPath.Combine(c,"wear",place)))if(Directory.Exists(from))foreach(var file in Directory.GetFiles(from,"*.png")){string id=IoPath.GetFileNameWithoutExtension(file),known;all[id]=labels.TryGetValue("wear."+id,out known)?known:Plain(id);}
        return all;
    }
    Dictionary<string,string> Outfits(){
        var all=new Dictionary<string,string>();all[""]=L("character.usual");
        foreach(var place in Closets().Select(c=>IoPath.Combine(c,"outfits")))if(Directory.Exists(place))foreach(var one in Directory.GetDirectories(place)){string id=IoPath.GetFileName(one);if(id.StartsWith("."))continue;string known;all[id]=labels.TryGetValue("wear."+id,out known)?known:Plain(id);}
        return all;
    }
    Puppet Make(){
        string folder=FolderOf(characterId);if(folder==null)return null;
        var wear=new Dictionary<string,string>();foreach(var one in wearing)if(one.Value.Length>0)foreach(var place in Closets()){string file=IoPath.Combine(place,"wear",one.Key,one.Value+".png");if(File.Exists(file))wear[one.Key]=file;}
        string outfit=outfitId.Length==0?"":Closets().Select(c=>IoPath.Combine(c,"outfits",outfitId)).FirstOrDefault(Directory.Exists)??"";
        return new Puppet(folder,outfit,wear,Thing);
    }
    void ReadCharacter(){
        try{if(!File.Exists(CharacterPath))return;var a=File.ReadAllLines(CharacterPath);if(a.Length>0 && a[0].Length>0)characterId=IoPath.GetFileName(a[0]);if(a.Length>1)outfitId=IoPath.GetFileName(a[1]);for(int i=0;i<WearPlaces.Length && i+2<a.Length;i++)wearing[WearPlaces[i]]=IoPath.GetFileName(a[i+2]);}
        catch(IOException){}catch(UnauthorizedAccessException){}catch(ArgumentException){}
    }
    /// <summary>Puts the chosen character on the screen. If it cannot be shown the person is told and Yak Kid stands there instead.</summary>
    void WearCharacter(bool keep){
        if(puppet!=null){foreach(var one in views.Values.Concat(new[]{puppet}).Distinct())animationStage.Children.Remove(one);views.Clear();puppet=null;doing="";}
        characterNote.Text="";
        if(characterId!=Kid && characterId!=Older){
            try{puppet=Make();}catch(Exception){puppet=null;}
            if(puppet==null){characterNote.Text=L("character.missing");characterId=Kid;keep=false;}
            else{puppet.HorizontalAlignment=HorizontalAlignment.Center;puppet.VerticalAlignment=VerticalAlignment.Bottom;animationStage.Children.Insert(1,puppet);}
        }
        classic.IsChecked=characterId==Older;shadow.Visibility=puppet==null?Visibility.Visible:Visibility.Collapsed;
        foreach(var one in portraits)one.Item1.Source=Posed(one.Item2,one.Item3);
        if(keep){try{Directory.CreateDirectory(home);File.WriteAllLines(CharacterPath,new[]{characterId,outfitId}.Concat(WearPlaces.Select(p=>wearing.ContainsKey(p)?wearing[p]:"")).ToArray());}catch(IOException){characterNote.Text=L("ui.cannot_save_preferences");}catch(UnauthorizedAccessException){characterNote.Text=L("ui.cannot_save_preferences");}}
        FillCharacters();Draw();
    }
    ImageSource Posed(ImageSource kid,Mood mood){
        if(puppet==null)return kid;
        try{return Make().Still(Acts[ActOf(mood)],200);}catch(Exception){return kid;}
    }
    Image Portrait(ImageSource kid,double height,Mood mood,bool stays){
        var image=Portrait(Posed(kid,mood),height);if(stays)portraits.Add(Tuple.Create(image,kid,mood));return image;
    }
    static void Fill(ComboBox box,Dictionary<string,string> all,string chosen){box.Items.Clear();foreach(var one in all){var item=new ComboBoxItem {Content=one.Value,Tag=one.Key};box.Items.Add(item);if(one.Key==chosen)box.SelectedItem=item;}if(box.SelectedItem==null)box.SelectedIndex=0;}
    static string Picked(ComboBox box){var item=box.SelectedItem as ComboBoxItem;return item==null?"":(string)item.Tag;}
    void FillCharacters(){
        fillingCharacters=true;Fill(characterBox,Known(),characterId);fillingCharacters=false;
        moving.Visibility=puppet!=null?Visibility.Visible:Visibility.Collapsed;dressing.Visibility=puppet!=null?Visibility.Visible:Visibility.Collapsed;ShowCloset();
    }
    // ---- everything Yak has, shown as pictures: what came with him and what he drew for himself ----
    readonly StackPanel closet=new StackPanel();static readonly Dictionary<string,ImageSource> thumbs=new Dictionary<string,ImageSource>();
    /// <summary>The thing alone, without the empty space around it. Kept, because the same pictures are shown again after every change.</summary>
    static ImageSource Thumb(string file){
        string key=file+"|"+File.GetLastWriteTimeUtc(file).Ticks;ImageSource known;if(thumbs.TryGetValue(key,out known))return known;
        var image=new BitmapImage();image.BeginInit();image.CacheOption=BitmapCacheOption.OnLoad;image.CreateOptions=BitmapCreateOptions.IgnoreImageCache;image.DecodePixelWidth=500;image.UriSource=new Uri(file);image.EndInit();
        var flat=new FormatConvertedBitmap(image,PixelFormats.Bgra32,null,0);int w=flat.PixelWidth,h=flat.PixelHeight,left=w,top=h,right=-1,bottom=-1;var dots=new byte[w*h*4];flat.CopyPixels(dots,w*4,0);
        for(int y=0;y<h;y++)for(int x=0;x<w;x++)if(dots[(y*w+x)*4+3]>25){if(x<left)left=x;if(x>right)right=x;if(y<top)top=y;if(y>bottom)bottom=y;}
        BitmapSource cut=right<left?(BitmapSource)flat:new CroppedBitmap(flat,new Int32Rect(left,top,right-left+1,bottom-top+1));cut.Freeze();return thumbs[key]=cut;
    }
    bool DrawnByYak(string part,string id){string own=IoPath.Combine(home,"wardrobe",characterId,part,id);return id.Length>0 && (File.Exists(own+".png") || Directory.Exists(own));}
    ImageSource OutfitPicture(string id){
            string at=id.Length==0?"":Closets().Select(c=>IoPath.Combine(c,"outfits",id)).FirstOrDefault(Directory.Exists)??"",key="outfit|"+characterId+"|"+at+(at.Length==0?"":"|"+Directory.GetLastWriteTimeUtc(at).Ticks);
            ImageSource known;if(!thumbs.TryGetValue(key,out known)){var still=new Puppet(FolderOf(characterId),at,new Dictionary<string,string>(),Thing).Still(Acts["mood_rest"],180);still.Freeze();thumbs[key]=known=still;}return known;
    }
    void ShowCloset(){
        closet.Children.Clear();if(puppet==null || !closet.IsVisible)return;
        Shelf("character.outfit",Outfits(),outfitId,"outfits",OutfitPicture,id=>{outfitId=id;});
        var names=new[]{"character.on_head","character.on_neck","character.on_face","character.in_hand"};
        for(int i=0;i<WearPlaces.Length;i++){
            string place=WearPlaces[i],on;wearing.TryGetValue(place,out on);var all=Wardrobe(place);if(all.Count<2)continue;
            Shelf(names[i],all,on??"","wear\\"+place,id=>id.Length==0?null:Thumb(Closets().Select(c=>IoPath.Combine(c,"wear",place,id+".png")).Last(File.Exists)),id=>{wearing[place]=id;});
        }
    }
    // ---- every thing can have a chat of its own, in which the person says what to change ----
    string madeThing="";Dictionary<string,string> itemChats;readonly Border itemBar=new Border {Visibility=Visibility.Collapsed,CornerRadius=new CornerRadius(16),Padding=new Thickness(10,6,10,6),Margin=new Thickness(0,6,0,0)};
    string ItemChatsFile {get{return IoPath.Combine(home,"wardrobe","chats.json");}}
    /// <summary>From a thing, written as character, place and name, to its conversation.</summary>
    Dictionary<string,string> ItemChats(){
        if(itemChats==null){try{itemChats=new JavaScriptSerializer().Deserialize<Dictionary<string,string>>(File.ReadAllText(ItemChatsFile));}catch(Exception){}if(itemChats==null)itemChats=new Dictionary<string,string>();}
        return itemChats;
    }
    void KeepItemChat(string item,string chat){
        var all=ItemChats();foreach(var old in all.Where(p=>p.Value==chat).Select(p=>p.Key).ToArray())all.Remove(old);all[characterId+"|"+item]=chat;
        try{Directory.CreateDirectory(IoPath.GetDirectoryName(ItemChatsFile));File.WriteAllText(ItemChatsFile,new JavaScriptSerializer().Serialize(all));}catch(IOException){}catch(UnauthorizedAccessException){}
    }
    /// <summary>The thing that the open conversation is about, as place|name, or nothing.</summary>
    string ItemOfChat(){foreach(var one in ItemChats())if(one.Value==conversation && one.Key.StartsWith(characterId+"|"))return one.Key.Substring(characterId.Length+1);return "";}
    string NameOfItem(string item){string id=item.Substring(item.IndexOf('|')+1),known;return labels.TryGetValue("wear."+id,out known)?known:Plain(id);}
    ImageSource PictureOfItem(string item){
        string place=item.Split('|')[0],id=item.Substring(place.Length+1);
        try{return place=="clothes"?OutfitPicture(id):Thumb(Closets().Select(c=>IoPath.Combine(c,"wear",place,id+".png")).Last(File.Exists));}catch(Exception){return null;}
    }
    void ShowItemBar(){
        string item=ItemOfChat();itemBar.Visibility=item.Length>0?Visibility.Visible:Visibility.Collapsed;itemBar.Child=null;if(item.Length==0)return;
        itemBar.Background=Ink("Page");var inside=new DockPanel();var seen=PictureOfItem(item);if(seen!=null){var show=Portrait(seen,40);show.MaxWidth=56;show.Margin=new Thickness(4,0,12,0);DockPanel.SetDock(show,Dock.Left);inside.Children.Add(show);}
        var words=Words(String.Format(L("item.about"),NameOfItem(item)),15,InkMain,true);words.VerticalAlignment=VerticalAlignment.Center;inside.Children.Add(words);itemBar.Child=inside;
    }
    async System.Threading.Tasks.Task<HistoryConversation> ReadChat(string id){
        showingSetup=true;try{var all=new JavaScriptSerializer {MaxJsonLength=int.MaxValue}.Deserialize<HistoryConversation[]>(await SetupJob(PythonPath(),new {strings=labels,mode="chatHistory"},new TextBlock()));return (all??new HistoryConversation[0]).FirstOrDefault(c=>c.id==id);}
        finally{showingSetup=false;CancelSetupJob();}
    }
    /// <summary>Puts the thing on, so that both see it, and opens its own chat: the one from last time, or a new one.</summary>
    async void EditItem(string item){
        if(child!=null || speech!=null || openingMic || showingSetup)return;
        string place=item.Split('|')[0],id=item.Substring(place.Length+1),chat;if(place=="clothes")outfitId=id;else wearing[place]=id;WearCharacter(true);
        if(settingsWindow!=null)settingsWindow.Close();
        if(ItemChats().TryGetValue(characterId+"|"+item,out chat)){
            HistoryConversation old=null;
            try{old=await ReadChat(chat);}catch(Exception){}
            if(old!=null && child==null){ResumeChat(old);ShowItemBar();return;}
        }
        NewChat();KeepItemChat(item,conversation);ShowItemBar();input.Focus();
    }
    /// <summary>After a drawing: did it come out well? If not, the person says what is wrong, also with a picture, and Yak makes it better.</summary>
    void AskAboutDrawing(StackPanel stack,string made,Action<bool> remember){
        var row=new WrapPanel {Margin=new Thickness(0,10,0,0)};stack.Children.Add(row);
        Action<string> say=delegate(string key){var note=Words(L(key),15,InkMain,true);note.VerticalAlignment=VerticalAlignment.Center;note.Margin=new Thickness(0,0,12,8);System.Windows.Automation.AutomationProperties.SetLiveSetting(note,System.Windows.Automation.AutomationLiveSetting.Polite);row.Children.Add(note);};
        say("draw.question");
        var yes=Press(row,"rate.worked",Role.Soft,delegate {row.Children.Clear();say("draw.thanks");remember(true);});((TextBlock)yes.Content).Text=L("rate.yes");yes.MinWidth=72;
        var no=Press(row,"rate.failed",Role.Soft,delegate {
            row.Children.Clear();var form=new StackPanel {MaxWidth=400};row.Children.Add(form);form.Children.Add(Words(L("draw.what"),15,InkMain,true));
            var words=new TextBox {AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,MinHeight=64,MaxHeight=140,MaxLength=600,FontSize=15,Padding=new Thickness(8),Margin=new Thickness(0,8,0,8),VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
            System.Windows.Automation.AutomationProperties.SetName(words,L("draw.what"));form.Children.Add(words);
            string shot="";var told=Words(L("draw.private"),13,InkSoft);told.Margin=new Thickness(0,2,0,0);var buttons=new WrapPanel();form.Children.Add(buttons);form.Children.Add(told);
            Press(buttons,"draw.again",Role.Primary,delegate {
                if(child!=null || !send.IsEnabled){status.Text=L("task.wait");return;}
                string wish=words.Text.Trim();if(wish.Length==0)wish=L("draw.look_only");
                yakPhoto=shot;row.Children.Clear();input.Text=String.Format(L("draw.request"),NameOfItem(made),L("place."+made.Split('|')[0]),wish);Execute("chat");
            });
            Press(buttons,"rate.paste",Role.Second,delegate {try{shot=Clipboard.ContainsImage()?Small(Clipboard.GetImage()):"";}catch(Exception){shot="";}told.Text=shot.Length>0?String.Format(L("rate.picture_count"),1):L("rate.no_picture");});
            Press(buttons,"rate.picture",Role.Second,delegate {
                var pick=new Microsoft.Win32.OpenFileDialog {Filter=L("rate.pictures")+"|*.png;*.jpg;*.jpeg"};if(pick.ShowDialog(this)!=true)return;
                try{shot=Small(Puppet.Load(pick.FileName,0));}catch(Exception){shot="";}told.Text=shot.Length>0?String.Format(L("rate.picture_count"),1):L("rate.no_picture");
            });
            words.Focus();form.BringIntoView();
        });((TextBlock)no.Content).Text=L("rate.no");no.MinWidth=72;
    }
    string yakPhoto="";string TakeYakPhoto(){string one=yakPhoto;yakPhoto="";return one;}
    static string Small(BitmapSource picture){
        double scale=Math.Min(1,1200.0/Math.Max(picture.PixelWidth,picture.PixelHeight));var jpg=new JpegBitmapEncoder {QualityLevel=82};jpg.Frames.Add(BitmapFrame.Create(new TransformedBitmap(picture,new ScaleTransform(scale,scale))));
        using(var to=new MemoryStream()){jpg.Save(to);return Convert.ToBase64String(to.ToArray());}
    }
    void Shelf(string title,Dictionary<string,string> things,string worn,string part,Func<string,ImageSource> picture,Action<string> wear){
        var name=new TextBlock {Text=L(title),FontWeight=FontWeights.SemiBold,Margin=new Thickness(4,12,4,6)};closet.Children.Add(name);
        var row=new WrapPanel();closet.Children.Add(row);
        foreach(var one in things){
            string id=one.Key;bool on=id==worn,own=DrawnByYak(part,id);ImageSource seen=null;try{seen=picture(id);}catch(Exception){}
            var inside=new StackPanel();
            if(seen!=null){var show=Portrait(seen,76);show.MaxWidth=96;inside.Children.Add(show);}
            else inside.Children.Add(new TextBlock {Text=L("character.empty_sign"),FontSize=30,Height=76,Padding=new Thickness(0,16,0,0),TextAlignment=TextAlignment.Center,Foreground=Ink("Soft")});
            inside.Children.Add(new TextBlock {Text=one.Value,FontSize=14,Margin=new Thickness(0,8,0,0),TextWrapping=TextWrapping.Wrap,TextTrimming=TextTrimming.CharacterEllipsis,MaxHeight=38,TextAlignment=TextAlignment.Center});
            string state=string.Join(" · ",new[]{on?L("character.on_now"):"",own?L("character.own"):""}.Where(t=>t.Length>0));
            inside.Children.Add(new TextBlock {Text=state,FontSize=12,Margin=new Thickness(0,2,0,0),TextWrapping=TextWrapping.Wrap,TextAlignment=TextAlignment.Center,Foreground=Ink("Soft")});
            var tile=Dress(new ShownButton {Content=inside,Width=124,MinHeight=150,Margin=new Thickness(4,0,6,10)},Role.Soft);tile.Padding=new Thickness(8,10,8,8);tile.VerticalContentAlignment=VerticalAlignment.Top;
            tile.Background=Ink(on?"Chosen":"Page");tile.BorderBrush=Ink(on?"Accent":"Line");tile.BorderThickness=new Thickness(on?2:1);tile.ToolTip=one.Value;
            System.Windows.Automation.AutomationProperties.SetName(tile,L(title)+": "+one.Value+(state.Length>0?", "+state:""));System.Windows.Automation.AutomationProperties.SetAutomationId(tile,"closet."+part+"."+id);
            tile.Click+=delegate {wear(id);WearCharacter(true);greetUntil=motionTime.ElapsedMilliseconds+1800;var again=closet.Children.OfType<WrapPanel>().SelectMany(p=>p.Children.OfType<Button>().Concat(p.Children.OfType<StackPanel>().SelectMany(s=>s.Children.OfType<Button>()))).FirstOrDefault(b=>System.Windows.Automation.AutomationProperties.GetAutomationId(b)=="closet."+part+"."+id);if(again!=null)again.Focus();};
            if(id.Length==0){tile.VerticalAlignment=VerticalAlignment.Top;row.Children.Add(tile);continue;}
            var both=new StackPanel {Margin=new Thickness(4,0,6,12)};tile.Margin=new Thickness(0);both.Children.Add(tile);
            string item=(part=="outfits"?"clothes":part.Substring(5))+"|"+id;var edit=Press(both,"item.edit",Role.Quiet,delegate {EditItem(item);});edit.Margin=new Thickness(0,2,0,0);
            System.Windows.Automation.AutomationProperties.SetName(edit,L("item.edit")+": "+one.Value);System.Windows.Automation.AutomationProperties.SetAutomationId(edit,"item.edit."+item);row.Children.Add(both);
        }
    }
    // ---- who draws the character: the graphics card or the processor ----
    string DrawingPath {get{return IoPath.Combine(home,"drawing.txt");}}
    bool DrawsOnProcessor(){try{return File.Exists(DrawingPath) && File.ReadAllText(DrawingPath).Trim()=="cpu";}catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}}
    void ApplyDrawing(){
        var source=PresentationSource.FromVisual(this) as System.Windows.Interop.HwndSource;
        if(source!=null && source.CompositionTarget!=null)source.CompositionTarget.RenderMode=DrawsOnProcessor()?System.Windows.Interop.RenderMode.SoftwareOnly:System.Windows.Interop.RenderMode.Default;
    }
    StackPanel CharacterSettings(){
        var all=new StackPanel();
        Action<Panel,string,ComboBox> line=(where,key,box)=>{where.Children.Add(new TextBlock {Text=L(key),Foreground=Ink("Soft"),Margin=new Thickness(4,6,4,2)});System.Windows.Automation.AutomationProperties.SetName(box,L(key));System.Windows.Automation.AutomationProperties.SetAutomationId(box,key);box.Margin=new Thickness(4,0,4,4);box.MaxWidth=360;box.HorizontalAlignment=HorizontalAlignment.Left;box.MinWidth=280;where.Children.Add(box);};
        line(all,"character.who",characterBox);
        var heading=new TextBlock {Text=L("character.closet"),FontSize=18,FontWeight=FontWeights.SemiBold,Margin=new Thickness(4,14,4,2)};var told=new TextBlock {Text=L("character.closet_help"),TextWrapping=TextWrapping.Wrap,Foreground=Ink("Soft"),Margin=new Thickness(4,0,4,0)};
        dressing.Children.Add(heading);dressing.Children.Add(told);dressing.Children.Add(closet);all.Children.Add(dressing);closet.IsVisibleChanged+=delegate {if(closet.IsVisible)ShowCloset();};
        characterBox.SelectionChanged+=delegate {if(fillingCharacters)return;characterId=Picked(characterBox);outfitId="";WearCharacter(true);greetUntil=motionTime.ElapsedMilliseconds+2200;Draw();};
        actBox.Items.Clear();foreach(var one in Acts)if(!one.Key.StartsWith("mood_"))actBox.Items.Add(new ComboBoxItem {Content=L("move."+one.Key),Tag=one.Key});
        line(moving,"character.act",actBox);actBox.SelectionChanged+=delegate {if(actBox.SelectedItem!=null)Perform(Picked(actBox));};all.Children.Add(moving);
        var drawer=new ComboBox();drawer.Items.Add(new ComboBoxItem {Content=L("character.draw_gpu"),Tag="gpu"});drawer.Items.Add(new ComboBoxItem {Content=L("character.draw_cpu"),Tag="cpu"});drawer.SelectedIndex=DrawsOnProcessor()?1:0;line(all,"character.drawn_by",drawer);
        drawer.SelectionChanged+=delegate {try{Directory.CreateDirectory(home);File.WriteAllText(DrawingPath,Picked(drawer));ApplyDrawing();}catch(IOException){characterNote.Text=L("ui.cannot_save_preferences");}catch(UnauthorizedAccessException){characterNote.Text=L("ui.cannot_save_preferences");}};
        var row=new WrapPanel {Margin=new Thickness(4,6,0,0)};Press(row,"character.add",Role.Second,AskCharacterFile);all.Children.Add(row);
        Say(characterNote);characterNote.Foreground=Ink("Soft");all.Children.Add(characterNote);return all;
    }
    void AskCharacterFile(){
        var ask=new Microsoft.Win32.OpenFileDialog {Filter=L("character.file")+" (*.zip)|*.zip"};if(ask.ShowDialog(this)!=true)return;
        try{string id=AddCharacter(ask.FileName);characterId=id;outfitId="";WearCharacter(true);greetUntil=motionTime.ElapsedMilliseconds+2200;if(characterNote.Text.Length==0)characterNote.Text=L("character.added");}
        catch(CharacterError problem){characterNote.Text=problem.Message;}
        catch(Exception){characterNote.Text=L("character.bad_file");}
    }
    sealed class CharacterError : Exception {public CharacterError(string text):base(text){}}
    static byte[] Bytes(ZipArchiveEntry entry){using(var from=entry.Open())using(var to=new MemoryStream()){from.CopyTo(to);return to.ToArray();}}
    /// <summary>Takes only pictures and places from the file, never anything that could run. Everything is checked in a new folder before it takes the place of an older one.</summary>
    string AddCharacter(string file){
        string fresh=IoPath.Combine(home,"characters",".new");if(Directory.Exists(fresh))Directory.Delete(fresh,true);
        try{
            string id="";
            using(var zip=ZipFile.OpenRead(file)){
                if(zip.Entries.Count>400 || zip.Entries.Sum(e=>e.Length)>300L*1024*1024)throw new CharacterError(L("character.too_big"));
                Func<ZipArchiveEntry,string> path=e=>e.FullName.Replace('\\','/');
                // Test pictures and grey shapes may lie in the same file, so the folder of the character itself is looked for first.
                var plan=zip.Entries.Where(e=>path(e).EndsWith("character.json",StringComparison.OrdinalIgnoreCase)).OrderBy(e=>path(e).IndexOf("characters/",StringComparison.OrdinalIgnoreCase)>=0?0:1).ThenBy(e=>path(e).Length).FirstOrDefault();
                if(plan==null)throw new CharacterError(L("character.bad_file"));
                if(plan!=null){
                    string root=path(plan).Substring(0,path(plan).Length-"character.json".Length);Directory.CreateDirectory(fresh);
                    foreach(var e in zip.Entries){
                        if(!path(e).StartsWith(root,StringComparison.OrdinalIgnoreCase))continue;
                        var part=Regex.Match(path(e).Substring(root.Length),@"^((?:outfits/[A-Za-z0-9_-]{1,40}|views/(?:side|back|three_quarter)(?:/(?:hands|props))?|wear/(?:head|neck|face|hand)|hands|props)/)?([a-z0-9_]{1,30}\.png|character\.json)$",RegexOptions.IgnoreCase);if(!part.Success)continue;
                        string into=part.Groups[1].Success?IoPath.Combine(fresh,part.Groups[1].Value.TrimEnd('/').Replace('/','\\')):fresh;Directory.CreateDirectory(into);File.WriteAllBytes(IoPath.Combine(into,part.Groups[2].Value.ToLowerInvariant()),Bytes(e));
                    }
                    var absent=PartsNeeded.Where(p=>!File.Exists(IoPath.Combine(fresh,p+".png"))).ToArray();if(absent.Length>0)throw new CharacterError(String.Format(L("character.absent"),String.Join(", ",absent)));
                    var places=new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(File.ReadAllText(IoPath.Combine(fresh,"character.json")));
                    id=Regex.Replace(Convert.ToString(places.ContainsKey("id")?places["id"]:"yak").ToLowerInvariant(),"[^a-z0-9_-]","");if(id.Length==0 || id==Kid || id==Older)id="yak";
                    CheckParts(fresh);new Puppet(fresh,"",new Dictionary<string,string>(),(kind,name)=>null).Still(Acts["mood_rest"],60);
                }
            }
            if(id.Length>0){string place=IoPath.Combine(home,"characters",id);if(Directory.Exists(place)){string before=place+".before";if(Directory.Exists(before))Directory.Delete(before,true);Directory.Move(place,before);}Directory.Move(fresh,place);string older=place+".before";if(File.Exists(IoPath.Combine(older,"character.json")))File.Move(IoPath.Combine(older,"character.json"),IoPath.Combine(older,"character.before.json"));}
            return id;
        }finally{if(Directory.Exists(fresh))Directory.Delete(fresh,true);}
    }
    // All parts must have one size and a background that can be seen through, or the character falls apart on the screen.
    static void CheckParts(string folder){
        int w=0,h=0;
        foreach(var name in PartOrder){
            string file=IoPath.Combine(folder,name+".png");if(!File.Exists(file))continue;var picture=Puppet.Load(file,0);if(w==0){w=picture.PixelWidth;h=picture.PixelHeight;}
            if(picture.PixelWidth!=w || picture.PixelHeight!=h)throw new CharacterError(String.Format(L("character.other_size"),name));
            var corner=new byte[4];new FormatConvertedBitmap(picture,PixelFormats.Bgra32,null,0).CopyPixels(new Int32Rect(0,0,1,1),corner,4,0);if(corner[3]>8)throw new CharacterError(String.Format(L("character.not_clear"),name));
        }
    }

    // ---- the glowing bubble over Yak ----
    Action aim=delegate {};
    // A bubble does not follow by itself when Yak is moved or his window grows.
    void FollowBubble(){if(bubble.IsOpen)Dispatcher.BeginInvoke(aim,DispatcherPriority.Loaded);if(heard.IsOpen)Dispatcher.BeginInvoke(new Action(HeardAim),DispatcherPriority.Loaded);}
    Point stagePoint(double x,double y){return animationStage.PointToScreen(new Point(x,y));}
    TextBlock bubbleTitle,bubbleText,bubbleSmall;StackPanel bubbleBody;WrapPanel bubbleAnswers;
    void ShowBubble(string title,string text){BuildBubble(title,text,"",false);}
    /// <summary>One bubble for everything Yak says over his head. It stays while he works; otherwise it goes by itself. A click opens the conversation.</summary>
    void BuildBubble(string title,string text,string small,bool stays){
        var words=new StackPanel {VerticalAlignment=VerticalAlignment.Center};
        bubbleTitle=new TextBlock {FontSize=17,FontWeight=FontWeights.SemiBold,Foreground=Ink("OnNight"),TextWrapping=TextWrapping.Wrap,TextTrimming=TextTrimming.CharacterEllipsis,MaxWidth=300,MaxHeight=70};Say(bubbleTitle);
        bubbleText=new TextBlock {FontSize=16,Foreground=Ink("OnNight"),TextWrapping=TextWrapping.Wrap,TextTrimming=TextTrimming.CharacterEllipsis,MaxWidth=300,MaxHeight=stays?66:190};
        bubbleSmall=new TextBlock {FontSize=14,Foreground=Ink("OnNight"),Opacity=.78,TextWrapping=TextWrapping.Wrap,MaxWidth=300,Margin=new Thickness(0,3,0,0)};
        bubbleAnswers=new WrapPanel {Margin=new Thickness(0,8,0,2),Visibility=Visibility.Collapsed};
        foreach(UIElement one in new UIElement[]{bubbleTitle,bubbleText,bubbleSmall,bubbleAnswers})words.Children.Add(one);
        var sign=new Canvas {Width=46,Height=46,Margin=new Thickness(0,0,13,0),VerticalAlignment=VerticalAlignment.Center};sign.Children.Add(new Ellipse {Width=46,Height=46,Stroke=Ink("Flag"),StrokeThickness=1.8});
        double[] bars={5,9,16,26,14,20,8,5};bool moves=stays && quiet.IsChecked!=true && SystemParameters.ClientAreaAnimation;
        for(int i=0;i<bars.Length;i++){
            var bar=new Line {X1=10.5+i*3.6,X2=10.5+i*3.6,Y1=23-bars[i]/2,Y2=23+bars[i]/2,Stroke=Ink("Flag"),StrokeThickness=2,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round};sign.Children.Add(bar);
            if(moves){var wave=new ScaleTransform(1,1,0,23);bar.RenderTransform=wave;wave.BeginAnimation(ScaleTransform.ScaleYProperty,new System.Windows.Media.Animation.DoubleAnimation(.45,1.25,TimeSpan.FromMilliseconds(420+70*(i*3%5))){AutoReverse=true,RepeatBehavior=System.Windows.Media.Animation.RepeatBehavior.Forever,EasingFunction=new System.Windows.Media.Animation.SineEase()});}
        }
        var row=new DockPanel();DockPanel.SetDock(sign,Dock.Left);row.Children.Add(sign);row.Children.Add(words);
        var box=new Border {Background=Ink("Night"),BorderBrush=Ink("Flag"),BorderThickness=new Thickness(2.2),CornerRadius=new CornerRadius(30),Padding=new Thickness(13,10,24,11),Child=row};
        var tail=new System.Windows.Shapes.Path {Data=Geometry.Parse("M0,0 L13,17 26,0"),Fill=Ink("Night"),Stroke=Ink("Flag"),StrokeThickness=2.2,StrokeLineJoin=PenLineJoin.Round,HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(60,-2.6,0,0)};
        var both=new StackPanel {Children={box,tail},Margin=new Thickness(20,20,20,4),Cursor=System.Windows.Input.Cursors.Hand,Effect=new DropShadowEffect {Color=((SolidColorBrush)Ink("Flag")).Color,BlurRadius=20,ShadowDepth=0,Opacity=.85}};
        both.MouseLeftButtonUp+=delegate {if((DateTime.UtcNow-bubblePressed).TotalSeconds>.5)Open();};bubbleBody=both;BubbleWords(title,text,small);
        both.Measure(new Size(460,520));bubble.Placement=System.Windows.Controls.Primitives.PlacementMode.AbsolutePoint;bubble.Child=both;
        // Near the edge of the screen Windows moves the bubble aside. The tail then still points at Yak.
        // The place is counted from Yak himself and kept inside the screen he stands on. The tail always points at him.
        aim=delegate {
            if(!pet.IsVisible || PresentationSource.FromVisual(pet)==null)return;var real=stagePoint(80,0);var units=Units();var screen=Area(Forms.Screen.FromPoint(new System.Drawing.Point((int)real.X,(int)real.Y)));var at=units.Transform(real);
            double wide=both.DesiredSize.Width,left=Math.Max(screen.Left,Math.Min(screen.Right-wide,at.X-wide/2));bubble.HorizontalOffset=left;bubble.VerticalOffset=Math.Max(screen.Top,at.Y-both.DesiredSize.Height+2-(heard.IsOpen?Math.Max(0,heardHigh-8):0));tail.Margin=new Thickness(Math.Max(28,Math.Min(wide-94,at.X-left-33)),-2.6,0,0);
        };aim();
        bubble.IsOpen=true;dismiss.Stop();dismiss.Interval=TimeSpan.FromSeconds(text.Length>120?20:9);if(!stays)dismiss.Start();
    }
    bool BubbleWords(string title,string text,string small){
        bool changed=false;
        foreach(var one in new[]{Tuple.Create(bubbleTitle,title),Tuple.Create(bubbleText,text),Tuple.Create(bubbleSmall,small)})if(one.Item1.Text!=one.Item2){one.Item1.Text=one.Item2;one.Item1.Visibility=one.Item2.Length>0?Visibility.Visible:Visibility.Collapsed;AutoDirection(one.Item1);changed=true;}
        if(small.Length==0)bubbleSmall.Visibility=Visibility.Collapsed;if(text.Length==0)bubbleText.Visibility=Visibility.Collapsed;
        if(changed)System.Windows.Automation.AutomationProperties.SetName(bubbleBody,title+". "+text+" "+L("small.open"));
        return changed;
    }
    void Greet(){
        if(card.IsVisible || bubble.IsOpen || child!=null || speech!=null || openingMic || held || !IsVisible)return;
        greetUntil=motionTime.ElapsedMilliseconds+2400;if(mood==Mood.Rest)elapsed.Restart();ShowBubble(L("app.name"),L("bubble.ask"));Draw();
    }
}
