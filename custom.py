# User-facing text must use translation keys only, including English. Edit language resources first.
"""Engines that Yak does not know. The person describes one in custom-engines.json, and Yak starts it, reads its options from its own help, and measures it like every other engine.

{"my_engine": {"program": "D:/engines/my/server.exe",
               "args": ["--model", "{model}", "--port", "{port}", "--ctx-size", "{context}"],
               "ready": "/health", "refuses": ["unknown model architecture"], "backend": "cuda",
               "eyes_args": ["--mmproj", "{eyes}"],
               "settings": {"batch": {"flag": "--batch-size", "values": [512, 1024, 2048]}}}}

Only args with {model} and {port} are needed beside the program. eyes_args are added for a model that sees; without them only text is measured. Without settings, those that its help names are used."""
import os,re,urllib.error,urllib.request
from pathlib import Path
import engine
FILE=engine.HOME/"custom-engines.json"
COMMON=("batch","threads","threads_batch","flash","pack","prio") # Settings that mean the same in every engine that has them.

def rows():
    """The usable descriptions, by the name of the engine."""
    import catalogue
    out={}
    for name,row in (engine.read(FILE) or {}).items():
        if not re.fullmatch(r"[a-z0-9_]{2,24}",str(name)) or name in catalogue.CATALOGUE or name=="base" or not isinstance(row,dict):continue
        args=row.get("args");text=" ".join(map(str,args)) if isinstance(args,list) else ""
        if "{model}" in text and "{port}" in text and Path(str(row.get("program",""))).is_file():out[name]=row
    return out
def known(kind):return bool(kind) and kind in rows()
def build(kind):
    import history
    row=rows()[kind];return f"{kind}@local-{history.identify(row['program']).split('-')[-1][:12]}/{backend(row)}"
def backend(row):return re.sub(r"[^a-z0-9]","",str(row.get("backend") or "auto").lower()) or "auto"

def flags(kind):
    """The options of the program from its own help."""
    import probe,subprocess
    try:return probe.flag_map((Path(rows()[kind]["program"]),dict(os.environ),[]))
    except (KeyError,OSError,ValueError,subprocess.SubprocessError):return {}
def options(kind):
    """setting -> (flag, values): those of the description, else the common ones that its help names."""
    import probe,psutil
    told=rows().get(kind,{}).get("settings")
    if isinstance(told,dict):return {k:(str(v["flag"]),list(v["values"])) for k,v in told.items() if isinstance(v,dict) and str(v.get("flag","")).startswith("-") and isinstance(v.get("values"),list)}
    out={}
    for item in probe.space(flags(kind)):
        if item["setting"] in COMMON and item["search"] and item["type"]!="flag":out[item["setting"]]=(item["flag"],[v for v in item["search"] if not item["setting"].startswith("threads") or v<=(psutil.cpu_count() or 1)])
    return out
def settings(kind):return {"C":{k:v for k,(_,v) in options(kind).items()}}

class Described(engine.Server):
    plain=False
    def command(self,record):
        row=rows().get(self.layout["engine"])
        if not row:raise RuntimeError("no engine")
        put={"model":self.about["file"],"port":str(self.port),"context":str(int(self.layout.get("context",16384))),"name":self.about["model"],"eyes":self.about.get("eyes") or ""}
        eyes=row.get("eyes_args");eyes=eyes if isinstance(eyes,list) and self.about.get("eyes") else [];self.sees=bool(eyes)
        out=[row["program"]]+[re.sub(r"\{(\w+)\}",lambda m:put.get(m[1],m[0]),str(a)) for a in [*row["args"],*eyes]]
        for k,(flag,values) in options(self.layout["engine"]).items():
            if self.layout.get(k) in values and k in self.layout:out+=[flag,str(self.layout[k])]
        self.row=row;self.model=self.about["model"]
        return out,dict(os.environ,**{str(k):str(v) for k,v in (row.get("env") or {}).items()})
    def up(self):
        path=str(self.row.get("ready") or "/v1/models")
        with urllib.request.build_opener(urllib.request.ProxyHandler({})).open(f"http://127.0.0.1:{self.port}{path if path.startswith('/') else '/'+path}",timeout=3):pass # Any good answer counts, also one that is no JSON.
        try:self.model=(engine.web(f"http://127.0.0.1:{self.port}/v1/models",timeout=3).get("data") or [{}])[0].get("id") or self.model
        except (OSError,ValueError):pass
        return True
    def refused(self):
        """True when the program itself says that it cannot open this model."""
        try:text=self.log.read_text(encoding="utf-8",errors="replace").lower()
        except OSError:return False
        return any(str(p).lower() in text for p in self.row.get("refuses") or ())
    def chat(self,messages,most=160,limit=120,**more):
        import engines
        body=dict(model=self.model,messages=messages,temperature=0,max_tokens=most,**more);quiet=dict(chat_template_kwargs=dict(enable_thinking=bool(self.layout.get("think"))))
        if self.plain:return engines.spoken(self.port,self.layout["engine"],body,limit)
        try:return engines.spoken(self.port,self.layout["engine"],dict(quiet,**body),limit)
        except urllib.error.HTTPError as exc:
            if exc.code not in (400,422):raise
            out=engines.spoken(self.port,self.layout["engine"],body,limit);self.plain=True;return out # It does not know this wish, so it is not asked again.
    def places(self):return {}
