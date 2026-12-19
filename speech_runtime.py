# User-facing text must use translation keys only, including English. Edit language resources first.
"""Run one local speech request against Hey Yak's isolated Ember-derived engine."""
import json
import os
from pathlib import Path
import sys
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

if __name__=="__main__":main()
