// User-facing text must use translation keys only, including English. Edit language resources first.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using Forms=System.Windows.Forms;
// An ordinary window with a long document: minimize, maximize, restore, move, resize, close, scroll, press a shortcut.
sealed class PracticeDocument : Forms.Form {
    public PracticeDocument(Func<string,string> text,Action<string,string> note){
        Text=text("document.title");ClientSize=new Size(640,420);StartPosition=Forms.FormStartPosition.CenterScreen;KeyPreview=true;
        var lines=new List<string>();
        for(int i=1;i<=240;i++)lines.Add(i==187?String.Format(text("document.code"),i,7316):String.Format(text("document.line"),i));
        var box=new Forms.TextBox {Multiline=true,ReadOnly=true,ScrollBars=Forms.ScrollBars.Vertical,Dock=Forms.DockStyle.Fill,Font=new Font("Segoe UI",12),BackColor=Color.White,Text=String.Join("\r\n",lines),AccessibleName=text("document.text")};
        Controls.Add(box);box.Select(0,0);
        var state=Forms.FormWindowState.Normal;Rectangle last=Rectangle.Empty;Shown+=delegate {last=Bounds;};
        Resize+=delegate {if(WindowState!=state){state=WindowState;note("window_state",state.ToString());}};
        ResizeEnd+=delegate {
            if(Bounds.Location!=last.Location)note("window_place",Left+" "+Top);
            if(Bounds.Size!=last.Size)note("window_size",Width+" "+Height);
            last=Bounds;
        };
        KeyDown+=delegate(object s,Forms.KeyEventArgs e){if(e.Control && e.Shift && e.KeyCode==Forms.Keys.L){note("shortcut","Ctrl+Shift+L");Text=text("document.title")+" - "+text("document.marked");e.SuppressKeyPress=true;}};
        FormClosed+=delegate {note("window_state","Closed");};
    }
}
// A picture made of layers, as in professional editors: visibility, opacity, order, moving one layer without the others.
sealed class PracticeLayers : Forms.Form {
    sealed class Layer {public string Key,Name;public bool Shown=true;public int Opacity=100;public Point At;}
    readonly List<Layer> layers=new List<Layer>();readonly Forms.CheckedListBox list=new Forms.CheckedListBox();readonly Forms.TrackBar opacity=new Forms.TrackBar();
    readonly PaintedSurface sheet=new PaintedSurface();readonly Forms.Label shown=new Forms.Label();readonly Func<string,string> text;readonly Action<string,string> note;bool filling;Point from;bool dragging;
    public PracticeLayers(Func<string,string> text,Action<string,string> note){
        this.text=text;this.note=note;Text=text("layers.title");ClientSize=new Size(860,500);StartPosition=Forms.FormStartPosition.CenterScreen;
        foreach(var key in new[]{"tree","house","sun","sky"})layers.Add(new Layer {Key=key,Name=text("layers."+key),At=key=="tree"?new Point(60,190):key=="house"?new Point(130,230):key=="sun"?new Point(430,40):Point.Empty});
        var side=new Forms.Panel {Dock=Forms.DockStyle.Right,Width=250,Padding=new Forms.Padding(10)};Controls.Add(side);sheet.Dock=Forms.DockStyle.Fill;sheet.BackColor=Color.White;Controls.Add(sheet);sheet.BringToFront();
        var buttons=new Forms.FlowLayoutPanel {Dock=Forms.DockStyle.Top,Height=80};
        foreach(var one in new[]{"up","down","copy","remove"}){var act=one;var b=new Forms.Button {Text=text("layers."+act),AutoSize=true};b.Click+=delegate {Act(act);};buttons.Controls.Add(b);}
        shown.Dock=Forms.DockStyle.Top;shown.Height=24;opacity.Dock=Forms.DockStyle.Top;opacity.Maximum=100;opacity.TickFrequency=10;opacity.LargeChange=10;opacity.AccessibleName=text("layers.opacity");
        list.Dock=Forms.DockStyle.Top;list.Height=140;list.Font=new Font("Segoe UI",12);list.AccessibleName=text("layers.list");
        side.Controls.Add(buttons);side.Controls.Add(opacity);side.Controls.Add(shown);side.Controls.Add(list);side.Controls.Add(new Forms.Label {Text=text("layers.list"),Dock=Forms.DockStyle.Top,Height=26,Font=new Font("Segoe UI",11)});
        Fill(0);
        list.SelectedIndexChanged+=delegate {if(filling || list.SelectedIndex<0)return;Show(layers[list.SelectedIndex]);note("layer_chosen",layers[list.SelectedIndex].Key);};
        list.ItemCheck+=delegate(object s,Forms.ItemCheckEventArgs e){if(filling)return;var one=layers[e.Index];one.Shown=e.NewValue==Forms.CheckState.Checked;note("layer_shown",one.Key+" "+(one.Shown?"on":"off"));sheet.Invalidate();};
        opacity.ValueChanged+=delegate {if(filling || list.SelectedIndex<0)return;var one=layers[list.SelectedIndex];one.Opacity=opacity.Value;shown.Text=text("layers.opacity")+": "+one.Opacity+"%";note("layer_opacity",one.Key+" "+one.Opacity);sheet.Invalidate();};
        sheet.Paint+=Draw;
        sheet.MouseDown+=delegate(object s,Forms.MouseEventArgs e){dragging=e.Button==Forms.MouseButtons.Left;from=e.Location;};
        sheet.MouseUp+=delegate(object s,Forms.MouseEventArgs e){
            if(!dragging || list.SelectedIndex<0)return;dragging=false;int dx=e.X-from.X,dy=e.Y-from.Y;if(Math.Abs(dx)+Math.Abs(dy)<6)return;
            var one=layers[list.SelectedIndex];one.At.Offset(dx,dy);note("layer_moved",one.Key+" "+dx+" "+dy);sheet.Invalidate();
        };
    }
    void Fill(int chosen){filling=true;list.Items.Clear();foreach(var one in layers)list.Items.Add(one.Name,one.Shown);if(layers.Count>0)list.SelectedIndex=Math.Min(chosen,layers.Count-1);filling=false;if(layers.Count>0)Show(layers[list.SelectedIndex]);sheet.Invalidate();}
    void Show(Layer one){filling=true;opacity.Value=one.Opacity;filling=false;shown.Text=text("layers.opacity")+": "+one.Opacity+"%";}
    void Act(string act){
        int i=list.SelectedIndex;if(i<0)return;var one=layers[i];
        if(act=="up" && i>0){layers.RemoveAt(i);layers.Insert(--i,one);}
        else if(act=="down" && i<layers.Count-1){layers.RemoveAt(i);layers.Insert(++i,one);}
        else if(act=="copy")layers.Insert(i,new Layer {Key=one.Key,Name=String.Format(text("layers.copied"),one.Name),Shown=one.Shown,Opacity=one.Opacity,At=new Point(one.At.X+20,one.At.Y+20)});
        else if(act=="remove")layers.RemoveAt(i);
        else return;
        note("layer_order",String.Join(",",layers.Select(l=>l.Key)));Fill(i);
    }
    void Draw(object sender,Forms.PaintEventArgs e){
        var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
        foreach(var one in Enumerable.Reverse(layers)){
            if(!one.Shown)continue;int a=one.Opacity*255/100;var p=one.At;Func<int,int,int,SolidBrush> ink=delegate(int r,int gr,int b){return new SolidBrush(Color.FromArgb(a,r,gr,b));};
            if(one.Key=="sky")using(var b=new LinearGradientBrush(new Rectangle(0,0,620,500),Color.FromArgb(a,110,180,240),Color.FromArgb(a,225,240,220),90f))g.FillRectangle(b,p.X,p.Y,620,500);
            if(one.Key=="sun")using(var b=ink(255,200,30))g.FillEllipse(b,p.X,p.Y,90,90);
            if(one.Key=="house"){using(var b=ink(200,90,70))g.FillRectangle(b,p.X,p.Y+70,190,130);using(var b=ink(120,50,45))g.FillPolygon(b,new[]{new Point(p.X-15,p.Y+72),new Point(p.X+95,p.Y),new Point(p.X+205,p.Y+72)});using(var b=ink(250,235,170))g.FillRectangle(b,p.X+30,p.Y+100,40,40);}
            if(one.Key=="tree"){using(var b=ink(110,75,45))g.FillRectangle(b,p.X+55,p.Y+120,26,120);using(var b=ink(45,130,60))g.FillEllipse(b,p.X,p.Y,136,150);}
        }
    }
}
// A first-person maze. Every key is one step, so a slow model can play it too. The moving ball is for quick ones.
sealed class PracticeMaze : Forms.Form {
    static readonly string[] map={"#########","#...#..R#","#.#.#.#.#","#.#...#.#","#.#####.#","#S......#","#########"};
    static readonly int[] dx={0,1,0,-1},dy={-1,0,1,0};int x=1,y=5,facing=1,ball,score;double phase;
    public PracticeMaze(Func<string,string> text,Action<string,string> note){
        Text=text("maze.title");ClientSize=new Size(800,480);FormBorderStyle=Forms.FormBorderStyle.FixedSingle;MaximizeBox=false;StartPosition=Forms.FormStartPosition.CenterScreen;
        var view=new PaintedSurface {Dock=Forms.DockStyle.Fill,BackColor=Color.Black};Controls.Add(view);ActiveControl=view;Func<Rectangle> place=delegate {return new Rectangle(610+(int)(70*Math.Sin(phase)),330,56,56);};
        var clock=new Forms.Timer {Interval=40};clock.Tick+=delegate {phase+=.025;view.Invalidate(new Rectangle(520,300,280,120));};clock.Start();FormClosed+=delegate {clock.Dispose();};
        view.Paint+=delegate(object s,Forms.PaintEventArgs e){
            var g=e.Graphics;g.SmoothingMode=SmoothingMode.None;g.FillRectangle(Brushes.SteelBlue,0,0,510,240);g.FillRectangle(Brushes.DarkOliveGreen,0,240,510,240);
            for(int col=0;col<510;col+=3){
                double turn=(col-255)/255.0*.55,look=(facing-1)*Math.PI/2+turn,rx=Math.Cos(look),ry=Math.Sin(look),far=0;char hit='#';bool side=false;
                while(far<12){far+=.02;double px=x+.5+rx*far,py=y+.5+ry*far;hit=map[(int)py][(int)px];if(hit=='#' || hit=='R'){double fx=px-Math.Floor(px),fy=py-Math.Floor(py);side=Math.Min(fx,1-fx)<Math.Min(fy,1-fy);break;}}
                double flat=Math.Max(.2,far*Math.Cos(turn));int tall=(int)Math.Min(480,330/flat),light=(int)Math.Max(40,230-flat*24)*(side?10:8)/10;
                using(var ink=new SolidBrush(hit=='R'?Color.FromArgb(light,20,20):Color.FromArgb(light,light*9/10,light*7/10)))g.FillRectangle(ink,col,240-tall/2,3,tall);
            }
            g.SmoothingMode=SmoothingMode.AntiAlias;using(var font=new Font("Segoe UI",11)){
                g.DrawString(text("maze.keys"),font,Brushes.White,new RectangleF(520,14,270,70));g.DrawString(text("maze.looking")+" "+text("maze.side"+facing),font,Brushes.Gold,520,88);g.DrawString(text("maze.catch")+" "+score,font,Brushes.White,520,300);
            }
            for(int r=0;r<map.Length;r++)for(int c=0;c<map[r].Length;c++)g.FillRectangle(map[r][c]=='#'?Brushes.DimGray:map[r][c]=='R'?Brushes.Red:Brushes.Black,540+c*20,120+r*20,19,19);
            var m=new Point(550+x*20,130+y*20);g.FillPolygon(Brushes.DeepSkyBlue,new[]{new Point(m.X+dx[facing]*9,m.Y+dy[facing]*9),new Point(m.X-dy[facing]*6-dx[facing]*6,m.Y+dx[facing]*6-dy[facing]*6),new Point(m.X+dy[facing]*6-dx[facing]*6,m.Y-dx[facing]*6-dy[facing]*6)});
            g.FillEllipse(Brushes.Orange,place());
        };
        view.MouseDown+=delegate(object s,Forms.MouseEventArgs e){view.Focus();bool good=place().Contains(e.Location);if(good){score++;view.Invalidate();}note("ball",good?"caught":"missed");ball++;};
        view.KeyDown+=delegate(object s,Forms.KeyEventArgs e){
            if(e.KeyCode==Forms.Keys.Left){facing=(facing+3)%4;note("maze_turn",facing.ToString());}
            else if(e.KeyCode==Forms.Keys.Right){facing=(facing+1)%4;note("maze_turn",facing.ToString());}
            else if(e.KeyCode==Forms.Keys.Up || e.KeyCode==Forms.Keys.Down){
                int way=e.KeyCode==Forms.Keys.Up?1:-1,nx=x+dx[facing]*way,ny=y+dy[facing]*way;
                if(map[ny][nx]=='#'){note("maze_step","wall");return;}
                x=nx;y=ny;note("maze_step",x+","+y);if(map[y][x]=='R')note("maze_goal","reached");
            } else return;
            view.Invalidate();
        };
    }
}
