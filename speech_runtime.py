# User-facing text must use translation keys only, including English. Edit language resources first.
"""Run one local speech request against Hey Yak's isolated Ember-derived engine."""
import json
import os
from pathlib import Path
import sys
import time
import uuid

def main():
    request_file=Path(sys.argv[2]).resolve()
    request=json.loads(request_file.read_text(encoding="utf-8"))
    root=Path(request["root"]).resolve()
    if request.get("external_models") and request["mode"]=="voices":
        items=[{"id":"general","name":"general","language":"he"}]
        for f in (root/"voices").glob("*.json"):
            try:
                v=json.loads(f.read_text(encoding="utf-8"))
                if v.get("id") and (root/"voices"/(v["id"]+".wav")).is_file():
                    items.append({"id":v["id"],"name":v.get("name",v["id"]),"language":v.get("language","")})
            except (ValueError,OSError,KeyError):pass
        manifest=root/"references"/"public-library"/"manifest.json"
        if manifest.is_file():
            for v in json.loads(manifest.read_text(encoding="utf-8")):
                if (manifest.parent/v["file"]).is_file():items.append({"id":v["id"],"name":v["id"].replace("library_", ""),"language":v.get("language","")})
        print(json.dumps({"voices":items},ensure_ascii=False));return
    if request.get("external_models") and request["mode"]=="tts":
        engine=root/"integration-reference"
        os.environ.update(EMBER_VOICE_HOME=str(root),HF_HOME=str(root/"models"),HF_HUB_OFFLINE="1",PYTHONNOUSERSITE="1")
        sys.path[:0]=[str(engine),str(engine/"scripts")]
        from ember_video.voice_engine import Engine
        folder=root/"jobs"/uuid.uuid4().hex;folder.mkdir(parents=True)
        spec={"mode":"tts","model":request["model"],"voice":request["voice"],"language":request["language"],"text":request["text"],"quality":"fast"}
        (folder/"spec.json").write_text(json.dumps(spec,ensure_ascii=False),encoding="utf-8")
        Engine().run(spec,folder)
        output=folder/"output.wav"
        if not output.is_file():raise RuntimeError("speech_output_missing")
        print(json.dumps({"audio":str(output)},ensure_ascii=False));return
    if request.get("external_models") and request["mode"]=="asr":
        if request.get("cuda"):
            dlls=root/"venv"/"Lib"/"site-packages"/"torch"/"lib"
            if dlls.is_dir():
                os.environ["PATH"]=str(dlls)+os.pathsep+os.environ.get("PATH","")
                if hasattr(os,"add_dll_directory"):dll_handle=os.add_dll_directory(str(dlls))
        from faster_whisper import WhisperModel
        language=request["language"]
        if language=="he":
            source=root/"models"/"ivrit-large-v3-turbo"
        else:
            snapshots=root/"models"/"whisper"/"models--Systran--faster-whisper-small"/"snapshots"
            source=next((p for p in sorted(snapshots.iterdir()) if (p/"model.bin").is_file()),None)
        if source is None or not (source/"model.bin").is_file():raise RuntimeError("whisper_model_missing")
        recognizer=WhisperModel(str(source),device="cuda" if request.get("cuda") else "cpu",compute_type="float16" if request.get("cuda") else "int8",local_files_only=True)
        segments,_=recognizer.transcribe(request["audio"],language=language,vad_filter=True,beam_size=5)
        print(json.dumps({"text":" ".join(s.text.strip() for s in segments)},ensure_ascii=False))
        return
    engine=root/"engine"
    voice=engine/".tools"/"voice"
    if not (voice/"venv"/"Scripts"/"python.exe").is_file():
        raise RuntimeError("speech_runtime_missing")
    os.environ.update(EMBER_VOICE_HOME=str(voice),HF_HOME=str(voice/"models"),PYTHONNOUSERSITE="1")
    sys.path[:0]=[str(engine),str(engine/"scripts")]
    mode=request["mode"]
    if mode=="asr":
        from faster_whisper import WhisperModel
        language=request["language"]
        if language=="he":
            model=voice/"models"/"ivrit-large-v3-turbo"
            if not (model/"model.bin").is_file():raise RuntimeError("hebrew_model_missing")
            source=str(model)
        else:source="small"
        recognizer=WhisperModel(source,device="cpu",compute_type="int8",download_root=str(voice/"models"/"whisper"),local_files_only=True)
        segments,_=recognizer.transcribe(request["audio"],language=language,vad_filter=True)
        print(json.dumps({"text":" ".join(s.text.strip() for s in segments)},ensure_ascii=False))
    elif mode=="voices":
        from ember_video.voice_engine import profiles,reference
        voices=[]
        for profile in profiles():
            ident=profile["id"]
            if ident!="general":
                try:
                    source=reference(ident)
                    if not source or not Path(source).is_file():continue
                except (OSError,ValueError,KeyError):continue
            voices.append({"id":ident,"name":profile.get("name",ident),"language":profile.get("language","he")})
        print(json.dumps({"voices":voices},ensure_ascii=False))
    elif mode=="tts":
        from ember_video.voice_engine import Engine
        folder=root/"jobs"/uuid.uuid4().hex
        folder.mkdir(parents=True)
        spec={"mode":"tts","model":request["model"],"voice":request["voice"],"language":request["language"],"text":request["text"],"quality":"fast"}
        Engine().run(spec,folder)
        output=folder/"output.wav"
        if not output.is_file():raise RuntimeError("speech_output_missing")
        print(json.dumps({"audio":str(output)},ensure_ascii=False))
    else:raise ValueError("speech_mode")

