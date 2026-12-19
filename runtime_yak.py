# User-facing text must use translation keys only, including English. Edit language resources first.
"""Local adapters. No proxies, redirects, external URLs or persisted window captures."""
import base64
import io
import json
import os
from pathlib import Path
import sqlite3
import time
import urllib.request
import uuid

class LocalOnly(urllib.request.HTTPRedirectHandler):
    def redirect_request(self, *args):
        return None

strings = {}

def tr(key,*args):
    value=strings[key]
    return value.format(*args) if args else value

http = urllib.request.build_opener(urllib.request.ProxyHandler({}), LocalOnly())

def request(port, route, data=None, session=None, timeout=65):
    if not 1 <= int(port) <= 65535:
        raise ValueError("port")
    headers = {"Content-Type":"application/json","Accept":"application/json, text/event-stream"}
    if session:
        headers["Mcp-Session-Id"] = session
        headers["MCP-Protocol-Version"] = "2025-06-18"
    req = urllib.request.Request(f"http://127.0.0.1:{int(port)}{route}",
                                 None if data is None else json.dumps(data).encode(), headers)
    with http.open(req, timeout=timeout) as res:
        sid = res.headers.get("Mcp-Session-Id",session)
        if res.status == 202:
            return {}, sid
        if res.headers.get_content_type()=="text/event-stream":
            for _ in range(100):
                line=res.readline(1048576)
                if not line:
                    break
                if line.startswith(b"data:"):
                    obj=json.loads(line[5:])
                    if obj.get("id")==data.get("id"):
                        return obj,sid
            raise ValueError("MCP response")
        return json.loads(res.read(4194304)),sid

def db():
    root=Path(os.environ["LOCALAPPDATA"])/"HeyYak"
    if not root.is_absolute() or root.resolve()!=root:
        raise ValueError("AppData")
    root.mkdir(parents=True,exist_ok=True)
    c=sqlite3.connect(root/"memory.sqlite3",timeout=3)
    c.executescript("""PRAGMA secure_delete=ON;
    CREATE TABLE IF NOT EXISTS previous(model TEXT PRIMARY KEY,options TEXT);
    CREATE TABLE IF NOT EXISTS bench(model TEXT,stamp INTEGER,options TEXT,quality INTEGER,rate REAL,latency REAL,PRIMARY KEY(model,options));
    CREATE TABLE IF NOT EXISTS optimized(model TEXT PRIMARY KEY, options TEXT);
    CREATE TABLE IF NOT EXISTS trials(k TEXT PRIMARY KEY, data TEXT);
    CREATE TABLE IF NOT EXISTS turns(id INTEGER PRIMARY KEY, goal TEXT, answer TEXT);
    CREATE TABLE IF NOT EXISTS effects(id TEXT PRIMARY KEY, stamp INTEGER, action TEXT, status TEXT);
    CREATE TABLE IF NOT EXISTS patterns(scope TEXT,goal TEXT,steps TEXT,uses INTEGER,PRIMARY KEY(scope,goal));
    CREATE TABLE IF NOT EXISTS routines(goal TEXT PRIMARY KEY, steps TEXT, uses INTEGER);
    CREATE TABLE IF NOT EXISTS samples(model TEXT, threads INTEGER, iteration INTEGER, elapsed REAL, PRIMARY KEY(model,threads,iteration));
    CREATE TABLE IF NOT EXISTS profiles(model TEXT PRIMARY KEY, threads INTEGER, elapsed REAL);""")
    with c:
        c.execute("BEGIN IMMEDIATE")
        columns={row[1] for row in c.execute("PRAGMA table_info(effects)")}
        if "scope" not in {row[1] for row in c.execute("PRAGMA table_info(turns)")}:
            c.execute("ALTER TABLE turns ADD COLUMN scope TEXT DEFAULT 'legacy'")
        for field,kind in (("task","TEXT"),("step","INTEGER")):
            if field not in columns:
                c.execute(f"ALTER TABLE effects ADD COLUMN {field} {kind}")
    return c

task_id=uuid.uuid4().hex

