# User-facing text must use translation keys only, including English. Edit language resources first.
"""One deterministic search space per build and placement."""
import itertools,math,random,statistics,time
import psutil
import bench,engine,history,probe,tuner

STAGES=("P","C","M","X","E")
ENV={
    "cuda":{"GGML_CUDA_DISABLE_GRAPHS":["1"],"CUDA_SCALE_LAUNCH_QUEUES":["4x"],"GGML_CUDA_P2P":["1"]},
    "vulkan":{"GGML_VK_DISABLE_COOPMAT":["1"],"GGML_VK_DISABLE_F16":["1"],"GGML_VK_PREFER_HOST_MEMORY":["1"]},
    "rocm":{"ROCBLAS_USE_HIPBLASLT":["1"]},
    "sycl":{"GGML_SYCL_ENABLE_OPT":["0","1"],"GGML_SYCL_ENABLE_GRAPH":["1"],"GGML_SYCL_DEV2DEV_MEMCPY":["2"]},
    "cpu":{"GGML_KLEIDIAI_SME":["1"]}
}
ALLOWED_ENV={k:set(values) for table in ENV.values() for k,values in table.items()}
ALLOWED_ENV["GGML_OP_OFFLOAD_MIN_BATCH"]={"32","128","512"}

def axes(g,about,experimental):
    seed=g["seed"];devices=g["devices"];many=len(devices)>1
    kind=g["engine"];partial=tuner.partly(about,seed)
    if kind not in ("llama","base","ik","lemonade"):
        import adapters
        spaces=adapters.settings(kind,seed)
        if kind=="kobold":
            controls=spaces["C"]
            if not about.get("draft"):controls.pop("use_draft",None)
            if not about.get("built"):controls.pop("mtp",None)
            if not any(c.startswith("CUDA") for c in seed.get("cards",[])):controls.pop("cuda_mode",None)
            elif not many and "cuda_mode" in controls:controls["cuda_mode"]=["mmq"]
        return spaces
    flags=probe.flag_map(engine.for_layout(seed))
    result={stage:{} for stage in STAGES}
    for item in probe.space(flags,kind):
        k=item["setting"];stage=item["stage"];values=item["search"]
        if stage not in result:continue
        if k in ("layers","experts_out"):
            if not devices or not partial or k not in seed:continue
            values=list(range(1,about["layers"]+1))
        if k in ("threads","threads_batch","offload") and not partial:continue
        if k in ("cards","split","way","main_gpu") and not many:continue
        if k=="cards":values=[list(p) for p in itertools.islice(itertools.permutations(seed["cards"]),24)]
        if k=="split":
            values=[[n,100-n] for n in range(5,100,5)] if len(devices)==2 else [[1]*len(devices),[max(1,d["free"]) for d in devices]]
        if k=="main_gpu":values=list(range(len(devices)))
        if k=="overrides":
            # Experts go to the computer memory only in a way that uses it; a card-only way keeps the model on its cards.
            if not devices or not about.get("experts") or not partial:continue
            values=["blk\\.\\d+\\.ffn_.*_exps=CPU",f"blk\\.[0-3]\\.ffn_.*_exps={devices[0]['id']}"]
        if k in ("pack_v","keep"):continue
        if k=="pack" and not any(x in flags for x in ("-ctv","--cache-type-v")):continue
        if k in ("cache","host_cache","cache_fit","cpu_share"):
            if not (about.get("experts") and seed.get("experts_out") and devices):continue
            if k in ("cache","host_cache"):values=[round(devices[0]["free"]*i/4) for i in range(4)]
        if k in ("eyes","see_min","see_max"):
            if not about.get("eyes"):continue
            if k=="eyes":values=["none"]+seed.get("cards",[])
        if k=="swa" and not about.get("sliding"):continue
        if k=="guess":
            values=[v for v in values if not v.startswith("draft-") or v=="draft-mtp" and about.get("built") or v!="draft-mtp" and about.get("draft")]
        if k=="flash" and item["type"]=="flag":values=["on","auto"]
        if values:result[stage][k]=values
    backend=g["backend"]
    if backend.startswith("cuda"):backend="cuda"
    if not devices:backend="cpu"
    for name,values in ENV.get(backend,{}).items():
        if name=="GGML_CUDA_P2P" and not experimental:continue
        if name in ("GGML_CUDA_P2P","CUDA_SCALE_LAUNCH_QUEUES","GGML_SYCL_DEV2DEV_MEMCPY") and not many:continue
        if backend=="cpu" and not about.get("arm_cpu"):continue
        result["E"][name]=values
    if partial and devices:result["E"]["GGML_OP_OFFLOAD_MIN_BATCH"]=["32","128","512"]
    return result

