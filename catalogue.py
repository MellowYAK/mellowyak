# User-facing text must use translation keys only, including English. Edit language resources first.
"""Optional Windows engine builds. Inventory is local. Only an explicit offer contacts a provider."""
import os,hashlib,json,re,shutil,time
from pathlib import Path
import engine
SESSION_KEY=os.environ.pop("YAK_LOCALMAXXER_KEY","")
STATE=engine.HOME/"engine-builds.json"

def entry(name,licence,source,exe,assets,status="official",declares="any-gguf",size=0):
    return dict(id=name,family=name,licence=licence,source=source,release=dict(kind="github" if source.startswith("github.com/") else "local",repo=source.removeprefix("github.com/")),
                assets=assets,server=dict(exe=exe,ready="/health",timings=name),declares=declares,status=status,
                notes_key="eng.note_"+name,readme_key="readme."+name,about_mb=size)

def asset(backend,pattern,arch="x64",extra="",isa="",variant=""):
    return dict(id=variant or backend+"-"+arch,backend=backend,match=pattern,extra=extra,needs=dict(arch=arch,isa=isa))

def llama_assets():
    items=[]
    for arch in ("x64","arm64"):
        for backend in ("cpu","vulkan"):
            items.append(asset(backend,rf"llama-.*-bin-win-{backend}-{arch}\.zip",arch))
    for major in (12,13):
        items.append(asset("cuda"+str(major),rf"llama-.*-bin-win-cuda-{major}\.\d+-x64\.zip",extra=rf"cudart-llama-.*-win-cuda-{major}\.\d+-x64\.zip"))
    for backend in ("rocm","sycl","openvino"):
        items.append(asset(backend,rf"llama-.*-bin-win-{backend}(?:-[\w.]+)*-x64\.zip"))
    items.append(asset("opencl",r"llama-.*-bin-win-opencl-adreno-arm64\.zip","arm64"))
    return items

def ik_assets():
    for flag,isa in (("avx2","avx2"),("avx512","avx512f"),("avx512_vnni","avx512_vnni")):
        yield asset("cpu",rf"ik_llama-.*-bin-win-cpu-x64-{flag}\.zip",isa=isa,variant="cpu-"+flag)
        for major in (12,13):
            yield asset("cuda"+str(major),rf"ik_llama-(?!cudart).*win-cuda-{major}\.\d+-x64-{flag}\.zip",isa=isa,variant=f"cuda{major}-{flag}",extra=rf"ik_llama-cudart-.*cuda-{major}\..*\.zip")

def fixed(backends):return [asset(b,"") for b in backends]
CATALOGUE={
    "llama":entry("llama","MIT","github.com/ggml-org/llama.cpp","llama-server.exe",llama_assets(),size=790),
    "ik":entry("ik","MIT","community","llama-server.exe",list(ik_assets()),"community"),
    "kobold":entry("kobold","AGPL-3.0","github.com/LostRuins/koboldcpp","koboldcpp*.exe",[
        asset("cuda12",r"koboldcpp\.exe"),asset("vulkan",r"koboldcpp-nocuda\.exe",variant="nocuda"),asset("oldpc",r"koboldcpp-oldpc\.exe",isa="avx")],size=700),
    "ollama":entry("ollama","MIT","installed","ollama.exe",fixed(["auto"])),
    "lmstudio":entry("lmstudio","lmstudio.ai/app-terms","lmstudio.ai","lms.exe",fixed(["auto"]),size=1230),
    "strata":entry("strata","MIT","github.com/Niko1221/Strata","strata.py",fixed(["cuda12","cuda13","hip","sycl"]),declares=["qwen4moe"],size=1500),
    "localmaxxer":entry("localmaxxer","provider","installed","",fixed(["vulkan"]),"unofficial",["qwen4exp","qwen35moe","qwen3moe","lfm2moe","gpt-oss","gptoss","deepseek2","gemma4"]),
    "mistral":entry("mistral","MIT","community","mistralrs.exe",[asset("cpu",r"mistralrs-cpu-x86_64-pc-windows-msvc\.zip")]),
    # Phase 10: engines with their own model files. Yak never installs them itself; it finds them when the person has them running.
    "foundry":entry("foundry","MIT","installed","foundry.exe",fixed(["auto"]),"experimental","own-format"),
    "openvino":entry("openvino","Apache-2.0","installed","ovms.exe",fixed(["openvino"]),"experimental","own-format"),
    "tabby":entry("tabby","AGPL-3.0","installed","",fixed(["cuda12"]),"experimental","own-format"),
    "vllm":entry("vllm","Apache-2.0","installed","",fixed(["cuda12"]),"experimental","own-format"),
    "lemonade":entry("lemonade","MIT","community","llama-server.exe",[asset("rocm",r"llama-.*-bin-win-rocm-.*-x64\.zip")],"community")
}
KNOWN={k:{n:v[n] for n in ("source","licence","about_mb")} for k,v in CATALOGUE.items() if v["about_mb"]}