def log_effect(key,action,status):
    with db() as c:
        c.execute("BEGIN IMMEDIATE")
        if status=="unknown":
            if c.execute("SELECT 1 FROM effects WHERE status='unknown'").fetchone():
                raise RuntimeError()
            step=c.execute("SELECT COALESCE(MAX(step),0)+1 FROM effects WHERE task=?",(task_id,)).fetchone()[0]
            c.execute("INSERT INTO effects(id,stamp,action,status,task,step) VALUES(?,?,?,?,?,?)",
                      (key,int(time.time()),action,status,task_id,step))
        else:
            c.execute("UPDATE effects SET status=? WHERE id=? AND task=? AND status='unknown'",(status,key,task_id))
        c.execute("DELETE FROM effects WHERE status!='unknown' AND rowid NOT IN (SELECT rowid FROM effects ORDER BY rowid DESC LIMIT 100)")

scope='legacy'

def remember(goal,answer,history):
    with db() as c:
        if history:
            pattern=json.dumps([(step["action"],step["role"]) for step in history])
            c.execute("INSERT INTO patterns VALUES(?,?,?,1) ON CONFLICT(scope,goal) DO UPDATE SET uses=uses+1,steps=excluded.steps",(scope,goal,pattern))
            c.execute("DELETE FROM patterns WHERE rowid NOT IN (SELECT rowid FROM patterns ORDER BY uses DESC,rowid DESC LIMIT 50)")
        c.execute("INSERT INTO turns(goal,answer,scope) VALUES(?,?,?)",(goal,answer,scope))
        c.execute("DELETE FROM turns WHERE id NOT IN (SELECT id FROM turns ORDER BY id DESC LIMIT 100)")

def suggested(goal):
    words=set(goal.casefold().split())
    with db() as c:
        patterns=c.execute("SELECT goal,steps FROM patterns WHERE scope=? ORDER BY uses DESC",(scope,)).fetchall()
    score,steps=max(((len(words & set(g.casefold().split()))/max(1,len(words | set(g.casefold().split()))),s) for g,s in patterns),default=(0,"[]"))
    return json.loads(steps) if score>=0.6 else []

def recall_chat(question):
    # Rank earlier examples by inverse frequency and shared context within this scope.
    import math,re
    from collections import Counter
    rows=recent(60)
    if len(rows)<=3:
        return rows
    def terms(text):
        return set(re.findall(r"\w{3,}",text.casefold())) 
    bags=[terms(a+" "+b[:600]) for a,b in rows]
    query=terms(question)
    counts=Counter(t for bag in bags for t in bag)
    def weight(t):
        return math.log((len(rows)+1)/(counts[t]+1))
    related=Counter()
    for bag in bags:
        if query & bag:
            related.update(bag-query)
    context={t for t,n in related.items() if n>=2 and counts[t]<=len(rows)/2}
    def score(i):
        bag=bags[i]
        return (sum(weight(t) for t in bag&query)+.15*sum(weight(t) for t in bag&context))/math.sqrt(1+len(bag))
    best=max(range(len(rows)-2),key=score)
    return [rows[best] if score(best)>0 else rows[-3]]+rows[-2:]


def recent(n=3):
    with db() as c:
        return list(reversed(c.execute("SELECT goal,answer FROM turns WHERE scope=? ORDER BY id DESC LIMIT ?",(scope,n)).fetchall()))

def chat(req,messages,threads=None):
    if req.get("provider"):
        return cloud(req,messages)
    model=req["model"]
    if req.get("llama"):
        data=dict(model=model,messages=messages,temperature=0,max_tokens=750,
                  response_format={"type":"json_object"})
        with db() as c:
            row=c.execute("SELECT options FROM optimized WHERE model=?",("llama:"+model,)).fetchone()
        if row:
            data["cache_prompt"]=bool(json.loads(row[0])["cache_prompt"])
        return request(8080,"/v1/chat/completions",data)[0]["choices"][0]["message"]["content"]
    if threads is None:
        with db() as c:
            row=c.execute("SELECT threads FROM profiles WHERE model=?",(model,)).fetchone()
            threads=row[0] if row else None
    opts={"temperature":0,"num_predict":750}
    if threads:
        opts["num_thread"]=threads
    with db() as c:
        optimized=c.execute("SELECT options FROM optimized WHERE model=?",(model,)).fetchone()
        if optimized:
            opts.pop("num_thread",None)
            opts.update(json.loads(optimized[0]))
    return request(11434,"/api/chat",dict(model=model,messages=messages,stream=False,
                    format="json",options=opts))[0]["message"]["content"]

