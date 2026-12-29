# User-facing text must use translation keys only, including English. Edit language resources first.
"""Makes a configuration that already works faster, the way a careful person does it: keep it as the base, change one setting only, keep what helps, go to the next setting, and join settings at the end.

Nothing here knows a card by its name. Which settings there are, which values fit and in which order they are tried follows from the engine, from the devices that the driver reports and from what was measured on this computer."""
import psutil
import bench,optimizer

MOST=10          # Values of one setting.
REAL=.01         # A smaller gain is not worth a change. Every gain is measured a second time before it counts.
ROUNDS=3
USUAL=dict(way="layer",guess="none",flash="auto",pack="f16",repack="on",host="on",offload="on",load_mode="auto") # What an engine does when nothing is said. Setting it changes nothing.
ORDER=("split","layers","experts_out","cards","batch","guess","ahead","draft_min","draft_p","pack","flash","logical_batch","ffn","threads","threads_batch","offload","cache","cpu_share","way","main_gpu","prio","poll","reuse","load_mode","host","repack")
HELPERS=("ahead","draft_min","draft_p") # They belong to the guessing and come after it.
APART=("eyes","see_min","see_max","talk","overrides","keep","host_cache","cache_fit","context","mtp","use_draft") # They change what the model sees or keeps, or belong to a place of their own.
FIRST={"batch":512,"logical_batch":2048,"ffn":0,"ahead":8,"poll":50,"prio":0,"reuse":0,"draft_min":0}

def spread(values):
    """At most five values on one side, the near ones close together and the far ones wide apart."""
    return values if len(values)<=5 else [values[i] for i in sorted({min(len(values)-1,n) for n in (0,1,3,6,10)})]
