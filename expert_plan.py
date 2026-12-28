# User-facing text must use translation keys only, including English. Edit language resources first.
"""The plan of an outside expert, carried out without a model.
An expert answers with data: a short list of steps out of a fixed set. The whole list is checked before the first step; one unknown word rejects all of it.
Every step goes through the tools that Yak has anyway, with their own checks, reviews and approvals. Nothing here approves, repeats or forces anything.
Names of files, windows and texts stay on this computer: the expert only gives the rule."""
import json
import re
import time
from pathlib import Path
import runtime_yak as rt

MOST_STEPS=20
MOST_FILES=50
PLACES=dict(left="left_half",right="right_half",top="top_half",bottom="bottom_half",center="center")
STATES=("maximize","minimize","restore")
ROOTS=dict(desktop="Desktop",documents="Documents",downloads="Downloads",pictures="Pictures",music="Music",videos="Videos")
# Shortcuts that change no work of the person. Saving, closing, pasting, undoing and loading again are left out on purpose.
HARMLESS=("copy","select_all","find","top","bottom","zoom_in","zoom_out","zoom_reset","full_screen","next_tab","previous_tab","new_tab")
WRITES=("fill","keys")
PRESSES=("press","choose","fill","keys","scroll")
# What the file system or another program keeps for itself, and downloads that are not finished.
NOT_FILES=re.compile(r"(?i)desktop\.ini|thumbs\.db|~\$.*|\..*|.*\.(?:tmp|part|partial|crdownload|download|lnk)")
# Closing one of these ends what runs in it without a question.
CONSOLES=("ConsoleWindowClass","CASCADIA_HOSTING_WINDOW_CLASS","PseudoConsoleWindow")

class Stop(Exception):
    """The plan ends here. sent: this step was sent, so it is never simply done again. tell: the person decides, not a model."""
    def __init__(self,stage,sent=False,tell="",note=""):
        super().__init__(stage);self.stage=stage;self.sent=sent;self.tell=tell;self.note=note

def _need(good,why):
    if not good:raise ValueError(why)

def _text(value,most,why="text",place=False):
    _need(isinstance(value,str),why);value=value.strip()
    # One line only: a line break sends the message in many programs.
    _need(0<len(value)<=most and value.isprintable() and not any(rt.private_text(v) for v in (re.split(r"[\\/]+",value) if place else [value])),why)
    return value

def _chord(value):
    """The name of a harmless shortcut, or None."""
    said=_text(value,30,"keys").casefold()
    if said.replace(" ","_") in HARMLESS:return said.replace(" ","_")
    keys=frozenset(dict(control="ctrl").get(k,k) for k in re.split(r"[\s+]+",re.sub(r"\+\s*\+$","+plus",said).replace("+-","+minus")) if k)
    return next((k for k in HARMLESS if frozenset(rt.INSTANT_KEYS[k].split())==keys),None)

def _path(value,marks=(),least=1):
    """A place inside the own folders of the person, written as Downloads/Name. No drive, no way up, nothing of the system."""
    parts=[p.strip() for p in re.split(r"[\\/]+",_text(value,200,"path",True).strip("\\/"))]
    _need(parts[0].casefold() in ROOTS and least<=len(parts)<=8,"path");parts[0]=ROOTS[parts[0].casefold()]
    for part in parts[1:]:
        bare=part
        for mark in marks:bare=bare.replace("{"+mark+"}","0")
        _need(bare and len(bare)<=100 and not re.search(r'[<>:"|?*{}\x00-\x1f]',bare) and bare not in (".","..") and not bare.endswith((" ",".")) and not Path(bare).is_reserved(),"path")
    return "/".join(parts)

FIELDS=dict(open={"name","address"},window={"name","place"},close={"name","others","keep"},press={"name","also","state"},choose={"entry"},fill={"field","text"},keys={"keys"},
    scroll={"direction","amount"},file={"op","from","to"},read={"folder","pattern","save_as"},wait={"for"},repeat={"over","plan"})
FIELDS["if"]={"see","then","else"}