def eligibility(info,kind,a):
    gpus=info["gpus"];vendors={g["vendor"] for g in gpus};cpu=info["cpu"]
    backend=a["backend"];isa=a["needs"]["isa"]
    if a["needs"]["arch"]!=info["os"]["arch"]:return "needs_"+a["needs"]["arch"],False
    if isa and isa not in cpu["isa"]:return "needs_"+isa,False
    if kind=="localmaxxer" and "avx2" not in cpu["isa"]:return "needs_avx2",False
    if kind in OWN_FORMAT:
        caps=[float(cc) for g in gpus if re.fullmatch(r"\d+(\.\d+)?",cc:=str(g.get("nvidia",{}).get("compute_cap","")))]
        if kind=="tabby" and not any(c>=7.5 for c in caps):return "needs_turing",False
        if kind=="vllm" and not any(c>=8.0 for c in caps):return "needs_ampere",False
        if kind=="openvino" and "intel" not in vendors and cpu["vendor"]!="intel" and not any(n.get("vendor")=="intel" for n in info.get("npus",[])):return "needs_intel",False
        return ("" if local_endpoint(kind) else "own_format"),False
    if kind=="localmaxxer" and not vulkan13():return "vulkan13",False
    caps=[float(cc) for g in gpus if re.fullmatch(r"\d+(\.\d+)?",cc:=str(g.get("nvidia",{}).get("compute_cap","")))]
    if backend.startswith("cuda"):
        if not caps:return "needs_nvidia",False
        if max(caps)<(7.5 if backend=="cuda13" else 5):return "cc_too_old",False
        if backend=="cuda13" and any(int(g["driver"].split(".")[0])<580 for g in gpus if g.get("nvidia") and g["driver"].split(".")[0].isdigit()):return "needs_driver",False
        return "",(min(caps)>=7.5)==(backend=="cuda13")
    if backend=="vulkan" and not gpus and kind!="kobold":return "needs_gpu",False
    if backend in ("hip","rocm") and "amd" not in vendors:return "needs_amd",False
    if backend in ("sycl","openvino") and "intel" not in vendors and (backend=="sycl" or cpu["vendor"]!="intel"):return "needs_intel",False
    if backend=="opencl" and "qualcomm" not in vendors:return "needs_qualcomm",False
    return "",backend in ("cpu","vulkan","sycl","openvino","opencl") or (backend=="oldpc" and bool(caps) and min(caps)<5)

OWN_FORMAT=("foundry","openvino","tabby","vllm")
PORTS={"tabby":[5000],"vllm":[8000],"openvino":[8000,9000]}

