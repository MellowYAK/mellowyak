# User-facing text must use translation keys only, including English. Edit language resources first.
"""The model studio for models on this computer: what is installed, what fits, how fast it can run here, and the settings that Yak then uses.

models.py --list                                   this computer and the installed models
models.py --search WORDS                           models of the public Ollama library, with what fits this computer
models.py --get MODEL                              download one model through Ollama
models.py --speed MODEL [--rounds 3] [--web]       measure, search for faster settings in rounds, confirm, store
models.py --speed MODEL --scope auto|one_card|cards|cards_ram|cpu [--cards CUDA1,CUDA0] [--per-way 10 | --adaptive --most 30]
models.py --advise MODEL                           what this computer has, the ways worth comparing and how many tries; no model is loaded
models.py --share MODEL --name fast --file FILE    a profile for other people, without anything personal
models.py --take FILE                              a profile of somebody else, to compare and to try
models.py --standard MODEL                         back to the settings before
models.py --set MODEL --values num_ctx=24576,temperature=0   settings by hand; an empty value removes one
models.py --use MODEL | --use-cloud MODEL          the model that Yak works with
One JSON line for each event on stdout. "stop" on stdin ends it. Nothing is deleted here."""
import argparse,itertools,json,os,re,sqlite3,statistics,subprocess,sys,threading,time,urllib.error,urllib.request
from pathlib import Path
sys.path.insert(0,str(Path(__file__).resolve().parent))
import bench,improve,ceiling,contest,custom,engine,health,engines,exam,studio,tuner,history
import hardware as devices
import planner,catalogue,optimizer,adapters
HOME=exam.HOME;stopping=exam.stopping
_output=threading.RLock()
def say(**row):
    with _output:exam.say(**row)

class Live:
    def __init__(self):
        self.done=threading.Event()
        self.info=dict(arm="",devices=[],number=0,of=0)
        self.phase("preparing")
        self.thread=threading.Thread(target=self.pulse,daemon=True)
        self.thread.start()
    def pulse(self):
        while not self.done.wait(1.5):self.emit()
    def emit(self):
        with _output:
            elapsed=int(time.monotonic()-self.since)
            say(event="speed_phase",seconds=elapsed,**self.info)
    def phase(self,name,**fields):
        with _output:
            if self.info.get("phase")!=name or name not in ("busy","idle","power","voice","preparing_engine"):self.since=time.monotonic()
            self.info.pop("of_seconds",None)
            self.info.update(phase=name,**fields)
            self.emit()
    def close(self):
        self.done.set()
        self.thread.join()

def unchanged(*args,**kwargs):pass

SERVER="http://127.0.0.1:11434"
# What a request of Yak really needs: its rules, the screen and the last steps.
NEEDED_CONTEXT=24576;SEEN=HOME/"model-sight.json"

def ask(path,body=None,timeout=20):
    data=None if body is None else json.dumps(body).encode()
    with urllib.request.urlopen(urllib.request.Request(SERVER+path,data,{"Content-Type":"application/json"}),timeout=timeout) as reply:return json.loads(reply.read())
def running():
    try:ask("/api/version",timeout=3);return True
    except (OSError,ValueError):return False
def hardware():
    import psutil
    memory=psutil.virtual_memory();out=dict(cpu=psutil.cpu_count(logical=False) or 1,threads=psutil.cpu_count() or 1,ram_gb=round(memory.total/2**30,1),ram_free_gb=round(memory.available/2**30,1),card="",card_gb=0.0,card_free_gb=0.0,all_gb=0.0)
    try:
        rows=subprocess.run(["nvidia-smi","--query-gpu=name,memory.total,memory.free","--format=csv,noheader,nounits"],capture_output=True,text=True,timeout=8,creationflags=0x08000000).stdout.strip().splitlines()
        cards=[[x.strip() for x in r.split(",")] for r in rows];best=max(cards,key=lambda r:float(r[1]));out.update(card=best[0],card_gb=round(float(best[1])/1024,1),card_free_gb=round(float(best[2])/1024,1),all_gb=round(sum(float(c[1]) for c in cards)/1024-.9*(len(cards)-1),1))
    except (OSError,ValueError,IndexError,subprocess.SubprocessError):pass
    found=engine.program();out["cards"]=[dict(id=c["id"],name=c["name"],gb=round(c["total"]/1024,1)) for c in found[2]] if found else []
    return out
def fit(size_gb,pc):
    """Where a model of this size would run. A little room stays for the conversation itself and for Windows."""
    room=max(pc["card_gb"],pc["all_gb"]) # Several cards hold one model together.
    if room and size_gb*1.1+1.2<=room:return "card"
    if size_gb*1.1+1.2<=room+pc["ram_gb"]*.6:return "shared" if room else "memory"
    return "too_big"
def known_of(name):
    """What was stored and measured for a model, the same for every model wherever it came from."""
    rows=marked_tries(name)
    about=history.facts(name) or {}
    active=(engine.chosen(name) or {}).get("layout",{}).get("engine","llama" if about.get("own") else "")
    if about.get("only_ollama") or (not about.get("own") and not engine.program()):active="ollama"
    counts=ways_of([r for r in rows if r["layout"].get("engine","")==active])
    return dict(settings=stored(name),layout=engine.profiles(name),tries=rows,ways=ways_of(rows),why=[dict(w,way=r["way"]) for r in {r["way"]:r for r in reversed(rows) if r.get("ok")}.values() if (w:=improve.why(r,rows))],budget_ways=counts,shared=engine.read(tuner.SHARED).get(name,[]),sight=engine.read(SEEN).get(name))
HELPER=re.compile(r"mtp[-_. ]?only") # A file that only guesses ahead for a larger model. It cannot answer by itself.
def installed():
    pc=hardware();out=[]
    # Ollama may not run; the person's own model files are listed without it.
    try:tags=ask("/api/tags",timeout=5).get("models",[])
    except (OSError,ValueError):tags=[]
    # A model file that lies in the folder of the models but was never added is added now, so that every model of the folder is in the list.
    try:
        known={str(Path(r.get("file","")).resolve()).casefold() for r in engine.read(engine.OWN).values()}
        place=Path(engine.read(FOLDER).get("folder","") or "-")
        for file in (sorted(place.glob("*/*.gguf"))+sorted(place.glob("*.gguf")) if place.is_dir() else [])[:200]:
            low=file.name.lower()
            if str(file.resolve()).casefold() in known or low.startswith(("mmproj","mtp","dflash")) or HELPER.search(low) or re.search(r"-0*(?:[2-9]|\d{2,})-of-\d+\.gguf$",low):continue
            try:
                if engine.kind(file) not in ("","clip") and engine.add_own(file):known.add(str(file.resolve()).casefold())
            except (OSError,ValueError,KeyError):pass
    except OSError:pass
    for m in tags:
        size=round(m.get("size",0)/2**30,1);kinds=m.get("capabilities") or []
        out.append(dict(name=m["name"],gb=size,parameters=(m.get("details") or {}).get("parameter_size",""),pack=(m.get("details") or {}).get("quantization_level",""),sees="vision" in kinds,tools="tools" in kinds,context=(m.get("details") or {}).get("context_length") or 0,fit=fit(size,pc),**known_of(m["name"])))
    for name in engine.read(engine.OWN):
        if HELPER.search(name.lower()):continue
        about=engine.own_facts(name)
        if about:
            pack=re.search(r"(?i)(?:ud-)?(?:i?q\d\w*|bf16|f16)$",name);out.append(dict(name=name,gb=round((about["mb"]+about["table_mb"]+about["eyes_mb"]+about["draft_mb"])/1024,1),**{part+"_gb":round(about[key]/1024,1) for part,key in (("model","mb"),("table","table_mb"),("eyes","eyes_mb"),("draft","draft_mb"))},parameters="",pack=pack[0].upper() if pack else "",sees=about["sees"],tools=True,context=about["context"],fit=fit((about["mb"]+about["eyes_mb"])/1024,pc),own=True,**known_of(name)))
    return pc,sorted(out,key=lambda m:({"card":0,"shared":1,"memory":1,"too_big":2}[m["fit"]],not m["sees"],-m["gb"]))

# ---- settings, in the place where Yak reads them ----
def base():
    c=sqlite3.connect(HOME/"memory.sqlite3",timeout=10);c.execute("PRAGMA wal_autocheckpoint=0");return c
def stored(model):
    try:
        c=base()
        try:row=c.execute("SELECT options FROM optimized WHERE model=?",(model,)).fetchone()
        finally:c.close()
        return json.loads(row[0]) if row and row[0] else {}
    except (sqlite3.Error,ValueError):return {}
def keep(model,options):
    """The settings before stay stored too, so that one step back is always possible."""
    c=base()
    try:
        with c:
            c.execute("BEGIN IMMEDIATE");old=c.execute("SELECT options FROM optimized WHERE model=?",(model,)).fetchone();new=json.dumps(options) if options is not None else None
            if new==(old[0] if old else None):return
            c.execute("INSERT OR REPLACE INTO previous VALUES(?,?)",(model,old[0] if old else None))
            if new is None:c.execute("DELETE FROM optimized WHERE model=?",(model,))
            else:c.execute("INSERT OR REPLACE INTO optimized VALUES(?,?)",(model,new))
    finally:c.close()

# ---- speed ----
FILLER=" ".join(f"Window {i}: a list with the entry number {i*7%90}, a button named Save {i} and a field for a name." for i in range(130)) # The text of the capacity test in contest.py.
# ---- layouts: which card, how divided, what stays in ordinary memory ----
def unload(model):
    """Frees the cards of a model that Ollama holds, so that the next one finds room."""
    try:ask("/api/generate",dict(model=model,keep_alive=0),20);time.sleep(1.5)
    except (OSError,ValueError):pass
def free_cards():
    """Owner's rule: Studio holds nothing on any card. Yak's own engine leaves, and every model that Ollama holds is unloaded, so a test measures only what was chosen."""
    engine.release()
    try:loaded=[m.get("name") for m in json.loads(urllib.request.urlopen(SERVER+"/api/ps",timeout=5).read()).get("models",[])]
    except (OSError,ValueError):loaded=[]
    for name in loaded:
        try:ask("/api/generate",dict(model=name,keep_alive=0),20)
        except (OSError,ValueError):pass
    if loaded:time.sleep(1.5)
    return loaded
class Ollama:
    """The usual way, as Yak works without a stored layout. It answers in the same form as the engine."""
    def __init__(self,model,options,url=SERVER):self.model=model;self.options=options;self.url=url
    def chat(self,messages,most=160,limit=120,**more):
        rows=[]
        for m in messages:
            if isinstance(m["content"],str):rows.append(m);continue
            rows.append(dict(role=m["role"],content=" ".join(p["text"] for p in m["content"] if p["type"]=="text"),images=[p["image_url"]["url"].split(",",1)[1] for p in m["content"] if p["type"]=="image_url"]))
        body=dict(model=self.model,stream=False,think=False,keep_alive="10m",options=dict(self.options,temperature=0,num_predict=most),messages=rows)
        if more.get("response_format"):body["format"]="json"
        first=None
        def request():
            nonlocal first
            if not more.get("time_first"):return engine.web(self.url+"/api/chat",body,limit)
            start=time.monotonic();words=[]
            req=urllib.request.Request(self.url+"/api/chat",json.dumps(dict(body,stream=True)).encode(),{"Content-Type":"application/json"})
            with urllib.request.urlopen(req,timeout=limit) as response:
                for line in response:
                    part=json.loads(line);message=part.get("message") or {}
                    if message.get("content") or message.get("thinking"):first=first or time.monotonic()-start
                    words.append(message.get("content") or "")
                    if part.get("done"):return dict(part,message=dict(content="".join(words)))
            raise ValueError("Incomplete reply")
        try:reply=request()
        except urllib.error.HTTPError as exc:
            if exc.code!=400 or "think" not in exc.read().decode("utf-8","replace"):raise
            body.pop("think");reply=request()
        rate=lambda n,t:reply.get(n,0)*1e9/max(1,reply.get(t,0) or 1)
        return dict(choices=[dict(message=dict(content=reply["message"]["content"]))],timings=dict(first_token_s=first,prompt_n=reply.get("prompt_eval_count",0),prompt_per_second=rate("prompt_eval_count","prompt_eval_duration"),predicted_n=reply.get("eval_count",0),predicted_per_second=rate("eval_count","eval_duration")))
    def places(self):
        try:row=next(m for m in engine.web(self.url+"/api/ps").get("models",[]) if m.get("name")==self.model)
        except (OSError,ValueError,StopIteration):return {}
        out={"cards":round(row.get("size_vram",0)/2**20),"memory":round((row.get("size",0)-row.get("size_vram",0))/2**20)};return {k:v for k,v in out.items() if v>0}
def ignored(server):
    """Settings that the engine did not follow, by its own report."""
    try:return [r["key"] for r in server.proof() if r["state"]=="no"]
    except (OSError,ValueError,KeyError,RuntimeError,AttributeError):return []
def prove(model):
    """Starts the model exactly as Yak does in its daily work, asks one question and compares what is stored with what the engine reports."""
    one=engine.chosen(model);say(event="prove_start",model=model);right=False;question=[dict(role="user",content='Answer only with JSON that has one numeric field named result. Six times seven.')];form=dict(type="json_object")
    if not one:
        try:right=say_json(Ollama(model,stored(model)).chat(question,40,120,response_format=form)["choices"][0]["message"]["content"]).get("result")==42;seen=any(m.get("name")==model for m in ask("/api/ps").get("models",[]))
        except (OSError,ValueError,KeyError):seen=False
        unload(model);return say(event="prove_end",model=model,used=seen,right=right,proof=dict(kind="ollama",rows=[dict(key="engine",want="ollama",seen="ollama" if seen else "",state="yes" if seen else "no")],time=time.strftime("%Y-%m-%d %H:%M")))
    engine.release();unload(model);engine.NOW.unlink(missing_ok=True);port=engine.ensure(model)
    try:
        if port:
            body=engine.shape(model,dict(model=model,messages=question,max_tokens=40,temperature=0,response_format=form,chat_template_kwargs=dict(enable_thinking=False)));right=say_json(engine.web(f"http://127.0.0.1:{port}/v1/chat/completions",body,120)["choices"][0]["message"]["content"]).get("result")==42
    except (OSError,ValueError,KeyError):pass
    proof=engine.read(engine.PROOFS).get(model);engine.release();say(event="prove_end",model=model,used=bool(port),right=right,proof=proof)
def net_list():
    """The provider's whole public model list, kept for a day. No key and nothing about the person is sent."""
    keep=HOME/"openrouter-models.json"
    try:
        if keep.exists() and time.time()-keep.stat().st_mtime<86400:return json.loads(keep.read_text(encoding="utf-8"))
    except (OSError,ValueError):pass
    try:
        with urllib.request.urlopen(urllib.request.Request("https://openrouter.ai/api/v1/models",headers={"User-Agent":"HeyYak"}),timeout=20) as response:rows=json.load(response).get("data",[])
    except (OSError,ValueError):
        try:return json.loads(keep.read_text(encoding="utf-8"))
        except (OSError,ValueError):return None
    def price(v):
        try:return round(float(v)*1e6,4)
        except (TypeError,ValueError):return None
    out=[]
    for r in rows:
        arch=r.get("architecture") or {};p=r.get("pricing") or {}
        out.append(dict(id=r.get("id",""),name=r.get("name",""),about=(r.get("description") or "")[:400],context=r.get("context_length") or 0,
            input=price(p.get("prompt")),output=price(p.get("completion")),image_price=price(p.get("image")),
            ins=arch.get("input_modalities") or [],outs=arch.get("output_modalities") or [],created=r.get("created") or 0))
    try:keep.write_text(json.dumps(out),encoding="utf-8")
    except OSError:pass
    return out
