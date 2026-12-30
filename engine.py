# User-facing text must use translation keys only, including English. Edit language resources first.
"""Runs one model of this computer with full control over where it lies: which card, how it is divided between cards, what stays in ordinary memory.

The usual engine is the llama.cpp that came with Ollama, and it opens the files that Ollama downloaded. Other engines that a person added are in engines.py; a layout names the one it belongs to.
A layout that proved good is stored in engine-profiles.json. Yak then starts the model with it, and goes back to Ollama when that fails.
engine.py --serve MODEL        holds the model for Yak and ends by itself when it is not used
engine.py --ready MODEL        brings the model into memory for the Yak that started this, before the first request"""
import hashlib,json,os,re,socket,subprocess,sys,time,urllib.error,urllib.request
from pathlib import Path
HOME=Path(os.environ["LOCALAPPDATA"])/"HeyYak"
OLLAMA="http://127.0.0.1:11434"
TRIES=HOME/"engine-tries.json";PROOFS=HOME/"engine-proofs.json";PROFILES=HOME/"engine-profiles.json";ENGINES=HOME/"engines.json";NOW=HOME/"engine-now.json";USED=HOME/"engine-used";FIRST=HOME/"engine-beginning.json";READY=HOME/"engine-ready.json" # The outcome of the last change of model, for the screen that shows it.
IDLE_SECONDS=900;QUIET=0x08000000
_program={}

def web(url,body=None,timeout=20):
    data=None if body is None else json.dumps(body).encode()
    opener=urllib.request.build_opener(urllib.request.ProxyHandler({})) # The model is on this computer. No proxy ever sees it.
    with opener.open(urllib.request.Request(url,data,{"Content-Type":"application/json"}),timeout=timeout) as reply:return json.loads(reply.read())
def read(path):
    try:
        rows=json.loads(path.read_text(encoding="utf-8"));return rows if isinstance(rows,dict) else {}
    except (OSError,ValueError):return {}
def write(path,rows):
    path.parent.mkdir(parents=True,exist_ok=True);fresh=path.with_suffix(".new");fresh.write_text(json.dumps(rows,ensure_ascii=False),encoding="utf-8");os.replace(fresh,path)

# ---- the engine and the cards ----
def surroundings(folder,extra):
    env=dict(os.environ)
    if extra:env["PATH"]=os.pathsep.join([str(extra),str(folder),env.get("PATH","")]);env["GGML_BACKEND_PATH"]=str(next(extra.glob("ggml-*.dll")))
    env["CUDA_DEVICE_ORDER"]="PCI_BUS_ID"
    return env
def listed(exe,env):
    try:text=subprocess.run([str(exe),"--list-devices"],capture_output=True,text=True,errors="replace",timeout=40,env=env,stdin=subprocess.DEVNULL,creationflags=QUIET);text=text.stdout+text.stderr
    except (OSError,subprocess.SubprocessError):return []
    return [dict(id=a,name=b.strip(),total=int(c),free=int(d)) for a,b,c,d in re.findall(r"^\s+(\w+\d+): (.+) \((\d+) MiB, (\d+) MiB free\)",text,re.M)]
def program(kind=""):
    """The engine, what it needs around it, and the cards that it can use. Without a kind it is the one that came with Ollama, or a newer llama.cpp when there is no Ollama."""
    if kind in _program:return _program[kind]
    if kind:
        exe=Path((read(ENGINES).get(kind) or {}).get("program") or "-")
        if not exe.is_file():return None
        env=surroundings(exe.parent,None);env["PATH"]=os.pathsep.join([str(exe.parent),env.get("PATH","")])
        cards=listed(exe,env) if kind=="llama" else (program() or (0,0,[]))[2];_program[kind]=(exe,env,cards);return _program[kind]
    import psutil
    folders=[Path(os.environ["LOCALAPPDATA"])/"Programs"/"Ollama"]
    for p in psutil.process_iter(["name","exe"]):
        if (p.info["name"] or "").lower().startswith("ollama") and p.info["exe"]:folders.insert(0,Path(p.info["exe"]).parent)
    for folder in dict.fromkeys(folders):
        exe=folder/"lib"/"ollama"/"llama-server.exe"
        if not exe.is_file():continue
        best=None
        for extra in sorted((d for d in exe.parent.iterdir() if d.is_dir() and any(d.glob("ggml-*.dll"))),key=lambda d:("cuda" not in d.name,d.name)):
            env=surroundings(exe.parent,extra);cards=listed(exe,env)
            if cards and (best is None or len(cards)>len(best[2])):best=(exe,env,cards)
            if best and "cuda" in extra.name:break # Another way to the same cards is never faster on them.
        _program[kind]=best or (exe,surroundings(exe.parent,None),[]);return _program[kind]
    return program("llama")
def cards_free(kind=""):
    found=program("llama" if kind=="llama" else "") # Only llama.cpp can list the cards.
    return listed(found[0],found[1]) if found and found[2] else []
_most={}
def settled(limit=45,stop=lambda:False):
    """Waits until the memory of the computer and of the cards is really free again after a model has ended. Without this the next model finds the room of the one before still taken. True when everything came back."""
    import psutil
    until=time.monotonic()+limit;last=None
    while True:
        cards={c["id"]:c["free"] for c in cards_free("llama") or cards_free()};ram=psutil.virtual_memory().available/2**20
        for k,v in cards.items():_most[k]=max(_most.get(k,0),v)
        # Steady alone is not enough: a card also has to be about as empty as it was at its best.
        still=last is not None and ram-last[0]<200 and all(v-last[1].get(k,0)<100 for k,v in cards.items());empty=all(v>=_most[k]-500 for k,v in cards.items())
        if still and empty:return True
        if stop() or time.monotonic()>until:return False
        last=(ram,cards);time.sleep(.5)
def ran_out(server):
    """Whether the engine itself says that the memory was too small. Everything else is another kind of failure."""
    try:text=server.log.read_text(encoding="utf-8",errors="replace")
    except (OSError,AttributeError):return False
    return bool(re.search(r"out of memory|OutOf\w*Memory|(failed|unable) to allocate|insufficient memory",text,re.I))
def same_cards(kept):
    """Whether something was measured with the cards of now. The memory that a card reports can change a little, for example when its error checking is switched, so more of it is fine and a tenth less too."""
    read_as=lambda text:[x.rsplit(":",1) for x in str(text or "").split("|") if ":" in x];old,now=read_as(kept),read_as(fingerprint())
    try:return [a[0] for a in old]==[b[0] for b in now] and all(int(b[1])>=int(a[1])*.9 for a,b in zip(old,now))
    except (ValueError,IndexError):return False
def fingerprint():
    """A layout belongs to these cards. With other cards it is not used."""
    found=program();return "|".join(f"{c['id']}:{c['name']}:{c['total']}" for c in found[2]) if found else ""

# ---- Ollama itself ----
SERVICE=HOME/"ollama.json"
def answers():
    try:web(OLLAMA+"/api/version",timeout=3);return True
    except (OSError,ValueError):return False
