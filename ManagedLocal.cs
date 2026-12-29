// User-facing text must use translation keys only, including English. Edit language resources first.
using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

sealed partial class Yak {
    const string ManagedAlias="yak-local-qwen3-4b";
    const string EngineVersion="b13368";
    const string ServerZip="llama-b13368-bin-win-cuda-12.4-x64.zip";
    const string CudaZip="cudart-llama-bin-win-cuda-12.4-x64.zip";
    const string ModelFile="Qwen3-4B-Q4_K_M.gguf";
    const string ServerHash="3295675782a69300436556f588fc56c3bd09200c6c9a259aca1114c0bcd56654";
    const string CudaHash="8c79a9b226de4b3cacfd1f83d24f962d0773be79f1e7b75c6af4ded7e32ae1d6";
    const string ModelHash="7485fe6f11af29433bc51cab58009521f205840f5b4ae3a32fa7f92e8534fdf5";
    const string EngineBase="https://github.com/ggml-org/llama.cpp/releases/download/b13368/";
    const string ModelUrl="https://huggingface.co/Qwen/Qwen3-4B-GGUF/resolve/bc640142c66e1fdd12af0bd68f40445458f3869b/Qwen3-4B-Q4_K_M.gguf";
    bool managedSelected,managedStarting;
    Process managedServer;
    CancellationTokenSource managedCancel,installCancel;
    volatile bool managedGpu;
    readonly object managedLogLock=new object();
    readonly List<string> managedLog=new List<string>();
    volatile bool managedCapture;
    string lastReadiness="";
    void ManagedLog(string line) {
        if(!managedCapture || line==null)return;
        line=Regex.Replace(line,@"\x1B\[[0-9;]*[A-Za-z]","");
        line=line.Replace(home,"<local>");
        string profile=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if(!String.IsNullOrEmpty(profile))line=line.Replace(profile,"<profile>");
        if(line.Length>500)line=line.Substring(0,500);
        lock(managedLogLock){
            if(managedLog.Count>=240)managedLog.RemoveAt(0);
            managedLog.Add(DateTime.UtcNow.ToString("o")+" "+line);
        }
    }
    void ManagedOutput(string stream,string data) {
        if(data==null)return;
        string line=Regex.Replace(data,@"\x1B\[[0-9;]*[A-Za-z]","");
        if(Regex.IsMatch(line,@"offloaded\s+[1-9][0-9]*/[0-9]+\s+layers\s+to\s+GPU",RegexOptions.IgnoreCase))managedGpu=true;
        ManagedLog(stream+" "+line);
    }
    void SaveManagedLog() {
        managedCapture=false;
        try{
            string dir=Path.Combine(home,"Logs","Private","LocalAI");
            Directory.CreateDirectory(dir);
            string current=Path.Combine(dir,"startup.log");
            if(File.Exists(current)){
                string previous=Path.Combine(dir,"startup.previous.log");
                if(File.Exists(previous))File.Delete(previous);
                File.Move(current,previous);
            }
            lock(managedLogLock)File.WriteAllLines(current,managedLog);
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
    string ManagedRoot {get{return Path.Combine(home,"Runtime","LocalAI");}}
    string ManagedEngine {get{return Path.Combine(ManagedRoot,"managed-b13368-cuda12.4");}}
    // All of Yak's models stand in one folder: the one chosen in the model studio, else Yak's own. A model that still lies in Yak's own folder is found there.
    string ModelsHome {get{
        try{
            var m=System.Text.RegularExpressions.Regex.Match(File.ReadAllText(Path.Combine(home,"models-folder.json")),"\"folder\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
            if(m.Success){var chosen=m.Groups[1].Value.Replace("\\\\","\\");if(Directory.Exists(chosen))return chosen;}
        }catch(IOException){}catch(UnauthorizedAccessException){}
        return Path.Combine(home,"Models");
    }}
    string ManagedModel {get{
        var there=Path.Combine(ModelsHome,"Qwen3-4B",ModelFile);var old=Path.Combine(home,"Models","Qwen3-4B",ModelFile);
        return !File.Exists(there) && File.Exists(old)?old:there;
    }}
    string ManagedInstallStatus() {
        if(managedServer!=null)try{if(!managedServer.HasExited && managedGpu)return L("local.running");}catch(Exception){}
        if(File.Exists(Path.Combine(ManagedEngine,"verified.txt")) &&
           File.Exists(Path.Combine(ManagedEngine,"llama-server.exe")) &&
           File.Exists(ManagedModel) && new FileInfo(ManagedModel).Length==2497280256L)return L("local.installed");
        return Directory.Exists(ManagedRoot) || File.Exists(ManagedModel) ? L("local.incomplete") : L("local.absent");
    }
    static string LocalHash(string file) {
        using(var sha=SHA256.Create()) using(var stream=File.OpenRead(file))
            return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","").ToLowerInvariant();
    }
    static async Task<bool> MatchesHash(string file,string expected,CancellationToken cancel) {
        if(!File.Exists(file))return false;
        return await Task.Run(delegate {cancel.ThrowIfCancellationRequested();return LocalHash(file)==expected;},cancel);
    }
    static async Task FetchManaged(string url,string file,string hash,long length,TextBlock report,CancellationToken cancel) {
        if(await MatchesHash(file,hash,cancel))return;
        if(File.Exists(file))File.Move(file,file+".invalid-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        string part=file+".part";
        long offset=File.Exists(part)?new FileInfo(part).Length:0;
        if(offset>length){File.Delete(part);offset=0;}
        if(offset<length){
            ServicePointManager.SecurityProtocol|=SecurityProtocolType.Tls12;
            var request=(HttpWebRequest)WebRequest.Create(url);
            request.Timeout=45000;request.ReadWriteTimeout=45000;
            if(offset>0)request.AddRange(offset);
            using(cancel.Register(delegate {request.Abort();}))
            using(var response=(HttpWebResponse)await request.GetResponseAsync()){
                if(response.ResponseUri.Scheme!="https")throw new IOException();
                bool resume=offset>0 && response.StatusCode==HttpStatusCode.PartialContent;
                if(resume && !(response.Headers["Content-Range"]??"").StartsWith("bytes "+offset+"-",StringComparison.Ordinal))
                    throw new IOException();
                if(!resume)offset=0;
                using(var source=response.GetResponseStream())
                using(var dest=new FileStream(part,resume?FileMode.Append:FileMode.Create,FileAccess.Write,FileShare.None)){
                    var buffer=new byte[1024*1024];int n,last=-1;
                    while((n=await source.ReadAsync(buffer,0,buffer.Length,cancel))>0){
                        cancel.ThrowIfCancellationRequested();
                        offset+=n;if(offset>length)throw new IOException();
                        await dest.WriteAsync(buffer,0,n,cancel);
                        int percent=(int)(offset*100/length);
                        if(percent!=last){last=percent;report.Text=String.Format(L("local.download"),Path.GetFileName(file),percent);}
                    }
                }
            }
        }
        if(!await MatchesHash(part,hash,cancel)){if(File.Exists(part))File.Delete(part);throw new InvalidDataException();}
        cancel.ThrowIfCancellationRequested();
        File.Move(part,file);
    }
    static void UnpackManaged(string archive,string folder,CancellationToken cancel) {
        string root=Path.GetFullPath(folder)+Path.DirectorySeparatorChar;
        using(var zip=ZipFile.OpenRead(archive)){
            foreach(var entry in zip.Entries){
                cancel.ThrowIfCancellationRequested();
                string dest=Path.GetFullPath(Path.Combine(folder,entry.FullName));
                if(!dest.StartsWith(root,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException();
                if(String.IsNullOrEmpty(entry.Name)){Directory.CreateDirectory(dest);continue;}
                Directory.CreateDirectory(Path.GetDirectoryName(dest));
                using(var input=entry.Open())using(var output=new FileStream(dest,FileMode.Create,FileAccess.Write,FileShare.None))
                    input.CopyTo(output);
            }
        }
    }
    static bool CompatibleManagedGpu() {
        try{
            string exe=Path.Combine(Environment.SystemDirectory,"nvidia-smi.exe");
            if(!File.Exists(exe))return false;
            var start=new ProcessStartInfo(exe,"--query-gpu=driver_version,memory.total --format=csv,noheader,nounits"){
                UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true};
            using(var p=Process.Start(start)){
                if(!p.WaitForExit(5000)){p.Kill();return false;}
                foreach(string line in p.StandardOutput.ReadToEnd().Split('\n')){
                    var fields=line.Split(',');int memory;Version driver;
                    if(fields.Length==2 && Version.TryParse(fields[0].Trim(),out driver) && driver>=new Version(551,61) &&
                       Int32.TryParse(fields[1].Trim(),out memory) && memory>=6144)return true;
                }
            }
        }catch(Exception){}
        return false;
    }
    async Task InstallManaged(TextBlock report,CancellationToken cancel) {
        if(!await Task.Run(()=>CompatibleManagedGpu()))throw new NotSupportedException();
        if(!File.Exists(Path.Combine(Environment.SystemDirectory,"vcruntime140.dll")) ||
           !File.Exists(Path.Combine(Environment.SystemDirectory,"msvcp140.dll")))throw new System.ComponentModel.Win32Exception(126);
        var drive=new DriveInfo(Path.GetPathRoot(home));
        if(drive.AvailableFreeSpace<8L*1024*1024*1024 && !File.Exists(ManagedModel))throw new System.ComponentModel.Win32Exception(112);
        string cache=Path.Combine(ManagedRoot,"b13368-download");
        await FetchManaged(EngineBase+ServerZip,Path.Combine(cache,ServerZip),ServerHash,389543210,report,cancel);
        await FetchManaged(EngineBase+CudaZip,Path.Combine(cache,CudaZip),CudaHash,391443627,report,cancel);
        await FetchManaged(ModelUrl,ManagedModel,ModelHash,2497280256L,report,cancel);
        string marker=Path.Combine(ManagedEngine,"verified.txt");
        if(File.Exists(marker) && File.ReadAllText(marker)==ServerHash+CudaHash &&
           File.Exists(Path.Combine(ManagedEngine,"llama-server.exe")))return;
        report.Text=L("local.extract");
        string stage=Path.Combine(ManagedRoot,"stage-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(stage);
        try{
            await Task.Run(delegate {
                UnpackManaged(Path.Combine(cache,ServerZip),stage,cancel);
                UnpackManaged(Path.Combine(cache,CudaZip),stage,cancel);
            },cancel);
            cancel.ThrowIfCancellationRequested();
            if(!File.Exists(Path.Combine(stage,"llama-server.exe")))throw new InvalidDataException();
            File.WriteAllText(Path.Combine(stage,"verified.txt"),ServerHash+CudaHash);
            string previous=null;
            if(Directory.Exists(ManagedEngine)){
                previous=ManagedEngine+".previous-"+Guid.NewGuid().ToString("N");
                Directory.Move(ManagedEngine,previous);
            }
            try{Directory.Move(stage,ManagedEngine);}
            catch{if(previous!=null && !Directory.Exists(ManagedEngine))Directory.Move(previous,ManagedEngine);throw;}
        }finally{if(Directory.Exists(stage))Directory.Delete(stage,true);}
    }
    void StopManaged() {
        if(managedCancel!=null)managedCancel.Cancel();
        var p=managedServer;managedServer=null;
        if(p!=null){try{if(!p.HasExited)p.Kill();}catch(Exception){} p.Dispose();}
    }
    async Task<bool> ManagedReady() {
        if(managedServer==null)return false;
        try{
            if(managedServer.HasExited)return false;
            return await Task.Run(delegate {
                var r=(HttpWebRequest)WebRequest.Create("http://127.0.0.1:8080/v1/models");
                r.Proxy=null;r.AllowAutoRedirect=false;r.Timeout=1000;r.ReadWriteTimeout=1000;
                bool identity=false;string outcome;
                try{using(var res=(HttpWebResponse)r.GetResponse())using(var reader=new StreamReader(res.GetResponseStream())){
                    string body=reader.ReadToEnd();
                    var ids=Regex.Matches(body,"\"id\"\\s*:\\s*\"([A-Za-z0-9_.-]{1,100})\"");
                    foreach(Match id in ids)if(id.Groups[1].Value==ManagedAlias)identity=true;
                    outcome="http="+(int)res.StatusCode+" identity="+identity;
                    foreach(Match id in ids)outcome+=" id="+id.Groups[1].Value;
                }}catch(WebException ex){
                    var response=ex.Response as HttpWebResponse;
                    outcome="http_error="+ex.Status+(response==null?"":" status="+(int)response.StatusCode);
                    if(response!=null)response.Dispose();
                }
                  catch(Exception ex){outcome="readiness_error="+ex.GetType().Name;}
                string state=outcome+" gpu="+managedGpu;
                if(state!=lastReadiness){lastReadiness=state;ManagedLog(state);}
                return identity && managedGpu;
            });
        }catch(Exception){return false;}
    }
    async Task<bool> EnsureManaged() {
        if(managedStarting)return false;
        managedStarting=true;
        lock(managedLogLock)managedLog.Clear();
        managedCapture=true;lastReadiness="";
        var startup=Stopwatch.StartNew();
        ManagedLog("engine="+EngineVersion+" expected="+ManagedAlias);
        try{
            if(await ManagedReady())return true;
            StopManaged();
            if(managedCancel!=null)managedCancel.Dispose();
            managedCancel=new CancellationTokenSource();
            var cancel=managedCancel.Token;
            if(!await Task.Run(()=>CompatibleManagedGpu(),cancel))throw new NotSupportedException();
            if(!File.Exists(ManagedModel) || !File.Exists(Path.Combine(ManagedEngine,"verified.txt")))throw new FileNotFoundException();
            int context;
            if(!Int32.TryParse(contextSize.Text,out context) || context<512 || context>32768)throw new ArgumentException();
            foreach(var ep in System.Net.NetworkInformation.IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners())
                if(ep.Port==8080)throw new IOException();
            managedGpu=false;
            var start=new ProcessStartInfo(Path.Combine(ManagedEngine,"llama-server.exe"),
                "-m \""+ManagedModel+"\" --alias "+ManagedAlias+" --host 127.0.0.1 --port 8080 -c "+context+" -ngl 99 --jinja --reasoning off --log-verbosity 4"){
                WorkingDirectory=ManagedEngine,UseShellExecute=false,CreateNoWindow=true,
                RedirectStandardError=true,RedirectStandardOutput=true};
            var p=new Process {StartInfo=start};
            p.ErrorDataReceived+=delegate(object sender,DataReceivedEventArgs e){ManagedOutput("stderr",e.Data);};
            p.OutputDataReceived+=delegate(object sender,DataReceivedEventArgs e){ManagedOutput("stdout",e.Data);};
            if(!p.Start())throw new IOException();
            managedServer=p;ManagedLog("process="+p.Id);p.BeginErrorReadLine();p.BeginOutputReadLine();
            State(Mood.Think,L("local.starting"));stop.IsEnabled=true;
            for(int i=0;i<360;i++){
                await Task.Delay(500,cancel);
                if(p.HasExited){ManagedLog("exit="+p.ExitCode);throw new IOException();}
                if(await ManagedReady()){ManagedLog("ready");return true;}
            }
            ManagedLog("startup_timeout");
            throw new TimeoutException();
        }catch(OperationCanceledException){ManagedLog("termination=cancelled");StopManaged();status.Text=L("ui.stopped");return false;}
        catch(Exception ex){ManagedLog("termination=failure "+ex.GetType().Name);StopManaged();status.Text=L("local.start_failed");return false;}
        finally{ManagedLog("duration_ms="+startup.ElapsedMilliseconds);SaveManagedLog();managedStarting=false;State(mood,status.Text);}
    }
    async void SetupManaged(Window win,TextBlock report,Action done,Action finished) {
        if(installCancel!=null){finished();return;}
        if(MessageBox.Show(win,L("local.consent"),L("local.managed"),MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes){finished();return;}
        installCancel=new CancellationTokenSource();
        try{
            await InstallManaged(report,installCancel.Token);
            if(installCancel.IsCancellationRequested || !win.IsVisible)return;
            provider.SelectedIndex=0;llama.IsChecked=true;
            model.Text=ManagedAlias;contextSize.Text="16384";gpuLayers.Text="99";
            report.Text=L("local.starting");
            if(!await EnsureManaged()){report.Text=L("local.start_failed");return;}
            if(installCancel.IsCancellationRequested || !win.IsVisible){StopManaged();return;}
            managedSelected=true;
            Save();
            if(!savedPreferences)throw new IOException();
            done();
        }catch(OperationCanceledException){report.Text=L("ui.stopped");}
        catch(NotSupportedException){report.Text=L("local.hardware");}
        catch(System.ComponentModel.Win32Exception ex){report.Text=L(ex.NativeErrorCode==126?"local.runtime_required":"local.space");}
        catch(Exception){report.Text=L("local.install_failed");}
        finally{installCancel.Dispose();installCancel=null;finished();}
    }
}
