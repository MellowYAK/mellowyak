# User-facing text must use translation keys only, including English. Edit language resources first.
"""Only the eyes of a model: does it find a place on a real screen of Windows, and with which settings does it do that best and quickest?
Everything here is kept apart from the settings with which Yak works, because a model that only looks needs far less room."""
import base64,ctypes,io,json,os,re,statistics,subprocess,time
from pathlib import Path
import engine,history

STORE=engine.HOME/"sight-tries.json"
SAVED=engine.HOME/"sight-saved.json"   # The setting that the person kept for a model.
RUN=engine.HOME/"sight-run.json"   # The run that has not ended yet, with every finished round, so that a stop loses at most one round.
SET=engine.HOME/"sight-set"   # The pictures and the true places. They stay on this computer.
VERSION=2        # Another way of asking gets another number, and results of different numbers are never compared.
CONTEXT=4096     # One picture of a whole screen, a short question and a short answer.
SLACK=8          # So many pixels beside the thing still count as found.
REAL=.03         # A smaller gain is not told from chance.
REST=25          # Seconds between two settings, after the memory is free again.
GROUPS=("name","words","sign","none")
ASK="Find: {0}\nReply only with its center as x,y in thousandths of the picture (0-1000). If it is not in the picture, reply only: none."

# ---- the pictures and the true places ----
def tops():
    import win32gui
    out=[];win32gui.EnumWindows(lambda h,_:out.append(h) or True,None);return [h for h in out if win32gui.IsWindowVisible(h) and win32gui.GetWindowText(h)]
def opened(start,kind,stop):
    """The window that a program opened: a new one, or for Settings the only one there is."""
    import win32gui
    before=set(tops());start();until=time.monotonic()+20
    while time.monotonic()<until and not stop():
        time.sleep(.5);mine=[h for h in tops() if win32gui.GetClassName(h)==kind and (h not in before or kind=="ApplicationFrameWindow" and h==win32gui.GetForegroundWindow())]
        if mine:return mine[0],mine[0] not in before
    return 0,False
def yaks():
    """Yak's own windows lie above everything and would cover what is looked for."""
    import psutil,win32gui,win32process
    out=[]
    def each(h,_):
        if win32gui.IsWindowVisible(h):
            try:
                if psutil.Process(win32process.GetWindowThreadProcessId(h)[1]).name().lower()=="heyyak.exe":out.append(h)
            except psutil.Error:pass
        return True
    win32gui.EnumWindows(each,None);return out
def front(handle):
    import win32gui
    user=ctypes.windll.user32
    for turn in range(4):
        win32gui.ShowWindow(handle,3);time.sleep(1)
        if win32gui.GetForegroundWindow()==handle:return True
        user.SetForegroundWindow(handle);time.sleep(.5)
        if win32gui.GetForegroundWindow()==handle:return True
        win32gui.ShowWindow(handle,6);time.sleep(.4)
    return False