def local_endpoint(kind):
    """The address of a running local OpenAI-compatible server of this engine, or empty. Only 127.0.0.1 is asked."""
    import subprocess,urllib.request
    ports=list(PORTS.get(kind,[]))
    if kind=="foundry":
        exe=shutil.which("foundry")
        if not exe:return ""
        try:text=subprocess.run([exe,"service","status"],capture_output=True,text=True,timeout=10,creationflags=0x08000000).stdout
        except (OSError,subprocess.SubprocessError):return ""
        ports=[int(p) for p in re.findall(r"127\.0\.0\.1:(\d+)",text)]
    if not ports:return ""
    try:
        import psutil
        heard={c.laddr.port for c in psutil.net_connections("tcp") if c.status==psutil.CONN_LISTEN} # Windows waits two seconds for every port where nobody listens.
        ports=[p for p in ports if p in heard]
    except (psutil.Error,OSError):pass
    for port in ports:
        try:
            with urllib.request.build_opener(urllib.request.ProxyHandler({})).open(f"http://127.0.0.1:{port}/v1/models",timeout=2) as reply:
                if json.load(reply).get("data"):return f"http://127.0.0.1:{port}"
        except (OSError,ValueError):continue
    return ""

def builds():
    return {k:v for k,v in engine.read(STATE).items() if Path(v["program"]).is_file()}

def program(build):
    row=builds().get(build)
    if not row:return None
    path=Path(row["program"]);env=engine.surroundings(path.parent,None)
    return path,env,row.get("devices",[])

def choices(info,about):
    import engines,history
    records=builds()
    arch=engine.head(Path(about["file"])).get("general.architecture","") if about and about.get("file") else ""
    rows=[]
    for kind,item in CATALOGUE.items():
        for a in item["assets"]:
            why,preferred=eligibility(info,kind,a)
            slug=kind+"-"+a["id"]
            declared=item["declares"]=="any-gguf" or arch in item["declares"]
            base=dict(engine=kind,asset=a["id"],slug=slug,backend=a["backend"],status=item["status"],licence=item["licence"],recommended=preferred and kind=="llama" and not why,
                      declared=declared,reason=why,installed=False,downloadable=bool(a["match"]) and not why,build="",devices=[])
            if kind=="localmaxxer" and not why and SESSION_KEY:
                rows.append(dict(base,installed=True,build="localmaxxer@external/vulkan",managed=True))
                continue
            if kind in OWN_FORMAT:
                if not why:rows.append(dict(base,installed=True,build=kind+"@local/"+a["backend"],managed=True,declared=False,npu=bool(info.get("npus")) and kind in ("foundry","openvino")))
                else:rows.append(base)
                continue
            matches=[r for r in records.values() if r["slug"]==slug]
            for row in matches:
                rows.append(dict(base,installed=True,build=row["build"],version=row["version"],devices=row.get("devices",[]),error=row.get("error",""),reason="does_not_load" if row.get("loads") is False else "",managed=True))
            if not matches and (a["match"] or kind=="localmaxxer" or not engines.ready(kind) and kind!="ollama"):rows.append(base)
    for kind in ("","llama","kobold","lmstudio","strata","ollama"):
        if kind=="ollama":
            if not engine.answers():continue
            found=None
        else:
            found=engine.program(kind)
            if not found or (not kind and engine.program("llama") and found[0]==engine.program("llama")[0]):continue
        build,backend=history.installed(kind)
        rows.append(dict(engine=kind or "base",slug=kind or "base",build=build,installed=True,managed=False,backend=backend,status="official",
                         licence=CATALOGUE[kind or "llama"]["licence"],reason="",recommended=kind in ("","llama"),devices=found[2] if found else [],declared=kind!="strata" or bool(engines.known_to_strata(about or {}))))
    import custom
    for kind,row in custom.rows().items(): # Engines that the person described.
        rows.append(dict(engine=kind,slug=kind,build=custom.build(kind),installed=True,managed=False,backend=custom.backend(row),status="own",licence="",reason="",recommended=False,devices=[],declared=True))
    return rows

def find(slug):
    for name,item in CATALOGUE.items():
        for a in item["assets"]:
            if slug==name+"-"+a["id"] and a["match"]:return item,a
    raise ValueError("Unknown build")

