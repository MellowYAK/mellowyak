# User-facing text must use translation keys only, including English. Edit language resources first.
"""Inference engines that a person can add with one press, each from the place where its maker publishes it.

Nothing is loaded before the person saw the name, the source, the size and the licence and agreed. Every file is compared with the checksum that the maker publishes for it, and a file that differs is thrown away.
engines.json holds what is installed. Only folders that Yak made itself, with its mark in them, are ever removed."""
import hashlib,json,os,re,shutil,subprocess,time,urllib.error,urllib.request,zipfile
from pathlib import Path
import engine
STATE=engine.ENGINES;OWN=engine.HOME/"lmstudio-started";MARK="yak-engine.txt";SPARE_MB=12000
import catalogue
KNOWN=catalogue.KNOWN
class Refused(Exception):pass

# ---- what the makers offer ----
def page(url,most=4000000):
    with urllib.request.urlopen(urllib.request.Request(url,headers={"User-Agent":"engine-setup","Accept":"application/json, text/plain, */*"}),timeout=25) as reply:return reply.read(most).decode("utf-8","replace")
def cards():
    """What the NVIDIA cards understand. Nothing when there is none."""
    try:text=subprocess.run(["nvidia-smi","--query-gpu=compute_cap,driver_version","--format=csv,noheader"],capture_output=True,text=True,timeout=20,stdin=subprocess.DEVNULL,creationflags=engine.QUIET).stdout
    except (OSError,subprocess.SubprocessError):return []
    return [(float(a),float(b)) for a,b in re.findall(r"^\s*([\d.]+),\s*(\d+(?:\.\d+)?)",text,re.M)]
_releases={}
def released(repo,wanted):
    """The newest release that has every wanted file. One that is still being put together is passed over."""
    if repo not in _releases:_releases[repo]=json.loads(page(f"https://api.github.com/repos/{repo}/releases?per_page=15",16000000))
    for row in _releases[repo]:
        if row.get("draft"):continue
        found=[next((a for a in row.get("assets") or [] if re.fullmatch(w,a["name"]) and str(a.get("digest") or "").startswith("sha256:")),None) for w in wanted]
        if all(found):return row["tag_name"],[dict(name=a["name"],url=a["browser_download_url"],size=a["size"],digest=a["digest"]) for a in found]
    raise Refused("nothing")
def offer(name):
    """The exact files for this computer: version, size and checksum of each."""
    have=cards()
    if name=="llama":
        # The builds for CUDA 13 leave out cards older than the RTX 20 series and need a new driver.
        build="13" if have and all(c>=7.5 and d>=580 for c,d in have) else "12"
        version,files=released("ggml-org/llama.cpp",[rf"llama-b\d+-bin-win-cuda-{build}\.\d+-x64\.zip",rf"cudart-llama-bin-win-cuda-{build}\.\d+-x64\.zip"] if have else [r"llama-b\d+-bin-win-vulkan-x64\.zip"])
    elif name=="kobold":version,files=released("LostRuins/koboldcpp",[r"koboldcpp\.exe" if have else r"koboldcpp-nocuda\.exe"])
    elif name=="strata":
        if not have:raise Refused("nothing") # It needs a card from NVIDIA.
        version,files=released("Niko1221/Strata",[r"strata-control-[\d.]+-windows-x86_64\.zip"])
    elif name=="lmstudio":
        text=page("https://lmstudio.ai/install.ps1");value=lambda key:(re.search(r"(?m)^\$"+key+r"\s*=\s*'([\w./-]+)'",text) or [None,""])[1]
        version,base=value("APP_VERSION"),value("ARTIFACT_DOWNLOAD_URL");file=f"{version}-win32-x64.{value('APP_VARIANT') or 'full'}"
        if not version or not re.fullmatch(r"[\w-]+\.lmstudio\.ai/[\w/-]+",base):raise Refused("nothing")
        digest=re.match(r"\s*([0-9a-fA-F]{128})\b",page(f"https://{base}/{file}.sha512",4000))
        if not digest:raise Refused("nothing")
        with urllib.request.urlopen(urllib.request.Request(f"https://{base}/{file}.zip",headers={"User-Agent":"engine-setup"}),timeout=25) as reply:size=int(reply.headers.get("Content-Length") or 0)
        files=[dict(name=file+".zip",url=f"https://{base}/{file}.zip",size=size,digest="sha512:"+digest[1].lower())]
    else:raise Refused("nothing")
    mb=round(sum(f["size"] for f in files)/10**6);folder=place(mb)
    return dict(name=name,version=version,files=files,mb=mb,source=KNOWN[name]["source"],licence=KNOWN[name]["licence"],folder=str(folder),free_gb=round(shutil.disk_usage(folder.anchor).free/10**9,1))