def screenshot(hwnd):
    from PIL import ImageGrab
    # PrintWindow for the selected HWND only. Never fall back to desktop capture.
    im=ImageGrab.grab(window=hwnd)
    im.thumbnail((1280,900))
    buf=io.BytesIO()
    im.convert("RGB").save(buf,"JPEG",quality=78)
    return base64.b64encode(buf.getvalue()).decode()

def mcp(req,method,params,emit,read):
    port=int(req['port'])
    def rpc(method,params,sid=None):
        payload=dict(jsonrpc="2.0",method=method,params=params)
        if not method.startswith("notifications/"):
            payload["id"]=uuid.uuid4().hex
        reply,sid=request(port,"/mcp",payload,sid,20)
        if "id" in payload and (reply.get("id")!=payload["id"] or "error" in reply):
            raise ValueError("MCP")
        return reply.get("result",{}),sid
    init,sid=rpc("initialize",dict(protocolVersion="2025-06-18",capabilities={},
                     clientInfo={"name":"HeyYak","version":"0.1.0-alpha.28"}))
    if init.get("protocolVersion")!="2025-06-18":
        raise ValueError("MCP version")
    rpc("notifications/initialized",{},sid)
    available={}
    cursor=None
    visited=set()
    for _ in range(8):
        tools,_=rpc("tools/list",{"cursor":cursor} if cursor else {},sid)
        for item in tools["tools"]:
            name=item["name"]
            if not isinstance(name,str) or not name.isprintable() or name in available:
                raise ValueError("Tool name")
            available[name]=item.get("inputSchema",{})
        cursor=tools.get("nextCursor")
        if not cursor:
            break
        if cursor in visited:
            raise ValueError("Cursor")
        visited.add(cursor)
    names=list(available)
    if method=="list":
        return "\n\n".join(name+"\n"+json.dumps(schema,ensure_ascii=False)[:1200] for name,schema in available.items())[:30000] or tr("tools.none")
    if req["readOnly"] or params["name"] not in names or not isinstance(params["arguments"],dict):
        raise ValueError("Tool unavailable")
    detail=json.dumps(params,ensure_ascii=True,sort_keys=True)
    token=uuid.uuid4().hex
    emit("confirm",f"127.0.0.1:{port}/mcp · "+tr("tools.call")+"\n"+detail,token)
    if read()!={"approve":token}:
        raise ValueError("Approval")
    log_effect(token,"MCP","unknown")
    emit("dispatch",tr("action.MCP"))
    result,_=rpc("tools/call",params,sid)
    log_effect(token,"MCP","server error" if result.get("isError") else "server replied")
    emit("receipt","MCP")
    return json.dumps(result,ensure_ascii=False)[:5000]

