# User-facing text must use translation keys only, including English. Edit language resources first.
"""Local measurement history. Only an explicit check adds a sample to an existing key."""
import functools,hashlib,json,shutil,statistics,time
from pathlib import Path
import bench,engine,tuner

def digest(data):
    return hashlib.sha1(json.dumps(data,sort_keys=True).encode()).hexdigest()

@functools.lru_cache(maxsize=128)
def file_id(path,size,mtime):
    with open(path,"rb") as stream:
        head=stream.read(4194304)
        stream.seek(max(0,size-4194304))
        return str(size)+"-"+hashlib.sha1(head+stream.read(4194304)).hexdigest()

def identify(file):
    path=Path(file);stat=path.stat()
    return file_id(path,stat.st_size,stat.st_mtime_ns)

@functools.lru_cache(maxsize=64)
def facts(model):
    try:
        info=engine.facts(model)
        if info or model in engine.read(engine.OWN):return info
        item=next((r for r in engine.web(engine.OLLAMA+"/api/tags").get("models",[]) if r.get("name")==model),None)
        if item and item.get("digest"):
            return dict(model=model,model_id=item["digest"],only_ollama=True,mb=round(item.get("size",0)/2**20),context=0,layers=0,eyes="",eyes_mb=0,experts=0,sees=False)
    except (OSError,ValueError,KeyError):return None

@functools.lru_cache(maxsize=64)
def installed(kind):
    import custom
    if custom.known(kind):return custom.build(kind),custom.backend(custom.rows()[kind])
    item=engine.read(engine.ENGINES).get(kind,{})
    found=engine.program(kind) if kind!="ollama" else None
    path=found[0] if found else engine.read(engine.SERVICE).get("program")
    backend=item.get("backend") or "auto"
    if found:
        import re
        hint=found[1].get("GGML_BACKEND_PATH","")+" "+str(path.parent.name)
        match=re.search(r"(cuda\d+|vulkan|sycl|rocm|openvino|cpu)",hint.lower())
        if match:backend=match[1]
        elif found[2]:backend=re.sub(r"\d+$","",found[2][0]["id"]).lower()
    version=str(item.get("version") or "local")
    if path and Path(path).is_file():version+="-"+identify(path).split("-")[-1][:12]
    return (kind or "base")+"@"+version+"/"+backend,backend

def canon(about,layout):
    if layout.get("stock"):return {k:layout[k] for k in ("stock","context","think") if layout.get(k)}
    out={k:v for k,v in layout.items() if k not in ("plain","engine","build","backend","env","zero_way") and v not in ("",None,False)}
    if layout.get("engine")=="ollama":
        return {k:layout[k] for k in ("context","batch","threads","num_gpu","pack","flash","spread","library") if k in layout}
    if layout.get("zero"):
        return {k:out[k] for k in ("zero","cards","context","think") if k in out}
    cards=out.get("cards",[])
    out.setdefault("batch",512)
    if out.get("logical_batch")==max(2048,out["batch"]):out.pop("logical_batch")
    for k,v in dict(host="on",repack="on",offload="on",swa="off",talk="device",load_mode="auto").items():
        if out.get(k)==v:out.pop(k)
    out.setdefault("context",16384)
    out.setdefault("flash","auto")
    if not about.get("experts"):
        out.pop("experts_out",None);out.pop("cache",None)
    if not about.get("eyes"):
        for k in ("eyes","see_min","see_max"):out.pop(k,None)
    if len(cards)<2:
        out.pop("split",None);out.pop("way",None)
    else:
        out.setdefault("way","layer")
        shares=out.get("split",[])
        if sum(shares):out["split"]=[round(100*x/sum(shares)) for x in shares] # One layer of a model can be less than five in a hundred.
    if not cards:out.pop("layers",None);out.pop("cards",None)
    else:out["layers"]=layout.get("layers",999)
    if not tuner.partly(about,layout) and layout.get("engine")!="kobold":
        out.pop("threads",None);out.pop("threads_batch",None)
    if str(out.get("pack")).startswith("q"):out["flash"]="on"
    for k in ("features","disabled"):
        if k in out:out[k]=sorted(out[k])
    return out

