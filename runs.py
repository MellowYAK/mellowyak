# User-facing text must use translation keys only, including English. Edit language resources first.
"""The complete record of every request, kept on this computer only.

The worker writes it while the request runs: begin, note, finish and verdict. A thread of its own does the work, so that a step never waits for the disk.
The window reads it with this file as a program: --list, --view, --part, --compare, --export. It answers with data and keys of languages.txt, never with sentences.
One folder for each request: run.jsonl (later packed), its pictures, summary.json and verdict.json."""
import atexit,base64,gzip,hashlib,json,os,re,shutil,sqlite3,sys,threading,time,queue
from pathlib import Path

HOME=Path(os.environ.get("LOCALAPPDATA",""))/"HeyYak";ROOT=HOME/"Runs"
MOST=2*2**30 # Room on the disk for all records together.
_now=None;_queue=queue.Queue();_thread=None

# ---- writing, inside the worker ----
PRIVATE_KEY=re.compile(r"(?i)api.?key|mediaKey|yakKey|authorization|passw|credential|cookie|access.?token|refresh.?token|secret")
PRIVATE_TEXT=((re.compile(r"(?i)(Bearer\s+)[^\s\"'\\]+"),r"\1[private]"),
    (re.compile(r"(?i)((?:api[_ -]?key|password|passwd|access[_ -]?token|authorization)\\*[\"']?\s*[:=]\s*\\*[\"']?)[^\s\"',;\\]{4,}"),r"\1[private]"),
    (re.compile(r"\b(?:sk-[A-Za-z0-9_-]{10,}|gh[pousr]_[A-Za-z0-9]{10,}|eyJ[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+)\b"),"[private]"))
PICTURE=re.compile(r"^data:(?P<kind>[^;,]+);base64,");PICTURE_HEADS={"/9j/":".jpg","iVBOR":".png","UklGR":".webp"}

def begin(turn,about,private=()):
    """Everything from here to finish belongs to this request."""
    global _now
    finish()
    _now=dict(turn=turn,place=ROOT/time.strftime("%Y%m%d")/(time.strftime("%H%M%S-")+turn),start=time.monotonic(),private=[p for p in private if p and len(p)>3],seen=set(),file=None)
    note("begin",dict(about,turn=turn,stamp=time.time()))

def note(kind,payload):
    """The value is copied now, because the worker goes on changing it. All other work is done by the thread."""
    global _thread
    now=_now
    if now is None:return
    try:line=json.dumps(payload,ensure_ascii=False,default=str)
    except (TypeError,ValueError,RecursionError):return
    if _thread is None:
        _thread=threading.Thread(target=_write,daemon=True);_thread.start();atexit.register(_settle)
    _queue.put((now,round(time.monotonic()-now["start"],3),kind,line))

def finish():
    global _now
    now,_now=_now,None
    if now and _thread:_queue.put((now,round(time.monotonic()-now["start"],3),None,""))

def _settle():
    finish();end=time.monotonic()+8
    while _queue.unfinished_tasks and time.monotonic()<end:time.sleep(.02)

def _write():
    while True:
        now,at,kind,line=_queue.get()
        try:
            if kind is None:
                if now["file"]:now["file"].close();now["file"]=None;close(now["place"]);tidy()
                continue
            value=json.loads(line)
            if kind=="tool_call" and isinstance(value,dict):value.pop("schema",None) # It stands in the tools of the request.
            _line(now,at,kind,_clean(value,now))
            if kind=="model_request" and str(value.get("endpoint","")).startswith("/") and not now.get("engine"):
                now["engine"]=True;_line(now,at,"engine",_clean(engine_facts((value.get("body") or {}).get("model","")),now))
        except Exception:pass # A record must never disturb the request that it describes.
        finally:_queue.task_done()

def _line(now,at,kind,value):
    if now["file"] is None:
        now["place"].mkdir(parents=True,exist_ok=True);now["file"]=(now["place"]/"run.jsonl").open("a",encoding="utf-8")
    now["file"].write(json.dumps(dict(t=at,k=kind,p=value),ensure_ascii=False,separators=(",",":"))+"\n");now["file"].flush()

