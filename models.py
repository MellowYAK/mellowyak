# User-facing text must use translation keys only, including English. Edit language resources first.
"""The model studio for models on this computer: what is installed, what fits, how fast it can run here, and the settings that Yak then uses.

models.py --list                                   this computer and the installed models
models.py --search WORDS                           models of the public Ollama library, with what fits this computer
models.py --get MODEL                              download one model through Ollama
models.py --speed MODEL [--minutes 15]             measure, search for faster settings, confirm, store
models.py --standard MODEL                         back to the settings before
models.py --set MODEL --values num_ctx=16384,temperature=0   settings by hand; an empty value removes one
models.py --use MODEL | --use-cloud MODEL          the model that Yak works with
One JSON line for each event on stdout. "stop" on stdin ends it. Nothing is deleted here."""
import argparse,json,re,sqlite3,statistics,subprocess,sys,threading,time,urllib.error,urllib.request
from pathlib import Path
sys.path.insert(0,str(Path(__file__).resolve().parent))
import exam,studio
HOME=exam.HOME;say=exam.say;stopping=exam.stopping
SERVER="http://127.0.0.1:11434"
# What a request of Yak really needs: its rules, the screen and the last steps.
NEEDED_CONTEXT=16384

def ask(path,body=None,timeout=20):
    data=None if body is None else json.dumps(body).encode()
    with urllib.request.urlopen(urllib.request.Request(SERVER+path,data,{"Content-Type":"application/json"}),timeout=timeout) as reply:return json.loads(reply.read())
def running():
    try:ask("/api/version",timeout=3);return True
    except (OSError,ValueError):return False
def hardware():
    import psutil
    memory=psutil.virtual_memory();out=dict(cpu=psutil.cpu_count(logical=False) or 1,threads=psutil.cpu_count() or 1,ram_gb=round(memory.total/2**30,1),ram_free_gb=round(memory.available/2**30,1),card="",card_gb=0.0,card_free_gb=0.0)
    try:
        rows=subprocess.run(["nvidia-smi","--query-gpu=name,memory.total,memory.free","--format=csv,noheader,nounits"],capture_output=True,text=True,timeout=8,creationflags=0x08000000).stdout.strip().splitlines()
        cards=[[x.strip() for x in r.split(",")] for r in rows];best=max(cards,key=lambda r:float(r[1]));out.update(card=best[0],card_gb=round(float(best[1])/1024,1),card_free_gb=round(float(best[2])/1024,1))
    except (OSError,ValueError,IndexError,subprocess.SubprocessError):pass
    return out
def fit(size_gb,pc):
    """Where a model of this size would run. A little room stays for the conversation itself and for Windows."""
    if pc["card_gb"] and size_gb*1.1+1.2<=pc["card_gb"]:return "card"
    if size_gb*1.1+1.2<=pc["card_gb"]+pc["ram_gb"]*.6:return "shared" if pc["card_gb"] else "memory"
    return "too_big"
def installed():
    pc=hardware();out=[]
    for m in ask("/api/tags").get("models",[]):
        size=round(m.get("size",0)/2**30,1);kinds=m.get("capabilities") or []
        out.append(dict(name=m["name"],gb=size,parameters=(m.get("details") or {}).get("parameter_size",""),pack=(m.get("details") or {}).get("quantization_level",""),sees="vision" in kinds,tools="tools" in kinds,context=(m.get("details") or {}).get("context_length") or 0,fit=fit(size,pc),settings=stored(m["name"])))
    return pc,sorted(out,key=lambda m:({"card":0,"shared":1,"memory":1,"too_big":2}[m["fit"]],not m["sees"],-m["gb"]))