def place(mb):
    """Where Yak's other engines are. Otherwise beside Yak's own files. When that would nearly fill the drive, beside the models, if there is more room."""
    first=engine.HOME/"Runtime"/"Engines";need=mb*4+SPARE_MB;free=lambda p:shutil.disk_usage(Path(p).anchor).free/10**6
    for name,row in found().items():
        other=Path(row.get("folder") or first)
        try:
            if name!="lmstudio" and (other/MARK).is_file() and free(other)>=need:return other.parent
        except OSError:pass
    if free(first)>=need:return first
    try:
        for m in engine.web(engine.OLLAMA+"/api/tags").get("models",[])[:3]:
            about=engine.facts(m["name"])
            if about:
                second=Path(about["file"]).parent.parent.parent/"yak-engines"
                if free(second)>free(first):return second
                break
    except (OSError,ValueError,KeyError):pass
    return first

# ---- loading and unpacking ----
def hashed(path,kind):
    with open(path,"rb") as stream:return hashlib.file_digest(stream,kind).hexdigest()
def fetch(file,folder,done,all_,say,stopped):
    """One file with its checksum. What an earlier installation of Yak already loaded is used again."""
    kind,_,digest=file["digest"].partition(":");target=folder/file["name"]
    for old in (target,*(engine.HOME/"Runtime"/"LocalAI").glob("*-download/"+file["name"])):
        if old.is_file() and old.stat().st_size==file["size"] and hashed(old,kind)==digest:return old
    part=folder/(file["name"]+".part");total=hashlib.new(kind);got=0;last=0
    with urllib.request.urlopen(urllib.request.Request(file["url"],headers={"User-Agent":"engine-setup"}),timeout=60) as reply,open(part,"wb") as out:
        while True:
            if stopped():raise Refused("stopped")
            piece=reply.read(1<<20)
            if not piece:break
            out.write(piece);total.update(piece);got+=len(piece)
            if time.time()-last>1:last=time.time();say(event="get",percent=int(100*(done+got)/all_),gb=round(all_/10**9,1))
    if got!=file["size"] or total.hexdigest()!=digest:part.unlink(missing_ok=True);raise Refused("checksum")
    os.replace(part,target);return target
def unpack(archive,folder):
    root=folder.resolve()
    with zipfile.ZipFile(archive) as pack:
        for item in pack.infolist():
            if not (root/item.filename).resolve().is_relative_to(root):raise Refused("checksum")
        pack.extractall(root)
def found():return engine.read(STATE)
def ready(name):
    row=found().get(name) or {};return bool(row.get("program")) and Path(row["program"]).is_file()
def install(name,say,stopped):
    """Loads, checks, unpacks and tries the engine. The one that was there before stays until the new one has started."""
    want=offer(name);home=Path(want["folder"]);folder=home/f"{name}-{want['version']}";load=home/("loading-"+name)
    if shutil.disk_usage(home.anchor).free/10**6<want["mb"]*3+2000:raise Refused("no_room")
    say(event="engine_start",name=name,version=want["version"],mb=want["mb"]);load.mkdir(parents=True,exist_ok=True);(load/MARK).write_text(name,encoding="utf-8");all_=sum(f["size"] for f in want["files"]);done=0;files=[]
    for f in want["files"]:files.append(fetch(f,load,done,all_,say,stopped));done+=f["size"]
    say(event="engine_unpack",name=name)
    if name=="lmstudio":program=studio_set_up(files[0],load,home/"lmstudio")
    else:
        drop_folder(folder);folder.mkdir(parents=True);(folder/MARK).write_text(name,encoding="utf-8")
        for f in files:
            if f.suffix==".zip":unpack(f,folder)
            else:shutil.copy2(f,folder/f.name)
        program=folder/"python"/"python.exe" if name=="strata" else next(iter(folder.rglob("llama-server.exe" if name=="llama" else "koboldcpp*.exe")),None)
        if not program or not program.is_file():raise Refused("start")
        if name=="kobold":
            # It would unpack itself again at every start, which takes half a minute.
            subprocess.run([str(program),"--unpack",str(folder/"open")],capture_output=True,timeout=300,stdin=subprocess.DEVNULL,creationflags=engine.QUIET);quick=folder/"open"/"koboldcpp-launcher.exe"
            if quick.is_file():program.unlink();program=quick
        env=engine.surroundings(program.parent,None);tried=subprocess.run([str(program),"--version"],capture_output=True,text=True,errors="replace",timeout=180,env=env,cwd=str(program.parent),stdin=subprocess.DEVNULL,creationflags=engine.QUIET)
        if tried.returncode or not re.search(r"\d",tried.stdout+tried.stderr):drop_folder(folder);raise Refused("start")
    rows=found();old=rows.get(name) or {};rows[name]=dict(version=want["version"],program=str(program),folder=str(program.parent if name=="lmstudio" else folder),time=time.strftime("%Y-%m-%d %H:%M"));engine.write(STATE,rows)
    if name!="lmstudio" and old.get("folder") and old["folder"]!=str(folder):drop_folder(Path(old["folder"]))
    drop_folder(load);return rows[name]
