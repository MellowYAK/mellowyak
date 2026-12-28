// User-facing text must use translation keys only, including English. Edit language resources first.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

/// <summary>One sound at a time, begun and ended without waiting. SoundPlayer.PlaySync cannot be ended early: its Stop holds the window until the sound is over.</summary>
static class VoiceSound {
    [System.Runtime.InteropServices.DllImport("winmm.dll",EntryPoint="PlaySoundW")] static extern bool PlaySound(IntPtr sound,IntPtr module,uint how);
    static readonly object turn=new object();static System.Runtime.InteropServices.GCHandle held;static TaskCompletionSource<bool> ended;
    /// <summary>The task is over when the sound has ended, was stopped, or gave way to a newer one.</summary>
    public static Task Play(byte[] sound,Func<bool> over=null){
        double length=Length(sound);var mine=new TaskCompletionSource<bool>();
        lock(turn){
            if(over!=null && over())return Task.FromResult(false);
            End();held=System.Runtime.InteropServices.GCHandle.Alloc(sound,System.Runtime.InteropServices.GCHandleType.Pinned);ended=mine;
            if(!PlaySound(held.AddrOfPinnedObject(),IntPtr.Zero,0x0007)){End();throw new IOException("voice_sound");} // From memory, at once, and no other sound in its place.
        }
        Task.Delay(TimeSpan.FromSeconds(length+.12)).ContinueWith(t=>{lock(turn)if(ended==mine)End();});return mine.Task;
    }
    /// <summary>Returns at once. A sound that begins after this call is left alone.</summary>
    public static void Stop(){var now=ended;if(now!=null)Task.Run(delegate {lock(turn)if(ended==now)End();});}
    static void End(){
        if(ended==null)return;PlaySound(IntPtr.Zero,IntPtr.Zero,0);if(held.IsAllocated)held.Free();
        var done=ended;ended=null;Task.Run(()=>done.TrySetResult(true));
    }
    static double Length(byte[] sound){
        if(sound.Length<44 || sound[0]!='R' || sound[1]!='I')throw new IOException("voice_format");int rate=0;
        for(int at=12;at+8<=sound.Length;){
            long size=BitConverter.ToUInt32(sound,at+4);
            if(sound[at]=='f' && sound[at+1]=='m')rate=BitConverter.ToInt32(sound,at+16);
            if(sound[at]=='d' && sound[at+1]=='a' && sound[at+2]=='t')return rate<=0?0:Math.Min(size,sound.Length-at-8)/(double)rate;
            if(size>sound.Length)break;at+=8+(int)size+(int)(size&1);
        }
        throw new IOException("voice_format");
    }
}