def assign(layout,k,v):
    out=dict(layout)
    if k in ALLOWED_ENV:out["env"]=dict(out.get("env",{}),**{k:v})
    else:out[k]=v
    if k=="cards" and layout.get("split"):out["split"]=[layout["split"][layout["cards"].index(c)] for c in v]
    if k=="batch":out["logical_batch"]=max(v,out.get("logical_batch",2048))
    if k=="pack" and str(v).startswith("q"):out["flash"]="1" if out.get("engine")=="ollama" else "on"
    if k=="qkv":out["load_mode"]="none"
    if k=="cache" and v:out.update(batch=32,load_mode="none")
    if k=="guess" and v=="none":out.pop("guess",None)
    if k=="guess" and str(v).startswith("draft-"):
        out["guesser"]="built" if v=="draft-mtp" else "beside"
        if v!="draft-mtp" and out.get("cards"):out["draft"]=out["cards"][0]
    return out

def ordinal(values):return all(isinstance(v,(int,float)) for v in values)

def probabilities(rows,k,values):
    masses=[1.0]*len(values)
    for r in rows:
        value=r["layout"].get(k)
        if value not in values:continue
        i=values.index(value)
        if ordinal(values):
            kernel=[(j,math.exp(-.5*(j-i)**2)) for j in range(max(0,i-3),min(len(values),i+4))]
            total=sum(v for j,v in kernel)
            for j,v in kernel:masses[j]+=v/total
        else:masses[i]+=1
    total=sum(masses)
    return [x/total for x in masses]

def feasible(layout,axes,rows):
    def distance(row):
        total=0;other=row["layout"]
        for k,values in axes.items():
            a,b=layout.get(k),other.get(k)
            if a==b:continue
            if ordinal(values) and a in values and b in values:total+=abs(values.index(a)-values.index(b))
            else:total+=1
        return total
    nearest=sorted(rows,key=distance)[:5]
    return sum(r.get("why") not in ("no_room","failed","refused") for r in nearest)/len(nearest) if nearest else 1

def tpe(axes,base,rows,rank,rng,valid):
    ordered=sorted([r for r in rows if r.get("ok")],key=rank)
    split=max(1,math.ceil(.25*len(ordered)))
    distributions={k:(probabilities(ordered[:split],k,v),probabilities(ordered[split:],k,v)) for k,v in axes.items()}
    best=-math.inf;winner=None
    names=list(axes)
    for _ in range(240):
        candidate=dict(base);gain=0
        explore=len(rows)<10 or rng.random()<.1
        # A wide guess changes one to three settings of the best so far; changing all of them at once rarely fits in the memory of the card.
        changed=set(rng.sample(names,min(len(names),rng.randint(1,3)))) if explore else set(names)
        for k,values in axes.items():
            if k not in changed:continue
            good,bad=distributions[k]
            i=rng.randrange(len(values)) if explore else rng.choices(range(len(values)),weights=good)[0]
            candidate=assign(candidate,k,values[i])
            if not explore:gain+=math.log(good[i]/bad[i])
        if not valid(candidate):continue
        probability=feasible(candidate,axes,rows)
        if probability<.2:continue
        gain+=math.log(probability)
        if gain>best:best=gain;winner=candidate
    return winner