def controls(handle,area):
    """What Windows itself says is in this window, kept to what really shows."""
    import win32gui
    from pywinauto import Desktop
    out=[]
    for item in Desktop(backend="uia").window(handle=handle).wrapper_object().descendants():
        try:
            e=item.element_info.element;r=item.rectangle();box=[r.left,r.top,r.right,r.bottom]
            if e.CurrentIsOffscreen or r.width()<6 or r.height()<6 or box[0]<area[0] or box[1]<area[1] or box[2]>area[2] or box[3]>area[3]:continue
            if win32gui.GetAncestor(win32gui.WindowFromPoint(((box[0]+box[2])//2,(box[1]+box[3])//2)),2)!=handle:continue
            out.append(dict(role=item.element_info.control_type,name=(e.CurrentName or "").strip(),id=e.CurrentAutomationId or "",box=box))
        except Exception:continue
    return out
def shot(area):
    """From the screen itself: a picture that is asked from the window is black with programs that draw through the graphics card."""
    from PIL import ImageGrab
    image=ImageGrab.grab(bbox=tuple(area),all_screens=True).convert("RGB");colours=image.resize((160,90)).getcolors(20000) or []
    return image if len(colours)>20 else None
def corners(image):
    """The corners of the red triangle that stands in the opened drawing."""
    red=[];pixels=image.load()
    for y in range(int(image.height*.16),image.height-40):
        for x in range(0,image.width,1):
            r,g,b=pixels[x,y]
            if r>235 and g<25 and b<25:red.append((x,y))
    if len(red)<300:return None
    top=min(y for _,y in red);low=max(y for _,y in red);line=[x for x,y in red if y>=low-3];peak=[x for x,y in red if y<=top+3]
    if low-top<120 or max(line)-min(line)<120:return None
    return dict(top=(round(statistics.mean(peak)),top),right=(max(line),low-2))
def prepare(stop):
    import win32gui
    ctypes.windll.user32.SetProcessDpiAwarenessContext(ctypes.c_void_p(-4))
    hidden=yaks()
    try:
        for h in hidden:win32gui.ShowWindow(h,0)
        return pictures_of(stop)
    finally:
        for h in hidden:
            if win32gui.IsWindow(h):win32gui.ShowWindow(h,8) # Shown again as it was, without taking the keyboard.
def neighbours(box,others):
    """Other controls within reach of the allowed margin. What holds the thing, or is held by it, is no neighbour."""
    holds=lambda p,q:p[0]<=(q[0]+q[2])/2<=p[2] and p[1]<=(q[1]+q[3])/2<=p[3]
    return [o for o in others if not holds(o,box) and not holds(box,o) and o[0]<=box[2]+2*SLACK and o[2]>=box[0]-2*SLACK and o[1]<=box[3]+2*SLACK and o[3]>=box[1]-2*SLACK]
def pictures_of(stop):
    """Opens three programs of Windows, takes one picture of each and notes where everything really is. Only windows that this opened are closed again."""
    import shutil,win32api,win32gui,win32con
    from PIL import Image,ImageDraw
    room=SET/"Practice";shutil.rmtree(SET,ignore_errors=True)
    for folder in ("Letters","Photos"):(room/folder).mkdir(parents=True,exist_ok=True)
    for name in ("Shopping list.txt","Travel plan.txt","Recipe book.txt"):(room/name).write_text(name,encoding="utf-8")
    image=Image.new("RGB",(900,500),"white");ImageDraw.Draw(image).polygon([(450,80),(700,420),(200,420)],outline="#FF0000",width=6);image.save(room/"Shape.png")
    targets=[];pictures={};boxes={};spare=[];back=win32gui.GetForegroundWindow()
    def look(label,start,kind):
        handle,own=opened(start,kind,stop)
        if not handle:return None,[]
        was=win32gui.GetWindowPlacement(handle)
        try:
            time.sleep(2)
            if not front(handle):return None,[]
            win32api.SetCursorPos((area[0]+(area[2]-area[0])*2//3,area[3]-60));time.sleep(1.2)
            seen=controls(handle,area);image=shot(area)
            if image is None:return None,[]
            image.save(SET/(label+".png"));pictures[label]=image.size;boxes[label]=[[c["box"][0]-area[0],c["box"][1]-area[1],c["box"][2]-area[0],c["box"][3]-area[1]] for c in seen];return image,seen
        finally:
            if own:win32gui.PostMessage(handle,win32con.WM_CLOSE,0,0)
            else:win32gui.SetWindowPlacement(handle,was)
            time.sleep(1)
    area=list(win32api.GetMonitorInfo(win32api.MonitorFromPoint((0,0),1))["Work"])
    def add(group,label,what,box):
        if box and sum(t["group"]==group for t in targets)<dict(name=8,words=6,sign=4,none=2)[group]:targets.append(dict(group=group,picture=label,what=what,box=[box[0]-area[0],box[1]-area[1],box[2]-area[0],box[3]-area[1]]))
    def by(seen,role="",ident="",part=False):return next((c["box"] for c in seen if (not role or c["role"]==role) and (ident in c["id"] if part else c["id"]==ident)),None)
    def named(label,seen,role,test,words):
        for c in seen:
            if c["role"]==role and 2<=len(c["name"])<=30 and test(c) and sum(o["role"]==role and o["name"]==c["name"] for o in seen)==1:add("name",label,words.format(c["name"]),c["box"]);return
    label="settings";_,seen=look(label,lambda:os.startfile("ms-settings:display"),"ApplicationFrameWindow")
    menu=sorted((c for c in seen if c["role"]=="ListItem" and c["box"][0]<area[0]+60 and c["name"]),key=lambda c:c["box"][1])
    if len(menu)>=10:
        entry=lambda i:("name",label,f'the item "{menu[i]["name"]}" in the left menu',menu[i]["box"])
        for i in (5,9):add(*entry(i))
        spare=[entry(i) for i in (3,7,10,4)]
        add("words",label,"the item for Bluetooth in the left menu",menu[2]["box"])
    named(label,seen,"Button",lambda c:c["id"].endswith("Identify_Button"),'the button "{0}"')
    add("words",label,"the X that closes the window",by(seen,"Button","Close"));add("words",label,"the search field",by(seen,"Edit","CommandSearchTextBox"))
    add("words",label,"the switch that turns warmer colours at night on or off",by(seen,"Button","BlueLight",True))
    if seen:targets.append(dict(group="none",picture=label,what="the button that prints this page",box=None))
    label="files";_,seen=look(label,lambda:subprocess.Popen(["explorer.exe",str(room)]),"CabinetWClass")
    named(label,seen,"Button",lambda c:c["id"]=="SortAndGroupButton",'the button "{0}"')
    named(label,seen,"SplitButton",lambda c:c["id"]=="System.DateModified",'the column head "{0}"')
    row=next((c["box"] for c in seen if c["role"]=="ListItem" and c["name"].startswith("Shopping list")),None);cell=row and next((c for c in seen if c["id"]=="System.ItemNameDisplay" and c["role"]=="Edit" and row[1]<=c["box"][1]<row[3]),None)
    if cell:add("name",label,'the file "Shopping list"',cell["box"])
    add("words",label,"the round arrow that loads the folder again",by(seen,"Button","refreshButton"));add("sign",label,"the plus sign beside the tab at the top",by(seen,"Button","AddButton"))
    label="paint";image,seen=look(label,lambda:subprocess.Popen(["mspaint.exe",str(room/"Shape.png")]),"MSPaintApp")
    menus=sorted((c for c in seen if c["role"]=="MenuItem" and c["name"] and c["box"][1]>area[1]+10),key=lambda c:c["box"][0])
    for i in (0,2):
        if len(menus)>i:add("name",label,f'the menu "{menus[i]["name"]}"',menus[i]["box"])
    add("words",label,"the gear that opens the settings of the program",by(seen,"Button","SettingsButton"));add("sign",label,"the eraser in the row of tools",by(seen,"Button","EraserTool"))
    places=corners(image) if image else None
    if places:
        for key,words in (("top","the top corner of the red triangle in the drawing"),("right","the lower right corner of the red triangle in the drawing")):x,y=places[key];add("sign",label,words,[x+area[0]-6,y+area[1]-6,x+area[0]+6,y+area[1]+6])
    if seen:targets.append(dict(group="none",picture=label,what="the button that plays the video",box=None))
    for one_more in spare:add(*one_more) # Only as many as are missing.
    if win32gui.IsWindow(back):ctypes.windll.user32.SetForegroundWindow(back)
    if len(targets)<18 or len(pictures)<3:return None
    for t in targets:
        if t["box"]:t["beside"]=neighbours(t["box"],boxes.get(t["picture"],[]))
    data=dict(id=time.strftime("%Y%m%d-%H%M%S"),version=VERSION,area=area,targets=targets,time=time.strftime("%Y-%m-%d %H:%M"));engine.write(SET/"set.json",data);return data
def known_set():
    data=engine.read(SET/"set.json");return data if data.get("version")==VERSION and data.get("targets") and all((SET/(t["picture"]+".png")).is_file() for t in data["targets"]) else None

# ---- one setting ----
def packed(path,side):
    from PIL import Image
    image=Image.open(path).convert("RGB")
    if side and image.width>side:image=image.resize((side,round(image.height*side/image.width)),Image.LANCZOS)
    out=io.BytesIO();image.save(out,"JPEG",quality=85);return "data:image/jpeg;base64,"+base64.b64encode(out.getvalue()).decode()
def judged(reply,target,size):
    """Whether the answer is right, and how far from the middle it points."""
    numbers=[float(n) for n in re.findall(r"\d+(?:\.\d+)?",reply)]
    if len(numbers)<2:return target["box"] is None and "none" in reply.lower(),None
    if target["box"] is None:return False,None
    if len(numbers)>=4:numbers=[(numbers[0]+numbers[2])/2,(numbers[1]+numbers[3])/2]
    x,y=numbers[0]*size[0]/1000,numbers[1]*size[1]/1000;a,b,c,d=target["box"]
    away=lambda box:max(box[0]-x,0,x-box[2])+max(box[1]-y,0,y-box[3]);far=away(target["box"])
    # Beside the thing counts only where no other control is as near: a click there would press the neighbour.
    return a-SLACK<=x<=c+SLACK and b-SLACK<=y<=d+SLACK and (far==0 or all(away(o)>far for o in target.get("beside",[]))),((x-(a+c)/2)**2+(y-(b+d)/2)**2)**.5
def used():
    """The memory that is taken on each card, as its driver counts it."""
    try:text=subprocess.run(["nvidia-smi","--query-gpu=index,memory.used","--format=csv,noheader,nounits"],capture_output=True,text=True,timeout=8,creationflags=0x08000000).stdout
    except (OSError,subprocess.SubprocessError):text=""
    out={"CUDA"+a.strip():int(b) for a,b in (l.split(",") for l in text.strip().splitlines() if l.count(",")==1 and l.split(",")[1].strip().isdigit())}
    return out or {c["id"]:c["total"]-c["free"] for c in engine.cards_free("llama") or engine.cards_free()}
def measure(models,about,layout,data,passes,devices,part=None,save=lambda part:None,limit=0):
    """Loads once and goes through all the targets several times. Nothing is kept from the picture before, so every answer takes its full time."""
    import optimizer
    from PIL import Image
    stop=models.stopping;server=None;engine.settled(45,stop.is_set);bad=dict(ok=False,why="failed",hits=0,asked=len(data["targets"]),passes=0,seconds=0,worst=0,groups={},memory={});targets=data["targets"]
    try:
        before=used();shared=optimizer.adapter_memory(devices);server=engine.start(about,layout,120+15*about["mb"]/1024,stop.is_set,record=True)
        if not server.ready:return None if stop.is_set() else dict(bad,why="no_room" if engine.ran_out(server) else "failed")
        images={t["picture"]:packed(SET/(t["picture"]+".png"),layout.get("side")) for t in targets};sizes={k:Image.open(SET/(k+".png")).size for k in images}
        def ask(target):
            return server.chat([dict(role="user",content=[dict(type="image_url",image_url=dict(url=images[target["picture"]])),dict(type="text",text=ASK.format(target["what"]))])],30,180,cache_prompt=False,chat_template_kwargs=dict(enable_thinking=False))["choices"][0]["message"]["content"].strip()
        ask(targets[0]) # The first answer after loading is slower for reasons that are not the settings.
        part=part or {};times=part.get("times",[]);far=part.get("far",[]);score=part.get("score",[]);right=part.get("right") or {g:[0,0] for g in GROUPS};lost=part.get("lost",{});most=dict(used())
        for turn in range(len(score),passes):
            if limit and score and statistics.mean(times)>limit:break # Far slower than the best: more rounds would only cost time.
            good=0
            for i,target in enumerate(targets):
                if stop.is_set():return None
                began=time.monotonic();reply=ask(target);took=time.monotonic()-began;times.append(took);hit,off=judged(reply,target,sizes[target["picture"]]);good+=hit;right[target["group"]][0]+=hit;right[target["group"]][1]+=1
                if off is not None:far.append(off)
                if not hit:row=lost.setdefault(target["what"],dict(what=target["what"],group=target["group"],times=0,reply=reply[:40]));row["times"]+=1
                models.say(event="eyes_answer",turn=turn+1,turns=passes,number=turn*len(targets)+i+1,tests=passes*len(targets),hits=sum(score)+good,asked=len(times),seconds=round(statistics.mean(times),2))
            score.append(good)
            for k,v in used().items():most[k]=max(most.get(k,0),v)
            save(dict(times=times,far=far,score=score,right=right,lost=lost))
        planned=passes;passes=len(score);now=optimizer.adapter_memory(devices);spill=max((now[k]-shared[k] for k in now.keys() & shared.keys()),default=0);text=server.log.read_text(encoding="utf-8",errors="replace");layers=re.findall(r"offloaded (\d+)/(\d+) layers",text);outside=bool(layers and int(layers[-1][0])<int(layers[-1][1]))
        return dict(ok=True,why="",hits=round(statistics.mean(score),2),low=min(score),high=max(score),asked=len(targets),passes=passes,early=passes<planned,seconds=round(statistics.mean(times),2),worst=round(max(times),2),off=round(statistics.mean(far),1) if far else None,off_middle=round(statistics.median(far),1) if far else None,
            groups={k:[round(v[0]/passes,2),v[1]//passes] for k,v in right.items()},memory={k:max(0,most[k]-before.get(k,0)) for k in most},full=most,spilled=outside or spill>300,layers=layers[-1] if layers else [],shared_mb=round(spill),load=server.seconds,lost=sorted(lost.values(),key=lambda r:-r["times"]))
    except (OSError,ValueError,KeyError,RuntimeError) as exc:return None if stop.is_set() else dict(bad,why="no_room" if server and engine.ran_out(server) else "failed",error=str(exc)[-200:])
    finally:
        if server:server.close()

# ---- what was measured ----
def rows(model):
    about=history.facts(model);data=known_set()
    if not about or not data:return []
    own=about.get("model_id") or history.identify(about["file"])
    return [r for r in engine.read(STORE).get(model,[]) if r.get("set")==data["id"] and r.get("model_id")==own and engine.same_cards(r.get("cards"))]
def keep(model,row):
    data=engine.read(STORE);data[model]=[r for r in data.get(model,[]) if (r.get("key"),r.get("set"))!=(row["key"],row["set"])]+[row];engine.write(STORE,data)
def missed(row,most):
    """How far a setting is behind the most accurate one, in steps of one and a half in a hundred. Less than that is chance."""
    return int((most-row["hits"])/row["asked"]/.015+1e-6)
def tight(row):
    """Whether a setting leaves so little room on a card that other open programs would push the model into the slow computer memory."""
    total={p.split(":")[0]:int(p.rsplit(":",1)[1]) for p in str(row.get("cards") or "").split("|") if p.count(":")>1 and p.rsplit(":",1)[1].isdigit()}
    return any(total.get(k) and v>.91*total[k] for k,v in (row.get("full") or {}).items())
def roomier(found):
    """The best setting once more on the chosen split of the cards, when it almost fills its own card: the layout to measure, or nothing."""
    best=next(iter(ranked(found)),None);wide=next((r for r in found if r.get("stage")=="box" and "+" in r["setup"] and r.get("ok")),None)
    if not best or not wide or "+" in best["setup"] or not tight(best):return None
    tried=[r for r in found if r.get("stage")=="room"];change=dict(best["change"])
    if tried:
        # On two cards the numbers differ a little and a small thing can get lost: then the next wider picture that found everything is tried.
        if len(tried)>2 or any(r.get("ok") and missed(r,max(r["hits"],best["hits"]))==0 for r in tried) or any(not r.get("ok") for r in tried):return None
        last=max((r["change"].get("side") or 0) for r in tried);wider=sorted(r["change"]["side"] for r in found if list(r.get("change") or {})==["side"] and r.get("ok") and r["change"]["side"]>last and missed(r,max(r["hits"],best["hits"]))==0)
        if not last or not wider:return None
        change=dict(change,side=wider[0])
    ids=wide["setup"].split("+");total={p.split(":")[0]:int(p.rsplit(":",1)[1]) for p in str(best.get("cards") or "").split("|") if p.count(":")>1}
    share=max(5,min(95,round(100*(1-1200/max(1,best["memory"].get(ids[0],0) or total.get(ids[0],8000))))-6));rest=[max(1,round((100-share)/(len(ids)-1)))]*(len(ids)-1)
    layout={k:v for k,v in best["layout"].items() if k!="zero"};layout.update(change,cards=ids,split=[share]+rest)
    # Without any change the same split was already measured: there is nothing new to try.
    if not change and [round(100*float(n)/max(1,sum(map(float,wide["layout"].get("split") or [1])))) for n in wide["layout"].get("split") or []]==[round(100*n/sum(layout["split"])) for n in layout["split"]]:return None
    return wide["setup"],layout,change
def roomy(found):
    """The key of the setting to offer for daily use when the best one almost fills its card: as accurate, wholly on the cards, with free room, and not much slower. Or nothing."""
    good=[r for r in found if r.get("ok") and r.get("place")];best=good[0] if good else None
    if not best or not tight(best):return ""
    most=max(r["hits"] for r in good)
    def whole(r):
        try:return int(r["layers"][0])>=int(r["layers"][1])
        except (KeyError,TypeError,ValueError,IndexError):return False
    return next((r["key"] for r in good if not tight(r) and not r.get("early") and whole(r) and missed(r,most)==missed(best,most) and r["seconds"]<=1.5*best["seconds"]),"")
def chosen(model,found):
    """The setting that the person saved for this model, as long as it belongs to these cards and pictures, else the best one."""
    kept=(engine.read(SAVED).get(model) or {}).get("key","");good=[r for r in found if r.get("ok") and r.get("place")]
    return next((r for r in good if r["key"]==kept),good[0] if good else None)
def placed(found):
    """Accuracy comes first, then time. Settings within one in a hundred of the same time share a place, and of these the one that takes less memory stands first."""
    good=[dict(r,tight=tight(r)) for r in found if r.get("ok")];most=max((r["hits"] for r in good),default=0);good.sort(key=lambda r:(missed(r,most),r["seconds"]));out=[]
    while good:
        head=good[0];same=[r for r in good if missed(r,most)==missed(head,most) and r["seconds"]<=head["seconds"]*1.01];good=[r for r in good if r not in same]
        place=len(out)+1;out+=[dict(r,place=place) for r in sorted(same,key=lambda r:sum(r["memory"].values()))]
    return out+[dict(r,place=0) for r in found if not r.get("ok")]
def ranked(found):return [r for r in placed(found) if r["place"]]
def left(model):
    """The run of this model that was stopped or broken off, or nothing."""
    run=engine.read(RUN);data=known_set()
    return run if run.get("model")==model and data and run.get("set")==data["id"] and run.get("setups") and engine.same_cards(run.get("cards")) else {}
def star(model,key):
    data=engine.read(SAVED);row=next((r for r in rows(model) if r["key"]==key and r.get("ok")),None)
    if row:data[model]=dict(key=key,setup=row["setup"],layout=row["layout"],time=time.strftime("%Y-%m-%d %H:%M"));engine.write(SAVED,data)
    return told(model)
def everything():
    """All that was ever measured, for the history, and the best of every model that belongs to these cards and pictures."""
    out=[];best={}
    for model,found in engine.read(STORE).items():
        out+=[dict(r,model=model) for r in found];top=chosen(model,ranked(rows(model)))
        if top:best[model]=dict(hits=top["hits"],asked=top["asked"],seconds=top["seconds"],layout=top["layout"])
    return dict(rows=sorted(out,key=lambda r:r["time"],reverse=True),best=best)
def told(model):
    about=history.facts(model);found=placed(rows(model));data=known_set();line=""
    best=chosen(model,found)
    if best:
        try:line=" ".join(f'"{x}"' if " " in str(x) or "\\" in str(x) else str(x) for x in [engine.for_layout(best["layout"])[0],*engine.arguments(about,best["layout"],8080)])
        except (OSError,ValueError,TypeError):pass
    run=left(model);part=run.get("part") or {}
    return dict(model=model,left=dict(setups=run["setups"],passes=run["passes"],done=sum(r.get("run")==run["id"] for r in found),rounds=len(part.get("score",[]))) if run else None,saved=(engine.read(SAVED).get(model) or {}).get("key",""),roomy=roomy(found),rows=found,more=not run and bool(next_side(last_run(model)) or roomier(last_run(model))),command=line,targets=len(data["targets"]) if data else 20,set_time=data["time"] if data else "")

# ---- the three stages ----
def changes(base,about):
    """One change at a time. What the engine does by itself is the base and is not measured twice."""
    out=[dict(see_min=n) for n in (1024,1536,2048)]+[dict(see_max=4096),dict(context=8192 if base.get("context")==CONTEXT else CONTEXT)]
    out+=[dict(pack="q8_0") if base.get("pack")!="q8_0" else dict(pack="f16")]+[dict(flash=v) for v in ("on","off")]
    if base.get("pack")=="q8_0":out=[c for c in out if "flash" not in c] # The packed memory works only with flash attention.
    return out
def next_side(found):
    """The next width of the picture that is worth a try. A smaller picture is quicker until small things get lost, so the narrowest one that still finds everything is looked for by halves."""
    from PIL import Image
    data=known_set();first=[r for r in found if r.get("stage") in ("box","fit")];top=next(iter(ranked(first)),None)
    if not top or not data:return None
    wide=max(Image.open(SET/(p+".png")).width for p in {t["picture"] for t in data["targets"]});tried={r["change"]["side"]:r for r in found if list(r.get("change") or {})==["side"]}
    if 1280>=wide:return None
    if 1280 not in tried:return 1280
    fine=[w for w,r in tried.items() if r.get("ok") and missed(r,max(r["hits"],top["hits"]))==0];low=max([w for w in tried if w not in fine],default=800);high=min(fine,default=wide);middle=round((low+high)/2/32)*32
    return middle if len(tried)<4 and high-low>=160 and middle not in tried else None
def last_run(model):
    """The settings of the newest finished search, so that it can be carried further."""
    found=[r for r in rows(model) if r.get("run")];new=max(found,key=lambda r:r["time"],default=None);return [r for r in found if r["run"]==new["run"]] if new else []
def again(models,model,key):
    """Measures one test of the list once more, exactly as it was. A run that waits to be continued is left alone."""
    say=models.say;stop=models.stopping;about=history.facts(model);data=known_set();old=next((r for r in rows(model) if r["key"]==key),None);end=lambda why:say(event="eyes_end",model=model,ended=why)
    if not about or not data or not old:return end("failed")
    models.free_cards();import hardware
    cards=hardware.devices(hardware.probe(cache=True),engine.cards_free("llama"));passes=old.get("passes") or 10
    say(event="eyes_set",rows=placed(rows(model)));say(event="eyes_try",stage="again",setup=old["setup"],layout=old["layout"],number=1,total=1,each=0,change=old["change"],again=True,tests=len(data["targets"])*passes)
    row=measure(models,about,old["layout"],data,passes,[c for c in cards if c["id"] in old["setup"].split("+")])
    if row is None:return end("again_stopped")
    if old["ok"] and not row["ok"]:return end("again_failed") # The good result stays.
    for k in ("engine","build","backend","way","arm","model_id","key","env","setup","layout","cards","set","run","stage","change"):
        if k in old:row[k]=old[k]
    row["time"]=time.strftime("%Y-%m-%d %H:%M:%S")
    if old["ok"]:row.update(first_seconds=old["seconds"],first_hits=old["hits"],confirmed=True)
    keep(model,row);say(event="eyes_result",row=row,rows=placed(rows(model)));end("done")
def search(models,model,setups,passes,fresh=False,resume=False,more=False):
    run=left(model) if resume and not fresh else {}
    if more and not fresh and not run and last_run(model):
        done=last_run(model);run=dict(id=done[0]["run"],model=model,set=done[0]["set"],setups=list(dict.fromkeys(r["setup"] for r in done if r["stage"]=="box")),passes=max(r["passes"] for r in done),cards=engine.fingerprint())
    if run:setups,passes=run["setups"],run["passes"]
    say=models.say;stop=models.stopping;about=history.facts(model);end=lambda why:say(event="eyes_end",model=model,ended=why)
    if not about or about.get("only_ollama"):return end("engine")
    if not about.get("eyes"):return end("blind")
    kind="llama" if engine.program("llama") else "";models.free_cards();here=engine.cards_free(kind);by={c["id"]:c for c in here};wanted=[s for s in setups if s and all(c in by for c in s.split("+"))]
    if not wanted:return end("cards")
    say(event="eyes_start",model=model,setups=wanted,passes=passes);data=None if fresh else known_set()
    if not data:
        say(event="eyes_pictures");data=prepare(stop.is_set)
        if stop.is_set():return end("stopped")
        if not data:return end("pictures")
    if not run:run=dict(id=time.strftime("%Y%m%d-%H%M%S"),model=model,set=data["id"],setups=wanted,passes=passes,cards=engine.fingerprint())
    engine.write(RUN,run);import hardware
    info=hardware.probe(cache=True);cards=hardware.devices(info,here);own=about.get("model_id") or history.identify(about["file"]);start=dict(engine=kind) if kind else {};ident=lambda layout:history.fields(about,layout)["key"];number=0;ran=False;plan=dict(total=len(wanted)+11)
    mine=lambda:[r for r in rows(model) if r.get("run")==run["id"]]
    say(event="eyes_set",targets=len(data["targets"]),groups={g:sum(t["group"]==g for t in data["targets"]) for g in GROUPS},rows=placed(mine()))
    def one(stage,setup,layout,change,again=False):
        """The stored result of this setting, or a new one. Nothing when the person stopped."""
        nonlocal number,ran
        key=ident(layout);old=next((r for r in rows(model) if r["key"]==key),None)
        if old and old.get("run")==run["id"] and (not again or old.get("confirmed")):return old
        if stop.is_set():return None
        if ran:
            say(event="eyes_rest",seconds=REST)
            if stop.wait(REST):return None
        ran=True;number=len(mine())+1;quick=min((r["seconds"] for r in mine() if r.get("ok")),default=3)
        say(event="eyes_try",stage=stage,setup=setup,layout=layout,number=number,total=max(number,plan["total"]),each=round(quick*len(data["targets"])*passes+REST+25),change=change,again=again,tests=len(data["targets"])*passes)
        mark=key+("|again" if again else "");part=run.get("part") if run.get("part_of")==mark else None
        def save(part):run.update(part=part,part_of=mark);engine.write(RUN,run)
        row=measure(models,about,layout,data,passes,[c for c in cards if c["id"] in setup.split("+")],part,save,1.6*quick if stage=="change" else 0)
        if row is None:return None
        row.update(history.fields(about,layout),setup=setup,layout=layout,model_id=own,cards=engine.fingerprint(),set=data["id"],run=run["id"],stage=stage,change=change,time=time.strftime("%Y-%m-%d %H:%M:%S"))
        if again and old and old.get("ok") and row["ok"]:row.update(first_seconds=old["seconds"],first_hits=old["hits"],stage=old["stage"],change=old["change"],confirmed=True)
        keep(model,row);run.pop("part",None);run.pop("part_of",None);engine.write(RUN,run);say(event="eyes_result",row=row,rows=placed(mine()));return row
    # 1. Out of the box: the model and its picture file, on every chosen place. A card that cannot hold it that way gets a second chance with less room.
    first=[]
    for setup in wanted:
        ids=setup.split("+");layout=dict(start,context=CONTEXT,cards=ids,zero=True)
        if len(ids)>1:
            room=by[ids[0]]["free"]-(about.get("eyes_mb") or 0)-1536;share=max(5,min(95,round(100*room/max(1,about["mb"]))));layout=dict(start,context=CONTEXT,cards=ids,batch=512,split=[share]+[max(1,round((100-share)/(len(ids)-1)))]*(len(ids)-1))
        row=one("box",setup,layout,{})
        if row is None:return end("stopped")
        first.append(row)
        if len(ids)==1 and (not row["ok"] or row.get("spilled")):
            plan["total"]+=1;tight=dict(pack="q8_0");row=one("fit",setup,dict(start,context=CONTEXT,cards=ids,batch=512,**tight),tight)
            if row is None:return end("stopped")
            first.append(row)
    top=next(iter(ranked(first)),None)
    if not top:
        engine.write(RUN,{});return end("no_fit")
    # 2. One change at a time on the best of them.
    base={k:v for k,v in top["layout"].items() if k!="zero"};base.setdefault("batch",512);setup=top["setup"];measured=[top];say(event="eyes_base",row=top)
    todo=changes(base,about);plan["total"]=len(first)+len(todo)+5
    for change in todo:
        row=one("change",setup,dict(base,**change),change)
        if row is None:return end("stopped")
        measured.append(row)
    while (side:=next_side(mine())):
        row=one("change",setup,dict(base,side=side),dict(side=side))
        if row is None:return end("stopped")
        measured.append(row)
    plan["total"]=len(mine())+2
    # 3. What helped is joined. Of several values of one setting the best is taken.
    most=max(r["hits"] for r in measured if r["ok"]);helped={}
    better=lambda r:missed(r,most)<missed(top,most) or missed(r,most)==missed(top,most) and r["seconds"]<top["seconds"]*(1-REAL)
    for r in ranked([r for r in measured[1:] if r["ok"] and better(r)]):
        for k,v in r["change"].items():helped.setdefault(k,v)
    if helped.get("pack")=="q8_0":helped.pop("flash",None)
    if len(helped)<2:plan["total"]-=1
    say(event="eyes_helped",change=helped)
    if len(helped)>1 and one("joined",setup,dict(base,**helped),helped) is None:return end("stopped")
    while (more_room:=roomier(mine())):
        plan["total"]+=1
        measured=one("room",*more_room)
        if measured is None:return end("stopped")
        if measured.get("stage")!="room":break
    best=ranked([r for r in rows(model) if r.get("run")==run["id"]])[0]
    if one("final",best["setup"],best["layout"],best["change"],True) is None:return end("stopped")
    engine.write(RUN,{});end("done")
