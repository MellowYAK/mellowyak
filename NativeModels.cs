using System;
using System.IO;
using System.Diagnostics;
using System.Net;
using System.Windows;
using System.Windows.Controls;
using System.Threading.Tasks;
using Microsoft.Win32;

sealed partial class Yak {
    Process owned;
    bool loading;
    int generation;
    readonly ComboBox choices=new ComboBox { MinWidth=115, MaxWidth=195, Margin=new Thickness(3) };
    readonly TextBox contextSize=new TextBox { Text="4096", Width=55, Margin=new Thickness(3) };
    readonly TextBox gpuLayers=new TextBox { Text="0", Width=42, Margin=new Thickness(3) };
    readonly TextBlock nativeStatus=new TextBlock { TextWrapping=TextWrapping.Wrap, Margin=new Thickness(4) };
    void NativePanel(){
        choices.SelectionChanged+=delegate { if(choices.SelectedItem!=null) model.Text=choices.SelectedItem.ToString(); };
        var r=Row(); r.Children.Add(choices);
        Add(r,L("Load GGUF"),LoadNative);
        Add(r,L("Unload"),delegate { if(child==null) UnloadNative(); });
        settings.Children.Add(r);
        var options=Row();
        options.Children.Add(new TextBlock { Text=L("Context"), VerticalAlignment=VerticalAlignment.Center });
        options.Children.Add(contextSize);
        options.Children.Add(new TextBlock { Text=L("GPU layers"), VerticalAlignment=VerticalAlignment.Center });
        options.Children.Add(gpuLayers);
        settings.Children.Add(options); settings.Children.Add(nativeStatus);
        Closed+=delegate { UnloadNative(); };
        try {
            var lines=File.ReadAllLines(prefsFile);
            if(lines.Length>=10){contextSize.Text=lines[8];gpuLayers.Text=lines[9];}
        } catch(IOException) {} catch(UnauthorizedAccessException) {}
    }
    void UnloadNative(){
        generation++;
        loading=false;
        var proc=owned;
        if(proc!=null){
            try {
                if(!proc.HasExited) proc.Kill();
                proc.Dispose(); owned=null;
                nativeStatus.Text=L("Unloaded");
            } catch(Exception){nativeStatus.Text=L("Check server");}
        }
    }
    async void LoadNative(){
        if(owned!=null || loading || child!=null) return;
        int ctx,layers;
        if(!Int32.TryParse(contextSize.Text,out ctx)||ctx<512||ctx>131072||
            !Int32.TryParse(gpuLayers.Text,out layers)||layers<0||layers>999){
            nativeStatus.Text="512–131072 / 0–999"; return;
        }
        var server=new OpenFileDialog { Title=L("Select trusted llama-server.exe"),Filter="llama-server.exe|llama-server.exe" };
        if(server.ShowDialog(this)!=true || !String.Equals(Path.GetFileName(server.FileName),"llama-server.exe",StringComparison.OrdinalIgnoreCase)) return;
        var file=new OpenFileDialog { Filter="GGUF|*.gguf" };
        if(file.ShowDialog(this)!=true) return;
        int id=++generation;
        try {
            using(var f=File.OpenRead(file.FileName)) using(var reader=new BinaryReader(f)){
                if(reader.ReadUInt32()!=0x46554747) throw new InvalidDataException();
            }
            foreach(var endpoint in System.Net.NetworkInformation.IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners())
                if(endpoint.Port==8080){nativeStatus.Text=L("Port in use");return;}
            loading=true;
            string alias="yak-"+Guid.NewGuid().ToString("N").Substring(0,10);
            Directory.CreateDirectory(home);
            var info=new ProcessStartInfo(server.FileName,"-m \""+file.FileName+"\" --alias "+alias+" --host 127.0.0.1 --port 8080 -c "+ctx+" -ngl "+layers);
            info.WorkingDirectory=home; info.UseShellExecute=false; info.CreateNoWindow=true;
            owned=Process.Start(info);
            nativeStatus.Text=L("Loading model");
            for(int i=0;i<120;i++){
                await Task.Delay(500);
                if(id!=generation) return;
                if(owned.HasExited) break;
                bool ready=await Task.Run(delegate {
                    try {
                        var req=(HttpWebRequest)WebRequest.Create("http://127.0.0.1:8080/v1/models");
                        req.Timeout=700; req.ReadWriteTimeout=700; req.Proxy=null; req.AllowAutoRedirect=false;
                        using(var res=req.GetResponse()) using(var r=new StreamReader(res.GetResponseStream()))
                            return r.ReadToEnd().Contains(alias);
                    } catch(Exception){return false;}
                });
                if(id!=generation) return;
                if(ready && !owned.HasExited){
                    loading=false; llama.IsChecked=true; model.Text=alias;
                    nativeStatus.Text=Path.GetFileName(file.FileName); return;
                }
            }
            throw new TimeoutException();
        } catch(Exception ex){
            if(id!=generation) return;
            UnloadNative(); nativeStatus.Text=L("Check server")+" · "+ex.GetType().Name;
        }
    }
}