# ---- settings, in the place where Yak reads them ----
def base():
    c=sqlite3.connect(HOME/"memory.sqlite3",timeout=10);return c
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
def search(words):
    """The public library of Ollama. Only the words are compared here, nothing about the person is sent."""
    with urllib.request.urlopen(urllib.request.Request("https://ollama.com/library",headers={"User-Agent":"HeyYak"}),timeout=20) as reply:page=reply.read(4000000).decode("utf-8","replace")
    clean=lambda t:re.sub(r"\s+"," ",re.sub(r"<[^>]*>"," ",t)).replace("&#39;","'").replace("&amp;","&").replace("&quot;",'"').strip();out=[];pc=hardware()
    for name,body in re.findall(r'<a\b[^>]*href="/library/([a-z0-9][a-z0-9._-]{0,90})"[^>]*>([\s\S]*?)</a>',page):
        about=re.search(r"<p\b[^>]*>([\s\S]*?)</p>",body);about=clean(about.group(1))[:200] if about else "";text=clean(body).lower()
        if any(m["name"]==name for m in out) or not all(w in (name+" "+text) for w in words.lower().split()):continue
        # A packed model needs about 0.65 GB for each billion parameters.
        sizes=[dict(tag=t,gb=round(float(n.strip("e"))*(.001 if u=="m" else 1)*.65+.3,1)) for t,n,u in dict.fromkeys((a+b,a,b) for a,b in re.findall(r">\s*(e?\d+(?:\.\d+)?)([bm])\s*</span>",body.lower()) if b=="b" or "." not in a)]
        fits=[s["tag"] for s in sizes if fit(s["gb"],pc)=="card"] or [s["tag"] for s in sizes if fit(s["gb"],pc)!="too_big"]
        out.append(dict(name=name,about=about,sees="vision" in text,tools="tools" in text,sizes=[s["tag"] for s in sizes],best=name+":"+fits[-1] if fits else ""))
    out.sort(key=lambda m:(not m["best"],not m["sees"],not m["tools"]));say(event="found",models=out[:40],all=len(out))
def get(model):
    if not re.fullmatch(r"[A-Za-z0-9][A-Za-z0-9._:/-]{1,180}",model):raise SystemExit("not a model name")
    import shutil
    say(event="get_start",model=model,free_gb=round(shutil.disk_usage(Path.home()).free/2**30,1));last=0
    try:
        with urllib.request.urlopen(urllib.request.Request(SERVER+"/api/pull",json.dumps(dict(model=model)).encode(),{"Content-Type":"application/json"}),timeout=120) as reply:
            for line in reply:
                if stopping.is_set():return say(event="get_end",model=model,ok=False,why="stopped") # What was loaded stays and is used the next time.
                row=json.loads(line)
                if row.get("error"):return say(event="get_end",model=model,ok=False,why="failed")
                if row.get("total") and time.time()-last>1:last=time.time();say(event="get",model=model,percent=int(row.get("completed",0)*100/row["total"]),gb=round(row["total"]/2**30,1))
    except (OSError,ValueError):return say(event="get_end",model=model,ok=False,why="failed")
    say(event="get_end",model=model,ok=any(m["name"].split(":latest")[0]==model.split(":latest")[0] for m in installed()[1]))

def main():
    ap=argparse.ArgumentParser();ap.add_argument("--list",action="store_true");ap.add_argument("--minutes",type=float,default=15);ap.add_argument("--language",type=int,default=0)
    ap.add_argument("--search");[ap.add_argument("--"+n,default="") for n in ("get","speed","standard","use","use-cloud","set","values")]
    a=ap.parse_args()
    def listen():
        for line in sys.stdin:
            if line.strip()=="stop":stopping.set();return
    threading.Thread(target=listen,daemon=True).start()
    if a.search is not None:return search(a.search)
    if a.use_cloud:return say(event="used",model=a.use_cloud,before=studio.switch(a.use_cloud,"3")[11])
    if not running():return say(event="no_server",pc=hardware())
    if a.get:return get(a.get)
    if a.speed:return speed(a.speed,a.minutes)
    if a.set:return by_hand(a.set,a.values)
    if a.standard:keep(a.standard,None);return say(event="standard",model=a.standard)
    if a.use:
        if not any(m["name"]==a.use for m in installed()[1]):raise SystemExit("not installed")
        return say(event="used",model=a.use,before=studio.switch(a.use,"0")[11])
    pc,rows=installed()
    for row in rows:
        seen=studio.map_of(row["name"]);row["score"]=seen["score"] # Empty until enough tasks were done with it.
        done=[r for r in studio.history(row["name"]).values() if r["passed"] or r.get("verdict",r["cause"].split(" ")[0]) not in ("yak","program","practice")]
        row.update(done=sum(bool(r["passed"]) for r in done),tasks=len(done),weak=len(done)>=4 and sum(bool(r["passed"]) for r in done)<len(done)/2)
    # A model that failed most of its tasks is never recommended, however well it fits.
    good=[r for r in rows if r["sees"] and r["fit"]=="card" and not r["weak"]];best=max(good,key=lambda r:(r["score"] or 0,r["gb"]),default=None)
    if best:best["recommended"]=True
    rows.sort(key=lambda r:(not r.get("recommended"),r["weak"],r["fit"]!="card",not r["sees"],-r["gb"]))
    say(event="models",pc=pc,models=rows,chosen=exam.chosen_model())

if __name__=="__main__":
    sys.stdout.reconfigure(encoding="utf-8");sys.stdin.reconfigure(encoding="utf-8");main()
