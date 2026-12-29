# User-facing text must use translation keys only, including English. Edit language resources first.
"""Read the installed program's own option descriptions before offering settings."""
import functools,hashlib,json,re,subprocess,time
from pathlib import Path
import engine

CACHE=engine.HOME/"engine-capabilities.json"
AXES={
    "layers":("-ngl --gpu-layers --n-gpu-layers","P",["auto","all"]),
    "experts_out":("-ncmoe --n-cpu-moe","P",[0,1,2,4,8,16,32]),
    "ffn":("-ncffn","P",list(range(9))),
    "cards":("-dev --device","P",[]),"main_gpu":("-mg --main-gpu","P",[0,1]),
    "way":("-sm --split-mode","P",["layer","row","tensor"]),
    "split":("-ts --tensor-split","P",[]),"overrides":("-ot --override-tensor","P",[]),
    "fit":("-fit --fit","seed",["on","off"]),"fit_target":("-fitt --fit-target","seed",[512,1024]),
    "fit_context":("-fitc --fit-ctx","seed",[]),
    "logical_batch":("-b --batch-size","C",[2048,4096,8192]),
    "batch":("-ub --ubatch-size","C",[256,512,1024,2048,4096,8192]),
    "threads":("-t --threads","C",[]),"threads_batch":("-tb --threads-batch","C",[]),
    "prio":("--prio","C",[0,2]),"poll":("--poll","C",[0,50]),
    "offload":("--op-offload --no-op-offload","C",["on","off"]),
    "flash":("-fa --flash-attn","M",["auto","on","off"]),
    "pack":("-ctk --cache-type-k","M",["f16","q8_0","q4_0","bf16"]),
    "pack_v":("-ctv --cache-type-v","M",["f16","q8_0","q4_0","bf16"]),
    "talk":("-nkvo --no-kv-offload","M",["memory","device"]),
    "load_mode":("-lm --load-mode --mlock --no-mmap","M",["auto","none","mmap","mlock","mmap+mlock","dio"]),
    "repack":("--repack -nr --no-repack","M",["on","off"]),"host":("--no-host","M",["on","off"]),
    "cache":("--moe-cache-mib","M",[0,512,1024,2048]),"host_cache":("--moe-cache-host-mib","M",[0,512,1024,2048]),
    "cpu_share":("--moe-cache-cpu-share","M",[0,.25,.5]),"cache_fit":("--moe-cache-fit","M",["on","off"]),
    "swa":("--swa-full","M",["on","off"]),
    "guess":("--spec-type","X",["none","ngram-simple","ngram-mod","ngram-map-k","ngram-cache","draft-mtp","draft-simple","draft-eagle3","draft-dflash"]),
    "ahead":("--spec-draft-n-max --draft-max","X",list(range(1,9))),
    "draft_min":("--spec-draft-n-min --draft-min","X",[0,1,2]),"draft_p":("--spec-draft-p-min --draft-p-min","X",[.5,.7,.9]),
    "reuse":("--cache-reuse","X",[0,256]),"keep":("-cms","X",[256,512]),
    "eyes":("-mmdev","P",[]),"see_min":("--image-min-tokens","X",[512,1024]),"see_max":("--image-max-tokens","X",[2048,4096])
}

def parse(text):
    blocks=[];unparsed=[]
    for line in text.splitlines():
        if line.startswith("-") or line.startswith("  -"):
            blocks.append(line.strip())
        elif line.strip() and blocks and line[:1].isspace():blocks[-1]+=" "+line.strip()
        elif line.strip():unparsed.append(line.strip())
    flags={}
    for line in blocks:
        header,*rest=re.split(r"\s{2,}",re.sub(r",\s+(?=-)",", ",line),maxsplit=1)
        match=re.match(r"^(-{1,2}[\w-]+(?:,\s*-{1,2}[\w-]+)*)\s*(.*)",header)
        if not match:unparsed.append(line);continue
        aliases=re.split(r",\s*",match[1]);arg=match[2].strip()
        if not rest and len(arg.split())>2 and "," not in arg:rest=[arg];arg=""
        desc=" ".join(rest)
        default=re.search(r"default:\s*['\"]?([^,'\")\s]+)",line,re.I)
        values=[]
        choices=re.search(r"[{\[]([\w.+-]+(?:[,|]\s*[\w.+-]+)+)[}\]]",arg)
        if not choices:choices=re.search(r"(?:^|one of:?\s*)([\w.+-]+(?:[,|]\s*[\w.+-]+)+)",arg or desc,re.I)
        if choices and not arg.startswith("<dev"):values=re.split(r"[,|]\s*",choices[1])
        if "-lm" in aliases and not values:
            values=[v for v in ("auto","none","mmap","mlock","mmap+mlock","dio") if v in line.lower()]
            if len(values)<2:values=[]
        typ="enum" if values else "flag" if not arg else "int" if arg in ("N","INT","<int>") else "float" if arg in ("F","P","FLOAT","<float>") else "string"
        for flag in aliases:flags[flag]=dict(long=next((a for a in aliases if a.startswith("--")),flag),aliases=aliases,type=typ,default=default[1] if default else "",values=values,help=line)
    return flags,unparsed

