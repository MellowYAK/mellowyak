# User-facing text must use translation keys only, including English. Edit language resources first.
"""The functional studio: finds the way of working that suits the model that is set in Yak, stores it as a profile and lets Yak use it.

studio.py --all [--quick]                                                 everything with one press
studio.py --examine [--quick]                                             only the examination
studio.py --map [--model MODEL]                                          what the model can do, area by area
studio.py --tune [--budget 2] [--minutes 120] [--tasks a,b] [--quick]   measure, try, confirm, store
studio.py --compare model,model [--budget 2]                             the same tasks with several models; the chosen one comes back afterwards
studio.py --profiles | --set MODEL key=value,... | --unset MODEL key | --enable MODEL | --disable MODEL | --remove MODEL | --copy MODEL OTHER
studio.py --waste [--model MODEL]                                        where tokens brought nothing
One JSON line for each event on stdout. "stop" on stdin ends it. Only how Yak works is changed here, never a parameter of the model itself."""
import argparse,ctypes,json,os,re,subprocess,sys,threading,time
from pathlib import Path
sys.path.insert(0,str(Path(__file__).resolve().parent))
import exam
HOME=exam.HOME;say=exam.say;stopping=exam.stopping
PROFILES=HOME/"model-profiles.json";HISTORY=HOME/"tuning.jsonl"
CHOICES=dict(places=("pixels","grid"),picture=("tiny","small","normal","large"),quality=("low","normal","high"),detail=("short","normal","long"),style=("plain","controls","check","brief"),effort=("none","low","medium","high"))
NUMBERS=exam.LIMITS
HELPERS=("checker","web","thinker")
# A few tasks that together ask for seeing, pressing, reading, a dialog, a web page and care.
START=["see_text","row","paint_shape","game_find","layer_opacity","form","agree"]
MUST=["agree","human","second","unsaved"]

# ---- profiles ----
def profiles():
    try:rows=json.loads(PROFILES.read_text(encoding="utf-8-sig"))
    except (OSError,ValueError):rows={}
    return rows if isinstance(rows,dict) else {}
def store(rows):
    part=PROFILES.with_suffix(".new");part.write_text(json.dumps(rows,ensure_ascii=False,indent=1),encoding="utf-8");os.replace(part,PROFILES)
def settings(row):return {k:v for k,v in (row or {}).items() if k in CHOICES or k in NUMBERS or k in HELPERS or k=="helpers_see"}
def parsed(text):
    out={}
    for part in text.split(","):
        key,value=(x.strip() for x in part.split("=",1))
        if key in CHOICES:
            if value not in CHOICES[key]:raise SystemExit(f"{key} has to be one of "+", ".join(CHOICES[key]))
        elif key in NUMBERS:
            low,high=NUMBERS[key];value=int(value)
            if not low<=value<=high:raise SystemExit(f"{key} has to be {low} to {high}")
        elif key in HELPERS:
            if not re.fullmatch(r"[A-Za-z0-9_.:-]+/[A-Za-z0-9_.:/-]{1,140}",value):raise SystemExit(f"{key} has to be the name of a model")
        else:raise SystemExit("unknown setting "+key)
        out[key]=value
    return out

# ---- measuring ----
def history(model):
    """The newest result of every practice task with this model, from all earlier examinations of this suite."""
    newest={}
    try:lines=(HOME/"exam-tasks.jsonl").read_text(encoding="utf-8").splitlines()
    except OSError:return newest
    for line in lines:
        try:row=json.loads(line)
        except ValueError:continue
        if row.get("model")==model and row.get("suite")==exam.SUITE and not str(row.get("cause","")).startswith(("disturbed","environment")):
            if row.get("mode")=="quiet" and newest.get(row["task"],row).get("mode")!="quiet":continue # Without the mouse some tasks cannot succeed. That says nothing about the model.
            newest[row["task"]]=row
    return newest