def _step(raw,count,lists,depth,item):
    _need(isinstance(raw,dict) and isinstance(raw.get("do"),str) and raw["do"] in FIELDS,"action");kind=raw["do"]
    _need(set(raw)<={"do"}|FIELDS[kind],"field")
    count[0]+=1;_need(count[0]<=MOST_STEPS,"steps")
    # An expert leaves a field empty that it does not need.
    given={k:v for k,v in raw.items() if k!="do" and v not in ("",None) and v!=[] and v is not False};out=dict(do=kind)
    _need(not item or kind=="file","repeat")
    if kind=="open":
        _need(len(given)==1,"open")
        if "address" in given:
            out["address"]=rt.google_address(_text(given["address"],300,"address"));_need(out["address"],"address")
        else:out["name"]=_text(given["name"],80,"name")
    elif kind=="window":
        out["name"]=_text(given.get("name"),80,"name");_need(given.get("place") in (*PLACES,*STATES),"place");out["place"]=given["place"]
    elif kind=="close":
        if "others" in given:
            keep=given.get("keep");_need(given["others"] is True and "name" not in given and isinstance(keep,list) and 0<len(keep)<=8,"close")
            out.update(others=True,keep=[_text(k,80,"keep") for k in keep])
        else:
            _need("keep" not in given,"close");out["name"]=_text(given.get("name"),80,"name")
    elif kind=="press":
        out["name"]=_text(given.get("name"),60,"name")
        if "also" in given:
            _need(isinstance(given["also"],list) and len(given["also"])<=4,"also");out["also"]=[_text(a,60,"also") for a in given["also"]]
        if "state" in given:_need(given["state"] in ("on","off"),"state");out["state"]=given["state"]
    elif kind=="choose":out["entry"]=_text(given.get("entry"),120,"entry")
    elif kind=="fill":out.update(field=_text(given.get("field"),80,"field"),text=_text(given.get("text"),500,"text"))
    elif kind=="keys":
        out["keys"]=_chord(given.get("keys"));_need(out["keys"],"keys")
    elif kind=="scroll":
        amount=given.get("amount",5);_need(given.get("direction") in ("up","down") and type(amount) is int and 1<=amount<=20,"scroll");out.update(direction=given["direction"],amount=amount)
    elif kind=="read":
        out["folder"]=_path(given.get("folder"))
        masks=[m.strip() for m in re.split("[;,|]",_text(given.get("pattern","*"),80,"pattern")) if m.strip()]
        _need(0<len(masks)<=8 and not any(re.search(r'[\\/:<>"\x00-\x1f]',m) for m in masks),"pattern");out["pattern"]=masks
        name=_text(given.get("save_as"),30,"save_as");_need(re.fullmatch(r"\w+",name),"save_as");out["save_as"]=name;lists.add(name)
    elif kind=="file":
        _need(given.get("op") in ("copy","move","new_folder"),"op");out["op"]=given["op"];marks=("month","year") if item else ()
        to=_text(given.get("to"),200,"path",True)
        if item:to=re.sub(r"[\\/]\{item\}$","",to) # The file keeps its name anyway.
        out["to"]=_path(to,marks,2 if given["op"]=="new_folder" else 1)
        if given["op"]=="new_folder":_need("from" not in given,"from")
        elif item:_need(given.get("from")=="{item}","from");out["from"]="{item}"
        else:out["from"]=_path(given.get("from"),(),2)
    elif kind=="wait":out["for"]=_text(given.get("for"),80,"for")
    elif kind=="repeat":
        _need(given.get("over") in lists,"over");out.update(over=given["over"],plan=_steps(given.get("plan"),count,lists,depth+1,True))
    elif kind=="if":
        out["see"]=_text(given.get("see"),80,"see");_need("then" in given or "else" in given,"if")
        # A list that is only looked up in one branch is not known after it.
        for branch in ("then","else"):out[branch]=_steps(given[branch],count,set(lists),depth+1,False) if branch in given else []
    return out

def _steps(raw,count,lists,depth=0,item=False):
    _need(isinstance(raw,list) and raw and depth<=2,"plan")
    return [_step(s,count,lists,depth,item) for s in raw]

def validate(raw):
    """The plan in its plain form, with only known fields. ValueError when anything in it is unknown, too long or of another type: then nothing of it is done."""
    _need(isinstance(raw,dict) and set(raw)<={"v","plan","expect","ask"} and type(raw.get("v")) is int and raw["v"]==1,"form")
    out=dict(v=1,plan=[]);ask=raw.get("ask") or "";expect=raw.get("expect") or {}
    if ask:
        # A question for the person never asks for secrets and leads to no address.
        out["ask"]=_text(ask,200,"ask");_need("://" not in ask and not careful([ask]),"ask")
    _need(isinstance(raw.get("plan"),list) and (raw["plan"] or ask),"plan")
    if raw["plan"]:out["plan"]=_steps(raw["plan"],[0],set())
    _need(isinstance(expect,dict) and set(expect)<={"name","state"} and expect.get("state","") in ("","on","off","gone"),"expect")
    if expect.get("name"):out["expect"]=dict(name=_text(expect["name"],80,"expect"),state=expect.get("state",""))
    else:_need(not expect.get("state"),"expect")
    return out

def every(steps):
    for s in steps:
        yield s
        for part in ("plan","then","else"):yield from every(s.get(part) or [])

def careful(texts):
    """Words that can send, delete, pay, allow or throw away. The usual way, with its questions, takes over there."""
    return any(re.search(spoken,t,re.I) for t in texts for spoken in (rt.spoken("expert_not_alone"),rt.spoken("expert_discards")))

