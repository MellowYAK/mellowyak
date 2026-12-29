# User-facing text must use translation keys only, including English. Edit language resources first.
"""Provider-specific server lifetimes and settings."""
import os,shutil,json,urllib.request
from pathlib import Path
import custom,engine,engines,probe

def ollama():
    known=engine.read(engine.SERVICE)
    path=Path(known.get("program") or shutil.which("ollama") or Path(os.environ["LOCALAPPDATA"])/"Programs"/"Ollama"/"ollama.exe")
    return path,known.get("models") or os.environ.get("OLLAMA_MODELS") or str(Path.home()/".ollama"/"models")

def libraries():
    folder=ollama()[0].parent/"lib"/"ollama"
    return [p.name for p in folder.glob("*") if p.is_dir()]

class PrivateOllama(engine.Server):
    def command(self,record):
        exe,folder=ollama()
        self.url=f"http://127.0.0.1:{self.port}"
        env=dict(os.environ,OLLAMA_HOST=self.url,OLLAMA_MODELS=folder)
        for key,name in (("flash","FLASH_ATTENTION"),("pack","KV_CACHE_TYPE"),("library","LLM_LIBRARY"),("spread","SCHED_SPREAD")):
            if key in self.layout:env["OLLAMA_"+name]=str(self.layout[key])
        return [str(exe),"serve"],env
    def up(self):return bool(engine.web(self.url+"/api/version",timeout=2).get("version"))

class Mistral(engine.Server):
    def command(self,record):
        exe,env,_=engine.for_layout(self.layout)
        cmd=[str(exe),"serve","-f",self.about["file"],"--port",str(self.port)]
        flags=probe.parse(probe.read_tool(exe,env,["serve","--help"]))[0]
        if "--no-paged-attn" in flags:cmd.append("--no-paged-attn")
        for key,values in settings("mistral",self.layout,flags)["C"].items():
            if self.layout.get(key) in values:cmd.extend([key,str(self.layout[key])])
        if "--host" in flags:cmd+=["--host","127.0.0.1"]
        if "--num-device-layers" in flags and self.layout.get("layers"):cmd+=["--num-device-layers",str(self.layout["layers"])]
        return cmd,env
    def up(self):
        rows=engine.web(f"http://127.0.0.1:{self.port}/v1/models",timeout=3).get("data",[])
        if rows:self.model=rows[0]["id"]
        return bool(rows)
    def chat(self,messages,most=160,limit=120,**more):
        return engines.spoken(self.port,"mistral",dict(model=self.model,messages=messages,temperature=0,max_tokens=most,**more),limit)

class External:
    port=8484
    seconds=0
    def __init__(self,about,layout,*args):
        self.about=about
        self.layout=layout
        import catalogue
        self.token=catalogue.SESSION_KEY
        if not self.token:raise ValueError("LocalMaxxer API key")
        req=urllib.request.Request("http://127.0.0.1:8484/v1/models",headers={"Authorization":"Bearer "+self.token})
        with urllib.request.build_opener(urllib.request.ProxyHandler({})).open(req,timeout=5) as reply:
            models=json.load(reply)["data"]
        self.model=next((m["id"] for m in models if m["id"] in (about["model"],Path(about["file"]).name)),None)
        if not self.model:raise ValueError("LocalMaxxer /v1/models: "+about["model"])
        self.ready=True
    def chat(self,messages,most=160,limit=120,**more):
        return engines.spoken(self.port,"localmaxxer",dict(model=self.model,messages=messages,temperature=0,max_tokens=most,**more),limit,self.token)
    def places(self):return {}
    def close(self):pass
    def alive(self):return True

class OwnFormat:
    """An engine with its own model files that the person already runs locally. Yak only measures it and never stops it."""
    seconds=0
    def __init__(self,about,layout,*args):
        import catalogue
        self.about=about;self.layout=layout;self.kind=layout["engine"]
        url=catalogue.local_endpoint(self.kind)
        if not url:raise ValueError(self.kind+" endpoint")
        self.port=int(url.rsplit(":",1)[1])
        with urllib.request.build_opener(urllib.request.ProxyHandler({})).open(url+"/v1/models",timeout=5) as reply:models=json.load(reply)["data"]
        stem=Path(about["file"]).stem.lower().replace("-","").replace("_","")
        self.model=next((m["id"] for m in models if stem[:12] in m["id"].lower().replace("-","").replace("_","")),models[0]["id"] if len(models)==1 else None)
        if not self.model:raise ValueError(self.kind+" /v1/models")
        self.ready=True
    def chat(self,messages,most=160,limit=120,**more):
        return engines.spoken(self.port,self.kind,dict(model=self.model,messages=messages,temperature=0,max_tokens=most,**more),limit)
    def places(self):return {}
    def close(self):pass
    def alive(self):return True

def start(about,layout,limit,stop,record,on_wait=None):
    kind=layout["engine"]
    if custom.known(kind):return custom.Described(about,layout,limit,stop,record)
    cls={"mistral":Mistral,"localmaxxer":External,"foundry":OwnFormat,"openvino":OwnFormat,"tabby":OwnFormat,"vllm":OwnFormat}.get(kind) or engines.SERVERS[kind]
    if kind=="strata":return cls(about,layout,limit,stop,record,on_wait)
    return cls(about,layout,limit,stop,record)

def settings(kind,seed,flags=None):
    if custom.known(kind):return custom.settings(kind)
    if kind=="ollama":
        return {"C":{"batch":[128,256,512,1024,2048],"threads":list(range(1,(os.cpu_count() or 1)+1)),"num_gpu":[0,8,16,32,999]},
                "M":{"flash":["1","0"],"pack":["f16","q8_0","q4_0"],"spread":["1","0"],**({"library":libraries()} if libraries() else {})}}
    if kind=="lmstudio":return {"C":{"batch":[128,256,512,1024]},"M":{"flash":["on","off"],"talk":["memory","device"]}}
    if kind=="strata":
        return {"C":{"batch":[256,512,1024,2048],"adapt_every":[4,8,16],"adapt_swaps":[1,2,4],"adapt_decay":[.8,.95]},
                "M":{"kv":["int8","q4_0","k8v4"],"kv_streaming":[True],"reserve":[512,1024,2048],"resident":[1,2,4,8],"dense":[True],"prefetch":[1],"pin_gib":[1,2]}}
    if kind=="mistral":
        if flags is None:
            exe,env,_=engine.for_layout(seed)
            flags=probe.parse(probe.read_tool(exe,env,["serve","--help"]))[0]
        return {"C":{key:values for key,values in (("--prompt-chunk-size",[128,256,512,1024]),("--max-seqs",[1,2]),("--num-threads",[1,2,4,8])) if key in flags}}
    if kind=="kobold":
        if flags is None:flags=probe.flag_map(engine.for_layout(seed))
        return {"C":{key:values for key,flag,values in [
            ("batch","--blasbatchsize",[128,256,512,1024]),("flash","--flashattention",["on"]),("pack","--quantkv",["q8_0","q4_0"]),
            ("lock","--usemlock",[True]),("mmap","--usemmap",[True]),("threads","--threads",list(range(1,(os.cpu_count() or 1)+1))),
            ("threads_batch","--blasthreads",[2,4,8]),("mtp","--usemtp",[True]),("draft_amount","--draftamount",[1,2,4,8]),("use_draft","--draftmodel",[True]),("draft_layers","--draftgpulayers",[0,999]),("smart_cache","--smartcache",[True]),("cuda_mode","--usecuda",["mmq","rowsplit"])] if flag in flags}}
    return {}
