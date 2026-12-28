// User-facing text must use translation keys only, including English. Edit language resources first.
using System;
using System.IO;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Speech.Recognition;
using System.Speech.AudioFormat;
using System.Speech.Synthesis;
using System.Media;
using System.Net;
using System.Text;
using System.Security.Cryptography;

sealed partial class Yak {
    readonly StackPanel voiceOptionsPanel=new StackPanel();
    readonly ComboBox microphone=new ComboBox {Margin=new Thickness(4)};
    readonly ComboBox listenShortcut=new ComboBox {Margin=new Thickness(4)};
    readonly CheckBox listenSound=Option("speech.listen_sound");
    readonly System.Windows.Threading.DispatcherTimer listenShortcutTimer=new System.Windows.Threading.DispatcherTimer();
    bool listenShortcutHeld,shortcutRecording;
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
    static bool KeyDown(int key){return (GetAsyncKeyState(key)&0x8000)!=0;}
    void PollListenShortcut(){
        bool modifiers=KeyDown(0x11) && KeyDown(0x12);
        bool pressed=listenShortcut.SelectedIndex==1 && modifiers && KeyDown(0x10) || listenShortcut.SelectedIndex==2 && modifiers && KeyDown(0x20);
        if(pressed && !listenShortcutHeld && !showingSetup){
            if(shortcutRecording && microphoneCancel!=null){shortcutRecording=false;microphoneCancel.Cancel();State(Mood.Think,L("speech.transcribing"));}
            else if(mic.IsEnabled && microphoneCancel==null)ListenAside();
        }
        listenShortcutHeld=pressed;
    }
    readonly CheckBox autoSendSpeech=Option("speech.auto_send");
    readonly CheckBox whisperCuda=Option("speech.whisper_cuda");
    readonly ComboBox outputLanguage=new ComboBox {Margin=new Thickness(4)};
    readonly ComboBox speechLanguage=new ComboBox {Margin=new Thickness(4)};
    readonly ComboBox recognitionEngine=new ComboBox {Margin=new Thickness(4)};
    readonly ComboBox dubbingEngine=new ComboBox {Margin=new Thickness(4)};
    readonly ComboBox speechVoice=new ComboBox {Margin=new Thickness(4)};
    readonly Slider microphoneGain=new Slider {Minimum=.25,Maximum=3,Value=1,TickFrequency=.25,Margin=new Thickness(4)};
    readonly ProgressBar microphoneLevel=new ProgressBar {Minimum=0,Maximum=1,Height=14,Margin=new Thickness(4)};
    readonly TextBox localModelsFolder=new TextBox {Margin=new Thickness(4)};
    readonly TextBox asrEndpoint=new TextBox {Margin=new Thickness(4)};
    readonly TextBox ttsEndpoint=new TextBox {Margin=new Thickness(4)};
    readonly TextBox asrModel=new TextBox {Text=L("speech.default_asr_model"),Margin=new Thickness(4)};
    readonly TextBox ttsModel=new TextBox {Text=L("speech.default_tts_model"),Margin=new Thickness(4)};
    readonly PasswordBox speechApiKey=new PasswordBox {Margin=new Thickness(4)};
    readonly TextBlock microphoneReport=new TextBlock {TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4)};
    public sealed class SpeechVoiceItem {public string id {get;set;} public string name {get;set;} public string language {get;set;}public override string ToString(){return name+" · "+language;}}
    public sealed class SpeechVoiceCatalog {public SpeechVoiceItem[] voices {get;set;}}
    CancellationTokenSource microphoneCancel;
    SoundPlayer localSpeechPlayer;
    string savedSpeechVoiceId="";
    string[] speechLanguages={"en","ru","he"};
    string VoiceOptionsPath {get{return Path.Combine(home,"voice-options.txt");}}
    string VoiceKeyPath {get{return Path.Combine(home,"speech-api.bin");}}
    string SpeechRoot(){
        try{
            var path=Path.Combine(home,"speech-location.json");
            if(!File.Exists(path))return "";
            var record=json.Deserialize<System.Collections.Generic.Dictionary<string,object>>(File.ReadAllText(path));
            object value;return record.TryGetValue("root",out value)?Convert.ToString(value):"";
        }catch(Exception){return "";}
    }
    bool SpeechInstalled(){var root=SpeechRoot();return root.Length>0 && File.Exists(Path.Combine(root,"ready.json")) && File.Exists(Path.Combine(root,"engine",".tools","voice","venv","Scripts","python.exe"));}
    bool SpeechModelInstalled(string model){
        if(!SpeechInstalled())return false;
        try{var ready=json.Deserialize<System.Collections.Generic.Dictionary<string,object>>(File.ReadAllText(Path.Combine(SpeechRoot(),"ready.json")));object values;
            if(!ready.TryGetValue("models",out values))return false;
            var list=values as System.Collections.IEnumerable;if(list==null)return false;
            foreach(var item in list)if(Convert.ToString(item)==model)return true;
        }catch(Exception){}
        return false;
    }
    string OutputLanguage(){return speechLanguages[Math.Max(0,Math.Min(2,outputLanguage.SelectedIndex))];}
    // With several languages the Hebrew model listens first: it also writes English words. Another model takes the parts in other languages.
    string SpeechLanguage(){return speechLanguages[Math.Max(0,Math.Min(2,speechLanguage.SelectedIndex))];}
    bool ManyLanguages {get{return speechLanguage.SelectedIndex==3;}}
    readonly ComboBox answerLanguage=new ComboBox {Margin=new Thickness(4)};
    System.Collections.Generic.Dictionary<string,string> voiceOf=new System.Collections.Generic.Dictionary<string,string>();
    string VoiceFor(int engine,string language){string id;return voiceOf.TryGetValue(engine+"."+language,out id)?id:language==OutputLanguage()?SpeechVoiceId():"general";}
    string SpeechVoiceId(){
        if(dubbingEngine.SelectedIndex==0 || dubbingEngine.SelectedIndex==RouterVoice)return speechVoice.SelectedItem as string ?? "";
        if(dubbingEngine.SelectedIndex==5)return new[]{"alloy","nova","echo"}[Math.Max(0,Math.Min(2,speechVoice.SelectedIndex))];
        var selected=speechVoice.SelectedItem as SpeechVoiceItem;if(selected!=null)return selected.id;
        return new[]{"general","adult_male","adult_female"}[Math.Max(0,Math.Min(2,speechVoice.SelectedIndex))];
    }
    async void RefreshSpeechVoices(){
        int current=Math.Max(0,speechVoice.SelectedIndex);
        if(dubbingEngine.SelectedIndex==0){
            try{using(var synth=new SpeechSynthesizer()){
                var names=new System.Collections.Generic.List<string>();foreach(var installed in synth.GetInstalledVoices())if(installed.Enabled)names.Add(installed.VoiceInfo.Name);
                speechVoice.ItemsSource=names.Count>0?names.ToArray():new[]{L("speech.system_voice")};
            }}catch(Exception){speechVoice.ItemsSource=new[]{L("speech.system_voice")};}
        }else if(dubbingEngine.SelectedIndex==RouterVoice){RouterVoices();return;}
        else if(dubbingEngine.SelectedIndex==5)speechVoice.ItemsSource=new[]{"alloy","nova","echo"};
        else speechVoice.ItemsSource=new[]{L("speech.voice_general"),L("speech.voice_male"),L("speech.voice_female")};
        speechVoice.SelectedIndex=Math.Min(current,speechVoice.Items.Count-1);
        if(dubbingEngine.SelectedIndex>0 && dubbingEngine.SelectedIndex<5 && (SpeechInstalled() || File.Exists(Path.Combine(localModelsFolder.Text.Trim(),"runtime","Scripts","python.exe"))))try{
            int engine=dubbingEngine.SelectedIndex;string outputLang=OutputLanguage();
            var result=await RunLocalSpeech(new {mode="voices"});
            if(dubbingEngine.SelectedIndex!=engine || OutputLanguage()!=outputLang)return;
            var catalog=json.Deserialize<SpeechVoiceCatalog>(json.Serialize(result));
            var entries=new System.Collections.Generic.List<SpeechVoiceItem>();
            foreach(var item in catalog.voices ?? new SpeechVoiceItem[0])if(item.language==OutputLanguage()){if(item.id=="general")item.name=L("speech.voice_general");entries.Add(item);}
            if(entries.Count>0){speechVoice.ItemsSource=entries;speechVoice.SelectedIndex=0;
                foreach(var item in entries)if(item.id==savedSpeechVoiceId){speechVoice.SelectedItem=item;break;}}
        }catch(Exception){}
    }
    void SaveVoiceOptions(){
        var device=microphone.SelectedItem as MicrophoneCapture.Device;
        savedSpeechVoiceId=SpeechVoiceId();voiceOf[dubbingEngine.SelectedIndex+"."+OutputLanguage()]=savedSpeechVoiceId;
        File.WriteAllLines(VoiceOptionsPath,new[]{device==null?"":device.Name,microphoneGain.Value.ToString(System.Globalization.CultureInfo.InvariantCulture),speechLanguage.SelectedIndex.ToString(),recognitionEngine.SelectedIndex.ToString(),dubbingEngine.SelectedIndex.ToString(),speechVoice.SelectedIndex.ToString(),asrEndpoint.Text.Trim(),ttsEndpoint.Text.Trim(),asrModel.Text.Trim(),ttsModel.Text.Trim(),localModelsFolder.Text.Trim(),outputLanguage.SelectedIndex.ToString(),SpeechVoiceId(),whisperCuda.IsChecked.ToString(),autoSendSpeech.IsChecked.ToString(),listenShortcut.SelectedIndex.ToString(),listenSound.IsChecked.ToString(),savedVoiceModel,answerLanguage.SelectedIndex.ToString(),json.Serialize(voiceOf)});
        if(speechApiKey.Password.Length>0)File.WriteAllBytes(VoiceKeyPath,ProtectedData.Protect(Encoding.UTF8.GetBytes(speechApiKey.Password),Encoding.UTF8.GetBytes("HeyYak/speech-api"),DataProtectionScope.CurrentUser));
        else if(File.Exists(VoiceKeyPath))File.Delete(VoiceKeyPath);
    }
    void BuildVoiceOptions(){
        voiceOptionsPanel.Children.Add(new TextBlock {Text=L("speech.input_title"),FontSize=17,FontWeight=FontWeights.SemiBold,Foreground=Ink("Text"),Margin=new Thickness(4,3,0,8)});
        var test=Add(voiceOptionsPanel,L("speech.test_microphone"),TestMicrophone);test.HorizontalAlignment=HorizontalAlignment.Left;test.FontSize=15;test.Padding=new Thickness(18,9,18,9);
        tuneButton=Add(voiceOptionsPanel,L("hearing.button"),TuneEar);tuneButton.HorizontalAlignment=HorizontalAlignment.Left;tuneButton.FontSize=15;tuneButton.Padding=new Thickness(18,9,18,9);
        voiceOptionsPanel.Children.Add(new TextBlock {Text=L("hearing.help"),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4)});
        BuildKeepEar();
        voiceOptionsPanel.Children.Add(new TextBlock {Text=L("speech.level"),Margin=new Thickness(4)});voiceOptionsPanel.Children.Add(microphoneLevel);
        voiceOptionsPanel.Children.Add(microphoneReport);
        voiceOptionsPanel.Children.Add(new TextBlock {Text=L("speech.microphone"),Margin=new Thickness(4)});
        microphone.ItemsSource=MicrophoneCapture.Devices();microphone.SelectedIndex=microphone.Items.Count>0?0:-1;
        voiceOptionsPanel.Children.Add(microphone);
        voiceOptionsPanel.Children.Add(new TextBlock {Text=L("speech.gain"),Margin=new Thickness(4)});voiceOptionsPanel.Children.Add(microphoneGain);
        voiceOptionsPanel.Children.Add(new TextBlock {Text=L("speech.language"),Margin=new Thickness(4)});
        speechLanguage.ItemsSource=new[]{L("speech.english"),L("speech.russian"),L("speech.hebrew"),L("speech.many")};speechLanguage.SelectedIndex=0;voiceOptionsPanel.Children.Add(speechLanguage);
        var manyHelp=new TextBlock {Text=L("speech.many_help"),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4),Visibility=Visibility.Collapsed};voiceOptionsPanel.Children.Add(manyHelp);speechLanguage.SelectionChanged+=delegate {manyHelp.Visibility=ManyLanguages?Visibility.Visible:Visibility.Collapsed;if(earReady)WarmEar();};
        voiceOptionsPanel.Children.Add(new TextBlock {Text=L("speech.answer_language"),Margin=new Thickness(4)});System.Windows.Automation.AutomationProperties.SetName(answerLanguage,L("speech.answer_language"));System.Windows.Automation.AutomationProperties.SetName(speechLanguage,L("speech.language"));
        answerLanguage.ItemsSource=new[]{L("speech.answer_same"),L("speech.english"),L("speech.russian"),L("speech.hebrew")};answerLanguage.SelectedIndex=0;voiceOptionsPanel.Children.Add(answerLanguage);
        var inside=new StackPanel {Margin=new Thickness(6)};
        inside.Children.Add(new TextBlock {Text=L("speech.local_models_folder"),Margin=new Thickness(4)});
        var modelRow=Row();modelRow.Children.Add(localModelsFolder);localModelsFolder.MinWidth=330;
        Add(modelRow,L("speech.browse"),delegate {using(var dialog=new System.Windows.Forms.FolderBrowserDialog()){if(dialog.ShowDialog()==System.Windows.Forms.DialogResult.OK)localModelsFolder.Text=dialog.SelectedPath;}});inside.Children.Add(modelRow);
        inside.Children.Add(new TextBlock {Text=L("speech.recognition"),Margin=new Thickness(4)});
        recognitionEngine.ItemsSource=new[]{L("speech.windows"),L("speech.whisper"),L("speech.api")};recognitionEngine.SelectedIndex=0;inside.Children.Add(recognitionEngine);inside.Children.Add(whisperCuda);
        speechLanguage.SelectionChanged+=delegate {if(speechLanguage.SelectedIndex>=2 && recognitionEngine.SelectedIndex==0)recognitionEngine.SelectedIndex=1;};
        inside.Children.Add(new TextBlock {Text=L("voice.label"),Margin=new Thickness(4)});inside.Children.Add(voice);
        voiceOptionsPanel.Children.Add(autoSendSpeech);
        voiceOptionsPanel.Children.Add(new TextBlock {Text=L("speech.listen_shortcut"),Margin=new Thickness(4)});
        listenShortcut.ItemsSource=new[]{L("speech.shortcut_off"),L("speech.shortcut_modifiers"),L("speech.shortcut_space")};listenShortcut.SelectedIndex=1;voiceOptionsPanel.Children.Add(listenShortcut);
        listenSound.IsChecked=true;voiceOptionsPanel.Children.Add(listenSound);
        voiceOptionsPanel.Children.Add(new TextBlock {Text=L("speech.output_title"),FontSize=17,FontWeight=FontWeights.SemiBold,Foreground=Ink("Text"),Margin=new Thickness(4,14,0,8)});
        voiceOptionsPanel.Children.Add(speak);BuildMouth();
        voiceOptionsPanel.Children.Add(new TextBlock {Text=L("speech.output_language"),Margin=new Thickness(4)});
        outputLanguage.ItemsSource=new[]{L("speech.english"),L("speech.russian"),L("speech.hebrew")};outputLanguage.SelectedIndex=0;outputLanguage.SelectionChanged+=delegate {string own;if(voiceOf.TryGetValue(dubbingEngine.SelectedIndex+"."+OutputLanguage(),out own))savedSpeechVoiceId=own;RefreshSpeechVoices();};speechVoice.SelectionChanged+=delegate {if(speechVoice.IsKeyboardFocusWithin || speechVoice.IsDropDownOpen)voiceOf[dubbingEngine.SelectedIndex+"."+OutputLanguage()]=SpeechVoiceId();};voiceOptionsPanel.Children.Add(outputLanguage);
        voiceOptionsPanel.Children.Add(new TextBlock {Text=L("speech.dubbing_engine"),Margin=new Thickness(4)});
        dubbingEngine.ItemsSource=new[]{L("speech.windows"),"Chatterbox", "ESpeech", "Qwen3-TTS", "CosyVoice",L("speech.api"),"OpenRouter"};dubbingEngine.SelectedIndex=0;voiceOptionsPanel.Children.Add(dubbingEngine);voiceOptionsPanel.Children.Add(voiceRouter);
        voiceOptionsPanel.Children.Add(new TextBlock {Text=L("speech.voice"),Margin=new Thickness(4)});
        dubbingEngine.SelectionChanged+=delegate {RefreshSpeechVoices();};RefreshSpeechVoices();voiceOptionsPanel.Children.Add(speechVoice);
        var play=Add(voiceOptionsPanel,L("speech.test_voice"),delegate {Reply(L(new[]{"speech.test_sentence_en","speech.test_sentence_ru","speech.test_sentence_he"}[Math.Max(0,Math.Min(2,outputLanguage.SelectedIndex))]),true);});play.HorizontalAlignment=HorizontalAlignment.Left;
        var api=new StackPanel {Margin=new Thickness(6)};
        api.Children.Add(new TextBlock {Text=L("speech.api_help"),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4)});
        api.Children.Add(new TextBlock {Text=L("speech.api_asr"),Margin=new Thickness(4)});api.Children.Add(asrEndpoint);
        api.Children.Add(new TextBlock {Text=L("speech.api_tts"),Margin=new Thickness(4)});api.Children.Add(ttsEndpoint);
        api.Children.Add(new TextBlock {Text=L("speech.api_asr_model"),Margin=new Thickness(4)});api.Children.Add(asrModel);
        api.Children.Add(new TextBlock {Text=L("speech.api_tts_model"),Margin=new Thickness(4)});api.Children.Add(ttsModel);
        api.Children.Add(new TextBlock {Text=L("speech.api_key"),Margin=new Thickness(4)});api.Children.Add(speechApiKey);
        inside.Children.Add(new Expander {Header=L("speech.api_settings"),Content=api,Margin=new Thickness(0,12,0,0)});
        voiceOptionsPanel.Children.Add(new Expander {Header=new TextBlock {Text=L("speech.inside"),FontSize=15,Margin=new Thickness(6)},Content=inside,Margin=new Thickness(0,12,0,0)});
        try{
            var data=File.ReadAllLines(VoiceOptionsPath);double gain;int n;
            if(data.Length>0)foreach(MicrophoneCapture.Device item in microphone.Items)if(item.Name==data[0]){microphone.SelectedItem=item;break;}
            if(data.Length>1 && Double.TryParse(data[1],System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out gain))microphoneGain.Value=Math.Max(.25,Math.Min(3,gain));
            if(data.Length>2 && Int32.TryParse(data[2],out n))speechLanguage.SelectedIndex=Math.Max(0,Math.Min(3,n));
            if(data.Length>18 && Int32.TryParse(data[18],out n))answerLanguage.SelectedIndex=Math.Max(0,Math.Min(3,n));
            if(data.Length>19)try{voiceOf=json.Deserialize<System.Collections.Generic.Dictionary<string,string>>(data[19])??voiceOf;}catch(Exception ex){HostLog(ex.GetType().Name);}
            if(data.Length>3 && Int32.TryParse(data[3],out n))recognitionEngine.SelectedIndex=Math.Max(0,Math.Min(2,n));
            if(data.Length>4 && Int32.TryParse(data[4],out n)){if(data.Length>17)savedVoiceModel=data[17];if(data.Length>12)savedSpeechVoiceId=data[12];dubbingEngine.SelectedIndex=Math.Max(0,Math.Min(RouterVoice,n));}
            if(data.Length>5 && Int32.TryParse(data[5],out n))speechVoice.SelectedIndex=Math.Max(0,Math.Min(speechVoice.Items.Count-1,n));
            if(data.Length>16)listenSound.IsChecked=data[16]=="True";
            if(data.Length>15 && Int32.TryParse(data[15],out n))listenShortcut.SelectedIndex=Math.Max(0,Math.Min(2,n));
            if(data.Length>14)autoSendSpeech.IsChecked=data[14]=="True";
            if(data.Length>13)whisperCuda.IsChecked=data[13]=="True";
            if(data.Length>12)savedSpeechVoiceId=data[12];
            if(data.Length>10)localModelsFolder.Text=data[10];
            if(data.Length>11 && Int32.TryParse(data[11],out n))outputLanguage.SelectedIndex=Math.Max(0,Math.Min(2,n));else outputLanguage.SelectedIndex=Math.Min(2,speechLanguage.SelectedIndex);
            RefreshSpeechVoices();
            if(data.Length>6)asrEndpoint.Text=data[6];if(data.Length>7)ttsEndpoint.Text=data[7];if(data.Length>8)asrModel.Text=data[8];if(data.Length>9)ttsModel.Text=data[9];
        }catch(IOException){}catch(UnauthorizedAccessException){}
        Loaded+=delegate {if(keepEar.IsChecked==true)WarmEar();};Closed+=delegate {EndEar();};
        listenShortcutTimer.Interval=TimeSpan.FromMilliseconds(15);listenShortcutTimer.Tick+=delegate {PollListenShortcut();};listenShortcutTimer.Start();Closed+=delegate {listenShortcutTimer.Stop();};
        try{if(File.Exists(VoiceKeyPath))speechApiKey.Password=Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(VoiceKeyPath),Encoding.UTF8.GetBytes("HeyYak/speech-api"),DataProtectionScope.CurrentUser));}catch(Exception){}
    }
    async void TestMicrophone(){
        if(microphoneCancel!=null)return;
        if(recognitionEngine.SelectedIndex==1 && !SpeechModelInstalled("whisper") && !File.Exists(Path.Combine(localModelsFolder.Text.Trim(),"runtime","Scripts","python.exe"))){microphoneReport.Text=L("speech.install_first");return;}
        var device=microphone.SelectedItem as MicrophoneCapture.Device;
        if(device==null){microphoneReport.Text=L("speech.no_microphone");return;}
        microphoneReport.Text=L("speech.testing");microphoneLevel.Value=0;
        var token=new CancellationTokenSource();microphoneCancel=token;
        try{
            var gain=microphoneGain.Value;
            var wav=await Task.Run(()=>MicrophoneCapture.Record(device.Id,5000,gain,v=>Dispatcher.BeginInvoke(new Action(()=>microphoneLevel.Value=v)),token.Token));
            var words=await RecognizeWave(wav);
            microphoneReport.Text=String.IsNullOrWhiteSpace(words)?L("speech.no_words"):String.Format(L("speech.heard"),words);
        }catch(Exception){microphoneReport.Text=L("speech.microphone_failed");}
        finally{microphoneLevel.Value=0;if(microphoneCancel==token)microphoneCancel=null;token.Dispose();}
    }
    async Task<string> RecognizeWave(byte[] wav){
        if(recognitionEngine.SelectedIndex==2){var endpoint=asrEndpoint.Text.Trim();var key=speechApiKey.Password;var model=asrModel.Text.Trim();var lang=ManyLanguages?"":SpeechLanguage();return await Task.Run(()=>ApiRecognize(wav,endpoint,key,model,lang));}
        if(recognitionEngine.SelectedIndex==1){
            if(!SpeechInstalled() && !File.Exists(Path.Combine(localModelsFolder.Text.Trim(),"runtime","Scripts","python.exe")))throw new InvalidOperationException("speech_not_installed");
            try{return await HearWave(wav);}catch(Exception ex){HostLog("ear_"+ex.GetType().Name);} // The old way starts everything anew, but it still hears.
            var path=Path.Combine(home,"speech-input-"+Guid.NewGuid().ToString("N")+".wav");
            try{File.WriteAllBytes(path,wav);var result=await RunLocalSpeech(new {mode="asr",language=SpeechLanguage(),audio=path,cuda=whisperCuda.IsChecked==true});object text;return result.TryGetValue("text",out text)?Convert.ToString(text):"";}
            finally{if(File.Exists(path))File.Delete(path);}
        }
        var selected=voice.SelectedItem as RecognizerInfo;var selectedLanguage=SpeechLanguage();
        return await Task.Run(delegate {
            var chosen=selected;
            if(chosen==null || chosen.Culture.TwoLetterISOLanguageName!=selectedLanguage){
                chosen=null;foreach(var candidate in SpeechRecognitionEngine.InstalledRecognizers())if(candidate.Culture.TwoLetterISOLanguageName==selectedLanguage){chosen=candidate;break;}
            }
            if(chosen==null)throw new InvalidOperationException("recognizer_language_missing");
            using(var engine=new SpeechRecognitionEngine(chosen))using(var stream=new MemoryStream(wav,44,wav.Length-44)){
                engine.LoadGrammar(new DictationGrammar());
                engine.SetInputToAudioStream(stream,new SpeechAudioFormatInfo(16000,AudioBitsPerSample.Sixteen,AudioChannel.Mono));
                var result=engine.Recognize(TimeSpan.FromSeconds(12));return result==null?"":result.Text;
            }
        });
    }
    static Uri SpeechUri(string value){Uri uri;if(!Uri.TryCreate(value,UriKind.Absolute,out uri) || uri.Scheme!="https" && !(uri.Scheme=="http" && uri.IsLoopback) || uri.UserInfo.Length>0)throw new InvalidOperationException("speech_endpoint");return uri;}
    string ApiRecognize(byte[] wav,string endpoint,string key,string model,string lang){
        var boundary="HeyYak"+Guid.NewGuid().ToString("N");var url=SpeechUri(endpoint);
        var request=(HttpWebRequest)WebRequest.Create(url);request.Method="POST";request.ContentType="multipart/form-data; boundary="+boundary;request.Timeout=60000;
        if(key.Length>0)request.Headers[HttpRequestHeader.Authorization]="Bearer "+key;
        using(var stream=request.GetRequestStream()){
            Action<string> write=s=>{var bytes=Encoding.UTF8.GetBytes(s);stream.Write(bytes,0,bytes.Length);};
            write("--"+boundary+"\r\nContent-Disposition: form-data; name=\"model\"\r\n\r\n"+model+"\r\n");
            if(lang.Length>0)write("--"+boundary+"\r\nContent-Disposition: form-data; name=\"language\"\r\n\r\n"+lang+"\r\n");
            write("--"+boundary+"\r\nContent-Disposition: form-data; name=\"file\"; filename=\"speech.wav\"\r\nContent-Type: audio/wav\r\n\r\n");stream.Write(wav,0,wav.Length);write("\r\n--"+boundary+"--\r\n");
        }
        using(var response=request.GetResponse())using(var reader=new StreamReader(response.GetResponseStream())){var record=json.Deserialize<System.Collections.Generic.Dictionary<string,object>>(reader.ReadToEnd());object value;return record.TryGetValue("text",out value)?Convert.ToString(value):"";}
    }
    byte[] ApiSpeech(string text,string endpoint,string key,string model,string selectedVoice){
        var request=(HttpWebRequest)WebRequest.Create(SpeechUri(endpoint));request.Method="POST";request.ContentType="application/json";request.Timeout=120000;
        if(key.Length>0)request.Headers[HttpRequestHeader.Authorization]="Bearer "+key;
        var body=Encoding.UTF8.GetBytes(json.Serialize(new {model=model,voice=selectedVoice,input=text,response_format="wav"}));
        using(var stream=request.GetRequestStream())stream.Write(body,0,body.Length);
        using(var response=request.GetResponse())using(var source=response.GetResponseStream())using(var output=new MemoryStream()){source.CopyTo(output);if(output.Length>30*1024*1024)throw new IOException();return output.ToArray();}
    }
    async Task<System.Collections.Generic.Dictionary<string,object>> RunLocalSpeech(object request){
        Directory.CreateDirectory(home);
        var root=SpeechRoot();var python=Path.Combine(root,"engine",".tools","voice","venv","Scripts","python.exe");
        var requested=json.Deserialize<System.Collections.Generic.Dictionary<string,object>>(json.Serialize(request));object requestMode;
        var alternative=localModelsFolder.Text.Trim();
        if(requested.TryGetValue("mode",out requestMode) && File.Exists(Path.Combine(alternative,"runtime","Scripts","python.exe"))){
            string mode=Convert.ToString(requestMode);string externalPython=Path.Combine(alternative,mode=="tts"?"venv":"runtime","Scripts","python.exe");
            if(File.Exists(externalPython)){root=alternative;python=externalPython;requested["external_models"]=true;}}
        var script=Path.Combine(home,"speech-installer","speech_runtime.py");
        if(!File.Exists(python))throw new FileNotFoundException();
        Directory.CreateDirectory(Path.GetDirectoryName(script));
        using(var source=typeof(Yak).Assembly.GetManifestResourceStream("speech_runtime.py"))using(var output=File.Create(script)){if(source==null)throw new FileNotFoundException();source.CopyTo(output);}
        var path=Path.Combine(home,"speech-request-"+Guid.NewGuid().ToString("N")+".json");
        var values=requested;values["root"]=root;
        File.WriteAllText(path,json.Serialize(values));
        try{return await Task.Run(delegate {
            using(var process=Process.Start(new ProcessStartInfo(python,"-X utf8 \""+script+"\" --request \""+path+"\""){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8,WorkingDirectory=root})){
                var errors=Task.Run(()=>process.StandardError.ReadToEnd());var output=process.StandardOutput.ReadToEnd();
                if(!process.WaitForExit(180000)){process.Kill();throw new TimeoutException();}
                if(process.ExitCode!=0)throw new IOException(errors.Result);
                var lines=output.Trim().Split(new[]{'\n'},StringSplitOptions.RemoveEmptyEntries);
                return json.Deserialize<System.Collections.Generic.Dictionary<string,object>>(lines[lines.Length-1].Trim());
            }
        });}finally{if(File.Exists(path))File.Delete(path);}
    }
    static string FullPython(string selected){
        if(File.Exists(selected) && !File.Exists(Path.Combine(Path.GetDirectoryName(selected),"python312._pth")))return selected;
        foreach(var candidate in new[]{Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs","Python","Python312","python.exe"),Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"Python312","python.exe")})if(File.Exists(candidate))return candidate;
        try{
            using(var launcher=Process.Start(new ProcessStartInfo("py.exe","-3.12 -c \"import sys;print(sys.executable)\""){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true})){
                var found=launcher.StandardOutput.ReadToEnd().Trim();launcher.WaitForExit(10000);
                if(launcher.ExitCode==0 && File.Exists(found))return found;
            }
        }catch(Exception){}
        return "";
    }
    void SpeechInstallWizard(){
        var win=new Window {Owner=settingsWindow??this,Title=L("speech.setup"),Width=580,Height=560,MinWidth=510,MinHeight=480,WindowStartupLocation=WindowStartupLocation.CenterOwner,Background=Ink("Page"),Topmost=true};
        var body=new StackPanel {Margin=new Thickness(18)};win.Content=new ScrollViewer {Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        body.Children.Add(new TextBlock {Text=L("speech.install_intro"),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,12)});
        body.Children.Add(new TextBlock {Text=L("speech.folder"),FontWeight=FontWeights.SemiBold});
        var folder=Row();body.Children.Add(folder);
        var location=new TextBox {Text=SpeechRoot().Length>0?SpeechRoot():Path.Combine(home,"Speech"),MinWidth=390,Margin=new Thickness(0,4,6,8)};folder.Children.Add(location);
        Add(folder,L("speech.browse"),delegate {using(var dialog=new System.Windows.Forms.FolderBrowserDialog()){dialog.Description=L("speech.folder");dialog.ShowNewFolderButton=true;if(dialog.ShowDialog()==System.Windows.Forms.DialogResult.OK)location.Text=dialog.SelectedPath;}});
        var speechPart=Option("speech.install_speech");speechPart.IsChecked=true;body.Children.Add(speechPart);
        var dubbingPart=Option("speech.install_dubbing");dubbingPart.IsChecked=true;body.Children.Add(dubbingPart);
        var voicesPart=Option("speech.install_public_voices");body.Children.Add(voicesPart);
        var espeechPart=Option("speech.install_russian_engine");body.Children.Add(espeechPart);
        var qwenPart=Option("speech.install_qwen_engine");body.Children.Add(qwenPart);
        var cosyPart=Option("speech.install_cosy_engine");body.Children.Add(cosyPart);
        var compute=new ComboBox {ItemsSource=new[]{L("speech.cpu"),L("speech.cuda")},SelectedIndex=0,Margin=new Thickness(4)};
        body.Children.Add(new TextBlock {Text=L("speech.compute"),Margin=new Thickness(4,8,4,0)});body.Children.Add(compute);
        var progress=new ProgressBar {Height=8,Margin=new Thickness(0,14,0,8)};body.Children.Add(progress);
        var report=new TextBlock {Text=L(SpeechInstalled()?"speech.installed":"speech.not_installed"),TextWrapping=TextWrapping.Wrap,Foreground=Ink("Text"),Margin=new Thickness(0,0,0,10)};body.Children.Add(report);
        var install=Add(body,L("speech.install_now"),delegate {});install.HorizontalAlignment=HorizontalAlignment.Left;
        install.Click+=async delegate {
            if(speechPart.IsChecked!=true && dubbingPart.IsChecked!=true){report.Text=L("speech.choose_component");return;}
            install.IsEnabled=false;progress.IsIndeterminate=true;report.Text=L("speech.preparing");
            try{
                string python=await Task.Run(()=>FullPython(selectedPython));
                if(python.Length==0){
                    report.Text=L("speech.python_download");
                    try{await Task.Run(delegate {using(var process=Process.Start(new ProcessStartInfo("winget.exe","install --id Python.Python.3.12 --exact --silent --accept-package-agreements --accept-source-agreements"){UseShellExecute=false,CreateNoWindow=true})){process.WaitForExit(600000);}});}catch(Exception){}
                    python=await Task.Run(()=>FullPython(selectedPython));
                }
                if(python.Length==0){var picker=new Microsoft.Win32.OpenFileDialog {Title=L("speech.install.full_python"),Filter=L("file.python")+"|python.exe"};if(picker.ShowDialog(win)!=true){report.Text=L("speech.setup_failed");return;}python=FullPython(picker.FileName);}
                if(python.Length==0){report.Text=L("speech.setup_failed");return;}
                var root=Path.Combine(home,"speech-installer");Directory.CreateDirectory(root);
                foreach(var name in new[]{"setup_speech.py","speech_source_manifest.json","languages.txt"})using(var source=typeof(Yak).Assembly.GetManifestResourceStream(name))using(var output=File.Create(Path.Combine(root,name))){if(source==null)throw new IOException();source.CopyTo(output);}
                var arguments="\""+Path.Combine(root,"setup_speech.py")+"\" --root \""+location.Text.Trim().TrimEnd('\\')+"\" --language "+(language==1?"ru":"en")+" --compute "+(compute.SelectedIndex==1?"cuda":"cpu");
                if(speechPart.IsChecked==true)arguments+=" --speech";
                if(dubbingPart.IsChecked==true)arguments+=" --dubbing";
                if(voicesPart.IsChecked==true)arguments+=" --public-voices";
                if(espeechPart.IsChecked==true)arguments+=" --extra espeech";
                if(qwenPart.IsChecked==true)arguments+=" --extra qwen";
                if(cosyPart.IsChecked==true)arguments+=" --extra cosyvoice";
                Process.Start(new ProcessStartInfo(python,arguments){WorkingDirectory=root,UseShellExecute=true});
                report.Text=L("speech.setup_started");win.Close();
            }catch(Exception){report.Text=L("speech.setup_failed");}
            finally{progress.IsIndeterminate=false;install.IsEnabled=true;}
        };
        win.ShowDialog();
    }
}
