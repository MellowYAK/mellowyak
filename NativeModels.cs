// User-facing text must use translation keys only, including English. Edit language resources first.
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
    string[] nativeModelIds;
    bool nativeFiltering;
    readonly TextBox nativeModelSearch=ModelSearchBox();
    readonly TextBlock nativeModelMatches=new TextBlock {TextWrapping=TextWrapping.Wrap};
    void ApplyNativeModelSearch(){
        if(nativeModelIds==null)return;
        nativeFiltering=true;
        try{
            int count=SearchModels(choices,nativeModelIds,nativeModelSearch.Text,false,model.Text.Trim());
            nativeModelMatches.Text=String.Format(L("catalog.matches"),count,nativeModelIds.Length);
        }finally{nativeFiltering=false;}
    }
    readonly ComboBox choices=new ComboBox { MinWidth=115, MaxWidth=195, Margin=new Thickness(3) };
    readonly TextBox contextSize=new TextBox { Text="4096", Width=55, Margin=new Thickness(3) };
    readonly TextBox split=new TextBox {MaxLength=80,Margin=new Thickness(3)};
    readonly TextBox gpuLayers=new TextBox { Text="0", Width=42, Margin=new Thickness(3) };
    readonly TextBlock nativeStatus=new TextBlock { TextWrapping=TextWrapping.Wrap, Margin=new Thickness(4) };
    void NativePanel(){
        choices.SelectionChanged+=delegate { if(!nativeFiltering && choices.SelectedItem!=null) model.Text=choices.SelectedItem.ToString(); };
        ModelSearchCaption(settings,nativeModelSearch);
        nativeModelSearch.TextChanged+=delegate {ApplyNativeModelSearch();};
        settings.Children.Add(nativeModelMatches);
        var r=Row(); r.Children.Add(choices);
        Add(r,L("ui.load_gguf"),LoadNative);
        Add(r,L("ui.unload"),delegate { if(child==null) UnloadNative(); });
        settings.Children.Add(r);
        var options=Row();
        options.Children.Add(new TextBlock { Text=L("ui.context"), VerticalAlignment=VerticalAlignment.Center });
        options.Children.Add(contextSize);
        options.Children.Add(new TextBlock { Text=L("ui.gpu_layers"), VerticalAlignment=VerticalAlignment.Center });
        options.Children.Add(gpuLayers);
        settings.Children.Add(options);
        settings.Children.Add(new TextBlock {Text=L("lab.split"),TextWrapping=TextWrapping.Wrap});
        settings.Children.Add(split);settings.Children.Add(nativeStatus);
        Closed+=delegate { UnloadNative(); };
        try {
            var lines=File.ReadAllLines(prefsFile);
            if(lines.Length>=15) split.Text=lines[14];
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
                nativeStatus.Text=L("ui.unloaded");
            } catch(Exception){nativeStatus.Text=L("ui.check_server");}
        }
    }
    async void LoadNative(){
        if(provider.SelectedIndex!=0){status.Text=L("provider.local_only");return;}
        if(owned!=null || loading || child!=null) return;
        string extra="";
        if(!String.IsNullOrWhiteSpace(split.Text)){
            string[] parts=split.Text.Trim().Split(',');
            if(parts.Length<2 || parts.Length>16){nativeStatus.Text=L("lab.invalid");return;}
            foreach(string part in parts){
                int weight;
                if(!Int32.TryParse(part,System.Globalization.NumberStyles.None,System.Globalization.CultureInfo.InvariantCulture,out weight) || weight<1 || weight>10000){
                    nativeStatus.Text=L("lab.invalid");return;
                }
            }
            extra=" --split-mode layer --tensor-split "+String.Join(",",parts);
        }
        int ctx,layers;
        if(!Int32.TryParse(contextSize.Text,out ctx)||ctx<512||ctx>131072||
            !Int32.TryParse(gpuLayers.Text,out layers)||layers<0||layers>999){
            nativeStatus.Text=L("studio.range"); return;
        }
        var server=new OpenFileDialog { Title=L("ui.select_trusted_llama_server_exe"),Filter=L("file.server")+"|llama-server.exe" };
        if(server.ShowDialog(this)!=true || !String.Equals(Path.GetFileName(server.FileName),"llama-server.exe",StringComparison.OrdinalIgnoreCase)) return;
        var file=new OpenFileDialog { Filter=L("file.gguf")+"|*.gguf" };
        if(file.ShowDialog(this)!=true) return;
        int id=++generation;
        try {
            using(var f=File.OpenRead(file.FileName)) using(var reader=new BinaryReader(f)){
                if(reader.ReadUInt32()!=0x46554747) throw new InvalidDataException();
            }
            foreach(var endpoint in System.Net.NetworkInformation.IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners())
                if(endpoint.Port==8080){nativeStatus.Text=L("ui.port_in_use");return;}
            loading=true;
            var asset=new FileInfo(file.FileName);
            string alias;
            using(var sha=System.Security.Cryptography.SHA256.Create()){
                var identity=asset.FullName+"|"+asset.Length+"|"+asset.LastWriteTimeUtc.Ticks;
                alias="yak-"+BitConverter.ToString(sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(identity))).Replace("-","").Substring(0,24);
            }
            Directory.CreateDirectory(home);
            var info=new ProcessStartInfo(server.FileName,"-m \""+file.FileName+"\" --alias "+alias+" --host 127.0.0.1 --port 8080 -c "+ctx+" -ngl "+layers+extra);
            info.WorkingDirectory=home; info.UseShellExecute=false; info.CreateNoWindow=true;
            owned=Process.Start(info);
            nativeStatus.Text=L("ui.loading_model");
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
                    loading=false; managedSelected=false;llama.IsChecked=true; model.Text=alias;
                    nativeStatus.Text=Path.GetFileName(file.FileName); return;
                }
            }
            throw new TimeoutException();
        } catch(Exception ex){
            if(id!=generation) return;
            UnloadNative(); nativeStatus.Text=L("ui.check_server")+" · "+ex.GetType().Name;
        }
    }
}
