// User-facing text must use translation keys only, including English. Edit language resources first.
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

sealed partial class Yak {
    readonly ComboBox provider=new ComboBox { ItemsSource=new[]{L("provider.local"),L("provider.openai"),L("provider.anthropic"),L("provider.router"),L("provider.gemini"),L("provider.deepseek")},SelectedIndex=0 };
    readonly PasswordBox secret=new PasswordBox { MaxLength=512 };
    readonly StackPanel credentials=new StackPanel { Visibility=Visibility.Collapsed };
    readonly ComboBox inputMode=new ComboBox { ItemsSource=new[]{L("mode.silent"),L("mode.active")},SelectedIndex=0 };
    readonly Canvas desk=new Canvas { Width=112,Height=46,Margin=new Thickness(0,0,12,0),Visibility=Visibility.Collapsed,IsHitTestVisible=false };
    readonly DispatcherTimer follow=new DispatcherTimer();
    readonly RotateTransform tilt=new RotateTransform();
    Ellipse hand,other,mouse,eyeLeft,eyeRight;
    bool shortcut;
    long typingUntil,clickUntil;
    string savedLocal;
    Ellipse Dot(Brush color,double x,double y,double w,double h){
        var dot=new Ellipse { Fill=color, Width=w,Height=h };
        Canvas.SetLeft(dot,x); Canvas.SetTop(dot,y); desk.Children.Add(dot); return dot;
    }
    void Interaction(StackPanel root){
        settings.Children.Insert(0,provider);
        credentials.Children.Add(new TextBlock{Text=L("provider.key")});
        credentials.Children.Add(secret);
        settings.Children.Insert(1,credentials);
        provider.SelectionChanged+=delegate {
            secret.Clear();
            if(provider.SelectedIndex==0){
                credentials.Visibility=Visibility.Collapsed; model.Text=savedLocal??"";
            }else{
                if(credentials.Visibility!=Visibility.Visible) savedLocal=model.Text;
                credentials.Visibility=Visibility.Visible; model.Clear();
            }
            llama.IsEnabled=provider.SelectedIndex==0;
        };
        targetPanel.Children.Add(inputMode);
        var group=new TransformGroup(); group.Children.Add(breath); group.Children.Add(tilt);
        pet.RenderTransform=group;
        desk.HorizontalAlignment=HorizontalAlignment.Right;
        Dot(Brushes.DarkSlateGray,6,10,100,34);
        for(int i=0;i<18;i++) Dot(Brushes.WhiteSmoke,16+(i%6)*8,20+(i/6)*6,6,4);
        mouse=Dot(Brushes.LightGray,77,15,14,21);
        hand=Dot(Brushes.DarkOrange,76,12,15,15);
        other=Dot(Brushes.DarkOrange,26,10,15,15);
        Dot(Brushes.White,44,0,12,12); Dot(Brushes.White,57,0,12,12);
        eyeLeft=Dot(Brushes.Black,48,4,5,5); eyeRight=Dot(Brushes.Black,61,4,5,5);
        root.Children.Add(desk);
        follow.Interval=TimeSpan.FromMilliseconds(42);
        follow.Tick+=delegate {
            if(child==null || inputMode.SelectedIndex!=1 || quiet.IsChecked==true || !SystemParameters.ClientAreaAnimation || !IsVisible){
                EndTracking(); return;
            }
            var p=System.Windows.Forms.Cursor.Position;
            var q=pet.PointFromScreen(new Point(p.X,p.Y));
            double x=Math.Tanh((q.X-pet.Width/2)/300),y=Math.Tanh((q.Y-pet.Height/2)/250);
            tilt.Angle=9*x;
            Canvas.SetLeft(eyeLeft,48+3*x);Canvas.SetLeft(eyeRight,61+3*x);
            Canvas.SetTop(eyeLeft,4+3*y);Canvas.SetTop(eyeRight,4+3*y);
            long now=DateTime.UtcNow.Ticks;
            Canvas.SetLeft(mouse,78+x*9);Canvas.SetTop(mouse,17+y*5);
            Canvas.SetLeft(hand,now<typingUntil?45:78+x*9);
            Canvas.SetTop(hand,now<typingUntil?20+5*Math.Sin(now/800000.0):12+y*5+(now<clickUntil?5:0));
            Canvas.SetTop(other,now<typingUntil?20-5*Math.Sin(now/800000.0):10);
        };
    }
    void EndTracking(){ follow.Stop(); desk.Visibility=Visibility.Collapsed; tilt.Angle=0; }
    bool ConfirmCloud(string mode){
        if(provider.SelectedIndex==0) return true;
        if(mode=="models" || mode=="reset" || mode=="tune" || mode=="results" || mode=="rollback"){status.Text=L("provider.local_only");return false;}
        if(mode!="task" && mode!="chat") return true;
        if(secret.Password.Length==0 || String.IsNullOrWhiteSpace(model.Text)){status.Text=L("provider.key")+" / "+L("provider.model");return false;}
        string fields=L("provider.goal");
        if(mode=="task") fields+=", "+L("provider.controls");
        if(mode=="task" && vision.IsChecked==true) fields+=", "+L("provider.image");
        if(memory.IsChecked==true) fields+=", "+L("provider.context");
        return MessageBox.Show(this,String.Format(L("provider.confirm"),provider.SelectedItem,fields),Title,MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)==MessageBoxResult.Yes;
    }
}