def step_texts(step):
    return [v for k in ("name","entry","field","text","address") for v in [step.get(k)] if v]+[*(step.get("also") or [])]

def from_fields(found):
    """The steps of the short form as a plan, when there is more among them than opening and pressing. None leaves the answer as it is."""
    rows=found.get("do");ask=found.get("ask") if isinstance(found.get("ask"),str) else ""
    if not isinstance(rows,list):rows=[]
    if not ask.strip() and not any(isinstance(r,dict) and "do" in r for r in rows):return None
    steps=[]
    for r in rows:
        if isinstance(r,dict) and "do" not in r:
            if not any(r.values()):continue # An empty row of the form.
            if set(r)<={"open","go"}:r=dict(do="open",address=r["go"]) if r.get("go") else dict(do="open",name=r.get("open"))
            elif "press" in r and not r.get("open"):r=dict(do="press",name=r["press"],**{k:v for k,v in r.items() if k not in ("press","open","go")})
        # The program and then its address: only the page is opened.
        if isinstance(r,dict) and r.get("do")=="open" and r.get("address"):
            r={k:v for k,v in r.items() if k!="name"}
            if steps and isinstance(steps[-1],dict) and steps[-1].get("do")=="open":steps.pop()
        # Windows + arrow is a place for the window that was opened last. Other key combinations are no label of a button.
        if isinstance(r,dict) and r.get("do")=="keys" and str(r.get("keys") or "").strip().casefold().startswith("win"):r=dict(do="press",name=r["keys"])
        if isinstance(r,dict) and r.get("do")=="press" and re.match(r"\s*(?:win(?:dows)?(?: key)?|ctrl|alt|shift)\s*\+",str(r.get("name") or ""),re.I):
            to=re.search(r"(left|right|up|down)",r["name"],re.I);last=next((s.get("name") for s in reversed(steps) if isinstance(s,dict) and s.get("do")=="open"),"")
            if not to or not last or not r["name"].strip().casefold().startswith("win"):continue
            r=dict(do="window",name=last,place=dict(up="maximize",down="minimize").get(to[1].lower(),to[1].lower()))
        if isinstance(r,dict) and r.get("do")=="window" and r in steps:continue
        steps.append(r)
    # A sentence cannot be looked for on the screen. Windows and files prove themselves with every step.
    told=found.get("expect") if isinstance(found.get("expect"),dict) else {}
    labels={str(s.get(k) or "").casefold() for s in steps if isinstance(s,dict) for k in ("name","entry") if s.get("do") in ("press","choose")}
    if str(told.get("name") or "").casefold() not in labels:told={}
    try:return validate(dict(v=1,plan=steps,expect=told,ask=ask.strip()))
    except (ValueError,TypeError) as exc:rt.diagnostic("expert_plan",stage="refused",reason=str(exc)[:20] if type(exc) is ValueError else type(exc).__name__,steps=len(rows));return None

# Only added when the words of the request can need it: every word of the form costs time.
FORM=(' do also takes these entries, only when needed: {"do":"window","name":"","place":"left|right|top|bottom|center|maximize|minimize|restore"}; {"do":"close","name":""}; {"do":"close","others":true,"keep":[""]}; {"do":"choose","entry":""}; '
    '{"do":"fill","field":"","text":""}; {"do":"keys","keys":"ctrl+f"}; {"do":"scroll","direction":"down","amount":5}; {"do":"wait","for":""}; {"do":"if","see":"","then":[],"else":[]}; {"do":"read","folder":"Downloads","pattern":"*.pdf","save_as":"a"}; '
    '{"do":"repeat","over":"a","plan":[{"do":"file","op":"copy|move|new_folder","from":"{item}","to":"Documents/{year}-{month}"}]}. Files are always handled with read, repeat and file, never with File Explorer, presses or keys. Make a new folder first, with to only. Only these entries exist. Also give "expect":{"name":"exact label of the last switch, empty for windows and files","state":"|on|off|gone"} and "ask": one question, only when the request cannot be understood at all; where there is a usual choice, take it, such as files by the date of their last change, and tell it in say.')

def form(goal):
    return FORM if re.search(rt.spoken("expert_plan_wanted"),str(goal or ""),re.I) else ""

def user_folders():
    from win32com.shell import shell,shellcon
    out={}
    for name in ROOTS.values():
        try:out[name]=Path(shell.SHGetKnownFolderPath(getattr(shellcon,"FOLDERID_"+name),0,None))
        except Exception:rt.check_cancellation()
    return out

