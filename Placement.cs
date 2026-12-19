// User-facing text must use translation keys only, including English. Edit language resources first.
using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Forms=System.Windows.Forms;

sealed partial class Yak {
    readonly CheckBox classic=Option("pet.classic");
    readonly ScaleTransform zoom=new ScaleTransform();
    readonly Slider sizeControl=new Slider {Minimum=70,Maximum=160,Value=100,TickFrequency=10,IsSnapToTickEnabled=true};
    string monitorName="";
    int marginX=12,marginY=4;
    bool held,dragging;
    System.Drawing.Point origin;
    double startLeft,startTop;
    string LayoutPath {get{return Path.Combine(home,"desktop.txt");}}
    Matrix Units(){
        var source=PresentationSource.FromVisual(this);
        return source==null?Matrix.Identity:source.CompositionTarget.TransformFromDevice;
    }
    Rect Area(Forms.Screen screen){
        var a=screen.WorkingArea;
        var m=Units();
        return new Rect(m.Transform(new Point(a.Left,a.Top)),m.Transform(new Point(a.Right,a.Bottom)));
    }
    void Anchor(){
        if(dragging || ActualWidth<=0)return;
        var screen=Forms.Screen.PrimaryScreen;
        foreach(var s in Forms.Screen.AllScreens)if(s.DeviceName==monitorName)screen=s;
        var area=Area(screen);
        FitCard(area.Height-176*zoom.ScaleY-48);
        Left=Math.Max(area.Left,area.Right-ActualWidth-marginX);
        Top=Math.Max(area.Top,area.Bottom-ActualHeight-marginY);
    }
    void SaveLayout(){
        try{
            Directory.CreateDirectory(home);
            File.WriteAllLines(LayoutPath,new[]{monitorName,marginX.ToString(),marginY.ToString(),
                ((int)sizeControl.Value).ToString(),classic.IsChecked.ToString()});
        }catch(IOException){status.Text=L("ui.cannot_save_preferences");}
        catch(UnauthorizedAccessException){status.Text=L("ui.cannot_save_preferences");}
    }
    void ScreensChanged(object sender,EventArgs e){
        Dispatcher.BeginInvoke(new Action(Anchor));
    }
    void LayoutControls(){
        try{
            var a=File.ReadAllLines(LayoutPath);
            int x,y,z;
            if(a.Length==5 && Int32.TryParse(a[1],out x) && Int32.TryParse(a[2],out y) && Int32.TryParse(a[3],out z)){
                monitorName=a[0];marginX=Math.Max(0,x);marginY=Math.Max(0,y);
                sizeControl.Value=Math.Max(70,Math.Min(160,z));classic.IsChecked=a[4]=="True";
            }
        }catch(IOException){}catch(UnauthorizedAccessException){}
        zoom.ScaleX=zoom.ScaleY=sizeControl.Value/100;
        settings.Children.Add(classic);
        settings.Children.Add(new TextBlock {Text=L("pet.size")});
        settings.Children.Add(sizeControl);
        Add(settings,L("pet.reset"),delegate {
            monitorName="";marginX=12;marginY=4;sizeControl.Value=100;Anchor();SaveLayout();
        });
        classic.Click+=delegate {Draw();SaveLayout();};
        sizeControl.ValueChanged+=delegate {
            zoom.ScaleX=zoom.ScaleY=sizeControl.Value/100;Anchor();SaveLayout();
        };
        Loaded+=delegate {Anchor();Microsoft.Win32.SystemEvents.DisplaySettingsChanged+=ScreensChanged;};
        Closed+=delegate {Microsoft.Win32.SystemEvents.DisplaySettingsChanged-=ScreensChanged;};
        pet.MouseLeftButtonDown+=delegate {
            MarkActive();
            origin=Forms.Cursor.Position;startLeft=Left;startTop=Top;
            held=pet.CaptureMouse();
        };
        pet.MouseMove+=delegate {
            if(!held || Mouse.LeftButton!=MouseButtonState.Pressed)return;
            var p=Forms.Cursor.Position;
            var delta=Units().Transform(new Vector(p.X-origin.X,p.Y-origin.Y));
            if(!dragging && delta.Length<5)return;
            dragging=true;Left=startLeft+delta.X;Top=startTop+delta.Y;
        };
        pet.LostMouseCapture+=delegate {
            if(held){held=dragging=false;Anchor();}
        };
        pet.MouseLeftButtonUp+=delegate {
            if(!held)return;
            held=false;pet.ReleaseMouseCapture();
            if(!dragging){
                if(wakeOnClick.IsChecked==true && mood==Mood.Rest && elapsed.ElapsedMilliseconds>=SleepThreshold()){
                    elapsed.Restart();Draw();return;
                }
                Open();return;
            }
            dragging=false;
            var s=Forms.Screen.FromPoint(Forms.Cursor.Position);
            var area=Area(s);monitorName=s.DeviceName;
            marginX=(int)Math.Max(0,area.Right-Left-ActualWidth);
            marginY=(int)Math.Max(0,area.Bottom-Top-ActualHeight);
            Anchor();SaveLayout();
        };
    }
}