def awake(seconds=25):
    """Whether Ollama answers. After a restart of the computer it may not run, and the person should not have to know how to start it: it is started without a window, from the place and with the models it was last seen with."""
    if answers():
        known=read(SERVICE)
        if not known or not Path(known.get("program") or "-").is_file():
            import psutil
            exe=next((p.info["exe"] for p in psutil.process_iter(["name","exe"]) if (p.info["name"] or "").lower()=="ollama.exe" and p.info["exe"]),"")
            try:one=next((f for f in (facts(m["name"]) for m in web(OLLAMA+"/api/tags").get("models",[])) if f),None)
            except (OSError,ValueError,KeyError):one=None
            if exe and one:write(SERVICE,dict(program=exe,models=str(Path(one["file"]).parent.parent)))
        return True
    known=read(SERVICE);usual=Path(os.environ["LOCALAPPDATA"])/"Programs"/"Ollama"/"ollama.exe";exe=Path(known.get("program") or usual)
    if not exe.is_file():exe=usual;known={}
    if not exe.is_file():return False
    env=dict(os.environ)
    if known.get("models") and Path(known["models"]).is_dir():env["OLLAMA_MODELS"]=known["models"]
    try:service=subprocess.Popen([str(exe),"serve"],cwd=str(exe.parent),env=env,stdin=subprocess.DEVNULL,stdout=subprocess.DEVNULL,stderr=subprocess.DEVNULL,creationflags=QUIET)
    except OSError:return False
    until=time.monotonic()+seconds
    while time.monotonic()<until and service.poll() is None:
        if answers():return True
        time.sleep(.3)
    return answers()

# ---- the model ----
OWN=HOME/"own-models.json" # Models from files of the person, which Ollama does not know.
def head(file):
    """The plain numbers and texts at the head of a GGUF file, up to its word list."""
    import struct
    kinds={0:"B",1:"b",2:"H",3:"h",4:"I",5:"i",6:"f",7:"?",10:"Q",11:"q",12:"d"};out={}
    with open(file,"rb",buffering=1<<20) as f:
        number=lambda form:struct.unpack("<"+form,f.read(struct.calcsize("<"+form)))[0]
        if f.read(4)!=b"GGUF" or number("I")<2:return out
        number("Q")
        for _ in range(min(number("Q"),5000)):
            key=f.read(number("Q")).decode("utf-8","replace");sort=number("I")
            if key.startswith("tokenizer."):break
            if sort==8:
                size=number("Q");text=f.read(min(size,4096));f.seek(max(0,size-4096),1);out[key]=text.decode("utf-8","replace")
            elif sort==9:
                inner=number("I");count=number("Q")
                if inner==8:
                    for _ in range(count):f.seek(number("Q"),1)
                elif inner in kinds:f.seek(struct.calcsize("<"+kinds[inner])*count,1)
                else:break
            elif sort in kinds:out[key]=number(kinds[sort])
            else:break
    return out
def words_of(file):
    """What a model writes with: how many words it has, and a checksum of all of them. Only a model with the same words can guess for another one, whatever its list is called."""
    import struct
    sizes={0:1,1:1,2:2,3:2,4:4,5:4,6:4,7:1,10:8,11:8,12:8}
    with open(file,"rb",buffering=1<<20) as f:
        number=lambda form:struct.unpack("<"+form,f.read(struct.calcsize("<"+form)))[0]
        if f.read(4)!=b"GGUF" or number("I")<2:return None
        number("Q")
        for _ in range(min(number("Q"),5000)):
            key=f.read(number("Q")).decode("utf-8","replace");sort=number("I")
            if sort==8:
                size=number("Q");f.seek(size,1)
            elif sort==9:
                inner=number("I");count=number("Q")
                if key=="tokenizer.ggml.tokens" and inner==8:
                    total=hashlib.sha256()
                    for _ in range(count):total.update(f.read(number("Q"))+b"\0")
                    return [count,total.hexdigest()]
                if inner==8:
                    for _ in range(count):f.seek(number("Q"),1)
                else:f.seek(sizes[inner]*count,1)
            else:f.seek(sizes[sort],1)
    return None
def guessers(about):
    """The models that can guess ahead for this one: a part of its own, a small one made for it, and smaller models of this computer with the same words."""
    out=[]
    if about.get("built"):out.append(dict(id="built",file="",mb=0))
    if about.get("draft"):out.append(dict(id="beside",file=about["draft"],mb=about["draft_mb"]))
    if about.get("draft2"):out.append(dict(id="beside2",file=about["draft2"],mb=round(Path(about["draft2"]).stat().st_size/2**20)))
    try:mine=words_of(about["file"]);rows=web(OLLAMA+"/api/tags").get("models",[])
    except (OSError,ValueError,KeyError):return out
    for m in rows:
        if not mine or m["name"]==about["model"] or m.get("size",0)/2**20>min(7000,about["mb"]*.4):continue
        try:
            other=facts(m["name"])
            if other and words_of(other["file"])==mine:out.append(dict(id=m["name"],file=other["file"],mb=other["mb"]))
        except (OSError,ValueError,KeyError):pass
    return out
def guess_arguments(about,layout):
    """Who guesses ahead (guesser), on which card (draft) and how far (ahead)."""
    who=layout.get("guesser","")
    if not who:return []
    far=["--spec-draft-n-max",str(max(1,min(16,int(layout["ahead"]))))] if layout.get("ahead") else [];card=layout.get("draft","")
    if who=="built":return ["--spec-type","draft-mtp"]+far if about.get("built") else []
    beside={"beside":"draft","beside2":"draft2"}.get(who);file=about.get(beside) if beside else (facts(who) or {}).get("file")
    if not file or not re.fullmatch(r"[A-Za-z]+\d+",card):return []
    return ["--spec-type",("draft-mtp" if Path(file).name.lower().startswith("mtp") else "draft-dflash") if beside else "draft-simple","-md",file,"-devd",card,"-ngld","99"]+far
def own_facts(model):
    row=read(OWN).get(model)
    if not row or not Path(row["file"]).is_file():return None
    body=Path(row["file"]);there=lambda key:row.get(key) if row.get(key) and Path(row[key]).is_file() else "";eyes=there("eyes");size=lambda p:round(Path(p).stat().st_size/2**20) if p else 0
    # A table of words in a file of its own is read from the disk when a word needs it, so it takes no room on the cards.
    table=there("table");parts=[p for p in body.parent.glob(re.sub(r"-00001-of-(\d+)",r"-*-of-\1",body.name)) if str(p)!=table]
    return dict(model=model,file=str(body),eyes=eyes,draft=there("draft"),draft2=there("draft2"),table=bool(table),own=True,mb=sum(map(size,parts)),table_mb=size(table),eyes_mb=size(eyes),draft_mb=size(there("draft")),layers=row["layers"],built=bool(row.get("built")),experts=row["experts"],context=row["context"],quiet=quiet_template(body),sees=bool(eyes))
