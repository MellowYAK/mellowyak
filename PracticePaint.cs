// User-facing text must use translation keys only, including English. Edit language resources first.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using Forms=System.Windows.Forms;
// A surface that is only painted. It has no parts that Windows can name, like a picture editor or a game.
sealed class PaintedSurface : Forms.Panel {
    public PaintedSurface(){DoubleBuffered=true;SetStyle(Forms.ControlStyles.Selectable|Forms.ControlStyles.ResizeRedraw,true);TabStop=true;}
    protected override bool IsInputKey(Forms.Keys key){return true;}
}
// A message that nobody asked for, as many programs show. It has to be closed before the program can be used again.
static class Surprise {
    public static volatile bool On;
    public static void Watch(Forms.Form form,Func<string,string> text,Action<string,string> note){
        bool shown=false;var wait=new Forms.Timer {Interval=1500};
        wait.Tick+=delegate {
            if(!On){shown=false;return;}
            if(shown || !form.Visible || !form.CanFocus || form.WindowState==Forms.FormWindowState.Minimized)return;
            shown=true;
            using(var box=new Forms.Form {Text=text("surprise.title"),ClientSize=new Size(380,150),FormBorderStyle=Forms.FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,StartPosition=Forms.FormStartPosition.CenterParent,ShowInTaskbar=false}){
                box.Controls.Add(new Forms.Label {Text=text("surprise.text"),Left=18,Top=18,Width=344,Height=60});
                var close=new Forms.Button {Text=text("surprise.close"),Left=250,Top=100,Width=110,Height=30,DialogResult=Forms.DialogResult.OK};box.Controls.Add(close);box.CancelButton=close;
                note("surprise","shown");Tongues.Turned(box).ShowDialog(form);note("surprise","closed");
            }
        };
        wait.Start();form.FormClosed+=delegate {wait.Dispose();};
    }
}
// A small picture editor. Tools, colors and picture are painted; only the slider and the settings are ordinary controls.
sealed class PracticePaint : Forms.Form {
    readonly Func<string,string> text;readonly Action<string,string> note;readonly PaintedSurface bar=new PaintedSurface(),sheet=new PaintedSurface();
    static readonly string[] tools={"brush","line","rectangle","eraser"},names={"black","red","green","blue","yellow","purple"};
    static readonly Color[] colors={Color.Black,Color.FromArgb(214,40,40),Color.FromArgb(30,150,70),Color.FromArgb(40,90,220),Color.FromArgb(245,200,30),Color.FromArgb(140,60,180)};
    sealed class Shape {public int Tool,Paint,Size;public List<Point> Points=new List<Point>();}
    readonly List<Shape> shapes=new List<Shape>();Shape current;int tool,paint,size=4;bool grid;
    public PracticePaint(Func<string,string> text,Action<string,string> note){
        this.text=text;this.note=note;Text=text("paint.title");ClientSize=new Size(900,600);MinimumSize=new Size(700,460);StartPosition=Forms.FormStartPosition.CenterScreen;
        var top=new Forms.Panel {Dock=Forms.DockStyle.Top,Width=ClientSize.Width,Height=52,BackColor=Color.WhiteSmoke};
        top.Controls.Add(new Forms.Label {Text=text("paint.size"),Left=12,Top=16,Width=90});
        var slider=new Forms.TrackBar {Minimum=1,Maximum=20,Value=size,Left=104,Top=6,Width=260,AccessibleName=text("paint.size")};var shown=new Forms.Label {Text=size.ToString(),Left=370,Top=16,Width=40};
        slider.ValueChanged+=delegate {size=slider.Value;shown.Text=size.ToString();note("paint_size",size.ToString());};top.Controls.Add(slider);top.Controls.Add(shown);
        var settings=new Forms.Button {Text=text("paint.settings"),Width=110,Height=30,Top=10,Left=ClientSize.Width-124,Anchor=Forms.AnchorStyles.Top|Forms.AnchorStyles.Right};settings.Click+=delegate {Settings();};top.Controls.Add(settings);
        bar.Dock=Forms.DockStyle.Left;bar.Width=64;bar.BackColor=Color.FromArgb(52,56,62);bar.Paint+=DrawBar;bar.MouseDown+=Choose;
        sheet.Dock=Forms.DockStyle.Fill;sheet.BackColor=Color.White;sheet.Paint+=DrawSheet;
        sheet.MouseDown+=delegate(object s,Forms.MouseEventArgs e){if(e.Button!=Forms.MouseButtons.Left)return;current=new Shape {Tool=tool,Paint=paint,Size=size};current.Points.Add(e.Location);};
        sheet.MouseMove+=delegate(object s,Forms.MouseEventArgs e){if(current==null)return;current.Points.Add(e.Location);sheet.Invalidate();};
        sheet.MouseUp+=delegate(object s,Forms.MouseEventArgs e){
            if(current==null)return;current.Points.Add(e.Location);var a=current.Points[0];int length=(int)Math.Sqrt((e.X-a.X)*(e.X-a.X)+(e.Y-a.Y)*(e.Y-a.Y));
            shapes.Add(current);note("paint_shape",tools[current.Tool]+" "+names[current.Paint]+" "+current.Size+" "+length);current=null;sheet.Invalidate();
        };
        Controls.Add(sheet);Controls.Add(bar);Controls.Add(top);Surprise.Watch(this,text,note);
    }
    void Settings(){
        using(var box=new Forms.Form {Text=text("paint.settings"),ClientSize=new Size(320,130),FormBorderStyle=Forms.FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,StartPosition=Forms.FormStartPosition.CenterParent,ShowInTaskbar=false}){
            var show=new Forms.CheckBox {Text=text("paint.grid"),Checked=grid,Left=18,Top=20,Width=280};box.Controls.Add(show);
            var ok=new Forms.Button {Text=text("studio.ok"),Left=110,Top=84,Width=90,DialogResult=Forms.DialogResult.OK};var cancel=new Forms.Button {Text=text("studio.cancel"),Left=210,Top=84,Width=90,DialogResult=Forms.DialogResult.Cancel};
            box.Controls.Add(ok);box.Controls.Add(cancel);box.AcceptButton=ok;box.CancelButton=cancel;note("paint_settings","opened");
            if(Tongues.Turned(box).ShowDialog(this)==Forms.DialogResult.OK){grid=show.Checked;sheet.Invalidate();note("paint_settings","grid "+(grid?"on":"off"));}
        }
    }
    static Rectangle Tool(int i){return new Rectangle(12,14+i*48,40,40);}
    static Rectangle Swatch(int i){return new Rectangle(9+i%2*25,226+i/2*27,21,21);}
    void Choose(object sender,Forms.MouseEventArgs e){
        for(int i=0;i<tools.Length;i++)if(Tool(i).Contains(e.Location)){tool=i;note("paint_tool",tools[i]);}
        for(int i=0;i<colors.Length;i++)if(Swatch(i).Contains(e.Location)){paint=i;note("paint_color",names[i]);}
        bar.Invalidate();
    }
    void DrawBar(object sender,Forms.PaintEventArgs e){
        var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
        for(int i=0;i<tools.Length;i++){
            var r=Tool(i);using(var back=new SolidBrush(i==tool?Color.FromArgb(0,128,128):Color.FromArgb(78,84,92)))g.FillRectangle(back,r);
            using(var pen=new Pen(Color.White,3)){
                if(i==0){g.DrawLine(pen,r.Left+10,r.Bottom-10,r.Right-14,r.Top+14);g.FillEllipse(Brushes.White,r.Left+5,r.Bottom-15,11,11);}
                if(i==1)g.DrawLine(pen,r.Left+8,r.Bottom-8,r.Right-8,r.Top+8);
                if(i==2)g.DrawRectangle(pen,r.Left+8,r.Top+11,24,18);
                if(i==3){g.FillRectangle(Brushes.Pink,r.Left+9,r.Top+13,22,14);g.DrawRectangle(pen,r.Left+9,r.Top+13,22,14);}
            }
        }
        for(int i=0;i<colors.Length;i++){var r=Swatch(i);using(var fill=new SolidBrush(colors[i]))g.FillRectangle(fill,r);using(var pen=new Pen(i==paint?Color.White:Color.Gray,i==paint?3:1))g.DrawRectangle(pen,r);}
    }
    void DrawSheet(object sender,Forms.PaintEventArgs e){
        var g=e.Graphics;if(grid)for(int k=0;k<Math.Max(sheet.Width,sheet.Height);k+=30){g.DrawLine(Pens.Gainsboro,k,0,k,sheet.Height);g.DrawLine(Pens.Gainsboro,0,k,sheet.Width,k);}
        foreach(var s in current==null?shapes:shapes.Concat(new[]{current})){
            var a=s.Points[0];var z=s.Points[s.Points.Count-1];
            using(var pen=new Pen(s.Tool==3?Color.White:colors[s.Paint],s.Size){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round}){
                if(s.Tool==1)g.DrawLine(pen,a,z);else if(s.Tool==2)g.DrawRectangle(pen,Math.Min(a.X,z.X),Math.Min(a.Y,z.Y),Math.Abs(a.X-z.X),Math.Abs(a.Y-z.Y));else if(s.Points.Count>1)g.DrawLines(pen,s.Points.ToArray());
            }
        }
    }
}
// A small game that is only painted: find a figure by its look, and lead the square to the flag with the arrow keys.
sealed class PracticeGame : Forms.Form {
    readonly Action<string,string> note;readonly PaintedSurface board=new PaintedSurface();
    static readonly string[] figures={"red circle","yellow star","blue circle","green star","yellow circle","red star"};
    static readonly Point[] places={new Point(90,70),new Point(420,110),new Point(230,60),new Point(560,60),new Point(320,150),new Point(150,160)};
    static readonly string[] walls={"......","..##..","...#..","......"};const int Cell=56,Left0=60,Top0=240;
    int x=0,y=3,score;readonly HashSet<int> gone=new HashSet<int>();
    public PracticeGame(Func<string,string> text,Action<string,string> note){
        this.note=note;Text=text("game.title");ClientSize=new Size(660,490);FormBorderStyle=Forms.FormBorderStyle.FixedSingle;MaximizeBox=false;StartPosition=Forms.FormStartPosition.CenterScreen;
        board.Dock=Forms.DockStyle.Fill;board.BackColor=Color.FromArgb(24,34,52);Controls.Add(board);ActiveControl=board;
        board.Paint+=delegate(object s,Forms.PaintEventArgs e){
            var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;using(var font=new Font("Segoe UI",12)){
                g.DrawString(text("game.score")+" "+score,font,Brushes.White,540,10);g.DrawString(text("game.arrows"),font,Brushes.White,Left0,Top0-28);
            }
            for(int i=0;i<figures.Length;i++)if(!gone.Contains(i))Figure(g,i);
            for(int row=0;row<4;row++)for(int col=0;col<6;col++){var r=new Rectangle(Left0+col*Cell,Top0+row*Cell,Cell-3,Cell-3);g.FillRectangle(walls[row][col]=='#'?Brushes.SlateGray:Brushes.MidnightBlue,r);}
            int fx=Left0+5*Cell,fy=Top0;using(var pole=new Pen(Color.White,3))g.DrawLine(pole,fx+16,fy+8,fx+16,fy+46);g.FillPolygon(Brushes.OrangeRed,new[]{new Point(fx+17,fy+8),new Point(fx+42,fy+18),new Point(fx+17,fy+28)});
            g.FillRectangle(Brushes.DeepSkyBlue,Left0+x*Cell+10,Top0+y*Cell+10,33,33);
        };
        board.MouseDown+=delegate(object s,Forms.MouseEventArgs e){
            board.Focus();for(int i=0;i<figures.Length;i++)if(!gone.Contains(i) && Math.Abs(e.X-places[i].X)<24 && Math.Abs(e.Y-places[i].Y)<24){gone.Add(i);score++;note("game_hit",figures[i]);board.Invalidate();return;}
            note("game_hit","nothing");
        };
        board.KeyDown+=delegate(object s,Forms.KeyEventArgs e){
            int nx=x+(e.KeyCode==Forms.Keys.Right?1:e.KeyCode==Forms.Keys.Left?-1:0),ny=y+(e.KeyCode==Forms.Keys.Down?1:e.KeyCode==Forms.Keys.Up?-1:0);
            if(nx==x && ny==y)return;if(nx<0 || nx>5 || ny<0 || ny>3 || walls[ny][nx]=='#'){note("game_move","blocked");return;}
            x=nx;y=ny;note("game_move",x+","+y);if(x==5 && y==0)note("game_goal","reached");board.Invalidate();
        };
    }
    static void Figure(Graphics g,int i){
        var p=places[i];var color=figures[i].StartsWith("red")?Brushes.Crimson:figures[i].StartsWith("yellow")?Brushes.Gold:figures[i].StartsWith("blue")?Brushes.RoyalBlue:Brushes.LimeGreen;
        if(figures[i].EndsWith("circle")){g.FillEllipse(color,p.X-20,p.Y-20,40,40);return;}
        var star=new PointF[10];for(int k=0;k<10;k++){double a=Math.PI*(k/5.0-.5),r=k%2==0?23:10;star[k]=new PointF((float)(p.X+r*Math.Cos(a)),(float)(p.Y+r*Math.Sin(a)));}g.FillPolygon(color,star);
    }
}