def libraries(root):
    """The files that Whisper needs to use a graphics card, wherever this installation keeps them."""
    kept=[]
    for folder in (root/"venv",root/"runtime",root/"engine"/".tools"/"voice"/"venv"):
        place=folder/"Lib"/"site-packages"/"torch"/"lib"
        if place.is_dir():
            os.environ["PATH"]=str(place)+os.pathsep+os.environ.get("PATH","")
            if hasattr(os,"add_dll_directory"):kept.append(os.add_dll_directory(str(place)))
    return kept

def whisper_source(root,language,external):
    models=root/"models" if external else root/"engine"/".tools"/"voice"/"models"
    if language=="he":source=models/"ivrit-large-v3-turbo"
    else:
        snapshots=models/"whisper"/"models--Systran--faster-whisper-small"/"snapshots"
        source=next((p for p in sorted(snapshots.iterdir()) if (p/"model.bin").is_file()),None) if snapshots.is_dir() else None
    if source is None or not (source/"model.bin").is_file():raise RuntimeError("whisper_model_missing")
    return str(source)

PLAIN=dict(beam_size=1,without_timestamps=True,condition_on_previous_text=False,temperature=0.0,vad_filter=True)

class Ear:
    """Whisper that stays in memory. Only the first sentence after Yak opens has to wait for it."""
    def __init__(self):self.model=None;self.key=None;self.kept=None
    def load(self,root,language,external,way):
        key=(str(root),language,external,way["device"],way.get("index",0),way["compute"],way.get("threads",0))
        if key==self.key:return 0.0
        if self.kept is None:self.kept=libraries(root)
        from faster_whisper import WhisperModel
        self.model=None;self.key=None;began=time.monotonic()
        self.model=WhisperModel(whisper_source(root,language,external),device=way["device"],device_index=way.get("index",0),compute_type=way["compute"],cpu_threads=way.get("threads",0),local_files_only=True)
        self.key=key;return time.monotonic()-began
    def second(self,root,external,way):
        """The model for all languages, beside the Hebrew one. It is small, and it tells which language a piece of speech is in."""
        key=(self.key,"many")
        if getattr(self,"many_key",None)==key:return
        from faster_whisper import WhisperModel
        self.many=None;self.many=WhisperModel(whisper_source(root,"en",external),device=way["device"],device_index=way.get("index",0),compute_type="int8_float16" if way["device"]=="cuda" else "int8",local_files_only=True);self.many_key=key
    def hear_many(self,audio,beam=1,words=""):
        """Hebrew, English and Russian in one recording. It is parted at the pauses; each part goes to the model that knows its language."""
        from faster_whisper import decode_audio
        from faster_whisper.vad import VadOptions,get_speech_timestamps
        sound=audio if hasattr(audio,"shape") else decode_audio(audio);spans=[]
        for part in get_speech_timestamps(sound,VadOptions(min_silence_duration_ms=250,speech_pad_ms=120)):
            piece=sound[part["start"]:part["end"]];chances=dict(self.many.detect_language(piece)[2]);language=max(("he","en","ru"),key=lambda l:chances.get(l,0))
            # Less than a second says little about its language.
            if spans and len(piece)<16000 and chances.get(language,0)<.8:language=spans[-1][0]
            if spans and spans[-1][0]==language:spans[-1][2]=part["end"]
            else:spans.append([language,part["start"],part["end"]])
        said=[];main=self.model
        try:
            for language,start,end in spans:
                self.model=main if language=="he" else self.many
                said.append(self.hear(sound[start:end],language,beam if language=="he" else max(beam,3),words if language=="he" else ""))
        finally:self.model=main
        return " ".join(s for s in said if s)
    def hear(self,audio,language,beam=1,words=""):
        options=dict(PLAIN,beam_size=beam)
        if words:options["hotwords"]=words
        def listen():
            # Whisper makes up words for silence. It says itself when it doubts that anybody spoke.
            return [s for s in self.model.transcribe(audio,language=language,**options)[0] if not (s.no_speech_prob>.6 and s.avg_logprob<-1)]
        heard=listen()
        # The same words over and over were never said: noise together with the helpful words causes that. A second time without them keeps what was really said.
        if any(looped(s) for s in heard) and options.pop("hotwords",None):heard=listen()
        return " ".join(s.text.strip() for s in heard if not looped(s)).strip()

