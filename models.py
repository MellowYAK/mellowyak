# User-facing text must use translation keys only, including English. Edit language resources first.
"""The model studio for models on this computer: what is installed, what fits, how fast it can run here, and the settings that Yak then uses.

models.py --list                                   this computer and the installed models
models.py --search WORDS                           models of the public Ollama library, with what fits this computer
models.py --get MODEL                              download one model through Ollama
models.py --speed MODEL [--rounds 3] [--web]       measure, search for faster settings in rounds, confirm, store
models.py --share MODEL --name fast --file FILE    a profile for other people, without anything personal
models.py --take FILE                              a profile of somebody else, to compare and to try
models.py --standard MODEL                         back to the settings before
models.py --set MODEL --values num_ctx=24576,temperature=0   settings by hand; an empty value removes one
models.py --use MODEL | --use-cloud MODEL          the model that Yak works with
One JSON line for each event on stdout. "stop" on stdin ends it. Nothing is deleted here."""
import argparse,json,re,sqlite3,statistics,subprocess,sys,threading,time,urllib.error,urllib.request
from pathlib import Path
sys.path.insert(0,str(Path(__file__).resolve().parent))
import contest,engine,engines,exam,studio,tuner
HOME=exam.HOME;say=exam.say;stopping=exam.stopping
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
    return dict(settings=stored(name),layout=engine.profiles(name),tries=engine.tries(name),shared=engine.read(tuner.SHARED).get(name,[]),sight=engine.read(SEEN).get(name))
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
        try:reply=ask("/api/chat",body,limit)
        except urllib.error.HTTPError as exc:
            if exc.code!=400 or "think" not in exc.read().decode("utf-8","replace"):raise
            body.pop("think");reply=ask("/api/chat",body,limit)
        rate=lambda n,t:reply.get(n,0)*1e9/max(1,reply.get(t,0) or 1)
        return dict(choices=[dict(message=dict(content=reply["message"]["content"]))],timings=dict(prompt_n=reply.get("prompt_eval_count",0),prompt_per_second=rate("prompt_eval_count","prompt_eval_duration"),predicted_n=reply.get("eval_count",0),predicted_per_second=rate("eval_count","eval_duration")))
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
def workload(talk,sees,best=None,short=False):
    """What one step of Yak needs, measured the same way for every setting: reading a long description, writing a decision, looking at a picture."""
    text=FILLER[:len(FILLER)//5] if short else FILLER;form=dict(response_format=dict(type="json_object"));rows=[];right=0;ask="Answer only with JSON that has one numeric field named result. "
    talk.chat([dict(role="user",content=ask+"One plus one.")],24,240,**form) # Loading is not measured.
    # As in the work of Yak: rules and tools that stay the same, and in every step a new description after them. A model reads the more slowly the more it already holds, so a short text alone would promise too much.
    same=dict(role="system",content=f"Request {time.time_ns()}. {text} {text}")
    for question,answer in TESTS[:2]:
        if stopping.is_set():return None
        # Room for a model that thinks before it answers, such as gpt-oss: with too few tokens its answer is cut before it is written and counts as wrong.
        reply=talk.chat([same,dict(role="user",content=f"Step {time.time_ns()}. {text} {ask}{question}")],600,180,**form);rows.append(reply["timings"]);right+=say_json(reply["choices"][0]["message"]["content"]).get("result")==answer
        if best and (5000 if best.get("kept") else 12000)/max(.1,rows[-1]["prompt_per_second"])>best["step"]*1.5:return dict(ok=False,why="slow",right=right,step=9999,reading=round(rows[-1]["prompt_per_second"],1),writing=0,look=0)
    if stopping.is_set():return None
    # A good setting keeps what stays the same and reads only what is new.
    spent=[r.get("prompt_n",0)/max(.1,r["prompt_per_second"]) for r in rows];kept=spent[1]<spent[0]*.7
    # Ollama counts what it kept as read. Only one of the three parts of the text was new.
    if kept and rows[1]["prompt_n"]>rows[0]["prompt_n"]*.8:rows[1]=dict(rows[1],prompt_per_second=rows[1]["prompt_per_second"]/3,prompt_n=rows[1]["prompt_n"]/3)
    # New text, because repeated text can be guessed ahead and would look quicker than the decisions of Yak are.
    long=talk.chat([dict(role="user",content=f"{time.time_ns()} Tell a long story about a lighthouse and a lost boat. Never repeat a sentence.")],48 if short else 128,120)["timings"]
    look=0
    if sees:
        frame=picture(lambda d:[button(d,(60+i%6*200,60+i//6*110,220+i%6*200,110+i//6*110),f"Item {i}") for i in range(30)]);times=[]
        for n in range(2):
            began=time.monotonic();talk.chat([dict(role="user",content=[dict(type="text",text=f"{time.time_ns()} Is this a screen? Answer yes or no."),frame])],3,120);times.append(time.monotonic()-began)
        look=round(min(times),2)
    out=dict(ok=True,why="",right=right,reading=round(rows[1]["prompt_per_second"] if kept else statistics.median(r["prompt_per_second"] for r in rows),1),writing=round(long["predicted_per_second"],1),look=look,kept=kept)
    # Some engines keep only whole pieces, so they read more again than the third that was new. A step takes that much longer.
    again=max(1,rows[1]["prompt_n"]/max(1,rows[0]["prompt_n"]/3)) if kept else 1;out["again"]=round(again,2)
    out["step"]=round((5000*again if kept else 12000)/max(.1,out["reading"])+110/max(.1,out["writing"])+look,1);return out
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

def lay(about,layout,best=None,short=False,note="",source="",deep=False):
    """Starts the model with this layout, measures, and frees the cards again."""
    server=None;engine.settled(45,stopping.is_set);ready=fitted(about,layout)
    if ready is None:return dict(ok=False,why="no_room",right=0,step=9999,reading=0,writing=0,look=0,places={})
    try:
        server=engine.start(about,ready,240,stopping.is_set,record=True)
        if not server.ready:
            if stopping.is_set():return None
            bad=dict(ok=False,why="no_room" if engine.ran_out(server) else "failed",right=0,step=9999,reading=0,writing=0,look=0,places={})
            if not short:engine.remember(about["model"],layout,bad,note,source)
            return bad
        out=workload(server,bool(about["eyes"]) and not short,best,short)
        if out is not None:
            out.update(places=server.places(),load=server.seconds,ignored=ignored(server))
            if deep:out["quality"]=understands(server)
            if not short:engine.remember(about["model"],layout,out,note,source)
        return out
    except (OSError,ValueError,KeyError,RuntimeError):
        # A card that fills up only during the work ends the engine. That way is remembered, so that no search tries it again.
        full=bool(server) and engine.ran_out(server);bad=dict(ok=False,why="no_room" if full else "failed",right=0,step=9999,reading=0,writing=0,look=0,places=server.places() if server else {})
        if full and not short:engine.remember(about["model"],layout,bad,note,source)
        return bad
    finally:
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
    need=about["mb"]*1.04+about["eyes_mb"]+900+context*.03;base=dict(context=context,batch=512);out=[]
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
def divisions(about,cards,context):
    """One example of every way to divide a model between the processor and the cards, so that a person can compare them."""
    base=dict(context=context,batch=512);layers=about["layers"] or 1;need=about["mb"]*1.04+900+context*.03;out=[];by=sorted(cards,key=lambda c:-c["free"])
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
def fastest(model,minutes,most=10,web=False):
    """Measures up to this many configurations that were never measured on this computer. First every way to divide the model and every engine, then small changes of the best one and pairs of changes that were good. A later search goes on where this one ended. The best two are measured once more, and the better one is stored only when it beats the usual way."""
    about=engine.facts(model);own=bool(about and about.get("own"));found=engine.program("llama" if own else "")
    if own and found:about["guessers"]=engine.guessers(about)
    if not about or not found:return say(event="speed_end",model=model,saved=False,ended="engine",tried=0) if own or not about and model in engine.read(engine.OWN) else speed(model,minutes)
    most=max(1,min(100,most));until=time.time()+minutes*60;known=engine.tries(model);held=bool(engine.profiles(model).get("held"));engine.release();before=engine.chosen(model);kind=before["layout"].get("engine","") if before else "llama" if own else "";tried=[];context=min(NEEDED_CONTEXT,about["context"] or NEEDED_CONTEXT);cpu=processor()
    say(event="speed_start",model=model,settings=before["layout"] if before else {},cards=found[2],mb=about["mb"],most=most,known=len(known))
    options=dict(stored(model),num_ctx=max(context,stored(model).get("num_ctx",0)));first=None;usual=None
    def as_layout(options):return dict(engine="ollama",context=options["num_ctx"],**(dict(batch=options["num_batch"]) if options.get("num_batch") else {}))
    def before_now(options):return next((dict(r) for r in known if r.get("ok") and engine.mark(r["layout"])==engine.mark(as_layout(options))),None)
    def by_ollama(options):
        try:
            talk=Ollama(model,options);row=workload(talk,about["sees"])
            if row:row.update(places=talk.places());engine.remember(model,as_layout(options),row)
            return row
        except (OSError,ValueError,KeyError):return dict(ok=False,why="failed",right=0,step=9999,reading=0,writing=0,look=0,places={})
        finally:unload(model)
    number=0;first=dict(ok=False,why="own",right=0,step=9999,reading=0,writing=0,look=0,places={}) if own else before_now(options)
    if first is None:
        first=by_ollama(options);number=1
        if first is None:return say(event="speed_end",model=model,saved=False,ended="stopped",tried=0)
    say(event="speed_base",**{k:v for k,v in first.items() if k!="layout"})
    cards=engine.cards_free(kind);best=None;looked=0;ideas=[]
    # What earlier searches measured counts here as if it had been measured now.
    tried=[dict(r) for r in known if r["layout"].get("engine")!="ollama"]
    for r in tried:
        if r.get("ok") and (best is None or r["right"]>best["right"] or r["right"]==best["right"] and r["step"]<best["step"]):best=r
    seen=lambda layout:any(engine.alike(layout,r["layout"]) for r in tried)
    def attempt(name,layout,source=""):
        nonlocal best,number
        number+=1;say(event="speed_try",setting=name,value=layout,number=number,all=most);result=lay(about,layout,best,note=name,source=source)
        if result is None:return False
        if result.get("why")=="no_room" and not result.get("places"):number-=1 # Nothing was measured, so it does not cost a try.
        row=dict(setting=name,layout=layout,source=source,**result);tried.append(row);good=result["ok"] and (best is None or result["right"]>=best["right"] and quicker(result,best,.96))
        say(event="speed_result",setting=name,value=layout,better=good,source=source,**result)
        if good:best=row
        return True
    more=lambda:not stopping.is_set() and time.time()<until and number<most
    plan=([("before",before["layout"],"")] if before else [])+[(n,l,"") for n,l in layouts(about,cards,context,kind)]
    # What somebody else measured for this model comes early, in the terms of these cards.
    for row in engine.read(tuner.SHARED).get(model,[])[:6]:
        layout=tuner.here(row["layout"],cards)
        if layout and layout.get("engine","")==kind:plan.append(("shared",dict(layout,context=max(context,layout.get("context",0))),"shared"))
    for name,layout,source in plan:
        if seen(layout):continue
        # Half of the tries are kept for small changes of the best division. The divisions left over come first in the next search.
        if best and number>=max(2,most//2) and source!="shared":continue
        if not more() or not attempt(name,layout,source):break
    # Every engine that is here runs the model the way that was quickest so far, and the quickest engine is the one that is adjusted further.
    for other in [] if own else [""]+[n for n in engines.KNOWN if engine.program(n) and engines.suits(n,about)]:
        if not best or not more():break
        if other==kind or any(r["layout"].get("engine","")==other for r in tried):continue
        division={k:v for k,v in best["layout"].items() if k in ("context","batch","cards","split","layers")}
        if "cards" not in division:division=layouts(about,engine.cards_free(other),context,"")[0][1]
        if other=="strata" and not layouts(about,engine.cards_free(other),context,other):continue
        layout=layouts(about,engine.cards_free(other),context,other)[0][1] if other in ("lmstudio","strata") else dict(division,**(dict(engine=other) if other else {}))
        say(event="speed_engine",kind=other or "base");went=attempt("engine",layout)
        if other=="lmstudio":engines.rest()
        if not went:break
    # Ollama gets its chance too, with the one setting of it that changes the reading.
    for size in () if own else (1024,2048):
        with_size=dict(options,num_batch=size);row=before_now(with_size)
        if row is None:
            if not more():break
            number+=1;say(event="speed_other",value=size);row=by_ollama(with_size)
            if row is None:break
        say(event="speed_other_result",value=size,step=row["step"],ok=row["ok"])
        if row["ok"] and row["right"]>=first["right"] and row["step"]<(usual or first)["step"]*.96:usual=dict(row,options=with_size)
    if web and best and more():
        say(event="speed_web");ideas,looked=tuner.tips(model,about,cards,cpu,stopping.is_set);say(event="speed_tips",pages=looked,tips=len(ideas))
    n=0;empty=False
    while best and more():
        n+=1;batch=[]
        # LM Studio has nothing to adjust. When it leads, the best of the other engines is adjusted and may still pass it.
        ground=min((r for r in tried if r["ok"] and r["right"]>=best["right"] and r["layout"].get("engine","")!="lmstudio"),key=lambda r:r["step"],default=best);ground=best if best["layout"].get("engine","")!="lmstudio" else ground
        # Two pieces of advice from other people in each round, always on top of the best layout so far.
        while ideas and len(batch)<(4 if n==1 else 2):
            tip=ideas.pop(0);layout=dict(ground["layout"],**tip["change"])
            if "threads" in tip["change"] and not tuner.partly(about,ground["layout"]):continue # The processor has nothing to do then.
            if not seen(layout):batch.append(("tip",layout,tip["url"]))
        batch+=[(name,layout,"") for name,layout in tuner.round_of(len(tried)+n,about,ground,[r for r in tried if r["layout"].get("engine","")==ground["layout"].get("engine","")],cards,cpu,6)]
        if not batch:empty=True;break # Nothing near the best one is left to try.
        for name,layout,source in batch:
            if seen(layout):continue
            if not more() or not attempt(name,layout,source):break
    again=None;saved=False;kept={};way=""
    if best and not stopping.is_set():
        say(event="speed_confirm")
        # Among many tries the luckiest looks best, so the two best ones have to show it a second time. Now they also have to show that they understand: speed without right answers is worth nothing.
        for row in [best]+sorted((r for r in tried if r["ok"] and r["right"]>=best["right"] and r is not best),key=lambda r:r["step"])[:1]:
            second=lay(about,row["layout"],deep=True)
            if second and second["ok"]:say(event="speed_quality",value=row["layout"],quality=second["quality"],tests=10,step=second["step"])
            if second and second["ok"] and (again is None or second["quality"]>=again["quality"]+2 or second["quality"]>=again["quality"]-1 and quicker(second,again,.97)):again=dict(second,source=row["source"]);kept=row["layout"]
        saved=bool(again and again["right"]>=first["right"] and (not first["ok"] or again["step"]<(usual or first)["step"]*.95))
        if not saved and before and again and tuner.mark(kept)==tuner.mark(before["layout"]):
            # The way in use stays, but what is shown about it is what was measured now.
            engine.store(model,engine.profiles(model)["chosen"],before["layout"],dict(again,usual=first["step"],source=(before.get("result") or {}).get("source","")))
        # How finely pictures are taken in was found by another check and stays.
        sharp={k:before["layout"][k] for k in ("see_min","see_max") if before and before["layout"].get(k)}
        if saved:engine.store(model,kept.get("engine","") or "fast",dict(fitted(about,kept) or kept,**sharp),dict(again,usual=first["step"],before={k:first.get(k) for k in ("ok","step","reading","writing","places")},tries=len(tried),source=again["source"]),choose=not held);way="engine"
    if not saved and usual and not held and not stopping.is_set():
        again=by_ollama(usual["options"])
        if again and again["ok"] and again["right"]>=first["right"] and again["step"]<first["step"]*.95:keep(model,usual["options"]);engine.choose(model,"");saved=True;way="ollama";kept={}
    after=again if again and again["ok"] else best or first
    say(event="speed_end",model=model,saved=saved,way=way,settings=kept if saved else {},before=first,after=after,tried=number,known=len(known),held=held,empty=empty,moved=bool(saved and not held and engine.mark(kept or as_layout((usual or {}).get("options",options)))!=engine.mark(before["layout"] if before else as_layout(options))),quicker=bool(saved and held and before and engine.mark(kept)!=engine.mark(before["layout"])),pages=looked,ended="stopped" if stopping.is_set() else "done",suits="yes" if after["step"]<=10 else "slow" if after["step"]<=25 else "no")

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
    if a.tries:return say(event="tries",model=a.tries,models=engine.tried(),rows=engine.tries(a.tries),cards=(engine.program() or (0,0,[]))[2])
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
        fastest(a.speed,a.minutes,a.most,a.web)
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
        if top:row.update(best_reading=round(top.get("reading") or 0),best_writing=round(top.get("writing") or 0),best_right=top.get("right",0),best_of=len(TESTS),best_quality=top.get("quality",""))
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
