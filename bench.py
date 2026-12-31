# User-facing text must use translation keys only, including English. Edit language resources first.
"""One Yak step, measured the same way for every engine and every setting.

A real task sends the same rules and tools at every step, then a short record of what was done and the newest screen. The answer is one small JSON decision.
A cold step reads everything. A warm step should read only what is new. The time of a step is the mean over one task: one cold step and four warm ones."""
import json,random,statistics,time

VERSION=4
STEPS=5          # steps of one task: the first is cold, the others are warm
WROTE=64         # every answer is counted as this many tokens, so that a longer sentence does not look like a slower engine
THOUGHT=192      # the same for a model that always thinks before it answers
STABLE=9000      # about how many tokens stay the same, and how many are new in each step
FRESH=2500
WARM=3
VERBS=("Open","Save","Send","Find","Close","Print","Copy","Share","Move","Rename","Filter","Export")
THINGS=("report","letter","folder","picture","table","contact","meeting","invoice","message","page","list","record")
KINDS=("button","field","menu item","link","checkbox","tab","list item","combo box")

def line(dice,n):
    """One control as Yak lists it. About 25 tokens."""
    return f'{{"ref":"c{dice.randrange(1000,9999)}","kind":"{dice.choice(KINDS)}","name":"{dice.choice(VERBS)} {dice.choice(THINGS)} {n}","at":[{dice.randrange(20,1900)},{dice.randrange(20,1060)}]}}'
def tool(dice,n):
    return f'Tool {n}: {dice.choice(VERBS).lower()}_{dice.choice(THINGS)}_{n}. It works on one {dice.choice(THINGS)} in the window in front. Arguments: ref (text, from the newest screen), amount (whole number from 1 to {dice.randrange(5,90)}), wait (true or false). It fails when the {dice.choice(KINDS)} is not enabled. Use it only after the {dice.choice(THINGS)} is visible.'
def rules(mark,size):
    dice=random.Random(41)
    return f"Task {mark}. You operate the computer for a person. Choose one next action from the newest screen. Never guess a ref.\n"+"\n".join(tool(dice,n) for n in range(1,max(4,round(size*STABLE/70))))