def set_place(name,what,folder):
    """The person says where an engine, or Strata's prepared copies, lie. Nothing is moved or downloaded: Yak only looks there from now on."""
    rows=found();row=rows.get(name);folder=Path(folder)
    if not row or not folder.is_dir():return False
    if what=="files":row["files"]=str(folder)
    else:
        program=folder/"python"/"python.exe" if name=="strata" else next(iter(folder.rglob("llama-server.exe" if name=="llama" else "koboldcpp*.exe" if name=="kobold" else Path(row.get("program","x")).name)),None)
        if not program or not Path(program).is_file():return False
        row["program"]=str(program);row["folder"]=str(folder)
    rows[name]=row;engine.write(STATE,rows);return True
def drop_folder(folder):
    """Removes a folder only when Yak's own mark lies in it."""
    if (folder/MARK).is_file():shutil.rmtree(folder,ignore_errors=True)
def remove(name):
    rows=found();row=rows.pop(name,None)
    if not row or name=="lmstudio":return False # LM Studio keeps models and settings of its own, which belong to the person.
    if name=="strata":drop_folder(Path(row.get("files") or Path(row["folder"]).parent/"strata-files")) # The prepared copies go too. The models themselves lie elsewhere.
    drop_folder(Path(row["folder"]));engine.write(STATE,rows);return True
def studio_set_up(archive,load,home):
    """The steps of the maker's own installer, without the change of the search path of Windows."""
    pointer=Path.home()/".lmstudio-home-pointer";there=Path(pointer.read_text(encoding="utf-8").strip()) if pointer.is_file() else Path.home()/".lmstudio"
    if not pointer.is_file() and not there.exists() and home.anchor.lower()!=there.anchor.lower():
        home.mkdir(parents=True,exist_ok=True);pointer.write_text(str(home),encoding="utf-8");there=home # The system drive is nearly full, so LM Studio is told to live elsewhere.
    room=load/"lmstudio";room.mkdir(exist_ok=True);unpack(archive,room);tool=room/"llmster.exe"
    if not tool.is_file():raise Refused("start")
    done=subprocess.run([str(tool),"bootstrap"],capture_output=True,timeout=600,env=dict(os.environ,LMS_BOOTSTRAP_INSTALL_SH="1"),stdin=subprocess.DEVNULL,creationflags=engine.QUIET)
    program=there/"bin"/"lms.exe"
    if done.returncode or not program.is_file():raise Refused("start")
    return program

# ---- running a model ----
def shape(kind,body):
    """What the engines understand differently from llama.cpp."""
    body=dict(body)
    if kind=="lmstudio":
        if (body.get("response_format") or {}).get("type")=="json_object":body["response_format"]=dict(type="json_schema",json_schema=dict(name="answer",schema=dict(type="object")))
        if not (body.pop("chat_template_kwargs",None) or {}).get("enable_thinking"):body["reasoning_effort"]="none"
    if kind=="strata" and "chat_template_kwargs" not in body and "reasoning_effort" not in body:body["chat_template_kwargs"]=dict(enable_thinking=False) # It thinks unless every request says otherwise.
    return body
def spoken(port,kind,body,limit,token=None):
    """An answer that is read while it is written, because these engines do not say how quick they were."""
    body=shape(kind,dict(body,stream=True,stream_options=dict(include_usage=True)));words=[];first=last=0;pieces=0;usage={};timings={};began=time.monotonic()
    opener=urllib.request.build_opener(urllib.request.ProxyHandler({}))
    with opener.open(urllib.request.Request(f"http://127.0.0.1:{port}/v1/chat/completions",json.dumps(body).encode(),{"Content-Type":"application/json",**({"Authorization":"Bearer "+token} if token else {})}),timeout=limit) as reply:
        for line in reply:
            if not line.startswith(b"data:"):continue
            piece=line[5:].strip()
            if piece==b"[DONE]":break
            row=json.loads(piece);usage=row.get("usage") or usage;timings.update(row.get("timings") or {})
            for choice in row.get("choices") or []:
                delta=choice.get("delta") or {};word=delta.get("content") or ""
                if word or delta.get("reasoning_content") or delta.get("reasoning"):last=time.monotonic();first=first or last;pieces+=1;words.append(word)
    if not first:raise ValueError("Missing streamed answer")
    read=usage.get("prompt_tokens") or 0;wrote=usage.get("completion_tokens") or pieces
    measured=dict(prompt_n=read,prompt_per_second=read/max(.001,first-began),predicted_n=wrote,predicted_per_second=max(0,wrote-1)/max(.001,last-first) if wrote>1 else 0)
    measured.update(timings)
    measured["first_token_s"]=first-began
    return dict(choices=[dict(message=dict(content="".join(words)))],usage=usage,timings=measured)