def utility(req,emit,read):
    mode=req["mode"]
    if mode=="ready":
        return readiness(req)
    if mode=="review":
        return review_next(emit,read)
    if mode=="models":
        if req["llama"]:
            return "\n".join(m["id"] for m in request(8080,"/v1/models")[0]["data"])
        return "\n".join(m["name"] for m in request(11434,"/api/tags")[0]["models"])
    if mode=="tune":
        if req["llama"]:
            return tune_llama(req,emit)
        return tune(req,emit)
    if mode in ("rollback","results"):
        model=("llama:" if req["llama"] else "")+req["model"]
        with db() as c:
            if mode=="rollback":
                c.execute("BEGIN IMMEDIATE")
                row=c.execute("SELECT options FROM previous WHERE model=?",(model,)).fetchone()
                if not row:
                    return tr("lab.none")
                activate(c,model,row[0])
                return tr("lab.restored")
            active=c.execute("SELECT options FROM optimized WHERE model=?",(model,)).fetchone()
            lines=[tr("lab.current",describe_profile(active[0] if active else None))]
            for stamp,options,quality,rate,latency in c.execute("SELECT stamp,options,quality,rate,latency FROM bench WHERE model=? ORDER BY stamp DESC,rate DESC LIMIT 18",(model,)):
                lines.append(tr("lab.row",time.strftime("%Y-%m-%d %H:%M",time.localtime(stamp)),describe_profile(options),quality,format(rate,".1f"),format(latency,".2f")))
            return "\n".join(lines)
    if mode=="reset":
        with db() as c:
            c.execute("BEGIN IMMEDIATE")
            if req["llama"]:
                activate(c,"llama:"+req["model"],None)
                return tr("tune.default")
            c.execute("DELETE FROM samples WHERE model=?",(req["model"],))
            activate(c,req["model"],None)
            c.execute("DELETE FROM trials WHERE instr(k,?)=1",(json.dumps([req["model"]])[:-1]+",",))
            c.execute("DELETE FROM profiles WHERE model=?",(req["model"],))
        return tr("tune.default")
    if mode=="reuse":
        with db() as c:
            return json.dumps([g for g, in c.execute("SELECT goal FROM (SELECT goal,uses FROM patterns UNION ALL SELECT goal,uses FROM routines) GROUP BY goal ORDER BY MAX(uses) DESC LIMIT 50")],ensure_ascii=False)
    if mode=="forget":
        with db() as c:
            count=c.execute("DELETE FROM turns WHERE goal=?",(req["goal"],)).rowcount
            count+=c.execute("DELETE FROM routines WHERE goal=?",(req["goal"],)).rowcount
            count+=c.execute("DELETE FROM patterns WHERE goal=?",(req["goal"],)).rowcount
        return tr("memory.removed",count)
    if mode=="stepHistory":
        with db() as c:
            rows=c.execute("SELECT id,stamp,action,task,step,status FROM effects WHERE task=? ORDER BY step",
                           (uuid.UUID(req["checkpoint"]).hex,)).fetchall()
        return "\n".join(describe(row[:5])+" · "+tr("effect."+row[5].replace(" ","_")) for row in rows) or tr("plan.empty")
    if mode in ("archive","revise","eraseTurn"):
        with db() as c:
            if mode!="archive":
                c.execute("DELETE FROM patterns WHERE goal=? AND scope IN (SELECT scope FROM turns WHERE id=? AND goal=? AND answer=?)",
                          (req["oldGoal"],req["rowId"],req["oldGoal"],req["oldReply"]))
            if mode=="eraseTurn":
                c.execute("DELETE FROM turns WHERE id=? AND goal=? AND answer=?",(req["rowId"],req["oldGoal"],req["oldReply"]))
            if mode=="revise":
                c.execute("UPDATE turns SET goal=?,answer=? WHERE id=? AND goal=? AND answer=?",
                          (req["newGoal"],req["newReply"],req["rowId"],req["oldGoal"],req["oldReply"]))
            if mode!="archive" and c.execute("SELECT changes()").fetchone()[0]!=1:
                raise ValueError()
            return json.dumps([dict(id=i,goal=g,reply=a) for i,g,a in c.execute(
                "SELECT id,goal,answer FROM turns ORDER BY id DESC LIMIT 100")],ensure_ascii=False)
    if mode=="history":
        with db() as c:
            turns=c.execute("SELECT goal,answer FROM turns ORDER BY id DESC LIMIT 20").fetchall()
            events=c.execute("SELECT id,stamp,action,task,step,status FROM effects ORDER BY rowid DESC LIMIT 20").fetchall()
        return "\n".join(describe(row[:5])+" · "+tr("effect."+row[5].replace(" ","_")) for row in events)+"\n"+"\n\n".join(a+"\n"+b for a,b in turns)
    if mode=="clear":
        with db() as c:
            c.executescript("DELETE FROM turns; DELETE FROM effects WHERE status!='unknown'; DELETE FROM routines; DELETE FROM patterns;")
        return tr("history.clear")
    if mode=="tools":
        return mcp(req,"list",{},emit,read)
    if mode=="call":
        obj=json.loads(req["goal"])
        return mcp(req,"call",dict(name=obj["name"],arguments=obj.get("arguments",{})),emit,read)
    raise ValueError("mode")

