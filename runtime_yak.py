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
    CREATE TABLE IF NOT EXISTS turns(id INTEGER PRIMARY KEY, goal TEXT, answer TEXT);
    CREATE TABLE IF NOT EXISTS effects(id TEXT PRIMARY KEY, stamp INTEGER, action TEXT, status TEXT);
    CREATE TABLE IF NOT EXISTS routines(goal TEXT PRIMARY KEY, steps TEXT, uses INTEGER);
    CREATE TABLE IF NOT EXISTS samples(model TEXT, threads INTEGER, iteration INTEGER, elapsed REAL, PRIMARY KEY(model,threads,iteration));
    CREATE TABLE IF NOT EXISTS profiles(model TEXT PRIMARY KEY, threads INTEGER, elapsed REAL);""")
    return c

def log_effect(key,action,status):
    with db() as c:
        c.execute("INSERT OR REPLACE INTO effects VALUES(?,?,?,?)",(key,int(time.time()),action,status))
        c.execute("DELETE FROM effects WHERE rowid NOT IN (SELECT rowid FROM effects ORDER BY rowid DESC LIMIT 100)")

def remember(goal,answer,history):
    with db() as c:
        if history:
            pattern=json.dumps([(step["action"],step["role"]) for step in history])
            c.execute("INSERT INTO routines VALUES(?,?,1) ON CONFLICT(goal) DO UPDATE SET uses=uses+1,steps=excluded.steps",(goal,pattern))
            c.execute("DELETE FROM routines WHERE rowid NOT IN (SELECT rowid FROM routines ORDER BY uses DESC,rowid DESC LIMIT 50)")
        c.execute("INSERT INTO turns(goal,answer) VALUES(?,?)",(goal,answer))
        c.execute("DELETE FROM turns WHERE id NOT IN (SELECT id FROM turns ORDER BY id DESC LIMIT 100)")

def suggested(goal):
    words=set(goal.casefold().split())
    with db() as c:
        patterns=c.execute("SELECT goal,steps FROM routines ORDER BY uses DESC").fetchall()
    score,steps=max(((len(words & set(g.casefold().split()))/max(1,len(words | set(g.casefold().split()))),s) for g,s in patterns),default=(0,"[]"))
    return json.loads(steps) if score>=0.6 else []

def recent(n=3):
    with db() as c:
        return list(reversed(c.execute("SELECT goal,answer FROM turns ORDER BY id DESC LIMIT ?",(n,)).fetchall()))

def chat(req,messages,threads=None):
    model=req["model"]
    if req.get("llama"):
        data=dict(model=model,messages=messages,temperature=0,max_tokens=750,
                  response_format={"type":"json_object"})
        return request(8080,"/v1/chat/completions",data)[0]["choices"][0]["message"]["content"]
    if threads is None:
        with db() as c:
            row=c.execute("SELECT threads FROM profiles WHERE model=?",(model,)).fetchone()
            threads=row[0] if row else None
    opts={"temperature":0,"num_predict":750}
    if threads:
        opts["num_thread"]=threads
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
                     clientInfo={"name":"HeyYak","version":"0.1.0-alpha.6"}))
    if init.get("protocolVersion")!="2025-06-18":
        raise ValueError("MCP version")
    rpc("notifications/initialized",{},sid)
    tools,_=rpc("tools/list",{},sid)
    names=[t["name"] for t in tools["tools"]]
    if method=="list":
        return "\n".join(names) or "No tools"
    if req["readOnly"] or params["name"] not in names or not isinstance(params["arguments"],dict):
        raise ValueError("Tool unavailable")
    detail=json.dumps(params,ensure_ascii=True,sort_keys=True)
    token=uuid.uuid4().hex
    emit("confirm",f"127.0.0.1:{port}/mcp · tools/call\n"+detail,token)
    if read()!={"approve":token}:
        raise ValueError("Approval")
    log_effect(token,"MCP","unknown")
    emit("dispatch","MCP")
    result,_=rpc("tools/call",params,sid)
    log_effect(token,"MCP","server error" if result.get("isError") else "server replied")
    emit("receipt","MCP")
    return json.dumps(result,ensure_ascii=False)[:5000]

def utility(req,emit,read):
    mode=req["mode"]
    if mode=="models":
        if req["llama"]:
            return "\n".join(m["id"] for m in request(8080,"/v1/models")[0]["data"])
        return "\n".join(m["name"] for m in request(11434,"/api/tags")[0]["models"])
    if mode=="tune":
        if req["llama"]:
            raise ValueError("Ollama only")
        cpu=os.cpu_count() or 1
        scores=[]
        prompt=[dict(role="user",content='Reply only with JSON {"result":42} for six times seven.')]
        chat(req,prompt,1)
        for n in sorted({1,max(1,cpu//2),cpu}):
            with db() as c:
                samples=dict(c.execute("SELECT iteration,elapsed FROM samples WHERE model=? AND threads=?",(req["model"],n)))
            for i in range(3):
                if i in samples:
                    continue
                emit("step",f"{n} threads · {i+1}/3")
                start=time.monotonic()
                valid=json.loads(chat(req,prompt,n)).get("result")==42
                samples[i]=time.monotonic()-start if valid else -1
                with db() as c:
                    c.execute("INSERT OR REPLACE INTO samples VALUES(?,?,?,?)",(req["model"],n,i,samples[i]))
            if min(samples.values())>0:
                scores.append((sorted(samples.values())[1],n))
        with db() as c:
            c.execute("DELETE FROM samples WHERE model=?",(req["model"],))
        elapsed,n=min(scores)
        with db() as c:
            c.execute("INSERT OR REPLACE INTO profiles VALUES(?,?,?)",(req["model"],n,elapsed))
        return f'{req["model"]} · {n} threads · {elapsed:.2f}s'
    if mode=="reset":
        with db() as c:
            c.execute("DELETE FROM samples WHERE model=?",(req["model"],))
            c.execute("DELETE FROM profiles WHERE model=?",(req["model"],))
        return "Default"
    if mode=="reuse":
        with db() as c:
            return json.dumps([g for g, in c.execute("SELECT goal FROM routines ORDER BY uses DESC,rowid DESC LIMIT 50")],ensure_ascii=False)
    if mode=="history":
        with db() as c:
            events=c.execute("SELECT action,status FROM effects ORDER BY rowid DESC LIMIT 20").fetchall()
        return "\n".join(a+" · "+b for a,b in events)+"\n"+"\n\n".join(a+"\n"+b for a,b in recent(20))
    if mode=="clear":
        with db() as c:
            c.executescript("DELETE FROM turns; DELETE FROM effects; DELETE FROM routines;")
        return "✓"
    if mode=="tools":
        return mcp(req,"list",{},emit,read)
    if mode=="call":
        obj=json.loads(req["goal"])
        return mcp(req,"call",dict(name=obj["name"],arguments=obj.get("arguments",{})),emit,read)
    raise ValueError("mode")