class Kobold(engine.Server):
    """KoboldCpp opens the same model files and knows nearly the same settings as llama.cpp."""
    def command(self,record):
        found=engine.for_layout(self.layout)
        if not found:raise RuntimeError("no engine")
        about,layout=self.about,self.layout
        if layout.get("stock"):
            # Only the model and the room for the text, as when a person opens it. How the model lies is its own choice.
            out=[str(found[0]),"--model",about["file"],"--host","127.0.0.1","--port",str(self.port),"--skiplauncher","--quiet","--contextsize",str(int(layout.get("context",16384))),"--jinja","--jinja_kwargs",json.dumps(dict(enable_thinking=bool(layout.get("think"))))]
            if about.get("quiet") and not layout.get("think"):out+=["--jinjatemplate",about["quiet"]]
            return out+(["--mmproj",about["eyes"]] if about["eyes"] else []),found[1]
        cards=[c for c in layout.get("cards",[]) if re.fullmatch(r"[A-Za-z]+\d+",c)];number=lambda key,low,high,standard:str(max(low,min(high,int(layout.get(key,standard)))))
        out=[str(found[0]),"--model",about["file"],"--host","127.0.0.1","--port",str(self.port),"--skiplauncher","--quiet","--contextsize",number("context",2048,262144,16384),"--batchsize",str(max(2048,int(number("batch",32,4096,512)))),"--ubatchsize",number("batch",32,4096,512),"--jinja","--jinja_kwargs",json.dumps(dict(enable_thinking=bool(layout.get("think"))))]
        import probe
        flags=probe.flag_map(found)
        if "--blasbatchsize" in flags:
            del out[out.index("--batchsize"):out.index("--jinja")]
            out+=["--blasbatchsize",number("batch",32,4096,512)]
        for key,flag in (("mmap","--usemmap"),("mtp","--usemtp"),("flash","--flashattention")):
            if layout.get(key) in (True,"on") and flag in flags:out.append(flag)
        if layout.get("smart_cache") and "--smartcache" in flags:out.append("--smartcache")
        if layout.get("use_draft") and about.get("draft") and "--draftmodel" in flags:
            out+=["--draftmodel",about["draft"]]
            if "draft_layers" in layout and "--draftgpulayers" in flags:out+=["--draftgpulayers",number("draft_layers",0,999,999)]
        if layout.get("draft_amount") and "--draftamount" in flags:out+=["--draftamount",number("draft_amount",1,8,4)]
        if about.get("quiet") and not layout.get("think"):out+=["--jinjatemplate",about["quiet"]]
        if cards:
            out+=["--usecuda" if cards[0].startswith("CUDA") else "--usevulkan","--device",",".join(cards),"--gpulayers",number("layers",0,999,999)]
            if "--usecuda" in out and layout.get("cuda_mode") in ("mmq","rowsplit"):out.insert(out.index("--usecuda")+1,layout["cuda_mode"])
            if len(cards)>1 and layout.get("split"):out+=["--tensor_split",*[str(max(0,float(x))) for x in layout["split"]]]
        else:out+=["--usecpu"]
        if layout.get("experts_out"):out+=["--moecpu",number("experts_out",0,999,0)]
        if layout.get("talk")=="memory":out+=["--lowvram"]
        if layout.get("pack") in ("q8_0","q4_0"):out+=["--quantkv","1" if layout["pack"]=="q8_0" else "2"]
        elif layout.get("flash")=="off":out+=["--noflashattention"]
        if layout.get("threads"):out+=["--threads",number("threads",1,256,4)]
        if layout.get("threads_batch"):out+=["--blasthreads",number("threads_batch",1,256,4)]
        if layout.get("lock"):out+=["--usemlock"]
        if layout.get("prio"):out+=["--highpriority"]
        if about["eyes"]:out+=["--mmproj",about["eyes"]]
        return out,found[1]
    def up(self):return bool(engine.web(f"http://127.0.0.1:{self.port}/v1/models",timeout=3).get("data"))
    def chat(self,messages,most=160,limit=120,**more):
        began=time.monotonic();out=spoken(self.port,"kobold",dict(model=self.about["model"],messages=messages,temperature=0,max_tokens=most,**more),limit)
        try:
            # It gives a strict form in one piece, so its own record says how quick it was.
            row=engine.web(f"http://127.0.0.1:{self.port}/api/extra/perf",timeout=5);speed,wrote=row.get("last_process_speed") or 0,row.get("last_eval_time") or 0
            # It counts what it kept as read too. The time that passed says how much was really read.
            if speed and wrote:out["timings"].update(prompt_n=max(1,min(out["timings"]["prompt_n"],round(speed*max(0,time.monotonic()-began-wrote)))),prompt_per_second=speed,predicted_per_second=(row.get("last_token_count") or 0)/wrote)
        except (OSError,ValueError):pass
        return out