def arm_of(about,layout):
    kind=layout.get("engine","")
    build,backend=(layout["build"],layout.get("backend") or layout["build"].split("/")[-1]) if layout.get("build") else installed(kind)
    way=tuner.way(layout)
    return dict(engine=kind or "base",build=build,backend=backend,way=way,arm=build+"|"+way,model_id=about.get("model_id") or identify(about["file"]),about=about)

def key(arm,layout,env):
    return digest([arm["build"],arm["backend"],arm["model_id"],arm["way"],canon(arm["about"],layout),env])

def fields(about,layout):
    arm=arm_of(about,layout);env=layout.get("env",{})
    ident=key(arm,layout,env);arm.pop("about")
    return dict(arm,key=ident,env=env)

def sample(row,check):
    return dict({k:row[k] for k in (*engine.SHOWN,"time") if k in row and k!="places"},check=check)

def load():
    if not engine.TRIES.exists():return {}
    data=json.loads(engine.TRIES.read_text(encoding="utf-8"))
    if not isinstance(data,dict):raise ValueError("Invalid measurement history")
    return data

def rekeyed(r,about):
    """Shares of cards were once rounded to five in a hundred, so that near ones counted as the same test."""
    if r.get("key") and len(r["layout"].get("split") or [])>1 and not r.get("fine"):
        r["key"]=key(dict({k:r.get(k,"") for k in ("build","backend","model_id","way")},about=about),r["layout"],r.get("env") or {});r["fine"]=True;return True
    return False
def migrate(model,about):
    data=load();rows=data.get(model,[])
    if about and any([rekeyed(r,about) for r in rows]):engine.write(engine.TRIES,data)
    # Rows from before the card fingerprint existed were measured on this computer (the file is local), so they get the
    # cards of now once; otherwise they never count as the best and the search cannot start from them.
    bare=[r for r in rows if r.get("migrated") and not r.get("cards")]
    if bare:
        for r in bare:r["cards"]=engine.fingerprint()
        engine.write(engine.TRIES,data)
    if not about or not any(not r.get("key") for r in rows):return
    backup=engine.TRIES.with_name(time.strftime("engine-tries.backup-%Y%m%d-%H%M%S.json"))
    if not backup.exists():shutil.copy2(engine.TRIES,backup)
    for r in rows:
        if r.get("key"):continue
        r.update(fields(about,r["layout"]),migrated=True,stage="legacy",score=r.get("step"))
        r["samples"]=[sample(r,False)]
    engine.write(engine.TRIES,data)

def judged(row):
    """The answers count only from the test that the numbers come from. An older verdict never sticks to a new measurement."""
    if row.get("bench")==bench.VERSION and row.get("samples"):
        row["quality"]=next((s["quality"] for s in reversed(row["samples"]) if s.get("bench")==bench.VERSION and s.get("quality") is not None),None)
    return row