LIST=os.environ.get("HEYYAK_MODEL_LIST") or "https://raw.githubusercontent.com/MellowYAK/mellowyak/main/model-list.json"
def offered():
    """Models worth trying first. The list on the server is newer; the one beside the program serves without a connection. Nothing about the person is sent."""
    def good(d):
        out=[]
        for r in d["models"]:
            if re.fullmatch(r"[A-Za-z0-9][\w.-]{0,95}/[\w.-]{1,95}",str(r["repo"])) and 0<float(r["gb"])<2000:out.append(dict(name=str(r["name"])[:80],repo=r["repo"],gb=float(r["gb"]),sees=bool(r.get("sees")),moe=bool(r.get("moe")),modelscope=bool(r.get("modelscope")),ollama=r["ollama"] if re.fullmatch(r"[a-z0-9][a-z0-9._-]{0,90}:[A-Za-z0-9._-]{1,60}",str(r.get("ollama",""))) else "",ollama_gb=float(r.get("ollama_gb") or 0)))
        return dict(version=int(d.get("version") or 0),updated=str(d.get("updated",""))[:10],models=out) if out else None
    keep=HOME/"model-list.json";own=None
    try:own=good(json.loads(Path(__file__).with_name("model-list.json").read_text(encoding="utf-8")))
    except (OSError,ValueError,KeyError,TypeError):pass
    net=None
    try:
        if keep.exists() and time.time()-keep.stat().st_mtime<86400:net=good(json.loads(keep.read_text(encoding="utf-8")))
        if net and own and net["version"]<own["version"]:net=None
    except (OSError,ValueError,KeyError,TypeError):pass
    if not net:
        try:
            with urllib.request.urlopen(urllib.request.Request(LIST,headers={"User-Agent":"HeyYak"}),timeout=8) as reply:raw=reply.read(1000000)
            net=good(json.loads(raw))
            if net:keep.write_bytes(raw)
        except (OSError,ValueError,KeyError,TypeError):pass
    # A list kept from before an update of the program is older than the one that came with it.
    if net and own and (net["version"],net["updated"])<(own["version"],own["updated"]):net=None
    return dict(net or own or dict(updated="",models=[]),source="online" if net else "bundled")
COMMUNITY=os.environ.get("HEYYAK_COMMUNITY") or "https://raw.githubusercontent.com/MellowYAK/mellowyak/main/community.json"
def family(name):
    """The same model under every name it is known by: without the publisher, the packing and small words."""
    n=name.split("/")[-1].lower();n=re.sub(r"[.:-](ud-)?i?q\d\w*(\.gguf)?$|\.gguf$","",n);return re.sub(r"[^a-z0-9]","",re.sub(r"[-:](gguf|instruct|it|latest)\b","",n))
def shared_results():
    """What people chose to share. Only read; nothing is sent."""
    keep=HOME/"community.json"
    try:
        if keep.exists() and time.time()-keep.stat().st_mtime<86400:return json.loads(keep.read_text(encoding="utf-8"))["results"]
    except (OSError,ValueError,KeyError,TypeError):pass
    try:
        with urllib.request.urlopen(urllib.request.Request(COMMUNITY,headers={"User-Agent":"HeyYak"}),timeout=8) as reply:raw=reply.read(8000000)
        rows=json.loads(raw)["results"];keep.write_bytes(raw);return rows
    except (OSError,ValueError,KeyError,TypeError):return []
def alike(row,pc):
    """A computer that is near this one: its largest card has about the same memory, or both have none."""
    theirs=float(row.get("card_gb") or 0);return not theirs and not pc["card_gb"] or bool(theirs and pc["card_gb"]) and abs(theirs-pc["card_gb"])<=.25*pc["card_gb"]
def others(name,pc,rows):
    near=[]
    for r in rows:
        try:
            if family(str(r["model"]))==family(name) and alike(r,pc):near.append(dict(step=float(r.get("step") or 0),suits={k:[int(x) for x in r["suits"][k]] for k in studio.SUITS if k in r.get("suits",{})}))
        except (KeyError,ValueError,TypeError,AttributeError):continue
    steps=[r["step"] for r in near if r["step"]>0]
    return dict(count=len(near),step=round(statistics.median(steps),1) if steps else 0,suits={k:[sum(r["suits"].get(k,[0,0])[i] for r in near) for i in (0,1)] for k in studio.SUITS})
def own_result(model):
    """Exactly what would be shared: the model, the parts of the computer and the results. No names, requests, pictures or folders."""
    pc=hardware();seen=studio.map_of(model);tries=[r for r in engine.tries(model) if r.get("ok")];best=next((r for r in tries if r.get("star")),tries[0] if tries else {})
    return dict(version=1,model=model.split("/")[-1],card=pc["card"],card_gb=pc["card_gb"],cards=[c["name"] for c in pc["cards"]],ram_gb=round(pc["ram_gb"]),engine=(best.get("layout") or {}).get("engine",""),step=round(best.get("step") or 0,1),score=seen["score"],suits=seen["suits"],yak=version(),day=time.strftime("%Y-%m-%d"))
def share_result(model,file):
    row=own_result(model);done=False
    if file:
        try:Path(file).write_text(json.dumps(row,ensure_ascii=False,indent=1),encoding="utf-8");done=True
        except OSError:pass
    say(event="share_result",saved=done,result=row)
def model_list():
    pc=hardware();got=offered();rows=got["models"];room=pc["card_gb"] or pc["ram_gb"]*.6
    plain=lambda n:re.sub(r"[^a-z0-9]","",re.sub(r"-(gguf|instruct|it)\b","",n.lower()))
    here=installed()[1];mine={Path(r.get("file","")).parent.name.lower():n for n,r in engine.read(engine.OWN).items() if r.get("file")};names=[m["name"] for m in here]
    for r in rows:
        tail=r["repo"].split("/")[1];key=plain(tail)
        r["have"]=mine.get(tail.lower(),"") if mine.get(tail.lower(),"") in names else next((n for n in names if r["ollama"] and n==r["ollama"] or plain(n.split("/")[-1]).startswith(key)),"")
        r["fit"]=fit(r["gb"],pc);r["alone"]=r["gb"]*1.1+1.2<=room
    shared=shared_results()
    for r in rows:
        r["others"]=others(r["repo"],pc,shared)
        if r["have"]:mark=studio.map_of(r["have"]);r["own"]=dict(suits=mark["suits"],step=own_result(r["have"])["step"])
    # Models that are here already and were tested are offered too: what a model really did says more than its size.
    known={r["have"] for r in rows}
    for m in here:
        if m["name"] in known:continue
        mark=studio.map_of(m["name"])
        if not mark["tasks"]:continue
        rows.append(dict(name=m["name"],repo=m["name"],gb=m["gb"],sees=m["sees"],moe=False,modelscope=False,ollama="",ollama_gb=0,have=m["name"],fit=m["fit"],alone=m["fit"]=="card",mine=True,others=others(m["name"],pc,shared),own=dict(suits=mark["suits"],step=own_result(m["name"])["step"])))
    # A larger model usually understands more and a smaller one usually answers sooner. A mixture of experts works with a part of itself, so it is quick for its size.
    usable=[r for r in rows if not r.get("mine") and r["sees"] and r["fit"]!="too_big"];alone=[r for r in usable if r["alone"]] or sorted(usable,key=lambda r:r["gb"])[:1]
    small=[r for r in alone if r["gb"]<=room*.4] or alone
    picks=dict(quick=max(small,key=lambda r:r["gb"])["repo"],balanced=max(alone,key=lambda r:(r["moe"],r["gb"]))["repo"],smart=max(usable,key=lambda r:r["gb"])["repo"]) if usable else {}
    rows.sort(key=lambda r:(r["fit"]=="too_big",r["gb"]));models_folder();say(event="model_list",pc=pc,picks=picks,**got)
def say_json(content):
    try:row=json.loads(content);return row if isinstance(row,dict) else {}
    except ValueError:return {}
def picture(draw_on,size=(1280,720)):
    """A test picture, packed as Yak packs the screen."""
    import base64,io
    from PIL import Image,ImageDraw
    image=Image.new("RGB",size,"#F3F6F8");draw_on(ImageDraw.Draw(image));out=io.BytesIO();image.save(out,"JPEG",quality=88);return dict(type="image_url",image_url=dict(url="data:image/jpeg;base64,"+base64.b64encode(out.getvalue()).decode()))
def letters(size):
    from PIL import ImageFont
    return ImageFont.truetype(str(Path(__import__("os").environ["SystemRoot"])/"Fonts"/"segoeui.ttf"),size)
def button(d,box,text,size=20,fill="#E1E6EA",ink="#1B1B1B"):d.rectangle(box,fill=fill,outline="#8A959C");d.text(((box[0]+box[2])/2,(box[1]+box[3])/2),text,fill=ink,font=letters(size),anchor="mm")
def timed_answer(talk,messages,form):
    # Native timings arrive in the last chunk. Measure the first token on this computer.
    if isinstance(talk,Ollama):return talk.chat(messages,1200,getattr(talk,"request_limit",180),time_first=True,**form)
    if type(talk) is engine.Server or isinstance(talk,engines.Strata):
        kind="strata" if isinstance(talk,engines.Strata) else "llama"
        body=dict(model=talk.about["model"],messages=messages,temperature=0,max_tokens=1200,**form)
        if kind=="strata" and talk.layout.get("think"):body["chat_template_kwargs"]=dict(enable_thinking=True)
        try:return engines.spoken(talk.port,kind,body,talk.request_limit)
        except urllib.error.HTTPError as exc:
            if exc.code not in (400,404,422,501):raise
    # Non-streaming providers supply the prompt duration through their token counts.
    return talk.chat(messages,1200,getattr(talk,"request_limit",180),**form)