def shares(now,layers=0):
    """Other ways to divide the model between two or more cards. Points move from one card to another."""
    whole=sum(now) or 1;base=[round(100*x/whole) for x in now];base[base.index(max(base))]+=100-sum(base);sides=[]
    for to in range(len(base)):
        for away in range(len(base)):
            if to==away:continue
            side=[]
            for n in [max(1,round(100*k/layers)) for k in (1,2,3,5,8)] if layers else (2,4,7,11,16): # A card takes whole layers. Smaller steps change nothing.
                new=list(base);new[to]+=n;new[away]-=n
                if new[away]>0:side.append(new)
            sides.append(side)
    if len(sides)>2:sides=[s[:max(1,MOST//len(sides))] for s in sides]
    return sides
def ladder(k,values,base,layers=0):
    """The values to try, as sides that each lead away from the value in use."""
    now=base.get(k)
    if k in optimizer.ALLOWED_ENV:now=(base.get("env") or {}).get(k)
    if k=="split":return shares(now,layers) if now and len(now)>1 else []
    if k in ("experts_out","layers") and now is None:return []
    if len(values)<2 and now in values:return []
    if not optimizer.ordinal(values):return [[v for v in values if v!=now and not (now is None and v==USUAL.get(k))][:MOST]]
    # What the engine does when nothing is said: writing on the real cores, reading on as many as writing.
    cores=psutil.cpu_count(logical=False) or 1
    now=now if isinstance(now,(int,float)) else cores if k=="threads" else base.get("threads") or cores if k=="threads_batch" else FIRST.get(k)
    ranked=sorted(set(values))
    if now is None:return [spread(ranked)]
    if k=="batch":ranked=sorted({*ranked,*(v+v//2 for v in ranked[:-1] if 512<=v<4096)}) # The steps of the engine are wide. One more lies between two of them.
    return [spread([v for v in ranked if v>now]),spread([v for v in reversed(ranked) if v<now])]
def settings(g):
    """The settings of this engine in the order of what they usually bring."""
    table={k:v for name,space in g["space"].items() if name!="P" or not str(g["way"]).startswith("cpu") for k,v in space.items() if k not in APART}
    place=lambda k:ORDER.index(k) if k in ORDER else len(ORDER)
    names=sorted(table,key=lambda k:(k in HELPERS,place(k)))
    at=names.index("guess")+1 if "guess" in names else len(names);helpers=[k for k in names if k in HELPERS];names=[k for k in names if k not in HELPERS]
    return names[:at]+helpers+names[at:],table

class Climb:
    """measure(layout,again) gives the stored or new row of a layout, or nothing when the person stopped."""
    def __init__(self,g,about,start,measure,more,say,ident=repr):
        self.ident=ident # Two layouts with the same mark are the same test.
        self.g=g;self.about=about;self.base=start;self.first=start;self.measure=measure;self.more=more;self.say=say;self.near=[];self.left=0;self.number=0;self.tried=set()
    def fits(self,layout):
        return all(layout.get(k) in values for k,(_,values) in self.g["rules"].items() if k!="split") and optimizer.valid(self.g,self.about,layout)
    def told(self,k,state,values,row=None,of=0,turn=0):
        self.say(event="speed_improve",setting=k,state=state,index=self.number,of=of,turn=turn,values=values,base=self.base["step"],start=self.first["step"],gain=round(100*(values[0]["step"]/row["step"]-1),1) if row and values and values[0].get("step") else 0)
    def surely(self,row):
        """A gain counts when a second measurement shows it too, and when the answers are right."""
        if not row or not row.get("ok") or row["step"]>self.base["step"]*(1-REAL):return None
        again=self.measure(row["layout"],True)
        if not again:return None
        last=[s["step"] for s in again.get("samples",[]) if s.get("ok") and s.get("bench")==bench.VERSION][-2:]
        return again if again.get("ok") and bench.passed(again) and again["step"]<=self.base["step"]*(1-REAL) and all(x<self.base["step"] for x in last) else None
    def one(self,k,sides,of,turn):
        """Changes one setting and nothing else. A side ends when two steps on it brought nothing, or when it does not fit."""
        base=self.base;layout=base["layout"];now=(layout.get("env") or {}).get(k) if k in optimizer.ALLOWED_ENV else layout.get(k)
        shown=[dict(value=now,step=base["step"],state="base")];best=None;count=0;choice=not optimizer.ordinal([v for s in sides for v in s]) and k!="split"
        self.told(k,"testing",shown,of=of,turn=turn)
        for side in sides:
            worse=0;last=base["step"]
            for v in side:
                if count>=MOST or not self.more():break
                candidate=optimizer.assign(layout,k,v)
                if self.ident(candidate)==self.ident(layout):continue
                if not self.fits(candidate):
                    if choice:continue
                    break
                shown.append(dict(value=v,state="now"));self.told(k,"testing",shown,of=of,turn=turn)
                row=self.measure(candidate,False)
                if not row:shown.pop();break
                count+=1;good=bool(row.get("ok")) and bench.passed(row)
                shown[-1]=dict(value=v,step=row["step"] if good else 0,state="done" if good else row.get("why") or "wrong")
                self.told(k,"testing",shown,of=of,turn=turn)
                if good and (not best or row["step"]<best["step"]):best=row
                if choice:continue
                # Further away it only gets worse. One clear loss is enough, two small ones as well.
                worse=worse+1 if not good or row["step"]>=min(last,base["step"])*(1-REAL/2) else 0;last=row["step"] if good else last
                if worse>1 or not good or row["step"]>base["step"]*1.05:break
        if best:self.told(k,"again",shown,of=of,turn=turn)
        kept=self.surely(best)
        if kept:
            for one in shown:
                if one.get("step")==best["step"] and one["state"]=="done":one.update(step=kept["step"],state="best")
            self.base=kept
        elif best and best["step"]<base["step"]*(1-REAL/3):self.near.append((k,best["layout"]))
        self.told(k,"stopped" if not self.more() else "helped" if kept else "same" if count else "nothing",shown,kept,of,turn)
        return kept,count
    def room(self):
        """Settings that need less memory on the fullest card, together with a larger share for it."""
        g=self.g;layout=self.base["layout"];cards=layout.get("cards") or []
        if len(cards)<2 or not layout.get("split"):return []
        free={d["id"]:d["free"] for d in g["devices"]};need=lambda l:optimizer.estimate(self.about,l)
        now=need(layout);tight=min(cards,key=lambda c:free.get(c,0)-now.get(c,0));at=cards.index(tight);out=[]
        for k in ("pack","batch"):
            for v in self.table.get(k,()):
                lean=optimizer.assign(layout,k,v)
                if need(lean).get(tight,0)>=now[tight]-20:continue
                wider=[s for side in shares(layout["split"],self.about["layers"]) for s in side if s[at]>100*layout["split"][at]/sum(layout["split"])+1]
                fit=[optimizer.assign(lean,"split",s) for s in wider];fit=[l for l in fit if self.fits(l)]
                if fit:out.append(max(fit,key=lambda l:l["split"][at]))
        return out
    def joined(self,turn,of):
        """Small gains that were too small alone can count together."""
        base=self.base;tries=[]
        def merge(some):
            layout=dict(base["layout"])
            for k,l in some:layout=optimizer.assign(layout,k,(l.get("env") or {}).get(k) if k in optimizer.ALLOWED_ENV else l.get(k))
            return layout
        if len(self.near)>1:
            tries.append(merge(self.near))
            if len(self.near)>2:tries+=[merge([a,b]) for i,a in enumerate(self.near) for b in self.near[:i]]
        tries+=self.room();shown=[dict(value="",step=base["step"],state="base")];best=None;seen=[base["layout"]];count=0
        for layout in tries:
            if count>=MOST or not self.more():break
            if layout in seen or not self.fits(layout):continue
            seen.append(layout);shown.append(dict(value=str(count+1),state="now"));self.told("together","testing",shown,of=of,turn=turn);row=self.measure(layout,False)
            if not row:shown.pop();break
            count+=1;good=bool(row.get("ok")) and bench.passed(row);shown[-1]=dict(value=str(count),step=row["step"] if good else 0,state="done" if good else row.get("why") or "wrong")
            if good and (not best or row["step"]<best["step"]):best=row
        if best:self.told("together","again",shown,of=of,turn=turn)
        kept=self.surely(best)
        if kept:self.base=kept
        self.told("together","helped" if kept else "same" if count else "nothing",shown,kept,of,turn);return kept
    def run(self):
        names,self.table=settings(self.g)
        for turn in range(1,ROUNDS+1):
            helped=[];self.near=[];self.number=0
            plan=[k for k in names if any(ladder(k,self.table[k],self.base["layout"],self.about["layers"]))]
            self.say(event="speed_improve_plan",turn=turn,settings=plan+["together"],base=self.base["step"],start=self.first["step"])
            for at,k in enumerate(plan):
                if not self.more():return self.base
                self.number=at+1;sides=ladder(k,self.table[k],self.base["layout"],self.about["layers"]);self.left=len(plan)-at-1
                if k in HELPERS and not (self.base["layout"].get("guess") or self.base["layout"].get("guesser")):self.told(k,"nothing",[],of=len(plan)+1,turn=turn);continue
                if self.one(k,sides,len(plan)+1,turn)[0]:helped.append(k)
            if not self.more():return self.base
            self.number=len(plan)+1;self.left=0
            both=self.joined(turn,len(plan)+1)
            if not helped and not both:break
            # A new base can move the best place of what helped, and of where the model lies.
            names=[k for k in names if k in helped or k in ("split","experts_out","layers","batch")]
        return self.base

def why(best,rows):
    """Why this place is quicker or slower than the best single card, told only from what was measured here. Rows of an earlier test are not compared."""
    if not best or not best.get("ok") or best.get("older"):return None
    way=str(best.get("way") or optimizer.tuner.way(best["layout"]));kind=way.split(":")[0]
    def quickest(starts):return min((r for r in rows if r.get("ok") and not r.get("older") and str(r.get("way") or "").startswith(starts) and r["layout"].get("engine")==best["layout"].get("engine")),key=lambda r:r["step"],default=None)
    def quiet(r):return not (r["layout"].get("guess") or r["layout"].get("guesser"))
    if kind=="cards":
        # Without the guessing of text, so that only the place differs.
        mine=[r for r in rows if r.get("ok") and not r.get("older") and r.get("way")==way and quiet(r)];single=[r for r in rows if r.get("ok") and not r.get("older") and str(r.get("way") or "").startswith("card:") and quiet(r)]
        if not single:return dict(code="cards_alone_unknown",args=[])
        if not mine:return None
        a=min(single,key=lambda r:r["step"]);b=min(mine,key=lambda r:r["step"]);reads=b["reading"]/max(1,a["reading"]);writes=b["writing"]/max(.1,a["writing"]);faster=b["step"]<a["step"]*.99
        code="cards_read" if faster and reads>1.1 else "cards_write" if faster and writes>1.05 else "cards_both" if faster else "cards_slower" if b["step"]>a["step"]*1.03 else "cards_same"
        return dict(code=code,args=[round(a["reading"]),round(b["reading"]),round(a["writing"],1),round(b["writing"],1)],card=a["way"].split(":")[1])
    if kind=="card":
        other=quickest("cards:")
        return dict(code="card_better",args=[f'{best["step"]:.1f}',f'{other["step"]:.1f}']) if other and other["step"]>best["step"]*1.03 else dict(code="card",args=[])
    return dict(code="memory" if kind in ("card_ram","cards_ram") else "cpu",args=[]) if kind in ("card_ram","cards_ram","cpu") else None
