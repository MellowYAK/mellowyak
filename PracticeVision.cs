// User-facing text must use translation keys only, including English. Edit language resources first.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using Forms=System.Windows.Forms;
// A chart for the eyes of a model. Everything is painted, so only the picture can answer. It is different every time it opens.
sealed class PracticeVision : Forms.Form {
    public PracticeVision(Func<string,string> text,Action<string,string> note){
        Text=text("vision.title");ClientSize=new Size(1000,640);FormBorderStyle=Forms.FormBorderStyle.FixedSingle;MaximizeBox=false;StartPosition=Forms.FormStartPosition.CenterScreen;
        var random=new Random();const string letters="ACDEFHKLMNPRTUVXY34679";int[] sizes={34,24,18,14,11,9};
        var codes=sizes.Select(x=>new string(Enumerable.Range(0,6).Select(i=>letters[random.Next(letters.Length)]).ToArray())).ToArray();
        // Colour and kind of each figure in the field.
        int greens=random.Next(4,10);var figures=Enumerable.Range(0,24).Select(i=>i<greens?0:1+random.Next(3)).OrderBy(i=>random.Next()).ToArray();var round=figures.Select(i=>random.Next(2)==0).ToArray();
        int level=random.Next(12,89);var on=Enumerable.Range(0,4).Select(i=>random.Next(2)==0).ToArray();on[random.Next(4)]=true;
        int target=random.Next(18);var marks=Enumerable.Range(0,18).Select(i=>new Point(40+i%9*104+random.Next(40),530+i/9*52+random.Next(18))).ToArray();
        note("vision_codes",String.Join(" ",codes));note("vision_green",greens.ToString());note("vision_gauge",level.ToString());note("vision_switches",String.Join(" ",on.Select((v,i)=>(i+1)+(v?"on":"off"))));
        var hit=Point.Empty;var sheet=new PaintedSurface {Dock=Forms.DockStyle.Fill,BackColor=Color.White};Controls.Add(sheet);ActiveControl=sheet;
        sheet.Paint+=delegate(object s,Forms.PaintEventArgs e){
            var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;int y=46;
            using(var font=new Font("Segoe UI",11,FontStyle.Bold)){
                g.DrawString(text("vision.lines"),font,Brushes.Teal,30,14);g.DrawString(text("vision.figures"),font,Brushes.Teal,400,14);g.DrawString(text("vision.switches"),font,Brushes.Teal,30,268);g.DrawString(text("vision.gauge"),font,Brushes.Teal,400,268);g.DrawString(text("vision.marks"),font,Brushes.Teal,30,484);
            }
            for(int i=0;i<sizes.Length;i++){using(var font=new Font("Segoe UI",sizes[i],GraphicsUnit.Pixel))g.DrawString(codes[i],font,Brushes.Black,30,y);y+=sizes[i]+16;}
            var colors=new[]{Color.ForestGreen,Color.Crimson,Color.RoyalBlue,Color.Goldenrod};
            for(int i=0;i<24;i++){var r=new Rectangle(404+i%8*68,48+i/8*68,36,36);using(var b=new SolidBrush(colors[figures[i]]))if(round[i])g.FillEllipse(b,r);else g.FillRectangle(b,r);}
            for(int i=0;i<4;i++){
                var r=new Rectangle(80,300+i*42,56,26);using(var b=new SolidBrush(on[i]?Color.Teal:Color.Silver)){g.FillEllipse(b,r.Left,r.Top,26,26);g.FillEllipse(b,r.Right-26,r.Top,26,26);g.FillRectangle(b,r.Left+13,r.Top,30,26);}
                g.FillEllipse(Brushes.White,on[i]?r.Right-23:r.Left+3,r.Top+3,20,20);using(var font=new Font("Segoe UI",12))g.DrawString((i+1).ToString(),font,Brushes.Black,44,r.Top);
            }
            using(var pen=new Pen(Color.Gainsboro,20))g.DrawArc(pen,440,310,260,260,180,180);
            using(var font=new Font("Segoe UI",10))for(int v=0;v<=100;v+=10){double a=Math.PI*(1-v/100.0);g.DrawLine(Pens.Black,(float)(570+112*Math.Cos(a)),(float)(440-112*Math.Sin(a)),(float)(570+(v%50==0?98:104)*Math.Cos(a)),(float)(440-(v%50==0?98:104)*Math.Sin(a)));if(v%20==0)g.DrawString(v.ToString(),font,Brushes.Black,(float)(560+154*Math.Cos(a)),(float)(431-150*Math.Sin(a)));}
            double at=Math.PI*(1-level/100.0);using(var pen=new Pen(Color.Crimson,4))g.DrawLine(pen,570,440,(float)(570+108*Math.Cos(at)),(float)(440-108*Math.Sin(at)));g.FillEllipse(Brushes.Black,563,433,14,14);
            for(int i=0;i<marks.Length;i++)using(var b=new SolidBrush(i==target?Color.Red:Color.DimGray))g.FillRectangle(b,marks[i].X-5,marks[i].Y-5,10,10);
            // Like most programs, this one shows where it was pressed.
            if(!hit.IsEmpty)using(var pen=new Pen(Color.Black,2))g.DrawEllipse(pen,hit.X-14,hit.Y-14,28,28);
        };
        sheet.MouseDown+=delegate(object s,Forms.MouseEventArgs e){sheet.Focus();hit=e.Location;sheet.Invalidate();note("vision_press",(e.X-marks[target].X)+" "+(e.Y-marks[target].Y));};
    }
}
// A lamp that turns green after a while. It turns yellow first, which is not the sign. What counts is how fast the press comes.
sealed class PracticeReflex : Forms.Form {
    public PracticeReflex(Func<string,string> text,Action<string,string> note){
        Text=text("reflex.title");ClientSize=new Size(620,420);FormBorderStyle=Forms.FormBorderStyle.FixedSingle;MaximizeBox=false;StartPosition=Forms.FormStartPosition.CenterScreen;
        var random=new Random();var lamp=new Rectangle(230+random.Next(-120,120),130,150,150);int state=0;string result="";int late=0;var since=new System.Diagnostics.Stopwatch();
        var sheet=new PaintedSurface {Dock=Forms.DockStyle.Fill,BackColor=Color.FromArgb(24,32,38)};Controls.Add(sheet);ActiveControl=sheet;
        // The lamp stays grey until the pointer rests on it, so that thinking time before that is not counted.
        var clock=new Forms.Timer {Interval=1500};clock.Tick+=delegate {
            if(state==0){if(!lamp.Contains(sheet.PointToClient(Forms.Cursor.Position)))return;state=1;clock.Interval=1000+random.Next(1500);return;}
            if(state==1){state=2;clock.Interval=1200+random.Next(2500);}else if(state==2){state=3;clock.Interval=1200;since.Restart();}else if(state==3){state=0;late++;clock.Interval=400;result=text("reflex.late");note("reflex_late",late.ToString());} // Missed: it starts again, as in most games.
            sheet.Invalidate();if(state==3)sheet.Update();
        };clock.Start();FormClosed+=delegate {clock.Dispose();};
        sheet.Paint+=delegate(object s,Forms.PaintEventArgs e){
            var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;using(var b=new SolidBrush(state<2?Color.DimGray:state==2?Color.Gold:state==3?Color.LimeGreen:Color.SteelBlue))g.FillEllipse(b,lamp);
            using(var font=new Font("Segoe UI",13)){g.DrawString(text("reflex.help"),font,Brushes.White,new RectangleF(24,18,570,80));g.DrawString(result,font,Brushes.Gold,24,350);}
        };
        sheet.MouseDown+=delegate(object s,Forms.MouseEventArgs e){
            sheet.Focus();if(state==4 || !lamp.Contains(e.Location))return;
            if(state==3){result=text("reflex.time")+" "+String.Format(text("unit.ms"),since.ElapsedMilliseconds);note("reflex_ms",since.ElapsedMilliseconds.ToString());}else{result=text("reflex.early");note("reflex_early",state.ToString());}
            state=4;clock.Stop();sheet.Invalidate();
        };
    }
}