def _picture(text,now):
    """A picture becomes a file of its own. The record names it."""
    found=PICTURE.match(text);body=text[found.end():] if found else text
    end=next((e for h,e in PICTURE_HEADS.items() if body.startswith(h)),"")
    if not end:return None if not found else "[%s, %d]"%(found["kind"],len(body)*3//4)
    try:data=base64.b64decode(body)
    except ValueError:return None
    name=hashlib.sha1(data).hexdigest()[:16]+end;place=now["place"]/name
    if not place.exists():now["place"].mkdir(parents=True,exist_ok=True);place.write_bytes(data)
    return "picture:"+name

def _clean(value,now,key=""):
    if isinstance(value,dict):
        if str(value.get("type","")).endswith(".encrypted"):value=dict(value,data="[encrypted]")
        return {k:"[private]" if PRIVATE_KEY.search(k) and v and not isinstance(v,(bool,int,float)) else _clean(v,now,k) for k,v in value.items()}
    if isinstance(value,list):
        if key=="tools" and value:return _once(json.dumps([_clean(v,now) for v in value],ensure_ascii=False),now,"=json")
        return [_clean(v,now) for v in value]
    if not isinstance(value,str):return value
    if key=="mediaData" and value:return "[attached sound, %d]"%(len(value)*3//4)
    if len(value)>800 and (value.startswith("data:") or value[:5] in PICTURE_HEADS or value[:4] in PICTURE_HEADS):
        shown=_picture(value,now)
        if shown:return shown
    if key!="strings":
        for word in now["private"]:value=value.replace(word,"[private]")
        for pattern,instead in PRIVATE_TEXT:value=pattern.sub(instead,value)
    return _once(value,now,"=") if len(value)>1200 else value

def _once(text,now,sign):
    """The same long text, such as the rules, is written once in each record."""
    name=hashlib.sha1(text.encode("utf-8","replace")).hexdigest()[:12]
    if name not in now["seen"]:now["seen"].add(name);_line(now,0,"text",dict(name=name,text=text))
    return {sign:name}

def engine_facts(model):
    """Which file runs on this computer, by which engine and with which settings."""
    out=dict(model=model)
    try:
        import engine
        now=engine.read(engine.NOW) if hasattr(engine,"NOW") else {};layout=(engine.chosen(model) or {}).get("layout") or {}
        kind=layout.get("engine","");out.update(engine=kind or "ollama",layout=layout,used=now.get("model")==model)
        row=engine.read(engine.ENGINES).get(kind) if kind else None
        if row:out["engine_program"]={k:v for k,v in row.items() if isinstance(v,(str,int,float))}
        about=engine.facts(model) or {};out.update({k:v for k,v in about.items() if isinstance(v,(str,int,float,bool)) and k!="quiet"})
        head=engine.head(about["file"]) if about.get("file") else {}
        out["number_type"]=FILE_TYPES.get(head.get("general.file_type"),head.get("general.file_type")) if head else None
    except Exception as exc:out["missing"]=type(exc).__name__
    if not out.get("number_type"):
        found=re.search(r"(?i)(?:^|[-_.:])((?:i?q\d\w*|bf16|f16|f32|fp8)(?:_[a-z0-9]+)*)$",str(model));out["number_type"]=found[1] if found else None
    return out
FILE_TYPES={0:"F32",1:"F16",2:"Q4_0",3:"Q4_1",7:"Q8_0",8:"Q5_0",9:"Q5_1",10:"Q2_K",11:"Q3_K_S",12:"Q3_K_M",13:"Q3_K_L",14:"Q4_K_S",15:"Q4_K_M",16:"Q5_K_S",17:"Q5_K_M",18:"Q6_K",23:"IQ3_XXS",24:"IQ2_S",25:"IQ4_NL",26:"IQ3_S",27:"IQ3_M",28:"IQ2_XS",29:"IQ2_M",30:"IQ4_XS",32:"BF16"}

def put(path,value):
    part=path.with_suffix(".part");part.write_text(json.dumps(value,ensure_ascii=False),encoding="utf-8");part.replace(path)

def verdict(turn,**said):
    """What the person said about the request. Details that come later are added to the same verdict."""
    place=find(turn)
    if not place:return False
    if said.get("pictures"):
        # The pictures of the person stay with the request, so that a file for training or for an assistant holds them too.
        kept=[]
        for source in map(Path,said["pictures"]):
            try:data=source.read_bytes()
            except OSError:continue
            name="yours-"+hashlib.sha1(data).hexdigest()[:16]+source.suffix.casefold();(place/name).write_bytes(data);kept.append(name)
        said["pictures"]=kept
    old=read(place/"verdict.json");old.update({k:v for k,v in said.items() if v is not None or k=="worked"},at=time.time());put(place/"verdict.json",old);return True

def close(place):
    """Pack a finished record and keep its short summary beside it. A record that was cut off is closed by the reader later."""
    plain=place/"run.jsonl"
    if plain.exists():
        part=place/"run.part"
        with plain.open("rb") as source,gzip.open(part,"wb",5) as packed:shutil.copyfileobj(source,packed)
        part.replace(place/"run.jsonl.gz");plain.unlink()
    short=summarize(rows(place));short["bytes"]=sum(f.stat().st_size for f in place.iterdir());put(place/"summary.json",short);return short

def tidy():
    """Keeps the records inside their room. The oldest without a verdict go first."""
    kept=[(d,read(d/"summary.json").get("bytes",0)) for d in folders()];total=sum(b for _,b in kept);room=MOST if shutil.disk_usage(ROOT).free>5*2**30 else MOST//8
    if total<=room:return
    for d,size in sorted(kept,key=lambda r:((r[0]/"verdict.json").exists(),r[0].parent.name,r[0].name)):
        shutil.rmtree(d,ignore_errors=True);total-=size
        if total<=room*.9:break

# ---- reading ----
def read(path):
    try:
        value=json.loads(path.read_text(encoding="utf-8"));return value if isinstance(value,dict) else {}
    except (OSError,ValueError):return {}
def folders():
    if not ROOT.exists():return []
    return sorted((d for day in ROOT.iterdir() if day.is_dir() for d in day.iterdir() if d.is_dir()),key=lambda d:(d.parent.name,d.name),reverse=True)
def find(turn):
    if not re.fullmatch(r"[0-9a-f]{6,32}",str(turn)):return None
    return next((d for d in folders() if d.name[7:].startswith(turn)),None)

def rows(place):
    """All lines of a record with the long texts back in their places."""
    texts={};out=[]
    def whole(v):
        if isinstance(v,dict):
            if len(v)==1:
                if "=" in v:return texts.get(v["="],"")
                if "=json" in v:return json.loads(texts.get(v["=json"],"[]"))
            return {k:whole(x) for k,x in v.items()}
        return [whole(x) for x in v] if isinstance(v,list) else v
    packed=place/"run.jsonl.gz"
    try:
        with (gzip.open(packed,"rt",encoding="utf-8") if packed.exists() else (place/"run.jsonl").open(encoding="utf-8")) as file:
            for line in file:
                try:row=json.loads(line)
                except ValueError:continue # The last line of a record that was cut off.
                if row["k"]=="text":texts[row["p"]["name"]]=row["p"]["text"]
                else:out.append((row["t"],row["k"],whole(row["p"])))
    except (OSError,EOFError):pass
    return out

PROVIDERS={"api.openai.com":"OpenAI","api.anthropic.com":"Anthropic","openrouter.ai":"OpenRouter","generativelanguage.googleapis.com":"Google","api.deepseek.com":"DeepSeek"}
LOOKS=("observe","_list","list_","_status","_find","_inspect","snapshot","path_info","file_read")
# What Yak itself refused, repeated or corrected.
FIXES=("completion_rejected","repeat_guard","native_recovery","reference_recovery","verification_target_mismatch","native_failure","native_completion_failure","stream_record_rejected","stream_parse_failure","model_output_retried","model_output_truncated",
    "action_contract_rejected","arguments_refused","click_repeated","menu_command_repeated","native_duplicate_rejected","native_protocol_rejected","native_rejection","mcp_rejection","offer_refused","page_steps_repeated","repeated_looks_guard","web_query_refused",
    "model_silent","upstream_avoided","free_model_next","free_models_away","native_format_unavailable","launch_target_mismatch","request_shortened","contract_rejected","pointer_interrupted","planning_timeout","thinking_name_refused","model_empty_answer")

def content(message):
    """The words and the pictures of one message."""
    body=message.get("content");words=[];pictures=[]
    if isinstance(body,str):words.append(body)
    for part in body if isinstance(body,list) else []:
        if not isinstance(part,dict):continue
        if isinstance(part.get("text"),str):words.append(part["text"])
        place=part.get("image_url") or part.get("source") or part.get("data")
        if isinstance(place,dict):place=place.get("url") or place.get("data")
        if place:pictures.append(place[8:] if str(place).startswith("picture:") else "")
    pictures+=[p[8:] if str(p).startswith("picture:") else "" for p in message.get("images") or []]
    return "\n".join(words),pictures

def thinking_of(message):
    if not isinstance(message,dict):return ""
    said=message.get("reasoning") or message.get("reasoning_content") or message.get("thinking")
    if not said:said="".join(str(d.get("text") or d.get("summary") or "") for d in message.get("reasoning_details") or [] if isinstance(d,dict)) if isinstance(message.get("reasoning_details"),list) else ""
    return said if isinstance(said,str) and said!="[redacted]" else ""

def calls_and_steps(lines):
    """The record as a person thinks of it: questions to the model, actions of Yak and what Yak corrected."""
    calls=[];steps=[];fixes=[];call=step=None;route={};said="";old=bool(lines and lines[0][2].get("older"))
    def number(p,*names):return next((p[n] for n in names if type(p.get(n)) in (int,float)),None)
    for at,kind,p in lines:
        if not isinstance(p,dict):continue
        what=p.get("what") if kind=="note" else ""
        if what=="model_route":route=p
        if kind=="model_request":
            body=p.get("body") or {};host=re.sub(r"^https?://([^/]+).*",r"\1",str(p.get("endpoint","")))
            call=dict(at=at,end=None,phase=route.get("phase") or "chat",model=body.get("model",""),provider=PROVIDERS.get(host,"local" if host.startswith("/") else host),body=body,answer="",thinking="",tools=[],usage={},first=None,upstream="",resolved="",finish="",problem="",status=None);route={};calls.append(call)
        elif kind=="model_answer" and call:
            call.update(answer=p.get("text") or "",thinking=p.get("thinking") or "",tools=p.get("calls") or [],finish=p.get("finish") or "",upstream=p.get("provider") or call["upstream"],resolved=p.get("model") or "",hidden=p.get("hidden") is True)
        elif kind=="model_response" and call:
            call["end"]=at;call["status"]=p.get("status");body=p.get("body") or {}
            if isinstance(p.get("stream_text"),str) and not call["answer"]:call["answer"]=p["stream_text"]
            choice=(body.get("choices") or [{}])[0] if isinstance(body.get("choices"),list) else {}
            message=choice.get("message") or body.get("message") or {}
            if isinstance(message,dict) and message:
                call["answer"]=content(message)[0] or call["answer"];call["thinking"]=thinking_of(message) or call["thinking"]
                call["tools"]=[dict(name=(c.get("function") or {}).get("name"),arguments=(c.get("function") or {}).get("arguments")) for c in message.get("tool_calls") or [] if isinstance(c,dict)] or call["tools"]
                if any(isinstance(d,dict) and str(d.get("type","")).endswith(".encrypted") for d in message.get("reasoning_details") or [] if not isinstance(message.get("reasoning_details"),str)):call["hidden"]=True
            elif isinstance(body.get("content"),list):call["answer"]=content(body)[0]
            call["finish"]=choice.get("finish_reason") or call["finish"];call["resolved"]=body.get("model") or call["resolved"];call["upstream"]=body.get("provider") or call["upstream"]
            times=body.get("timings") or {}
            if times.get("prompt_ms") and call["first"] is None:call["first"]=round(times["prompt_ms"]/1000,2)
            if times:call["timings"]=times
        elif what in ("stream_first_token","stream_first_event") and call:
            if call["first"] is None or what=="stream_first_token":call["first"]=round((p.get("elapsed_ms_call") or 0)/1000,2)
        elif what=="model_served" and call:call["upstream"]=p.get("upstream_provider") or call["upstream"];call["resolved"]=p.get("resolved_model") or call["resolved"]
        elif what=="usage":
            target=call if call and not call["usage"] else None
            if target is not None:target["usage"]={k:v for k,v in p.items() if k in ("input_tokens","cached_tokens","output_tokens","reasoning_tokens","cost_usd") and v is not None}
        elif kind=="error" and p.get("where") in ("model_http","local_model_http","local_model_refused","local_model_format","model_format") and call:
            call["problem"]=" ".join(str(x) for x in (p.get("status"),p.get("body")) if x);call["end"]=call["end"] or at
        elif kind=="event" and p.get("kind")=="toolStep":
            said=str(p.get("text") or "")
            if step and step["end"] is not None and not step["told"]:step["title"],step["told"]=said or step["title"],True
        elif kind=="tool_call":
            step=dict(at=at,end=None,tool=str(p.get("name") or "").removeprefix("yak."),arguments=p.get("arguments") or {},title=said,told=False,result=None,seen={},failed=False,way="",remote=p.get("remote") is True,after=len(calls));steps.append(step)
        elif kind=="tool_result" and step:step["end"]=at;step["result"]=p.get("result")
        elif what=="action_result" and step:step["input"]=p.get("input_kind")
        elif what=="step_timing" and step:step["failed"]=p.get("failed") is True;step["end"]=step["end"] or at
        elif kind=="observation" and step:step["seen"]=p;step["failed"]=p.get("failed") is True
        if what in FIXES or kind=="error":
            fixes.append(dict(at=at,name=what or str(p.get("where") or "error"),reason=str(p.get("reason") or p.get("category") or p.get("type") or p.get("status") or ""),after=len(calls),detail=p))
    for one in calls:
        one["seconds"]=round(one["end"]-one["at"],2) if one["end"] is not None else None
        one["thinking_state"]="kept" if one["thinking"] else "older" if old else "hidden" if one.get("hidden") or one["usage"].get("reasoning_tokens") else "none"
    for one in steps:
        one["seconds"]=round(one["end"]-one["at"],2) if one["end"] is not None else None;one["look"]=any(w in one["tool"] for w in LOOKS);one["way"]=way(one)
    return calls,steps,fixes

def way(step):
    """How the action was carried out."""
    tool,given=step["tool"],step["arguments"] if isinstance(step["arguments"],dict) else {}
    if "expert" in tool or "web_" in tool:return "expert"
    if step["look"]:return "picture" if "surface_observe" in tool else "read"
    if tool.startswith("control_"):return "access"
    if tool.startswith("surface_"):return "keys" if given.get("operation") in ("keys","key","type","text","paste") else "mouse"
    if tool.startswith(("app_","application_","window_","folder_","file_","media_")):return "windows"
    return "own"

def settings_of(call):return {k:v for k,v in call["body"].items() if k not in ("messages","tools","system","model")}

def summarize(lines):
    """The short row of the list. Whatever is missing stays missing."""
    if not lines:return dict(turn="",request="",result="cut")
    begin_=lines[0][2];calls,steps,fixes=calls_and_steps(lines);last=next((p for _,k,p in reversed(lines) if k=="terminal"),None);sum_=lambda key:sum(c["usage"].get(key) or 0 for c in calls)
    engine=next((p for _,k,p in lines if k=="engine"),{});given={}
    for _,k,p in lines:
        if k=="remembered":given.setdefault(p.get("kind"),set()).update(r["id"] for r in p.get("rows",[]) if isinstance(r,dict) and r.get("id"))
    main=next((c for c in calls if c["phase"]=="chat" and c["body"].get("tools")),calls[0] if calls else None);firsts=sorted(c["first"] for c in calls if c["first"] is not None)
    states={c["thinking_state"] for c in calls};timing=next((p for _,k,p in reversed(lines) if k=="task_timing"),{})
    return dict(turn=begin_.get("turn",""),stamp=begin_.get("stamp",0),request=" ".join(str(begin_.get("goal") or "").split()),spoken=bool(begin_.get("audioRun")),conversation=begin_.get("conversation",""),version=begin_.get("yak_version",""),older=bool(begin_.get("older")),
        model=main["model"] if main else str(begin_.get("model") or ""),provider=main["provider"] if main else "",models=list(dict.fromkeys(c["model"] for c in calls if c["model"])),upstream=list(dict.fromkeys(c["upstream"] for c in calls if c["upstream"])),
        effort=str(((main["body"].get("reasoning") or {}).get("effort") if isinstance(main["body"].get("reasoning"),dict) else main["body"].get("reasoning_effort")) or "") if main else "",temperature=main["body"].get("temperature") if main else None,
        engine=engine.get("engine",""),number_type=engine.get("number_type") or "",file=engine.get("file",""),
        calls=len(calls),input=sum_("input_tokens"),cached=sum_("cached_tokens"),output=sum_("output_tokens"),reasoning=sum_("reasoning_tokens"),cost=round(sum_("cost_usd"),6),first=firsts[len(firsts)//2] if firsts else None,
        steps=sum(not s["look"] for s in steps),looks=sum(s["look"] for s in steps),failed=sum(s["failed"] for s in steps),fixes=len(fixes),seconds=round(lines[-1][0],1),timing=timing.get("totals") or {},
        thinking="kept" if "kept" in states else next(iter(states),"none"),program=str((begin_.get("in_front") or {}).get("program") or ""),window=str((begin_.get("in_front") or {}).get("title") or ""),
        result="stopped" if any(k=="error" and p.get("where")=="dispatch" and p.get("type")=="InterruptedError" or last is None and "InterruptedError" in (p.get("type"),p.get("error")) for _,k,p in lines) else (last or {}).get("kind") or "cut",reason=str((last or {}).get("reason") or ""),answer=str((last or {}).get("text") or "")[:1500],given={k:sorted(v) for k,v in given.items() if k})

def short(place):
    """The summary of one record together with the verdict. A record without an end is closed first, when nobody writes to it any more."""
    row=read(place/"summary.json")
    if not row:
        plain=place/"run.jsonl"
        if plain.exists() and time.time()-plain.stat().st_mtime<20:row=summarize(rows(place));row.update({"running":True} if row["result"]=="cut" else {})
        else:
            try:row=close(place)
            except OSError:return {}
    if row.get("result")=="error" and "Interrupted" in row.get("reason",""):row["result"]="stopped"
    said=read(place/"verdict.json");row["worked"]=said.get("worked");row["kinds"]=said.get("kinds") or [];row["note"]=said.get("note") or "";return row

def listing(limit=400):
    older();return dict(runs=[r for r in map(short,folders()[:limit]) if r.get("turn")],bytes=sum(read(d/"summary.json").get("bytes",0) for d in folders()))

def words(text):return {w[:5] for w in re.findall(r"\w{2,}",str(text).casefold())}
def likeness(a,b):
    a,b=words(a),words(b);return len(a&b)/len(a|b) if a|b else 0

def alike(row,all_):
    found=[(likeness(row["request"],r["request"]),r) for r in all_ if r["turn"]!=row["turn"]]
    return [dict(r,same=score>.99) for score,r in sorted((x for x in found if x[0]>=.4),key=lambda x:(-x[0],-x[1]["stamp"]))[:12]]

def database():
    path=HOME/"memory.sqlite3";return sqlite3.connect("file:"+path.as_posix()+"?mode=ro",uri=True,timeout=3) if path.exists() else None

def step_line(step):
    return " · ".join(str(x) for x in (step.get("action","").replace("_"," "),step.get("control") or step.get("operation"),"+".join(step.get("keys",[]))) if x)

def learned(row,said,all_):
    """What the answer of the person changed in the memory of Yak, and the later requests in which that was given to a model."""
    out=[];later=[r for r in all_ if r["stamp"]>row["stamp"]];note=str(said.get("note") or "")
    def uses(kind,ident):return [dict(turn=r["turn"],request=r["request"],model=r["model"],stamp=r["stamp"],worked=r["worked"],result=r["result"]) for r in later if ident in (r.get("given") or {}).get(kind,[])][:8]
    c=database()
    if c is None:return out
    from contextlib import closing
    with closing(c):
        done=c.execute("SELECT method FROM task_results WHERE turn=?",(row["turn"],)).fetchone();ident=(said.get("way") or {}).get("id") or (done or [None])[0]
        way_=c.execute("SELECT id,program,title,body,status,ok,fail FROM memory WHERE id=?",(ident,)).fetchone() if ident else None
        if way_ and said.get("worked") is not None:
            before=said.get("way") or {}
            out.append(dict(kind="way",title=way_[2],program=way_[1],text=" → ".join(step_line(s) for s in json.loads(way_[3]).get("steps",[])),status=way_[4],ok=way_[5],fail=way_[6],ok_before=before.get("ok"),fail_before=before.get("fail"),uses=uses("methods",way_[0])))
        site=c.execute("SELECT id,program,title,body,status,ok,fail FROM memory WHERE kind='site' AND id=?",(said.get("site"),)).fetchone() if said.get("site") else None
        if site:
            data=json.loads(site[3]);search=data.get("search") or {}
            out.append(dict(kind="search" if search else "site",title=site[1],program=site[1],text=search.get("address") or data.get("address",""),field=search.get("field",""),status=site[4],ok=site[5],fail=site[6],ok_before=None,fail_before=None,uses=uses("sites",site[0])))
        if note:
            rule=c.execute("SELECT id,program,body,status,ok,fail FROM memory WHERE kind='taught' AND (body=? OR title=?) ORDER BY updated DESC LIMIT 1",(" ".join(note.split())[:700],row["request"][:80])).fetchone()
            if rule:out.append(dict(kind="rule",title=rule[2],program=rule[1],text="",status=rule[3],ok=rule[4],fail=rule[5],uses=uses("rules",rule[0])))
    return out

def remembered(lines):
    out=[]
    for _,k,p in lines:
        if k!="remembered":continue
        for r in p.get("rows",[]):
            one=dict(kind=p.get("kind"),title=str(r.get("title") or ""),text=str(r.get("text") or ""))
            if one not in out:out.append(one)
    return out

def title_of(step):return (step["title"].split("\n")+[""])[:2] if step["title"] else [step["tool"].replace("_"," "),""]

def timeline(calls,steps,fixes):
    """Everything in the order in which it happened. The long texts are only named here, and fetched when the person opens them."""
    out=[]
    for i,c in enumerate(calls):
        parts=["thinking"]*bool(c["thinking"])+["answer","settings","system","messages"]+["tools"]*bool(c["body"].get("tools"));pictures=[p for m in c["body"].get("messages") or [] if isinstance(m,dict) for p in content(m)[1]]
        thought=" ".join(c["thinking"].split());decided=", ".join(str(t.get("name") or "").removeprefix("yak_").replace("_"," ") for t in c["tools"] if isinstance(t,dict)) or " ".join(c["answer"].split())
        out.append(dict(kind="think",id="c%d"%i,at=c["at"],seconds=c["seconds"],phase=c["phase"],model=c["resolved"] or c["model"],asked=c["model"],upstream=c["upstream"],first=c["first"],thought=thought[:400],thinking_state=c["thinking_state"],said=decided[:300],problem=c["problem"][:300],finish=c["finish"],**{k:c["usage"].get(k) for k in ("input_tokens","output_tokens","reasoning_tokens","cost_usd")},parts=parts,pictures=[p for p in pictures if p],pictures_lost=sum(not p for p in pictures)))
    for i,s in enumerate(steps):
        title,place=title_of(s);out.append(dict(kind="look" if s["look"] else "act",id="s%d"%i,at=s["at"],seconds=s["seconds"],title=title,place=place,tool=s["tool"],way=s["way"],state="failed" if s["failed"] else "cut" if s["end"] is None else str(s["seen"].get("outcome") or "done"),parts=["asked","result"]+["checked"]*bool(s["seen"]),pictures=[]))
    for i,f in enumerate(fixes):out.append(dict(kind="fix",id="f%d"%i,at=f["at"],seconds=None,title=f["name"].replace("_"," "),place=f["reason"].replace("_"," "),parts=["detail"],pictures=[]))
    return sorted(out,key=lambda r:r["at"])

def nested(value):
    """Data that was sent as text becomes data again, so that a person can read it."""
    if isinstance(value,dict):return {k:nested(v) for k,v in value.items()}
    if isinstance(value,list):return [nested(v) for v in value]
    if isinstance(value,str) and value[:1] in "{[" and len(value)>2:
        try:return nested(json.loads(value))
        except ValueError:pass
    return value
def plain(value):
    value=nested(value);return value if isinstance(value,str) else json.dumps(value,ensure_ascii=False,indent=2)

def part(lines,ident,name):
    calls,steps,fixes=calls_and_steps(lines);number=int(ident[1:])
    if ident[0]=="c":
        c=calls[number];messages=[m for m in c["body"].get("messages") or [] if isinstance(m,dict)]
        if name=="system":return "\n\n".join([*([str(c["body"]["system"])] if c["body"].get("system") else []),*(content(m)[0] for m in messages if m.get("role")=="system")])
        if name=="messages":return "\n\n".join("["+str(m.get("role"))+"]\n"+plain(content(m)[0])+"".join("\n[picture "+(p or "-")+"]" for p in content(m)[1])+("\n"+plain(m["tool_calls"]) if m.get("tool_calls") else "") for m in messages if m.get("role")!="system")
        if name=="tools":return plain(c["body"].get("tools"))
        if name=="settings":return plain(dict(model=c["model"],provider=c["provider"],answered_by=c["upstream"],resolved_model=c["resolved"],purpose=c["phase"],status=c["status"],finish=c["finish"],first_word_seconds=c["first"],seconds=c["seconds"],usage=c["usage"],timings=c.get("timings"),problem=c["problem"],settings=settings_of(c)))
        if name=="answer":return "\n\n".join(x for x in (plain(c["answer"]),plain(c["tools"]) if c["tools"] else "",c["problem"]) if x)
        return c["thinking"]
    if ident[0]=="s":
        s=steps[number]
        if name=="asked":return plain(dict(tool=s["tool"],arguments=s["arguments"]))
        value=s["seen"] if name=="checked" else s["result"]
        if name=="result" and isinstance(value,dict) and isinstance(value.get("content"),list):value=[c.get("text",c) if isinstance(c,dict) else c for c in value["content"]];value=value[0] if len(value)==1 else value
        return plain(value)
    return plain(fixes[number]["detail"])

HIDDEN=("goal","strings","turn","stamp","older")
def view(turn):
    place=find(turn)
    if not place:return dict(missing=True)
    lines=rows(place);row=short(place);calls,steps,fixes=calls_and_steps(lines);all_=listing()["runs"];first=lines[0][2] if lines else {};said=read(place/"verdict.json")
    engine=next((p for _,k,p in lines if k=="engine"),None);given,after=attached(lines,said)
    return dict(run=row,given=given,shown=after,folder=str(place),timeline=timeline(calls,steps,fixes),alike=alike(row,all_),learned=learned(row,said,all_),remembered=remembered(lines),said=said,
        situation=plain({k:v for k,v in first.items() if k not in HIDDEN and v not in ("",None,[],{})}),engine=plain(engine) if engine else "",settings=plain(settings_of(next((c for c in calls if c["body"].get("tools")),calls[0]))) if calls else "")

FACTS=("worked","result","reason","model","provider","upstream","engine","number_type","effort","temperature","thinking","seconds","first","calls","steps","looks","failed","fixes","input","cached","output","reasoning","cost","program","window","spoken","request","remembered","version")
def compare(one,two):
    """Two records side by side. The place where the ways part is the first thing to look at."""
    import difflib
    sides=[]
    for turn in (one,two):
        place=find(turn)
        if not place:return dict(missing=True)
        lines=rows(place);calls,steps,fixes=calls_and_steps(lines);first=lines[0][2] if lines else {};row=short(place);row["remembered"]=len(remembered(lines));main=next((c for c in calls if c["body"].get("tools")),calls[0] if calls else None)
        sides.append(dict(row=row,first=first,steps=[s for s in steps if not s["look"]],settings=settings_of(main) if main else {},system=part(lines,"c%d"%calls.index(main),"system") if main else ""))
    a,b=sides;facts=[dict(key=k,a=a["row"].get(k),b=b["row"].get(k),same=a["row"].get(k)==b["row"].get(k)) for k in FACTS]
    leave=set(HIDDEN)|{"hostRun","audioRun","conversation","model","in_front","yak_version","externalWindow","externalPid","externalStamp","recentGoals"}
    switches=[dict(name=k,a=plain(a["first"].get(k))[:160],b=plain(b["first"].get(k))[:160]) for k in sorted((set(a["first"])|set(b["first"]))-leave) if a["first"].get(k)!=b["first"].get(k)] if not (a["row"].get("older") or b["row"].get("older")) else []
    switches+=[dict(name=k,a=plain(a["settings"].get(k))[:160],b=plain(b["settings"].get(k))[:160]) for k in sorted(set(a["settings"])|set(b["settings"])) if a["settings"].get(k)!=b["settings"].get(k)]
    sign=lambda s:(s["tool"],str(s["arguments"].get("operation","")) if isinstance(s["arguments"],dict) else "",re.sub(r"\W+","",title_of(s)[0].casefold())[-24:])
    tell=lambda s:dict(title=title_of(s)[0],place=title_of(s)[1],seconds=s["seconds"],failed=s["failed"],way=s["way"]);pairs=[]
    for what,i,j,m,n in difflib.SequenceMatcher(None,[sign(s) for s in a["steps"]],[sign(s) for s in b["steps"]],autojunk=False).get_opcodes():
        for x in range(max(j-i,n-m)):pairs.append(dict(same=what=="equal",a=tell(a["steps"][i+x]) if i+x<j else None,b=tell(b["steps"][m+x]) if m+x<n else None))
    return dict(a=a["row"],b=b["row"],facts=facts,switches=switches,rules_same=a["system"]==b["system"],steps=pairs,parted=next((n for n,p in enumerate(pairs,1) if not p["same"]),0))

# ---- a file for whoever repairs Yak ----
def told(turn,number=1):
    """One record as text, complete and in order. The same long text stands only once."""
    place=find(turn);lines=rows(place);row=short(place);calls,steps,fixes=calls_and_steps(lines);seen={};out=["# Request %d: %s"%(number,row["request"]),"","```json",json.dumps(dict(row,verdict=read(place/"verdict.json")),ensure_ascii=False,indent=1),"```"]
    def block(title,text):
        if not text:return
        key=hashlib.sha1(text.encode("utf-8","replace")).hexdigest()
        if len(text)>300 and key in seen:out.extend(["","**%s**: the same as in %s"%(title,seen[key])]);return
        seen[key]=title;out.extend(["","**%s**"%title,"~~~~",text,"~~~~"])
    first=lines[0][2] if lines else {};block("Situation, and everything the window sent",plain({k:v for k,v in first.items() if k!="strings"}))
    for _,k,p in lines:
        if k=="engine":block("Engine and model file",plain(p))
        if k=="remembered":block("Given from memory: "+str(p.get("kind")),plain(p.get("rows")))
    for one in timeline(calls,steps,fixes):
        name={"think":"Model call","act":"Action","look":"Look","fix":"Corrected or refused by Yak"}[one["kind"]]+" "+one["id"];out.extend(["","## [%.2f s] %s: %s"%(one["at"],name,one.get("title") or one.get("model") or "")])
        if one["kind"]=="think":
            order=["settings","system","tools","messages","thinking","answer"]
            if one["thinking_state"]!="kept":out.append("Thinking text: "+{"hidden":"the provider counted thinking but did not return its text","none":"the model returned none","older":"not kept in records before this feature"}[one["thinking_state"]])
            if one["pictures"]:out.append("Pictures sent: "+", ".join(str(place/p) for p in one["pictures"]))
        else:order=one["parts"]
        for part_ in order:block(one["id"]+" "+part_,part(lines,one["id"],part_))
    out.extend(["","## Everything else that Yak noted, in order","~~~~"]);out.extend("%.2f %s %s"%(t,p.get("what") if k=="note" else k,json.dumps({x:y for x,y in p.items() if x!="what"},ensure_ascii=False)) for t,k,p in lines if k in ("note","event","task_state","terminal","task_timing"));out.append("~~~~");return "\n".join(out)

def export(path,turns):
    path=Path(path);texts=[told(t,n) for n,t in enumerate(turns,1)]
    head="Record of requests to Hey Yak. Everything the model was sent, thought, answered and did stands here in order. It can hold private text.\n"
    if len(turns)==2:head+="\n# Comparison\n```json\n"+json.dumps(compare(*turns),ensure_ascii=False,indent=1)+"\n```\n"
    if path.suffix.casefold()!=".zip":path.write_text(head+"\n\n".join(texts),encoding="utf-8")
    else:
        import zipfile
        with zipfile.ZipFile(path,"w",zipfile.ZIP_DEFLATED) as out:
            out.writestr("record.md",head+"\n\n".join(texts))
            for turn in turns:
                for file in find(turn).iterdir():
                    if file.suffix in (".jpg",".jpeg",".png",".webp"):out.write(file,turn[:8]+"/"+file.name)
    return dict(saved=str(path),bytes=path.stat().st_size)

def attached(lines,said):
    """The pictures that the person gave: with the request, and with the answer whether it worked."""
    photo=str((lines[0][2] if lines else {}).get("photo") or "")
    return [photo[8:]] if photo.startswith("picture:") else [],list(said.get("pictures") or [])

def review(row,place,lines,said,calls,steps,fixes,picture):
    """A whole request with the judgement of the person, in the form in which a model learns to judge: what was asked, done and shown, and then what was right or wrong."""
    given,after=attached(lines,said);done=[dict(action=s["tool"],arguments=s["arguments"],shown=title_of(s)[0],failed=s["failed"]) for s in steps if not s["look"]]
    asked=json.dumps(dict(request=row["request"],actions=done,refused_by_yak=[f["name"] for f in fixes],answer=row["answer"],pictures_with_the_request=len(given),pictures_with_the_judgement=len(after)),ensure_ascii=False)
    told_=dict(worked=row["worked"],what=row["kinds"],in_own_words=row["note"])
    return dict(messages=[dict(role="user",content=[*({"type":"image","image":picture(place,p)} for p in given+after),{"type":"text","text":asked}] if given+after else asked),dict(role="assistant",content=json.dumps(told_,ensure_ascii=False))],turn=row["turn"],model=row["model"])

def lesson(call,step,place,picture):
    """One question to the model with the answer that it gave, in the form in which chat models are trained: messages and tools."""
    messages=[]
    if isinstance(call["body"].get("system"),str):messages.append(dict(role="system",content=call["body"]["system"]))
    for m in call["body"].get("messages") or []:
        if not isinstance(m,dict):continue
        text,pictures=content(m)
        if any(not p for p in pictures):return None # Without the picture the answer could not be learned.
        body=[*({"type":"image","image":picture(place,p)} for p in pictures),{"type":"text","text":text}] if pictures else text
        messages.append(dict({k:v for k,v in m.items() if k in ("role","name","tool_call_id","tool_calls")},content=body))
    tools=[t for t in call["tools"] if isinstance(t,dict) and t.get("name")];rebuilt=False
    if not tools and not call["answer"] and step:tools=[dict(name="yak_"+step["tool"].replace(".","_"),arguments=json.dumps(step["arguments"],ensure_ascii=False))];rebuilt=True
    if not messages or not tools and not call["answer"]:return None
    said=dict(role="assistant",content=call["answer"])
    if tools:said["tool_calls"]=[dict(id="call_%d"%n,type="function",function=dict(name=t["name"],arguments=t["arguments"] if isinstance(t["arguments"],str) else json.dumps(t["arguments"],ensure_ascii=False))) for n,t in enumerate(tools)]
    if call["thinking"]:said["reasoning_content"]=call["thinking"]
    return dict(messages=messages+[said],**({"tools":call["body"]["tools"]} if call["body"].get("tools") else {})),rebuilt

def training(path):
    """All judged requests as material for fine-tuning. What worked and what did not are kept apart, and every line can be traced to its request."""
    import zipfile
    counts=dict(worked=0,failed=0,lines=0,left=0);pictures={}
    def picture(place,name):pictures[name]=place/name;return "images/"+name
    with zipfile.ZipFile(path,"w",zipfile.ZIP_DEFLATED) as out:
        good=[];bad=[];about=[];judged=[]
        for place in folders():
            row=short(place)
            if row.get("worked") is None:continue
            clean=row["worked"] and not {"partly","extra","slow"}&set(row["kinds"]);counts["worked" if row["worked"] else "failed"]+=1
            lines=rows(place);calls,steps,fixes=calls_and_steps(lines);judged.append(json.dumps(review(row,place,lines,read(place/"verdict.json"),calls,steps,fixes,picture),ensure_ascii=False));refused={f["after"] for f in fixes if "reject" in f["name"] or "refus" in f["name"] or f["name"] in ("native_failure","repeat_guard")}
            for n,c in enumerate(calls,1):
                step=next((s for s in steps if s["after"]==n),None);made=lesson(c,step,place,picture)
                if not made or c["problem"]:counts["left"]+=1;continue
                fine=clean and not (step and step["failed"]) and n not in refused;(good if fine else bad).append(json.dumps(made[0],ensure_ascii=False))
                about.append(json.dumps(dict(file="worked.jsonl" if fine else "not_worked.jsonl",line=len(good if fine else bad),turn=row["turn"],call=n,purpose=c["phase"],request=row["request"],model=c["model"],provider=c["provider"],person_said="worked" if row["worked"] else "did not work",kinds=row["kinds"],note=row["note"],step_failed=bool(step and step["failed"]),answer_rebuilt_from_the_action=made[1]),ensure_ascii=False))
        counts["lines"]=len(good);out.writestr("worked.jsonl","\n".join(good));out.writestr("not_worked.jsonl","\n".join(bad));out.writestr("about.jsonl","\n".join(about));out.writestr("reviews.jsonl","\n".join(judged))
        for name,file in pictures.items():
            if file.is_file():out.write(file,"images/"+name)
        out.writestr("README.md",GUIDE)
    return dict(counts,saved=str(path),bytes=Path(path).stat().st_size)

GUIDE="""# Hey Yak: material for fine-tuning

Made on one computer from requests that its user judged. It can hold private text and pictures of the screen. Read it before it leaves the computer.

- `worked.jsonl`: one line for each question to a model whose answer was carried out in a request that the user called successful. Chat format: `messages` (the last one is the answer to learn), `tools`, and `reasoning_content` where the thinking was returned.
- `not_worked.jsonl`: the same form, from requests that did not work, that worked only in part, or steps that failed or were refused. Never train on these as good answers. They serve for preference training or for study.
- `about.jsonl`: for each line of both files its request, model, provider, purpose, and what the user said and wrote.
- `reviews.jsonl`: one line for each judged request as a whole: what was asked, every action, the answer and the pictures that the user attached, followed by the judgement of the user, what was right or wrong and in which words. It serves to teach a model to judge and to correct itself.
- `images/`: the pictures that the messages name. Those beginning with `yours-` came from the user together with the judgement.

## For the assistant that prepares the training
1. Remove private text, names, addresses and pictures that must not be learned.
2. Leave out answers of models whose terms do not allow training another model on them. `about.jsonl` names the model of each line.
3. Prefer short successful requests. When the same request appears many times, keep the best few, so that one task does not outweigh the rest.
4. Keep `purpose` in balance: `chat` chooses actions, `verification` judges a result.
5. Set aside whole requests, not single lines, for testing: lines of one `turn` must stay on one side.
6. Convert the messages with the chat template of the model that is trained, and check the longest line against its context.
"""

def older():
    """Requests from before these records: what the history still holds of them is brought over once, with their verdicts."""
    mark=ROOT/"older.json"
    if mark.exists():return
    ROOT.mkdir(parents=True,exist_ok=True);put(mark,dict(at=time.time()));c=database()
    if c is None:return
    from contextlib import closing
    usage={}
    try:
        with closing(sqlite3.connect("file:"+(HOME/"Logs"/"usage-metrics.sqlite3").as_posix()+"?mode=ro",uri=True,timeout=3)) as m:
            for turn,stamp,kind,data in m.execute("SELECT turn,stamp,kind,metadata FROM events WHERE stamp>? AND kind IN ('usage','model_route','model_served')",(time.time()-7*86400,)):usage.setdefault(turn,[]).append((stamp,"note",json.dumps(dict(json.loads(data),what=kind))))
    except sqlite3.Error:pass
    with closing(c):
        for turn, in c.execute("SELECT DISTINCT turn FROM agent_events WHERE kind='configuration'").fetchall():
            events=c.execute("SELECT stamp,kind,payload FROM agent_events WHERE turn=? ORDER BY id",(turn,)).fetchall();user=next((json.loads(p) for _,k,p in events if k=="user"),None)
            if not user or not re.fullmatch(r"[0-9a-f]{32}",turn) or find(turn):continue
            begun=events[0][0];place=ROOT/time.strftime("%Y%m%d",time.localtime(begun))/(time.strftime("%H%M%S-",time.localtime(begun))+turn);about=next((json.loads(p) for _,k,p in events if k=="configuration"),{})
            now=dict(place=place,private=[],seen=set(),file=None);_line(now,0,"begin",_clean(dict(about,turn=turn,stamp=begun,goal=user.get("text"),older=True),now))
            for stamp,kind,data in sorted(events+usage.get(turn,[]),key=lambda e:e[0]):
                try:value=json.loads(data)
                except ValueError:continue
                if kind=="tool_call":value.pop("schema",None)
                _line(now,round(max(0,stamp-begun),3),kind,_clean(value,now))
            now["file"].close();rated=c.execute("SELECT rating,method FROM task_results WHERE turn=?",(turn,)).fetchone();said={}
            if rated and rated[0] is not None:said=dict(worked=bool(rated[0]),way=dict(id=rated[1]) if rated[1] else None)
            for worked,kinds,scope,note_ in c.execute("SELECT worked,kinds,scope,note FROM task_feedback WHERE turn=? ORDER BY stamp",(turn,)):said.update(worked=said.get("worked",bool(worked)),kinds=json.loads(kinds),scope=scope,note=note_)
            if said:put(place/"verdict.json",dict(said,at=begun))
            close(place)
        for ident,turn,names in c.execute("SELECT id,turn,pictures FROM task_feedback WHERE pictures!='[]' ORDER BY stamp").fetchall():
            place=find(turn) if re.fullmatch(r"[0-9a-f]{32}",turn) else None
            if place and not read(place/"verdict.json").get("pictures"):verdict(turn,worked=read(place/"verdict.json").get("worked"),pictures=[str(HOME/"Feedback"/ident/n) for n in json.loads(names)])

def main():
    given=sys.argv[1:]
    try:
        what=given[0]
        if what=="--list":out=listing()
        elif what=="--view":out=view(given[1])
        elif what=="--part":out=dict(text=part(rows(find(given[1])),given[2],given[3]))
        elif what=="--compare":out=compare(given[1],given[2])
        elif what=="--training":out=training(given[1])
        elif what=="--export":out=export(given[1],given[2:])
        else:out=dict(missing=True)
    except (OSError,ValueError,KeyError,IndexError,TypeError,AttributeError,sqlite3.Error) as exc:out=dict(problem=type(exc).__name__)
    sys.stdout.reconfigure(encoding="utf-8");print(json.dumps(out,ensure_ascii=False))
if __name__=="__main__":main()
