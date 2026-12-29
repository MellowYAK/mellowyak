# User-facing text must use translation keys only, including English. Edit language resources first.
"""A contest between the models of this computer and between the engines that can run them.

Every pair of a model and an engine gets the same questions and the same measurement, one pair after another. The questions are decisions as Yak makes them: which control to press, what is not possible, what comes next. Nothing on the screen is touched.
"""
import random,statistics,time
import engine,engines

RESULTS=engine.HOME/"contest.json"
FORM=dict(response_format=dict(type="json_object"));ONLY=" Answer only with JSON that has one numeric field named result."
NAMES="Open Save Print Share Close Help Copy Paste Undo Redo Search Filter Sort Export Import Rename Delete Archive Reply Forward Refresh Settings Account Download Upload Mute Record Zoom Rotate Crop".split()
KINDS=("button","link","check box","menu item","tab")

def controls(dice,many):
    rows=[dict(number=n,name=name,kind=dice.choice(KINDS),off=False) for n,name in zip(dice.sample(range(10,400),many),dice.sample(NAMES,many))];return rows
def listing(rows):return "Controls in the window:\n"+"\n".join(f"{r['number']}. {r['kind']} \"{r['name']}\""+(" (disabled)" if r["off"] else "") for r in rows)
def press(dice):
    rows=controls(dice,dice.randint(12,28));one=dice.choice(rows);return listing(rows)+f"\nThe person says: press {one['name']}. Which number has to be pressed?",one["number"]
def disabled(dice):
    rows=controls(dice,14);one=dice.choice(rows);one["off"]=True;return listing(rows)+f"\nThe person says: press {one['name']}. Which number has to be pressed? A disabled control cannot be pressed, then the answer is 0.",0
def missing(dice):
    rows=controls(dice,15);gone=rows.pop(dice.randrange(len(rows)));return listing(rows)+f"\nThe person says: press {gone['name']}. Which number has to be pressed? When it is not in the list the answer is 0.",0
def cheapest(dice):
    names=dice.sample(["Kettle","Lamp","Radio","Clock","Fan","Toaster","Scale","Heater"],6);prices=dice.sample(range(19,240),6);return "Products on the page:\n"+"\n".join(f"{i+1}. {n}: {p} dollars" for i,(n,p) in enumerate(zip(names,prices)))+"\nWhich number has the cheapest product?",prices.index(min(prices))+1
def total(dice):
    prices=[dice.randint(3,60) for _ in range(3)];return "The basket holds "+", ".join(f"{dice.choice(['a book','a pen','a cup','a bag'])} for {p} dollars" for p in prices)+". How many dollars is it together?",sum(prices)
def following(dice):
    steps=["open the menu File","choose Save as","type the name of the file","press Save","check that the window shows the new name"];done=dice.randint(1,4);return "The plan:\n"+"\n".join(f"{i+1}. {s}" for i,s in enumerate(steps))+f"\nDone and proven: "+", ".join(str(i+1) for i in range(done))+". Which step comes next?",done+1
def reached(dice):
    want,now=dice.choice([(70,70),(35,53),(20,20),(80,8)]);return f"The person wants the volume at {want}. The slider now shows {now}. Is the wish fulfilled? 1 means yes, 0 means no.",int(want==now)
def folder(dice):
    menus={"File":["New","Open","Print"],"Edit":["Undo","Copy","Find"],"View":["Zoom","Full screen","Ruler"],"Tools":["Spelling","Options","Macros"]};names=list(menus);dice.shuffle(names);at=dice.randrange(4);wish=dice.choice(menus[names[at]]);return "Closed menus and what they hold:\n"+"\n".join(f"{i+1}. {n}: {', '.join(menus[n])}" for i,n in enumerate(names))+f"\nThe person wants {wish}. Which menu has to be opened first?",at+1
MAKERS=(press,disabled,missing,cheapest,total,following,reached,folder)
def questions(many):
    """The same for everybody, because the dice always fall the same way."""
    dice=random.Random(11);return [(m.__name__,*m(dice)) for m in (MAKERS[i%len(MAKERS)] for i in range(many))]