def label(step):
    """One step in plain words, in the language of the person."""
    kind=step["do"];tr=rt.tr;item=lambda t:tr("expert.every_file") if t=="{item}" else t.replace("{year}",tr("expert.year")).replace("{month}",tr("expert.month"))
    if kind=="open":return tr("expert.open",step.get("name") or step["address"])
    if kind=="window":return tr("expert.window_"+step["place"],step["name"])
    if kind=="close":return tr("expert.close_others",", ".join(step["keep"])) if step.get("others") else tr("expert.close",step["name"])
    if kind=="press":return tr("expert.press",step["name"])
    if kind=="choose":return tr("expert.choose",step["entry"])
    if kind=="fill":return tr("expert.fill",step["field"])
    if kind=="keys":return tr("expert.keys",rt.INSTANT_KEYS[step["keys"]].replace(" ","+"))
    if kind=="scroll":return tr("expert.scroll_"+step["direction"])
    if kind=="file":return tr("expert.file_new_folder",item(step["to"])) if step["op"]=="new_folder" else tr("expert.file_"+step["op"],item(step["from"]),item(step["to"]))
    if kind=="read":return tr("expert.read",", ".join(step["pattern"]),step["folder"])
    if kind=="wait":return tr("expert.wait",step["for"])
    if kind=="repeat":return "; ".join(label(s) for s in step["plan"])
    return tr("expert.look",step["see"])

