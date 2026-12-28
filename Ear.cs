// User-facing text must use translation keys only, including English. Edit language resources first.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

// Local speech recognition that stays in memory, listens along while the person speaks, and finds its own fastest settings.
sealed partial class Yak {
    Process earProcess;readonly SemaphoreSlim earTurn=new SemaphoreSlim(1,1);bool earReady;Dictionary<string,object> earTuning;
    string TuningPath {get{return Path.Combine(home,"speech-tuning.json");}}
    static string SpokenFor(string key,string language){
        object all,one;return Spoken.TryGetValue(key,out all) && ((Dictionary<string,object>)all).TryGetValue(language,out one)?Convert.ToString(one):"";
    }
    Dictionary<string,object> Tuned(string language){
        if(earTuning==null)try{earTuning=json.Deserialize<Dictionary<string,object>>(File.ReadAllText(TuningPath));}catch(Exception){earTuning=new Dictionary<string,object>();}
        object one;return earTuning!=null && earTuning.TryGetValue(language,out one)?one as Dictionary<string,object>:null;
    }
    int HushAfter(){
        var tuned=Tuned(SpeechLanguage());object pause;
        return tuned!=null && tuned.TryGetValue("pause",out pause)?Math.Max(700,Math.Min(2500,Convert.ToInt32(pause))):1200;
    }
    bool EarPlace(out string python,out string root,out bool external){
        var other=localModelsFolder.Text.Trim();external=other.Length>0 && File.Exists(Path.Combine(other,"runtime","Scripts","python.exe"));
        root=external?other:SpeechRoot();python=external?Path.Combine(other,"runtime","Scripts","python.exe"):Path.Combine(root,"engine",".tools","voice","venv","Scripts","python.exe");
        return root.Length>0 && File.Exists(python);
    }
    Dictionary<string,object> EarRequest(string mode,string root,bool external){
        string language=SpeechLanguage();var request=new Dictionary<string,object>{{"mode",mode},{"root",root},{"external_models",external},{"language",language},{"cuda",whisperCuda.IsChecked==true},{"words",String.Join(", ",new[]{SpokenFor("hear_words",language),openNames}.Where(x=>x.Length>0))}};
        if(ManyLanguages && mode!="tune")request["many"]=true;
        var tuned=Tuned(language);object way;
        if(tuned!=null && tuned.TryGetValue("way",out way)){
            object device;var chosen=way as Dictionary<string,object>;
            // The switch for the graphics card stays the person's own choice.
            if(chosen!=null && chosen.TryGetValue("device",out device) && ((string)device=="cuda")==(whisperCuda.IsChecked==true))request["way"]=chosen;
        }
        return request;
    }
    void EndEar(){
        earReady=false;var old=earProcess;earProcess=null;if(old==null)return;
        try{old.StandardInput.Close();if(!old.WaitForExit(500))old.Kill();}catch(Exception){}
        old.Dispose();
    }
    async Task<Dictionary<string,object>> AskEar(string mode,Action<Dictionary<string,object>> fill,Action<Dictionary<string,object>> progress,int limit){
        string python,root;bool external;if(!EarPlace(out python,out root,out external))throw new InvalidOperationException("speech_not_installed");
        var request=EarRequest(mode,root,external);if(fill!=null)fill(request);string line=json.Serialize(request);
        await earTurn.WaitAsync();
        try{
            return await Task.Run(delegate {
                if(earProcess==null || earProcess.HasExited){
                    var script=Path.Combine(home,"speech-installer","speech_runtime.py");Directory.CreateDirectory(Path.GetDirectoryName(script));
                    using(var source=typeof(Yak).Assembly.GetManifestResourceStream("speech_runtime.py"))using(var output=File.Create(script))source.CopyTo(output);
                    var start=new ProcessStartInfo(python,"-X utf8 -u \""+script+"\" --serve"){UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8};
                    start.EnvironmentVariables["PYTHONNOUSERSITE"]="1";
                    var made=Process.Start(start);made.ErrorDataReceived+=delegate {};made.BeginErrorReadLine();earProcess=made;
                }
                var p=earProcess;var bytes=Encoding.UTF8.GetBytes(line+"\n");p.StandardInput.BaseStream.Write(bytes,0,bytes.Length);p.StandardInput.BaseStream.Flush();
                var end=DateTime.UtcNow.AddMilliseconds(limit);
                while(true){
                    var reading=p.StandardOutput.ReadLineAsync();int left=(int)(end-DateTime.UtcNow).TotalMilliseconds;
                    if(left<=0 || !reading.Wait(left)){EndEar();throw new TimeoutException();}
                    if(reading.Result==null){EndEar();throw new IOException("speech_ended");}
                    if(!reading.Result.StartsWith("{"))continue;
                    var answer=json.Deserialize<Dictionary<string,object>>(reading.Result);
                    if(answer.ContainsKey("progress")){if(progress!=null)Dispatcher.BeginInvoke(new Action(()=>progress(answer)));continue;}
                    if(answer.ContainsKey("error"))throw new InvalidOperationException(Convert.ToString(answer["error"]));
                    earReady=true;return answer;
                }
            });
        }finally{earTurn.Release();}
    }
    // The model comes into memory when Yak opens, so that the first sentence does not wait for it either.
    // The names of the open programs are the words that a person most likely says next, so the recognition is told them.
    volatile string openNames="";
    void HearNames(){
        Task.Run(delegate {
            var names=new List<string>();
            foreach(var one in Process.GetProcesses())using(one)try{
                if(one.MainWindowHandle==IntPtr.Zero)continue;
                string name=System.Text.RegularExpressions.Regex.Split(one.MainWindowTitle," [-–—] ").Last().Trim('\u200e','\u200f','\u202a','\u202b','\u202c',' ');
                if(name.Length>2 && name.Length<25 && name!=L("app.name") && !names.Contains(name))names.Add(name);
            }catch(Exception){}
            openNames=String.Join(", ",names.Take(10));
        });
    }
    bool earWarming;DateTime earUsed=DateTime.UtcNow,earChecked;readonly CheckBox keepEar=Option("hearing.keep");
    string KeepEarOff {get{return Path.Combine(home,"hearing-keep-off.flag");}}
    async void WarmEar(){
        if(recognitionEngine.SelectedIndex!=1 || earReady || earWarming || showingSetup)return;
        earWarming=true;earUsed=DateTime.UtcNow;
        try{var answer=await AskEar("ready",null,null,120000);object device;HostLog("ear_ready"+(answer.TryGetValue("device",out device)?"_"+device+(answer.ContainsKey("index")?answer["index"]:""):""));}catch(Exception ex){HostLog("ear_"+ex.GetType().Name);}finally{earWarming=false;}
    }
    // The recognition stays in memory as long as Yak is open, and comes back by itself when it was lost. Who needs the memory of the card turns that off; it then goes after five quiet minutes.
    void EarTick(){
        if((DateTime.UtcNow-earChecked).TotalSeconds<15 || microphoneCancel!=null || openingMic || earWarming || earTurn.CurrentCount==0)return;
        earChecked=DateTime.UtcNow;var now=earProcess;bool gone=now==null;try{gone=gone || now.HasExited;}catch(InvalidOperationException){gone=true;}
        if(gone)earReady=false;
        if(keepEar.IsChecked==true){if(gone && (DateTime.UtcNow-earUsed).TotalSeconds>30){HostLog("ear_again");WarmEar();}}
        else if(!gone && (DateTime.UtcNow-earUsed).TotalMinutes>5){EndEar();HostLog("ear_rests");}
    }
    void BuildKeepEar(){
        keepEar.IsChecked=!File.Exists(KeepEarOff);
        keepEar.Click+=delegate {
            try{Directory.CreateDirectory(home);if(keepEar.IsChecked==true)File.Delete(KeepEarOff);else File.WriteAllText(KeepEarOff,"1");}catch(Exception){keepEar.IsChecked=!File.Exists(KeepEarOff);status.Text=L("ui.cannot_save_preferences");}
            if(keepEar.IsChecked==true)WarmEar();
        };
        voiceOptionsPanel.Children.Add(keepEar);
    }
    async Task<string> HearWave(byte[] wav){
        var path=Path.Combine(home,"speech-input-"+Guid.NewGuid().ToString("N")+".wav");
        try{File.WriteAllBytes(path,wav);var answer=await AskEar("asr",r=>r["audio"]=path,null,90000);return Convert.ToString(answer["text"]);}
        finally{if(File.Exists(path))File.Delete(path);}
    }
    // What was said so far is recognised while the person still speaks. When they stop, the words are usually there already.
    sealed class AlongTheWay {public Task<string> Last;public bool Covers,Busy;}
    async void HearAlong(AlongTheWay along,byte[] wav,bool pause,int id){
        if(wav==null){along.Covers=along.Last!=null;return;}
        if(id!=voiceId || !earReady || along.Busy && !pause)return;
        along.Covers=false;along.Busy=true;var mine=HearWave(wav);along.Last=mine;
        try{
            string words=await mine;if(id!=voiceId || mood!=Mood.Listen || words.Length==0)return;
            status.Text=words;AutoDirection(status);HeardSays(words,false);
        }catch(Exception){}finally{if(along.Last==mine)along.Busy=false;}
    }
    // ---- finding the fastest settings that still understand this person ----
    Button tuneButton;
    async void TuneEar(){
        if(microphoneCancel!=null || !tuneButton.IsEnabled)return;
        string python,root;bool external;
        if(!EarPlace(out python,out root,out external)){microphoneReport.Text=L("speech.install_first");return;}
        string language=SpeechLanguage(),text=SpokenFor("tune_text",language);byte[] wav=null;double gain=microphoneGain.Value;tuneButton.IsEnabled=false;
        try{
            var device=microphone.SelectedItem as MicrophoneCapture.Device;
            if(device!=null){
                microphoneReport.Text=String.Format(L("hearing.read"),text);AutoDirection(microphoneReport);
                var token=new CancellationTokenSource();microphoneCancel=token;
                try{wav=await Task.Run(()=>MicrophoneCapture.Record(device.Id,25000,gain,v=>Dispatcher.BeginInvoke(new Action(()=>microphoneLevel.Value=v)),token.Token,true,null,null,null,2500,7000));}
                catch(IOException){}finally{microphoneLevel.Value=0;if(microphoneCancel==token)microphoneCancel=null;token.Dispose();}
            }
            int pause=0;double louder=1;bool own=wav!=null && Measure(wav,out pause,out louder);Dictionary<string,object> found=null;
            Action<Dictionary<string,object>> tell=p=>{object number,count,kind;if(p.TryGetValue("number",out number) && p.TryGetValue("count",out count) && p.TryGetValue("device",out kind))microphoneReport.Text=String.Format(L("hearing.testing"),number,count,L((string)kind=="cuda"?"hearing.card":"hearing.processor"));};
            if(own){
                try{found=await TuneWith(wav,text,tell);}
                catch(InvalidOperationException ex){if(ex.Message!="words_do_not_match")throw;own=false;}
            }
            if(!own){
                // Not everybody can or wants to read aloud. Yak then speaks the text itself.
                microphoneReport.Text=L("hearing.own_voice");
                var made=await RunLocalSpeech(new {mode="tts",model="chatterbox",voice="general",language=language,text=text});var file=Convert.ToString(made["audio"]);
                found=await TuneWith(File.ReadAllBytes(file),text,tell);
            }
            var best=(Dictionary<string,object>)found["best"];var kept=new Dictionary<string,object>{{"way",best},{"when",DateTime.Now.ToString("yyyy-MM-dd HH:mm")},{"own_voice",own}};
            var before=Tuned(language);object old;
            if(own){kept["pause"]=pause;microphoneGain.Value=Math.Max(microphoneGain.Minimum,Math.Min(microphoneGain.Maximum,gain*louder));}
            else if(before!=null && before.TryGetValue("pause",out old))kept["pause"]=old;
            earTuning[language]=kept;File.WriteAllText(TuningPath,json.Serialize(earTuning));
            whisperCuda.IsChecked=(string)best["device"]=="cuda";recognitionEngine.SelectedIndex=1;SaveVoiceOptions();HostLog("ear_tuned");
            microphoneReport.Text=String.Format(L("hearing.done"),L((string)best["device"]=="cuda"?"hearing.card":"hearing.processor"),Convert.ToDouble(best["seconds"]).ToString("0.0"),Convert.ToDouble(found["length"]).ToString("0"),Math.Round(100-100*Convert.ToDouble(best["errors"])),found["said"]);
        }catch(Exception ex){HostLog("ear_tune_"+ex.GetType().Name);microphoneReport.Text=L("hearing.failed");}
        finally{tuneButton.IsEnabled=true;AutoDirection(microphoneReport);}
    }
    async Task<Dictionary<string,object>> TuneWith(byte[] wav,string text,Action<Dictionary<string,object>> tell){
        var path=Path.Combine(home,"speech-input-"+Guid.NewGuid().ToString("N")+".wav");
        try{File.WriteAllBytes(path,wav);return await AskEar("tune",r=>{r["audio"]=path;r["text"]=text;},tell,300000);}
        finally{if(File.Exists(path))File.Delete(path);}
    }
    // The longest pause inside the sentence tells how long Yak must wait before he thinks that this person has finished.
    static bool Measure(byte[] wav,out int pause,out double louder){
        pause=1200;louder=1;const int piece=3200;var loud=new List<double>();int peak=0;
        for(int at=44;at+piece<=wav.Length;at+=piece){
            double sum=0;for(int p=at;p<at+piece;p+=2){int v=(short)(wav[p]|wav[p+1]<<8);sum+=(double)v*v;peak=Math.Max(peak,Math.Abs(v));}
            loud.Add(Math.Sqrt(sum/(piece/2)));
        }
        if(loud.Count<15 || loud.Max()<450)return false;
        double line=Math.Max(300,loud.Max()*.12);int first=loud.FindIndex(x=>x>line),last=loud.FindLastIndex(x=>x>line),still=0,longest=0;
        for(int i=first;i<=last;i++){still=loud[i]>line?0:still+1;longest=Math.Max(longest,still);}
        pause=Math.Max(700,Math.Min(2500,longest*100+450));
        louder=peak>=32000?.7:Math.Max(.5,Math.Min(2.5,24000.0/Math.Max(1,peak)));return true;
    }
}