def workload(talk,sees,best=None,short=False,phase=unchanged,monitor=False,warm=bench.WARM):
    """What one step of Yak needs, measured the same way for every setting: reading the screen, writing a decision, looking at a picture."""
    throttled=False
    def hot():
        nonlocal throttled
        if monitor:throttled=optimizer.throttled() or throttled
    def look(talk):
        frame=picture(lambda d:[button(d,(60+i%6*200,60+i//6*110,220+i%6*200,110+i//6*110),f"Item {i}") for i in range(30)]);times=[]
        for n in range(2):
            if stopping.is_set():return None
            began=time.monotonic();talk.chat([dict(role="user",content=[dict(type="text",text=f"{time.time_ns()} Is this a screen? Answer yes or no."),frame])],3,120);times.append(time.monotonic()-began)
        return round(min(times),2)
    out=bench.measure(talk,timed_answer,sees,stopping.is_set,phase,look,(lambda first:optimizer.prune(first,best)) if best else None,short,warm,hot)
    return out and dict(out,throttled=throttled)
def fitted(about,layout):
    """The part outside the cards is normally kept twice, once rearranged for the processor. When that would leave Windows without memory it is kept once, and when even that is too much the layout is not tried."""
    import psutil
    cards=bool(layout.get("cards"));share=1-min(layout.get("layers",999),about["layers"])/max(1,about["layers"]) if cards else 1
    if cards and layout.get("experts_out"):share=max(share,layout["experts_out"]/max(1,about["layers"]))
    if share<=0:return layout
    rest=about["mb"]*share;free=psutil.virtual_memory().available/2**20
    # A model that ended a moment ago can still hold memory. That says nothing about this way of dividing.
    until=time.monotonic()+45
    while rest*1.05+2500>free and time.monotonic()<until and not stopping.is_set():time.sleep(1);free=psutil.virtual_memory().available/2**20
    if rest*1.05+2500>free:return None
    return dict(layout,plain=True) if rest*1.9+3500>free else layout
def understands(talk):
    """How many of ten small tasks from the daily work are answered right: finding a place in a long list, choosing a control, following an order. Speed alone would say nothing about this."""
    import random
    dice=random.Random(23);rows=[f"Row {n}: {dice.choice(('button','field','menu','link'))} {dice.choice(('Open','Save','Send','Find','Close','Print'))} {dice.randrange(100,999)}, ref c{dice.randrange(1000,9999)}" for n in range(1,161)];ref=lambda n:rows[n-1].rsplit(" ",1)[1]
    asked=[(f"What is the ref of row {n}?",ref(n)) for n in (9,77,151)]+[
        ("Controls: ref a1 button Cancel; ref a2 button Save; ref a3 button Save as; ref a4 field File name. The person says: save this under another name. Which ref is pressed?","a3"),
        ("Controls: ref b1 checkbox Sound, checked; ref b2 checkbox Light, not checked; ref b3 button Apply, disabled. The person wants Sound off. Which ref is pressed first?","b1"),
        ("A window shows: The file could not be saved, the disk is full. Was the file saved? Answer yes or no.","no"),
        ("The person says: open the second file from the end. Files: plan.txt, notes.txt, photo.png, letter.docx, music.mp3. Which file is it?","letter.docx"),
        ("Steps done: opened Notepad, typed the text. Asked for: open Notepad, type the text, save the file as a.txt. What is missing? Answer with one word: open, type, save or nothing.","save"),
        ("Prices: tea 4.50, coffee 6.20, juice 5.80, water 3.90. Which one is the second cheapest?","tea"),
        ("The person says: do not send the letter, only close it. Which one is pressed: Send, Close, Print?","close")]
    right=0
    for n,(question,answer) in enumerate(asked):
        if stopping.is_set():break
        head="\n".join(rows)+"\n" if n<3 else ""
        try:got=say_json(talk.chat([dict(role="user",content=head+question+" Answer only with JSON that has one field named result.")],700,180,response_format=dict(type="json_object"))["choices"][0]["message"]["content"]).get("result","")
        except (OSError,ValueError,KeyError):got=""
        right+=str(got).strip().strip(".").lower()==answer
    return right

def lay(about,layout,best=None,short=False,note="",source="",deep=False,phase=unchanged,persist=True,devices=(),info=None,quickest=None):
    """Starts the model with this layout, measures, and frees the cards again."""
    server=None;engine.settled(45,stopping.is_set);ready=layout if engine.whole(layout.get("engine")) else layout if layout.get("stock") else fitted(about,layout)
    if ready is None:return dict(ok=False,why="no_room",right=0,step=9999,reading=0,writing=0,look=0,places={})
    try:
        initial=optimizer.adapter_memory(devices) if best else {}
        server=engine.start(about,ready,120+15*about["mb"]/1024,stopping.is_set,record=True,on_wait=lambda seconds,name,detail=None:phase(name,detail=detail or "") if not seconds or detail is not None else None)
        if not server.ready:
            if stopping.is_set():return None
            bad=dict(ok=False,why="no_room" if engine.ran_out(server) else "failed",right=0,step=9999,reading=0,writing=0,look=0,places={})
            bad["start_failed"]=True
            if isinstance(server,custom.Described) and server.refused():bad["why"]="refused"
            if getattr(server,"log",None) and server.log.exists():bad["error"]=(server.log.read_text(encoding="utf-8",errors="replace").splitlines() or [""])[-1][-300:]
            if persist and not short:engine.remember(about["model"],layout,bad,note,source)
            return bad
        loaded=optimizer.adapter_memory(devices) if initial else {}
        server.request_limit=900 if layout.get("stock") else max(120,4*(best or {}).get("step",60))
        out=workload(server,bool(about["eyes"]) and not short and getattr(server,"sees",True),best,short,phase,monitor=not persist)
        if out is not None:
            if best and out.get("ok") and out.get("writing",0)<.5*best.get("writing",0) and any(loaded[k]-initial[k]>500 for k in initial.keys() & loaded.keys()):
                out.update(spilled=True,ok=False,why="spilled")
            out.update(places=server.places(),load=server.seconds,ignored=ignored(server))
            if info:out["health"]=health.look(server,about,layout,out,info,devices)
            if deep and out["ok"] and not (quickest and out["step"]>1.5*quickest) and (layout.get("engine")=="ik" or layout.get("guess") or layout.get("pack") or layout.get("env") or not best or (-out["right"],out["step"])<(-best["right"],best["step"])):
                phase("checking")
                out["quality"]=understands(server)
            if persist and not short:engine.remember(about["model"],layout,out,note,source)
        return out
    except (OSError,ValueError,KeyError,RuntimeError,subprocess.SubprocessError) as exc:
        # A card that fills up only during the work ends the engine. That way is remembered, so that no search tries it again.
        full=bool(server) and engine.ran_out(server);bad=dict(ok=False,why="no_room" if full else "failed",right=0,step=9999,reading=0,writing=0,look=0,places=server.places() if server else {})
        bad.update(start_failed=not server,error=str(exc)[-300:])
        if layout.get("engine")=="strata" and not engines.known_to_strata(about):bad["why"]="refused"
        if persist and full and not short:engine.remember(about["model"],layout,bad,note,source)
        return bad
    finally:
        phase("unloading")
        if server:server.close()
def layouts(about,cards,context,kind=""):
    """What is worth trying on these cards. Each card alone comes first, because two unequal cards are often slower than the better one."""
    if kind:
        if kind=="strata":
            # One card holds the experts that are used most, so the largest card comes first. The rest may lie in ordinary memory.
            if engines.suits(kind,about)!="declared":return []
            return [("one_card",dict(context=context,batch=4096,cards=[c["id"]],guesser="built",ahead=3,engine=kind,**(dict(eyes=c["id"],see_max=2048) if about["eyes"] else {}),**(dict(dense=1) if engines.older(c["id"]) else {}))) for c in sorted(cards,key=lambda c:-c["total"]) if c["id"].startswith("CUDA") and c["free"]>=7000][:1]
        plan=layouts(about,cards,context)
        if kind=="lmstudio":
            # It chooses the cards itself. Only the share that stays in ordinary memory can be given.
            part=min((l["layers"] for _,l in plan if "layers" in l),default=0);plan=[(n,l) for n,l in plan if n in ("several_cards","one_card")][-1:] or [("with_memory",dict(context=context,cards=[c["id"] for c in cards],layers=part)) if part else ("memory_only",dict(context=context,cards=[]))]
            for _,l in plan:
                if l.get("cards"):l["cards"]=[c["id"] for c in cards]
                l.pop("split",None);l.pop("batch",None)
        return [(n,dict(l,engine=kind)) for n,l in plan]
    need=need_mb(about,context);base=dict(context=context,batch=512);out=[]
    for c in sorted(cards,key=lambda c:-c["free"]):
        if need<=c["free"]:out.append(("one_card",dict(base,cards=[c["id"]])))
    if len(cards)>1:
        ids=[c["id"] for c in cards];free=[max(1,c["free"]) for c in cards]
        if need<=sum(free):
            shares=[[round(f/1000,1) for f in free]]
            if need/len(cards)<=min(free):shares.append([1]*len(cards))
            for i in range(len(cards)):
                # One card takes as much as it can, the others take the rest.
                part=min(.92,(free[i]-about["eyes_mb"]-500)/need)
                if part>.1:shares.append([round(part*100) if j==i else round((1-part)*100*f/max(1,sum(free)-free[i])) for j,f in enumerate(free)])
            seen=set()
            for s in shares:
                key=tuple(round(x/sum(s),1) for x in s)
                if key not in seen:seen.add(key);out.append(("several_cards",dict(base,cards=ids,split=s)))
    if not out or all(k!="one_card" for k,_ in out):
        # It does not fit one card. The rest may lie in ordinary memory, for some models only the parts that are rarely needed.
        for ids,room in [([c["id"]],c["free"]) for c in sorted(cards,key=lambda c:-c["free"])]+([([c["id"] for c in cards],sum(c["free"] for c in cards)-900*len(cards))] if len(cards)>1 else []):
            share=(room-about["eyes_mb"]-1400-context*.03)/max(1,about["mb"]*1.04);extra=dict(split=[max(1,c["free"]) for c in cards]) if len(ids)>1 else {}
            if share>=1 or share<.1 or not about["layers"]:continue
            if about["experts"]:out.append(("experts_memory",dict(base,cards=ids,experts_out=min(about["layers"],round(about["layers"]*(1-share)*1.15)+1),**extra)))
            out.append(("with_memory",dict(base,cards=ids,layers=max(1,int(about["layers"]*share)),**extra)))
    if not cards or not out:out.append(("memory_only",dict(base,cards=[])))
    if kind=="" and about.get("guessers") and len(cards)>1:
        # The large model on the largest card, with the experts that find no room there in ordinary memory. The small one that guesses ahead, and the eyes, have another card for themselves.
        big,*rest=sorted(cards,key=lambda c:-c["free"]);small=rest[0];room=big["free"]-1800-context*.05;left=max(0,1-room/max(1,about["mb"]*1.02))
        whole=dict(base,cards=[big["id"]],eyes=small["id"],**(dict(experts_out=min(about["layers"],int(about["layers"]*left*1.15)+1)) if about["experts"] and left else {}))
        if about["experts"] or not left:
            first=[("experts_alone",whole)]
            for g in sorted(about["guessers"],key=lambda g:g["mb"]):
                if g["mb"]*1.05+about["eyes_mb"]+context*.03+400>small["free"] and g["id"]!="built":continue
                guess=dict(guesser=g["id"],ahead=2 if g["id"]=="built" else 4,**({} if g["id"]=="built" else dict(draft=small["id"])));first.append(("experts_guess",dict(whole,**guess)))
                # What is left on the second card holds a part of the large model, so that less of it lies in ordinary memory.
                room=small["free"]-g["mb"]*1.05-about["eyes_mb"]-1500-context*.03;part=room/max(1,about["mb"])
                if part>.05 and left:first.append(("experts_both",dict(whole,cards=[big["id"],small["id"]],split=[round(100*(1-part)),round(100*part)],**dict(guess,**({"experts_out":max(1,int(about["layers"]*(left-part)*1.15)+1)} if left>part and about["experts"] else {})))))
                if part>.05 and left and part>=left:first[-1][1].pop("experts_out",None)
            # The guesser and the last layers side by side on the second card were the quickest, so these come first.
            out[:0]=sorted(first,key=lambda one:one[0]!="experts_both")
    if about.get("own"):out=[(n,dict(l,engine="llama")) for n,l in out]
    return out
def need_mb(about,context):
    """How much room the whole model needs on graphics cards: the file, the eyes, the engine's own room and the context. layouts(), divisions() and advise() use this one rule, so they cannot disagree."""
    return about["mb"]*1.04+(about.get("eyes_mb") or 0)+900+context*.03
OFFERED=(10,20,30,40,60,100);PER_WAY=10
def advise(model,about=None,cards=None,info=None):
    """What this computer has, which ways of dividing the model are worth comparing, and how many tries make the comparison fair. No model is loaded.
    The ways are a starting point, never a limit: wherever the hardware allows two ways, at least two are measured, so the guess is always checked."""
    import psutil
    about=about or history.facts(model)
    if not about:return None
    info=info or devices.probe()
    if cards is None:
        chosen=engine.chosen(model)
        kind=chosen["layout"].get("engine","") if chosen else "llama" if about.get("own") else ""
        cards=devices.devices(info,engine.cards_free(kind))
    context=min(NEEDED_CONTEXT,about["context"] or NEEDED_CONTEXT);need=need_mb(about,context);memory=psutil.virtual_memory()
    big=sorted(cards,key=lambda c:-c["free"]);fits=[c for c in big if need<=c["free"]];ids="+".join(sorted(c["id"] for c in cards))
    def capacity(group):
        dedicated=sum(g["free"] for g in group if not g.get("integrated"))
        shared=sum(g["free"] for g in group if g.get("integrated"))
        return dedicated+min(shared,max(0,info["ram"]["free_mb"]-4096))
    together=len(cards)>1 and need<=capacity(cards)
    W=lambda w,why:dict(way=w,kind=tuner.kind(w),why=why)
    # These general llama.cpp facts guide the order, never the limits:
    # - Two unequal cards over PCIe: the slower card sets the pace of its layers, so one big card that holds everything is often as fast or faster. That is why one card alone is measured first.
    # - Precision and split performance vary, so the search tries both where available.
    # - Models with experts: experts in ordinary memory with one big card is often quicker than dense layers split between cards, so a card with memory is measured too.
    if not cards:case="cpu_only";ways=[W("cpu","only")]
    elif len(cards)==1:
        c=cards[0]
        if fits:case="one_card_fits";ways=[W("card:"+c["id"],"fits"),W("card_ram:"+c["id"],"check")]
        else:case="one_card_short";ways=[W("card_ram:"+c["id"],"short"),W("cpu","check")]
    # The model fits on a card and there are several cards: a card with computer memory is slower than the cards together, so it is not recommended (the person can still tick it).
    elif fits:case="fits_big_card";ways=[W("card:"+c["id"],"fits") for c in fits]+[W("cards:"+ids,"split")]
    elif together:
        case="fits_together";ways=[W("cards:"+ids,"split")]
        if len(cards)>2:
            for pair in itertools.combinations(big,2) if len(cards)<=4 else [big[:2]]:
                if need<=capacity(pair):ways.append(W("cards:"+"+".join(sorted(c["id"] for c in pair)),"pair"))
        ways+=[W("card_ram:"+big[0]["id"],"check"),W("cards_ram:"+ids,"check")]
    else:case="too_big";ways=[W("cards_ram:"+ids,"short"),W("card_ram:"+big[0]["id"],"short"),W("cpu","check")]
    # Equal tries for every way: the recommended total is rounded up to a count the studio offers.
    tries=next((n for n in OFFERED if n>=PER_WAY*len(ways)),OFFERED[-1])
    scopes=["auto"]+(["one_card"] if fits else [])+(["cards"] if fits or together else [])+(["cards_ram"] if cards else [])+["cpu"]
    # Every way there is on this computer, so the person can tick any of them. A card too small for the whole model is listed as not fitting.
    possible=[]
    combinations=[(c,) for c in big]
    if len(big)>4:combinations.extend([big,big[:2]])
    else:
        for n in range(2,len(big)+1):combinations.extend(itertools.combinations(big,n))
    for group in combinations:
        suffix=":"+"+".join(sorted(c["id"] for c in group))
        name="card" if len(group)==1 else "cards"
        if need<=capacity(group):possible.append(dict(way=name+suffix,fits=True))
        possible.append(dict(way=name+"_ram"+suffix,fits=True))
    possible.append(dict(way="cpu",fits=True))
    order={x["way"]:i for i,x in enumerate(ways)}
    possible.sort(key=lambda x:order.get(x["way"],len(order)))
    allowed={x["way"] for x in possible}
    ways=[x for x in ways if x["way"] in allowed]
    if about.get("only_ollama"):
        case="ollama";ways=[W("ollama","only")];possible=[dict(way="ollama",fits=True)];tries=PER_WAY
    return dict(event="advice",model=model,hardware=info,possible=possible,need_mb=round(need),ram_free_mb=round(memory.available/2**20),ram_total_mb=round(memory.total/2**20),cpu=processor(),
        cards=[dict(c,fits=need<=c["free"]) for c in big],
        case=case,ways=ways,scopes=scopes,recommended_scope="auto",recommended_tries=tries,per_way=PER_WAY,minimum_fair=3*len(ways)+2,experts=bool(about.get("experts")))
def scope_ways(advice,scope):
    """The ways that one choice of the person compares, in the order they are measured."""
    cards=[c["id"] for c in advice["cards"]];fit=["card:"+c["id"] for c in advice["cards"] if c["fits"]];ids="+".join(sorted(cards));adv=[w["way"] for w in advice["ways"]]
    on_cards=fit+[w for w in adv if tuner.kind(w)=="cards"]
    if scope=="one_card":w=fit
    elif scope=="cards":w=on_cards
    elif scope=="cards_ram":w=on_cards+[w for w in adv if tuner.kind(w) in ("card_ram","cards_ram")]+["card_ram:"+c for c in cards]+(["cards_ram:"+ids] if len(cards)>1 else [])
    elif scope=="cpu":w=["cpu"]
    else:w=adv
    return list(dict.fromkeys(w)) or adv
def way_layout(about,cards,context,w,kind=""):
    """A first layout of a way that layouts() does not offer here, for example a card with ordinary memory when the model also fits that card alone."""
    if kind not in ("","llama"):return None
    base=dict(context=context,batch=512,**(dict(engine="llama") if about.get("own") else {}));k=tuner.kind(w);ids=w.split(":",1)[1].split("+") if ":" in w else []
    by={c["id"]:c for c in cards};layers=about["layers"] or 1
    if k=="cpu":return dict(base,cards=[])
    if not ids or any(i not in by for i in ids):return None
    split=dict(split=[max(1,round(by[i]["free"]/1000,1)) for i in ids]) if len(ids)>1 else {}
    if k in ("card","cards"):return dict(base,cards=ids,**split)
    room=sum(by[i]["free"] for i in ids)-(about.get("eyes_mb") or 0)-500-context*.03
    share=max(.1,min(.75,room/max(1,about["mb"]*1.04)))
    if about.get("experts"):return dict(base,cards=ids,experts_out=min(layers,max(1,round(layers*(1-share))+1)),**split)
    return dict(base,cards=ids,layers=max(1,int(layers*share)),**split)
def ways_of(rows):
    """The best of each way among measured rows, quickest first. The quickest way is the leader."""
    out={};best={}
    for r in rows:
        w=tuner.way(r["layout"]);one=out.setdefault(r.get("arm") or w,dict(way=w,arm=r.get("arm",w),build=r.get("build",""),experimental=r.get("experimental",False),kind=tuner.kind(w),best_step=None,best_id="",best_right=0,reading=0,writing=0,tries=0,state="no_room"))
        if not r.get("check_only"):one["tries"]+=1
        one["grouped"]=one.get("grouped",0)+r.get("grouped",0)
        # The true reason a way has no result: it did not fit, it was cut short as slower, or the engine failed.
        if one["state"]!="measured":one["state"]={"no_room":"no_room","slow":"slow"}.get(r.get("why"),"failed")
        if r.get("ok") and (one["best_step"] is None or bench.order(r)<best[one["arm"]]):
            best[one["arm"]]=bench.order(r)
            one.update(session_only=r.get("session_only",False),best_step=r["step"],best_id=r.get("id") or engine.short(r["layout"]),best_right=r.get("right",0),reading=round(r.get("reading") or 0),writing=round(r.get("writing") or 0,1),first_word=r.get("first_word"),estimated=r.get("estimated"),state="measured")
    ways=sorted(out.values(),key=lambda x:(x["best_step"] is None,best.get(x["arm"],())))
    if ways and ways[0]["best_step"] is not None:ways[0]["state"]="leader"
    return ways
# The answer check gave thinking models enough room only from alpha.727 on. Earlier rows of such models say 0 right without it being true.
OLD_CHECK_BEFORE="2026-12-29 10:00"
def thinks(model):return "gpt-oss" in model.lower()
def marked_tries(model):
    """The measured rows of a model, each with its way. Rows measured before the answer check gave thinking models room say 0 right without it being true: they are marked, never changed silently."""
    rows=engine.tries(model)
    for r in rows:
        r["way"]=tuner.way(r["layout"])
        r["session_only"]=session_only(r["layout"])
        if not r.get("right") and thinks(model) and (r.get("time") or "")<OLD_CHECK_BEFORE:r["old_check"]=True
    return rows
def divisions(about,cards,context):
    """One example of every way to divide a model between the processor and the cards, so that a person can compare them."""
    base=dict(context=context,batch=512);layers=about["layers"] or 1;need=need_mb(about,context);out=[];by=sorted(cards,key=lambda c:-c["free"])
    part=lambda room,wish:max(1,min(round(layers*wish),int(layers*(room-900-context*.03)/max(1,about["mb"]*1.04))))
    for c in by:
        if need<=c["free"]:out.append(("one_card",dict(base,cards=[c["id"]])))
    both=dict(cards=[c["id"] for c in cards],split=[max(1,round(c["free"]/1000,1)) for c in cards]);room=sum(max(0,c["free"]-900) for c in cards)
    if len(cards)>1 and need<=room:out.append(("several_cards",dict(base,**both)))
    for c in by:out.append(("with_memory",dict(base,cards=[c["id"]],layers=part(c["free"],.5))))
    if len(cards)>1:out.append(("several_with_memory",dict(base,layers=part(room,.75),**both)))
    if about["experts"] and by:out.append(("experts_memory",dict(base,cards=[by[0]["id"]],experts_out=layers)))
    out.append(("memory_only",dict(base,cards=[])));return out
def compare_places(model):
    """Shorter measurements than the search, because the processor alone is slow. Nothing is stored."""
    about=engine.facts(model);found=engine.program()
    if not about or not found:return say(event="places_end",model=model,rows=[],ended="engine")
    engine.release();unload(model);cards=engine.cards_free();plan=divisions(about,cards,8192);rows=[];say(event="places_start",model=model,cards=cards)
    for n,(name,layout) in enumerate(plan,1):
        if stopping.is_set():break
        say(event="speed_try",setting=name,value=layout,number=n,all=len(plan));on=100 if layout["cards"] and "layers" not in layout and "experts_out" not in layout else round(100*layout.get("layers",0)/max(1,about["layers"]))
        result=lay(about,layout,short=True)
        if result is None:break
        rows.append(dict(setting=name,layout=layout,on_cards=on,**result));say(event="speed_result",setting=name,value=layout,**result)
    say(event="places_end",model=model,rows=rows,ended="stopped" if stopping.is_set() else "done")
def processor():
    import psutil
    return dict(cores=psutil.cpu_count(logical=False) or 1,threads=psutil.cpu_count() or 1)
def quicker(one,other,share):
    """Clearly less time for a step, or as good as the same time and clearly quicker in writing, which counts in every longer answer."""
    return one["step"]<other["step"]*share or one["step"]<=other["step"]*1.01 and one["writing"]>other["writing"]*1.15
def guesses(row):
    layout=row.get("layout") or {};return bool(layout.get("guess") or layout.get("guesser"))
def report_of(plain,best,rows,limit,least):
    """What the search is worth, said honestly: how much came from repairing what was broken, how much from tuning, and how far the computer still allows."""
    if not best or not best.get("step"):return None
    out=dict(best=best["step"],older=bool(best.get("older")),least=round(100*least),health=best.get("health") or [])
    if plain:
        gain=plain["step"]/best["step"];found=plain.get("health") or [];repair=1
        if found:
            # The first healthy start of the best way shows what repairing alone gives.
            whole=[r["step"] for r in rows if r.get("ok") and not r.get("health") and r.get("stage") in ("zero","seed","way","shared","place")]
            repair=max(1,min(gain,plain["step"]/min(whole))) if whole else max(1,gain)
        out.update(plain=plain["step"],gain=round(gain,2),sure=gain>1+least and not best.get("older") and not plain.get("older"),repair=round(repair,2),tuning=round(gain/repair,2),plain_health=found)
    w=best.get("writing") or 0
    # The limit counts one reading of the weights for each word. Guessing the text ahead writes several words for one reading, so the limit says nothing there.
    if limit and w and not guesses(best):
        top=max(limit,w);reading=max((r.get("reading") or 0 for r in rows if r.get("ok")),default=0) or best["reading"];again=1 if best.get("kept",True) else (bench.STABLE+bench.FRESH)/bench.FRESH
        read=(bench.STABLE+bench.STEPS*bench.FRESH*again)/bench.STEPS
        least_time=best["step"]-(best.get("wrote") or bench.WROTE)*(1/w-1/top)-read*max(0,1/max(1,best["reading"])-1/reading)
        out.update(limit=top,limit_step=round(max(.05,least_time),2),used=round(100*w/top),reads=round(100*(1-min(1,((best.get("wrote") or bench.WROTE)/w+(best.get("look") or 0))/best["step"]))))
    return out
_learned={}
def reachable(about,g,info):
    """The writing speed that these devices can reach with this model, or nothing when it cannot be told."""
    devices_=g.get("devices",());top=ceiling.limit(about,devices_,info) if about.get("file") else None
    if not top:return None
    ids={d["id"] for d in devices_}
    def reached(rows):return max((r.get("writing") or 0 for r in rows if r.get("ok") and set(r["layout"].get("cards") or ())==ids and not (r["layout"].get("guess") or r["layout"].get("guesser"))),default=0)
    mark=tuple(sorted(ids))
    if mark not in _learned:
        found=[]
        for m in engine.read(engine.TRIES):
            other=history.facts(m) if m!=about["model"] else None
            if other and other.get("file") and other["mb"]>1500 and (w:=reached(history.rows(m))):found.append((w,ceiling.limit(other,devices_,info),other["layers"]))
        _learned[mark]=ceiling.slack(found)
    return round(max(1/(1/top+_learned[mark]*about["layers"]),reached(g["rows"])),1)
MINIMUM=6;IDLE=8 # Tries that every way gets, and how many in a row without a real gain end it.
STOCK=("base","llama","ik","lemonade","kobold","lmstudio","ollama") # Engines that place a model by themselves when nothing is told.
def improvable(model,key):
    """The result that is to be made faster: the one that the person chose, else the best one."""
    rows=[r for r in engine.tries(model) if r.get("ok") and not r["layout"].get("stock") and r.get("way") not in ("stock","ollama")]
    row=next((r for r in rows if key in (r.get("id"),r.get("key"))),None) or min(rows,key=bench.order,default=None)
    if row and row["layout"].get("zero"):row=next((r for r in rows if r.get("arm")==row.get("arm") and not r["layout"].get("zero")),None) or row
    return row
def fastest(*args,**kwargs):
    live=Live()
    try:return run_search(live,*args,**kwargs)
    except Exception as exc:
        import traceback
        frame=traceback.extract_tb(exc.__traceback__)[-1]
        say(event="speed_error",location=f"{frame.name} ({frame.lineno})",error=f"{type(exc).__name__}: {str(exc)[:300]}")
        raise
    finally:
        live.close()
        if live.info.get("engine")=="lmstudio":engines.rest()

def run_search(live,model,minutes,most=10,web=False,scope="auto",only_cards=None,per_way=0,adaptive=False,only_way="",greedy=False,options=None):
    """An ordered block owns the devices until all its tries finish."""
    import datetime,math
    about=history.facts(model)
    if not about:return say(event="speed_end",model=model,saved=False,ended="engine",tried=0)
    # Making one result faster keeps its engine and its place. Only the settings around it move.
    lift=improvable(model,options.improve) if options.improve else None
    if options.improve:
        if not lift:return say(event="speed_end",model=model,saved=False,ended="engine",tried=0)
        only_way=lift["way"];options.engines=lift.get("build") or options.engines;options.budget=1;scope="auto"
    only_ollama=about.get("only_ollama") or (not about.get("own") and not engine.program())
    if not only_ollama:about["guessers"]=engine.guessers(about)
    before=engine.chosen(model);held=bool(engine.profiles(model).get("held"))
    kind=before["layout"].get("engine","") if before else "llama" if about.get("own") else ""
    if only_ollama:kind="ollama"
    info=devices.probe(cache=True)
    say(event="speed_hardware",**info)
    cards=devices.devices(info,engine.cards_free(kind));cpu=processor()
    if only_cards:cards=[c for c in cards if c["id"] in only_cards]
    names={c["id"]:c["name"] for c in cards}
    advice=advise(model,about,cards,info)
    wanted=list(dict.fromkeys(only_way.split(",") if only_way else scope_ways(advice,scope)))
    context=min(NEEDED_CONTEXT,about["context"] or NEEDED_CONTEXT)
    if only_ollama:wanted=["ollama"]
    builds=catalogue.choices(info,about)
    known=engine.tries(model)
    records=history.rows(model)
    saved_keys={r["key"] for r in records if r.get("key")}
    model_id=about.get("model_id") or history.identify(about["file"])
    # A restricted search still competes against the whole local record for this model.
    all_local={r["key"]:r for r in records if r.get("model_id")==model_id and engine.same_cards(r.get("cards"))}
    all_local.update({r["key"]:r for r in known})
    saved_keys.update(r["key"] for r in known if r.get("key"))
    selected=options.engines or (before or {}).get("layout",{}).get("build") or history.installed(kind)[0]
    planned=planner.arms(about,info,cards,wanted,builds,selected,options.experimental,options.retry_engines,known)
    groups=[]
    for item in planned:
        if item["state"] in ("not_compatible","refused"):
            say(event="speed_arm",**item)
            continue
        w=item["way"];motor=item["engine"];own_cards=item["devices"]
        kind="" if motor=="base" else motor
        params=dict(engine=kind) if kind else {}
        if item["managed"]:params.update(build=item["build"],backend=item["backend"])
        if engine.whole(kind):seeds=[dict(context=context)]
        elif kind=="ollama":
            seeds=[dict(context=context,batch=n) for n in (256,512,1024,2048)]
            seeds.extend(dict(context=context,threads=n) for n in set(cpu.values()))
        else:
            basic=layouts(about,own_cards,context,kind) if kind in ("lmstudio","strata") else layouts(about,own_cards,context)
            seeds=[l for _,l in basic if tuner.way(l)==w]
            if not seeds:
                fallback=way_layout(about,own_cards,context,w)
                if not fallback:continue
                seeds=[fallback]
        def within(layout):
            clean={k:v for k,v in layout.items() if k not in ("engine","backend","build")}
            return dict(clean,**params)
        plain=within(seeds[0]);zero=dict(context=context,cards=plain.get("cards",[]),zero=True,zero_way=w,**params)
        arm=history.arm_of(about,zero)
        local=[r for r in known if r.get("arm")==arm["arm"]]
        previous=[r["layout"] for r in history.seeds(model,arm)]
        shared=[tuner.here(r["layout"],own_cards) for r in engine.read(tuner.SHARED).get(model,[])[:6]]
        queue=[("seed",within(l)) for l in previous]+[("shared",within(l)) for l in shared if l and l.get("engine","")==kind and tuner.way(l)==w]+[("way",within(l)) for l in seeds]
        groups.append(dict(item,zero=zero,seed=plain,queue=queue,rows=local,durations=[],index=len(groups)+1,failures=0))
    if not groups:return say(event="speed_end",model=model,saved=False,ended="engine",tried=0)
    # One way is finished before the next begins. The person chooses whether a way is run on every chosen engine first, or every way on one engine first.
    engines_seen=list(dict.fromkeys(g["engine"] for g in groups))
    def way_place(g):return wanted.index(g["requested"]) if g["requested"] in wanted else len(wanted)
    # The way that holds the star goes first among its engine's ways, so the numbers on screen are the real order from the start.
    star_arm=next((r["arm"] for r in known if r.get("star") and r.get("ok")),None)
    groups.sort(key=(lambda g:(way_place(g),engines_seen.index(g["engine"]))) if options.order=="way" else (lambda g:(engines_seen.index(g["engine"]),g["arm"]!=star_arm,way_place(g))))
    for i,g in enumerate(groups):g["index"]=i+1
    adaptive=adaptive or greedy
    budget=max(1,options.budget or per_way or advice["per_way"])
    continuing=bool(options.until or options.forever)
    planner.schedule(groups,options.unit,budget)
    per=groups[0]["tries_planned"]
    end=float("inf")
    if options.until:
        now=datetime.datetime.now()
        finish=now.replace(hour=options.until.tm_hour,minute=options.until.tm_min,second=0,microsecond=0)
        if finish<=now:finish+=datetime.timedelta(days=1)
        end=finish.timestamp()
    def more():return not stopping.is_set() and time.time()<end
    def count(g):return len({r.get("key") or id(r) for r in g["rows"] if not r.get("check_only")}) # distinct configurations, the same count the plan and the screen use
    cv=0;samples=[]
    def rank(r):return bench.order(r,optimizer.score(r,options.objective))
    def floor():return optimizer.floor(cv,max(3,len(samples))) # A smaller difference cannot be told from chance.
    def choose(rows):return optimizer.choose(rows,options.objective,floor(),(baseline or {}).get("right",0))
    def leader(g):return choose(g["rows"])
    def leaders():return sorted([r for g in groups if (r:=leader(g))],key=rank)
    stand=lift["key"] if lift else "" # The base of an improvement stands as the best until another one was confirmed.
    def champion():return all_local.get(stand) or lift if lift else choose([r for r in all_local.values() if r.get("arm") in {g["arm"] for g in groups}])
    def metrics(r):
        return {k:r.get(k) for k in ("cold","warm","cached","cv","older","health","arm","key","reading","writing","first_word","estimated","score","step","ok","right","quality","why")} if r else {}
    def status(g,state):
        # What the person sees is the fastest measured, as on the results page. leader() may keep an equal one to search from.
        good=[r for r in g["rows"] if r.get("ok") and r.get("step")];top=min(good,key=bench.order) if good else leader(g)
        detail=metrics(top);detail["arm"]=g["arm"]
        plain=current(g) # The setup's own first run without settings, measured now or stored from an earlier search.
        say(event="speed_way",way=g["way"],state=state,tries=count(g),best_step=top["step"] if top else None,first_step=plain["step"] if plain and plain.get("ok") else None,error=g.get("error",""),**detail)
    def ident(layout):return history.fields(about,layout)["key"]
    def current(g):
        key=ident(g["zero"])
        return next((r for r in g["rows"] if r.get("key")==key),None)
    def next_layout(g):
        # The best of the other setups of this engine, the quickest first, also of those that are not part of this search.
        homes={}
        for r in all_local.values():
            if r.get("ok") and not r.get("older") and r.get("arm")!=g["arm"] and str(r.get("arm")).split("|")[0]==g["arm"].split("|")[0] and not (r["layout"].get("zero") or r["layout"].get("stock")) and bench.passed(r):homes.setdefault(r["arm"],[]).append(r)
        g["others"]=[min(rows,key=bench.order)["layout"] for rows in sorted(homes.values(),key=lambda rows:min(map(bench.order,rows)))][:3]
        return optimizer.propose(g,about,leader(g),rank,lambda l:ident(l) in saved_keys,options,continuing,floor())
    total=0 if continuing or lift else most if adaptive else sum(max(0,g["tries_planned"]-count(g)) for g in groups)
    rates=ceiling.rates(info)
    for g in groups:
        g["rates"]={d["id"]:rates.get(d["name"]) for d in g.get("devices",())}
        g["limit"]=reachable(about,g,info)
    limit=max((g["limit"] for g in groups if g["limit"]),default=None)
    say(event="speed_start",model=model,settings=(before or {}).get("layout",{}),cards=cards,mb=about["mb"],most=total,known=len(known))
    def brief(g):
        return {k:g.get(k) for k in ("arm","engine","build","backend","way","requested","state","experimental","tries_done","tries_planned","zero_key","devices","index","error","limit")}
    say(event="speed_arms",arms=list(map(brief,groups)),mode=options.unit,budget=budget,until=time.strftime("%H:%M",options.until) if options.until else "")
    say(event="speed_plan",case=advice["case"],scope=scope,mode="adaptive" if adaptive else "even",per_way=per,ways=list(map(brief,groups)),most=total,skipped=[w for w in wanted if all(g["requested"]!=w for g in groups)])
    number=0;started=time.monotonic();check_time=0;last_arm=None;baseline=None;exhausted=set();pages=0
    # A full load costs about one try. Reserve three opening loads only on long searches.
    checks=not options.no_checks and (continuing or total>=20)
    def fits_checks(seconds):
        return checks and check_time+seconds<=.05*(time.monotonic()-started) and time.time()+seconds<end
    say(event="speed_freed",ollama=free_cards()) # Nothing else stays on the cards while this search measures.
    def climb(g):
        """One setting after another around the result that the person chose."""
        nonlocal total,stand
        first=all_local.get(lift["key"]) or lift
        stock_of(g)
        bare=current(g)
        if more() and g["engine"]!="localmaxxer" and not g.get("conflict") and (not bare or bare.get("older") and bare.get("ok")):measure_one(g,"check" if bare else "zero",g["zero"],bool(bare))
        # One lucky run is no base. It is measured until there are two of them with the test of today.
        for _ in range(2):
            if more() and sum(1 for s in first.get("samples",[]) if s.get("ok") and s.get("bench")==bench.VERSION)<2:
                measure_one(g,"check",first["layout"],True);first=all_local.get(first["key"]) or first
        if not more() or not first.get("ok"):return first
        if "space" not in g:optimizer.configure(g,about,options)
        def measure(layout,again):
            key=ident(layout);known_=all_local.get(key)
            if again or known_ and known_.get("older"):measure_one(g,"check",layout,True)
            elif not known_:measure_one(g,"improve",layout)
            return all_local.get(key) if not stopping.is_set() else None
        def tell(**row):
            nonlocal stand
            # What is left: the rest of this setting and a few values of each setting after it.
            if row["event"]=="speed_improve":
                spent=statistics.mean(g["durations"]) if g["durations"] else 75
                if row["state"] in ("helped","same","nothing"):say(event="speed_eta",tries_left=0,seconds_left=round(spent*(4*climber.left+3)))
                if row["state"]=="helped":stand=climber.base["key"];say(event="speed_best",scope="champion",gain_pct=0,vs="start_point",**metrics(climber.base))
            say(**row)
        climber=improve.Climb(g,about,first,measure,more,tell,ident);total=10**6
        if not g.get("conflict"):climber.run()
        status(g,"done");return climber.base
    def switch(arm):
        nonlocal last_arm
        if last_arm and arm!=last_arm:
            # Another way or other cards: unload, wait until the memory is really free, then a longer rest.
            live.phase("unloading",done_arm=last_arm,next_arm=arm)
            engine.release()
            if last_arm.startswith("lmstudio@"):engines.rest()
            engine.settled(60,stopping.is_set)
            live.phase("settling",of_seconds=30)
            if stopping.wait(30):return False
        elif last_arm:
            # The same way on the same cards: only the settings change, so a short cool-down is enough.
            live.phase("cooling",of_seconds=12)
            if stopping.wait(12):return False
        last_arm=arm
        return more()
    def renewed(g):
        """After a check with the newer test the older rows of this way get a better estimate."""
        now={r["key"]:r for r in history.rows(model) if r.get("older")}
        for r in g["rows"]:
            if r.get("older") and r.get("key") in now:r.update({k:now[r["key"]][k] for k in ("step","score")})
    def stock_of(g):
        """The engine of this group as a person installs it, measured once for each build."""
        if g["engine"] not in STOCK and not custom.known(g["engine"]):return None
        layout=dict(context=context,stock=True,**{k:v for k,v in g["zero"].items() if k in ("engine","build","backend")});key=ident(layout)
        found=all_local.get(key)
        if found and found.get("bench")==bench.VERSION or not more():return found
        saved_keys.discard(key)
        measure_one(dict(g,arm=history.arm_of(about,layout)["arm"],way="stock",requested="stock",devices=g["devices"],rows=[],durations=[],failures=0),"stock",layout,bool(found)) # An earlier run is there: this one is stored beside it and takes its place.
        return all_local.get(key)
    def measure_one(g,stage,layout,check=False):
        nonlocal number,check_time
        key=ident(layout)
        if not check and key in saved_keys:return None
        if not more():return None
        check_started=time.monotonic()
        question=not check or not (layout.get("zero") or layout.get("stock")) and (all_local.get(key) or {}).get("quality") is None # A best that nobody questioned yet is questioned now, or it could never be named the winner.
        live.phase("checking" if check else "preparing",check=check,first=bool(layout.get("zero") or layout.get("stock")),arm=g["arm"],way=g["way"],engine=layout.get("engine") or "base",index=g["index"],groups=len(groups),number=0,overall=0,devices=[],done_arm="",next_arm="")
        if not switch(g["arm"]):return None
        busy=optimizer.preflight(options,continuing,more,live.phase,stopping)
        if not more():return None
        aside=check or stage=="stock" # Not one of the tries that the person asked for.
        if not aside:say(event="speed_arm",**dict(brief(g),state="running",of=len(groups),tries_done=count(g),tries_planned=g.get("target",g["tries_planned"])))
        then=time.monotonic();top=leader(g);w=g["way"]
        names={d["id"]:d["name"] for d in g.get("devices",cards)}
        prior=(top or {}).get("layout",{})
        k=next((k for k in sorted(set(layout)|set(prior)) if k not in ("plain","zero","zero_way","engine","build","backend") and layout.get(k)!=prior.get(k)),"")
        def value(data):
            v=data.get(k,"")
            return "/".join(names.get(i,str(i)) for i in v) if isinstance(v,list) else str(v)
        why="run.recheck" if check else "run.config_stock" if stage=="stock" else "run.config_zero" if stage=="zero" else "run.seed" if not prior or stage=="seed" else "run.changing"
        say(event="speed_change",arm=g["arm"],setting=k,old=value(prior),new=value(layout),stage=stage,why_key=why)
        live.phase("checking" if check else "preparing",arm=g["arm"],way=w,engine=layout.get("engine") or "base",devices=[names.get(c,c) for c in layout.get("cards",[])],number=0 if aside else count(g)+1,of=0 if stage=="stock" else g.get("target",per),index=0 if aside else g["index"],groups=len(groups),overall=0 if aside else number+1,total=total,check=check)
        if not aside:say(event="speed_try",setting=stage,value=layout,way=w,number=number+1,all=total,arm=g["arm"])
        if layout.get("engine")=="ollama":
            private=None
            try:
                private=adapters.PrivateOllama(about,layout,120,stopping.is_set)
                if not private.ready:raise RuntimeError("ollama serve")
                talk=Ollama(model,ollama_options(model,layout),private.url)
                result=workload(talk,about["sees"],phase=live.phase,monitor=True)
                if result and result["ok"]:
                    result["places"]=lies=talk.places();whole=sum(lies.values()) or 1
                    result["health"]=[dict(code="cpu_only",args=[]) if not lies.get("cards") else dict(code="part_off",args=[round(100*lies["memory"]/whole)])] if lies.get("memory",0)>.15*whole and "threads" not in layout and "num_gpu" not in layout and g.get("devices",cards) else []
                if result and result["ok"] and question and result["step"]<=1.5*((champion() or {}).get("step") or 9999):result["quality"]=understands(talk)
            except (OSError,ValueError,KeyError,RuntimeError) as exc:result=dict(ok=False,why="failed",step=9999,right=0,error=str(exc),start_failed=True)
            finally:
                if private:private.close()
        else:result=lay(about,layout,None if check else top,note=stage,deep=question,phase=live.phase,persist=False,devices=g.get("devices",()),info=info,quickest=(champion() or {}).get("step")) # A way that is far behind is not asked to prove that it understands.
        if not result:return None
        result.update(busy=busy,need=optimizer.estimate(about,layout))
        if check and baseline and top and not top.get("older") and result.get("ok") and result["step"]>top["step"]*(1+floor()):result["drift"]=True
        result["experimental"]=g.get("experimental",False)
        if result.get("start_failed") and result.get("why")!="no_room":
            g["failures"]=g.get("failures",0)+1
            g["error"]=result.get("error","")
        row=history.add(model,layout,result,stage,check=check)
        saved_keys.add(key);all_local[key]=row
        g["rows"][:]=[r for r in g["rows"] if r.get("key")!=key]+[row]
        duration=time.monotonic()-then
        if check:
            if baseline and champion():
                best_now=champion()
                change=round(100*(baseline["step"]/max(.001,best_now["step"])-1),1) if baseline.get("ok") else 0
                say(event="speed_best",scope="champion",gain_pct=change,vs="start_point",**metrics(best_now))
            check_time+=time.monotonic()-check_started
            if stage in ("stock","zero") or layout.get("zero"):say(event="speed_stock" if stage=="stock" else "speed_zero",**metrics(row))
            renewed(g)
            return result
        if stage=="stock":
            say(event="speed_stock",**metrics(row))
            return row
        number+=1;g["durations"].append(duration)
        say(event="speed_result",setting=stage,value=layout,way=w,better=leader(g) is row,**metrics(row))
        if stage=="zero":say(event="speed_zero",**metrics(row))
        if leader(g) is row:
            for scope,ref in (("arm",current(g)),("champion",baseline)):
                if scope=="champion" and champion() is not row:continue
                gain=100*(ref["step"]/max(.001,row["step"])-1) if ref and ref.get("ok") else 0
                say(event="speed_best",scope=scope,gain_pct=round(gain,1),vs="zero" if scope=="arm" else "start_point",**metrics(row))
        left=max(0,total-number)
        if not continuing and not lift:say(event="speed_eta",tries_left=left,seconds_left=round(statistics.mean(g["durations"])*left+30*sum(count(x)<x["tries_planned"] for x in groups[g["index"]:])))
        status(g,"tuning")
        return row
    for g in groups:
        status(g,"waiting")
        z=current(g)
        if z:say(event="speed_zero",**metrics(z))
    star=next((r for r in known if r.get("star") and r.get("ok")),None)
    began_with=None
    if not star and before and before.get("result",{}).get("ok"):
        star=dict(before["result"],layout=before["layout"])
        star.update(history.fields(about,before["layout"]))
    if lift:star=lift # The base stands for "before", whatever the model uses now.
    # Owner's rule: a search is compared only with the engines and setups that were chosen. A best result of another setup is no starting point here.
    chosen_arms={g["arm"] for g in groups}
    elsewhere=star if star and not lift and star.get("arm") not in chosen_arms else None
    if elsewhere:star=None
    starred=next((g for g in groups if star and g["arm"]==star["arm"]),None)
    if starred and starred is not groups[0] and options.order=="engine" and starred["engine"]==groups[0]["engine"]:
        groups.remove(starred);groups.insert(0,starred)
        for i,g in enumerate(groups):g["index"]=i+1
    # The rule of every search: before any setting is touched, the engine is measured exactly as it is installed. Everything later is compared with that.
    plain_first=stock_of(groups[0]) if continuing or any(count(g)<g["tries_planned"] for g in groups) else None
    first=groups[0]
    if star and not (starred is groups[0]):
        # The way with the star was not chosen (or is not first): its stored numbers are the starting point, and nothing outside the chosen ways is measured.
        checks_open=False
    elif star:first=starred;checks_open=True
    elif more() and (continuing or count(first)<first["tries_planned"]):
        began_with=plain_first if first is groups[0] else stock_of(first)
        if not (began_with and began_with.get("ok")) and not current(first):measure_one(first,"zero",first["zero"])
    if not star:checks_open=True
    if began_with and not began_with.get("ok"):began_with=None
    start=star or began_with or current(first) or leader(first)
    opening=(total>=60 if not continuing else end-time.time()>=60*max(90,(start or {}).get("load") or 0))
    if checks and checks_open and opening and start and start.get("ok"):
        for _ in range(3):
            if not more():break
            r=measure_one(first,"check",start["layout"],True)
            if r and r.get("ok"):samples.append(r)
    if not lift and start and start.get("older") and starred and start.get("arm")==starred["arm"] and more():
        # Numbers of an earlier test are never set against those of this one.
        r=measure_one(starred,"check",start["layout"],True);start=all_local.get(start.get("key")) or start
    baseline=dict(metrics(start))
    if samples:
        for k in ("step","score","reading","writing","first_word"):
            vals=[r[k] for r in samples if r.get(k)!=None]
            if vals:baseline[k]=statistics.median(vals)
    scores=[r["step"] for r in (samples or (start or {}).get("samples",[])[-3:]) if r.get("ok") and r.get("step")]
    cv=statistics.stdev(scores)/max(.001,statistics.mean(scores)) if len(scores)>1 else (start or {}).get("cv") or 0
    if baseline:
        say(event="speed_start_point",**dict(baseline,cv=cv,floor=floor()))
        say(event="speed_base",engine=start["layout"].get("engine") or "base",**baseline)
        if champion():
            existing=champion()
            gain=100*(baseline["step"]/max(.001,existing["step"])-1) if baseline.get("ok") else 0
            say(event="speed_best",scope="champion",gain_pct=round(gain,1),vs="start_point",**metrics(existing))
    if web and more() and (continuing or total>number):
        live.phase("preparing",check=False,arm="",way="",devices=[],index=0,number=0,overall=0)
        say(event="speed_web")
        tips,pages=tuner.tips(model,about,cards,cpu,stopping.is_set)
        for g in groups:
            for tip in tips:g["queue"].append(("tip",dict(g["seed"],**tip["change"])))
        say(event="speed_tips",pages=pages,tips=len(tips))
    last_check=time.monotonic();at=0;turn=0;enough={}
    def ends(g,tried,idle):
        """Why more tries on this way cannot help, or nothing. Every way first gets its equal share of tries."""
        top=leader(g)
        # In an even comparison the person set the tries of each setup, and every setup gets all of them.
        if options.forever or not top or tried<(MINIMUM if adaptive else max(MINIMUM,g["tries_planned"])):return ""
        if g["limit"] and not guesses(top) and top.get("bench")==bench.VERSION and (top.get("writing") or 0)>=.9*g["limit"] and (top.get("cached") or 0)>=.5 and idle>=3:return "ceiling"
        return "flat" if idle>=IDLE else ""
    lifted=climb(groups[0]) if lift and more() else None
    while more() and not lift:
        active=[g for g in groups if g["arm"] not in exhausted and g["arm"] not in enough]
        if not active or (not continuing and number>=total):break
        active=planner.ordered(active,turn,adaptive,continuing,leader,rank)
        if not active:break
        previous=number
        for g in active:
            target=count(g)+max(1,options.rounds_block)-int(turn==0 and g is groups[0] and not star and number==1) if continuing else max(g["tries_planned"],count(g)+1) if adaptive else g["tries_planned"]
            g["target"]=target
            if not more():break
            if turn==0:
                stock_of(g)
                # The same rule for every way: its first run has no setting at all, only the place. A run of an earlier test is measured once more.
                bare=current(g)
                if not bare:
                    if g["engine"]!="localmaxxer" and not g.get("conflict"):measure_one(g,"zero",g["zero"])
                elif bare.get("older") and bare.get("ok") and more():measure_one(g,"check",g["zero"],True)
                held_by=leader(g)
                if held_by and held_by.get("older") and more():measure_one(g,"check",held_by["layout"],True)
            say(event="speed_arm",**dict(brief(g),state="starting",of=len(groups),tries_done=count(g),tries_planned=target))
            idle=tried=0
            while count(g)<target and more() and (continuing or number<total):
                proposal=next_layout(g)
                if not proposal:
                    exhausted.add(g["arm"]);status(g,"no_more");break
                was=leader(g)
                if not measure_one(g,*proposal):break
                tried+=1;idle=0 if leader(g) is not was else idle+1
                if g["failures"]>=3 or g["rows"][-1].get("why")=="refused":
                    g["state"]="refused" if g["rows"][-1].get("why")=="refused" else "not_compatible"
                    exhausted.add(g["arm"]);status(g,g["state"]);break
                why=ends(g,tried,idle)
                if why:
                    enough[g["arm"]]=why;say(event="speed_stop",arm=g["arm"],way=g["way"],reason=why,tries=tried,limit=g["limit"],floor=floor());break
                if checks and number>=20 and (number-at>=20 or time.monotonic()-last_check>=2700) and champion():
                    champ=champion()
                    if champ["arm"]==g["arm"] and fits_checks(statistics.mean(g["durations"])):
                        sample=measure_one(g,"check",champ["layout"],True)
                        if sample and sample.get("drift") and fits_checks(60+statistics.mean(g["durations"])):
                            live.phase("drift",of_seconds=60)
                            check_time+=60
                            if not stopping.wait(60) and more():measure_one(g,"check",champ["layout"],True)
                        last_check=time.monotonic();at=number
            if g["arm"] in enough:status(g,enough[g["arm"]])
            elif g["arm"] not in exhausted:status(g,"done")
            elif g["state"] not in ("refused","not_compatible"):
                g["state"]="no_room" if g["rows"] and all(r.get("why")=="no_room" for r in g["rows"]) else "exhausted"
                status(g,g["state"])
            say(event="speed_arm",**dict(brief(g),state=g["state"] if g["arm"] in exhausted else "done",of=len(groups),tries_done=count(g)))
        turn+=1
        if not continuing and not adaptive:break
        if previous==number and not (adaptive and turn==1):break
    if last_arm and last_arm.startswith("lmstudio@"):engines.rest()
    ranked=leaders()
    if checks and more() and len(ranked)>1 and ranked[1]["step"]<=ranked[0]["step"]*1.05:
        finalists=[next(g for g in groups if g["arm"]==r["arm"]) for r in ranked[:2]]
        expected=sum(statistics.mean(g["durations"] or [60])+30 for g in finalists)*2
        if fits_checks(expected):
            for g in [finalists[0],finalists[0],finalists[1],finalists[1]]:
                if not more() or not fits_checks(30+statistics.mean(g["durations"] or [60])):break
                measure_one(g,"check",leader(g)["layout"],True)
            ranked=leaders()
    looked=set()
    for _ in range(3):
        # The winner is named only from the test of today, and only after its answers were checked.
        top=champion();home=next((g for g in groups if top and g["arm"]==top.get("arm")),None)
        if not top or top["key"] in looked or not (top.get("older") or top.get("quality") is None) or not home or not more():break
        looked.add(top["key"])
        measure_one(home,"check",top["layout"],True)
    ranked=leaders()
    best=champion()
    # The new base was measured twice. A single lucky run does not stand above it.
    if lifted and lifted.get("ok") and (not best or best.get("arm")==lifted.get("arm") or lifted["step"]<=best["step"]):best=lifted
    for g in groups:
        if best and g["arm"]==best["arm"]:status(g,"leader")
    reason=""
    if stopping.is_set():reason="stopped"
    elif not best:reason="none"
    elif best.get("key")==baseline.get("key"):reason="current"
    elif session_only(best["layout"]):reason="session"
    elif best not in ranked:reason="outside"
    # The model keeps a faster setup of another engine or place that was not part of this search.
    elif elsewhere and elsewhere.get("step") and elsewhere["step"]<=best.get("step",math.inf):reason="outside"
    elif best.get("quality") is None or best.get("right",0)<baseline.get("right",0):reason="quality"
    elif baseline.get("ok") and not optimizer.score(best,options.objective)*(1+floor())<optimizer.score(baseline,options.objective):reason="noise"
    saved=not reason
    if saved and best["layout"].get("engine")=="ollama":
        if not held:keep(model,ollama_options(model,best["layout"]));engine.choose(model,"")
    elif saved:engine.store(model,best["layout"].get("engine") or "fast",best["layout"],metrics(best),choose=not held)
    gain=round(100*(baseline["step"]/max(.001,best["step"])-1),1) if baseline.get("ok") and best else None
    # Out of the box: the engine as a person installs it. First that of the best result, else the quickest one that was measured.
    plains=[r for r in all_local.values() if r.get("stage")=="stock" and r.get("ok") and r.get("step") and str(r.get("arm")).split("|")[0] in {g["build"] for g in groups}]
    # The fair comparison is the first run in the same place. The free choice of the engine stands in where there is none.
    bare=next((r for r in all_local.values() if best and r.get("arm")==best.get("arm") and r["layout"].get("zero") and r.get("ok") and r.get("step")),None)
    plain=bare or next((r for r in plains if best and r.get("build")==best.get("build")),None) or min(plains,key=lambda r:r["step"],default=None)
    say(event="speed_end",report=report_of(plain,best,[r for r in all_local.values() if best and r.get("arm")==best.get("arm")],limit,floor()),stops=enough,limit=limit,floor=floor(),plain=metrics(plain),model=model,saved=saved,keep_reason=reason,before=baseline,after=metrics(best),start_point=baseline,champion=metrics(best),leaders=list(map(metrics,ranked)),exhausted=sorted(exhausted),gain_pct=gain,tried=number,known=len(known),held=held,empty=len(exhausted)==len(groups),moved=saved and not held,quicker=saved and held,online_read=bool(web and pages),pages=pages,ended="stopped" if stopping.is_set() else "done",ways=ways_of([r for g in groups for r in g["rows"]]))

def ollama_options(model,layout):
    if layout.get("stock"):return dict(num_ctx=layout["context"])
    options=dict(stored(model),num_ctx=layout["context"])
    for axis,field in (("batch","num_batch"),("threads","num_thread"),("num_gpu","num_gpu")):
        options.pop(field,None)
        if axis in layout:options[field]=layout[axis]
    return options

def session_only(layout):
    return engine.whole(layout.get("engine")) and not custom.known(layout.get("engine")) or layout.get("engine")=="ollama" and any(k in layout for k in ("library","spread","flash","pack"))

def star(model,which):
    """The person chooses which configuration is loaded with the model. The quickest one is followed when a later search finds a better one; any other choice stays."""
    rows=engine.tries(model);row=next((r for r in rows if r["id"]==which and r.get("ok")),None)
    if not row or session_only(row["layout"]):return say(event="star",model=model,done=False,rows=rows)
    layout=row["layout"]
    if layout.get("engine")=="ollama":
        keep(model,ollama_options(model,layout));engine.choose(model,"")
    else:engine.store(model,"pick",layout,dict({k:row[k] for k in engine.SHOWN if k in row},picked=True));engine.release()
    engine.hold(model,row is not rows[0]);say(event="star",model=model,done=True,rows=engine.tries(model),cards=(engine.program() or (0,0,[]))[2])

# ---- profiles for other people ----
def share(model,name,file):
    about=engine.facts(model);row=(engine.profiles(model).get("profiles") or {}).get(name)
    if not about or not row or not engine.program():return say(event="share_end",model=model,done=False)
    try:Path(file).write_text(json.dumps(tuner.card_of(model,about,row,engine.read(SEEN).get(model),studio.map_of(model)["score"],version()),ensure_ascii=False,indent=1),encoding="utf-8")
    except OSError:return say(event="share_end",model=model,done=False)
    say(event="share_end",model=model,done=True)
def version():
    here=Path(__file__).resolve().parent
    for file in (here/"VERSION.txt",here/"VERSION",here.parent/"VERSION"):
        try:return file.read_text(encoding="utf-8").split()[0][:40]
        except (OSError,IndexError,ValueError):continue
    return ""
def take(file):
    """Reads a profile of somebody else. It is only remembered for comparing; the next search measures it here before it can be used."""
    try:
        if Path(file).stat().st_size>200000:raise ValueError
        row=tuner.accept(Path(file).read_text(encoding="utf-8-sig"))
    except (OSError,ValueError,TypeError,AttributeError):return say(event="take_end",done=False)
    rows=engine.read(tuner.SHARED);mine=[r for r in rows.get(row["model"],[]) if r!=row];rows[row["model"]]=([row]+mine)[:20];engine.write(tuner.SHARED,rows);say(event="take_end",done=True,model=row["model"],installed=any(m["name"]==row["model"] for m in installed()[1]))

# ---- what the model sees ----
def sights():
    """Pictures with a known answer: small letters, places, small differences. Nothing on the screen is touched."""
    import random
    dice=random.Random(7);word=lambda:"".join(dice.choice("ABCDEFHKLMNPRTUVWXYZ234679") for _ in range(6));tests=[]
    for size in (28,18,13,10):
        w=word();tests.append((f"read_{size}",f"Read the code that stands in the middle of the picture.",picture(lambda d,w=w,size=size:d.text((640,360),w,fill="#202020",font=letters(size),anchor="mm")),lambda v,w=w:str(v).replace(" ","").upper()==w))
    def scene(d):
        for i,name in enumerate(("Open","Save","Print","Share","Close","Help")):button(d,(140+i%3*360,150+i//3*260,360+i%3*360,220+i//3*260),name,24)
    for name,(x,y) in (("Print",(970,185)),("Close",(610,445))):
        tests.append(("point",f"Where is the middle of the button {name}? The answer is a list of two numbers from 0 to 1000: how far from the left edge and how far from the top edge, in thousandths of the picture.",picture(scene),lambda v,x=x,y=y:isinstance(v,list) and len(v)==2 and all(isinstance(n,(int,float)) for n in v) and abs(v[0]*1.28-x)<=70 and abs(v[1]*.72-y)<=30))
    def boxes(d):
        for i,name in enumerate(("Sound","Light","Alarm","Clock")):
            y=140+i*110;d.rectangle((400,y,430,y+30),outline="#404040",width=2,fill="white");d.text((460,y+15),name,fill="#202020",font=letters(24),anchor="lm")
            if name=="Alarm":d.line((406,y+15,413,y+24,425,y+6),fill="#0B6E4F",width=4)
    tests.append(("marked","Which one of the four boxes is checked? Answer with its name.",picture(boxes),lambda v:str(v).strip().lower()=="alarm"))
    def pale(d):button(d,(200,300,440,370),"Next",24);button(d,(520,300,760,370),"Install",24,"#F0F2F3","#B9C0C4");button(d,(840,300,1080,370),"Cancel",24)
    tests.append(("disabled","One button is pale because it cannot be pressed now. Answer with the text on it.",picture(pale),lambda v:str(v).strip().lower()=="install"))
    def colours(d):
        for i,c in enumerate(("#C62828","#2E7D32","#1565C0","#F9A825")):d.ellipse((140+i*280,280,260+i*280,400),fill=c)
    tests.append(("colour","Which circle from the left is green? Answer with its number, 1 for the first.",picture(colours),lambda v:str(v).strip()=="2"))
    def count(d):
        for x,y in ((200,150),(500,420),(820,200),(1050,520),(300,560)):d.polygon([(x,y-45),(x+45,y+40),(x-45,y+40)],fill="#7B1FA2")
        for x,y in ((700,560),(1000,120)):d.rectangle((x-35,y-35,x+35,y+35),fill="#7B1FA2")
    tests.append(("count","How many triangles are there? Do not count other shapes.",picture(count),lambda v:str(v).strip()=="5"))
    return tests
def looked(talk,question,image,right):
    try:answer=say_json(talk.chat([dict(role="user",content=[dict(type="text",text=question+' Answer only with JSON that has one field named result.'),image])],60,180,response_format=dict(type="json_object"))["choices"][0]["message"]["content"]).get("result","")
    except (OSError,ValueError,KeyError):answer=""
    return bool(right(answer)),str(answer)[:40]
def see(model):
    about=engine.facts(model)
    if not about or not about["sees"]:return say(event="see_end",model=model,score=0,passed=0,tests=0,sees=False)
    tests=sights();say(event="see_start",model=model,tests=len(tests));one=engine.chosen(model);server=None;rows=[]
    try:held=any(m.get("name")==model for m in ask("/api/ps").get("models",[]))
    except (OSError,ValueError):held=True
    try:
        port=one and engine.release();server=engine.start(about,one["layout"],240,stopping.is_set) if one else None
        talk=server if server and server.ready else Ollama(model,dict(stored(model),num_ctx=max(8192,stored(model).get("num_ctx",0))))
        for name,question,image,right in tests:
            if stopping.is_set():break
            began=time.monotonic();passed,answer=looked(talk,question,image,right)
            rows.append(dict(test=name,passed=passed,answer=answer,seconds=round(time.monotonic()-began,1)));say(event="see_result",number=len(rows),tests=len(tests),**rows[-1])
    finally:
        if server:server.close()
        if not (server and server.ready) and not held:unload(model)
    good=sum(r["passed"] for r in rows);small=[int(r["test"][5:]) for r in rows if r["test"].startswith("read_") and r["passed"]]
    out=dict(model=model,score=round(100*good/max(1,len(rows))),passed=good,tests=len(rows),smallest=min(small) if small else 0,points=sum(r["passed"] for r in rows if r["test"]=="point"),seconds=round(statistics.median([r["seconds"] for r in rows] or [0]),1),time=time.strftime("%Y-%m-%d %H:%M"))
    if len(rows)==len(tests):seen=engine.read(SEEN);seen[model]=dict(seen.get(model) or {},**out);engine.write(SEEN,seen)
    say(event="see_end",sees=True,**out)

def aims():
    """Small buttons at known places in windows of different sizes, asked in both ways of naming a place. Nothing on the screen is touched."""
    import random
    dice=random.Random(11);tests=[]
    for w,h in ((640,400),(802,507),(1280,720),(1440,900)):
        signs=dice.sample("ABCDEFGHKLMNPRSTUVWXYZ",12);spots={}
        while len(spots)<12:
            x,y=dice.randrange(30,w-30),dice.randrange(30,h-30)
            if all(abs(x-a)>44 or abs(y-b)>44 for a,b in spots.values()):spots[signs[len(spots)]]=(x,y)
        def draw(d,spots=spots):
            for sign,(x,y) in spots.items():button(d,(x-13,y-13,x+13,y+13),sign,15)
        shot=picture(draw,(w,h))
        for sign in signs[:2]:
            x,y=spots[sign]
            for scale,words in (("grid","two whole numbers from 0 to 999: how far from the left edge and how far from the top edge on a grid over the whole picture"),("pixels",f"two whole numbers: x and y in pixels of the picture, which is {w} wide and {h} high")):
                def right(v,x=x,y=y,w=w,h=h,scale=scale):
                    if not isinstance(v,list) or len(v)!=2 or not all(isinstance(n,(int,float)) for n in v):return False
                    a,b=(v[0]*w/1000,v[1]*h/1000) if scale=="grid" else v
                    return abs(a-x)<=14 and abs(b-y)<=14
                tests.append((scale,f"Where is the middle of the small button with the letter {sign}? The answer is a list of {words}.",shot,right))
    return tests
SHARPNESS=({},dict(see_min=1024),dict(see_min=1536),dict(see_min=2048),dict(see_min=3072,see_max=4096))
def clear(model):
    """The best way to take in pictures: how finely, and in which scale the model names a place. Every way is measured once and remembered. The one with the most right answers is used."""
    about=engine.facts(model);one=engine.chosen(model)
    if not about or not about["sees"] or not one or one["layout"].get("engine")!="llama":return say(event="clear_end",model=model,done=False)
    base={k:v for k,v in one["layout"].items() if k not in ("see_min","see_max")};now={k:one["layout"][k] for k in ("see_min","see_max") if one["layout"].get(k)}
    tests=sights()+aims();seen=engine.read(SEEN).get(model) or {};known=[r for r in seen.get("sharp",[]) if r.get("tests")==len(tests)];rows=[];count=0;engine.release();unload(model)
    todo=[w for w in SHARPNESS if not any(r["way"]==w for r in known)];say(event="see_start",model=model,tests=len(tests)*len(todo))
    for way in SHARPNESS:
        old=next((r for r in known if r["way"]==way),None)
        if old:rows.append(old);continue
        if stopping.is_set():break
        server=None;row=dict(way=way,tests=len(tests),sight=0,grid=0,pixels=0,seconds=0,ok=False,wrong=[]);times=[]
        try:
            server=engine.start(about,dict(base,**way),240,stopping.is_set)
            if server.ready:
                for name,question,image,right in tests:
                    if stopping.is_set():break
                    began=time.monotonic();passed,answer=looked(server,question,image,right);times.append(time.monotonic()-began);count+=1;key=name if name in ("grid","pixels") else "sight"
                    if passed:row[key]+=1
                    else:row["wrong"].append([name,answer])
                    say(event="see_result",number=count,tests=len(tests)*len(todo),test=name,passed=passed,way=way)
                row["ok"]=len(times)==len(tests)
        except (OSError,ValueError,KeyError,RuntimeError):pass
        finally:
            if server:server.close()
        if stopping.is_set():break
        row["seconds"]=round(statistics.median(times or [0]),1);row["right"]=row["sight"]+max(row["grid"],row["pixels"]);rows.append(row);say(event="clear_result",**row)
        keep_=engine.read(SEEN);keep_[model]=dict(keep_.get(model) or {},sharp=rows+[r for r in known if r not in rows]);engine.write(SEEN,keep_)
    good=[r for r in rows if r["ok"]];mine=next((r for r in good if r["way"]==now),None);changed=False;scale=""
    # Neither speed without quality nor quality without speed: a way that makes a whole step much longer is left out. Only when every quick one sees badly, a slower one may win.
    usual=next((r for r in good if not r["way"]),None);step=(one.get("result") or {}).get("step") or 0
    longer=lambda r:1 if not usual or not step else max(.1,step-usual["seconds"]+r["seconds"])/step
    for limit in (1.3,2,99):
        fit=[r for r in good if longer(r)<=limit]
        if any(r["right"]>=.6*(r["tests"]-len(aims())//2) for r in fit) or limit==99:break
    for r in rows:r["longer"]=round(longer(r),2);r["slow"]=bool(r["ok"] and r not in fit)
    good=fit;best=max(good,key=lambda r:(r["right"],r is mine,-r["seconds"]),default=None)
    # Seeing right comes first. One answer more can be chance, so only then a way that is clearly quicker is taken instead.
    if best:best=min((r for r in good if r["right"]>=best["right"]-1 and r["seconds"]<best["seconds"]*.7),key=lambda r:(-r["right"],r["seconds"]),default=best)
    if best and not stopping.is_set():
        hits=max(best["grid"],best["pixels"]);asked=len(aims())//2;missed=[n for n,_ in best["wrong"]];whole=best["tests"]-asked
        small=[int(n[5:]) for n in ("read_28","read_18","read_13","read_10") if n not in missed];keep_=engine.read(SEEN)
        keep_[model]=dict(keep_.get(model) or {},sharp=rows,model=model,score=round(100*best["right"]/whole),passed=best["right"],tests=whole,smallest=min(small,default=0),points=2 if hits>=asked*.85 else 1 if hits>=asked*.3 else 0,seconds=best["seconds"],time=time.strftime("%Y-%m-%d %H:%M"));engine.write(SEEN,keep_)
        if best["way"]!=now:engine.store(model,engine.profiles(model)["chosen"],dict(base,**best["way"]),one.get("result") or {});engine.release();changed=True
        if abs(best["grid"]-best["pixels"])>=2:
            # Which scale the model really means. A profile that the person switched off stays as it is.
            scale="grid" if best["grid"]>best["pixels"] else "pixels";stored_=studio.profiles();row=stored_.get(model)
            if not row or row.get("enabled") is not False:stored_[model]=dict(row or dict(enabled=True,source="tuned"),places=scale);studio.store(stored_)
    say(event="clear_end",model=model,done=bool(best),changed=changed,best=best,places=scale,rows=rows)

def own_layout(model,values):
    """A layout that a person typed. It is measured before it is stored, so that a model which does not start never becomes the one in use."""
    about=engine.facts(model);kind=((engine.chosen(model) or {}).get("layout") or {}).get("engine","") or ("llama" if (about or {}).get("own") else "");found=engine.program(kind);wrong=""
    if not about or not found:return say(event="layout_end",model=model,saved=False,wrong="engine")
    typed={}
    for part in values.split(","):
        key,_,value=part.partition("=")
        if value.strip():typed[key.strip()]=value.strip()
    layout=dict(context=NEEDED_CONTEXT,batch=512,cards=[c["id"] for c in found[2]][:1],**(dict(engine=kind) if kind else {}))
    try:
        if "shares" in typed:
            wrong="shares";shares=[float(x) for x in typed["shares"].split("/")]
            if len(shares)!=len(found[2]) or min(shares)<0 or max(shares)>1000:raise ValueError
            layout["cards"]=[c["id"] for c,s in zip(found[2],shares) if s>0]
            if len(layout["cards"])>1:layout["split"]=[s for s in shares if s>0]
        for key,low,high in (("layers",0,999),("context",2048,262144),("batch",32,8192),("threads",1,256),("threads_batch",1,256),("experts_out",0,999),("cache",0,65536),("ahead",1,16),("keep",1,16384),("prio",0,2)):
            if key in typed:
                wrong=key;layout[key]=int(typed[key])
                if not low<=layout[key]<=high:raise ValueError
        for key,known in (("flash",("on","off")),("way",("row",)),("pack",("q8_0","q4_0")),("guess",tuner.GUESSES),("guesser",("built","beside","beside2")),("draft",[c["id"] for c in found[2]]),("eyes",[c["id"] for c in found[2]]),("last",[c["id"] for c in found[2]])):
            if key in typed:
                wrong=key
                if typed[key] not in known:raise ValueError
                layout[key]=typed[key]
        last=layout.pop("last","")
        if last in layout["cards"] and len(layout["cards"])>1:
            # The last layers, and the guesser inside the model, lie on the card that is named last.
            pairs=sorted(zip(layout["cards"],layout["split"]),key=lambda one:one[0]==last);layout["cards"]=[c for c,_ in pairs];layout["split"]=[s for _,s in pairs]
        if layout.get("guesser"):
            wrong="guesser"
            if not about.get(dict(built="built",beside2="draft2").get(layout["guesser"],"draft")):raise ValueError
            if layout["guesser"]!="built":layout.setdefault("draft",next((c["id"] for c in found[2] if c["id"] not in layout["cards"]),layout["cards"][0]))
        else:layout.pop("draft",None)
        for key in ("talk","lock"):
            if typed.get(key)=="1":layout[key]="memory"
    except ValueError:return say(event="layout_end",model=model,saved=False,wrong=wrong)
    engine.release();say(event="speed_try",number=1,all=1,setting="own",value=layout);result=lay(about,layout)
    saved=bool(result and result["ok"])
    if saved:engine.store(model,"own",fitted(about,layout) or layout,result)
    say(event="layout_end",model=model,saved=saved,wrong="" if saved else "stopped" if result is None else result["why"],after=result,**engine.profiles(model))

def run_with(model,way):
    """The person decides which engine runs the model: ollama, base for the llama.cpp that came with it, or one that was added. A first division is measured when none is stored for these cards."""
    kind="" if way=="base" else way
    if way!="ollama" and kind and kind not in engines.KNOWN:raise SystemExit("not an engine")
    if way=="ollama":
        engine.choose(model,"");return say(event="engine_end",model=model,saved=not engine.chosen(model),wrong="",**engine.profiles(model))
    about=engine.facts(model);found=engine.program(kind);result=None
    if not about or not found:return say(event="engine_end",model=model,saved=False,wrong="engine")
    ready={n:p for n,p in (engine.profiles(model).get("profiles") or {}).items() if engine.same_cards(p.get("cards")) and p["layout"].get("engine","")==kind}
    if ready:saved=engine.choose(model,min(ready,key=lambda n:(ready[n].get("result") or {}).get("step") or 9999))
    else:
        engine.release();unload(model);context=min(NEEDED_CONTEXT,about["context"] or NEEDED_CONTEXT);ways=layouts(about,engine.cards_free(kind),context,kind)
        if not ways:return say(event="engine_end",model=model,saved=False,wrong="engine_model")
        layout=ways[0][1]
        say(event="speed_try",number=1,all=1,setting="start",value=layout);result=lay(about,layout);saved=bool(result and result["ok"])
        if saved:engine.store(model,kind or "start",fitted(about,layout) or layout,result)
    say(event="engine_end",model=model,saved=saved,wrong="" if saved else "stopped" if ready or result is None else result["why"],after=result,**engine.profiles(model))

BY_HAND=dict(num_ctx=(4096,262144),num_gpu=(0,200),num_batch=(32,4096),num_thread=(1,256),temperature=(0,1))
def by_hand(model,text):
    """Settings that a person typed. Only known names and sensible numbers are stored; everything else stays as it was."""
    row=next((m for m in installed()[1] if m["name"]==model),None);new=stored(model);wrong=""
    if not row:raise SystemExit("not installed")
    for part in filter(None,text.split(",")):
        key,_,value=part.partition("=")
        if key not in BY_HAND:wrong=wrong or key;continue
        if not value:new.pop(key,None);continue
        low,high=BY_HAND[key]
        try:number=float(value) if key=="temperature" else int(value)
        except ValueError:wrong=wrong or key;continue
        if key=="num_ctx" and row["context"]:high=min(high,row["context"])
        if low<=number<=high:new[key]=number
        else:wrong=wrong or key
    if not wrong:keep(model,new or None)
    say(event="by_hand",model=model,saved=not wrong,wrong=wrong,settings=stored(model))

# ---- finding and downloading ----
def real_sizes(rows,pc):
    """What each packed size of a model really weighs, from the page that lists its files. A number that was only worked out is replaced by it."""
    from concurrent.futures import ThreadPoolExecutor
    def look(m):
        try:
            with urllib.request.urlopen(urllib.request.Request("https://ollama.com/library/"+m["name"]+"/tags",headers={"User-Agent":"HeyYak"}),timeout=8) as reply:text=re.sub(r"\s+"," ",re.sub(r"<[^>]*>"," ",reply.read(4000000).decode("utf-8","replace")))
        except (OSError,ValueError):return
        found={}
        for tag,size,unit in re.findall(re.escape(m["name"])+r":([A-Za-z0-9._-]+) .{0,60}?(\d+(?:\.\d+)?) ?(GB|MB)",text):found.setdefault(tag,round(float(size)*(1 if unit=="GB" else .001)*10**9/2**30,1))
        # The plain names are the usual packing. The others are for special programs or much larger.
        plain={t:g for t,g in found.items() if t!="latest" and not re.search(r"mlx|bf16|fp16|nvfp4|q8|cloud",t)} or {t:g for t,g in found.items() if t!="latest"}
        if not plain:return
        good=[t for t in plain if fit(plain[t],pc)=="card"] or [t for t in plain if fit(plain[t],pc)!="too_big"]
        tag=max(good,key=lambda t:(plain[t],-len(t))) if good else min(plain,key=lambda t:plain[t]);m.update(gb=plain[tag],known=True,best=m["name"]+":"+tag if good else "",fit=fit(plain[tag],pc))
    with ThreadPoolExecutor(6) as pool:list(pool.map(look,rows))
def search(words):
    """The public library of Ollama. Only the words are compared here, nothing about the person is sent."""
    with urllib.request.urlopen(urllib.request.Request("https://ollama.com/library",headers={"User-Agent":"HeyYak"}),timeout=20) as reply:page=reply.read(4000000).decode("utf-8","replace")
    clean=lambda t:re.sub(r"\s+"," ",re.sub(r"<[^>]*>"," ",t)).replace("&#39;","'").replace("&amp;","&").replace("&quot;",'"').strip();out=[];pc=hardware()
    for name,body in re.findall(r'<a\b[^>]*href="/library/([a-z0-9][a-z0-9._-]{0,90})"[^>]*>([\s\S]*?)</a>',page):
        about=re.search(r"<p\b[^>]*>([\s\S]*?)</p>",body);about=clean(about.group(1))[:200] if about else "";text=clean(body).lower()
        if any(m["name"]==name for m in out) or not all(w in (name+" "+text) for w in words.lower().split()):continue
        # A packed model needs about 0.65 GB for each billion parameters.
        sizes=[dict(tag=t,gb=round(float(n.strip("e"))*(.001 if u=="m" else 1)*.65+.3,1)) for t,n,u in dict.fromkeys((a+b,a,b) for a,b in re.findall(r">\s*(e?\d+(?:\.\d+)?)([bm])(?:-[a-z0-9-]+)?\s*</span>",body.lower()) if b=="b" or "." not in a)]
        fits=[s["tag"] for s in sizes if fit(s["gb"],pc)=="card"] or [s["tag"] for s in sizes if fit(s["gb"],pc)!="too_big"]
        out.append(dict(name=name,about=about,sees="vision" in text,tools="tools" in text,sizes=[s["tag"] for s in sizes],best=name+":"+fits[-1] if fits else "",gb=max((s["gb"] for s in sizes if not fits or s["tag"]==fits[-1]),default=0),known=bool(sizes)))
    real_sizes([m for m in out if len(words)>1][:6],pc)
    out.sort(key=lambda m:(not m["best"],not m["sees"],not m["tools"]));say(event="found",models=out[:40],all=len(out))
HUB="https://huggingface.co/";FOLDER=engine.HOME/"models-folder.json"
SCOPE="https://modelscope.cn/"
def hub_link(repo,path,source):
    from urllib.parse import quote
    return (SCOPE+"models/"+repo+"/resolve/master/" if source=="ms" else HUB+repo+"/resolve/main/")+quote(path)
def hub_rows(repo,source="hf"):
    if source=="ms":
        with urllib.request.urlopen(urllib.request.Request(SCOPE+"api/v1/models/"+repo+"/repo/files?Recursive=true",headers={"User-Agent":"HeyYak"}),timeout=20) as reply:rows=(json.loads(reply.read(8000000)).get("Data") or {}).get("Files") or []
        return [dict(path=r["Path"],size=r["Size"],sha=r.get("Sha256") or "") for r in rows if r.get("Type")=="blob" and r["Path"].lower().endswith(".gguf")]
    with urllib.request.urlopen(urllib.request.Request(HUB+"api/models/"+repo+"/tree/main?recursive=true",headers={"User-Agent":"HeyYak"}),timeout=15) as reply:rows=json.loads(reply.read(8000000))
    return [dict(path=r["path"],size=r["size"],sha=(r.get("lfs") or {}).get("oid","")) for r in rows if r.get("type")=="file" and r["path"].lower().endswith(".gguf")]
def hub_choice(rows,pc):
    """The packing of one model that suits this computer: the usual four-bit ones first, with all their parts, and the file for pictures and the small guesser beside it."""
    body=[r for r in rows if not re.search(r"mmproj|(^|/)(mtp|dflash)|imatrix",r["path"],re.I)]
    for pattern in (r"UD-Q4_K_XL",r"Q4_K_M",r"UD-Q4_K_M",r"Q4_K_S",r"UD-Q3_K_XL",r"Q3_K_M"):
        parts=[r for r in body if re.search(r"[-_.]"+pattern+r"(-\d+-of-\d+)?\.gguf$",r["path"],re.I)]
        gb=round(sum(r["size"] for r in parts)/2**30,1)
        if parts and len({re.sub(r"-\d+-of-","-",r["path"]) for r in parts})==1 and fit(gb,pc)!="too_big":
            eyes=sorted((r for r in rows if re.search(r"mmproj.*(bf16|f16)",r["path"],re.I)),key=lambda r:r["size"])[:1];more=sorted((r for r in rows if re.match(r"(mtp|dflash)[-_.]",r["path"].split("/")[-1],re.I)),key=lambda r:r["size"])[:1]
            return dict(files=parts+eyes+more,gb=round(sum(r["size"] for r in parts+eyes+more)/2**30,1),sees=bool(eyes),fit=fit(gb,pc))
    return None
def models_folder(new=""):
    """Where model files are put. Without a choice it is where the last own model lies, else the drive with the most room."""
    import shutil,psutil
    if new:
        try:Path(new).mkdir(parents=True,exist_ok=True);engine.write(FOLDER,dict(folder=str(Path(new))))
        except OSError:pass
    place=engine.read(FOLDER).get("folder","")
    if not place:
        known=[Path(r["file"]).parent.parent for r in engine.read(engine.OWN).values() if Path(r.get("file","")).is_file()]
        drives=[p.mountpoint for p in psutil.disk_partitions() if "fixed" in p.opts]
        place=str(known[-1]) if known and len(known[-1].parts)>1 else str(Path(max(drives,key=lambda d:shutil.disk_usage(d).free))/"YakModels")
    try:free=round(shutil.disk_usage(Path(place).anchor).free/2**30)
    except OSError:free=0
    roomy=dict(roomy="",roomy_gb=0)
    try:
        drives=[(round(shutil.disk_usage(p.mountpoint).free/2**30),p.mountpoint) for p in psutil.disk_partitions() if "fixed" in p.opts];most=max(drives,default=(0,""))
        if most[0]>free and most[1][:1].lower()!=str(place)[:1].lower():roomy=dict(roomy=str(Path(most[1])/"YakModels"),roomy_gb=most[0])
    except OSError:pass
    say(event="folder",folder=place,free_gb=free,**roomy);return Path(place)
def hub(words):
    """Models as files from Hugging Face. Only the words are sent."""
    from concurrent.futures import ThreadPoolExecutor
    from urllib.parse import quote
    pc=hardware();models_folder()
    with urllib.request.urlopen(urllib.request.Request(HUB+"api/models?search="+quote(words)+"&filter=gguf&sort=downloads&limit=10",headers={"User-Agent":"HeyYak"}),timeout=15) as reply:found=[m["id"] for m in json.loads(reply.read(4000000))]
    def look(repo):
        try:one=hub_choice(hub_rows(repo),pc)
        except (OSError,ValueError,KeyError):return None
        return dict(name=repo,gb=one["gb"],sees=one["sees"],fit=one["fit"]) if one else None
    with ThreadPoolExecutor(5) as pool:say(event="hub",models=[r for r in pool.map(look,found) if r])
def hub_get(repo,folder,source="hf"):
    """Loads the files into the chosen folder, goes on where it stopped, compares the fingerprints and adds the model."""
    import hashlib,shutil
    if not re.fullmatch(r"[A-Za-z0-9][\w.-]{0,95}/[\w.-]{1,95}",repo):raise SystemExit("not a model name")
    end=lambda ok,why="",model="":say(event="get_end",model=model or repo,ok=ok,why=why)
    try:
        chosen=hub_choice(hub_rows(repo,source),hardware());place=models_folder(folder)/repo.split("/")[1];place.mkdir(parents=True,exist_ok=True)
        if not chosen:return end(False,"failed")
        have=lambda r:(place/r["path"].split("/")[-1]).stat().st_size if (place/r["path"].split("/")[-1]).is_file() else 0
        total=sum(r["size"] for r in chosen["files"]);missing=total-sum(min(have(r),r["size"]) for r in chosen["files"])
        if shutil.disk_usage(place).free<missing+5*2**30:return end(False,"space")
        done=0;last=0;say(event="get",model=repo,percent=int((total-missing)*100/total),gb=round(total/2**30,1))
        for r in chosen["files"]:
            target=place/r["path"].split("/")[-1];part=target.with_name(target.name+".part");size=r["size"]
            if have(r)!=size:
                began=part.stat().st_size if part.is_file() else 0
                if began<size:
                    with urllib.request.urlopen(urllib.request.Request(hub_link(repo,r["path"],source),headers={"User-Agent":"HeyYak",**({"Range":f"bytes={began}-"} if began else {})}),timeout=60) as reply,open(part,"ab" if began and reply.status==206 else "wb") as out:
                        if reply.status!=206:began=0
                        while True:
                            if stopping.is_set():return end(False,"stopped")
                            block=reply.read(1<<20)
                            if not block:break
                            out.write(block);began+=len(block)
                            if time.time()-last>1:last=time.time();say(event="get",model=repo,percent=int((done+began)*100/total),gb=round(total/2**30,1))
                if part.stat().st_size<size:return end(False,"failed")
                if r["sha"]:
                    mark=hashlib.sha256()
                    with open(part,"rb") as f:
                        for block in iter(lambda:f.read(8<<20),b""):mark.update(block)
                    if mark.hexdigest()!=r["sha"]:part.unlink();return end(False,"damaged")
                os.replace(part,target)
            done+=size
        name=engine.add_own(place/chosen["files"][0]["path"].split("/")[-1]);end(bool(name),"" if name else "failed",name)
    except (OSError,ValueError,KeyError):end(False,"failed")
def get(model):
    if not re.fullmatch(r"[A-Za-z0-9][A-Za-z0-9._:/-]{1,180}",model):raise SystemExit("not a model name")
    import shutil
    say(event="get_start",model=model,free_gb=round(shutil.disk_usage(Path.home()).free/2**30,1));last=0
    try:
        with urllib.request.urlopen(urllib.request.Request(SERVER+"/api/pull",json.dumps(dict(model=model)).encode(),{"Content-Type":"application/json"}),timeout=120) as reply:
            for line in reply:
                if stopping.is_set():return say(event="get_end",model=model,ok=False,why="stopped") # What was loaded stays and is used the next time.
                row=json.loads(line)
                if row.get("error"):return say(event="get_end",model=model,ok=False,why="old_server" if "newer version" in row["error"] else "failed")
                if row.get("total") and time.time()-last>1:last=time.time();say(event="get",model=model,percent=int(row.get("completed",0)*100/row["total"]),gb=round(row["total"]/2**30,1))
    except (OSError,ValueError):return say(event="get_end",model=model,ok=False,why="failed")
    say(event="get_end",model=model,ok=any(m["name"].split(":latest")[0]==model.split(":latest")[0] for m in installed()[1]))

def alone():
    """Two measurements at the same time would falsify each other, so only one may run on this computer. Windows gives the lock back when the program ends, whatever the reason."""
    import msvcrt
    file=open(HOME/"model-studio.lock","a+b");file.seek(0)
    try:msvcrt.locking(file.fileno(),msvcrt.LK_NBLCK,1);return file
    except OSError:file.close();return None
def main():
    ap=argparse.ArgumentParser();ap.add_argument("--list",action="store_true");ap.add_argument("--minutes",type=float,default=15);ap.add_argument("--language",type=int,default=0)
    ap.add_argument("--search");[ap.add_argument("--"+n,default="") for n in ("get","hub","hub-get","folder","add-file","drop","speed","standard","use","use-cloud","set","values","see","choose","forget","name","layout","places","share","take","clear","file","engine","engine-offer","engine-get","engine-remove","contest","strain","prove")];ap.add_argument("--tests",type=int,default=20);ap.add_argument("--star");ap.add_argument("--tries");ap.add_argument("--most",type=int,default=10);ap.add_argument("--web",action="store_true")
    ap.add_argument("--advise");ap.add_argument("--scope",default="auto",choices=("auto","one_card","cards","cards_ram","cpu"));ap.add_argument("--cards",default="");ap.add_argument("--per-way",type=int,default=0);ap.add_argument("--adaptive",action="store_true");ap.add_argument("--only-way","--ways",dest="only_way",default="");ap.add_argument("--greedy",action="store_true")
    ap.add_argument("--budget",type=int)
    ap.add_argument("--improve",default="")
    ap.add_argument("--net-list",action="store_true")
    ap.add_argument("--eyes",default="")
    ap.add_argument("--eyes-list",default="")
    ap.add_argument("--eyes-places",default="")
    ap.add_argument("--eyes-new",action="store_true")
    ap.add_argument("--eyes-continue",action="store_true")
    ap.add_argument("--eyes-again",default="")
    ap.add_argument("--eyes-more",action="store_true")
    ap.add_argument("--eyes-all",action="store_true")
    ap.add_argument("--eyes-save",default="")
    ap.add_argument("--passes",type=int,default=10)
    ap.add_argument("--model-list",action="store_true")
    ap.add_argument("--others",default="")
    ap.add_argument("--share-result",default="")
    ap.add_argument("--source",choices=("hf","ms"),default="hf")
    ap.add_argument("--unit",choices=("way","engine","total"),default="way")
    ap.add_argument("--order",choices=("engine","way"),default="engine")
    ap.add_argument("--rounds-block",type=int,default=10)
    ap.add_argument("--objective",choices=["balanced","writing","start"],default="balanced")
    ap.add_argument("--pause-work",action="store_true")
    ap.add_argument("--battery",action="store_true")
    ap.add_argument("--no-checks",action="store_true")
    duration=ap.add_mutually_exclusive_group()
    duration.add_argument("--forever",action="store_true")
    duration.add_argument("--until",type=lambda value:time.strptime(value,"%H:%M"))
    ap.add_argument("--hardware",action="store_true")
    ap.add_argument("--export-seeds")
    ap.add_argument("--import-seeds")
    ap.add_argument("--of",default="")
    ap.add_argument("--engines")
    ap.add_argument("--arms")
    ap.add_argument("--experimental",action="store_true")
    ap.add_argument("--retry-engines",action="store_true")
    ap.add_argument("--space")
    ap.add_argument("--build-offer")
    ap.add_argument("--build-get")
    ap.add_argument("--build-remove")
    ap.add_argument("--free-cards",action="store_true")
    ap.add_argument("--engine-place")
    ap.add_argument("--place-what",default="program")
    ap.add_argument("--place-folder",default="")
    ap.add_argument("--repository",default="")
    ap.add_argument("--token",default="")
    ap.add_argument("--refresh-builds",action="store_true")
    a=ap.parse_args()
    if a.hardware:return say(**devices.probe())
    if a.export_seeds or a.import_seeds:
        try:
            n=(history.export_test(a.of,a.name,a.export_seeds) if a.name else history.export(a.of,a.export_seeds)) if a.export_seeds else history.take(a.of,a.import_seeds)
            test=bool(a.name) if a.export_seeds else json.loads(Path(a.import_seeds).read_text(encoding="utf-8")).get("kind")=="yak-speed-test"
            return say(event="seeds",ok=n>0 or test and not a.export_seeds,count=n,way="export" if a.export_seeds else "import",test=test)
        except (OSError,ValueError,KeyError) as e:return say(event="seeds",ok=False,error=type(e).__name__)
    import catalogue,probe
    if a.space:
        try:result=probe.inspect(a.space)
        except (OSError,ValueError,subprocess.SubprocessError):result=None
        return say(event="space",**(result or dict(build=a.space,settings=[],error="missing")))
    if a.arms:
        about=history.facts(a.arms)
        if not about:return say(event="arms",arms=[])
        info=devices.probe();advice=advise(a.arms,about,info=info)
        ways=a.only_way.split(",") if a.only_way else [w["way"] for w in advice["possible"]]
        builds=catalogue.choices(info,about)
        arms=planner.arms(about,info,advice["cards"],ways,builds,a.engines,a.experimental,a.retry_engines)
        total=planner.schedule(arms,a.unit,a.budget or a.per_way or PER_WAY)
        return say(event="arms",arms=arms,builds=builds,total=total)
    if a.model_list:return model_list()
    if a.eyes_list:
        import sight
        return say(event="eyes",**(sight.star(a.eyes_list,a.eyes_save) if a.eyes_save else sight.told(a.eyes_list)))
    if a.eyes_all:
        import sight
        return say(event="eyes_all",**sight.everything())
    if a.others:return say(event="others",model=a.others,**others(a.others,hardware(),shared_results()))
    if a.share_result:return share_result(a.share_result,a.file)
    if a.net_list:return say(event="net_list",models=net_list())
    if a.engines and not a.speed:
        info=devices.probe()
        rows=catalogue.choices(info,history.facts(a.engines))
        if a.refresh_builds:
            lock=alone()
            if not lock:return say(event="busy")
            for row in rows:
                if not row.get("downloadable") or row.get("reason"):continue
                try:
                    offer=catalogue.offer(row["slug"],a.repository,info)
                    row.update(latest=offer["version"],mb=offer["mb"])
                except (engines.Refused,OSError,ValueError,KeyError):row["unavailable"]=True
        # An installed version is compared with the newest one of the same engine. A copy that came with another program has no version of its own.
        for row in rows:
            found=re.match(r"[^@]+@(?!local)(.+?)-[0-9a-f]{12}/",row.get("build") or "") if row.get("installed") else None
            if not found:continue
            row["version"]=found[1];newest=next((r["latest"] for r in rows if r["engine"]==row["engine"] and not r.get("installed") and r.get("latest")),"")
            if newest:row["latest"]=newest
        return say(event="engines",builds=rows)
    def listen():
        for line in sys.stdin:
            if line.strip()=="stop":stopping.set();return
    threading.Thread(target=listen,daemon=True).start()
    if a.engine_place:
        row=engines.found().get(a.engine_place) or {}
        if a.place_folder:return say(event="engine_place",ok=engines.set_place(a.engine_place,a.place_what,a.place_folder),**{k:row.get(k,"") for k in ("folder","files")})
        return say(event="engine_place",ok=bool(row),folder=row.get("folder",""),files=str(engines.Strata.root()) if a.engine_place=="strata" and row else row.get("files",""))
    if a.build_offer or a.build_get or a.build_remove:
        try:
            if a.build_offer:
                offer=catalogue.offer(a.build_offer,a.repository)
                return say(event="build_offer",ok=True,**{k:v for k,v in offer.items() if k!="files"})
            lock=alone()
            if not lock:return say(event="busy")
            if a.build_remove:return say(event="build_removed",ok=catalogue.remove(a.build_remove))
            entry=catalogue.install(a.build_get,a.repository,a.token,a.name,say,stopping.is_set)
            return say(event="build_got",ok=True,build=entry["build"],error=entry.get("error",""))
        except (engines.Refused,OSError,ValueError,KeyError,subprocess.SubprocessError) as exc:
            return say(event="build_offer" if a.build_offer else "build_got",ok=False,why=str(exc) if isinstance(exc,engines.Refused) else "failed")
    if a.search is not None:return search(a.search)
    if a.hub:return hub(a.hub)
    if a.hub_get:return hub_get(a.hub_get,a.folder,a.source)
    if a.folder:models_folder("" if a.folder=="?" else a.folder);return
    if a.star:return star(a.star,a.name)
    if a.drop:
        lock=alone()
        if not lock:return say(event="busy")
        # Measured configurations of one model are taken away: one by its id, or all of them. The one in use stays in use until another is chosen.
        gone=engine.drop_tries(a.drop,"" if a.name in ("","all") else a.name);a.tries=a.drop;say(event="dropped",model=a.drop,count=gone)
    if a.advise:
        # Only facts about the hardware and the model file are read; no model is started.
        advice=advise(a.advise)
        return say(**advice) if advice else say(event="advice",model=a.advise,case="",ways=[],cards=[])
    if a.tries:
        rows=marked_tries(a.tries)
        return say(event="tries",model=a.tries,models=engine.tried(),rows=rows,ways=ways_of(rows),cards=(engine.program() or (0,0,[]))[2])
    if a.use_cloud:old=studio.switch(a.use_cloud,"3")[11];studio.reopen();return say(event="used",model=a.use_cloud,before=old)
    if a.engine_offer or a.engine_get:
        name=a.engine_offer or a.engine_get
        try:
            if a.engine_offer:return say(event="engine_offer",ok=True,**{k:v for k,v in engines.offer(name).items() if k!="files"})
            row=engines.install(name,say,stopping.is_set);return say(event="engine_got",ok=True,name=name,version=row["version"])
        except (engines.Refused,OSError,ValueError,KeyError,subprocess.SubprocessError) as exc:return say(event="engine_offer" if a.engine_offer else "engine_got",ok=False,name=name,why=str(exc) if isinstance(exc,engines.Refused) else "failed")
    if a.engine_remove:
        engine.release();gone=engines.remove(a.engine_remove)
        if gone:engine.without(a.engine_remove,engines.found())
        return say(event="engine_removed",ok=gone)
    # A file of the person is read from the disk and needs no Ollama.
    if a.add_file:
        try:name=engine.add_own(a.add_file)
        except (OSError,ValueError,KeyError):name=""
        return say(event="added",ok=bool(name),model=name)
    server=engine.awake()
    if not server and a.get:return say(event="no_server",pc=hardware())
    if a.get:return get(a.get)
    if a.speed or a.eyes or a.see or a.clear or a.places or a.layout or a.engine or a.contest or a.strain or a.prove:
        lock=alone()
        if not lock:return say(event="busy")
    if a.prove:return prove(a.prove)
    if a.eyes:
        import sight
        if a.eyes_again:return sight.again(sys.modules["__main__"],a.eyes,a.eyes_again)
        return sight.search(sys.modules["__main__"],a.eyes,a.eyes_places.split(","),max(1,min(30,a.passes)),a.eyes_new,a.eyes_continue,a.eyes_more)
    if a.strain:return contest.strain(sys.modules[__name__],a.strain,stopping.is_set)
    if a.contest:return contest.run(sys.modules[__name__],[m for m in a.contest.split(",") if any(x["name"]==m for x in installed()[1])],a.name.split(","),a.tests,stopping.is_set)
    if a.speed:
        fastest(a.speed,a.minutes,a.most,a.web,a.scope,[c for c in a.cards.split(",") if c] or None,a.per_way,a.adaptive,a.only_way,a.greedy,a)
        # Picture calibration is a separate action and must not extend a timed run.
        return
    if a.clear:return clear(a.clear)
    if a.share:return share(a.share,a.name,a.file)
    if a.take:return take(a.take)
    if a.see:return see(a.see)
    if a.places:return compare_places(a.places)
    if a.choose:engine.hold(a.choose,False)
    if a.choose:return say(event="layout",model=a.choose,done=engine.choose(a.choose,a.name),**engine.profiles(a.choose))
    if a.forget:return say(event="layout",model=a.forget,done=engine.forget(a.forget,a.name),**engine.profiles(a.forget))
    if a.set:return by_hand(a.set,a.values)
    if a.layout:return own_layout(a.layout,a.values)
    if a.engine:return run_with(a.engine,a.name)
    if a.standard:keep(a.standard,None);engine.choose(a.standard,"");engine.hold(a.standard,False);return say(event="standard",model=a.standard)
    if a.free_cards:return say(event="freed",ollama=free_cards())
    if a.use:
        if not any(m["name"]==a.use for m in installed()[1]):raise SystemExit("not installed")
        old=studio.switch(a.use,"0")[11];studio.reopen();return say(event="used",model=a.use,before=old)
    pc,rows=installed()
    for row in rows:
        seen=studio.map_of(row["name"]);row["score"]=seen["score"] # Empty until enough tasks were done with it.
        best=studio.best_run(row["name"]) or {};row.update(best_done=best.get("done",0),best_tasks=best.get("tasks",0),best_time=best.get("time",""))
        measured=engine.tries(row["name"]);row["tried"]=len(measured) # Configurations that were measured on this computer.
        # The configuration that is used (with the star), else the best measured one: its speed of reading and writing and how often it answered right, so that models can be compared at a glance.
        top=next((r for r in measured if r.get("star") and r.get("ok")),None) or next((r for r in measured if r.get("ok")),None)
        quickest=next((r for r in measured if r.get("ok")),None);row["fastest_step"]=quickest.get("step") if quickest else None;row["in_use_step"]=top.get("step") if top and top.get("star") else None
        if top:row.update(best_layout=top.get("layout"),best_result={k:top.get(k) for k in ("on_cards","step") if top.get(k) is not None},first_word=top.get("first_word"),estimated=top.get("estimated"),best_reading=round(top.get("reading") or 0),best_writing=round(top.get("writing") or 0),best_right=top.get("right",0),best_of=2,best_quality=top.get("quality",""))
        row["proof"]=engine.read(engine.PROOFS).get(row["name"]);row["strain"]=(contest.held().get("strain") or {}).get(row["name"])
        row["contest"]=[r for r in (contest.held().get("rows") or {}).values() if r.get("model")==row["name"]]
        done=[r for r in studio.history(row["name"]).values() if r["passed"] or r.get("verdict",r["cause"].split(" ")[0]) not in ("yak","program","practice")]
        row.update(done=sum(bool(r["passed"]) for r in done),tasks=len(done),weak=len(done)>=4 and sum(bool(r["passed"]) for r in done)<len(done)/2)
        asked=[r for r in row["contest"] if r.get("ok") and r.get("tests",0)>=8] # A model that answers most plain questions wrong is weak too, also before it was given tasks.
        if len(done)<4 and asked and max(r["right"]/r["tests"] for r in asked)<.5:row["weak"]=True
    # A model that failed most of its tasks is never recommended, however well it fits.
    good=[r for r in rows if r["sees"] and r["fit"]=="card" and not r["weak"]];best=max(good,key=lambda r:(r["score"] or 0,r["gb"]),default=None)
    if best:best["recommended"]=True
    rows.sort(key=lambda r:(not r.get("recommended"),r["weak"],r["fit"]!="card",not r["sees"],-r["gb"]))
    say(event="models",ollama=server,pc=pc,models=rows,chosen=exam.chosen_model(),engines=[dict(name=n,installed=engines.ready(n),version=(engines.found().get(n) or {}).get("version",""),**k) for n,k in engines.KNOWN.items()])

if __name__=="__main__":
    sys.stdout.reconfigure(encoding="utf-8");sys.stdin.reconfigure(encoding="utf-8")
    try:main()
    finally:engines.rest()
