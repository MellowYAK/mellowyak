// User-facing text must use translation keys only, including English. Edit language resources first.
using System;
using System.Windows;
using System.Windows.Controls;

sealed partial class Yak {
    readonly ComboBox provider=new ComboBox { ItemsSource=new[]{L("provider.local"),L("provider.openai"),L("provider.anthropic"),L("provider.router"),L("provider.gemini"),L("provider.deepseek")},SelectedIndex=0 };
    readonly PasswordBox secret=new PasswordBox { MaxLength=512 };
    readonly StackPanel credentials=new StackPanel { Visibility=Visibility.Collapsed };
    readonly ComboBox inputMode=new ComboBox { ItemsSource=new[]{L("mode.silent"),L("mode.active")},SelectedIndex=0 };
    bool shortcut;
    string savedLocal;
    void Interaction(){
        settings.Children.Insert(0,provider);
        credentials.Children.Add(new TextBlock{Text=L("provider.key")});
        credentials.Children.Add(secret);
        settings.Children.Insert(1,credentials);
        provider.SelectionChanged+=delegate {
            secret.Password=ReadKey(provider.SelectedIndex);
            if(provider.SelectedIndex==0){
                credentials.Visibility=Visibility.Collapsed; model.Text=savedLocal??"";
            }else{
                if(credentials.Visibility!=Visibility.Visible) savedLocal=model.Text;
                credentials.Visibility=Visibility.Visible; model.Clear();
            }
            llama.IsEnabled=provider.SelectedIndex==0;
        };
        targetPanel.Children.Add(inputMode);
    }
    bool ConfirmCloud(string mode){
        if(provider.SelectedIndex==0) return true;
        if(mode=="models" || mode=="reset" || mode=="tune" || mode=="results" || mode=="rollback"){status.Text=L("provider.local_only");return false;}
        if(mode!="task" && mode!="chat") return true;
        if(secret.Password.Length==0 || String.IsNullOrWhiteSpace(model.Text)){status.Text=L("provider.key")+" / "+L("provider.model");return false;}
        string fields=L("provider.goal");
        if(mode=="chat" && fileLabel.Text.Length>0)fields+=", "+L("chat.fileContent")+" "+fileLabel.Text;
        if(mode=="task") fields+=", "+L("provider.controls");
        if(mode=="task" && vision.IsChecked==true) fields+=", "+L("provider.image");
        if(memory.IsChecked==true) fields+=", "+L("provider.context");
        return MessageBox.Show(this,String.Format(L("provider.confirm"),provider.SelectedItem,fields),Title,MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)==MessageBoxResult.Yes;
    }
}