class LmStudio:
    """LM Studio works as a service of its own. Yak starts it when it is needed, gives it the same model file and lets go of the model afterwards."""
    PORT=1234
    def __init__(self,about,layout,limit=300,stop=lambda:False,record=False):
        found=engine.program("lmstudio")
        if not found:raise RuntimeError("no engine")
        self.tool=str(found[0]);self.about=about;self.layout=layout;self.port=self.PORT;self.stop=stop;self.ready=False;self.looked=0;began=time.monotonic()
        if not self.answers():
            OWN.touch();self.wake();self.lms(60,"server","start","--port",str(self.PORT))
        key=self.linked() if self.answers() else ""
        if key:
            share="off" if not layout.get("cards") else "max" if layout.get("layers",999)>=about["layers"] else str(round(layout["layers"]/max(1,about["layers"]),2))
            if any(k in layout for k in ("batch","flash","talk")):
                opts=dict(model=key,context_length=layout.get("context",16384),eval_batch_size=layout.get("batch",512),flash_attention=layout.get("flash")!="off",offload_kv_cache_to_gpu=layout.get("talk")!="memory")
                loaded=engine.web(f"http://127.0.0.1:{self.PORT}/api/v1/models/load",opts,limit)
                self.instance=loaded.get("instance_id")
                self.ready=bool(self.instance)
                self.seconds=round(time.monotonic()-began,1)
                return
            self.lms(30,"unload",about["model"]);done=self.lms(limit,"load",key,"--identifier",about["model"],"--context-length",str(max(2048,min(262144,int(layout.get("context",16384))))),*([] if layout.get("stock") else ["--gpu",share,"--parallel","1"]),"--ttl","3600","-y");self.ready=done==0 and self.held()
        self.seconds=round(time.monotonic()-began,1)
    def wake(self):
        """Its own tool starts the service without a console, and then every helper of the service opens a black window. Started from here they all share one hidden console."""
        home=Path(self.tool).parent.parent;many=sorted((home/"llmster").glob("*/llmster.exe"),key=lambda p:[int(x) for x in re.findall(r"\d+",p.parent.name)])
        if not many:return self.lms(90,"daemon","up")
        service=subprocess.Popen([str(many[-1])],cwd=str(many[-1].parent),stdin=subprocess.DEVNULL,stdout=subprocess.DEVNULL,stderr=subprocess.DEVNULL,creationflags=engine.QUIET);until=time.monotonic()+60
        while time.monotonic()<until and service.poll() is None and not self.stop():
            if self.running():return 0
            time.sleep(.5)
        return self.lms(90,"daemon","up")
    def running(self):
        text=subprocess.run([self.tool,"daemon","status","--json"],capture_output=True,text=True,encoding="utf-8",errors="replace",timeout=20,stdin=subprocess.DEVNULL,creationflags=engine.QUIET).stdout
        return '"running"' in text
    def lms(self,limit,*words):
        """The tool of LM Studio. Nothing when it was stopped or took too long."""
        process=subprocess.Popen([self.tool,*words],stdin=subprocess.DEVNULL,stdout=subprocess.DEVNULL,stderr=subprocess.DEVNULL,creationflags=engine.QUIET);until=time.monotonic()+limit
        while process.poll() is None:
            if self.stop() or time.monotonic()>until:process.kill();return None
            time.sleep(.1)
        return process.returncode
    def rows(self,path="models"):return engine.web(f"http://127.0.0.1:{self.PORT}/api/v0/"+path,timeout=5).get("data") or []
    def answers(self):
        try:return isinstance(self.rows(),list)
        except (OSError,ValueError):return False
    def held(self):
        try:return any(m.get("id")==self.about["model"] and m.get("state")=="loaded" for m in self.rows())
        except (OSError,ValueError):return False
    def alive(self):
        if time.monotonic()-self.looked>8:self.looked=time.monotonic();self.here=self.held()
        return self.here
    def linked(self):
        """The file of the model under a second name, so that it takes no more room. Names whose model the person removed elsewhere go away here too."""
        home=Path(self.tool).parent.parent;settings=engine.read(home/"settings.json");folder=Path(settings.get("downloadsFolder") or home/"models")/"yak";folder.mkdir(parents=True,exist_ok=True);(folder/MARK).touch()
        for old in folder.glob("*/*.gguf"):
            if old.stat().st_nlink==1:old.unlink()
        name=re.sub(r"[^\w.-]","-",self.about["model"]);room=folder/name;room.mkdir(exist_ok=True)
        for source,target in ((self.about["file"],room/(name+".gguf")),(self.about["eyes"],room/("mmproj-"+name+".gguf"))):
            if not source or target.exists() and os.path.samefile(source,target):continue
            target.unlink(missing_ok=True)
            try:os.link(source,target)
            except OSError:raise OSError("drive")
        until=time.monotonic()+20
        while True: # It needs a moment to notice a new file.
            text=subprocess.run([self.tool,"ls","--json"],capture_output=True,text=True,encoding="utf-8",errors="replace",timeout=40,stdin=subprocess.DEVNULL,creationflags=engine.QUIET).stdout
            key=next((m["modelKey"] for m in json.loads(text[text.find("["):] if "[" in text else "[]") if m.get("path","").replace("\\","/")==f"yak/{name}/{name}.gguf"),"")
            if key or self.stop() or time.monotonic()>until:return key
            time.sleep(1)
    def chat(self,messages,most=160,limit=120,**more):return spoken(self.port,"lmstudio",dict(model=getattr(self,"instance",self.about["model"]),messages=messages,temperature=0,max_tokens=most,**more),limit)
    def places(self):return {}
    def proof(self):
        """What the service says about the model it holds."""
        text=subprocess.run([self.tool,"ps","--json"],capture_output=True,text=True,encoding="utf-8",errors="replace",timeout=40,stdin=subprocess.DEVNULL,creationflags=engine.QUIET).stdout
        row=next((m for m in json.loads(text[text.find("["):] if "[" in text else "[]") if m.get("identifier")==self.about["model"]),{});want=int(self.layout.get("context",16384));seen=row.get("contextLength")
        return [dict(key="engine",want="lmstudio",seen="lmstudio" if row else "",state="yes" if row else "no"),dict(key="context",want=want,seen=seen,state="told" if seen is None else "yes" if seen>=want else "no")]
    def close(self):
        self.stop=lambda:False
        if getattr(self,"instance",None):engine.web(f"http://127.0.0.1:{self.PORT}/api/v1/models/unload",dict(instance_id=self.instance),30)
        else:self.lms(30,"unload",self.about["model"])