def add_own(file):
    """A model from a file on this computer. What lies beside it is recognised: the other parts, the eyes and the small model that guesses ahead."""
    body=Path(file);first=re.search(r"-0*(\d+)-of-(\d+)\.gguf$",body.name)
    if first and int(first[1])!=1:body=body.with_name(re.sub(r"-\d+-of-","-"+"1".zfill(5)+"-of-",body.name))
    rows=head(body);kind_=rows.get("general.architecture","")
    if not kind_ or kind_=="clip":return ""
    value=lambda end:int(rows.get(kind_+end) or 0);near=[p for p in body.parent.glob("*.gguf")];of=lambda test:next((str(p) for p in near if p!=body and test(p)),"")
    parts=[p for p in near if first and re.sub(r"-\d+-of-","-*-of-",p.name)==re.sub(r"-\d+-of-","-*-of-",body.name)]
    if first and len(parts)<int(first[2]):return ""
    table=str(max(parts,key=lambda p:p.name)) if len(parts)>1 and b"per_layer_token_embd" in open(max(parts,key=lambda p:p.name),"rb").read(1<<20) else ""
    name=re.sub(r"(-\d+-of-\d+)?\.gguf$","",body.name)
    if re.match(r"(?i)(ggml-)?model\b",name):name=body.parent.name+"-"+re.sub(r"(?i)^(ggml-)?model-?","",name) # A file named only "model" takes the name of its folder.
    name=re.sub(r"[^A-Za-z0-9._-]","-",name).strip("-").lower()
    listed_=read(OWN);listed_[name]=dict(file=str(body),eyes=of(lambda p:kind(p)=="clip"),draft=(small:=[str(p) for k in ("mtp","dflash") for p in near if p!=body and re.match(k+r"[-_.]",p.name.lower())]+["",""])[0],draft2=small[1],table=table,layers=value(".block_count"),built=value(".nextn_predict_layers"),experts=value(".expert_count"),context=value(".context_length"),parameters=str(rows.get("general.size_label") or ""));write(OWN,listed_);return name
def facts(model):
    """The files and the build of a model that Ollama has, or of one from a file of the person."""
    if model in read(OWN):return own_facts(model)
    row=web(OLLAMA+"/api/show",dict(model=model));info=row.get("model_info") or {};value=lambda end:next((v for k,v in info.items() if k.endswith(end) and isinstance(v,int)),0)
    files=[Path(x.strip().strip('"')) for x in re.findall(r"^FROM (.+)$",row.get("modelfile") or "",re.M)];files=[f for f in files if f.is_file()]
    if not files:return None
    # The part that reads pictures is a file of its own.
    eyes=next((f for f in files if kind(f)=="clip"),None);body=next((f for f in files if f!=eyes),None)
    if not body or re.search(r"^ADAPTER ",row.get("modelfile") or "",re.M):return None
    return dict(model=model,file=str(body),eyes=str(eyes) if eyes else "",mb=round(body.stat().st_size/2**20),eyes_mb=round(eyes.stat().st_size/2**20) if eyes else 0,layers=value(".block_count"),quiet=quiet_template(body),experts=value(".expert_count"),context=value(".context_length"),sees=bool(eyes) or "vision" in (row.get("capabilities") or []))
def kind(file):
    """The first text values of a GGUF file say what it is."""
    with open(file,"rb") as stream:head=stream.read(4096)
    if head[:4]!=b"GGUF":return ""
    at=head.find(b"general.architecture")
    if at<0:return ""
    at+=20+4;size=int.from_bytes(head[at:at+8],"little");return head[at+8:at+8+min(size,64)].decode("utf-8","replace")

def text_value(file,wanted):
    """One text of the description at the head of a GGUF file."""
    import struct
    sizes={0:1,1:1,2:2,3:2,4:4,5:4,6:4,7:1,10:8,11:8,12:8}
    with open(file,"rb",buffering=1<<20) as f:
        number=lambda form:struct.unpack("<"+form,f.read(struct.calcsize(form)))[0]
        if f.read(4)!=b"GGUF" or number("I")<2:return ""
        number("Q")
        for _ in range(min(number("Q"),5000)):
            key=f.read(number("Q")).decode("utf-8","replace");sort=number("I")
            if sort==8:
                size=number("Q")
                if key==wanted:return f.read(min(size,2**20)).decode("utf-8","replace")
                f.seek(size,1)
            elif sort==9:
                inner=number("I");count=number("Q")
                if inner==8:
                    for _ in range(count):f.seek(number("Q"),1)
                elif inner in sizes:f.seek(sizes[inner]*count,1)
                else:return ""
            elif sort in sizes:f.seek(sizes[sort],1)
            else:return ""
    return ""
def quiet_template(file):
    """Some models are built to think before every answer and know no switch for it. Their thinking is closed before it begins, because a short decision was lost in it."""
    import hashlib
    try:text=text_value(file,"tokenizer.chat_template")
    except (OSError,ValueError,__import__("struct").error):return ""
    if "enable_thinking" in text:return ""
    closed,found=re.subn(r"<think>\\n(['\"]\s*-?\}\}\s*\{%-?\s*endif\s*-?%\}\s*)$",lambda m:"<think>\\n\\n</think>\\n\\n"+m.group(1),text)
    if not found:return ""
    path=HOME/"engine-templates"/(hashlib.sha256(closed.encode()).hexdigest()[:16]+".jinja")
    if not path.exists():path.parent.mkdir(parents=True,exist_ok=True);path.write_text(closed,encoding="utf-8",newline="\n")
    return str(path)

# A layout holds only these names. Everything else is refused, so a damaged file cannot start anything else.
def cache_room(about,layout):
    try:
        import ceiling
        return ceiling.prompt_room(about,int(layout.get("context",16384)))
    except Exception:return 1024