IK={key:(flag,stage,values) for key,flag,stage,values in [
    ("fmoe","--no-fmoe","C",[True]),("active","-ooae","P",[True]),("merge","-muge","C",[True]),("qkv","-mqkv","C",[True]),
    ("ser","-ser","X",["1,6"]),("khad","-khad","M",[True]),("vhad","-vhad","M",[True]),
    ("graph_reuse","-gr","C",[True]),("async_schedule","-sas","C",[True]),("autotune","--spec-autotune","X",[True]),
    ("cuda_options","-cuda","C",["graphs=0","fa-fabsum=1","offload-batch-size=128"])]}

def space(flags,kind="llama"):
    import psutil
    rows=[];used=set()
    for key,(names,stage,choices) in {**AXES,**(IK if kind=="ik" else {})}.items():
        if kind=="ik" and key=="way":choices=choices+["graph","attn"]
        flag=next((f for f in names.split() if f in flags),None)
        if not flag:continue
        item=flags[flag];used.update(item["aliases"])
        if key.startswith("threads"):choices=list(range(1,(psutil.cpu_count() or 1)+1))
        if key=="load_mode" and flag in ("--mlock","--no-mmap"):choices=["mmap","none","mmap+mlock"]
        if item["values"] and choices and all(isinstance(v,str) for v in choices):
            choices=[v for v in choices if v in item["values"]]
        rows.append(dict(item,setting=key,flag=flag,stage=stage,search=choices))
    for name,item in flags.items():
        if name in used:continue
        used.update(item["aliases"])
        rows.append(dict(item,setting=name,flag=name,stage="unknown",search=[]))
    return rows

@functools.lru_cache(maxsize=32)
def sha(path,mtime):
    with open(path,"rb") as stream:return hashlib.file_digest(stream,"sha256").hexdigest()

def read_tool(program,env,args):
    result=subprocess.run([str(program),*args],env=env,cwd=str(program.parent),capture_output=True,stdin=subprocess.DEVNULL,creationflags=engine.QUIET,timeout=45)
    return (result.stdout+b"\n"+result.stderr).decode("utf-8","replace")

def capabilities(found,kind,build,save=False):
    path,env,listed=found
    digest=sha(path,path.stat().st_mtime_ns)
    cache=engine.read(CACHE);info=cache.get(digest)
    if not info:
        version=read_tool(path,env,["--version"]).strip()[:512]
        text=read_tool(path,env,["serve","--help"] if kind=="mistral" else ["--help"])
        flags,unknown=parse(text)
        info=dict(version=version,flags=flags,unparsed=unknown,loads=None,load_error="",help_hash=hashlib.sha256(text.encode()).hexdigest(),probed=time.strftime("%Y-%m-%d %H:%M"))
    devices=engine.listed(path,env) if kind in ("base","llama","ik","lemonade") else listed
    info.update(build=build,devices=devices,sha256=digest)
    if save:cache[digest]=info;engine.write(CACHE,cache)
    return info

def inspect(build):
    import catalogue,history
    row=catalogue.builds().get(build)
    if row:kind=row["engine"];found=catalogue.program(build)
    else:
        kind=build.split("@")[0]
        if kind in ("ollama","lmstudio","strata"):return dict(build=build,settings=provider_settings(kind,build,{}))
        if kind not in ("llama","base","kobold","ik","mistral"):return None
        found=engine.program("" if kind=="base" else kind)
        if build!=history.installed("" if kind=="base" else kind)[0]:return None
    if not found:return None
    info=capabilities(found,kind,build)
    return dict(build=build,version=info["version"],devices=info["devices"],settings=provider_settings(kind,build,info["flags"]),unparsed=info["unparsed"],loads=info["loads"],error=info["load_error"])

def validate(entry,about,stop):
    """Only installation calls this load check. Information commands never start a model."""
    import catalogue
    build=entry["build"];server=None;info=None
    try:
        info=capabilities(catalogue.program(build),entry["engine"],build,True)
        entry["devices"]=info["devices"]
        if entry["engine"] in ("llama","ik","lemonade") and about and about.get("file"):
            ids=[d["id"] for d in info["devices"]]
            if entry["backend"]!="cpu" and not ids:
                entry.update(loads=False,error="--list-devices")
            else:
                layout=dict(engine=entry["engine"],build=build,backend=entry["backend"],cards=ids[:1],context=512,zero=True,probe=True)
                server=engine.start(about,layout,120+15*about["mb"]/1024,stop)
                if server.ready:server.chat([dict(role="user",content="1")],1,120)
                lines=server.log.read_text(encoding="utf-8",errors="replace").splitlines()
                entry.update(loads=server.ready,error="" if server.ready else (lines or [""])[-1][-300:])
        else:entry.update(loads=None,error="")
    except (OSError,ValueError,KeyError,RuntimeError,subprocess.SubprocessError) as exc:
        entry.update(loads=False,error=str(exc)[-300:])
    finally:
        if server:server.close()
    if info:
        cache=engine.read(CACHE)
        cache[info["sha256"]]=dict(info,loads=entry["loads"],load_error=entry["error"])
        engine.write(CACHE,cache)
    rows=engine.read(catalogue.STATE);rows[build]=entry;engine.write(catalogue.STATE,rows)
    return entry