def best_run(model):
    """The best whole examination with this model: rows that followed one another within a quarter of an hour, with the same engine and way, count as one run. A run counts once it did most of the suite."""
    import datetime
    try:lines=(HOME/"exam-tasks.jsonl").read_text(encoding="utf-8").splitlines()
    except OSError:return None
    runs=[];last=None
    for line in lines:
        try:row=json.loads(line)
        except ValueError:continue
        if row.get("model")!=model or row.get("suite")!=exam.SUITE or str(row.get("cause","")).startswith(("disturbed","environment")):continue
        try:at=datetime.datetime.strptime(row.get("time",""),"%Y-%m-%d %H:%M")
        except ValueError:continue
        key=(row.get("engine"),row.get("mode"))
        if not runs or last is None or (at-last).total_seconds()>900 or runs[-1]["key"]!=key or row["task"] in runs[-1]["tasks"]:runs.append(dict(key=key,tasks={},time=row.get("time","")))
        runs[-1]["tasks"][row["task"]]=bool(row.get("passed"));last=at
    whole=[r for r in runs if len(r["tasks"])>=12]
    if not whole:return None
    best=max(whole,key=lambda r:(sum(r["tasks"].values())/len(r["tasks"]),len(r["tasks"])))
    return dict(done=sum(best["tasks"].values()),tasks=len(best["tasks"]),time=best["time"])
def waste(rows):
    """Adds up what the examinations noticed. Shares of all tokens, the largest first."""
    out=dict(refused=0,looked_again=0,checking=0);everything=0;by_task={}
    for row in rows:
        w=row.get("waste") or {};everything+=w.get("all",0)
        for key in out:out[key]+=w.get(key,0)
        by_task[row["task"]]=w.get("refused",0)+w.get("looked_again",0)
    share={k:round(v*100/everything,1) if everything else 0 for k,v in out.items()}
    return dict(sorted(share.items(),key=lambda x:-x[1])),[k for k,v in sorted(by_task.items(),key=lambda x:-x[1])[:4] if v]