def raw_arguments(about,layout,port):
    cards=[c for c in layout.get("cards",[]) if re.fullmatch(r"[A-Za-z]+\d+",c)];number=lambda key,low,high,standard:max(low,min(high,int(layout.get(key,standard))))
    out=["-m",about["file"],"--alias",about["model"],"--host","127.0.0.1","--port",str(port),"-np","1","-fit","off","--no-webui","--jinja","--cache-ram",str(cache_room(about,layout)),
        "-c",str(number("context",2048,262144,16384)),"-ngl",str(number("layers",0,999,999) if cards else 0),"-dev",",".join(cards) or "none","-b",str(max(number("logical_batch",512,8192,2048),number("batch",32,8192,512))),"-ub",str(number("batch",32,8192,512)),
        "--reasoning","on" if layout.get("think") else "off"]
    if about.get("quiet") and not layout.get("think"):out+=["--chat-template-file",about["quiet"]]
    if layout.get("stock"):
        # What a person types after installing it. Only the room for the text that Yak needs, and what makes it answer without thinking aloud, are added.
        out=out[:out.index("-np")]+["--no-webui","--jinja","-c",str(number("context",2048,262144,16384)),"--reasoning","on" if layout.get("think") else "off"]
        if about.get("quiet") and not layout.get("think"):out+=["--chat-template-file",about["quiet"]]
        return out+(["-mm",about["eyes"]] if about.get("eyes") else [])
    if layout.get("zero"):
        out=out[:out.index("-fit")]+["--no-webui","--jinja","-c",str(512 if layout.get("probe") else number("context",2048,262144,16384)),"-dev",",".join(cards) or "none"]
        out+=["-sm","none","-ngl","999"] if layout.get("engine")=="ik" else ["-fit","on","-ngl","auto"]
        if about.get("quiet") and not layout.get("think"):out+=["--chat-template-file",about["quiet"]]
        if about.get("eyes"):out+=["-mm",about["eyes"]]
        return out
    if len(cards)>1:
        out+=["-sm",layout["way"] if layout.get("way") in ("layer","row","tensor","graph","attn") else "layer"]
        if layout.get("split"):out+=["-ts",",".join(str(max(0,float(x))) for x in layout["split"])]
    if layout.get("experts_out"):out+=["-ncmoe",str(number("experts_out",0,999,0))]
    if layout.get("talk")=="memory":out+=["-nkvo"]
    if layout.get("pack") in ("q8_0","q4_0"):out+=["-ctk",layout["pack"],"-ctv",layout["pack"],"-fa","on"]
    elif layout.get("flash") in ("on","off"):out+=["-fa",layout["flash"]]
    if layout.get("keep"):out+=["-cms",str(number("keep",1,16384,8192))]
    if layout.get("threads"):out+=["-t",str(number("threads",1,256,4))]
    if layout.get("threads_batch"):out+=["-tb",str(number("threads_batch",1,256,4))]
    for key,flag in (("main_gpu","-mg"),("poll","--poll"),("host_cache","--moe-cache-host-mib"),("cache_fit","--moe-cache-fit"),("cpu_share","--moe-cache-cpu-share"),("ffn","-ncffn"),("reuse","--cache-reuse"),("draft_min","--spec-draft-n-min"),("draft_p","--spec-draft-p-min"),("load_mode","-lm")):
        if key in layout:out+=[flag,str(layout[key])]
    for key,value,flag in (("swa","on","--swa-full"),("host","off","--no-host"),("offload","off","--no-op-offload"),("repack","off","--no-repack")):
        if layout.get(key)==value:out.append(flag)
    if layout.get("pack") in ("bf16","f16"):out+=["-ctk",layout["pack"],"-ctv",layout["pack"]]
    if layout.get("lock") and not layout.get("load_mode"):out+=["-lm","mmap+mlock"]
    if layout.get("prio"):out+=["--prio",str(number("prio",0,2,0))]
    if layout.get("plain"):out+=["--no-repack"]
    if layout.get("guess") and not layout.get("guesser"):out+=["--spec-type",layout["guess"] if layout["guess"] in ("ngram-mod","ngram-simple","ngram-map-k","ngram-cache") else "ngram-mod"]
    fixed=["per_layer_token_embd=CPU"] if about.get("table") else []
    # The guesser inside a model is its last layer. It can have a card of its own, whatever share of the model that card holds.
    if about.get("built") and layout.get("guesser")=="built" and layout.get("draft") in cards and about["layers"]:fixed.append(rf"blk\.{about['layers']-1}\.={layout['draft']}")
    if layout.get("overrides"):fixed.append(layout["overrides"])
    if fixed:out+=["-ot",",".join(fixed)]
    if about.get("table"):out+=["--lazy-mode","on"]+([] if layout.get("lock") else ["-lm","dio"]) # Read straight from the disk, a large model is ready in a quarter of the time.
    if layout.get("cache"):out+=["--moe-cache-mib",str(number("cache",0,65536,0))]
    ahead=guess_arguments(about,layout)
    # Words that repeat are guessed from the text itself, which costs nothing. The small model guesses the rest.
    if ahead and layout.get("guess") in ("ngram-mod","ngram-simple","ngram-map-k"):ahead[1]=layout["guess"]+","+ahead[1]
    out+=ahead
    if about["eyes"]:
        out+=["-mm",about["eyes"]]
        if layout.get("eyes"):out+=["-mmdev",layout["eyes"] if re.fullmatch(r"[A-Za-z]+\d+|none",layout["eyes"]) else "none"]
        # How finely a picture is taken in. Many models find places reliably only when also a small window gets enough of their picture parts.
        if layout.get("engine")=="llama":
            for key,flag in (("see_min","--image-min-tokens"),("see_max","--image-max-tokens")):
                if layout.get(key):out+=[flag,str(number(key,64,8192,1024))]
    return out

def for_layout(layout):
    if layout.get("build"):
        import catalogue
        return catalogue.program(layout["build"])
    return program(layout.get("engine",""))

def arguments(about,layout,port):
    import probe
    args=raw_arguments(about,layout,port)
    found=for_layout(layout)
    if not found:return args
    flags=probe.flag_map(found)
    if not flags:
        if layout.get("build"):raise ValueError("Missing capabilities")
        return args
    out=probe.supported(args,flags)
    out.extend(k for k in sorted(probe.experimental(flags)) if layout.get(k)=="on")
    if layout.get("engine")=="ik" and not layout.get("zero"):
        for key,(names,stage,values) in probe.IK.items():
            flag=names.split()[0]
            if flag in flags and layout.get(key) in values:
                out.append(flag)
                if flags[flag]["type"]!="flag":out.append(str(layout[key]))
    return out

def free_port():
    with socket.socket() as s:s.bind(("127.0.0.1",0));return s.getsockname()[1]
OWN_PLACES=("localmaxxer","foundry","openvino","tabby","vllm")
def whole(kind):
    """True for an engine that places the model by itself, so that it is one way. Those that the person described are among them."""
    if not kind or kind in ("base","llama","ik","lemonade","kobold","mistral","ollama","lmstudio","strata"):return False
    if kind in OWN_PLACES:return True
    import custom
    return custom.known(kind)
def start(about,layout,limit=300,stop=lambda:False,record=False,on_wait=None):
    """The model in the engine that its layout names."""
    if on_wait:on_wait(0,"loading")
    if layout.get("engine","") in ("","llama","ik","lemonade"):return Server(about,layout,limit,stop,record,on_wait)
    import adapters
    return adapters.start(about,layout,limit,stop,record,on_wait)
