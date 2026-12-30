# User-facing text must use translation keys only, including English. Edit language resources first.
"""What the models cost and how well they did, for each model, conversation and request. It only reads what Yak has stored on this computer.

usage_report.py [--days N]   prints one JSON object. 0 days means everything that is stored."""
import argparse,hashlib,json,os,sqlite3,sys,time
from contextlib import closing
from pathlib import Path
HOME=Path(os.environ["LOCALAPPDATA"])/"HeyYak"

def open_read(path):
    return closing(sqlite3.connect("file:"+str(path).replace("\\","/")+"?mode=ro",uri=True,timeout=3))

def number(value):return value if type(value) in (int,float) and value>=0 else 0

def blank():return dict(calls=0,input_tokens=0,cached_tokens=0,output_tokens=0,reasoning_tokens=0,cost=0.0,cost_unknown=0,model_seconds=0.0)

def add(group,item):
    for key in ("input_tokens","cached_tokens","output_tokens","reasoning_tokens"):group[key]+=number(item.get(key))
    group["calls"]+=1;group["cost"]+=number(item.get("cost_usd"))
    if type(item.get("cost_usd")) not in (int,float):group["cost_unknown"]+=1

def lines(path):
    try:text=path.read_text(encoding="utf-8")
    except OSError:return []
    out=[]
    for line in text.splitlines():
        try:row=json.loads(line)
        except ValueError:continue
        if isinstance(row,dict):out.append(row)
    return out

def report(days):
    since=time.time()-days*86400 if days else 0
    turns={};phases={}
    path=HOME/"Logs"/"usage-metrics.sqlite3"
    if path.is_file():
        with open_read(path) as store:
            rows=store.execute("SELECT stamp,conversation,turn,kind,metadata FROM events WHERE stamp>=? AND turn IS NOT NULL AND kind IN ('usage','model_route') ORDER BY stamp,rowid",(since,)).fetchall()
        for stamp,conversation,turn,kind,raw in rows:
            try:item=json.loads(raw)
            except (TypeError,ValueError):continue
            row=turns.setdefault(turn,dict(turn=turn,conversation=conversation or "",time=stamp,route="",models={}))
            if kind=="model_route":row.update(route=str(item.get("model") or "?"),asked=stamp);continue
            model=row["route"] or "?"
            group=row["models"].setdefault(model,blank())
            # From the request to the report of its cost, so the way over the network is included.
            if row.get("asked"):group["model_seconds"]+=min(300,max(0,stamp-row.pop("asked")))
            add(group,item);phase=phases.setdefault(str(item.get("phase") or "chat"),blank());add(phase,item)
    texts={};titles={};results={}
    path=HOME/"memory.sqlite3"
    if path.is_file():
        with open_read(path) as store:
            def rows(query,*values):
                try:return store.execute(query,values).fetchall()
                except sqlite3.Error:return []
            for turn,raw in rows("SELECT turn,payload FROM agent_events WHERE kind='user' AND stamp>=?",since):
                try:texts[turn]=" ".join(str(json.loads(raw).get("text") or "").split())[:200]
                except (ValueError,AttributeError):continue
            for conversation,title in rows("SELECT conversation,title FROM conversation_index"):titles[conversation]=title
            for turn,program,title,result,calls,duration in rows("SELECT turn,program,title,result,calls,duration_ms FROM task_results WHERE stamp>=?",since):
                results[turn]=dict(program=program,title=title,result=result,duration=duration/1000)
    models={};conversations={};prompts=[]
    for turn,row in turns.items():
        used={m:g for m,g in row["models"].items() if g["calls"]}
        if not used:continue
        known=results.get(turn,{});talk_id=hashlib.sha256(row["conversation"].encode()).hexdigest()[:12];text=texts.get(turn) or known.get("title") or "";whole=known.get("duration",0)
        talk=conversations.setdefault(row["conversation"],dict(blank(),talk=talk_id,name=titles.get(row["conversation"]) or text,requests=0,models=[],time=row["time"]))
        talk["requests"]+=1;talk["time"]=row["time"]
        if not talk["name"]:talk["name"]=text
        for model,group in used.items():
            total=models.setdefault(model,dict(blank(),requests=0,seconds=0.0,timed=0,model_timed=0.0))
            for key,value in group.items():total[key]+=value;talk[key]+=value
            total["requests"]+=1
            if whole:total["seconds"]+=whole;total["timed"]+=1;total["model_timed"]+=min(whole,group["model_seconds"])
            if model not in talk["models"]:talk["models"].append(model)
            prompts.append(dict(group,talk=talk_id,text=text,model=model,conversation=talk["name"],time=row["time"],seconds=whole,result=known.get("result","")))
    # Only the examination knows from the programs themselves whether a task succeeded.
    exam={}
    for row in lines(HOME/"exam-tasks.jsonl"):
        try:stamp=time.mktime(time.strptime(row["time"],"%Y-%m-%d %H:%M"))
        except (KeyError,ValueError):continue
        if stamp<since or str(row.get("cause","")).startswith(("disturbed","environment")):continue
        if not row.get("passed") and (row.get("verdict") or str(row.get("cause","")).split(" ")[0]) in ("yak","program","practice"):continue # A failure of Yak or of a program says nothing about the model.
        area=exam.setdefault(str(row.get("model")),{}).setdefault(str(row.get("area")),[0,0,0.0,0.0])
        area[0]+=bool(row.get("passed"));area[1]+=1;area[2]+=number(row.get("cost"));area[3]+=number(row.get("seconds"))
    out=[]
    for model in dict.fromkeys(list(models)+list(exam)):
        group=models.get(model) or dict(blank(),requests=0,seconds=0.0,timed=0,model_timed=0.0);areas=exam.get(model,{})
        passed=sum(a[0] for a in areas.values());tried=sum(a[1] for a in areas.values())
        rate=lambda a:a[0]/a[1]
        out.append(dict(group,model=model,cost_each=group["cost"]/max(1,group["requests"]),seconds_each=group["seconds"]/max(1,group["timed"]),
            waiting=round(100*group["model_timed"]/group["seconds"]) if group["seconds"] else 0,passed=passed,tried=tried,failed=tried-passed,
            cost_success=sum(a[2] for a in areas.values())/passed if passed else 0,
            strong=[a for a,v in areas.items() if rate(v)>=.9],weak=[a for a,v in sorted(areas.items(),key=lambda x:rate(x[1])) if rate(v)<.9]))
    out.sort(key=lambda m:-m["cost"])
    # A recommendation needs evidence: at least 20 counted tasks. Reliability comes first, then the price of a success.
    ready=[m for m in out if m["tried"]>=20];best=max(ready,key=lambda m:(round(m["passed"]/m["tried"],2),-m["cost_success"]))["model"] if ready else ""
    talks=sorted(conversations.values(),key=lambda c:-c["cost"])[:100];prompts.sort(key=lambda p:-p["cost"])
    whole=blank()
    for m in models.values():
        for key in whole:whole[key]+=m[key]
    return dict(total=dict(whole,requests=len({p for p,r in turns.items() if any(g["calls"] for g in r["models"].values())})),best=best,models=out,conversations=talks,prompts=prompts[:1000],
        phases=[dict(g,phase=k) for k,g in sorted(phases.items(),key=lambda x:-x[1]["cost"])])

if __name__=="__main__":
    sys.stdout.reconfigure(encoding="utf-8");ap=argparse.ArgumentParser();ap.add_argument("--days",type=int,default=0)
    print(json.dumps(report(max(0,ap.parse_args().days)),ensure_ascii=False))