class Runner:
    def __init__(self,source,emit,read):
        # The tools get a copy, as every other quick way does. A request that goes on to the model starts clean, and is told what was done.
        self.source=source;self.emit=emit;self.refused=False;self.answer=read;self.req=dict(source,_agent_execution=True,_is_instant=True,directVisualProfile=False);self.req.setdefault("_task_began",time.time())
        self.handle=source.get("externalWindow") or 0;self.opened={};self.lists={};self.skipped=[];self.left=[];self.said=[];self.page=False;self.roots=None;self.listed=False;self.files=""

    def read(self):
        """The answer of the person to a question of a tool. After a no nothing is asked again."""
        frame=self.answer()
        if not isinstance(frame,dict) or not frame.get("approve"):self.refused=True
        return frame

    def call(self,tool,**arguments):
        return json.loads(rt.mcp(self.req,"call",{"name":"yak."+tool,"arguments":arguments},self.emit,self.read))

    def quiet(self,kind,*values,**details):
        if kind in ("answer","providerError"):self.said.append((kind,str(values[0]) if values else ""))
        else:self.emit(kind,*values,**details)

    def instant(self,text,plan,seconds=0):
        """One plain command on its existing way. False: nothing was sent."""
        import win32gui,win32process
        until=time.monotonic()+seconds;where={}
        if self.handle and win32gui.IsWindow(self.handle):where=dict(externalWindow=self.handle,externalPid=win32process.GetWindowThreadProcessId(self.handle)[1])
        while True:
            rt.check_cancellation();self.said.clear();source=dict(self.source,goal=text,_instant_plan=dict(plan),**where)
            if rt.instant_command(source,self.quiet,self.read):break
            if self.refused:raise Stop("refused")
            if time.monotonic()>=until:return False
            time.sleep(.15)
        last=self.said[-1] if self.said else ("","")
        if last[0]!="answer" or last[1] in (rt.tr("instant.unchanged",text),rt.tr("instant.unknown",text)):raise Stop("effect",True)
        return True

    def work_window(self):
        """The window to work in, still there and without a question of its own in front of it. Such a question is for the person."""
        import win32gui,win32process,__main__ as host
        if not self.handle or not win32gui.IsWindow(self.handle):raise Stop("window")
        for h in rt.program_windows(self.handle):
            # Some small programs are a dialog themselves. A question belongs to another window.
            box=rt.message_box(h) if win32gui.GetWindow(h,4) else None
            if box and box["text"] and len(box["buttons"])<=3:raise Stop("message")
        if not rt.quiet_mode(self.req) and (win32gui.IsIconic(self.handle) or win32gui.GetForegroundWindow()!=self.handle):
            try:rt.present_user_window(self.handle,host.window_identity(self.handle))
            except InterruptedError:raise
            except Exception:rt.check_cancellation();raise Stop("window")
        return win32process.GetWindowThreadProcessId(self.handle)[1]

    def follow(self,pid):
        """A window that the step opened in the same program is worked in next."""
        import win32gui,win32process
        front=win32gui.GetForegroundWindow()
        try:
            if front and front!=self.handle and rt.program_key(front,win32process.GetWindowThreadProcessId(front)[1])[0]==rt.program_key(self.handle,pid)[0]:self.handle=front
        except Exception:rt.check_cancellation()

    def windows(self):
        """The windows that a person sees on the taskbar, without Yak itself and without the desktop."""
        import win32gui
        out=[]
        for w in rt.windows_by_program(self.source):
            try:kind=win32gui.GetClassName(w["handle"])
            except Exception:continue
            if w["pid"]!=self.source.get("host") and w["program"] not in ("heyyak.exe","yakcalibration.exe") and kind not in ("Progman","WorkerW","Shell_TrayWnd"):out.append(dict(w,kind=kind))
        return out

    def named(self,name,rows,wide=False):
        """The windows that this name means. wide: any window that could be meant, for those that must stay."""
        plain=lambda t:re.sub(r"[\W_]","",t.casefold());want=name.casefold();mine=self.opened.get(want)
        if mine and not wide and any(w["handle"]==mine for w in rows):return [w for w in rows if w["handle"]==mine]
        def fits(w):
            title=w["title"].casefold();stem=w["program"].removesuffix(".exe")
            if wide and (want in title or len(plain(name))>3 and plain(name) in plain(stem)) or w["handle"]==mine:return True
            return title==want or title.startswith(want+" - ") or re.split(r" [-\u2013\u2014] ",title)[-1]==want or stem==want or len(plain(name))>3 and plain(stem).endswith(plain(name))
        found=[w for w in rows if fits(w)]
        if not found:
            program=rt.program_meant(name,rows);found=[w for w in rows if program and w["program"]==program]
        return found if wide else [w for w in found if not w.get("minimized")] or found

    def one(self,name):
        rows=self.named(name,self.windows())
        now=[w for w in rows if w["handle"]==self.handle]
        if not rows:raise Stop("name")
        if len(rows)>1 and not now:raise Stop("several")
        return (now or rows)[0]

    def seen(self,name):
        import win32gui
        want=name.casefold()
        if any(want in w["title"].casefold() for w in self.windows()):return True
        return bool(self.handle and win32gui.IsWindow(self.handle) and win32gui.IsWindowVisible(self.handle) and any(want in str(line).casefold() for line in rt.visible_labels(self.handle,6000,.8) or []))

    def do_open(self,step,after):
        import win32gui
        text=label(step);fronts=set();win32gui.EnumWindows(lambda h,_:fronts.add(h) or True,None);writes=False;self.page=False
        for s in every(after):
            if s["do"] in ("open","window"):break
            writes=writes or s["do"] in WRITES
        if "address" in step:
            self.source["_address_words"]=json.dumps([step["address"]])
            good=self.instant(text,dict(kind="address",url=step["address"],app="default",new=False,same=False));self.page=True
        else:good=self.instant(text,dict(kind="open",name=step["name"],**({"new":True} if writes else {})))
        if not good:raise Stop("open")
        # A program that waits for an answer of the person is not simply open.
        if "name" in step and self.said[-1][1] not in (rt.tr("instant.opened",step["name"]),rt.tr("instant.opened_quietly",step["name"])):raise Stop("open",True)
        handle=(rt.program_in_use(self.source) or {}).get("window_handle")
        if not handle:raise Stop("open",True)
        # Nothing is written into work that was open already.
        if writes and "name" in step and handle in fronts:raise Stop("not_new",True)
        self.handle=handle;self.opened[(step.get("name") or step["address"]).casefold()]=handle

    def do_window(self,step,after):
        import win32gui,__main__ as host
        row=self.one(step["name"]);handle=row["handle"];place=step["place"];front=win32gui.GetForegroundWindow()
        operation=place if place in ("maximize","minimize") else "place" if place in PLACES else "restore" if win32gui.IsIconic(handle) else "unmaximize"
        target=rt.bind_observation_window(host.window_identity(handle),self.req)
        got=self.call("window_present",target=target,operation=operation,**(dict(corner=PLACES[place]) if place in PLACES else {}))
        small=bool(win32gui.IsIconic(handle));large=bool(rt.window_is_maximized(handle))
        good=small if place=="minimize" else large and not small if place=="maximize" else got.get("placement_verified") is True and not small if place in PLACES else not small and not (operation=="unmaximize" and large)
        if rt.quiet_mode(self.req) and front!=handle:rt.give_front_back(front,self.req)
        if not good:raise Stop("effect",True)
        if place!="minimize":
            self.handle=handle;self.page=False;self.req.pop("_window_noted",None);rt.note_program(self.req,dict(result=json.dumps(dict(hwnd=handle))))

    def asked_to_close(self,row):
        goal=str(self.source.get("goal") or "")
        return row["handle"] in self.opened.values() or bool(row.get("person_may_mean_this_by")) or rt.tab_named(goal,row["title"]+" "+row["program"].removesuffix(".exe")) or bool(re.search(rt.spoken("many_windows"),goal,re.I))

    def close(self,row,named=False):
        """The same request as the X button, once. A window that stays has a reason, and that is for the person."""
        import win32gui
        handle=row["handle"]
        # What runs in a command line window would end without a question. A window with a question of its own is left alone as well.
        if row["kind"] in CONSOLES or not win32gui.IsWindowEnabled(handle) or row.get("is_a_message") and not (named and not win32gui.GetWindow(handle,4)):self.left.append(row["title"]);return False
        if not self.listed:
            offset=0;self.listed=True
            for _ in range(8):
                page=self.call("list_windows",offset=offset) if offset else self.call("list_windows")
                offset=page.get("next_offset") or 0
                if not offset:break
        try:self.call("window_close",handle=handle,pid=row["pid"],title=win32gui.GetWindowText(handle))
        except rt.NativeExecutionError as exc:
            rt.check_cancellation()
            if exc.category in ("window_not_asked","other_window_not_asked"):raise Stop("not_asked")
            if win32gui.IsWindow(handle):self.left.append(row["title"]);return False
        until=time.monotonic()+3
        while win32gui.IsWindow(handle) and win32gui.IsWindowVisible(handle) and time.monotonic()<until:
            rt.check_cancellation()
            if rt.waiting_message(handle):break
            time.sleep(.1)
        if win32gui.IsWindow(handle) and win32gui.IsWindowVisible(handle):self.left.append(row["title"]);return False
        if self.handle==handle:self.handle=0
        return True

    def do_close(self,step,after):
        self.left=[];self.listed=False;closed=0
        if not step.get("others"):
            row=self.one(step["name"])
            if not self.asked_to_close(row):raise Stop("not_asked")
            closed+=self.close(row,True)
        else:
            if not re.search(rt.spoken("many_windows"),str(self.source.get("goal") or ""),re.I):raise Stop("not_asked")
            rows=self.windows();keep=set(self.opened.values())
            for name in step["keep"]:
                found=self.named(name,rows,True)
                # What should stay is not found: then nothing is closed at all.
                if not found:raise Stop("keep")
                keep|={w["handle"] for w in found}
            tried=set()
            while True:
                rt.check_cancellation();todo=[w for w in self.windows() if w["handle"] not in keep|tried]
                if not todo:break
                for w in todo:rt.check_cancellation();tried.add(w["handle"]);closed+=self.close(w)
            if len(rt.everything_open(self.source))>=20:raise Stop("many",True) # The list of windows ends there, so there may be more.
        if self.left:raise Stop("left_open",True,tell=rt.tr("expert.left_open",closed,", ".join(t[:60] for t in self.left[:6])))

    def do_press(self,step,after):
        pid=self.work_window()
        if not self.instant(label(step),dict(kind="named",name=step["name"],clicked=True,advised=True,also=step.get("also") or [],state=step.get("state")),8 if self.page else 3):raise Stop("name")
        self.page=False;self.follow(pid)

    def do_choose(self,step,after):
        pid=self.work_window();text=label(step);until=time.monotonic()+(8 if self.page else 3)
        while not self.instant(text,dict(kind="entry",name=step["entry"],open=False)) and not self.instant(text,dict(kind="named",name=step["entry"],clicked=True,advised=True,also=[],state=None)):
            if time.monotonic()>=until:raise Stop("name")
            time.sleep(.15)
        self.page=False;self.follow(pid)

    def do_fill(self,step,after):
        import __main__ as host
        self.work_window();target=rt.bind_observation_window(host.window_identity(self.handle),self.req);self.req["_in_use_window"]=self.handle;until=time.monotonic()+(8 if self.page else 3);want=step["field"].casefold()
        while True:
            rt.check_cancellation();page=self.call("control_list",target=target,query=step["field"],limit=20)
            rows=[r for r in page.get("items") or [] if "fill" in (r.get("actions") or []) and " ".join(str(r.get("label") or "").replace("&","").split()).strip(" :*").casefold()==want.strip(" :*")]
            if rows or time.monotonic()>=until:break
            time.sleep(.2)
        if len(rows)!=1 or page.get("next_offset") is not None:raise Stop("name")
        # Only an empty field takes it: the tool refuses to write over anything.
        got=self.call("control_action",target=page.get("window_target") or target,ref=rows[0]["ref"],operation="fill",text=step["text"])
        if got.get("verified") is not True:raise Stop("effect",True)
        self.page=False

    def do_keys(self,step,after):
        pid=self.work_window()
        if not self.instant(label(step),dict(kind=step["keys"])):raise Stop("keys")
        self.follow(pid)

    def do_scroll(self,step,after):
        self.work_window()
        if not self.instant(label(step),dict(kind="scroll",ticks=step["amount"]*(1 if step["direction"]=="up" else -1))):raise Stop("scroll")

    def do_wait(self,step,after):
        until=time.monotonic()+10
        while not self.seen(step["for"]):
            rt.check_cancellation()
            if time.monotonic()>=until:raise Stop("wait")
            time.sleep(.3)

    def do_if(self,step,after):
        self.steps(step["then"] if self.seen(step["see"]) else step["else"],after)

    def place(self,path):
        """The real place on the disk. It must lie in the person's own folder after every link was followed too."""
        parts=path.split("/")
        if self.roots is None:self.roots=user_folders()
        root=self.roots.get(parts[0])
        if not root:raise Stop("folder")
        out=root.joinpath(*parts[1:]);real=out.resolve()
        if real!=out or root!=real and root not in real.parents:raise Stop("folder")
        return out

    def do_read(self,step,after):
        folder=self.place(step["folder"]);found={}
        for mask in step["pattern"]:
            offset=0
            while len(found)<=MOST_FILES:
                rt.check_cancellation();page=self.call("directory_scan",path=str(folder),pattern=mask,limit=200,offset=offset)
                if page.get("exists") is False:raise Stop("folder")
                for row in page.get("entries") or []:
                    if not row["directory"] and not NOT_FILES.fullmatch(Path(row["path"]).name):found[row["path"]]=row["modified"]
                offset=page.get("next_offset")
                if not offset:break
        self.lists[step["save_as"]]=list(found.items())

    def do_file(self,step,after,item=None):
        to=step["to"]
        if item:
            when=time.localtime(item[1]);to=to.replace("{year}","%04d"%when.tm_year).replace("{month}","%02d"%when.tm_mon)
        target=self.place(to)
        if step["op"]=="new_folder":
            # One level after the other, and only below the own folder, which is always there.
            for folder in [f for f in reversed([target,*target.parents]) if self.roots[to.split("/")[0]] in f.parents]:
                if folder.is_dir():continue
                self.call("folder_create",path=str(folder))
                if not folder.is_dir():raise Stop("effect",True)
            return True
        source=Path(item[0]) if item else self.place(step["from"]);end=target/source.name
        if not source.is_file():raise Stop("file")
        if not target.is_dir():raise Stop("folder")
        # Nothing is ever replaced. What is there already stays, and the person hears of it.
        if end.exists():self.skipped.append(source.name);return False
        size=source.stat().st_size
        try:got=self.call("file_"+step["op"],path=str(source),destination=str(end))
        except InterruptedError:raise
        except Exception as exc:
            rt.check_cancellation()
            # The disk itself says whether anything happened.
            if source.is_file() and not end.exists():raise Stop("file_tool")
            # Another program may have put a file there at the same moment.
            if source.is_file() and step["op"]=="move":self.skipped.append(source.name);return False
            raise Stop("file_tool",True) from exc
        if got.get("verified") is not True or not end.is_file() or end.stat().st_size!=size or (step["op"]=="move")==source.exists():raise Stop("effect",True)
        return True

    def do_repeat(self,step,after):
        if step["over"] not in self.lists:raise Stop("list")
        items=self.lists[step["over"]];ready=0;self.files=""
        try:
            for item in items[:MOST_FILES]:
                for inner in step["plan"]:rt.check_cancellation();self.do_file(inner,after,item)
                ready+=1;self.files=rt.tr("expert.files",ready,len(items));self.emit("toolStep",self.files)
        except InterruptedError:raise
        except Exception as exc:
            rt.check_cancellation();stop=stopped(exc)
            stop.note="%d of %d files were done and must not be done again."%(ready,len(items));stop.sent=stop.sent or ready>0;raise stop
        if len(items)>MOST_FILES:raise Stop("more",True,note="The first %d files were done and must not be done again. There are more."%MOST_FILES)

    def steps(self,steps,after=()):
        for i,step in enumerate(steps):self.step(step,[*steps[i+1:],*after])

    def step(self,step,after):
        rt.check_cancellation()
        if careful(step_texts(step)):raise Stop("careful")
        getattr(self,"do_"+step["do"])(step,after)

    def proof(self,expect):
        """What should be seen at the end, read from Windows."""
        import __main__ as host
        until=time.monotonic()+3
        while True:
            rt.check_cancellation();state=expect["state"]
            if state in ("on","off"):
                if self.handle:
                    target=rt.bind_observation_window(host.window_identity(self.handle),self.req);rows=[r for r in self.call("control_list",target=target,query=expect["name"],limit=20).get("items") or [] if str(r.get("label") or "").casefold()==expect["name"].casefold() and r.get("now") in ("on","off",0,1)]
                    if len(rows)==1 and rows[0]["now"] in ((state,1) if state=="on" else (state,0)):return True
            elif self.seen(expect["name"])==(state!="gone"):return True
            if time.monotonic()>=until:return False
            time.sleep(.3)