def offer(slug,repo="",info=None):
    import engines,hardware
    item,a=find(slug)
    if eligibility(info or hardware.probe(),item["id"],a)[0]:raise engines.Refused("nothing")
    source=item["release"]["repo"] if item["release"]["kind"]=="github" else repo
    if not re.fullmatch(r"[\w.-]+/[\w.-]+",source):raise engines.Refused("nothing")
    version,files=engines.released(source,[a["match"]]+([a["extra"]] if a["extra"] else []))
    if not re.fullmatch(r"[\w.+-]+",version):raise engines.Refused("nothing")
    if any(not re.fullmatch(r"[\w.+-]+",f["name"]) or not f["url"].startswith("https://github.com/") or not re.fullmatch(r"sha256:[a-f0-9]{64}",f["digest"]) for f in files):raise engines.Refused("checksum")
    token=hashlib.sha256(json.dumps([source,slug,version,files],sort_keys=True).encode()).hexdigest()
    return dict(engine=item["id"],slug=slug,version=version,backend=a["backend"],asset=a["id"],files=files,source=source,status=item["status"],licence=item["licence"],
                token=token,mb=round(sum(f["size"] for f in files)/10**6,1),build=item["id"]+"@"+version+"/"+a["id"])

def install(slug,repo,token,model,say,stop):
    import engines,probe,history
    want=offer(slug,repo)
    if want["token"]!=token:raise engines.Refused("checksum")
    root=engines.place(want["mb"]);folder=root/("build-"+token[:24]);load=root/("fetch-"+token[:24])
    if shutil.disk_usage(root.anchor).free/1e6<want["mb"]*4+2000:raise engines.Refused("no_room")
    if folder.exists() and not (folder/engines.MARK).is_file():raise engines.Refused("start")
    for p in (load,folder):
        p.mkdir(parents=True,exist_ok=True);(p/engines.MARK).write_text(slug,encoding="utf-8")
    total=sum(f["size"] for f in want["files"]);done=0
    for f in want["files"]:
        file=engines.fetch(f,load,done,total,say,stop);done+=f["size"]
        say(event="engine_unpack",name=want["engine"])
        if file.suffix==".zip":engines.unpack(file,folder)
        else:shutil.copy2(file,folder/file.name)
    exe=next(folder.rglob(CATALOGUE[want["engine"]]["server"]["exe"]),None)
    if not exe:raise engines.Refused("start")
    if stop():raise engines.Refused("stopped")
    entry=dict(want,program=str(exe),folder=str(folder));entry.pop("files")
    records=engine.read(STATE);records[want["build"]]=entry;engine.write(STATE,records)
    engines.drop_folder(load)
    return probe.validate(entry,history.facts(model),stop)

def remove(build):
    import engines
    rows=engine.read(STATE);row=rows.pop(build,None)
    if not row:return False
    if any(p.get("layout",{}).get("build")==build for m in engine.read(engine.PROFILES).values() for p in [m.get("profiles",{}).get(m.get("chosen"),{})]):return False
    folder=Path(row["folder"])
    if folder.name!="build-"+row["token"][:24]:return False
    engines.drop_folder(folder)
    if folder.exists():return False
    engine.write(STATE,rows)
    return True

def vulkan13():
    """Require a physical Vulkan 1.3 device for the external server."""
    import ctypes as c
    try:
        vk=c.WinDLL("vulkan-1")
        class Create(c.Structure):
            _fields_=[("type",c.c_uint),("next",c.c_void_p),("flags",c.c_uint),("app",c.c_void_p),("layers",c.c_uint),("names",c.c_void_p),("extensions",c.c_uint),("ext",c.c_void_p)]
        instance=c.c_void_p()
        if vk.vkCreateInstance(c.byref(Create(1)),None,c.byref(instance)):return False
        try:
            n=c.c_uint()
            if vk.vkEnumeratePhysicalDevices(instance,c.byref(n),None):return False
            devices=(c.c_void_p*n.value)()
            if vk.vkEnumeratePhysicalDevices(instance,c.byref(n),devices):return False
            for device in devices:
                props=(c.c_uint*1024)()
                vk.vkGetPhysicalDeviceProperties(c.c_void_p(device),props)
                if props[0]>=(1<<22)+(3<<12) and props[4]!=4:return True
        finally:vk.vkDestroyInstance(instance,None)
    except (OSError,AttributeError):pass
    return False
