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
import argparse,itertools,json,re,sqlite3,statistics,subprocess,sys,threading,time,urllib.error,urllib.request
from pathlib import Path
sys.path.insert(0,str(Path(__file__).resolve().parent))
import contest,engine,engines,exam,studio,tuner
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
            self.since=time.monotonic()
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
    return dict(settings=stored(name),layout=engine.profiles(name),tries=rows,ways=ways_of(rows),shared=engine.read(tuner.SHARED).get(name,[]),sight=engine.read(SEEN).get(name))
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
            if str(file.resolve()).casefold() in known or low.startswith(("mmproj","mtp","dflash")) or re.search(r"-0*(?:[2-9]|\d{2,})-of-\d+\.gguf$",low):continue
            try:
                if engine.kind(file) not in ("","clip") and engine.add_own(file):known.add(str(file.resolve()).casefold())
            except (OSError,ValueError,KeyError):pass
    except OSError:pass
    for m in tags:
        size=round(m.get("size",0)/2**30,1);kinds=m.get("capabilities") or []
        out.append(dict(name=m["name"],gb=size,parameters=(m.get("details") or {}).get("parameter_size",""),pack=(m.get("details") or {}).get("quantization_level",""),sees="vision" in kinds,tools="tools" in kinds,context=(m.get("details") or {}).get("context_length") or 0,fit=fit(size,pc),**known_of(m["name"])))
    for name in engine.read(engine.OWN):
        about=engine.own_facts(name)
        if about:
            pack=re.search(r"(?i)(?:ud-)?(?:i?q\d\w*|bf16|f16)$",name);out.append(dict(name=name,gb=round((about["mb"]+about["table_mb"]+about["eyes_mb"]+about["draft_mb"])/1024,1),parameters="",pack=pack[0].upper() if pack else "",sees=about["sees"],tools=True,context=about["context"],fit=fit((about["mb"]+about["eyes_mb"])/1024,pc),own=True,**known_of(name)))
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
FILLER=" ".join(f"Window {i}: a list with the entry number {i*7%90}, a button named Save {i} and a field for a name." for i in range(130))
TESTS=[("Six times seven.",42),("The sum of the whole numbers from 1 through 20.",210),("17 squared minus 3.",286)]
def once(model,options,question,answer,limit):
    """One request as Yak sends it: a long description first, then a short answer in JSON. The beginning differs, so that nothing is reused."""
    body=dict(model=model,stream=False,format="json",think=False,keep_alive="10m",options=dict(options,temperature=0,num_predict=160),
        messages=[dict(role="system",content=f"Request {time.time_ns()}. "+FILLER),dict(role="user",content='Answer only with JSON that has one numeric field named result. '+question)])
    began=time.monotonic()
    try:reply=ask("/api/chat",body,limit)
    except urllib.error.HTTPError as exc:
        if exc.code!=400 or "think" not in exc.read().decode("utf-8","replace"):raise
        body.pop("think");reply=ask("/api/chat",body,limit)
    try:right=json.loads(reply["message"]["content"]).get("result")==answer
    except (ValueError,AttributeError,KeyError):right=False
    rate=lambda n,t:reply.get(n,0)*1e9/max(1,reply.get(t,0) or 1)
    return dict(right=bool(right),reading=rate("prompt_eval_count","prompt_eval_duration"),writing=rate("eval_count","eval_duration"),seconds=time.monotonic()-began)
def step_seconds(row):
    """The same work for every setting: read 12000 tokens and write 110. Measured in real tasks, that is one step of Yak."""
    return 12000/max(.1,row["reading"])+110/max(.1,row["writing"])
def measure(model,options,limit,best=None):
    """Loads with these settings, then three requests. It gives up early when it is clearly slower than the best."""
    rows=[]
    try:
        once(model,options,"One plus one.",2,max(limit,240)) # Loading is not measured.
        for question,answer in TESTS:
            if stopping.is_set():return None
            rows.append(once(model,options,question,answer,limit))
            if best and step_seconds(rows[-1])>best["step"]*1.8:break
    except (OSError,ValueError,KeyError):return dict(ok=False,right=0,step=9999,reading=0,writing=0,card=0)
    share=0
    try:
        for m in ask("/api/ps").get("models",[]):
            if m.get("name")==model and m.get("size"):share=round(m.get("size_vram",0)*100/m["size"])
    except (OSError,ValueError):pass
    middle=lambda key:round(statistics.median(r[key] for r in rows),1);result=dict(ok=len(rows)==len(TESTS),right=sum(r["right"] for r in rows),reading=middle("reading"),writing=middle("writing"),card=share);result["step"]=round(step_seconds(result),1);return result