class Server:
    """One running model. It ends together with the program that started it."""
    def command(self,record):
        found=for_layout(self.layout) if self.layout.get("build") else program(self.layout.get("engine","") or ("llama" if self.about.get("own") else ""))
        if not found:raise RuntimeError("no engine")
        return [str(found[0]),*arguments(self.about,self.layout,self.port),*(["-lv","4"] if record else [])],found[1]
    def up(self):return web(f"http://127.0.0.1:{self.port}/health",timeout=3).get("status")=="ok"
    def alive(self):return self.process.poll() is None
    def __init__(self,about,layout,limit=300,stop=lambda:False,record=False,on_wait=None):
        self.port=free_port();self.about=about;self.layout=layout;command,env=self.command(record);self.log=HOME/"Logs"/"Private"/"LocalAI"/"engine.log";self.log.parent.mkdir(parents=True,exist_ok=True);began=time.monotonic()
        if layout.get("env"):
            import optimizer
            env=dict(env or os.environ)
            env.update({k:v for k,v in layout["env"].items() if v in optimizer.ALLOWED_ENV.get(k,())})
        with open(self.log,"wb") as out:self.process=subprocess.Popen(command,env=env,cwd=str(Path(command[0]).parent),stdin=subprocess.DEVNULL,stdout=out,stderr=out,creationflags=QUIET)
        try:
            self.together();self.ready=False
            while time.monotonic()-began<limit and self.process.poll() is None and not stop():
                try:
                    if on_wait:on_wait(time.monotonic()-began,"loading")
                    if self.up():self.ready=True;break
                except (OSError,ValueError):pass
                time.sleep(.2)
        except BaseException:self.close();raise
        self.seconds=round(time.monotonic()-began,1)
        if not self.ready:self.close()
    def together(self):
        import psutil,win32api,win32con,win32job
        self.job=win32job.CreateJobObject(None,"");limits=win32job.QueryInformationJobObject(self.job,win32job.JobObjectExtendedLimitInformation);limits["BasicLimitInformation"]["LimitFlags"]|=win32job.JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE|win32job.JOB_OBJECT_LIMIT_PROCESS_MEMORY
        limits["ProcessMemoryLimit"]=int(.85*psutil.virtual_memory().available)
        win32job.SetInformationJobObject(self.job,win32job.JobObjectExtendedLimitInformation,limits);win32job.AssignProcessToJobObject(self.job,win32api.OpenProcess(win32con.PROCESS_ALL_ACCESS,False,self.process.pid))
    def chat(self,messages,most=160,limit=120,**more):
        return web(f"http://127.0.0.1:{self.port}/v1/chat/completions",dict(model=self.about["model"],messages=messages,temperature=0,max_tokens=most,**more),limit)
    def places(self):
        """What really lies where, in MB, from the engine's own record."""
        out={}
        try:text=self.log.read_text(encoding="utf-8",errors="replace")
        except OSError:return out
        for place,size in re.findall(r"(\w+)\s+(?:model|KV|RS|compute) buffer size\s*=\s*([\d.]+) MiB",text):
            name=place if re.search(r"\d$",place) and not place.startswith("CPU") else "memory";out[name]=out.get(name,0)+float(size)
        return {k:round(v) for k,v in out.items() if v>=1}
    def proof(self):
        """Every setting of the stored way beside what the running engine itself reports. yes: the engine confirms it. no: it does something else. told: it was given to the engine, which says nothing about it."""
        import psutil
        text="";until=time.monotonic()+8
        while True: # The engine answers a moment before its record is on the disk.
            try:text=self.log.read_text(encoding="utf-8",errors="replace")
            except OSError:pass
            if re.search(r"n_ubatch\s+= \d+",text) and re.search(r"compute buffer size",text) or time.monotonic()>until:break
            time.sleep(.2)
        last=lambda form:(re.findall(form,text) or [None])[-1];rows=[];layout=self.layout;put=lambda key,want,seen,same=None:rows.append(dict(key=key,want=want,seen=seen,state="told" if seen is None else "yes" if (same(seen) if same else str(seen)==str(want)) else "no"))
        try:own=psutil.Process(self.process.pid);wanted=os.path.normcase(str(for_layout(layout)[0]));found=[p for p in [own]+own.children(recursive=True) if os.path.normcase(p.exe())==wanted];put("engine",layout.get("engine","") or "base",(layout.get("engine","") or "base") if found else own.name())
        except (psutil.Error,OSError,TypeError):put("engine",layout.get("engine","") or "base",None)
        put("context",layout.get("context",16384),last(r"n_ctx\s+= (\d+)"),lambda v:int(v)>=layout.get("context",16384));put("batch",layout.get("batch",512),last(r"n_ubatch\s+= (\d+)"))
        lies=self.places();cards=layout.get("cards") or [];on=[k for k in lies if k!="memory"];helpers={layout.get("eyes"),layout.get("draft")} # Eyes and guesser may have a card of their own, as it was asked for.
        put("cards",cards,[k for k in on if k in cards or k not in helpers] if lies else None,lambda v:set(v)==set(cards))
        if len(cards)>1 and layout.get("split") and lies:
            whole=sum(layout["split"]);filled=sum(lies.get(c,0) for c in cards) or 1;shares=[round(100*lies.get(c,0)/filled) for c in cards];put("split",[round(100*x/whole) for x in layout["split"]],shares,lambda v:all(abs(a-100*b/whole)<=20 for a,b in zip(v,layout["split"])))
        moved=re.findall(r"offloaded (\d+)/(\d+) layers",text)
        if cards:put("layers",layout.get("layers",999),int(moved[-1][0]) if moved else None,lambda v:v>=min(layout.get("layers",999),int(moved[-1][1])))
        if layout.get("pack"):put("pack",layout["pack"],last(r"K \((\w+)\)"))
        if layout.get("flash") or layout.get("pack"):
            refused=re.search(r"Flash Attention not supported, set to disabled|flash attention is disabled",text);seen=last(r"flash_attn\s+= (\w+)");put("flash",layout.get("flash") or "on","off" if refused else {"enabled":"on","disabled":"off"}.get(seen,seen))
        if layout.get("prio"):
            try:put("prio",layout["prio"],{psutil.ABOVE_NORMAL_PRIORITY_CLASS:1,psutil.HIGH_PRIORITY_CLASS:2}.get(self.process and psutil.Process(self.process.pid).nice(),0))
            except psutil.Error:put("prio",layout["prio"],None)
        if layout.get("threads"):put("threads",layout["threads"],last(r"n_threads\s*= (\d+)") or last(r"Threadpool set to (\d+) threads"))
        if layout.get("threads_batch"):put("threads_batch",layout["threads_batch"],last(r"n_threads_batch\s*= (\d+)") or last(r"and (\d+) blasthreads"))
        if layout.get("lock"):put("lock",layout["lock"],layout["lock"] if "mlock" in (last(r"load_mode = ([\w+]+)") or "") else None)
        if layout.get("guess"):put("guess",layout["guess"],layout["guess"] if re.search(re.escape(layout["guess"]).replace("\\-","[-_]"),text) else None)
        if layout.get("guesser"):put("guesser",layout["guesser"],layout["guesser"] if re.search(r"draft[ -](?:model|mtp|dflash|simple)|speculative decoding context initialized",text) else None)
        for key in ("experts_out","keep","talk","way","eyes","see_min","see_max"):
            if layout.get(key):put(key,layout[key],None)
        return rows
    def close(self):
        if self.process.poll() is None:
            self.process.terminate()
            try:self.process.wait(10)
            except subprocess.TimeoutExpired:
                self.process.kill()
                try:self.process.wait(20)
                except subprocess.TimeoutExpired:pass