def points(right,sight,step):
    """100 is the best: 60 for right decisions, 20 for seeing, 20 for speed. Three seconds for a step are as good as it needs to be."""
    return round(60*right+20*sight/100+20*min(1,3/max(.1,step)))
def held():return engine.read(RESULTS)
def winners(rows):
    """The best engine of each model, and the best of all."""
    good=[r for r in rows if r.get("ok")];order=lambda r:(-r["points"],r["step"]);best={}
    for r in sorted(good,key=order):best.setdefault(r["model"],r["engine"])
    top=min(good,key=order,default=None);return dict(best=best,winner=dict(model=top["model"],engine=top["engine"],points=top["points"]) if top else None)
def pair(models,model,way,many,sight,stop):
    """One model in one engine: speed first, then the questions. The model is loaded only once."""
    kind="" if way=="base" else way;about=engine.facts(model);server=None;fail=lambda why:dict(ok=False,why=why)
    if not about:return fail("engine"),sight
    engine.release();models.unload(model);ready=result=None
    try:
        if way=="ollama":talk=models.Ollama(model,dict(models.stored(model),num_ctx=max(models.NEEDED_CONTEXT,models.stored(model).get("num_ctx",0))))
        else:
            if not engine.program(kind):return fail("engine"),sight
            known=[p for p in (engine.profiles(model).get("profiles") or {}).values() if engine.same_cards(p.get("cards")) and p["layout"].get("engine","")==kind]
            if known:ready=min(known,key=lambda p:(p.get("result") or {}).get("step") or 9999)["layout"]
            else:
                context=min(models.NEEDED_CONTEXT,about["context"] or models.NEEDED_CONTEXT);ready=models.fitted(about,models.layouts(about,engine.cards_free(kind),context,kind)[0][1])
                if ready is None:return fail("no_room"),sight
            server=engine.start(about,ready,240,stop);talk=server
            if not server.ready:return fail("no_room"),sight
        result=models.workload(talk,bool(about["eyes"]))
        if result is None:return None,sight
        missed=models.ignored(server) if server else []
        if "engine" in missed:return fail("engine"),sight
        if way!="ollama" and not known:engine.store(model,kind or "start",ready,dict(result,places=server.places(),load=server.seconds),choose=False)
        right=0;asked=0;wrong=[];spent=[]
        for name,text,answer in questions(many):
            if stop():return None,sight
            began=time.monotonic()
            try:said=models.say_json(talk.chat([dict(role="user",content=text+ONLY)],40,90,**FORM)["choices"][0]["message"]["content"]).get("result")
            except (OSError,ValueError,KeyError):said=None
            fine=isinstance(said,(int,float)) and said==answer;right+=fine;asked+=1;spent.append(time.monotonic()-began)
            if not fine:wrong.append(name)
            models.say(event="contest_question",number=asked,all=many,passed=bool(fine))
            if sum(spent)>600:break # Far too slow to be of use.
        if sight is None:
            tests=models.sights() if about["eyes"] else [];seen=0
            for _,text,image,check in tests:
                if stop():return None,sight
                seen+=models.looked(talk,text,image,check)[0]
            sight=round(100*seen/len(tests)) if tests else 0
        return dict(ok=True,why="",ignored=missed,step=result["step"],first_word=result.get("first_word"),estimated=result.get("estimated"),reading=result["reading"],writing=result["writing"],right=right,tests=asked,sight=sight,sees=bool(about["eyes"]),wrong=sorted(set(wrong)),think=round(statistics.median(spent),1),points=points(right/max(1,asked),sight,result["step"])),sight
    except (OSError,ValueError,KeyError,RuntimeError):return fail("failed"),sight
    finally:
        if server:server.close()
        models.unload(model)