def looped(segment):
    """Text that packs together this well repeats itself. 2.4 is the limit that Whisper itself uses."""
    return segment.compression_ratio>2.4

def spoken_words(text):
    import re,unicodedata
    return re.findall(r"\w+","".join(c for c in unicodedata.normalize("NFKD",text.casefold()) if not unicodedata.combining(c)))

def word_errors(wanted,heard):
    a,b=spoken_words(wanted),spoken_words(heard);row=list(range(len(b)+1))
    for i,x in enumerate(a,1):
        last,row[0]=row[0],i
        for j,y in enumerate(b,1):last,row[j]=row[j],min(row[j]+1,row[j-1]+1,last+(x!=y))
    return row[-1]/max(1,len(a))

def free_memory():
    """Free megabytes of each graphics card in the order that CUDA uses."""
    try:
        import ctranslate2
        count=ctranslate2.get_cuda_device_count()
    except Exception:return []
    import ctypes
    try:
        cuda=ctypes.WinDLL("nvcuda");cuda.cuInit(0);out=[]
        for i in range(count):
            device=ctypes.c_int();context=ctypes.c_void_p();free=ctypes.c_size_t();total=ctypes.c_size_t()
            cuda.cuDeviceGet(ctypes.byref(device),i)
            if cuda.cuCtxCreate_v2(ctypes.byref(context),0,device):out.append(0);continue
            cuda.cuMemGetInfo_v2(ctypes.byref(free),ctypes.byref(total));cuda.cuCtxDestroy_v2(context);out.append(free.value//1048576)
        return out
    except (OSError,AttributeError):return [0]*count

def language_cards(body=False):
    """Graphics cards that Yak keeps for the language model that it used last. A model needs nearly all of its card."""
    import re
    try:
        home=Path(os.environ["LOCALAPPDATA"])/"HeyYak";rows=json.loads((home/"engine-profiles.json").read_text(encoding="utf-8"))
        used=json.loads((home/"engine-proofs.json").read_text(encoding="utf-8"));last=max((m for m in used if m in rows),key=lambda m:used[m].get("time",""))
    except (OSError,ValueError,KeyError,AttributeError):return set()
    taken=set()
    for row in (rows[last],):
        try:layout=row["profiles"][row["chosen"]]["layout"]
        except (KeyError,TypeError):continue
        for name in list(layout.get("cards") or [])+([] if body else [layout.get("eyes")]):
            number=re.fullmatch(r"CUDA(\d+)",str(name));taken|={int(number[1])} if number else set()
    return taken

def quiet_card():
    """The graphics card for listening: not the one of the language model, and the one with the most room."""
    # Where every card has a part of the model, its eyes need little and its body needs all: speech goes to the eyes, never to the body.
    kept=language_cards();body=language_cards(True);cards=sorted(enumerate(free_memory()),key=lambda c:(c[0] in body,c[0] in kept,-c[1]))
    return cards[0][0] if cards else 0

def tune(ear,request,root,external,say):
    """Measure every way this computer can recognise speech with one recording whose words are known. The fastest among the most accurate wins."""
    from faster_whisper import decode_audio
    import ctranslate2
    language=request["language"];sound=decode_audio(request["audio"]);wanted=request["text"];names=request.get("words","");ear.kept=ear.kept or libraries(root);rows=[]
    ways=[]
    kept=language_cards()
    for index,free in sorted(enumerate(free_memory()),key=lambda c:(c[0] in kept,c[0])):
        if free<2600:say(dict(progress="skipped",device="cuda",index=index,free=free));continue
        able=ctranslate2.get_supported_compute_types("cuda",index)
        ways+=[dict(device="cuda",index=index,compute=c) for c in ("float16","int8_float16","int8_float32","int8") if c in able]
    cores=os.cpu_count() or 4
    ways+=[dict(device="cpu",index=0,compute="int8",threads=n) for n in sorted({max(1,cores//2),max(1,cores-2)})]
    for number,way in enumerate(ways,1):
        # A free graphics card that answers at once is enough. The card of the language model and the processor are only for a computer without one.
        if (way["device"]=="cpu" or way["index"] in kept) and any(r["seconds"]<1.5 and r["device"]=="cuda" and r["index"] not in kept for r in rows):continue
        say(dict(progress="testing",number=number,count=len(ways),**way))
        try:
            loaded=ear.load(root,language,external,way);ear.hear(sound,language)
            for beam in (1,2,5):
                for words in ("",names) if names else ("",):
                    times=[]
                    for _ in range(2 if way["device"]=="cuda" else 1):
                        began=time.monotonic();said=ear.hear(sound,language,beam,words);times.append(time.monotonic()-began)
                    rows.append(dict(way,beam=beam,words=bool(words),seconds=round(min(times),3),load=round(loaded,2),errors=round(word_errors(wanted,said),3),said=said))
        except Exception as exc:rows.append(dict(way,failed=type(exc).__name__,seconds=999.0,errors=1.0))
    ear.model=None;ear.key=None
    good=[r for r in rows if not r.get("failed")]
    if not good:raise RuntimeError("no_way_works")
    least=min(r["errors"] for r in good);best=min((r for r in good if r["errors"]<=least+.021),key=lambda r:r["seconds"])
    if best["errors"]>.5:raise RuntimeError("words_do_not_match") # The recording holds something else than the text.
    ear.load(root,language,external,best)
    return dict(best={k:best[k] for k in ("device","index","compute","threads","beam","words","seconds","errors") if k in best},said=best["said"],length=round(len(sound)/16000,1),rows=rows)

def serve():
    """One request in each line, one answer in each line, until Yak closes the pipe."""
    ear=Ear();home=None;away=0.0;say=lambda value:print(json.dumps(value,ensure_ascii=False),flush=True)
    for line in sys.stdin:
        try:
            request=json.loads(line);root=Path(request["root"]).resolve();external=bool(request.get("external_models"));language=request["language"]
            if request["mode"]=="tune":say(tune(ear,request,root,external,say));continue
            way=request.get("way") or dict(device="cuda" if request.get("cuda") else "cpu",compute="float16" if request.get("cuda") else "int8")
            if way["device"]=="cuda" and "index" not in way:
                if home is None:ear.kept=ear.kept or libraries(root);home=quiet_card()
                way=dict(way,index=home)
            # A card that had no room a moment ago is not tried again with every word.
            if way["device"]=="cuda" and time.monotonic()<away:way=dict(device="cpu",compute="int8")
            try:loaded=ear.load(root,language,external,way)
            except Exception as exc:
                if way["device"]=="cpu" or isinstance(exc,RuntimeError) and str(exc)=="whisper_model_missing":raise
                # The card is full or away at the moment. Slower is better than not at all.
                away=time.monotonic()+60;way=dict(device="cpu",compute="int8");loaded=ear.load(root,language,external,way)
            many=bool(request.get("many")) and language=="he"
            if many:ear.second(root,external,way)
            if request["mode"]=="ready":say(dict(ready=True,load=round(loaded,2),device=way["device"],index=way.get("index",0)));continue
            began=time.monotonic();helpful=request.get("words","") if way.get("words") else ""
            text=ear.hear_many(request["audio"],way.get("beam",1),helpful) if many else ear.hear(request["audio"],language,way.get("beam",1),helpful)
            if request.get("wanted"):say(dict(text=text,errors=round(word_errors(request["wanted"],text),3)));continue
            say(dict(text=text,seconds=round(time.monotonic()-began,3),load=round(loaded,2),device=way["device"]))
        except Exception as exc:say(dict(error=str(exc)[:200] if isinstance(exc,RuntimeError) else type(exc).__name__))

class Mouth:
    """The engine that speaks. It stays loaded, so that only the first sentence waits for it."""
    def __init__(self):self.engine=None;self.root=None
    def open(self,root,external,card):
        """Once for a process: the card is chosen before anything of CUDA is loaded."""
        if self.engine is not None:return
        if card is None:
            # Asked in a process of its own: the library that counts the cards brings a cuDNN along that the engine cannot live with.
            import subprocess
            try:card=int(subprocess.run([sys.executable,"-X","utf8",__file__,"--card"],capture_output=True,text=True,timeout=40,creationflags=0x08000000).stdout.split()[-1])
            except (OSError,ValueError,IndexError,subprocess.SubprocessError):card=0
        os.environ["CUDA_VISIBLE_DEVICES"]=str(card);self.card=card
        folder=root/"integration-reference" if external else root/"engine";home=root if external else folder/".tools"/"voice"
        os.environ.update(EMBER_VOICE_HOME=str(home),HF_HOME=str(home/"models"),HF_HUB_OFFLINE="1",PYTHONNOUSERSITE="1")
        sys.path[:0]=[str(folder),str(folder/"scripts")]
        from ember_video.voice_engine import Engine
        self.engine=Engine();self.root=root
        # Moving the model off the card after every sentence costs more than the sentence itself.
        self.engine.unload_gpu=lambda:None
    def say(self,request):
        import soundfile
        folder=self.root/"jobs"/uuid.uuid4().hex;folder.mkdir(parents=True)
        spec={"mode":"tts","model":request["model"],"voice":request["voice"],"language":request["language"],"text":request["text"],"quality":request.get("quality","fast")}
        (folder/"spec.json").write_text(json.dumps(spec,ensure_ascii=False),encoding="utf-8")
        began=time.monotonic();self.engine.run(spec,folder);output=folder/"output.wav"
        if not output.is_file():raise RuntimeError("speech_output_missing")
        return dict(audio=str(output),seconds=round(time.monotonic()-began,2),length=round(soundfile.info(str(output)).duration,2),card=self.card)

def speak():
    """Like serve, for speaking. Everything that the engine prints goes to the error stream, so that each answer stays one line."""
    out=sys.stdout;sys.stdout=sys.stderr;mouth=Mouth()
    for line in sys.stdin:
        try:
            request=json.loads(line);root=Path(request["root"]).resolve()
            mouth.open(root,bool(request.get("external_models")),request.get("card"));answer=mouth.say(request)
        except Exception as exc:answer=dict(error=str(exc)[:200] if isinstance(exc,RuntimeError) else type(exc).__name__)
        print(json.dumps(answer,ensure_ascii=False),file=out,flush=True)

if __name__=="__main__":print(quiet_card()) if "--card" in sys.argv else speak() if "--speak" in sys.argv else serve() if "--serve" in sys.argv else main()