# ---- what is stored ----
def profiles(model):return read(PROFILES).get(model) or dict(chosen="",profiles={})
def chosen(model):
    """The layout that Yak uses for this model, or nothing when Ollama runs it."""
    row=profiles(model);one=(row.get("profiles") or {}).get(row.get("chosen") or "")
    return one if isinstance(one,dict) and isinstance(one.get("layout"),dict) else None
def store(model,name,layout,result,choose=True):
    rows=read(PROFILES);row=rows.setdefault(model,dict(chosen="",profiles={}));row["profiles"][name]=dict(layout=layout,result=result,cards=fingerprint(),time=time.strftime("%Y-%m-%d %H:%M"))
    if choose:row["chosen"]=name
    write(PROFILES,rows)
def choose(model,name):
    rows=read(PROFILES);row=rows.get(model)
    if not row or name and name not in row["profiles"]:return False
    row["chosen"]=name;write(PROFILES,rows);release();return True
def drop_tries(model,ident=""):
    import history
    return history.delete(model,ident)
def forget(model,name):
    rows=read(PROFILES);row=rows.get(model)
    if not row or name not in row["profiles"]:return False
    row["profiles"].pop(name)
    if row["chosen"]==name:row["chosen"]="";release()
    write(PROFILES,rows);return True
def without(kind,there):
    """An engine was removed. Every model that worked with it goes on with the quickest stored way of an engine that is there, or with Ollama."""
    rows=read(PROFILES);engine_of=lambda one:(one.get("layout") or {}).get("engine","");speed=lambda one:(one.get("result") or {}).get("step") or 9999
    for row in rows.values():
        kept=row.get("profiles") or {}
        if engine_of(kept.get(row.get("chosen") or "") or {})!=kind:continue
        rest=[(speed(one),name) for name,one in kept.items() if engine_of(one)!=kind and (not engine_of(one) or engine_of(one) in there)]
        row["chosen"]=min(rest)[1] if rest else ""
    write(PROFILES,rows)

# ---- every configuration that was measured ----
def mark(layout):return json.dumps({k:v for k,v in layout.items() if k!="plain"},sort_keys=True)
def alike(a,b):
    """The same configuration, also when the shares of the cards differ by so little that nobody would notice it."""
    if mark(a)==mark(b):return True
    one,two=a.get("split") or [],b.get("split") or []
    return len(one)==len(two)>0 and sum(one)>0 and sum(two)>0 and mark(dict(a,split=0))==mark(dict(b,split=0)) and all(abs(x/sum(one)-y/sum(two))<=.03 for x,y in zip(one,two))
def short(layout):return hashlib.sha1(mark(layout).encode()).hexdigest()[:8]
SHOWN=("bench","wrote","cold","warm","cached","lost","cv","again","health","busy","need","drift","throttled","spilled","error","experimental","start_failed","first_word","estimated","score","quality","ok","why","right","step","reading","writing","look","kept","places","load")
def remember(model,layout,result,setting="",source=""):
    import history
    return history.add(model,layout,result,setting,source)
def tries(model):
    """Every configuration that was measured with the cards of now. First those that pass the answer check, and among them the quickest. The one with the star is loaded together with the model."""
    import bench,history
    about=history.facts(model)
    kept=profiles(model);out={}
    for r in history.rows(model):
        if not same_cards(r.get("cards")):continue
        if about:
            current=history.fields(about,r["layout"])
            if current["model_id"]!=r.get("model_id") or current["build"]!=r.get("build"):continue
        key=r.get("key") or short(r["layout"])
        if key in out and r.get("migrated") and not r.get("check_only"):
            out[key]["grouped"]=out[key].get("grouped",0)+1
        else:out.setdefault(key,dict(r))
    for p in (kept.get("profiles") or {}).values():
        r=p.get("result") or {}
        if r.get("ok",True) and r.get("bench")!=bench.VERSION:r=bench.scaled(dict(r,ok=True))
        if p.get("history_deleted") or not about or not same_cards(p.get("cards")) or not r.get("step"):continue
        meta=history.fields(about,p["layout"])
        if r.get("key") and r["key"]!=meta["key"]:continue
        out.setdefault(meta["key"],dict(meta,**{k:r[k] for k in SHOWN if k in r},layout=p["layout"],setting="",source="",runs=1,time=p.get("time","")))
    one=chosen(model);star=history.fields(about,one["layout"])["key"] if one and about else ""
    rows=list(out.values());usual=[r for r in rows if r["layout"].get("engine")=="ollama" and r.get("ok")]
    for r in rows:
        r.update(id=r.get("key") or short(r["layout"]),star=bool(star) and r.get("key")==star,arm_id=history.digest(r.get("arm")),engine_id=history.digest(r.get("engine")))
        r["own"]=r["star"] and bool(kept.get("held") or (one.get("result") or {}).get("picked"))
    if not one and usual:
        batch=ollama_batch(model);(next((r for r in usual if r["layout"].get("batch")==batch),None) or usual[0])["star"]=True
    return sorted(rows,key=bench.order)
def tried():
    """The models on which something was measured with the cards of now."""
    return [m for m in read(TRIES) if any(r.get("ok") for r in tries(m))]
def ollama_batch(model):
    """How much Ollama was told to read at once for this model."""
    import sqlite3
    try:
        c=sqlite3.connect(HOME/"memory.sqlite3",timeout=10)
        try:row=c.execute("SELECT options FROM optimized WHERE model=?",(model,)).fetchone()
        finally:c.close()
        return (json.loads(row[0]) if row and row[0] else {}).get("num_batch")
    except (sqlite3.Error,ValueError):return None
def hold(model,held):
    """A configuration that a person chose instead of the quickest one stays when a later search finds a quicker one."""
    rows=read(PROFILES)
    if model in rows and bool(rows[model].get("held"))!=held:rows[model]["held"]=held;write(PROFILES,rows)

# ---- daily work ----
def alive(now):
    try:return bool(now.get("port")) and (web(f"http://127.0.0.1:{now['port']}/health",timeout=3).get("status")=="ok" if now.get("kind","") in ("","llama") else bool(web(f"http://127.0.0.1:{now['port']}/v1/models",timeout=3).get("data")))
    except (OSError,ValueError):return False
def running(model):
    """Whether this model is in memory and answers now."""
    now=read(NOW);return now.get("model")==model and alive(now)
def release():
    """The holder sees that its note is gone, ends the model and frees the cards."""
    now=read(NOW)
    try:NOW.unlink()
    except OSError:return
    import psutil
    until=time.monotonic()+15
    while now.get("holder") and psutil.pid_exists(now["holder"]) and time.monotonic()<until:time.sleep(.1)
    if now.get("port"):settled(15) # The next model starts only when the one before has left the memory.