def supported(args,flags):
    """Translate historical spellings. Missing required device controls must never fall back to a different way."""
    aliases={"--spec-draft-n-max":"--draft-max","--spec-draft-n-min":"--draft-min","--spec-draft-p-min":"--draft-p-min","-dev":"--device","-ngl":"--gpu-layers","-ub":"--ubatch-size","-ncmoe":"--n-cpu-moe","-fit":"--fit","-lm":"--load-mode","-sm":"--split-mode","-ts":"--tensor-split"}
    switches={"--no-webui","--jinja","--no-repack","--mlock","--no-mmap","-nkvo","--no-host","--no-op-offload","--op-offload","--swa-full","--repack","--direct-io"}
    out=[];i=0
    while i<len(args):
        name=args[i];i+=1
        value=[] if name in switches else args[i:i+1]
        i+=len(value)
        flag=name if name in flags else aliases.get(name)
        if flag not in flags:
            for names,_,_ in AXES.values():
                if name in names.split() and name not in switches:
                    flag=next((f for f in names.split() if f in flags and f not in switches),None)
                    break
        if flag in flags:
            if name=="-fa" and flags[flag]["type"]=="flag":
                if value==["on"]:out.append(flag)
            else:out.extend([flag,*value])
        elif name=="-lm":
            if value in (["mlock"],["mmap+mlock"]) and "--mlock" in flags:out.append("--mlock")
            if value in (["mlock"],["none"]) and "--no-mmap" in flags:out.append("--no-mmap")
            if value==["dio"] and "--direct-io" in flags:out.append("--direct-io")
        elif name in ("-m","--port","--host","-c") or (name=="-dev" and value!=["none"]):raise ValueError(name)
    return out

_maps={}
def flag_map(found):
    path,env,_=found
    digest=sha(path,path.stat().st_mtime_ns)
    if digest not in _maps:
        record=engine.read(CACHE).get(digest)
        if record:_maps[digest]=record["flags"]
        else:
            try:_maps[digest]=parse(read_tool(path,env,["--help"]))[0]
            except (OSError,subprocess.SubprocessError):return {}
    return _maps[digest]

# Unrecognised options can also control authentication, paths or networking.
EXPERIMENTS={"--cache-prompt","--spec-draft-backend-sampling","--no-cache-prompt","--direct-io","--no-direct-io","--cpu-strict","--cpu-strict-batch","--no-kv-offload"}
def experimental(flags):
    return {k:["on"] for k in EXPERIMENTS if k in flags and flags[k]["type"]=="flag" and k not in AXES["talk"][0].split()}

def provider_settings(kind,build,flags):
    import adapters
    if kind in ("llama","base","ik","lemonade"):
        result=space(flags,kind)
        extras=experimental(flags)
        for item in result:
            if item["stage"]=="unknown":item["search"]=extras.get(item["flag"],[])
            elif item["setting"] in ("layers","experts_out"):item["search"]=list(range(1,257))
            elif item["setting"] in ("fit","fit_target","keep","pack_v"):item["search"]=[]
        return result
    seed=dict(engine=kind)
    if kind in ("kobold","mistral"):
        import catalogue
        if build in catalogue.builds():seed["build"]=build
    ranges=adapters.settings(kind,seed,flags)
    names={"batch":"--blasbatchsize","threads_batch":"--blasthreads","pack":"--quantkv","flash":"--flashattention","lock":"--usemlock","mmap":"--usemmap","mtp":"--usemtp","kv_streaming":"--kv-streaming","reserve":"--vram-reserve-mib","resident":"--resident-experts"}
    rows=[]
    for stage,axes in ranges.items():
        for k,values in axes.items():
            flag=names.get(k,k if k.startswith("--") else "--"+k.replace("_","-"))
            if kind=="kobold":flag=dict(draft_amount="--draftamount",use_draft="--draftmodel",draft_layers="--draftgpulayers",smart_cache="--smartcache",cuda_mode="--usecuda").get(k,flag)
            if kind=="strata":flag=dict(batch="--prefill",dense="STRATA_DENSE_F32",prefetch="STRATA_IO_PREFETCH",pin_gib="STRATA_ARENA_PIN_GIB").get(k,flag)
            if kind=="ollama":flag=dict(flash="OLLAMA_FLASH_ATTENTION",spread="OLLAMA_SCHED_SPREAD",pack="OLLAMA_KV_CACHE_TYPE",library="OLLAMA_LLM_LIBRARY",batch="num_batch",threads="num_thread").get(k,k)
            if kind=="lmstudio":flag=dict(batch="eval_batch_size",flash="flash_attention",talk="offload_kv_cache_to_gpu")[k]
            rows.append(dict(flags.get(flag,{}),flag=flag,setting=k,stage=stage,search=values))
    return rows
