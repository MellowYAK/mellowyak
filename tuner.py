# User-facing text must use translation keys only, including English. Edit language resources first.
"""Ideas for the search of the model studio, and profiles that people can give to each other.

Ideas come from small changes of the best layout so far, from pairs of changes that were good, and from public pages where people tell what worked for them.
Text from the internet is never run and never followed. Only known settings with a sensible value are taken out of it, and each one is measured on this computer before it is used."""
import html,json,random,re,time,urllib.error,urllib.parse,urllib.request
import engine
GUESSES=("ngram-mod","ngram-simple","ngram-map-k","ngram-cache")
BATCHES=(128,256,512,1024,2048,4096)
SHARED=engine.HOME/"shared-profiles.json"

# ---- variations ----
def partly(about,layout):
    """True when the processor does a part of the work."""
    return not layout.get("cards") or bool(about.get("table")) or bool(layout.get("experts_out")) or layout.get("layers",999)<about["layers"]
mark=engine.mark
def way(layout):
    """The way a layout divides the model: one card, several cards, a card or cards with ordinary memory, or the processor alone. Small settings (batch, flash attention, guesser, split ratios, threads) do not change it."""
    if layout.get("stock"):return "stock" # The engine as a person installs it: it places the model by itself.
    if layout.get("zero") and layout.get("zero_way"):return layout["zero_way"]
    if layout.get("engine")=="ollama":return "ollama" # Ollama divides the model by itself, so it is a way of its own.
    if layout.get("engine") in ("localmaxxer","foundry","openvino","tabby","vllm"):return layout["engine"] # Its own server places the model.
    cards=tuple(sorted(layout.get("cards") or ()))
    if layout.get("engine")=="lmstudio" and not cards:return "cpu" if layout.get("layers",1)==0 or "cards" in layout else "cards:auto"
    ram=bool(layout.get("layers") or layout.get("experts_out")) # Some of the model lies in ordinary memory.
    if not cards:return "cpu"
    if len(cards)==1:return ("card_ram:" if ram else "card:")+cards[0]
    return ("cards_ram:" if ram else "cards:")+"+".join(cards)
def kind(name):
    """The family of a way: card, cards, card_ram, cards_ram, cpu or ollama."""
    return name.split(":")[0]