def rest():
    """Ends the service of LM Studio when Yak had started it."""
    found=engine.program("lmstudio")
    if not found or not OWN.is_file():return
    for words in (("server","stop"),("daemon","down")):
        try:subprocess.run([str(found[0]),*words],capture_output=True,timeout=40,stdin=subprocess.DEVNULL,creationflags=engine.QUIET)
        except (OSError,subprocess.SubprocessError):pass
    OWN.unlink(missing_ok=True)
class Strata(engine.Server):
    """Strata keeps the experts that a mixture model really uses on one card and the rest in ordinary memory. It has its own prepared copy of a model, which is made once.
    Everything it writes lies in one folder beside it, and it answers this computer only."""
    LOG=engine.HOME/"Logs"/"Private"/"LocalAI"/"strata.log"
    def __init__(self,about,layout,limit=300,stop=lambda:False,record=False,on_wait=None):
        # The first use of a model checks and rearranges its files, which can take ten minutes. That is not part of the time to start, and the person sees it as its own step.
        if not self.settings(about).is_file():self.prepare(about,layout,stop,on_wait)
        super().__init__(about,layout,limit,stop,record,on_wait)
    @staticmethod
    def root():
        row=found().get("strata") or {};return Path(row.get("files") or Path(row["folder"]).parent/"strata-files")
    @staticmethod
    def settings(about):return Strata.root()/"yak"/(re.sub(r"[^\w.-]","-",about["model"])+".json")
    @staticmethod
    def around():
        root=Strata.root();(root/"yak").mkdir(parents=True,exist_ok=True);(root/MARK).touch()
        env=dict(os.environ,LOCALAPPDATA=str(root/"home"),STRATA_DATA_DIR=str(root/"data"),STRATA_INSTALL_DIR=str(root/"install"),STRATA_NO_PATH="1",PYTHONUTF8="1");env.pop("STRATA_API_KEY",None);return env
    @staticmethod
    def card(layout):
        numbers=[int(c[4:]) for c in layout.get("cards") or [] if re.fullmatch(r"CUDA\d+",c)];return numbers[0] if numbers else 0
    def prepare(self,about,layout,stop,on_wait=None):
        python=engine.program("strata")
        if not python:raise RuntimeError("no engine")
        which=known_to_strata(about)
        if not which:
            meta=engine.head(Path(about["file"]))
            family=str(meta.get("general.architecture",""))
            if not re.fullmatch(r"[A-Za-z0-9_.-]+",family):raise RuntimeError("general.architecture")
            which=(family,Path(about["file"]).stem)
        root=self.root();env=self.around()
        if shutil.disk_usage(root.anchor).free/2**20<about["mb"]*1.1+4000:raise OSError("no room")
        control=python[0].parent.parent;tool=[str(python[0]),"-X","utf8",str(control/"strata.py"),"launch"];port=engine.free_port()
        with open(root/"yak"/"prepare.log","wb") as out:
            work=subprocess.Popen([*tool,"--model-path",about["file"],"--family",which[0],"--model",which[1],"--context","32k","--vision","on" if about["eyes"] else "off","--tune","skip","--access","local","--port",str(port),"--gpu",str(self.card(layout)),"--drafting","mtp","--data-dir",str(root/"Strata-data"),"--yes","--no-tui"],env=env,cwd=str(control),stdin=subprocess.DEVNULL,stdout=out,stderr=out,creationflags=engine.QUIET);until=time.monotonic()+2400
            try:
                began=time.monotonic();said=None
                while work.poll() is None and not stop() and time.monotonic()<until:
                    if on_wait:
                        lines=[x.strip() for x in (root/"yak"/"prepare.log").read_text(encoding="utf-8",errors="replace").splitlines() if x.strip()]
                        last=lines[-1][-160:] if lines else ""
                        if last!=said:said=last;on_wait(time.monotonic()-began,"preparing_engine",last) # Strata's own words about its progress, shown as they are.
                    time.sleep(1)
            finally:
                if work.poll() is None:work.kill()
                subprocess.run([*tool,"--stop"],env=env,cwd=str(control),capture_output=True,timeout=60,stdin=subprocess.DEVNULL,creationflags=engine.QUIET)
        made=sorted((p for p in (root/"home"/"Strata"/"launch").glob("*.json") if not p.name.endswith(".choices.json")),key=lambda p:p.stat().st_mtime)
        if work.returncode or not made:
            lines=(root/"yak"/"prepare.log").read_text(encoding="utf-8",errors="replace").splitlines()
            raise RuntimeError((lines or ["Strata "+str(work.returncode)])[-1][-300:])
        engine.write(self.settings(about),engine.read(made[-1]))
    @staticmethod
    def knows(program,option):
        """Whether an engine has an option. One that it does not know would stop it from starting."""
        import mmap
        with open(program,"rb") as file,mmap.mmap(file.fileno(),0,access=mmap.ACCESS_READ) as inside:return inside.find(option)>=0
    def person_token(self,words):
        """The number of the word that opens a message of the person, or nothing when this model or this engine does not know it."""
        try:
            word=engine.read(Path(words[words.index("--pack")+1])/"tokenizer"/"vocab.json").get("user")
            programs=list((self.root()/"home"/"Strata"/"components").rglob("strata.exe"))
            return str(word) if isinstance(word,int) and programs and all(self.knows(p,b"--tail-role-token") for p in programs) else None
        except (OSError,ValueError,IndexError,AttributeError):return None
    def command(self,record):
        python=engine.program("strata")
        if not python:raise RuntimeError("no engine")
        about,layout=self.about,self.layout;config=engine.read(self.settings(about));words=list(config["args"]);number=lambda key,low,high,standard:str(max(low,min(high,int(layout.get(key) or standard))))
        def put(name,value):
            while name in words:at=words.index(name);del words[at:at+2]
            if value is not None:words.extend([name,value])
        sure=str(max(.1,min(.95,float(layout["sure"])))) if layout.get("sure") else None
        # A native (IQ) pack does not start without a window of at least two tokens, even when nothing guesses ahead.
        spec_native=str(max(2,int(words[words.index("--spec")+1]))) if "--spec" in words else "2"
        guesses=layout.get("guesser")=="built" and bool(config.get("qwen4_mtp"))
        put("--max-context",number("context",2048,262144,16384));put("--prefill",number("batch",256,8192,2048));put("--spec",number("ahead",1,7,3) if guesses else None if "--native" not in words else spec_native);put("--spec-min-p",sure if guesses else None)
        # Without places to return to in the middle of a text it would read the unchanged beginning again at every step.
        put("--prompt-cache-every","1024");put("--prompt-cache","16");put("--conversation-cache-min-tokens","2000")
        # Yak puts the newest state of the screen into the last message of the person. The place before it is kept, so that only the new state is read.
        put("--tail-role-token",self.person_token(words))
        for key,flag in (("kv","--kv"),("reserve","--vram-reserve-mib"),("adapt_every","--adapt-every"),("adapt_swaps","--adapt-swaps"),("adapt_decay","--adapt-decay")):
            if key in layout:put(flag,str(layout[key]))
        indices=[c[4:] for c in layout.get("cards",[]) if re.fullmatch(r"CUDA\d+",c)]
        if len(indices)>1:put("--gpus",",".join(indices))
        # Strata takes --resident-experts as a switch without a value; a number after it is refused as an unknown argument.
        if layout.get("resident") and "--resident-experts" not in words:words.append("--resident-experts")
        if layout.get("kv_streaming") and "--kv-streaming" not in words:words.append("--kv-streaming")
        config.update(args=words,gpu=self.card(layout),host="127.0.0.1",open_browser=False,drafting="mtp" if guesses else "off",log=str(self.LOG))
        config["thinking"]=config["ui_thinking_written"]="on" if layout.get("think") else "off"
        for key in ("args_written","args_derived","user_args","launch_set","ui_effort_base"):config.pop(key,None)
        if not guesses:
            for key in ("qwen4_mtp","qwen4_mtp_mode","qwen4_mtp_spec"):config.pop(key,None)
        else:config["qwen4_mtp_spec"]=int(number("ahead",1,7,3))
        if config.get("vision"):
            # By itself it shrinks every picture so far that small buttons can no longer be told apart and places shift.
            config["vision"].update(gpu=layout.get("eyes","none")!="none",max_tokens=int(number("see_max",300,8192,2048)))
            # A floor as well as a ceiling: a picture that the reader made too small loses small controls and shifts the places that the model names.
            if layout.get("see_min"):config["vision"]["min_tokens"]=min(int(number("see_min",64,8192,1024)),config["vision"]["max_tokens"])
            else:config["vision"].pop("min_tokens",None)
            seat=re.fullmatch(r"CUDA(\d+)",str(layout.get("eyes") or ""))
            if seat:config["vision"]["cuda_device"]=int(seat[1])
            else:config["vision"].pop("cuda_device",None)
        now=self.root()/"yak"/"now.json";env=self.around()
        if layout.get("prefetch"):env["STRATA_IO_PREFETCH"]="1"
        if layout.get("pin_gib") in (1,2):env["STRATA_ARENA_PIN_GIB"]=str(layout["pin_gib"])
        if layout.get("dense"):env["STRATA_DENSE_F32"]="1" # Its makers measured quicker reading with it on cards like the Tesla P40.
        engine.write(now,config);control=python[0].parent.parent
        return [str(python[0]),str(control/"serve"/"server.py"),"--engine","strata","--config",str(now),"--host","127.0.0.1","--port",str(self.port)],env
    def up(self):
        row=engine.web(f"http://127.0.0.1:{self.port}/health",timeout=3);return row.get("status")=="ok" and bool(row.get("loaded",True))
    def record(self):
        try:return self.LOG.read_text(encoding="utf-8",errors="replace")
        except OSError:return ""
    def chat(self,messages,most=160,limit=120,**more):
        if self.layout.get("think"):more.setdefault("chat_template_kwargs",dict(enable_thinking=True))
        return engine.web(f"http://127.0.0.1:{self.port}/v1/chat/completions",shape("strata",dict(model=self.about["model"],messages=messages,temperature=0,max_tokens=most,**more)),limit)
    def places(self):
        seen=re.findall(r"expert cache \d+ slots, ([\d.]+) GiB of VRAM",self.record());return {f"CUDA{self.card(self.layout)}":round(float(seen[-1])*1024)} if seen else {}
    def proof(self):
        rows=[];put=lambda key,want,seen,good:rows.append(dict(key=key,want=want,seen=seen,state="told" if seen is None else "yes" if good else "no"))
        try:row=engine.web(f"http://127.0.0.1:{self.port}/health",timeout=5)
        except (OSError,ValueError):row={}
        want=self.layout.get("context",16384);seen=row.get("max_context");put("engine","strata",row.get("service") or "",row.get("service")=="strata");put("context",want,seen,seen is not None and seen>=want)
        if self.layout.get("guesser"):drafts="draft layer loaded" in self.record();put("guesser",self.layout["guesser"],self.layout["guesser"] if drafts else "",drafts)
        return rows
def known_to_strata(about):
    """The names under which Strata knows this model, or nothing. It runs only the families that its makers prepared, and only from the original parts."""
    name=Path(about.get("file") or "").name.lower();same=re.match(r"(qwen4-35b-a3b)-((?:ud-)?i?q\d\w*?)(?:-\d+-of-\d+)?\.gguf$",name);return (same[1],same[2]) if same else None
def older(card):
    """Cards of the generation of the Tesla P40 calculate large tables quicker in a wider form."""
    have=cards();number=re.fullmatch(r"CUDA(\d+)",card);return bool(number) and int(number[1])<len(have) and have[int(number[1])][0]<7
def suits(kind,about):
    if kind=="strata":return "declared" if known_to_strata(about) else "not_declared"
    declared=catalogue.CATALOGUE.get(kind,{}).get("declares","any-gguf")
    if declared=="any-gguf":return "declared"
    arch=engine.head(Path(about["file"])).get("general.architecture","") if about.get("file") else ""
    return "declared" if arch in declared else "not_declared"
SERVERS=dict(kobold=Kobold,lmstudio=LmStudio,strata=Strata)