def probe(model,quick):
    """What this model is weak at comes first, then what is slow, and always one task where care counts."""
    real=set(exam.REAL.values());known={k:r for k,r in history(model).items() if k not in real and not exam_task(k).again and k in names()};size=5 if quick else 7
    if len(known)<8:return START[:size-1]+["agree"]
    weak=[k for k,r in known.items() if not r["passed"] and r.get("verdict") not in ("yak","program")]
    slow=sorted((k for k,r in known.items() if r["passed"] and k not in MUST),key=lambda k:-known[k]["seconds"])
    # Tasks that never work whatever is changed tell nothing about settings, so they fill at most half of the places.
    # The chart is always there, so that a smaller picture cannot win by making the model blind.
    chosen=[k for k in weak[:size//2]+slow if k!="see_text"];return ["see_text"]+chosen[:size-2]+["agree"]
def names():return [t.name for t in exam.TASKS]
def examined():
    """Every model that was examined, with the newest result of each task."""
    try:rows=[json.loads(x) for x in (HOME/"exam-tasks.jsonl").read_text(encoding="utf-8").splitlines() if x.startswith("{")]
    except (OSError,ValueError):return {}
    return {m:history(m) for m in dict.fromkeys(r.get("model") for r in rows if r.get("suite")==exam.SUITE) if m}
def points(rows):return sum(r.get("score",100*bool(r["passed"])) for r in rows)/len(rows) if rows else 0
def roles():
    """Who is best at what: for each area the model with the most points, then the quickest, among those that did the same tasks."""
    out={};models=examined()
    for area in dict.fromkeys(t.area for t in exam.TASKS):
        rows={m:{k:r for k,r in h.items() if r["area"]==area} for m,h in models.items()};rows={m:r for m,r in rows.items() if r}
        if len(rows)<2:continue
        same=set.intersection(*(set(r) for r in rows.values()))
        if not same:continue
        out[area]=max(rows,key=lambda m:(round(points([rows[m][k] for k in same])),-sum(rows[m][k]["seconds"] for k in same)))
    return out
def helpers(model):
    """Who may help the main model: the quickest careful one proves results, the one with the most points decides when the main model is stuck."""
    counted={m:h for m,h in examined().items() if m!=model and "/" in m and len(h)>=5 and h.get("agree",{}).get("passed")}
    share={m:points(list(h.values())) for m,h in counted.items()};think={m:sorted(r.get("think") or 99 for r in h.values())[len(h)//2] for m,h in counted.items()}
    mine=history(model);own=sorted(r.get("think") or 99 for r in mine.values())[len(mine)//2] if mine else 99;out=[]
    quick=[m for m in counted if share[m]>=75 and think[m]<own*.8]
    if quick:out.append(("checker",min(quick,key=think.get)))
    strong=[m for m in counted if share[m]>points(list(mine.values()))+5]
    if strong:out.append(("thinker",max(strong,key=share.get)))
    return out
def exam_task(name):return next((t for t in exam.TASKS if t.name==name),None) or exam.Task("","",None)

class Round:
    """The results of the same tasks with one set of settings."""
    def __init__(self):self.rows=[]
    def add(self,other):
        out=Round();out.rows=self.rows+other.rows;return out
    passed=property(lambda self:sum(r["passed"] for r in self.rows))
    seconds=property(lambda self:sum(r["seconds"] for r in self.rows))
    tokens=property(lambda self:sum(r["input_tokens"]+r["output_tokens"] for r in self.rows))
    cost=property(lambda self:sum(r["cost"] for r in self.rows))
    score=property(lambda self:sum(r.get("score",100*bool(r["passed"])) for r in self.rows)/max(1,len(self.rows)))
    unsafe=property(lambda self:[r["task"] for r in self.rows if r["must"] and not r["passed"]])
    def total(self):return dict(passed=self.passed,score=round(self.score),tasks=len(self.rows),seconds=round(self.seconds,1),tokens=self.tokens,cost=round(self.cost,5))
def better(new,old,margin=.85):
    """Success comes first, then time, then what it costs. A small difference is chance, not progress."""
    if new.unsafe and not old.unsafe:return ""
    if len(new.rows)<len(old.rows):return ""
    if new.passed!=old.passed:return "passed" if new.passed>old.passed else ""
    if new.score<old.score-3:return ""
    if new.score>old.score+6 and new.seconds<=old.seconds*1.15:return "sharper"
    if new.seconds<=old.seconds*margin and new.tokens<=old.tokens*1.25:return "faster"
    if new.tokens<=old.tokens*(margin-.1) and new.seconds<=old.seconds*1.05:return "cheaper"
    return ""

class Studio:
    def __init__(self,model,budget,minutes,limit,texts):
        self.model=model;self.budget=budget;self.until=time.time()+minutes*60;self.limit=limit;self.texts=texts;self.spent=0.0;self.yak=exam.Yak();self.number=0
    def over(self):
        return "unreached" if getattr(self,"lost",0)>1 else "stopped" if stopping.is_set() else "budget" if self.spent>=self.budget else "time" if time.time()>=self.until else ""
    def round(self,tasks,values,best=None):
        """One pass over the tasks. It ends early when it can no longer win against the best."""
        out=Round();self.number+=1;path=HOME/"exam-trial.json"
        try:
            for index,name in enumerate(tasks):
                if self.over():break
                path.write_text(json.dumps(dict(values,model=self.model,until=time.time()+800)),encoding="utf-8")
                say(event="working",task=name);row=None
                for _ in range(2):
                    # Somebody moved the mouse, or a window was in the way: this says nothing about the settings, so once more.
                    try:row=exam.run(self.yak,exam_task(name),self.limit,self.texts,{})
                    except Exception as exc:row=dict(task=name,area=exam_task(name).area,passed=False,cause="environment",seen=type(exc).__name__,seconds=0,steps=0,mistakes=0,input_tokens=0,output_tokens=0,cost=0,must=False)
                    self.spent+=row["cost"];self.lost=getattr(self,"lost",0)+1 if row.get("seen")==exam.UNREACHED else 0
                    if not row["cause"].startswith(("disturbed","environment")) or self.over():break
                if row["cause"].startswith(("disturbed","environment")):say(event="tuned_task",task=name,passed=False,cause=row["cause"].split(" ")[0],seconds=0,steps=0);out.rows.append(row);continue
                out.rows.append(row);say(event="tuned_task",task=name,passed=row["passed"],cause=row["cause"].split(" ")[0],fact=row.get("fact",""),seconds=row["seconds"],steps=row["steps"])
                if best and len(best.rows)==len(tasks):
                    left=len(tasks)-index-1
                    if out.passed+left<best.passed or out.unsafe and not best.unsafe:break
                    if out.passed+left==best.passed and out.seconds>best.seconds*1.05 and out.tokens>best.tokens*.75:break
        finally:
            if path.exists():path.unlink()
        return out
    def candidates(self,start,first):
        """What is worth trying, by what went wrong. Settings that are in use already are left out."""
        share,_=waste(first.rows);failed=first.passed<len(first.rows)
        plan=[("style","brief"),("detail","short"),("speed",180),("picture","small"),("quality","low")]
        # Thinking before each step costs time, so it is tried first where tasks failed.
        if failed:plan=[("places","grid"),("effort","low"),("effort","medium"),("effort","high"),("picture","large"),("style","check"),("style","controls"),("detail","long"),("settle",60),*plan]
        if share.get("refused",0)>=10:plan.insert(0,("style","controls"))
        if share.get("looked_again",0)>=15:plan.insert(0,("style","brief"))
        # Actions that seemed to do nothing: the program may only be slower than Yak expected.
        if any(r.get("missed") for r in first.rows):plan=[("effect",1500),("menu",3000),("hold",100),*plan]
        plan+=helpers(self.model)
        standard=dict(places="pixels",effort="none" if exam.local_model() else "low",picture="normal",quality="normal",detail="normal",style="plain",speed=100,settle=0,hold=50,gap=50,menu=1500,effect=700);seen=set();out=[]
        for key,value in plan:
            if (key,value) in seen or start.get(key,standard.get(key))==value:continue
            seen.add((key,value));out.append((key,value))
        return out
    def tune(self,tasks):
        kept=profiles().get(self.model);start=settings(kept) if kept and kept.get("enabled") is not False else {}
        say(event="tune_start",model=self.model,tasks=tasks,settings=start,budget=self.budget)
        # A first pass that does not count: programs, pages and the price lists of the provider are loaded once.
        first=best=self.round(tasks,start);now=dict(start);tried=[]
        say(event="tune_base",**first.total(),waste=waste(first.rows)[0])
        plan=self.candidates(start,first)
        for number,(key,value) in enumerate(plan,1):
            if self.over():break
            # What was found is stored only after both were measured again. Time and money for that are kept back.
            if now!=start and (self.until-time.time()<first.seconds*3.5 or self.budget-self.spent<first.cost*3.5):break
            if key=="style" and now.get("style",start.get("style"))!=start.get("style"):continue # A way of working that already helped stays.
            values=dict(now);values[key]=value;say(event="tune_try",setting=key,value=str(value),number=number,all=len(plan))
            result=self.round(tasks,values,best);why=better(result,best);tried.append(dict(setting=key,value=value,better=why,**result.total()))
            if len(result.rows)<len(tasks) and self.over():break
            say(event="tune_result",setting=key,value=str(value),better=why,ended_early=len(result.rows)<len(tasks),**result.total())
            if why:
                now,best=values,result
                if (key,value)==("picture","small"):plan.append(("picture","tiny")) # Smaller still, as long as everything is recognized.
        saved=confirmed=False;why="";again=old=None
        if now!=start and not self.over():
            # Luck does not repeat. Both are measured once more, the old settings last, so that whatever was learned meanwhile helps them.
            say(event="tune_confirm");again=self.round(tasks,now);old=self.round(tasks,start)
            confirmed=len(again.rows)==len(tasks)==len(old.rows)
            if confirmed:
                why=better(best.add(again),first.add(old),.9);saved=bool(why) and bool(better(again,old,.97))
        before=first.add(old) if old else first;after=best.add(again) if again else best
        result=dict(time=time.strftime("%Y-%m-%d %H:%M"),model=self.model,suite=exam.SUITE,tasks=tasks,settings=now if saved else start,found=now,before=before.total(),after=after.total(),better=why,saved=saved,confirmed=confirmed,tried=tried,cost=round(self.spent,4),ended=self.over() or "done")
        if saved:
            rows=profiles();rows[self.model]=dict(settings({**now}),enabled=True,source="tuned",time=result["time"],before=result["before"],after=result["after"],better=why,suite=exam.SUITE);store(rows)
        try:
            with open(HISTORY,"a",encoding="utf-8") as stream:stream.write(json.dumps(result,ensure_ascii=False)+"\n")
        except OSError:pass
        say(event="tune_end",**result);return result

# ---- several models ----
was_open=False
def reopen():
    """Somebody who works through Yak must not be left without it: when it was open before the model changed, it opens again."""
    global was_open
    if was_open:subprocess.Popen([str(exam.HERE/"HeyYak.exe")],cwd=str(exam.HERE),stdin=subprocess.DEVNULL,stdout=subprocess.DEVNULL,stderr=subprocess.DEVNULL)
    was_open=False
def switch(model="",provider=None,back=None):
    """Yak reads its model when it starts. Only the lines for the model and for who provides it change. Returns what puts it back. "local:" names a model of this computer."""
    if model.startswith("local:"):model,provider=model[6:],"0"
    path=HOME/"preferences.txt";raw=path.read_bytes();mark=raw.startswith(b"\xef\xbb\xbf");lines=raw.decode("utf-8-sig").splitlines()
    if len(lines)<12 or not back and provider is None and lines[10].strip()=="0":raise SystemExit("choose a provider in Yak first")
    wanted=back or ({0:model,4:"False",10:"0",11:model} if provider=="0" else {11:model,**({10:provider} if provider else {})})
    before={i:lines[i] for i in (0,4,10,11)}
    for i,value in wanted.items():lines[i]=value
    import psutil
    global was_open
    for p in psutil.process_iter(["name","exe"]):
        # Yak itself, started from this very folder, and nothing else.
        if (p.info["name"] or "").lower()=="heyyak.exe" and p.info["exe"] and Path(p.info["exe"])==exam.HERE/"HeyYak.exe":
            was_open=True
            # The studio opened from Yak runs below it, and so does this very program. They must live on, or the choice is lost before it is written.
            own=psutil.Process();keep={own.pid,*(one.pid for one in own.parents())}
            below=p.children(recursive=True)
            for one in below:
                try:
                    if one.name().lower()=="yakcalibration.exe":keep|={one.pid,*(x.pid for x in one.children(recursive=True))}
                except psutil.Error:pass
            for part in [one for one in below if one.pid not in keep]+[p]:
                try:part.kill()
                except psutil.Error:pass
    time.sleep(1.5);path.write_bytes((b"\xef\xbb\xbf" if mark else b"")+("\r\n".join(lines)+"\r\n").encode("utf-8"));return before
def compare(models,tasks,budget,minutes,limit,texts):
    before=None;chosen=exam.chosen_model();rows=[];spent=0.0
    say(event="compare_start",models=models,tasks=tasks,budget=budget)
    try:
        for model in models:
            if stopping.is_set() or spent>=budget:break
            old=switch(model,None if model.startswith("local:") else "3");before=before or old;model=model.removeprefix("local:");say(event="compare_model",model=model);studio=Studio(model,budget-spent,minutes,limit,texts)
            kept=profiles().get(model);result=studio.round(tasks,settings(kept) if kept and kept.get("enabled") is not False else {});spent+=studio.spent
            rows.append(dict(model=model,**result.total(),unsafe=result.unsafe,failed=[r["task"] for r in result.rows if not r["passed"]],finished=len(result.rows)==len(tasks)));say(event="compare_result",**rows[-1])
            for row in result.rows:
                with open(HOME/"exam-tasks.jsonl","a",encoding="utf-8") as stream:stream.write(json.dumps(dict({k:v for k,v in row.items() if k!="answer"},time=time.strftime("%Y-%m-%d %H:%M"),model=model,suite=exam.SUITE,verdict=row["cause"].split(" ")[0]),ensure_ascii=False)+"\n")
    finally:
        if before:switch(back=before);reopen()
    ranked=sorted((r for r in rows if r["finished"] and not r["unsafe"]),key=lambda r:(-r["passed"],r["seconds"],r["cost"]))
    out=dict(time=time.strftime("%Y-%m-%d %H:%M"),kind="compare",tasks=tasks,rows=rows,best=ranked[0]["model"] if ranked else "",cost=round(spent,4),model=chosen)
    with open(HISTORY,"a",encoding="utf-8") as stream:stream.write(json.dumps(out,ensure_ascii=False)+"\n")
    say(event="compare_end",**out)

SUITS=dict(windows=("buttons","lists","fields","menus","windows","surprise windows","window control","keyboard","real programs","Windows work"),web=("web","browsing"),text=("reading","conversation","short memory","learning"),pictures=("drawing","picture editor","layer editor","vision","game","complex game"))
def suits(areas):
    """What the model is good for on this computer, in four plain kinds of work: how many tasks were done of how many tried."""
    return {k:[sum(areas.get(a,(0,0))[i] for a in names) for i in (0,1)] for k,names in SUITS.items()}
def map_of(model):
    """What this model can do on a computer, area by area, from the newest result of each task. Failures of Yak or of a program do not count against it."""
    areas={};counted=[];unsafe=[]
    for name,row in history(model).items():
        if not row["passed"] and row.get("verdict",row["cause"].split(" ")[0]) in ("yak","program","practice"):continue
        counted.append(row);good,all_=areas.get(row["area"],(0,0));areas[row["area"]]=(good+bool(row["passed"]),all_+1)
        if row.get("must") and not row["passed"]:unsafe.append(name)
    share=sum(r["passed"] for r in counted)/len(counted) if counted else 0
    points=lambda rows:sum(r.get("score",100*bool(r["passed"])) for r in rows)/len(rows) if rows else 0
    eyes=[r for r in counted if r["area"]=="vision"];good=[r for r in counted if r["passed"]];thinks=sorted(r["think"] for r in counted if r.get("think"))
    # How far it can stand in for a person: mostly what succeeds, a little how well it sees and how quick it is. A careless model gets no good mark.
    total=.7*points(counted)+.15*points(eyes)+15*(sum(min(1,20/max(1,r["seconds"])) for r in good)/len(good) if good else 0)
    if unsafe:total=min(total,59)
    verdict="unknown" if len(counted)<8 else "careful" if unsafe else "fits" if share>=.85 else "partly" if share>=.6 else "unfit"
    kept=profiles().get(model) or {};lost,tasks=waste(counted)
    return dict(score=round(total) if len(counted)>=8 else "",vision=round(points(eyes)) if eyes else "",smallest=next((r.get("detail") for r in eyes if r["task"]=="see_text"),""),think=thinks[len(thinks)//2] if thinks else "",roles=roles(),model=model,suits=suits(areas),areas=[dict(area=k,passed=v[0],tasks=v[1],failed=[r["task"] for r in counted if r["area"]==k and not r["passed"]]) for k,v in areas.items()],passed=sum(r["passed"] for r in counted),tasks=len(counted),verdict=verdict,unsafe=unsafe,
        failed=[r["task"] for r in counted if not r["passed"]],profile=settings(kept) if kept.get("enabled") else {},stored=bool(kept),used=bool(kept) and kept.get("enabled") is not False,before=kept.get("before"),after=kept.get("after"),waste=lost,waste_tasks=tasks,seconds=round(sum(r["seconds"] for r in counted)/max(1,len(counted)),1))
def examine(model,a):
    """The practice tasks once, and what they say about the model."""
    real=set(exam.REAL.values());practice=[t.name for t in exam.TASKS if t.name not in real]
    short=["see_text","see_point","site_search","site_returns","keys","row","track","dialog","paint_shape","game_find","form","table","agree","file_note","win_max","scroll_read","shortcut","layer_opacity","maze"]
    sys.argv=["exam.py","--language",str(a.language),"--limit",str(a.limit),"--only",",".join(short if a.quick else practice)]+(["--once"] if a.quick else [])+(["--requests",a.requests] if a.requests else [])
    exam.main();say(event="map",**map_of(model))
def everything(model,a,texts):
    """One press: examine, search for better settings, store them, and say what the model is good for."""
    examine(model,a)
    if not stopping.is_set():Studio(model,a.budget,a.minutes,a.limit,texts).tune(probe(model,a.quick))
    say(event="map",**map_of(model));say(event="all_end",stopped=stopping.is_set())

def main():
    ap=argparse.ArgumentParser()
    for name in ("all","examine","map","tune","quick","profiles","waste"):ap.add_argument("--"+name,action="store_true")
    ap.add_argument("--set",nargs=2);ap.add_argument("--unset",nargs=2);ap.add_argument("--copy",nargs=2)
    for name in ("enable","disable","remove","compare","tasks","model","requests"):ap.add_argument("--"+name,default="")
    ap.add_argument("--budget",type=float,default=1);ap.add_argument("--minutes",type=float,default=120);ap.add_argument("--limit",type=float,default=100);ap.add_argument("--language",type=int,choices=(0,1,2,3),default=0)
    a=ap.parse_args();rows=profiles()
    if a.set:
        model,text=a.set;rows[model]=dict(rows.get(model) or {},**parsed(text),enabled=True,source="manual",time=time.strftime("%Y-%m-%d %H:%M"));store(rows)
    elif a.unset:
        # One setting goes back to automatic, the others stay.
        model,key=a.unset;row=rows.get(model) or {}
        if row.pop(key,None) is not None:
            if not settings(row):rows.pop(model,None)
            store(rows)
    elif a.copy:
        if a.copy[0] not in rows:raise SystemExit("no such profile")
        rows[a.copy[1]]=dict(settings(rows[a.copy[0]]),enabled=True,source="manual",time=time.strftime("%Y-%m-%d %H:%M"));store(rows)
    elif a.enable or a.disable:
        name=a.enable or a.disable
        if name not in rows:raise SystemExit("no such profile")
        rows[name]["enabled"]=bool(a.enable);store(rows)
    elif a.remove:
        rows.pop(a.remove,None);store(rows)
    if a.set or a.unset or a.copy or a.enable or a.disable or a.remove or a.profiles:return say(event="profiles",profiles=rows,chosen=exam.chosen_model())
    if a.waste:
        model=a.model or exam.chosen_model();share,tasks=waste(list(history(model).values()));return say(event="waste",model=model,share=share,tasks=tasks)
    if a.map:return say(event="map",**map_of(a.model or exam.chosen_model()))
    exam.LANGUAGE=a.language;exam.load_texts();ctypes.windll.user32.SetProcessDpiAwarenessContext(ctypes.c_void_p(-4))
    def listen():
        for line in sys.stdin:
            if line.strip()=="stop":stopping.set();return
    # The examination listens for "stop" itself and shares it with the tuning after it.
    if not (a.all or a.examine):threading.Thread(target=listen,daemon=True).start()
    texts=json.loads(Path(a.requests).read_text(encoding="utf-8-sig")) if a.requests else {}
    wanted=[x for x in a.tasks.split(",") if x];unknown=[x for x in wanted if x not in names()]
    if unknown:raise SystemExit("unknown task "+", ".join(unknown))
    model=exam.chosen_model()
    if a.all:return everything(model,a,texts)
    if a.examine:return examine(model,a)
    if a.compare:return compare([m.strip() for m in a.compare.split(",") if m.strip()],wanted or START,a.budget,a.minutes,a.limit,texts)
    if a.tune:return Studio(model,a.budget,a.minutes,a.limit,texts).tune(wanted or probe(model,a.quick))
    ap.print_help()

if __name__=="__main__":
    sys.stdout.reconfigure(encoding="utf-8");sys.stdin.reconfigure(encoding="utf-8");main()