def neighbours(about,layout,cards,cpu):
    """Every single small change of this layout that makes sense for this model and these cards."""
    out=[];kind=layout.get("engine","")
    if kind=="lmstudio":return out # It decides by itself how the cards share the work.
    if kind=="strata":
        # It places the experts by itself. What is left is how far it guesses, how much it reads at once, and where the eyes and the model lie.
        for far in (2,3,4,5,1):
            if far!=layout.get("ahead"):out.append(("ahead",dict(guesser="built",ahead=far)))
        for size in (2048,4096,8192,1024):
            if size!=layout.get("batch"):out.append(("batch",dict(batch=size)))
        out.append(("dense",dict(dense="" if layout.get("dense") else 1)))
        for sure in (.3,.7):
            if sure!=layout.get("sure"):out.append(("sure",dict(sure=sure)))
        if about["eyes"]:
            out.append(("eyes",dict(eyes=(layout.get("cards") or ["none"])[0] if layout.get("eyes","none")=="none" else "")))
            for pair in ((1024,2048),(1024,1400),(512,2048),(0,2048)):
                if (layout.get("see_min",0),layout.get("see_max",0))!=pair:out.append(("picture",dict(see_min=pair[0] or "",see_max=pair[1])))

        return out
    def put(name,**change):
        if not (kind=="kobold" and set(change)&{"guess","way","keep"}):out.append((name,change))
    at=min(range(len(BATCHES)),key=lambda i:abs(BATCHES[i]-layout.get("batch",512)))
    for i in (at+1,at-1,at+2):
        if 0<=i<len(BATCHES):put("batch",batch=BATCHES[i])
    many=layout.get("cards") or [];split=layout.get("split")
    if len(many)>1 and split:
        whole=sum(split)
        for step in (.08,-.08,.18,-.18):
            for i in range(len(split) if len(split)>2 else 1):
                part=split[i]/whole+step
                if .03<part<.97:put("several_cards",split=[round(100*part) if j==i else round(100*(1-part)*x/max(.001,whole-split[i])) for j,x in enumerate(split)])
        # The guesser and the last step lie on the card that is named last.
        if len(many)==2:put("order",cards=many[::-1],split=split[::-1])
        put("way",way="row" if layout.get("way")!="row" else "layer")
    if about["eyes"]:
        # The eyes can lie beside the large model, on another card, or with the processor.
        for place in [c["id"] for c in cards]+["none"]:
            if place!=(layout.get("eyes") or (many or ["none"])[0]):put("eyes",eyes=place)
    if partly(about,layout):
        for n in dict.fromkeys((cpu["cores"],max(1,cpu["cores"]-1),cpu["threads"],max(1,cpu["cores"]//2))):
            if n!=layout.get("threads"):put("threads",threads=n)
            if n!=layout.get("threads_batch"):put("threads",threads_batch=n)
        put("prio",prio=0 if layout.get("prio") else 2)
        few=max(1,about["layers"]//16)
        if layout.get("layers",999)<about["layers"]:put("more_layers",layers=min(about["layers"],layout["layers"]+few));put("more_layers",layers=max(1,layout["layers"]-few))
        if layout.get("experts_out") and kind=="llama":
            # Experts that lie in ordinary memory can visit the cards. That needs some room on them.
            for room in (1000,2000,4000):
                if room!=layout.get("cache"):put("cache",cache=room)
            if layout.get("cache"):put("cache",cache="")
        for n in (1,-1) if layout.get("experts_out") else ():put("more_layers",experts_out=max(0,layout["experts_out"]+n))
        if layout.get("experts_out"):put("more_layers",experts_out=max(0,layout["experts_out"]-few));put("more_layers",experts_out=min(about["layers"],layout["experts_out"]+few))
    put("pack",pack="" if layout.get("pack") else "q8_0")
    put("flash",flash="off" if layout.get("flash")!="off" else "on")
    if about.get("guessers") and kind=="llama":
        # Who guesses ahead, how far, and on which card. The card that guesses can also take a part of the large model.
        for g in about["guessers"]:
            if g["id"]!=layout.get("guesser"):put("guesser",guesser=g["id"],ahead=2 if g["id"]=="built" else 4,**({} if g["id"]=="built" else dict(draft=layout.get("draft") or next((c["id"] for c in cards if c["id"]!=(many or [""])[0]),""))))
        if layout.get("guesser"):
            put("guesser",guesser="",ahead="",draft="")
            if layout["guesser"]=="built":
                for c in ["",*many]:
                    if c!=layout.get("draft","") and len(many)>1:put("guesser",draft=c)
            else:
                for c in cards:
                    if c["id"]!=layout.get("draft"):put("guesser",draft=c["id"])
            for far in (1,2,3,4,6,8,12):
                if far!=layout.get("ahead"):put("ahead",ahead=far)
    for way in GUESSES[:2] if layout.get("guesser") else GUESSES:
        if way!=layout.get("guess"):put("guess",guess=way)
    if layout.get("guess"):put("guess",guess="")
    return out
def round_of(number,about,best,rows,cards,cpu,most=6):
    """The layouts for one more round: new neighbours of the best one, then pairs of changes that were nearly as good. The same layout is never tried twice."""
    seen={mark(r["layout"]) for r in rows};fresh=[];dice=random.Random(number)
    clean=lambda layout:{k:v for k,v in layout.items() if v not in ("",None)}
    def add(name,layout):
        layout=clean(layout)
        if mark(layout) not in seen:seen.add(mark(layout));fresh.append((name,layout))
    rows=[r for r in rows if way(r["layout"])==way(best["layout"])];single=neighbours(about,best["layout"],cards,cpu);good=sorted((r for r in rows if r["ok"] and r["step"]<best["step"]*1.03 and r["layout"]!=best["layout"]),key=lambda r:r["step"])[:4]
    # The quickest in writing, in reading and with pictures can each be another layout. What makes them so quick is joined with the best one first.
    fine=[r for r in rows if r["ok"] and r["right"]>=best.get("right",0) and r["layout"]!=best["layout"]];lead=[]
    for key,sign in (("writing",-1),("reading",-1),("look",1)):
        one=min((r for r in fine if r.get(key)),key=lambda r:sign*r[key],default=None)
        if one and best.get(key) and sign*one[key]<sign*best[key]-abs(best[key])*.05 and one not in lead:lead.append(one)
    for r in lead:
        if r["layout"].get("split") and best["layout"].get("split"):add("together",dict(r["layout"],**{k:v for k,v in best["layout"].items() if k not in ("cards","split","layers","experts_out","eyes","guesser","ahead","draft")}))
    # What was nearly as quick may help together with the best.
    for r in lead+good:
        change={k:v for k,v in r["layout"].items() if best["layout"].get(k)!=v and k not in ("cards","split","layers","experts_out")}
        if change:add("together",dict(best["layout"],**change))
    # Only rows of the same way are given, so neighbours and pairs stay inside it. Other ways get tries of their own from the search.
    dice.shuffle(single)
    for name,change in single:add(name,dict(best["layout"],**change))
    pairs=[(a,b) for a in single for b in single if a[0]<b[0]];dice.shuffle(pairs)
    for a,b in pairs:
        if len(fresh)>=most:break
        add("together",dict(best["layout"],**a[1],**b[1]))
    return fresh[:most]

# ---- what people tell ----
def page(url,most=600000):
    # Nothing about this computer or its owner is sent, only the name of the model inside the address.
    request=urllib.request.Request(url,headers={"User-Agent":"Mozilla/5.0 (compatible; model-tuner)","Accept":"application/json, text/plain, text/html"})
    with urllib.request.urlopen(request,timeout=12) as reply:return reply.read(most).decode("utf-8","replace")
def public_name(model):
    """The family and size of a model, such as "qwen3.5 4b". A model that a person made and named is not looked up."""
    if model.startswith("hf.co/"):model=model.split("/",2)[2]
    elif "/" in model:return ""
    name=re.sub(r"\.gguf$","",model,flags=re.I);base,_,tag=name.partition(":");base=re.sub(r"[-_](gguf|instruct|it|chat|latest)\b","",base,flags=re.I)
    size=re.search(r"\b(\d+(?:\.\d+)?b)\b",(tag+" "+base).lower());text=re.sub(r"[-_]"," ",re.sub(r"[-_]?\d+(?:\.\d+)?b\b","",base,flags=re.I)).strip().lower()
    return (text+(" "+size.group(1) if size else "")) if re.fullmatch(r"[a-z0-9 .]{2,60}",text) else ""
def settings_in(text):
    """Known settings with sensible values, and nothing else."""
    out=[];text=html.unescape(text)
    def every(flags,value=r"[\w.-]+"):return re.findall(r"(?<![\w-])(?:"+flags+r")(?:[ =]+|\s*\\?\n\s*)("+value+r")",text)
    for n in every("-ub|--ubatch-size",r"\d+"):
        if int(n) in BATCHES:out.append(("batch",dict(batch=int(n))))
    for v in every("-ctk|--cache-type-k"):
        if v in ("q8_0","q4_0"):out.append(("pack",dict(pack=v)))
    for v in every("-fa|--flash-attn"):
        if v in ("on","off"):out.append(("flash",dict(flash=v)))
    for v in every("--spec-type"):
        if v in GUESSES:out.append(("guess",dict(guess=v)))
    for n in every("-t|--threads",r"\d+"):
        if 1<=int(n)<=128:out.append(("threads",dict(threads=int(n))))
    for n in every("-tb|--threads-batch",r"\d+"):
        if 1<=int(n)<=128:out.append(("threads",dict(threads_batch=int(n))))
    for n in every("-ncmoe|--n-cpu-moe",r"\d+"):
        if 1<=int(n)<=200:out.append(("more_layers",dict(experts_out=int(n))))
    for v in every("-sm|--split-mode"):
        if v=="row":out.append(("way",dict(way="row")))
    return out
def tips(model,about,cards,cpu,stop=lambda:False):
    """Settings that people wrote about for this family of models, the most often named first. Returns them with the page where each was seen."""
    name=public_name(model);found={};pages=0
    if not name:return [],0
    documents=set()
    def take(text,url,direct=True):
        nonlocal pages
        matches=dict((mark(c),(k,c)) for k,c in settings_in(text))
        if direct and matches and url not in documents:
            documents.add(url)
            pages+=1
        for kind,change in matches.values():
            row=found.setdefault(mark(change),dict(setting=kind,change=change,count=0,url=url));row["count"]+=1
    ask=urllib.parse.quote;family=name.split(" ")[0]
    for query in (f'"{name}" llama-server',f'"{family}" llama-server "ubatch-size"',f'repo:ggml-org/llama.cpp "{family}" tokens per second'):
        if stop():return [],pages
        try:
            for item in json.loads(page("https://api.github.com/search/issues?per_page=20&q="+ask(query))).get("items",[]):take(str(item.get("body") or "")[:60000],str(item.get("html_url",""))[:200],direct=False)
        except (OSError,ValueError):pass
    try:
        for row in json.loads(page("https://huggingface.co/api/models?limit=4&sort=downloads&search="+ask(name.replace(" ","-")+"-gguf"))):
            repo=str(row.get("id",""))
            if stop():break
            if not re.fullmatch(r"[\w.-]+/[\w.-]+",repo):continue
            address="https://huggingface.co/"+repo
            try:take(page(address+"/raw/main/README.md"),address)
            except OSError:pass
            try:talks=json.loads(page("https://huggingface.co/api/models/"+repo+"/discussions")).get("discussions",[])
            except (OSError,ValueError):talks=[]
            for talk in talks[:4]:
                try:take(page(f"{address}/discussions/{int(talk['num'])}"),f"{address}/discussions/{int(talk['num'])}")
                except (OSError,ValueError,KeyError):pass
    except (OSError,ValueError):pass
    fits=[]
    for row in sorted(found.values(),key=lambda r:-r["count"]):
        change=row["change"]
        # Advice for a part that this model or computer does not have is left out.
        if "experts_out" in change and (not about["experts"] or change["experts_out"]>about["layers"]) or "way" in change and len(cards)<2 or "threads" in change and change["threads"]>cpu["threads"]:continue
        fits.append(row)
    return fits,pages

# ---- profiles for other people ----
LAYOUT={"context":int,"batch":int,"layers":int,"experts_out":int,"threads":int,"threads_batch":int,"prio":int,"lock":str,"keep":int,"split":list,"cards":list,"eyes":str,"see_min":int,"see_max":int,"pack":str,"flash":str,"guess":str,"guesser":str,"ahead":int,"dense":int,"cache":int,"draft":str,"way":str,"talk":str,"engine":str}
def tidy(layout):
    """Only known names with the right kind of value. A card is written as its place in the list, because its name in the engine differs from computer to computer."""
    out={}
    for key,kind in LAYOUT.items():
        value=layout.get(key)
        if value is None or value=="" or isinstance(value,bool):continue
        if kind is int and isinstance(value,int) and 0<=value<=1000000:out[key]=value
        elif kind is str and isinstance(value,str) and re.fullmatch(r"[\w-]{1,20}",value):out[key]=value
        elif key=="cards" and isinstance(value,list) and len(value)<=8 and all(isinstance(c,(int,str)) and re.fullmatch(r"\w{1,12}",str(c)) for c in value):out[key]=value
        elif key=="split" and isinstance(value,list) and len(value)<=8 and all(isinstance(x,(int,float)) and 0<=x<=1000 for x in value):out[key]=value
    return out
def computer():
    import platform,psutil,winreg
    found=engine.program();name=platform.processor()
    try:
        with winreg.OpenKey(winreg.HKEY_LOCAL_MACHINE,r"HARDWARE\DESCRIPTION\System\CentralProcessor\0") as key:name=winreg.QueryValueEx(key,"ProcessorNameString")[0].strip()
    except OSError:pass
    return dict(processor=name[:80],cores=psutil.cpu_count(logical=False) or 1,threads=psutil.cpu_count() or 1,ram_gb=round(psutil.virtual_memory().total/2**30),cards=[dict(name=c["name"][:60],gb=round(c["total"]/1024,1)) for c in found[2]] if found else [])
def card_of(model,about,profile,sight,score,version):
    """Everything another person needs to compare or repeat this, and nothing about who made it: no user name, no folder, no address."""
    layout=tidy(profile["layout"]);ids=[c["id"] for c in engine.program()[2]]
    if "cards" in layout:layout["cards"]=[ids.index(c) for c in layout["cards"] if c in ids]
    if layout.get("eyes") in ids:layout["eyes"]=str(ids.index(layout["eyes"]))
    result=profile.get("result") or {};numbers={k:result.get(k) for k in ("step","reading","writing","usual") if isinstance(result.get(k),(int,float))}
    return dict(kind="yak-model-profile",format=1,yak=version,time=time.strftime("%Y-%m-%d"),model=model,size_mb=about["mb"],layers=about["layers"],computer=computer(),layout=layout,result=numbers,sight=(sight or {}).get("score"),score=score if isinstance(score,int) else None)
def accept(text):
    """A profile that came from somebody else. Everything in it is checked, and nothing in it is used before it was measured here."""
    row=json.loads(text)
    if not isinstance(row,dict) or row.get("kind")!="yak-model-profile" or row.get("format")!=1:raise ValueError
    word=lambda v,most:re.sub(r"[^\w .:/()@+-]","",str(v or ""))[:most];number=lambda v,top:v if isinstance(v,(int,float)) and not isinstance(v,bool) and 0<=v<=top else None
    pc=row.get("computer") if isinstance(row.get("computer"),dict) else {};result=row.get("result") if isinstance(row.get("result"),dict) else {}
    model=str(row.get("model",""))
    if not re.fullmatch(r"[A-Za-z0-9_.:/-]{1,180}",model) or not number(result.get("step"),100000) or not isinstance(row.get("layout"),dict):raise ValueError
    return dict(model=model,time=word(row.get("time"),10),size_mb=number(row.get("size_mb"),10**7),layout=tidy(row["layout"]),result={k:number(result.get(k),10**6) for k in ("step","reading","writing","usual")},sight=number(row.get("sight"),100),score=number(row.get("score"),100),
        computer=dict(processor=word(pc.get("processor"),80),ram_gb=number(pc.get("ram_gb"),10**5),cards=[dict(name=word(c.get("name"),60),gb=number(c.get("gb"),10**4)) for c in (pc.get("cards") if isinstance(pc.get("cards"),list) else [])[:8] if isinstance(c,dict)]))
def here(layout,cards):
    """The layout of another computer in the terms of this one, or nothing when it needs more cards than there are."""
    out=dict(layout);ids=[c["id"] for c in cards]
    try:
        out["cards"]=[ids[int(c)] for c in layout.get("cards",[])]
        if "eyes" in out:out["eyes"]=ids[int(out["eyes"])]
    except (ValueError,IndexError):return None
    return out