def prune(first,leader):
    read=first.get("prompt_per_second") or 0
    if not leader or read>=.7*leader.get("reading",0):return False
    predicted=bench.expected(dict(leader,look=leader.get("look") or 0,reading=read,writing=first.get("predicted_per_second") or leader.get("writing") or 1))
    return predicted>leader["step"]*1.4

def estimate(about,layout):
    cards=layout.get("cards",[]);layers=max(1,about["layers"])
    share=min(1,layout.get("layers",layers)/layers) if cards else 0
    if layout.get("experts_out"):share*=1-.85*min(1,layout["experts_out"]/layers)
    kv=layout.get("context",16384)*.03*{"q8_0":.53,"q4_0":.28}.get(layout.get("pack"),1)
    weights=about["mb"]*1.04;cache=layout.get("cache",0)
    ram=weights*(1-share)+layout.get("host_cache",0)+(kv if not cards or layout.get("talk")=="memory" else 0)
    splits=layout.get("split") or [1]*len(cards)
    need={"ram":round(ram)}
    for card,ratio in zip(cards,splits):
        size=(weights*share+(kv if layout.get("talk")!="memory" else 0))*ratio/max(1,sum(splits))
        if card==cards[0]:size+=cache+(about.get("eyes_mb") or 0)
        need[card]=round(size+450+layout.get("batch",512)*.1)
    return need

def valid(g,about,l):
    if tuner.way(l)!=g["way"]:return False
    if l.get("batch",512)>l.get("logical_batch",max(2048,l.get("batch",512))):return False
    quant=str(l.get("pack","")).startswith("q")
    if (l.get("khad") or l.get("vhad")) and not quant:return False
    if quant and l.get("flash") in ("off","0"):return False
    if g["backend"].startswith("cuda") and l.get("pack_v",l.get("pack"))!=l.get("pack"):return False
    if l.get("way")=="tensor" and (l.get("flash")!="on" or quant or l.get("zero") or len(g["devices"])<2 or len({c["vendor"] for c in g["devices"]})!=1):return False
    if l.get("cache") and (l.get("batch",512)>32 or l.get("repack")=="on"):return False
    if l.get("mtp") and l.get("use_draft"):return False
    if l.get("draft_amount") and not (l.get("mtp") or l.get("use_draft")):return False
    if "draft_layers" in l and not l.get("use_draft"):return False
    if l.get("rtr") and l.get("experts_out"):return False
    if max(l.get("threads",1),l.get("threads_batch",1))>(psutil.cpu_count() or 1):return False
    if l.get("draft_min",0)>l.get("ahead",8):return False
    if any(k in l for k in ("draft_min","draft_p","ahead")) and not (l.get("guess") or l.get("guesser")):return False
    if str(l.get("guess","")).startswith("draft-") and not l.get("guesser"):return False
    if l.get("see_min",0)>l.get("see_max",8192):return False
    if l.get("zero"):return True
    need=estimate(about,l)
    if need["ram"]>.85*psutil.virtual_memory().available/2**20:return False
    # What ran before proves that anything asking no more of any card fits as well, whatever the estimate says.
    if any(r.get("ok") and r["layout"].get("cards") and not r["layout"].get("zero") and all(size<=estimate(about,r["layout"]).get(d,0) for d,size in need.items()) for r in g["rows"]):return True
    if any(need.get(c["id"],0)>c["free"]+250 for c in g["devices"]):return False
    for r in g["rows"]:
        if r.get("why")!="no_room" or r["layout"].get("zero"):continue
        prior=r.get("need") or estimate(about,r["layout"])
        # Which card was full is not known. Only a layout that asks at least as much of every card must fail again.
        sizes={d:size for d,size in prior.items() if size>0 and d!="ram"}
        if sizes and all(need.get(d,0)>=size for d,size in sizes.items()):return False
    return True