def screen(number,size):
    """What is on the screen at this step, and the control that the step has to press."""
    dice=random.Random(700+number);rows=[line(dice,n) for n in range(1,max(8,round(size*FRESH/33)))]
    wanted=json.loads(dice.choice(rows[len(rows)//3:]));return "\n".join(rows),wanted
def messages(system,number,done,size):
    seen,wanted=screen(number,size)
    text="Steps done: "+("; ".join(done) or "none")+f".\nScreen {number}:\n{seen}\nThe person asked to press \"{wanted['name']}\" now. Answer only with JSON with these fields: action (press), ref (the ref of that control), name (its name), why (one short sentence), expect (one short sentence that says what will be visible afterwards)."
    return [dict(role="system",content=system),dict(role="user",content=text)],wanted
def parsed(text):
    try:row=json.loads(text);return row if isinstance(row,dict) else {}
    except (ValueError,TypeError):return {}

def step_of(cold,warm):return (cold+(STEPS-1)*warm)/STEPS
def expected(row):
    """The time of a step for a row that an earlier test measured, from its own reading and writing speed. Only an estimate, so that old and new rows share one scale."""
    read=max(.1,row.get("reading") or 0);write=(row.get("wrote") or WROTE)/max(.1,row.get("writing") or 0)
    warm=(FRESH*max(1,row.get("again") or 1) if row.get("kept",True) else STABLE+FRESH)/read
    return round(step_of((STABLE+FRESH)/read+write,warm+write)+(row.get("look") or 0),2)
def passed(row):
    """Whether the answers were good enough. The larger check decides where there is one."""
    return row["quality"]>=7 if row.get("quality") is not None else (row.get("right") or 0)>0
def order(row,value=None):
    """The one order of every list and every winner, the smallest first. An estimate from an earlier test stands before a real
    measurement only when it is clearly better, because a few percent are within what an estimate can be off."""
    value=row.get("step") if value is None else value
    # Half of the answers right and never looked at more closely: that stands behind everything that is known to answer well, however quick it is.
    return (not row.get("ok",True),not passed(row),row.get("quality") is None and row.get("right")==1,(value or 9999)*(1.08 if row.get("older") else 1))
def scaled(row,wrote=None):
    if row.get("bench")==VERSION or not row.get("ok") or not row.get("reading") or not row.get("writing"):return row
    row=dict(row,older=True,wrote=wrote or WROTE,quality=None if (wrote or WROTE)>WROTE else row.get("quality") or None); # The earlier questions cut a thinking model off, so their result says nothing.
    row["step"]=row["score"]=expected(row);return row

def one(answer,talk,system,number,done,size):
    """One request. Returns what it took: seconds to the first token, reading and writing speed, the share of the prompt that came from the cache."""
    body,wanted=messages(system,number,done,size);began=time.monotonic();reply=answer(talk,body,dict(response_format=dict(type="json_object")));whole=time.monotonic()-began
    t=reply.get("timings") or {};wrote=t.get("predicted_n") or 0;speed=t.get("predicted_per_second") or 0;read=t.get("prompt_per_second") or 0;fresh=t.get("prompt_n") or 0
    first=t.get("first_token_s") or (fresh/read if read else whole);kept=t.get("cache_n")
    if kept is None:kept=((reply.get("usage") or {}).get("prompt_tokens_details") or {}).get("cached_tokens")
    done.append(f"pressed {wanted['name']}")
    return dict(first=first,native=bool(t.get("first_token_s")),reading=read,fresh=fresh,writing=speed,wrote=wrote,kept=kept,whole=whole,right=str(parsed(reply["choices"][0]["message"]["content"]).get("ref",""))==wanted["ref"])

def measure(talk,answer,sees,stop,phase,look=None,pruned=None,short=False,warm=WARM,hot=lambda:None):
    """answer(talk,messages,form) gives one timed reply. pruned(row) says after the cold step whether the rest is worth the time."""
    size=.2 if short else 1;done=[];rows=[]
    phase("warming")
    talk.chat([dict(role="user",content='Answer only with JSON that has one field named result. One plus one.')],24,240,response_format=dict(type="json_object")) # Loading is not measured.
    system=rules(time.time_ns(),size)
    if stop():return None
    phase("reading",request=1);cold=one(answer,talk,system,1,done,size);hot()
    if pruned and pruned(dict(prompt_per_second=cold["reading"],predicted_per_second=cold["writing"])):return dict(ok=False,why="slow",right=0,step=9999,reading=round(cold["reading"],1),writing=0,look=0,bench=VERSION)
    if cold["whole"]>150:warm=1 # A very slow way is known well enough after one more step.
    for n in range(warm):
        if stop():return None
        if n and n==warm-1:
            # Between two steps Yak asks the model something small with other rules. A good setting still has the long beginning afterwards.
            phase("warming");talk.chat([dict(role="system",content="Decide whether the sentence is a task or talk."),dict(role="user",content='Sentence: "please go on". Answer only with JSON that has one field named result.')],24,120,response_format=dict(type="json_object"))
        phase("step",request=n+2);rows.append(one(answer,talk,system,n+2,done,size));hot()
    if stop():return None
    whole=cold["fresh"]+(cold["kept"] or 0)
    for r in rows:
        # An engine that does not tell what it kept shows it by the time to its first word.
        r["share"]=min(1,(r["kept"] or 0)/max(1,(r["kept"] or 0)+r["fresh"])) if r["kept"] is not None else max(0,1-r["first"]/max(.001,cold["first"]))
    everything=[cold,*rows];wrote=THOUGHT if statistics.median(r["wrote"] for r in everything)>110 else WROTE
    for r in everything:r["seconds"]=r["first"]+(wrote/r["writing"] if r["writing"] else max(0,r["whole"]-r["first"]))
    times=[r["seconds"] for r in rows];plain=times[:-1] if len(times)>2 else times
    out=dict(ok=True,why="",bench=VERSION,wrote=wrote,right=2 if all(r["right"] for r in everything) else 1 if sum(r["right"] for r in everything)*2>=len(everything) else 0)
    out["reading"]=round(cold["reading"] or whole/max(.001,cold["first"]),1)
    spent=sum(r["wrote"]/r["writing"] for r in everything if r["writing"]);out["writing"]=round(sum(r["wrote"] for r in everything if r["writing"])/spent,1) if spent else 0
    out.update(cold=round(cold["seconds"],2),warm=round(statistics.mean(times),2),cached=round(statistics.mean(r["share"] for r in rows),2),lost=len(rows)>2 and rows[-1]["share"]<.5*max(r["share"] for r in rows[:-1]),kept=rows[0]["share"]>.3,first_word=round(statistics.median(r["first"] for r in rows),3),estimated=not all(r["native"] for r in rows),look=0)
    out["cv"]=round(statistics.stdev(plain)/max(.001,statistics.mean(plain)),4) if len(plain)>1 else 0
    if sees and look and not short:
        phase("looking");out["look"]=look(talk);hot()
        if out["look"] is None:return None
    out["score"]=out["step"]=round(step_of(out["cold"],out["warm"])+out["look"],2);return out