// How Yak speaks: an engine on this computer that stays loaded, or a speech model of OpenRouter. Long answers are spoken sentence by sentence, so that the first one is heard soon.
sealed partial class Yak {
    const int RouterVoice=6;
    static readonly string[] MouthModels={"","chatterbox","espeech_ru","qwen3_1_7b","cosyvoice3"},MouthNames={"","chatterbox","espeech","qwen","cosyvoice"},MouthWays={"quality","fast","super_fast","ultra_fast"};
    Process mouthProcess;readonly SemaphoreSlim mouthTurn=new SemaphoreSlim(1,1);int mouthRun;DateTime mouthUsed=DateTime.UtcNow;
    readonly ComboBox voiceModel=new ComboBox {MaxDropDownHeight=320,MinHeight=40,Margin=new Thickness(0,4,0,4)};
    readonly TextBlock voiceNote=new TextBlock {TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4)};
    readonly StackPanel voiceRouter=new StackPanel {Visibility=Visibility.Collapsed};Button voiceTune;string savedVoiceModel="";
    sealed class VoiceModel {public string id,shown;public bool free;public string[] voices;public override string ToString(){return shown;}}
    List<VoiceModel> voiceModels=new List<VoiceModel>();bool voiceModelsBusy;
    Dictionary<string,object> mouthTuning;
    string MouthTuningPath {get{return Path.Combine(home,"voice-tuning.json");}}

    // ---- the engine on this computer ----
    bool MouthThere(int engine){
        if(engine<1 || engine>4)return false;
        return SpeechModelInstalled(MouthNames[engine]) || engine==1 && File.Exists(Path.Combine(localModelsFolder.Text.Trim(),"venv","Scripts","python.exe"));
    }
    void EndMouth(){var old=mouthProcess;mouthProcess=null;if(old==null)return;try{old.StandardInput.Close();if(!old.WaitForExit(500))old.Kill();}catch(Exception){}old.Dispose();}
    /// <summary>One sentence as a sound file. The first call loads the engine, the others only speak.</summary>
    async Task<Dictionary<string,object>> AskMouth(int engine,string text,string language,string voiceId,string way,Func<bool> over=null){
        string other=localModelsFolder.Text.Trim();bool external=other.Length>0 && File.Exists(Path.Combine(other,"venv","Scripts","python.exe"));
        string root=external?other:SpeechRoot(),python=external?Path.Combine(other,"venv","Scripts","python.exe"):Path.Combine(root,"engine",".tools","voice","venv","Scripts","python.exe");
        if(!File.Exists(python))throw new FileNotFoundException();
        string line=json.Serialize(new Dictionary<string,object>{{"root",root},{"external_models",external},{"model",MouthModels[engine]},{"voice",voiceId},{"language",language},{"text",text},{"quality",way}});
        await mouthTurn.WaitAsync();mouthUsed=DateTime.UtcNow;
        // A sentence that was replaced while it waited is not made at all.
        try{if(over!=null && over())throw new OperationCanceledException();return await Task.Run(delegate {
            if(mouthProcess==null || mouthProcess.HasExited){
                var script=Path.Combine(home,"speech-installer","speech_runtime.py");Directory.CreateDirectory(Path.GetDirectoryName(script));
                using(var source=typeof(Yak).Assembly.GetManifestResourceStream("speech_runtime.py"))using(var output=File.Create(script))source.CopyTo(output);
                var made=Process.Start(new ProcessStartInfo(python,"-X utf8 -u \""+script+"\" --speak"){UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8});
                made.ErrorDataReceived+=delegate {};made.BeginErrorReadLine();mouthProcess=made;
            }
            var p=mouthProcess;var bytes=Encoding.UTF8.GetBytes(line+"\n");p.StandardInput.BaseStream.Write(bytes,0,bytes.Length);p.StandardInput.BaseStream.Flush();
            var end=DateTime.UtcNow.AddSeconds(150);
            while(true){
                var reading=p.StandardOutput.ReadLineAsync();int left=(int)(end-DateTime.UtcNow).TotalMilliseconds;
                if(left<=0 || !reading.Wait(left)){EndMouth();throw new TimeoutException();}
                if(reading.Result==null){EndMouth();throw new IOException("voice_ended");}
                if(!reading.Result.StartsWith("{"))continue;
                var answer=json.Deserialize<Dictionary<string,object>>(reading.Result);
                if(answer.ContainsKey("error"))throw new InvalidOperationException(Convert.ToString(answer["error"]));
                return answer;
            }
        });}finally{mouthUsed=DateTime.UtcNow;mouthTurn.Release();}
    }
    string MouthWay(int engine,string language){
        if(mouthTuning==null)try{mouthTuning=json.Deserialize<Dictionary<string,object>>(File.ReadAllText(MouthTuningPath));}catch(Exception){mouthTuning=new Dictionary<string,object>();}
        object way;return mouthTuning.TryGetValue(engine+"."+language,out way)?Convert.ToString(way):"fast";
    }
    // Loaded before it is needed, when Yak is to speak with it; it leaves the card after a quiet while if the person does not want things kept there.
    async void WarmMouth(){
        int engine=dubbingEngine.SelectedIndex;if(speak.IsChecked!=true || !MouthThere(engine) || mouthProcess!=null || showingSetup)return;
        try{string language=OutputLanguage();
            // The sentence that comes first in nearly every request is made while nothing waits, so that it is heard at once.
            await SoundOf(FirstWords(language),engine,language,VoiceFor(engine,language));HostLog("mouth_ready");}catch(Exception ex){HostLog("mouth_"+ex.GetType().Name);}
    }
    void MouthTick(){if(mouthProcess!=null && keepEar.IsChecked!=true && mouthTurn.CurrentCount>0 && !speakingNow && (DateTime.UtcNow-mouthUsed).TotalMinutes>5){EndMouth();HostLog("mouth_rests");}}
    static void Drop(Dictionary<string,object> made){try{string file=Convert.ToString(made["audio"]);if(File.Exists(file)){File.Delete(file);foreach(var rest in new[]{"spec.json","delivery-plan.json"})File.Delete(Path.Combine(Path.GetDirectoryName(file),rest));Directory.Delete(Path.GetDirectoryName(file));}}catch(Exception){}}

    // ---- speech models of OpenRouter ----
    async void LoadVoiceModels(){
        if(voiceModelsBusy || voiceModels.Count>0){FillVoiceModels();return;}
        voiceModelsBusy=true;voiceNote.Text=L("router.loading");
        try{
            string raw=await Task.Run(delegate {ServicePointManager.SecurityProtocol|=SecurityProtocolType.Tls12;using(var web=new WebClient {Encoding=Encoding.UTF8})return web.DownloadString("https://openrouter.ai/api/v1/models?output_modalities=speech");});
            foreach(Dictionary<string,object> row in (object[])((Dictionary<string,object>)new System.Web.Script.Serialization.JavaScriptSerializer {MaxJsonLength=20000000}.DeserializeObject(raw))["data"]){
                object names;string id=Convert.ToString(row["id"]);if(id.StartsWith("~"))continue;bool free=id.EndsWith(":free",StringComparison.Ordinal);
                row.TryGetValue("supported_voices",out names);voiceModels.Add(new VoiceModel {id=id,free=free,shown=id+" · "+L(free?"costs.free":"voice.paid"),voices=names is object[]?((object[])names).Select(Convert.ToString).ToArray():new string[0]});
            }
            voiceModels=voiceModels.OrderBy(m=>!m.free).ThenBy(m=>m.id,StringComparer.Ordinal).ToList();FillVoiceModels();
        }catch(Exception ex){HostLog("voice_models_"+ex.GetType().Name);voiceNote.Text=L("router.failed");}finally{voiceModelsBusy=false;}
    }
    void FillVoiceModels(){
        var shown=voiceModels.Where(m=>m.free || freeOnly.IsChecked!=true).ToList();if(shown.Count==0)return;
        string wanted=savedVoiceModel;voiceModel.ItemsSource=shown;voiceModel.SelectedItem=shown.FirstOrDefault(m=>m.id==wanted)??shown[0];
        voiceNote.Text=String.Format(L("voice.router_count"),shown.Count,shown.Count(m=>m.free));
    }
    void RouterVoices(){
        var chosen=voiceModel.SelectedItem as VoiceModel;if(dubbingEngine.SelectedIndex!=RouterVoice || chosen==null)return;savedVoiceModel=chosen.id;
        speechVoice.ItemsSource=chosen.voices.Length>0?chosen.voices:new[]{L("speech.voice_general")};speechVoice.SelectedIndex=Math.Max(0,Array.IndexOf(chosen.voices,savedSpeechVoiceId));
    }
    // A free model that is full or away gives way to the next free one, like in the conversation.
    byte[] RouterSpeech(string text,string key,string model,string chosenVoice,bool onlyFree){
        var order=new List<VoiceModel>();var first=voiceModels.FirstOrDefault(m=>m.id==model)??new VoiceModel {id=model,free=model.EndsWith(":free",StringComparison.Ordinal),voices=new string[0]};
        if(first.free || !onlyFree)order.Add(first);if(first.free || onlyFree)order.AddRange(voiceModels.Where(m=>m.free && m.id!=model));
        Exception last=null;ServicePointManager.SecurityProtocol|=SecurityProtocolType.Tls12;
        foreach(var one in order.Take(4))try{
            var body=new Dictionary<string,object>{{"model",one.id},{"input",text},{"response_format","pcm"}};string name=one.id==model && chosenVoice.Length>0 && (one.voices.Length==0 || one.voices.Contains(chosenVoice))?chosenVoice:one.voices.FirstOrDefault();
            if(one.voices.Length>0)body["voice"]=name;
            var request=(HttpWebRequest)WebRequest.Create("https://openrouter.ai/api/v1/audio/speech");request.Method="POST";request.ContentType="application/json";request.Timeout=30000;request.Headers[HttpRequestHeader.Authorization]="Bearer "+key;
            var bytes=Encoding.UTF8.GetBytes(json.Serialize(body));using(var stream=request.GetRequestStream())stream.Write(bytes,0,bytes.Length);
            using(var response=request.GetResponse())using(var source=response.GetResponseStream())using(var sound=new MemoryStream()){
                source.CopyTo(sound);if(sound.Length<2000 || sound.Length>60*1024*1024)throw new IOException("voice_size");
                var data=sound.ToArray();if(data[0]=='R' && data[1]=='I' && data[2]=='F' && data[3]=='F')return data;
                var rate=Regex.Match(response.ContentType??"",@"rate=(\d+)");return Wave(data,rate.Success?Int32.Parse(rate.Groups[1].Value):24000);
            }
        }catch(Exception ex){
            last=ex;var web=ex as WebException;var answer=web==null?null:web.Response as HttpWebResponse;HostLog("voice_router_"+(answer==null?ex.GetType().Name:((int)answer.StatusCode).ToString()));
            if(answer!=null && answer.StatusCode==HttpStatusCode.Unauthorized)break;
        }
        throw last??new InvalidOperationException("voice_none");
    }
    static byte[] Wave(byte[] pcm,int rate){
        using(var made=new MemoryStream())using(var w=new BinaryWriter(made)){
            w.Write(Encoding.ASCII.GetBytes("RIFF"));w.Write(36+pcm.Length);w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));w.Write(16);w.Write((short)1);w.Write((short)1);w.Write(rate);w.Write(rate*2);w.Write((short)2);w.Write((short)16);
            w.Write(Encoding.ASCII.GetBytes("data"));w.Write(pcm.Length);w.Write(pcm);w.Flush();return made.ToArray();
        }
    }

    // ---- speaking ----
    static List<string> Sentences(string text){
        var all=new List<string>();string rest="";
        foreach(Match part in Regex.Matches(Regex.Replace(text,@"https?://\S+"," "),@"[^.!?\n]+(?:[.!?]+(?=\s|$)|\n|$|[.!?])")){
            rest+=part.Value;if(rest.Trim().Length<(all.Count==0?25:70) || Regex.IsMatch(rest,@"\d[.]$"))continue;all.Add(rest.Trim());rest="";
        }
        if(rest.Trim().Length>0){if(all.Count>0 && rest.Trim().Length<15)all[all.Count-1]+=" "+rest.Trim();else all.Add(rest.Trim());}
        return all.Where(s=>Regex.IsMatch(s,@"\w")).ToList();
    }
    static string FirstWords(string language){string own=language+".expert.on_it";return L(labels.ContainsKey(own)?own:"expert.on_it");}
    // Short sentences come again and again. Their sound is kept until Yak closes.
    readonly Dictionary<string,byte[]> keptSounds=new Dictionary<string,byte[]>();
    async Task<byte[]> SoundOf(string text,int engine,string language,string voiceId,Func<bool> over=null){
        string kept=text.Length>48 || engine>4?"":String.Join("\n",engine.ToString(),language,voiceId,MouthWay(engine,language),text);byte[] sound;
        if(kept.Length>0 && keptSounds.TryGetValue(kept,out sound))return sound;
        sound=await MakeSound(text,engine,language,voiceId,over);
        if(kept.Length>0){if(keptSounds.Count>=30)keptSounds.Clear();keptSounds[kept]=sound;}
        return sound;
    }
    async Task<byte[]> MakeSound(string text,int engine,string language,string voiceId,Func<bool> over){
        if(engine==RouterVoice){
            string key=ReadKey(3),model=savedVoiceModel;bool onlyFree=freeOnly.IsChecked==true;if(key.Length==0)throw new InvalidOperationException("voice_key");
            if(voiceModels.Count==0){LoadVoiceModels();for(int i=0;i<80 && voiceModelsBusy;i++)await Task.Delay(100);}
            return await Task.Run(()=>RouterSpeech(text,key,model,voiceId,onlyFree));
        }
        if(engine==5){var endpoint=ttsEndpoint.Text.Trim();var key=speechApiKey.Password;var model=ttsModel.Text.Trim();return await Task.Run(()=>ApiSpeech(text,endpoint,key,model,voiceId));}
        var made=await AskMouth(engine,text,language,voiceId,MouthWay(engine,language),over);try{return File.ReadAllBytes(Convert.ToString(made["audio"]));}finally{Drop(made);}
    }
    // A sentence before this one goes on sounding until the first sound of this one is ready, and then gives way.
    async void ReplyLocal(string text,bool step=false){
        var asked=DateTime.UtcNow;
        int engine=dubbingEngine.SelectedIndex,mine=++mouthRun;string language=Array.IndexOf(speechLanguages,tongue)>=0?tongue:OutputLanguage(),voiceId=engine>4?SpeechVoiceId():VoiceFor(engine,language);
        if(engine<5 && !MouthThere(engine)){sayingPlan=false;status.Text=L("speech.install_first");return;}
        WakeHush();soundOn=false;speakingNow=true;mood=Mood.Listen;elapsed.Restart();stop.IsEnabled=true;Draw();Func<bool> over=()=>mine!=mouthRun || !speakingNow;
        var pieces=Sentences(text);Task<byte[]> next=null;bool spoken=false;
        try{
            for(int i=0;i<pieces.Count;i++){
                byte[] sound=null;var now=next??SoundOf(pieces[i],engine,language,voiceId,over);next=null;
                try{sound=await now;}catch(Exception ex){if(over())return;HostLog("voice_"+ex.GetType().Name);if(engine<5 || !MouthThere(1))throw;}
                // The voice from the internet is away: the one on this computer goes on.
                if(sound==null){engine=1;voiceId="general";sound=await SoundOf(pieces[i],engine,language,voiceId);}
                if(over())return;
                if(step && !spoken && (DateTime.UtcNow-asked).TotalSeconds>StaleStep){HostLog("voice_late");break;}
                if(i+1<pieces.Count){next=SoundOf(pieces[i+1],engine,language,voiceId,over);next.ContinueWith(t=>{var ignored=t.Exception;},TaskContinuationOptions.OnlyOnFaulted);}
                soundOn=true;if(!spoken){spoken=true;HostLog("voice_first_sound");}await Task.Run(()=>VoiceSound.Play(sound,over));
                if(over())return;
            }
            HostLog("voice_done");speakingNow=soundOn=false;if(sayingPlan){PlanSaid();if(speakingNow)return;}if(child==null && speech==null && !openingMic){mood=Mood.Rest;stop.IsEnabled=false;}Draw();
        }catch(Exception ex){HostLog("voice_failed_"+ex.GetType().Name);if(over())return;speakingNow=soundOn=false;if(sayingPlan){PlanSaid();return;}stop.IsEnabled=child!=null;status.Text=L("speech.voice_failed");Draw();}
    }

    // ---- finding the best voice settings of this computer ----
    async void TuneMouth(){
        if(!voiceTune.IsEnabled)return;
        string language=OutputLanguage(),text=SpokenFor("voice_text",language);var engines=Enumerable.Range(1,4).Where(e=>MouthThere(e) && (e!=2 || language=="ru")).ToList();
        if(engines.Count==0){voiceNote.Text=L("speech.install_first");return;}
        voiceTune.IsEnabled=false;var rows=new List<Tuple<int,string,double,double,byte[]>>();int number=0,count=engines.Count*MouthWays.Length;
        try{
            foreach(int engine in engines){
                string voiceId=engine==dubbingEngine.SelectedIndex?SpeechVoiceId():"general";
                try{voiceNote.Text=L("voice.loading");Drop(await AskMouth(engine,SpokenFor("voice_warm",language),language,voiceId,"fast"));}catch(Exception ex){HostLog("voice_tune_"+ex.GetType().Name);number+=MouthWays.Length;continue;}
                foreach(string way in MouthWays){
                    voiceNote.Text=String.Format(L("voice.testing"),++number,count);
                    try{
                        // Each way speaks twice: the first time prepares it, the second one counts.
                        Drop(await AskMouth(engine,SpokenFor("voice_warm",language),language,voiceId,way));
                        var made=await AskMouth(engine,text,language,voiceId,way);string file=Convert.ToString(made["audio"]);
                        var heardIt=await AskEar("asr",r=>{r["audio"]=file;r["wanted"]=text;r["language"]=language;r["words"]="";},null,90000);
                        rows.Add(Tuple.Create(engine,way,Convert.ToDouble(heardIt["errors"]),Convert.ToDouble(made["seconds"])/Math.Max(.1,Convert.ToDouble(made["length"])),File.ReadAllBytes(file)));Drop(made);
                        HostLog("voice_way_"+engine+"_"+way+"_"+Math.Round(rows.Last().Item3*100)+"_"+Math.Round(rows.Last().Item4*100));
                    }catch(Exception ex){HostLog("voice_tune_"+ex.GetType().Name);}
                }
            }
            if(rows.Count==0)throw new InvalidOperationException("voice_none");
            // Clear words come first. Among those, the finest way that is ready before the sentence before it has ended; when none is, the quickest.
            double least=rows.Min(r=>r.Item3);var clear=rows.Where(r=>r.Item3<=least+.08).ToList();
            var best=clear.Where(r=>r.Item4<=.85).OrderBy(r=>Array.IndexOf(MouthWays,r.Item2)).ThenBy(r=>r.Item3).FirstOrDefault()??clear.OrderBy(r=>r.Item4).First();
            MouthWay(best.Item1,language);mouthTuning[best.Item1+"."+language]=best.Item2;File.WriteAllText(MouthTuningPath,json.Serialize(mouthTuning));
            if(dubbingEngine.SelectedIndex!=best.Item1)dubbingEngine.SelectedIndex=best.Item1;speak.IsChecked=true;Save();HostLog("voice_tuned");
            voiceNote.Text=String.Format(L("voice.tuned"),Convert.ToString(dubbingEngine.SelectedItem),L("voice.way_"+best.Item2),Math.Round(100-100*best.Item3),best.Item4.ToString("0.0"));
            await Task.Run(()=>VoiceSound.Play(best.Item5));
        }catch(Exception ex){HostLog("voice_tune_"+ex.GetType().Name);voiceNote.Text=L("speech.voice_failed");}
        finally{voiceTune.IsEnabled=true;}
    }
    void BuildMouth(){
        voiceTune=Add(voiceOptionsPanel,L("voice.tune"),TuneMouth);voiceTune.HorizontalAlignment=HorizontalAlignment.Left;voiceTune.FontSize=15;voiceTune.Padding=new Thickness(18,9,18,9);
        voiceOptionsPanel.Children.Add(new TextBlock {Text=L("voice.tune_help"),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4)});voiceOptionsPanel.Children.Add(voiceNote);
        voiceRouter.Children.Add(new TextBlock {Text=L("voice.router_help"),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4)});System.Windows.Automation.AutomationProperties.SetName(voiceModel,L("speech.api_tts_model"));voiceRouter.Children.Add(voiceModel);
        voiceModel.SelectionChanged+=delegate {RouterVoices();};freeOnly.Click+=delegate {FillVoiceModels();};
        dubbingEngine.SelectionChanged+=delegate {voiceRouter.Visibility=dubbingEngine.SelectedIndex==RouterVoice?Visibility.Visible:Visibility.Collapsed;if(dubbingEngine.SelectedIndex==RouterVoice)LoadVoiceModels();WarmMouth();};
        speak.Click+=delegate {WarmMouth();};Loaded+=delegate {WarmMouth();};Closed+=delegate {EndMouth();};
    }
}