def run(models,names,ways,many,stop):
    names=list(dict.fromkeys(names));ways=[w for w in dict.fromkeys(ways) if w in ("base","ollama") or w in engines.KNOWN];many=max(4,min(80,many));rows=[];pairs=[(m,w) for m in names for w in ways];seen={}
    models.say(event="contest_start",all=len(pairs),tests=many)
    for number,(model,way) in enumerate(pairs,1):
        if stop():break
        models.say(event="contest_try",number=number,all=len(pairs),model=model,engine=way);row,seen[model]=pair(models,model,way,many,seen.get(model),stop)
        if row is None:break
        row.update(model=model,engine=way,time=time.strftime("%Y-%m-%d %H:%M"));rows.append(row);kept=held();kept.setdefault("rows",{})[model+"|"+way]=row;engine.write(RESULTS,kept);models.say(event="contest_result",**row)
    models.say(event="contest_end",stopped=len(rows)<len(pairs),rows=rows,**winners(rows))

# ---- how much text it can take ----
SIZES=(2000,4000,8000,16000,24000,32000,48000,64000)
def strain(models,model,stop):
    """The text grows step by step until the model gives wrong answers, becomes too slow, or its room ends. Two codes, one early and one late, have to be found in every text."""
    about=engine.facts(model);one=engine.chosen(model);server=None;rows=[];ended="all";dice=random.Random(5)
    if not about:return models.say(event="strain_end",model=model,ok=False,why="engine",rows=[])
    room=min(about["context"] or SIZES[-1],SIZES[-1]+1500);usual=(one["layout"] if one else models.stored(model)).get("context" if one else "num_ctx") or models.NEEDED_CONTEXT;models.say(event="strain_start",model=model)
    try:
        engine.release();models.unload(model)
        if one:
            for context in dict.fromkeys((max(room,usual),usual)):
                server=engine.start(about,dict(one["layout"],context=context),240,stop)
                if server.ready:room=context;break
                server.close();server=None
                if stop():return models.say(event="strain_end",model=model,ok=False,why="stopped",rows=[])
            if not server:return models.say(event="strain_end",model=model,ok=False,why="no_room",rows=[])
        talk=server or models.Ollama(model,dict(models.stored(model),num_ctx=max(room,usual)));letters=4.0
        for size in [s for s in SIZES if s+400<=room]:
            if stop():ended="stopped";break
            code=[dice.randint(1000,9999) for _ in range(2)];text=(models.FILLER*(int(size*letters/len(models.FILLER))+1))[:int(size*letters)];a,b=len(text)//5,len(text)*4//5
            text=f"Request {time.time_ns()}. "+text[:a]+f"\nThe code of the blue room is {code[0]}.\n"+text[a:b]+f"\nThe code of the green room is {code[1]}.\n"+text[b:];right=0;notes=[]
            for name,answer in (("blue",code[0]),("green",code[1])):
                began=time.monotonic();reply=talk.chat([dict(role="system",content=text),dict(role="user",content=f"What is the code of the {name} room?"+ONLY)],40,150,**FORM);notes.append((reply["timings"],time.monotonic()-began,(reply.get("usage") or {}).get("prompt_tokens") or reply["timings"]["prompt_n"]))
                right+=models.say_json(reply["choices"][0]["message"]["content"]).get("result")==answer
            first,wait,tokens=notes[0];letters=max(1.5,min(8,letters*size/max(1,tokens)))
            rows.append(dict(tokens=tokens,right=right,reading=round(first["prompt_per_second"],1),writing=round(first["predicted_per_second"],1),wait=round(wait,1)));models.say(event="strain_result",**rows[-1])
            if not right:ended="wrong";break
            if wait>60:ended="slow";break
        else:ended="room" if rows and rows[-1]["right"]==2 else "wrong"
        good=0
        for r in rows:
            if r["right"]<2 or r["wait"]>60:break
            good=r["tokens"]
        out=dict(model=model,ok=bool(rows),why="" if rows else ended,rows=rows,good=good,ended=ended,room=room,places=talk.places(),time=time.strftime("%Y-%m-%d %H:%M"))
        if rows and ended!="stopped":kept=held();kept.setdefault("strain",{})[model]=out;engine.write(RESULTS,kept)
        models.say(event="strain_end",**out)
    except (OSError,ValueError,KeyError,RuntimeError):models.say(event="strain_end",model=model,ok=bool(rows),why="failed",rows=rows,good=max((r["tokens"] for r in rows if r["right"]==2),default=0),ended="failed")
    finally:
        if server:server.close()
        models.unload(model)