def catalog(req):
    from urllib.parse import urlencode
    provider=req["provider"]
    endpoint={1:"https://api.openai.com/v1/models",
              2:"https://api.anthropic.com/v1/models",
              3:"https://openrouter.ai/api/v1/models",
              4:"https://generativelanguage.googleapis.com/v1beta/models",
              5:"https://api.deepseek.com/models"}[provider]
    key=req["apiKey"].strip()
    if provider!=3 and (not key or not key.isascii() or not key.isprintable()):
        raise ValueError()
    if provider==3:
        headers={"Accept":"application/json"}
    elif provider==2:
        headers={"x-api-key":key,"anthropic-version":"2023-06-01"}
    elif provider==4:
        headers={"x-goog-api-key":key}
    else:
        headers={"Authorization":"Bearer "+key}
    names=set()
    seen=set()
    params={2:{"limit":100},4:{"pageSize":1000}}.get(provider,{})
    for _ in range(10):
        url=endpoint+("?"+urlencode(params) if params else "")
        with http.open(urllib.request.Request(url,headers=headers),timeout=25) as response:
            data=json.loads(response.read(16777216))
        for row in data.get("models" if provider==4 else "data",[]):
            if provider==4:
                if "generateContent" not in row.get("supportedGenerationMethods",[]):
                    continue
                name=row.get("name","").removeprefix("models/")
            else:
                name=row.get("id")
            if isinstance(name,str) and name.isprintable() and 0<len(name)<256:
                names.add(name)
        if provider==2 and data.get("has_more"):
            field,token="after_id",data.get("last_id")
        elif provider==4:
            field,token="pageToken",data.get("nextPageToken")
        else:
            break
        if not token or token in seen:
            break
        seen.add(token)
        params[field]=token
    preferred={1:("gpt-",),2:("claude-",),3:("openai/","anthropic/","deepseek/"),4:("gemini-",),5:("deepseek-",)}[provider]
    if provider==3:
        names.discard("openrouter/auto")
    ordered=sorted(names,key=lambda n:(not n.startswith(preferred),n.casefold()))
    if provider==3:
        ordered.insert(0,"openrouter/auto")
    return json.dumps(ordered)


def stream_reply(response,provider,emit):
    # Never repeat a paid request after receiving a partial response.
    parts=[]
    usage={}
    done=False
    total=0
    last=0
    for raw in response:
        total+=len(raw)
        if total>4194304:
            raise ValueError()
        if not raw.startswith(b"data:"):
            continue
        data=raw[5:].strip()
        if data==b"[DONE]":
            done=True
            break
        if not data:
            continue
        event=json.loads(data)
        if "error" in event:
            raise ValueError()
        usage.update(event.get("message",{}).get("usage") or {})
        usage.update(event.get("usage") or {})
        if provider==2:
            if event.get("type")=="message_stop":
                done=True
                break
            delta=event.get("delta",{}).get("text")
        else:
            choices=event.get("choices") or []
            delta=choices[0].get("delta",{}).get("content") if choices else None
        if isinstance(delta,str) and delta:
            parts.append(delta)
            if time.monotonic()-last>.075:
                preview="".join(parts)[:16000]
                if not preview.lstrip().startswith("YAK_"):
                    emit("partial",preview)
                last=time.monotonic()
    if not done:
        raise ValueError()
    report_usage(usage,emit)
    return "".join(parts).strip()


def report_usage(u,emit):
    if u:
        emit("usage",tr("chat.usage",u.get("prompt_tokens",u.get("input_tokens","?")),
            u.get("completion_tokens",u.get("output_tokens","?")),u.get("cost",tr("chat.unknown"))))