def speed(model,minutes):
    row=next((m for m in installed()[1] if m["name"]==model),None)
    if not row:raise SystemExit("not installed")
    pc=hardware();until=time.time()+minutes*60;context=min(NEEDED_CONTEXT,row["context"] or NEEDED_CONTEXT);start=stored(model);tried=0
    say(event="speed_start",model=model,settings=start,pc=pc)
    first=measure(model,start,120)
    if first is None:return say(event="speed_end",model=model,saved=False,ended="stopped")
    say(event="speed_base",**first)
    # One thing after the other, always from the best so far. Room for the conversation comes first: without it Yak would lose the beginning of a request.
    now=dict(start,num_ctx=max(context,start.get("num_ctx",0)));best=measure(model,now,120)
    if best:say(event="speed_result",setting="num_ctx",value=now["num_ctx"],better=best["ok"],**best)
    cores=pc["cpu"];plan=[("num_batch",1024),("num_batch",2048),("num_batch",256),("num_thread",cores),("num_thread",max(1,cores-1)),("num_thread",pc["threads"])]
    if best and best["card"]<100:
        try:layers=max(v for k,v in ask("/api/show",dict(model=model)).get("model_info",{}).items() if k.endswith(".block_count"))
        except (OSError,ValueError):layers=0
        if layers:
            share=max(1,round(layers*max(best["card"],10)/100));plan=[("num_gpu",n) for n in dict.fromkeys((min(layers+1,share+max(1,layers//12)),min(layers+1,share+max(1,layers//6)),max(0,share-max(1,layers//12))))]+plan
    if not best or not best["ok"]:now=dict(start);best=first
    for number,(key,value) in enumerate(plan,1):
        if stopping.is_set() or time.time()>until:break
        if now.get(key)==value:continue
        say(event="speed_try",setting=key,value=value,number=number,all=len(plan));result=measure(model,dict(now,**{key:value}),60,best);tried+=1
        if result is None:break
        good=result["ok"] and result["right"]>=best["right"] and result["step"]<best["step"]*.95;say(event="speed_result",setting=key,value=value,better=good,**result)
        if good:now,best=dict(now,**{key:value}),result
    saved=False;again=None
    if now!=start and not stopping.is_set():
        # Measured once more, so that chance does not decide.
        say(event="speed_confirm");again=measure(model,now,120,best);saved=bool(again and again["ok"] and again["right"]>=first["right"] and (again["step"]<=first["step"]*1.05 or now["num_ctx"]>start.get("num_ctx",4096) and again["step"]<=first["step"]*1.6))
        if saved:keep(model,now)
    say(event="speed_end",model=model,saved=saved,settings=now if saved else start,before=first,after=again or best,tried=tried,ended="stopped" if stopping.is_set() else "done",suits="yes" if (again or best)["step"]<=5 else "slow" if (again or best)["step"]<=20 else "no")

# ---- layouts: which card, how divided, what stays in ordinary memory ----
def unload(model):
    """Frees the cards of a model that Ollama holds, so that the next one finds room."""
    try:ask("/api/generate",dict(model=model,keep_alive=0),20);time.sleep(1.5)
    except (OSError,ValueError):pass
class Ollama:
    """The usual way, as Yak works without a stored layout. It answers in the same form as the engine."""
    def __init__(self,model,options):self.model=model;self.options=options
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
            if not more.get("time_first"):return ask("/api/chat",body,limit)
            start=time.monotonic();words=[]
            req=urllib.request.Request(SERVER+"/api/chat",json.dumps(dict(body,stream=True)).encode(),{"Content-Type":"application/json"})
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
        try:row=next(m for m in ask("/api/ps").get("models",[]) if m.get("name")==self.model)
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
    if isinstance(talk,Ollama):return talk.chat(messages,600,180,time_first=True,**form)
    if type(talk) is engine.Server or isinstance(talk,engines.Strata):
        kind="strata" if isinstance(talk,engines.Strata) else "llama"
        body=dict(model=talk.about["model"],messages=messages,temperature=0,max_tokens=600,**form)
        if kind=="strata" and talk.layout.get("think"):body["chat_template_kwargs"]=dict(enable_thinking=True)
        try:return engines.spoken(talk.port,kind,body,180)
        except urllib.error.HTTPError as exc:
            if exc.code not in (400,404,422,501):raise
    # Non-streaming providers supply the prompt duration through their token counts.
    return talk.chat(messages,600,180,**form)

def workload(talk,sees,best=None,short=False,phase=unchanged):
    """What one step of Yak needs, measured the same way for every setting: reading a long description, writing a decision, looking at a picture."""
    text=FILLER[:len(FILLER)//5] if short else FILLER;form=dict(response_format=dict(type="json_object"));rows=[];right=0;ask="Answer only with JSON that has one numeric field named result. "
    phase("warming")
    talk.chat([dict(role="user",content=ask+"One plus one.")],24,240,**form) # Loading is not measured.
    # As in the work of Yak: rules and tools that stay the same, and in every step a new description after them. A model reads the more slowly the more it already holds, so a short text alone would promise too much.
    same=dict(role="system",content=f"Request {time.time_ns()}. {text} {text}")
    for question,answer in TESTS[:2]:
        if stopping.is_set():return None
        # Room for a model that thinks before it answers, such as gpt-oss: with too few tokens its answer is cut before it is written and counts as wrong.
        messages=[same,dict(role="user",content=f"Step {time.time_ns()}. {text} {ask}{question}")]
        phase("reading",request=len(rows)+1)
        reply=timed_answer(talk,messages,form) if rows else talk.chat(messages,600,180,**form)
        rows.append(reply["timings"]);right+=say_json(reply["choices"][0]["message"]["content"]).get("result")==answer
        if best and (5000 if best.get("kept") else 12000)/max(.1,rows[-1]["prompt_per_second"])>best["step"]*1.5:return dict(ok=False,why="slow",right=right,step=9999,reading=round(rows[-1]["prompt_per_second"],1),writing=0,look=0)
    if stopping.is_set():return None
    # A good setting keeps what stays the same and reads only what is new.
    spent=[r.get("prompt_n",0)/max(.1,r["prompt_per_second"]) for r in rows];kept=spent[1]<spent[0]*.7
    # Ollama counts what it kept as read. Only one of the three parts of the text was new.
    if kept and rows[1]["prompt_n"]>rows[0]["prompt_n"]*.8:rows[1]=dict(rows[1],prompt_per_second=rows[1]["prompt_per_second"]/3,prompt_n=rows[1]["prompt_n"]/3)
    # New text, because repeated text can be guessed ahead and would look quicker than the decisions of Yak are.
    phase("writing")
    long=talk.chat([dict(role="user",content=f"{time.time_ns()} Tell a long story about a lighthouse and a lost boat. Never repeat a sentence.")],48 if short else 128,120)["timings"]
    look=0
    if sees:
        phase("looking")
        frame=picture(lambda d:[button(d,(60+i%6*200,60+i//6*110,220+i%6*200,110+i//6*110),f"Item {i}") for i in range(30)]);times=[]
        for n in range(2):
            began=time.monotonic();talk.chat([dict(role="user",content=[dict(type="text",text=f"{time.time_ns()} Is this a screen? Answer yes or no."),frame])],3,120);times.append(time.monotonic()-began)
        look=round(min(times),2)
    out=dict(ok=True,why="",right=right,reading=round(rows[1]["prompt_per_second"] if kept else statistics.median(r["prompt_per_second"] for r in rows),1),writing=round(long["predicted_per_second"],1),look=look,kept=kept)
    # Some engines keep only whole pieces, so they read more again than the third that was new. A step takes that much longer.
    again=max(1,rows[1]["prompt_n"]/max(1,rows[0]["prompt_n"]/3)) if kept else 1;out["again"]=round(again,2)
    wait=rows[1].get("first_token_s") or spent[1]
    out.update(first_word=round(wait,3) if wait else None,estimated=not rows[1].get("first_token_s"))
    # Internal balanced score, retained as step for older profiles.
    out["score"]=out["step"]=round((5000*again if kept else 12000)/max(.1,out["reading"])+110/max(.1,out["writing"])+look,1);return out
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
        try:got=say_json(talk.chat([dict(role="user",content=head+question+" Answer only with JSON that has one field named result.")],60,120,response_format=dict(type="json_object"))["choices"][0]["message"]["content"]).get("result","")
        except (OSError,ValueError,KeyError):got=""
        right+=str(got).strip().strip(".").lower()==answer
    return right

def lay(about,layout,best=None,short=False,note="",source="",deep=False,phase=unchanged):
    """Starts the model with this layout, measures, and frees the cards again."""
    server=None;engine.settled(45,stopping.is_set);ready=fitted(about,layout)
    if ready is None:return dict(ok=False,why="no_room",right=0,step=9999,reading=0,writing=0,look=0,places={})
    try:
        server=engine.start(about,ready,240,stopping.is_set,record=True,on_wait=lambda seconds,name:phase(name) if not seconds else None)
        if not server.ready:
            if stopping.is_set():return None
            bad=dict(ok=False,why="no_room" if engine.ran_out(server) else "failed",right=0,step=9999,reading=0,writing=0,look=0,places={})
            if not short:engine.remember(about["model"],layout,bad,note,source)
            return bad
        out=workload(server,bool(about["eyes"]) and not short,best,short,phase)
        if out is not None:
            out.update(places=server.places(),load=server.seconds,ignored=ignored(server))
            if deep and out["ok"] and (not best or (-out["right"],out["step"])<(-best["right"],best["step"])):
                phase("checking")
                out["quality"]=understands(server)
            if not short:engine.remember(about["model"],layout,out,note,source)
        return out
    except (OSError,ValueError,KeyError,RuntimeError):
        # A card that fills up only during the work ends the engine. That way is remembered, so that no search tries it again.
        full=bool(server) and engine.ran_out(server);bad=dict(ok=False,why="no_room" if full else "failed",right=0,step=9999,reading=0,writing=0,look=0,places=server.places() if server else {})
        if full and not short:engine.remember(about["model"],layout,bad,note,source)
        return bad
    finally:
        phase("unloading")
        if server:server.close()
def layouts(about,cards,context,kind=""):
    """What is worth trying on these cards. Each card alone comes first, because two unequal cards are often slower than the better one."""
    if kind:
        if kind=="strata":
            # One card holds the experts that are used most, so the largest card comes first. The rest may lie in ordinary memory.
            if not engines.suits(kind,about):return []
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
        ids=[c["id"] for c in cards];free=[max(1,c["free"]-900) for c in cards]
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
def advise(model,about=None,cards=None):
    """What this computer has, which ways of dividing the model are worth comparing, and how many tries make the comparison fair. No model is loaded.
    The ways are a starting point, never a limit: wherever the hardware allows two ways, at least two are measured, so the guess is always checked."""
    import psutil
    about=about or engine.facts(model)
    if not about:return None
    cards=engine.cards_free("llama") if cards is None else cards
    # A model that Yak itself holds on a card now is let go before the search, so its room counts as free here.
    cards=[dict(c,free=max(c["free"],(c.get("total") or c["free"])-700)) for c in cards]
    context=min(NEEDED_CONTEXT,about["context"] or NEEDED_CONTEXT);need=need_mb(about,context);memory=psutil.virtual_memory()
    big=sorted(cards,key=lambda c:-c["free"]);fits=[c for c in big if need<=c["free"]];ids="+".join(sorted(c["id"] for c in cards))
    together=len(cards)>1 and need<=sum(max(1,c["free"]-900) for c in cards)
    W=lambda w,why:dict(way=w,kind=tuner.kind(w),why=why)
    # These general llama.cpp facts guide the order, never the limits:
    # - Two unequal cards over PCIe: the slower card sets the pace of its layers, so one big card that holds everything is often as fast or faster. That is why one card alone is measured first.
    # - Older cards (Pascal, such as P40 and P100) have slow half precision: the tuning offers flash attention on and off, and row split for several cards (tuner.neighbours).
    # - Models with experts: experts in ordinary memory with one big card is often quicker than dense layers split between cards, so a card with memory is measured too.
    if not cards:case="cpu_only";ways=[W("cpu","only")]
    elif len(cards)==1:
        c=cards[0]
        if fits:case="one_card_fits";ways=[W("card:"+c["id"],"fits"),W("card_ram:"+c["id"],"check")]
        else:case="one_card_short";ways=[W("card_ram:"+c["id"],"short"),W("cpu","check")]
    elif fits:case="fits_big_card";ways=[W("card:"+c["id"],"fits") for c in fits]+[W("cards:"+ids,"split"),W("card_ram:"+big[0]["id"],"check")]
    elif together:
        case="fits_together";ways=[W("cards:"+ids,"split")]
        if len(cards)>2:
            for a,b in itertools.combinations(big,2):
                if need<=a["free"]+b["free"]-1800:ways.append(W("cards:"+"+".join(sorted((a["id"],b["id"]))),"pair"))
        ways+=[W("card_ram:"+big[0]["id"],"check"),W("cards_ram:"+ids,"check")]
    else:case="too_big";ways=[W("cards_ram:"+ids,"short"),W("card_ram:"+big[0]["id"],"short"),W("cpu","check")]
    # Equal tries for every way: the recommended total is rounded up to a count the studio offers.
    tries=next((n for n in OFFERED if n>=PER_WAY*len(ways)),OFFERED[-1])
    scopes=["auto"]+(["one_card"] if fits else [])+(["cards"] if fits or together else [])+(["cards_ram"] if cards else [])+(["cpu"] if not fits and not together else [])
    # Every way there is on this computer, so the person can tick any of them. A card too small for the whole model is listed as not fitting.
    possible=[dict(way="card:"+c["id"],fits=need<=c["free"]) for c in big]
    if len(cards)>1:
        possible.append(dict(way="cards:"+ids,fits=together))
        if len(cards)>2:possible+=[dict(way="cards:"+"+".join(sorted((a["id"],b["id"]))),fits=need<=a["free"]+b["free"]-1800) for a,b in itertools.combinations(big,2)]
    possible+=[dict(way="card_ram:"+c["id"],fits=True) for c in big]+([dict(way="cards_ram:"+ids,fits=True)] if len(cards)>1 else [])+[dict(way="cpu",fits=True)]
    return dict(event="advice",model=model,possible=possible,need_mb=round(need),ram_free_mb=round(memory.available/2**20),ram_total_mb=round(memory.total/2**20),cpu=processor(),
        cards=[dict(id=c["id"],name=c.get("name") or c["id"],total=c.get("total") or c["free"],free=c["free"],fits=need<=c["free"]) for c in big],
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
    room=sum(by[i]["free"]-900 for i in ids)-(about.get("eyes_mb") or 0)-500-context*.03
    share=max(.1,min(.75,room/max(1,about["mb"]*1.04)))
    if about.get("experts"):return dict(base,cards=ids,experts_out=min(layers,max(1,round(layers*(1-share))+1)),**split)
    return dict(base,cards=ids,layers=max(1,int(layers*share)),**split)
def ways_of(rows):
    """The best of each way among measured rows, quickest first. The quickest way is the leader."""
    out={}
    for r in rows:
        w=tuner.way(r["layout"]);one=out.setdefault(w,dict(way=w,kind=tuner.kind(w),best_step=None,best_id="",best_right=0,reading=0,writing=0,tries=0,state="no_room"))
        if r.get("ok") or r.get("why")=="slow" or r.get("places"):one["tries"]+=1
        # The true reason a way has no result: it did not fit, it was cut short as slower, or the engine failed.
        if one["state"]!="measured":one["state"]={"no_room":"no_room","slow":"slow"}.get(r.get("why"),"failed")
        if r.get("ok") and (one["best_step"] is None or (-r.get("right",0),r["step"])<(-one["best_right"],one["best_step"])):
            one.update(best_step=r["step"],best_id=r.get("id") or engine.short(r["layout"]),best_right=r.get("right",0),reading=round(r.get("reading") or 0),writing=round(r.get("writing") or 0,1),first_word=r.get("first_word"),estimated=r.get("estimated"),state="measured")
    ways=sorted(out.values(),key=lambda x:(x["best_step"] is None,-x["best_right"],x["best_step"] or 0))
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
def fastest(*args,**kwargs):
    live=Live()
    try:return run_search(live,*args,**kwargs)
    finally:live.close()

def run_search(live,model,minutes,most=10,web=False,scope="auto",only_cards=None,per_way=0,adaptive=False,only_way="",greedy=False):
    """Compares every way to divide the model that makes sense here (one card, several cards, cards with ordinary memory, the processor), each with tries of its own, so that a way that looked slower in its first raw try still gets tuned.
    Mode even (default): every way gets the same number of tries. Mode adaptive: every way gets a guaranteed floor, then the ways still close to the leader get the rest.
    A later search goes on where this one ended. Quality is checked during the original load."""
    about=engine.facts(model);own=bool(about and about.get("own"));found=engine.program("llama" if own else "")
    if own and found:about["guessers"]=engine.guessers(about)
    if not about or not found:return say(event="speed_end",model=model,saved=False,ended="engine",tried=0) if own or not about and model in engine.read(engine.OWN) else speed(model,minutes)
    most=max(1,min(100,most));until=time.time()+minutes*60;known=engine.tries(model);held=bool(engine.profiles(model).get("held"));engine.release();before=engine.chosen(model);kind=before["layout"].get("engine","") if before else "llama" if own else "";tried=[];context=min(NEEDED_CONTEXT,about["context"] or NEEDED_CONTEXT);cpu=processor()
    cards=engine.cards_free(kind)
    if only_cards:cards=[c for c in cards if c["id"] in only_cards] # The person chose which cards may be used.
    # Mode fastest first (greedy): every way once, then the tries follow whichever way is quickest, as the search did before alpha.728.
    adaptive=adaptive or greedy
    advice=advise(model,about,cards);wanted=[w for w in only_way.split(",") if w] if only_way else scope_ways(advice,scope);even=not adaptive;per=max(1,per_way or advice["per_way"])
    if even:most=per*len(wanted)+2;until=time.time()+most*2*60
    say(event="speed_start",model=model,settings=before["layout"] if before else {},cards=found[2],mb=about["mb"],most=most,known=len(known))
    options=dict(stored(model),num_ctx=max(context,stored(model).get("num_ctx",0)));first=None;usual=None
    def as_layout(options):return dict(engine="ollama",context=options["num_ctx"],**(dict(batch=options["num_batch"]) if options.get("num_batch") else {}))
    def before_now(options):return next((dict(r) for r in known if r.get("ok") and engine.mark(r["layout"])==engine.mark(as_layout(options))),None)
    def by_ollama(options):
        try:
            live.phase("loading",arm="ollama|ollama",way="ollama",engine="ollama",devices=[],number=number,of=most,index=0,overall=number,total=most)
            talk=Ollama(model,options);row=workload(talk,about["sees"],phase=live.phase)
            if row:
                row.update(places=talk.places());engine.remember(model,as_layout(options),row)
                known.append(dict(row,layout=as_layout(options)))
            return row
        except (OSError,ValueError,KeyError):return dict(ok=False,why="failed",right=0,step=9999,reading=0,writing=0,look=0,places={})
        finally:live.phase("unloading");unload(model)
    number=0;first=dict(ok=False,why="own",right=0,step=9999,reading=0,writing=0,look=0,places={}) if own else before_now(options)
    if first is None:
        first=by_ollama(options);number=1
        if first is None:return say(event="speed_end",model=model,saved=False,ended="stopped",tried=0)
    say(event="speed_base",**{k:v for k,v in first.items() if k!="layout"})
    best=None;looked=0;ideas=[]
    # What earlier searches measured counts here as if it had been measured now.
    tried=[dict(r) for r in known if r["layout"].get("engine")!="ollama"]
    for r in tried:
        if r.get("ok") and (best is None or r["right"]>best["right"] or r["right"]==best["right"] and r["step"]<best["step"]):best=r
    seen=lambda layout:any(engine.alike(layout,r["layout"]) for r in tried)
    durations={}
    def attempt(name,layout,source="",*,against):
        nonlocal best,number
        number+=1
        w=tuner.way(layout);arm=(layout.get("engine") or "base")+"|"+w
        index=alive.index(w)+1 if w in alive else len(alive)+1
        prior=(against or {}).get("layout",{})
        key=next((k for k in sorted(set(layout)|set(prior)) if k!="plain" and layout.get(k)!=prior.get(k)),"")
        def display(data):
            value=data.get(key,"")
            if isinstance(value,list):return "/".join(names.get(v,str(v)) for v in value)
            return str(value)
        say(event="speed_change",arm=arm,setting=key,old=display(prior),new=display(layout),stage=name,why_key="run.seed" if not prior else "run.changing")
        live.phase("preparing",arm=arm,way=w,engine=layout.get("engine") or "base",devices=[names.get(c,c) for c in layout.get("cards",[])],number=len(of_way(w))+1,of=per if even else 0,index=index,groups=max(index,len(alive)),overall=number,total=most)
        began=time.monotonic()
        say(event="speed_try",setting=name,value=layout,way=w,number=number,all=most)
        result=lay(about,layout,against,note=name,source=source,deep=True,phase=live.phase)
        if result is None:return False
        if result.get("why")=="no_room" and not result.get("places"):number-=1 # Nothing was measured, so it does not cost a try.
        row=dict(setting=name,layout=layout,source=source,**result);tried.append(row);good=result["ok"] and (best is None or result["right"]>=best["right"] and quicker(result,best,.96))
        say(event="speed_result",setting=name,value=layout,way=tuner.way(layout),better=good,source=source,**result)
        if good:best=row
        durations.setdefault(arm,[]).append(time.monotonic()-began)
        pending=[max(0,per-len(of_way(x))) for x in alive[index-1:]]
        left=sum(pending) if even else max(0,most-number)
        pauses=sum(bool(n) for n in pending[1:])
        say(event="speed_eta",tries_left=left,seconds_left=round(statistics.mean(durations[arm])*left+30*pauses))
        if w in alive:tell(w,"tuning")
        return True
    more=lambda:not stopping.is_set() and time.time()<until and (even or number<most)
    # Every layout belongs to a way. The first layout of each way is its baseline; the other layouts of layouts() become tuning ideas of their way.
    plan=layouts(about,cards,context,kind);first_of={};extra={w:[] for w in wanted}
    for name,layout in plan:first_of.setdefault(tuner.way(layout),(name,layout))
    for name,layout in plan:
        w=tuner.way(layout)
        if w in extra and first_of[w][1] is not layout:extra[w].append((name,layout,""))
    for w in wanted:
        if w not in first_of:
            layout=way_layout(about,cards,context,w,kind)
            if layout:first_of[w]=("way",layout)
    if before and tuner.way(before["layout"]) in extra:extra[tuner.way(before["layout"])].insert(0,("before",before["layout"],""))
    # What somebody else measured for this model comes early in its way, in the terms of these cards.
    for row in engine.read(tuner.SHARED).get(model,[])[:6]:
        layout=tuner.here(row["layout"],cards)
        if layout and layout.get("engine","")==kind and tuner.way(layout) in extra:extra[tuner.way(layout)].insert(0,("shared",dict(layout,context=max(context,layout.get("context",0))),"shared"))
    alive=[w for w in wanted if w in first_of];skipped=[w for w in wanted if w not in first_of]
    same_way=lambda r,w:r["layout"].get("engine","")==kind and tuner.way(r["layout"])==w
    of_way=lambda w:[r for r in tried if same_way(r,w) and (r.get("ok") or r.get("why")=="slow" or r.get("places"))]
    def best_of(w):return min((r for r in tried if r.get("ok") and same_way(r,w)),key=lambda r:(-r["right"],r["step"]),default=None)
    def leader():return min((w for w in alive if best_of(w)),key=lambda w:(-best_of(w)["right"],best_of(w)["step"]),default=None)
    names={c["id"]:c.get("name") or c["id"] for c in cards}
    def tell(w,state,**more_facts):
        b=best_of(w);say(event="speed_way",way=w,state=state,best_step=b["step"] if b else None,tries=len(of_way(w)),**{k:(b or {}).get(k) for k in ("reading","writing","first_word","estimated")},**more_facts)
    fair=3*len(alive)+2
    if not even and most<fair:
        # Too few tries for every way: the ways are measured in the advisor's order until half of the tries are used, the rest tunes the best one.
        room=max(1,most//2);new=[w for w in alive if not best_of(w)]
        skipped+=new[room:];alive=[w for w in alive if w not in new[room:]]
    floor=per if even else max(2,(most-number-len([w for w in alive if not best_of(w)])-2)//max(1,2*len(alive)))
    say(event="speed_plan",case=advice["case"],scope=scope,mode="even" if even else "adaptive",per_way=per if even else 0,ways=[dict(way=w,kind=tuner.kind(w),cards=[names.get(i,i) for i in (w.split(":",1)[1].split("+") if ":" in w else [])],why=next((x["why"] for x in advice["ways"] if x["way"]==w),"scope")) for w in alive],most=most,floor=floor,skipped=skipped,minimum_fair=fair)
    # The ways are measured one after another, never mixed: all tries of one way, then everything is unloaded and the computer settles before the next way. What one way leaves behind in the cards or in memory would make the next one look slower.
    empty=False;closed={};spent={w:0 for w in alive}
    def ideas_for(w,count):
        """The next tries of one way: its own queued layouts first, advice from people for the leader, then small changes of the best of this way, built only from rows of this way."""
        ground=best_of(w);out=[]
        if not ground or count<=0:return out
        while extra.get(w) and len(out)<count:
            name,layout,source=extra[w].pop(0)
            if not seen(layout):out.append((name,layout,source))
        while w==leader() and ideas and len(out)<count:
            tip=ideas.pop(0);layout=dict(ground["layout"],**tip["change"])
            if "threads" in tip["change"] and not tuner.partly(about,ground["layout"]):continue # The processor has nothing to do then.
            if tuner.way(layout)==w and not seen(layout):out.append(("tip",layout,tip["url"]))
        if len(out)<count:
            same=[r for r in tried if r["layout"].get("engine","")==ground["layout"].get("engine","")]
            for name,layout in tuner.round_of(len(tried)+count,about,ground,same,cards,cpu,max(6,count*3)):
                if len(out)>=count:break
                if tuner.way(layout)==w and not seen(layout):out.append((name,layout,""))
        return out
    def pause():
        live.phase("settling",of_seconds=30)
        engine.release();end=time.monotonic()+30
        while time.monotonic()<end and not stopping.is_set():time.sleep(.5)
        engine.settled(45,stopping.is_set)
    def retries(w):
        """Other layouts of a way whose layouts so far did not work: fewer or more parts in ordinary memory, another batch. One bad first layout does not end a way."""
        out=[]
        for r in [r for r in tried if same_way(r,w) and not r.get("ok")][::-1]:
            layout=r["layout"]
            for k in ("experts_out","layers"):
                v=layout.get(k)
                for f in (.6,1.4,.35,2.0) if v else ():
                    n=max(1,min(about["layers"] or 1,round(v*f)))
                    if n!=v:out.append(dict(layout,**{k:n}))
            out+=[dict(layout,batch=256),dict(layout,batch=2048)]
        return [("retry",l,"") for l in out if tuner.way(l)==w and not seen(l)]
    def work_way(w,limit):
        """All tries of one way in a row, until it has this many. Its own best is the measure for cutting a try short, never the best of another way."""
        tell(w,"measuring");went=0
        if not any(same_way(r,w) for r in tried):
            name,layout=first_of[w]
            if not attempt(name,layout,against=None):return False
            went+=1
        while more() and (even or number<most-2) and len(of_way(w))<limit and went<limit*2:
            if best_of(w):batch=ideas_for(w,1)
            else:
                batch=[]
                while extra.get(w) and not batch:
                    one=extra[w].pop(0)
                    if not seen(one[1]):batch=[one]
                batch=batch or retries(w)[:1]
            if not batch:
                last=next((r for r in tried[::-1] if tuner.way(r["layout"])==w),{})
                tell(w,"no_more" if best_of(w) else "no_room" if last.get("why")=="no_room" else "slow" if last.get("why")=="slow" else "failed");return True
            name,layout,source=batch[0];went+=1;spent[w]=spent.get(w,0)+1
            if not attempt(name,layout,source,against=best_of(w)):return False
        tell(w,"done" if best_of(w) else "slow" if any(r.get("why")=="slow" for r in of_way(w)) else "failed");return True
    first_round=per if even else 3
    for n_way,w in enumerate(list(alive)):
        if not more():break
        if n_way or number:pause()
        if not more():break
        if not work_way(w,first_round):break
    # Every engine that is here runs the model the way that was quickest so far, and the quickest engine is the one that is adjusted further.
    for other in [] if own else [""]+[n for n in engines.KNOWN if engine.program(n) and engines.suits(n,about)]:
        if not best or not more():break
        if other==kind or any(r["layout"].get("engine","")==other for r in tried):continue
        division={k:v for k,v in best["layout"].items() if k in ("context","batch","cards","split","layers")}
        if "cards" not in division:division=layouts(about,engine.cards_free(other),context,"")[0][1]
        if other=="strata" and not layouts(about,engine.cards_free(other),context,other):continue
        layout=layouts(about,engine.cards_free(other),context,other)[0][1] if other in ("lmstudio","strata") else dict(division,**(dict(engine=other) if other else {}))
        say(event="speed_engine",kind=other or "base");pause();went=more() and attempt("engine",layout,against=None)
        if other=="lmstudio":engines.rest()
        if not went:break
    # Ollama gets its chance too, with the one setting of it that changes the reading.
    for size in () if own else (1024,2048):
        with_size=dict(options,num_batch=size);row=before_now(with_size)
        if row is None:
            if not more():break
            if size==1024 or before_now(dict(options,num_batch=1024)):pause()
            if not more():break
            number+=1;say(event="speed_other",value=size);row=by_ollama(with_size)
            if row is None:break
        say(event="speed_other_result",value=size,step=row["step"],ok=row["ok"])
        if row["ok"] and row["right"]>=first["right"] and row["step"]<(usual or first)["step"]*.96:usual=dict(row,options=with_size)
    if web and best and more():
        live.phase("preparing",devices=[],way="",arm="")
        say(event="speed_web");ideas,looked=tuner.tips(model,about,cards,cpu,stopping.is_set);say(event="speed_tips",pages=looked,tips=len(ideas))
    if not even and more():
        # Find the best: after the fair first round only the quickest way is tuned further, still in one row.
        lead=leader()
        if lead:
            pause();tell(lead,"leader");work_way(lead,10**6)
            empty=not stopping.is_set() and time.time()<until and number<most-2
    lead=leader()
    if lead:tell(lead,"leader")
    again=None;saved=False;kept={};way=""
    if best and not stopping.is_set():
        say(event="speed_confirm")
        # Quality was checked during the original load. Never time stored finalists again.
        # The best of the best way, and the best of the second way when it is within 15%; otherwise the second best of the leading way.
        order=sorted((w for w in alive if best_of(w)),key=lambda w:(-best_of(w)["right"],best_of(w)["step"]));top=best_of(order[0]) if order else best
        second=best_of(order[1]) if len(order)>1 else None
        if not (second and second["right"]>=top["right"] and second["step"]<=top["step"]*1.15):
            second=min((r for r in tried if r["ok"] and r["right"]>=top["right"] and r is not top and tuner.way(r["layout"])==tuner.way(top["layout"])),key=lambda r:r["step"],default=None)
        for row in [top]+([second] if second else []):
            if row.get("quality") is None:continue
            second=row
            if second and second["ok"]:say(event="speed_quality",value=row["layout"],quality=second["quality"],tests=10,step=second["step"])
            if second and second["ok"] and (again is None or second["quality"]>=again["quality"]+2 or second["quality"]>=again["quality"]-1 and quicker(second,again,.97)):again=dict(second,source=row.get("source",""));kept=row["layout"]
        saved=bool(again and again["right"]>=first["right"] and (not first["ok"] or again["step"]<(usual or first)["step"]*.95))
        if not saved and before and again and tuner.mark(kept)==tuner.mark(before["layout"]):
            # The way in use stays, but what is shown about it is what was measured now.
            engine.store(model,engine.profiles(model)["chosen"],before["layout"],dict(again,usual=first["step"],source=(before.get("result") or {}).get("source","")))
        # How finely pictures are taken in was found by another check and stays.
        sharp={k:before["layout"][k] for k in ("see_min","see_max") if before and before["layout"].get(k)}
        if saved:engine.store(model,kept.get("engine","") or "fast",dict(fitted(about,kept) or kept,**sharp),dict(again,usual=first["step"],before={k:first.get(k) for k in ("ok","step","reading","writing","first_word","estimated","places")},tries=len(tried),source=again["source"]),choose=not held);way="engine"
    if not saved and usual and not held and not stopping.is_set():
        again=usual
        if again and again["ok"] and again["right"]>=first["right"] and again["step"]<first["step"]*.95:keep(model,usual["options"]);engine.choose(model,"");saved=True;way="ollama";kept={}
    after=again if again and again["ok"] else best or first
    say(event="speed_end",model=model,saved=saved,way=way,settings=kept if saved else {},before=first,after=after,tried=number,known=len(known),held=held,empty=empty,moved=bool(saved and not held and engine.mark(kept or as_layout((usual or {}).get("options",options)))!=engine.mark(before["layout"] if before else as_layout(options))),quicker=bool(saved and held and before and engine.mark(kept)!=engine.mark(before["layout"])),pages=looked,ended="stopped" if stopping.is_set() else "done",ways=[dict(x,state=closed.get(x["way"],x["state"])) for x in ways_of([r for r in tried if tuner.way(r["layout"]) in wanted])],suits="yes" if after["step"]<=10 else "slow" if after["step"]<=25 else "no")

def star(model,which):
    """The person chooses which configuration is loaded with the model. The quickest one is followed when a later search finds a better one; any other choice stays."""
    rows=engine.tries(model);row=next((r for r in rows if r["id"]==which and r.get("ok")),None)
    if not row:return say(event="star",model=model,done=False,rows=rows)
    layout=row["layout"]
    if layout.get("engine")=="ollama":
        options=dict(stored(model),num_ctx=layout["context"]);options.pop("num_batch",None)
        if layout.get("batch"):options["num_batch"]=layout["batch"]
        keep(model,options);engine.choose(model,"")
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
def hub_rows(repo):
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
    say(event="folder",folder=place,free_gb=free);return Path(place)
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
def hub_get(repo,folder):
    """Loads the files into the chosen folder, goes on where it stopped, compares the fingerprints and adds the model."""
    import hashlib,shutil
    if not re.fullmatch(r"[A-Za-z0-9][\w.-]{0,95}/[\w.-]{1,95}",repo):raise SystemExit("not a model name")
    end=lambda ok,why="",model="":say(event="get_end",model=model or repo,ok=ok,why=why)
    try:
        chosen=hub_choice(hub_rows(repo),hardware());place=models_folder(folder)/repo.split("/")[1];place.mkdir(parents=True,exist_ok=True)
        if not chosen:return end(False,"failed")
        have=lambda r:(place/r["path"].split("/")[-1]).stat().st_size if (place/r["path"].split("/")[-1]).is_file() else 0
        total=sum(r["size"] for r in chosen["files"]);missing=total-sum(min(have(r),r["size"]) for r in chosen["files"])
        if shutil.disk_usage(place).free<missing+5*2**30:return end(False,"space")
        done=0;last=0
        for r in chosen["files"]:
            target=place/r["path"].split("/")[-1];part=target.with_name(target.name+".part");size=r["size"]
            if have(r)!=size:
                began=part.stat().st_size if part.is_file() else 0
                if began<size:
                    with urllib.request.urlopen(urllib.request.Request(HUB+repo+"/resolve/main/"+r["path"],headers={"User-Agent":"HeyYak",**({"Range":f"bytes={began}-"} if began else {})}),timeout=60) as reply,open(part,"ab" if began and reply.status==206 else "wb") as out:
                        if reply.status!=206:began=0
                        while True:
                            if stopping.is_set():return end(False,"stopped")
                            block=reply.read(4<<20)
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
    a=ap.parse_args()
    def listen():
        for line in sys.stdin:
            if line.strip()=="stop":stopping.set();return
    threading.Thread(target=listen,daemon=True).start()
    if a.search is not None:return search(a.search)
    if a.hub:return hub(a.hub)
    if a.hub_get:return hub_get(a.hub_get,a.folder)
    if a.folder:models_folder("" if a.folder=="?" else a.folder);return
    if a.star:return star(a.star,a.name)
    if a.drop:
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
    if a.speed or a.see or a.clear or a.places or a.layout or a.engine or a.contest or a.strain or a.prove:
        lock=alone()
        if not lock:return say(event="busy")
    if a.prove:return prove(a.prove)
    if a.strain:return contest.strain(sys.modules[__name__],a.strain,stopping.is_set)
    if a.contest:return contest.run(sys.modules[__name__],[m for m in a.contest.split(",") if any(x["name"]==m for x in installed()[1])],a.name.split(","),a.tests,stopping.is_set)
    if a.speed:
        fastest(a.speed,a.minutes,a.most,a.web,a.scope,[c for c in a.cards.split(",") if c] or None,a.per_way,a.adaptive,a.only_way,a.greedy)
        # Speed alone is not enough: the quickest way is then adjusted until it sees best.
        if not stopping.is_set():clear(a.speed)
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
        if top:row.update(first_word=top.get("first_word"),estimated=top.get("estimated"),best_reading=round(top.get("reading") or 0),best_writing=round(top.get("writing") or 0),best_right=top.get("right",0),best_of=len(TESTS),best_quality=top.get("quality",""))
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