def add(model,layout,result,setting="",source="",check=False):
    about=facts(model)
    if not about or not result or result.get("why")=="stopped":return
    migrate(model,about)
    data=load();rows=data.setdefault(model,[])
    row=fields(about,layout)
    old=next((r for r in rows if r["key"]==row["key"]),None)
    if old and not check:return old
    row.update({k:result[k] for k in engine.SHOWN if k in result})
    row.update(layout={k:v for k,v in layout.items() if k!="plain"},time=time.strftime("%Y-%m-%d %H:%M:%S"),score=result.get("step"),stage="stock" if layout.get("stock") else "zero" if layout.get("zero") else setting,setting=setting,source=source,cards=engine.fingerprint(),samples=[],check_only=check)
    if row["layout"].get("split"):row["fine"]=True
    if not old:rows.append(row)
    target=old or row
    target["samples"].append(sample(row,check))
    # A check with the newer test replaces what the older one measured, because their steps are not the same work.
    newer=row.get("ok") and target.get("bench")!=row.get("bench")
    if check and row.get("ok") and (newer or not target.get("ok")):target.update({k:row[k] for k in engine.SHOWN if k in row})
    same=[s for s in target["samples"] if s.get("ok") and s.get("bench")==target.get("bench")]
    for k in ("reading","writing","first_word","step","score","load","look","cold","warm","cached","cv"):
        values=[s[k] for s in same if s.get(k) is not None]
        if values:target[k]=round(statistics.median(values),3)
    target.update(runs=len(target["samples"]),time=row["time"]);judged(target)
    engine.write(engine.TRIES,data)
    return target

def rows(model,arm=None):
    about=facts(model)
    migrate(model,about)
    found=[r for r in load().get(model,[]) if not arm or r.get("arm")==arm]
    # A configuration that both tests measured shows how far the estimate for the older rows of its way is off.
    off={}
    for r in found:
        old=[bench.expected(dict(s,wrote=r.get("wrote"))) for s in r.get("samples",[]) if s.get("ok") and s.get("bench")!=bench.VERSION and s.get("reading") and s.get("writing")]
        if r.get("bench")==bench.VERSION and r.get("ok") and old:off.setdefault(r.get("arm"),[]).append(r["step"]/max(.01,statistics.median(old)))
    out=[]
    wrote=max((r.get("wrote") or 0 for r in found if r.get("bench")==bench.VERSION),default=0)
    for r in found:
        r=bench.scaled(judged(r),wrote)
        if r.get("older") and off.get(r.get("arm")):r["step"]=r["score"]=round(r["step"]*statistics.median(off[r["arm"]]),2)
        out.append(r)
    return out

def seen(key):
    return any(r.get("key")==key for group in load().values() for r in group)

def leader(model,arm):
    return min((r for r in rows(model,arm) if r.get("ok")),key=lambda r:(-r["right"],r["score"]),default=None)

def zero(model,arm):
    return next((r for r in rows(model,arm) if r.get("stage")=="zero"),None)

SHARED=engine.HOME/"shared-seeds.json"
PLAIN=("engine","backend","way","right","reading","writing","first_word","step","score")

def export(model,target):
    """Write the best working configurations of one model to a file the person chose. No paths, names or keys of this computer go into it."""
    import hardware
    about=facts(model) or {}
    found=sorted((r for r in rows(model) if r.get("ok") and r.get("stage") not in ("zero","stock")),key=lambda r:(-r["right"],r["score"]))
    best={};[best.setdefault(r["arm"],r) for r in found]
    def clean(layout):return {k:v for k,v in layout.items() if k not in ("plain","env","build","file","path") and not (isinstance(v,str) and ("\\" in v or "/" in v and ":" in v))}
    info=hardware.probe()
    out=dict(kind="yak-speed-seeds",version=1,model=dict(arch=engine.head(Path(about["file"])).get("general.architecture","") if about.get("file") else "",mb=about.get("mb",0),layers=about.get("layers",0),experts=about.get("experts",0),quant=Path(about.get("file","")).stem.rsplit("-",1)[-1].lower()),
             hardware=dict(gpus=[dict(vendor=g.get("vendor",""),mb=g.get("dedicated_mb",0),compute=g.get("nvidia",{}).get("compute_cap","")) for g in info.get("gpus",[])],ram_mb=info.get("ram",{}).get("total_mb",0),cores=info.get("cpu",{}).get("physical",0)),
             rows=[dict({k:r[k] for k in PLAIN if k in r},build=r.get("build","").split("@")[0],layout=clean(r["layout"])) for r in list(best.values())[:12]])
    Path(target).write_text(json.dumps(out,indent=1,ensure_ascii=False),encoding="utf-8")
    return len(out["rows"])