def cloud(req,messages,emit=None):
    provider=req["provider"]
    endpoint={1:"https://api.openai.com/v1/chat/completions",
              2:"https://api.anthropic.com/v1/messages",
              3:"https://openrouter.ai/api/v1/chat/completions",
              4:"https://generativelanguage.googleapis.com/v1beta/openai/chat/completions",
              5:"https://api.deepseek.com/chat/completions"}[provider]
    key=req["apiKey"].strip()
    if not key or not key.isascii() or not key.isprintable():
        raise ValueError()
    headers={"Content-Type":"application/json"}
    body={"model":req["model"],"messages":messages,"stream":False}
    if provider==2:
        headers.update({"x-api-key":key,"anthropic-version":"2023-06-01"})
        body.update(system=messages[0]["content"],max_tokens=1024,messages=messages[1:])
        for msg in body["messages"]:
            if isinstance(msg["content"],list):
                for i,part in enumerate(msg["content"]):
                    if part["type"]=="image_url":
                        msg["content"][i]={"type":"image","source":{"type":"base64","media_type":"image/jpeg","data":part["image_url"]["url"].split(",",1)[1]}}
    else:
        headers["Authorization"]="Bearer "+key
        body["response_format"]={"type":"json_object"}
    if provider==5 and req.get("mode")=="chat":
        body.pop("response_format",None)
    if req.get("mode")=="probe":
        body.pop("response_format",None)
        body["max_completion_tokens" if provider==1 else "max_tokens"]=128
        if provider==5:
            body["thinking"]={"type":"disabled"}
    if emit:
        body.pop("response_format",None)
        body["stream"]=True
        if provider in (1,3):
            body["stream_options"]={"include_usage":True}
    post=urllib.request.Request(endpoint,json.dumps(body).encode(),headers)
    with http.open(post,timeout=20 if req.get("mode")=="probe" else 65) as response:
        if emit and response.headers.get_content_type()!="application/json":
            return stream_reply(response,provider,emit)
        obj=json.loads(response.read(4194304))
    if emit:
        report_usage(obj.get("usage"),emit)
    if provider==2:
        result=next(p["text"] for p in obj["content"] if p["type"]=="text")
    else:
        result=obj["choices"][0]["message"]["content"]
    if emit or (provider==5 and req.get("mode")=="chat"):
        return result.strip()
    return result.strip().removeprefix("```json").removesuffix("```").strip()