# ---- the search: first where the model lies, then one small setting after another, then only what helped ----
SCREEN=("batch","pack","flash","way","eyes","guess","mtp","use_draft","threads_batch","threads","logical_batch","prio","poll","load_mode","host","repack","offload","reuse")
def known(g):return {k for space in g["space"].values() for k in space}
def largest(values,fits):return next((v for v in values if fits(v)),None)
def places(g,about,base):
    """The few layouts that decide the most, computed from the free memory instead of guessed."""
    out=[];devices=g["devices"];can=known(g);partial=tuner.partly(about,base);cards=base.get("cards") or []
    def put(**change):
        layout=dict(base)
        for k,v in change.items():layout=assign(layout,k,v)
        out.append(layout)
    fits=lambda k,v:valid(g,about,assign(base,k,v))
    # Once three shares were measured, the fine steps around the best know more than a computed share.
    shares_seen={round(20*r["layout"]["split"][0]/max(.001,sum(r["layout"]["split"]))) for r in g["rows"] if r.get("ok") and r["layout"].get("split")}
    if len(cards)>1 and base.get("split") and len(shares_seen)<3 and ("split" in can or g["engine"]=="kobold"):
        free={d["id"]:max(1,d["free"]-1500) for d in devices};rate={c:g.get("rates",{}).get(c) or 1 for c in cards}
        need=about["mb"]*1.04+base.get("context",16384)*.03
        for first in sorted(cards,key=lambda c:-rate[c])[:2]:
            # As much as fits on one card, the quickest first, and only the rest on the others.
            left=need;took={}
            for c in [first]+sorted((c for c in cards if c!=first),key=lambda c:-rate[c]):took[c]=min(left,free[c]);left-=took[c]
            shares={c:max(5,5*round(20*took[c]/need)) for c in cards};most=max(cards,key=lambda c:shares[c]);shares[most]=100-sum(v for c,v in shares.items() if c!=most);put(split=[shares[c] for c in cards])
        put(split=[max(5,5*round(20*rate[c]/sum(rate.values()))) for c in cards])
    for k,order in (("experts_out",range(1,about["layers"]+1)),("layers",range(about["layers"],0,-1))):
        if k in can and k in base and partial:
            best=largest(order,lambda v:fits(k,v))
            if best:
                for v in (best,best-1,best+1):
                    if 1<=v<=about["layers"]:put(**{k:v})
    if partial and cards:
        # The cards read a long text quicker in larger pieces when a part of the model lies beside them.
        for v in (2048,4096):
            if "batch" in can:put(batch=v)
        if "offload" in can:put(offload="off")
        if "cache" in can and about.get("experts") and base.get("experts_out"):
            spare=min(d["free"]-estimate(about,base).get(d["id"],0) for d in devices)-500
            if spare>=512:put(cache=int(spare//256*256))
    guesses=[v for space in g["space"].values() for v in space.get("guess",()) if str(v).startswith("draft-")]
    if guesses:
        far=base.get("ahead") if str(base.get("guess","")).startswith("draft-") else None
        for v in guesses[:1]:
            for n in ((2,) if not far else (far+1,far-1)):
                if 1<=n<=8:put(guess=v,**({"ahead":n} if "ahead" in can else {}))
    return out
def plain(layout):
    """A layout as single values, so that two of them can be compared setting by setting."""
    out={k:tuple(v) if isinstance(v,list) else v for k,v in layout.items() if k not in ("env","plain","engine","build","backend","zero","zero_way") and v not in ("",None)}
    if out.get("logical_batch")==max(2048,out.get("batch",512)):out.pop("logical_batch")
    out.update(layout.get("env") or {});return out
def matters(rows,least):
    """How much each setting changed the time of a step between two tries that differ in nothing else. Only what is above the noise."""
    good=[(plain(r["layout"]),bool(r.get("older")),r["step"]) for r in rows if r.get("ok") and r.get("step") and not r["layout"].get("zero")];out={}
    for i,(a,old,x) in enumerate(good):
        for b,other,y in good[:i]:
            if old!=other:continue
            k=[k for k in a.keys()|b.keys() if a.get(k)!=b.get(k)]
            if len(k)==1:out[k[0]]=max(out.get(k[0],0),max(x,y)/max(.001,min(x,y))-1)
    return {k:v for k,v in out.items() if v>least}
PLACED=("split","layers","experts_out","cards","overrides","cache","threads","threads_batch","env") # Belongs to one setup and is not carried to another.
def screened(rows,base,k):
    # The earlier test did other work, so what it said about a setting closes nothing.
    mine=plain(base).get(k);return any(plain(r["layout"]).get(k)!=mine for r in rows if not r["layout"].get("zero") and not r.get("older"))
def first_picks(k,values):
    if k=="batch":return [v for v in (2048,1024,256) if v in values]
    if k in ("threads","threads_batch"):
        cores=psutil.cpu_count(logical=False) or 1;return [v for v in ((cores-1,cores//2) if k=="threads" else (psutil.cpu_count() or 1,cores-1)) if v in values]
    if k=="pack":return [v for v in ("q8_0",) if v in values]
    if k=="guess":return [v for v in values if v=="ngram-mod"] or [v for v in values if v!="none" and not str(v).startswith("draft-")]
    if k=="way":return [v for v in ("tensor","row") if v in values]
    return list(values)
def nearby(k,values,base):
    """The next values around the one in use, the wider step first."""
    now=base.get(k)
    if k=="split" and now and len(now)==2:
        share=round(100*now[0]/max(.001,sum(now)));return [[n,100-n] for n in (share+10,share-10,share+5,share-5) if 0<n<100]
    if not ordinal(values):return [v for v in values if v!=now]
    ranked=sorted(values);at=min(range(len(ranked)),key=lambda i:abs(ranked[i]-(now if isinstance(now,(int,float)) else 512 if k=="batch" else ranked[0])))
    return [ranked[i] for i in (at+2,at-2,at+1,at-1) if 0<=i<len(ranked)]

def propose(g,about,top,rank,seen,options,continuing,least=.03):
    """The next configuration of one way and the stage it belongs to. Everything follows from the stored rows, so a search that was stopped goes on where it was."""
    rows=g["rows"];rng=random.Random(len(rows))
    if "space" not in g:configure(g,about,options)
    spaces=g["space"]
    def fresh(l):
        return not l.get("zero") and all(l.get(k) in values for k,(_,values) in g["rules"].items()) and valid(g,about,l) and not seen(l)
    if not seen(g["zero"]):return "zero",g["zero"]
    if g["engine"]=="localmaxxer":return None
    if g.get("conflict"):
        g["error"]=g["conflict"]
        return None
    while g["queue"] and (sum(r.get("stage") in ("seed","shared","tip","way") for r in rows)<4 or not spaces):
        stage,candidate=g["queue"].pop(0)
        candidate=constrained(g,candidate)
        if fresh(candidate):return stage,candidate
    if not spaces:return None
    base=top["layout"] if top and not top["layout"].get("zero") else g["seed"]
    base=constrained(g,base)
    if g["rules"] and fresh(base):return "seed",base
    for candidate in places(g,about,base):
        if fresh(candidate):return "place",candidate
    table={k:v for name,space in spaces.items() if name!="P" or tuner.kind(g["way"])!="cpu" for k,v in space.items()}
    # What won in another setup of this engine is tried here early: all of it together, then each guess at the text ahead alone.
    for other in g.get("others",()):
        won={k:v for k,v in plain(other).items() if k in table and k not in PLACED and plain(base).get(k)!=v}
        for some in (won,{k:v for k,v in won.items() if k=="guess"}):
            candidate=dict(base)
            for k,v in some.items():candidate=assign(candidate,k,v)
            if some and fresh(candidate):return "shared",candidate
    order=[k for k in SCREEN if k in table]+[k for k in table if k not in SCREEN and k not in ("split","layers","experts_out","cards","overrides","ahead","draft_min","draft_p","keep","cache","host_cache","cpu_share","cache_fit","see_min","see_max","talk")]
    for k in order:
        if screened(rows,base,k):continue
        for v in first_picks(k,table[k]):
            candidate=assign(base,k,v)
            if fresh(candidate):return "screen",candidate
    # Only settings that moved the time by more than the noise are looked at more closely.
    strong=matters(rows,least)
    for k in sorted(strong,key=lambda k:-strong[k]):
        for v in nearby(k,table.get(k,[]),base) if k in table or k=="split" else ():
            candidate=assign(base,k,v)
            if fresh(candidate):return "refine",candidate
    # When screening and refining are used up before the tries the person set, the search goes on among the remaining values, so a setup gets the number of tries that was asked for.
    if True:
        # First among the settings that mattered; when every value of those was tried, among all of them, so a setup is not ended while untried settings remain.
        wide={k:v for k,v in table.items() if k not in ALLOWED_ENV}
        for space in ({k:v for k,v in wide.items() if k in strong},wide):
            result=tpe(space,base,rows,rank,rng,fresh) if space else None
            if result:return "audit",result
    return None

def score(row,objective,reading_floor=0):
    if objective=="writing":
        return 1/max(.001,row.get("writing") or 0) if (row.get("reading") or 0)>=reading_floor else math.inf
    if objective=="start":return row.get("first_word") or math.inf
    return row.get("score") or row.get("step",math.inf)

def floor(cv,n):
    """The smallest difference that n runs on each side can show, never below three in a hundred.
    Guessing text ahead makes the steps of one run very unequal. That is no noise between two runs, so the limit has a top."""
    return min(.06,max(.03,2.8*(cv or 0)*math.sqrt(2/max(1,n))))
def choose(rows,objective,least=.03,right=0):
    rows=[r for r in rows if r.get("ok") and r.get("right",0)>=right and not r.get("spilled")]
    if not rows:return None
    floor=.8*max((r.get("reading") or 0) for r in rows)
    best=None
    for row in sorted(rows,key=lambda r:r.get("time","")):
        value=score(row,objective,floor)
        if not math.isfinite(value):continue
        # The answer check is passed or not: a row checked with more questions does not beat a faster row that passed too.
        this=bench.order(row,value)
        if best:that=bench.order(best,score(best,objective,floor))
        if not best or this[:-1]<that[:-1] or (this[:-1]==that[:-1] and this[-1]*(1 if best.get("older") and not row.get("older") else 1+least)<that[-1]):best=row
    return best

def counters(category,counter,instance="*"):
    import win32pdh as pdh
    query=pdh.OpenQuery()
    try:
        names=set(pdh.EnumObjectItems(None,None,category,pdh.PERF_DETAIL_WIZARD)[1])
        items=[pdh.AddCounter(query,pdh.MakeCounterPath((None,category,name,None,-1,counter))) for name in names if instance in ("*",name) or name.lower().startswith(instance.lower()+"_")]
        pdh.CollectQueryData(query)
        if category=="GPU Engine":
            time.sleep(.25)
            pdh.CollectQueryData(query)
        values=[]
        for item in items:
            try:values.append(pdh.GetFormattedCounterValue(item,pdh.PDH_FMT_DOUBLE)[1])
            except Exception:continue
        return max(values,default=0) if category=="GPU Engine" else sum(values)
    finally:pdh.CloseQuery(query)

def counter(*args):
    try:return counters(*args)
    except Exception:return 0

def adapter_memory(devices):
    values={}
    for device in devices:
        luid=device.get("luid","")
        if not luid or device.get("integrated"):continue
        name=f"luid_0x{luid[:8]}_0x{luid[8:]}"
        try:values[luid]=counters("GPU Adapter Memory","Shared Usage",name)/2**20
        except Exception:continue
    return values

def throttled():
    import subprocess,shutil
    path=shutil.which("nvidia-smi")
    if not path:return False
    for field in ("clocks_event_reasons.active","clocks_throttle_reasons.active"):
        try:
            lines=subprocess.check_output([path,"--query-gpu="+field,"--format=csv,noheader"],creationflags=engine.QUIET,timeout=3,stderr=subprocess.DEVNULL)
            return any(int(x,16)&0x6c for x in lines.splitlines())
        except (OSError,ValueError,subprocess.SubprocessError):pass
    return False

def input_age():
    import ctypes as c
    info=(c.c_uint*2)(8,0)
    if not c.windll.user32.GetLastInputInfo(c.byref(info)):return 60
    return ((c.windll.kernel32.GetTickCount()-info[1])%2**32)//1000

def voice_active():
    import win32event
    try:
        event=win32event.OpenEvent(0x100000,False,"HeyYakVoiceActivity")
        return win32event.WaitForSingleObject(event,0)==0
    except Exception:return False

def preflight(options,continuing,more,phase,stop):
    start=None
    while more():
        battery=psutil.sensors_battery()
        if battery and battery.power_plugged:options.battery=False
        age=input_age() if options.pause_work else 60
        if continuing and battery and not battery.power_plugged and not options.battery:
            phase("power")
        elif age<60:phase("idle",input_age=age)
        elif options.pause_work and voice_active():phase("voice")
        else:
            cpu=psutil.cpu_percent(.5)
            gpu=counter("GPU Engine","Utilization Percentage")
            if max(cpu,gpu)<=15:return False
            now=time.monotonic()
            if start is None:start=now
            if now-start>=120:return True
            if now-start>=5:phase("busy",cpu=round(cpu,1),gpu=round(gpu,1),of_seconds=120)
            stop.wait(1)
            continue
        start=None
        stop.wait(1)
    return False

def configure(g,about,options):
    spaces=axes(g,about,options.experimental)
    prefs=engine.read(engine.HOME/"tuner-settings.json").get(g["build"],{})
    seed=g["seed"]
    rules={}
    if g["engine"] in ("base","llama","ik","lemonade"):
        flags=probe.flag_map(engine.for_layout(seed))
        spaces["U"]={k:v for k,v in probe.experimental(flags).items() if prefs.get("unknown") or prefs.get(k,{}).get("mode") in ("keep_value","search_values")}
    for stage,space in spaces.items():
        for key,values in list(space.items()):
            rule=prefs.get(key,{})
            mode=rule.get("mode")
            if mode=="never_change":
                rules[key]=(mode,[seed.get(key)])
                del space[key]
            elif mode in ("keep_value","search_values"):
                wanted=rule.get("values",[])
                allowed=[v for v in values if str(v) in wanted]
                if not allowed:
                    g["conflict"]=key
                    continue
                rules[key]=(mode,allowed)
                if mode=="keep_value":del space[key]
                else:space[key]=allowed
    for key,rule in prefs.items():
        if key in rules or not isinstance(rule,dict):continue
        if rule.get("mode")=="never_change":rules[key]=("never_change",[seed.get(key)])
    g.update(space=spaces,rules=rules)

def constrained(g,layout):
    result=dict(layout)
    for k in list(result):
        if k.startswith("--") and not any(k in group for group in g["space"].values()):result.pop(k)
    for k,(mode,values) in g["rules"].items():
        if result.get(k) in values:continue
        if values[0] is None:result.pop(k,None)
        else:result=assign(result,k,values[0])
    return result