def export_test(model,key,target):
    """One measured test, or all of them, whole, so that it can come back later as it was. For this computer or another one of the same person."""
    found=[r for r in load().get(model,[]) if key in ("all",r.get("key"),engine.short(r["layout"]))]
    if not found:return 0
    Path(target).write_text(json.dumps(dict(kind="yak-speed-test",version=1,name=model,rows=found),indent=1,ensure_ascii=False),encoding="utf-8");return len(found)
def take_tests(model,data):
    """A saved test comes back as a measured one, but only for the same model file. A test that is already there stays."""
    about=facts(model)
    if not about:raise ValueError("no model")
    store=load();mine=store.setdefault(model,[]);there={r.get("key") for r in mine};count=0
    for r in data.get("rows",[])[:5000]:
        if not isinstance(r,dict) or not isinstance(r.get("layout"),dict) or not isinstance(r.get("samples"),list) or not isinstance(r.get("step"),(int,float)):raise ValueError("not a test")
        if r.get("model_id")!=fields(about,r["layout"])["model_id"]:raise ValueError("another model")
        rekeyed(r,about)
        if r["key"] in there:continue
        mine.append(r);count+=1 # The file comes back whole, also where it holds one test twice.
    if count:engine.write(engine.TRIES,store)
    return count
def take(model,source):
    """Read a shared file. Its rows only seed future searches; they are never counted as tries measured here."""
    data=json.loads(Path(source).read_text(encoding="utf-8"))
    if data.get("kind")=="yak-speed-test":return take_tests(model,data)
    if data.get("kind")!="yak-speed-seeds" or not isinstance(data.get("rows"),list):raise ValueError("not a seeds file")
    keep=[dict({k:r[k] for k in PLAIN if k in r and isinstance(r[k],(int,float,str))},build=str(r.get("build",""))[:40],layout={k:v for k,v in r.get("layout",{}).items() if isinstance(v,(int,float,str,bool,list))}) for r in data["rows"][:50] if isinstance(r,dict) and isinstance(r.get("layout"),dict)]
    store=engine.read(SHARED);store[model]=keep;engine.write(SHARED,store)
    return len(keep)

def shared(model,arm):
    return [dict(r,ok=True,shared=True,right=r.get("right",0),score=r.get("score") or 1e9) for r in engine.read(SHARED).get(model,[]) if r.get("way")==arm["way"] and r.get("engine")==arm["engine"]]

def seeds(model,arm,n=5):
    old=shared(model,arm)+[r for r in rows(model) if r.get("model_id")==arm["model_id"] and r.get("way")==arm["way"] and r.get("engine")==arm["engine"] and r.get("build")!=arm["build"] and r.get("ok") and r.get("stage") not in ("zero","stock")]
    return sorted(old,key=lambda r:(not r.get("shared"),-r["right"],r["score"]))[:n]

def delete(model,ident):
    data=load();group=data.get(model,[])
    def match(r):
        return not ident or ident in (r.get("key"),engine.short(r["layout"]),"arm:"+digest(r.get("arm")),"engine:"+digest(r.get("engine")))
    gone=[r for r in group if match(r)]
    data[model]=[r for r in group if not match(r)]
    if not data[model]:data.pop(model,None)
    engine.write(engine.TRIES,data)
    saved=engine.read(engine.PROFILES);profiles=saved.get(model,{})
    for name,p in list(profiles.get("profiles",{}).items()):
        if not ident or engine.short(p["layout"])==ident or (facts(model) and match(dict(fields(facts(model),p["layout"]),layout=p["layout"]))) or any(engine.mark(p["layout"])==engine.mark(r["layout"]) for r in gone):
            if name==profiles.get("chosen"):p["history_deleted"]=True
            else:profiles["profiles"].pop(name)
    if profiles:engine.write(engine.PROFILES,saved)
    return len(gone)