def tune(req,emit):
    import statistics
    cpu=os.cpu_count() or 1
    mode=int(req.get("profile",0))
    model=req["model"]
    size=int(req.get("context",4096))
    if not 512<=size<=131072:
        raise ValueError()
    approx=min(size,4096)
    if mode==3:
        approx=size
    if mode==4:
        approx=min(size,2048)
    half=max(1,cpu//2)
    candidates=[{},dict(num_thread=half,num_batch=128,num_ctx=approx),
                dict(num_thread=cpu,num_batch=512,num_ctx=approx),
                dict(num_thread=max(1,cpu//4),num_batch=64,num_ctx=min(size,2048))]
    cards,layers=gpu_info(model)
    if cards and 0<layers<=512 and mode!=4:
        for count in sorted({max(1,layers//2),layers}):
            candidates.append(dict(num_thread=half,num_batch=256,num_ctx=approx,num_gpu=count))
    tests=[("six times seven",42),("sum of integers from 1 through 20",210),("17 squared minus 3",286)]
    def trial(options,q):
        body=dict(model=model,stream=False,format="json",options=dict(options,temperature=0,num_predict=128),
                  messages=[dict(role="user",content='Return only JSON with one numeric field named result. Calculate '+q)])
        return request(11434,"/api/chat",body)[0]
    signature=json.dumps([model,cpu,mode,size,"v3",cards,layers])
    scores=[]
    baseline=0
    with db() as c:
        c.execute("CREATE TABLE IF NOT EXISTS trials(k TEXT PRIMARY KEY, data TEXT)")
        c.execute("CREATE TABLE IF NOT EXISTS optimized(model TEXT PRIMARY KEY, options TEXT)")
    for index,options in enumerate(candidates):
        emit("step",tr("lab.candidate",index+1,len(candidates),describe_profile(json.dumps(options))))
        key=signature+str(index)
        with db() as c:
            old=c.execute("SELECT data FROM trials WHERE k=?",(key,)).fetchone()
        samples=json.loads(old[0]) if old else []
        if len(samples)<3:
            emit("step",tr("tune.progress",options.get("num_thread",tr("tune.default")),0))
            try:
                trial(options,"one plus one")
            except (OSError,ValueError):
                continue
        for i in range(len(samples),3):
            emit("step",tr("tune.progress",options.get("num_thread",tr("tune.default")),i+1))
            try:
                start=time.monotonic()
                result=trial(options,tests[i][0])
                valid=json.loads(result["message"]["content"]).get("result")==tests[i][1]
                rate=result["eval_count"]*1e9/result["eval_duration"]
                samples.append([bool(valid),rate,time.monotonic()-start])
            except (OSError,ValueError,KeyError,ZeroDivisionError,AttributeError,TypeError):
                samples.append([False,0,0])
            with db() as c:
                c.execute("INSERT OR REPLACE INTO trials VALUES(?,?)",(key,json.dumps(samples)))
        accuracy=sum(v for v,_,_ in samples)
        speed=statistics.median(r for _,r,_ in samples)
        latency=statistics.median(t for _,_,t in samples)
        with db() as c:
            c.execute("INSERT OR REPLACE INTO bench VALUES(?,?,?,?,?,?)",(model,int(time.time()),json.dumps(options),accuracy,speed,latency))
        if not index:
            baseline=speed
        if accuracy<3 or speed<=0 or (mode==3 and options.get("num_ctx")!=size):
            continue
        threads=options.get("num_thread",cpu)
        rank=[(accuracy,speed/threads**.2),(speed,accuracy),(accuracy,speed),
              (accuracy,speed),(accuracy,-threads,speed)][mode]
        scores.append((rank,index,accuracy,speed))
    with db() as c:
        c.executemany("DELETE FROM trials WHERE k=?",[(signature+str(i),) for i in range(len(candidates))])
        if not scores:
            return tr("tune.failed")
        _,index,accuracy,speed=max(scores)
        winner=candidates[index]
        activate(c,model,json.dumps(winner))
    return describe_profile(json.dumps(winner))+"\n"+tr("tune.summary",model,*(winner.get(k,tr("tune.default")) for k in ("num_thread","num_batch","num_ctx")),
              format(baseline,".1f") if baseline else "—",format(speed,".1f"),accuracy)

def readiness(req):
    import sys
    import subprocess
    import inspect
    lines=[tr("ready.python",sys.version.split()[0],os.cpu_count() or 1)]
    def show(key,ok):
        lines.append(tr(key)+" · "+tr("ready.present" if ok else "ready.missing"))
    try:
        import psutil
        mem=psutil.virtual_memory()
        lines.append(tr("ready.ram",round(mem.available/2**30,1),round(mem.total/2**30,1)))
        import pywinauto
        desktop=True
    except Exception:
        desktop=False
    show("ready.desktop",desktop)
    try:
        from PIL import ImageGrab
        vision="window" in inspect.signature(ImageGrab.grab).parameters
    except Exception:
        vision=False
    show("ready.capture",vision)
    show("ready.stop",req["shortcut"])
    try:
        exe=Path(os.environ["SystemRoot"])/"System32"/"nvidia-smi.exe"
        data=subprocess.run([str(exe),"--query-gpu=name,memory.free,memory.total","--format=csv,noheader,nounits"],
                            creationflags=subprocess.CREATE_NO_WINDOW,timeout=4,capture_output=True,text=True,check=True)
        for line in data.stdout.splitlines():
            name,free,total=line.rsplit(",",2)
            lines.append(tr("ready.gpu",name,free.strip(),total.strip()))
    except Exception:
        lines.append(tr("ready.no_gpu"))
    if req["provider"]:
        lines.append(tr("ready.cloud"))
        show("ready.credentials",bool(req["hasKey"] and req["model"]))
    else:
        try:
            if req["llama"]:
                names=[m["id"] for m in request(8080,"/v1/models",timeout=4)[0]["data"]]
            else:
                names=[m["name"] for m in request(11434,"/api/tags",timeout=4)[0]["models"]]
            lines.append(tr("ready.count",len(names)))
            found=any(req["model"]==name or req["model"]+":latest"==name for name in names)
            show("ready.match",found)
            if not found:
                lines.append(tr("ready.pick"))
        except Exception:
            lines.append(tr("ready.offline",8080 if req["llama"] else 11434))
    with db() as c:
        lines.append(tr("ready.pending",c.execute("SELECT COUNT(*) FROM effects WHERE status='unknown'").fetchone()[0]))
    return "\n".join(lines)

def unresolved():
    with db() as c:
        return c.execute("SELECT id,stamp,action,task,step FROM effects WHERE status='unknown' ORDER BY rowid").fetchall()

def describe(row):
    key,stamp,op,task,step=row
    return tr("review.entry",time.strftime("%Y-%m-%d %H:%M",time.localtime(stamp)),
              (task or key)[:10],step or 1,tr("action."+op))

def review_next(emit,read):
    rows=unresolved()
    if not rows:
        return tr("review.none")
    row=rows[0]
    nonce=uuid.uuid4().hex
    emit("review",describe(row)+"\n"+tr("review.prompt"),nonce)
    answer=read()
    if answer.get("review")!=nonce or answer.get("outcome") not in ("observed","absent"):
        raise ValueError()
    with db() as c:
        changed=c.execute("UPDATE effects SET status=? WHERE id=? AND status='unknown'",
                          (answer["outcome"],row[0])).rowcount
    if not changed:
        raise ValueError()
    return tr("ready.pending",len(unresolved()))

def tune_llama(req,emit):
    """Compare request-level prompt caching without restarting a user-owned server."""
    import statistics
    model=req["model"]
    ids={item["id"] for item in request(8080,"/v1/models",timeout=5)[0]["data"]}
    if model not in ids:
        return tr("tune.failed")
    runs=[]
    for cache in (False,True):
        samples=[]
        for i in range(4):
            emit("step",tr("setup.pass",int(cache)*4+i+1))
            body=dict(model=model,temperature=0,max_tokens=96,stream=False,cache_prompt=cache,
                      response_format={"type":"json_object"},
                      messages=[dict(role="user",content='Return JSON with numeric field result. Multiply 7 by '+str(i+5))])
            start=time.monotonic()
            try:
                reply=request(8080,"/v1/chat/completions",body)[0]
                elapsed=time.monotonic()-start
                if json.loads(reply["choices"][0]["message"]["content"])["result"]!=7*(i+5):
                    break
                if i:
                    samples.append(elapsed)
            except (OSError,KeyError,IndexError,TypeError,ValueError):
                break
        if len(samples)==3:
            runs.append((statistics.median(samples),cache))
    if not runs:
        return tr("tune.failed")
    elapsed,cache=min(runs)
    with db() as c:
        activate(c,"llama:"+model,json.dumps({"cache_prompt":cache}))
    return tr("setup.cache",tr("setup.on" if cache else "setup.off"),format(elapsed,".2f"))

def activate(c,model,new):
    if not c.in_transaction:
        c.execute("BEGIN IMMEDIATE")
    row=c.execute("SELECT options FROM optimized WHERE model=?",(model,)).fetchone()
    old=row[0] if row else None
    if new==old:
        return
    c.execute("INSERT OR REPLACE INTO previous VALUES(?,?)",(model,old))
    if new is None:
        c.execute("DELETE FROM optimized WHERE model=?",(model,))
    else:
        c.execute("INSERT OR REPLACE INTO optimized VALUES(?,?)",(model,new))

def describe_profile(raw):
    opts=json.loads(raw) if raw else {}
    if "cache_prompt" in opts:
        return tr("lab.cache",tr("setup.on" if opts["cache_prompt"] else "setup.off"))
    if not opts:
        return tr("tune.default")
    return tr("lab.options",*(opts.get(k,tr("tune.default")) for k in ("num_thread","num_batch","num_ctx","num_gpu")))

def gpu_info(model):
    import subprocess
    try:
        exe=Path(os.environ["SystemRoot"])/"System32"/"nvidia-smi.exe"
        cards=subprocess.check_output([str(exe),"--query-gpu=name,memory.total","--format=csv,noheader,nounits"],
                   creationflags=subprocess.CREATE_NO_WINDOW,timeout=4,text=True).strip()
        info=request(11434,"/api/show",{"model":model},timeout=8)[0].get("model_info",{})
        layers=int(info.get(str(info.get("general.architecture"))+".block_count",0))
        return cards,layers
    except Exception:
        return "",0