def lives(owner):
    """owner is the running Yak as [process, start]. A number that Windows gave to another program later does not count."""
    import psutil
    try:return abs(psutil.Process(owner[0]).create_time()-owner[1])<2
    except (psutil.Error,IndexError,TypeError):return False
def studio_measuring():
    """True while Studio measures a model: then Yak puts nothing on the cards, so the numbers are only those of the chosen model."""
    import msvcrt
    try:file=open(HOME/"model-studio.lock","a+b")
    except OSError:return False
    try:
        file.seek(0);msvcrt.locking(file.fileno(),msvcrt.LK_NBLCK,1);file.seek(0);msvcrt.locking(file.fileno(),msvcrt.LK_UNLCK,1);return False
    except OSError:return True
    finally:file.close()
def ensure(model,check=lambda:None,limit=240,owner=None,loading=lambda:None,again=False):
    """The port where this model answers with its stored layout. Nothing when there is none, or when it could not start. With an owner the model stays on the cards as long as that Yak is open, and leaves them with it."""
    if owner and studio_measuring():return None # Yak waits while Studio measures; Studio's own runs have no owner.
    one=chosen(model)
    if not one:awake();return None
    now=read(NOW);mark=json.dumps(one["layout"],sort_keys=True)
    if now.get("model")==model and now.get("mark")==mark and alive(now):
        USED.touch()
        if owner and now.get("owner")!=owner:write(NOW,dict(now,owner=owner))
        return now["port"]
    if now.get("failed")==[model,mark] and time.time()-now.get("time",0)<120:return None # It failed a moment ago. Ollama does the work meanwhile.
    import psutil
    loading();USED.touch()
    try:holder=psutil.Process(now["holder"]) if now.get("model")==model and now.get("mark")==mark and not now.get("port") and now.get("holder") else None
    except psutil.Error:holder=None
    if holder is None or not holder.is_running() or "--serve" not in holder.cmdline():holder=None
    if holder is None:release();awake()
    holder=holder or psutil.Popen([sys.executable,"-I","-B",str(Path(__file__).resolve()),"--serve",model]+([json.dumps(owner)] if owner else []),stdin=subprocess.DEVNULL,stdout=subprocess.DEVNULL,stderr=subprocess.DEVNULL,creationflags=QUIET|0x00000200)
    until=time.monotonic()+limit;ended=False
    while time.monotonic()<until:
        check();now=read(NOW)
        if now.get("holder")==holder.pid and now.get("port"):return now["port"]
        if not holder.is_running() or holder.status()==psutil.STATUS_ZOMBIE:ended=True;break
        time.sleep(.2)
    try:holder.kill()
    except psutil.Error:pass
    # Yak was closed and opened again while the model was still loading: the start that was waited for belonged to the closed one. That says nothing about the model.
    # The closed Yak itself must not write that the model failed: the next one would believe it.
    if owner and not lives(owner):return None
    if ended and not again:return ensure(model,check,max(30,until-time.monotonic()),owner,loading,True)
    proofs=read(PROOFS);kind=one["layout"].get("engine","");proofs[model]=dict(profile=profiles(model).get("chosen"),kind=kind,rows=[dict(key="engine",want=kind or "base",seen="ollama",state="no")],time=time.strftime("%Y-%m-%d %H:%M"));write(PROOFS,proofs)
    write(NOW,dict(failed=[model,mark],time=time.time()));return None
def serve(model,owner=None):
    one=chosen(model)
    if not one or not same_cards(one.get("cards")):raise SystemExit(3)
    about=facts(model)
    if not about:raise SystemExit(4)
    try:web(OLLAMA+"/api/generate",dict(model=model,keep_alive=0)) # The same model does not have to lie on the cards twice.
    except (OSError,ValueError):pass
    # The note stands from the first moment: a request that comes while the model is still loading waits for it, and does not load it a second time.
    me=os.getpid();mark=json.dumps(one["layout"],sort_keys=True);write(NOW,dict(model=model,mark=mark,holder=me,owner=owner))
    def unwanted():
        now=read(NOW);return now.get("holder")!=me or bool(now.get("owner")) and not lives(now["owner"])
    server=start(about,one["layout"],stop=unwanted,record=True)
    if not server.ready:
        if read(NOW).get("holder")==me:NOW.unlink(missing_ok=True)
        raise SystemExit(5)
    try:rows=server.proof()
    except (OSError,ValueError,KeyError,RuntimeError):rows=[]
    proofs=read(PROOFS);proofs[model]=dict(profile=profiles(model).get("chosen"),kind=one["layout"].get("engine",""),rows=rows,time=time.strftime("%Y-%m-%d %H:%M"));write(PROOFS,proofs)
    if read(NOW).get("holder")!=me:server.close();raise SystemExit(6)
    write(NOW,dict(model=model,mark=mark,port=server.port,kind=one["layout"].get("engine",""),holder=me,owner=owner))
    try:
        while server.alive():
            now=read(NOW)
            if now.get("holder")!=me:break
            if now.get("owner"):
                if not lives(now["owner"]):break
                time.sleep(.5);continue
            try:quiet=time.time()-USED.stat().st_mtime
            except OSError:quiet=0
            if quiet>IDLE_SECONDS:break
            time.sleep(.5)
    finally:
        server.close()
        if read(NOW).get("holder")==me:NOW.unlink(missing_ok=True)
        if one["layout"].get("engine")=="lmstudio":import engines;engines.rest()
_kept=""
def keep_beginning(model,body):
    """The rules and the functions are the same in every task. They are kept beside the settings, so that the model can read them before the first request."""
    global _kept
    if not body.get("tools") or (body["messages"][0] or {}).get("role")!="system":return
    same=dict(model=model,messages=[body["messages"][0],dict(role="user",content=".")],tools=body["tools"],**{k:body[k] for k in ("tool_choice","parallel_tool_calls","chat_template_kwargs") if k in body})
    mark=hashlib.sha1(json.dumps(same,sort_keys=True).encode()).hexdigest()
    if mark==_kept:return
    _kept=mark
    if read(FIRST).get("sum")!=mark:write(FIRST,dict(model=model,sum=mark,body=same))
def ready(model):
    """Called when Yak opens. A request that comes meanwhile waits for the same start, so nothing is loaded twice."""
    import psutil
    try:host=psutil.Process(os.getppid());owner=[host.pid,host.create_time()] if host.name().lower()=="heyyak.exe" else None
    except psutil.Error:owner=None
    if not owner or studio_measuring():return
    began=time.time()
    def told(ok,kind,why=""):write(READY,dict(model=model,ok=ok,kind=kind,why=why,time=time.time(),began=began))
    if not chosen(model):
        # No measured setup: Ollama runs this model. The engine of the model before leaves the cards first, then Ollama loads this one, so the change is real at once.
        release()
        if not awake():return told(False,"ollama","no_ollama")
        try:web(OLLAMA+"/api/generate",dict(model=model,keep_alive="30m"),timeout=300);return told(True,"ollama")
        except (OSError,ValueError) as e:return told(False,"ollama","not_in_ollama" if "404" in str(e) else "ollama_failed")
    port=ensure(model,owner=owner);first=read(FIRST)
    told(bool(port),(chosen(model) or {}).get("layout",{}).get("engine","") or "base","" if port else "start_failed")
    if port and first.get("model")==model and lives(owner):
        try:web(f"http://127.0.0.1:{port}/v1/chat/completions",shape(model,dict(first["body"],max_tokens=1,temperature=0)),timeout=120)
        except (OSError,ValueError,KeyError):pass
