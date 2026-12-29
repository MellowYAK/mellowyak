# User-facing text must use translation keys only, including English. Edit language resources first.
"""What is broken in a running engine. A setting cannot win back what a wrong start loses, so this is looked at before any search.

Every finding is a code with its numbers. The screen says it through the key health.<code>."""
import os,re
import psutil
import engine

def family(server):
    """The engine and everything that it started."""
    try:one=psutil.Process(server.process.pid);return [one.pid]+[p.pid for p in one.children(recursive=True)]
    except (psutil.Error,AttributeError):return []
def borrowed(server):
    """MB of ordinary memory that the cards use for this engine."""
    import optimizer
    total=0
    for pid in family(server):
        try:total+=optimizer.counters("GPU Process Memory","Shared Usage",f"pid_{pid}")
        except Exception:continue
    return total/2**20
def pinned(text):
    """MB that the engine itself placed in ordinary memory where the cards can reach it. That is no overflow."""
    return sum(float(size) for size in re.findall(r"\w+_Host\s+(?:model|output|KV|RS|compute) buffer size\s*=\s*([\d.]+) MiB",text))
def said(server):
    try:return server.log.read_text(encoding="utf-8",errors="replace")
    except (OSError,AttributeError):return ""
def meant(layout):
    """Whether a part of the model was put beside the cards on purpose."""
    return bool(layout.get("experts_out") or layout.get("layers") is not None or not layout.get("cards")) and not layout.get("stock") and not layout.get("zero")

def look(server,about,layout,result,info,cards=()):
    """cards are those that this engine could have used."""
    out=[];add=lambda code,*args:out.append(dict(code=code,args=list(args)));text=said(server);lies=server.places();inside=sum(v for k,v in lies.items() if k!="memory");beside=lies.get("memory",0);whole=max(1,inside+beside);free=psutil.virtual_memory().available/2**20
    moved=re.findall(r"offloaded (\d+)/(\d+) layers",text);on,all_=map(int,moved[-1]) if moved else (0,0);room=sum(c["free"] for c in cards if not c.get("integrated"))
    if inside:
        over=borrowed(server)-pinned(text)
        if over>500:add("spill",round(over/1024,1))
    if not meant(layout):
        if cards and not inside and (moved or "llama" in text.lower()) and beside:add("cpu_only")
        elif all_ and on<all_:add("layers_off" if about["mb"]*1.1+2000<room else "layers_no_room",on,all_)
        elif inside and beside>.25*whole and beside>1000:add("part_off",round(100*beside/whole))
        if inside and re.search(r"\bCPU\s+KV buffer size\s*=\s*(?!0\.00)[\d.]+ MiB",text):add("kv_off")
    works=lies and (not inside or beside>.1*whole) # The processor has real work.
    if works:
        cpu=info["cpu"];used=[int(x) for x in re.findall(r"n_threads = (\d+)",text)];best=cpu["p_cores"] if cpu.get("hybrid") else cpu["physical"]
        if used and used[-1]>best:add("threads",used[-1],best)
        speed,rated=info["ram"].get("speed_mts"),info["ram"].get("rated_mts")
        if speed and rated and speed<.9*rated:add("ram_slow",speed,rated)
        if info["ram"].get("sticks")==1:add("ram_single")
        if "AVX2 = 1" not in text and "avx2" in cpu.get("isa",()) and "system_info" in text:add("old_kernels")
    if free<1200:add("ram_low",round(free/1024,1))
    if re.search(r"[Ff]lash [Aa]ttention (?:not supported|is disabled|was (?:auto, )?set to disabled)",text) and layout.get("flash")!="off":add("flash_off")
    if result.get("bench") and result.get("ok"):
        if result.get("lost"):add("cache_lost")
        elif not result.get("kept") or (result.get("cached") or 0)<.35:add("cache_broken",round(100*(result.get("cached") or 0)))
    return out