def stopped(exc):
    """Every failure of a tool as the end of the plan. A tool that may have acted is never called again for the same step."""
    if isinstance(exc,Stop):return exc
    before=isinstance(exc,(rt.NativeActionRejected,PermissionError))
    return Stop("tool_"+(getattr(exc,"category",None) or type(exc).__name__),not before)

def allowed(plan,goal):
    """An expert cannot bring in work that nobody asked for: windows are closed and files are moved only when the words of the person say something like that."""
    steps=list(every(plan["plan"]))
    return not (any(s["do"]=="close" for s in steps) and not re.search(rt.spoken("expert_closes"),goal,re.I) or any(s["do"]=="file" for s in steps) and not re.search(rt.spoken("expert_files"),goal,re.I))

def run(req,emit,read):
    """Carry out the plan that lies in the answer of the expert. True: the request is answered. False: the usual way goes on from what is told in _steps_done; done steps are not repeated."""
    began=time.monotonic();said=req.get("_expert_said") or {};fields=said.get("fields") or {};goal=str(req.get("goal") or "")
    def end(stage,**more):rt.diagnostic("expert_plan",stage=stage,duration_ms=round((time.monotonic()-began)*1000),**more)
    # A plan that did not lead to the end is not kept as one that worked.
    def drop():
        rest={k:v for k,v in fields.items() if k!="plan"};req["_expert_said"]=dict(said,fields=rest)
        if req.get("_web_evidence") is said:req["_web_evidence"]=dict(req["_expert_said"],snippets=[json.dumps(rest,ensure_ascii=False)[:2500]])
    try:plan=validate(fields.get("plan"))
    except (ValueError,TypeError):drop();end("refused");return False
    if req.get("mode")!="chat" or req.get("readOnly") is True or not allowed(plan,goal):drop();end("not_asked");return False
    if plan.get("ask"):drop();end("ask");emit("answer",rt.tr("expert.asks",plan["ask"]),reason="clarification");return True
    steps=plan["plan"];labels=[label(s)[:120] for s in steps];runner=Runner(req,emit,read);rt.set_agent_guard(runner.req)
    # In a browser without an address the page in front is the person's own.
    for i,s in enumerate(steps):
        if s["do"]=="open" and "name" in s and any(x["do"] in PRESSES for x in every(steps[i+1:i+2])) and rt.program_browser(s["name"],runner.req,emit,read):drop();end("no_address");return False
    rt.plan_state.update(asked=True,own=True,steps=labels,at=1);rt.plan_state.pop("shown",None);rt.plan_show()
    done=[];stop=None
    for i,step in enumerate(steps):
        try:runner.step(step,steps[i+1:])
        except InterruptedError:raise
        except Exception as exc:
            rt.check_cancellation();stop=stopped(exc)
            # The person said no. That is an answer, and no other way around it is looked for.
            if runner.refused:stop=Stop("refused",tell=rt.tr("expert.refused"),note=stop.note)
            break
        done.append(i);rt.plan_state["at"]=min(i+2,len(steps));rt.plan_show()
    if not stop and plan.get("expect"):
        try:proven=runner.proof(plan["expect"])
        except InterruptedError:raise
        except Exception:rt.check_cancellation();proven=False
        if not proven:stop=Stop("unproven")
    skipped=" "+rt.tr("expert.skipped",len(runner.skipped),", ".join(n[:60] for n in runner.skipped[:6])) if runner.skipped else ""
    left=labels[len(done):]
    if stop and stop.stage=="unproven":left=[rt.tr("expert.check",plan["expect"]["name"])]
    req["_expert_plan_result"]=dict(done=done,stopped=stop.stage if stop else "",at=len(done) if stop else None,sent=bool(stop and stop.sent),skipped=len(runner.skipped))
    end(stop.stage if stop else "complete",steps=len(steps),done=len(done),skipped=len(runner.skipped))
    if not stop:
        req["_expert_row_done"]=True
        if said.get("own"):req.pop("_expert_said",None)
        else:rt.expert_keep(req)
        rt.plan_show(True);emit("answer",rt.tr("expert.did_all" if said.get("own") else "expert.done"," → ".join(labels))+skipped);return True
    drop()
    if stop.tell:
        emit("answer"," ".join([stop.tell,*([runner.files+"."] if runner.files and steps[len(done)]["do"]=="repeat" else []),*([rt.tr("expert.did"," → ".join(labels[i] for i in done))] if done else []),*([rt.tr("expert.not_done"," → ".join(left[1:]))] if left[1:] else [])])+skipped);return True
    # A close request that was sent is told to the usual way, or the end of that window could not be proven there.
    for key in ("_closed_window_bindings","_closed_titles","_close_sent"):
        if runner.req.get(key):req[key]=dict(runner.req[key])
    # Only rules and numbers, no names of files: the model that goes on may be on another computer.
    told=[dict(action="control_action",note="Yak did this step: "+labels[i]) for i in done]
    if stop.sent:told.append(dict(action="control_action",note="Yak sent this step, but its result is not proven. Look before anything is sent again: "+left[0]+(" "+stop.note if stop.note else "")))
    if runner.skipped:told.append(dict(action="path_info",note="%d files were left alone, because a file with the same name is there already."%len(runner.skipped)))
    if told:req.setdefault("_steps_done",[]).extend(told)
    if done:rt.plan_state.update(asked=True,row_done=[labels[i] for i in done],row_left=left)
    if runner.handle:
        import win32gui,win32process
        if win32gui.IsWindow(runner.handle):req.update(externalWindow=runner.handle,externalPid=win32process.GetWindowThreadProcessId(runner.handle)[1])
    return False