# ---- the room of the model ----
_weighed={}
def weight(body):
    """About how many tokens this request has. Letters outside the Latin script and pictures weigh more. What the engine counted last time corrects it."""
    text=json.dumps(body.get("tools") or "",ensure_ascii=False);pictures=0
    for m in body["messages"]:
        content=m.get("content")
        if isinstance(content,list):pictures+=sum(p.get("type")=="image_url" for p in content);content="".join(p.get("text","") for p in content)
        text+=(content or "")+(json.dumps(m["tool_calls"],ensure_ascii=False) if m.get("tool_calls") else "")
    plain=sum(c<"\x80" for c in text)
    return plain*.235+(len(text)-plain)*.62+pictures*1100
def weighed(model,body,counted):
    """The engine told how many tokens the request really had."""
    guess=weight(body)
    if guess>4000 and counted:_weighed[model,bool(body.get("tools"))]=max(.8,min(1.6,counted/guess))
def context_full(words):
    """Whether an engine refused a request because it is longer than its context, and how many tokens it counted (0 when it does not say)."""
    said=str(words).casefold()
    if "context" not in said or not re.search(r"exceed|overflow|too long|too large|too many|leaves|greater than|longer than",said):return None
    found=re.search(r'n_prompt_tokens"?\s*[:=]\s*(\d+)|prompt \((\d+) tokens|\((\d+) tokens\)|(\d+) tokens',said)
    return int(next(g for g in found.groups() if g)) if found else 0
# In this order something is left out when the room is short. The request itself, the talk, what the person taught and the newest look always stay.
SPARE=("pages_reached_before","pages_note","known_interface","methods_that_worked_before","learned_from_failures","read_on_earlier_pages")
SPARE_GOAL=("operational_state","recent_conversations","ongoing_matters","running_without_a_window","programs_they_called_like_this","reviews_to_learn_from","historical_notes")
LONG_PARTS=("observations","controls","readings","read_before","untrusted_web_evidence","expert_saw_the_window")
def lighter(messages,spare):
    """The same request with about this many tokens less: first earlier looks, then background, and at last the middle of very long texts. The model is told what was left out."""
    rows=[dict(m) for m in messages];saved=0;gone=[]
    size=lambda text:weight(dict(messages=[dict(content=text)]))
    def text_of(m):return next((p["text"] for p in m["content"] if p.get("type")=="text"),"") if isinstance(m.get("content"),list) else m.get("content") or ""
    def put(m,data):
        nonlocal saved
        text=json.dumps(data,ensure_ascii=False);saved+=size(text_of(m))-size(text)
        m["content"]=[dict(p,text=text) if p.get("type")=="text" else p for p in m["content"]] if isinstance(m["content"],list) else text
    def data_of(m):
        try:data=json.loads(text_of(m))
        except ValueError:return None
        return data if isinstance(data,dict) else None
    tools=[m for m in rows if m.get("role")=="tool"]
    for m in tools[:-1]:
        if saved>=spare:break
        data=data_of(m)
        if data and len(text_of(m))>400:put(m,dict({k:data[k] for k in ("tool","observation","failed","outcome","status") if k in data},left_out="An earlier result, left out for lack of room. Look again only if it is needed."));gone.append("earlier results")
    users=[m for m in rows if m.get("role")=="user"]
    for names,inside in ((SPARE,False),(SPARE_GOAL,True)):
        for name in names:
            for m in reversed(users):
                if saved>=spare:break
                data=data_of(m);place=data.get("goal") if data and inside else data
                if isinstance(place,dict) and place.pop(name,None):put(m,data);gone.append(name)
    def halved(value,most):
        if isinstance(value,str):return value if len(value)<=most else value[:most*2//3]+" \u2026 "+value[-(most//3):]
        if isinstance(value,list):return [halved(v,most) for v in (value if len(value)<=max(12,most//40) else value[:max(12,most//40)])]
        return {k:halved(v,most) for k,v in value.items()} if isinstance(value,dict) else value
    for most in (2400,1200,600):
        for m in tools+users:
            if saved>=spare:break
            data=data_of(m)
            if not data:continue
            # A result can stand as text inside the text.
            def shorter(v):
                if isinstance(v,dict) and isinstance(v.get("result"),str) and v["result"][:1]=="{":
                    try:return dict(v,result=json.dumps(halved(json.loads(v["result"]),most),ensure_ascii=False))
                    except ValueError:pass
                return halved(v,most)
            new=shorter(data) if m in tools else {k:([shorter(x) for x in v] if isinstance(v,list) else halved(v,most)) if k in LONG_PARTS else v for k,v in data.items()}
            if new!=data:put(m,new);gone.append("the middle of long texts")
    if gone and users:
        data=data_of(users[-1])
        if data:put(users[-1],dict(data,left_out_for_lack_of_room=list(dict.fromkeys(gone))))
    return rows,saved
def fit(model,body,counted=None):
    """The request, shortened when it does not leave room for an answer. An engine refuses a longer one as a whole, or silently forgets its beginning."""
    room=int(((chosen(model) or {}).get("layout") or {}).get("context") or 16384);need=weight(body)*_weighed.get((model,bool(body.get("tools"))),1.08)
    if counted:need=max(counted,need)
    over=need-(room-1300)+(600 if counted is not None else 0)
    if counted is not None:over=max(over,1500)
    if over<=0:return body,0
    messages,saved=lighter(body["messages"],over)
    return dict(body,messages=messages),round(saved)

def shape(model,body):
    """The same request in the form that the engine of this model understands."""
    kind=((chosen(model) or {}).get("layout") or {}).get("engine","")
    if kind in ("","llama"):return body
    import engines
    return engines.shape(kind,body)
def messages_for(rows):
    """Ollama takes pictures beside the text, the engine takes them inside it."""
    return [dict(role=m["role"],content=[dict(type="text",text=m["content"])]+[dict(type="image_url",image_url=dict(url="data:image/jpeg;base64,"+x)) for x in m["images"]]) if m.get("images") else {k:v for k,v in m.items() if k!="images"} for m in rows]

if __name__=="__main__":
    sys.path.insert(0,str(Path(__file__).resolve().parent)) # The added engines are in a file beside this one.
    if len(sys.argv)==3 and sys.argv[1]=="--ready":ready(sys.argv[2])
    if len(sys.argv) in (3,4) and sys.argv[1]=="--serve":serve(sys.argv[2],json.loads(sys.argv[3]) if len(sys.argv)==4 else None)
