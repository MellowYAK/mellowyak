# User-facing text must use translation keys only, including English. Edit language resources first.
"""How quick this model could write on this computer at best.

To write one token nearly every weight is read once, so the memory bandwidth divided by the bytes of one token is the limit. Nothing here depends on the name of a card: the driver tells the bandwidth, or a short copy inside the card measures it."""
import ctypes as c,functools,math,re,struct,threading,time
from pathlib import Path
import psutil
import engine,hardware

REAL=.85   # What well made programs reach of the nominal bandwidth.
KEPT=engine.HOME/"bandwidth.json"
SIZES={0:1,1:1,2:2,3:2,4:4,5:4,6:4,7:1,10:8,11:8,12:8};FORMS={0:"B",1:"b",2:"H",3:"h",4:"I",5:"i",6:"f",7:"?",10:"Q",11:"q",12:"d"}

# ---- the model ----
def table(file):
    """The numbers of a GGUF file and the size of each of its tensors."""
    meta={};names=[]
    with open(file,"rb",buffering=1<<20) as f:
        number=lambda form:struct.unpack("<"+form,f.read(struct.calcsize("<"+form)))[0]
        if f.read(4)!=b"GGUF" or number("I")<2:return {},{}
        tensors=number("Q")
        for _ in range(number("Q")):
            key=f.read(number("Q")).decode("utf-8","replace");sort=number("I")
            if sort==8:
                size=number("Q");text=f.read(size) if size<200 else f.seek(size,1) and b"";meta[key]=text.decode("utf-8","replace")
            elif sort==9:
                inner=number("I");count=number("Q")
                if inner==8:
                    for _ in range(count):f.seek(number("Q"),1)
                elif count<=1024 and inner in FORMS:meta[key]=list(struct.unpack(f"<{count}{FORMS[inner]}",f.read(SIZES[inner]*count)))
                else:f.seek(SIZES[inner]*count,1)
            else:meta[key]=number(FORMS[sort])
        for _ in range(tensors):
            name=f.read(number("Q")).decode("utf-8","replace");f.seek(8*number("I")+4,1);names.append((number("Q"),name))
        align=meta.get("general.alignment",32);start=(f.tell()+align-1)//align*align
    names.sort();ends=[at for at,_ in names[1:]]+[Path(file).stat().st_size-start]
    return meta,{name:end-at for (at,name),end in zip(names,ends)}
def parts(file):
    file=Path(file);found=re.search(r"-\d{5}-of-(\d{5})\.gguf$",file.name)
    return sorted(file.parent.glob(re.sub(r"-\d{5}-of-",r"-?????-of-",file.name))) if found else [file]
@functools.lru_cache(maxsize=16)
def weights(file):
    """What one token reads: plain weights, experts (all of them, and the part that is used), and the text that is kept for each token."""
    meta={};sizes={}
    for p in parts(file):
        one,more=table(p);meta={**one,**meta};sizes.update(more)
    arch=meta.get("general.architecture","");value=lambda end,standard=0:meta.get(arch+end,standard);first=lambda v:max(v) if isinstance(v,list) and v else v or 0
    layers=first(value(".block_count"));own=first(value(".nextn_predict_layers"));plain=experts=0
    for name,size in sizes.items():
        block=re.match(r"blk\.(\d+)\.",name)
        if block and own and int(block[1])>=layers-own or name.startswith("per_layer_token_embd"):continue # The part that guesses ahead, and a table of which one row is read.
        if name=="token_embd.weight" and "output.weight" in sizes:continue
        if "_exps" in name:experts+=size
        else:plain+=size
    count=first(value(".expert_count"));used=first(value(".expert_used_count"));share=min(1,used/count) if count and used else 1
    heads=value(".attention.head_count_kv",0) or value(".attention.head_count",0);width=first(value(".attention.key_length")) or first(value(".embedding_length"))/max(1,first(value(".attention.head_count")) or 1)
    total=sum(heads) if isinstance(heads,list) else heads*max(0,layers-own);step=first(value(".full_attention_interval"))
    if step:total/=step
    elif any(".ssm." in k for k in meta) and not isinstance(heads,list):total=0
    return dict(plain=plain,experts=experts,share=share,kv=2*2*total*width,window=first(value(".attention.sliding_window")))
def prompt_room(about,context):
    """MB that the engine may use to keep the read beginning while it answers something else: two whole texts, within reason."""
    try:need=2*weights(about["file"])["kv"]*context/2**20
    except (OSError,KeyError,ValueError,struct.error,TypeError):need=0
    return int(max(1024,min(need,8192,.2*psutil.virtual_memory().available/2**20)))

# ---- the computer ----
def nominal():
    """GB/s of every NVIDIA card, as the driver describes it."""
    out={}
    try:
        n=c.WinDLL("nvml.dll")
        if n.nvmlInit_v2():return out
        many=c.c_uint();n.nvmlDeviceGetCount_v2(c.byref(many))
        for i in range(many.value):
            h=c.c_void_p();width=c.c_uint();clock=c.c_uint();name=c.create_string_buffer(96)
            if n.nvmlDeviceGetHandleByIndex_v2(i,c.byref(h)) or n.nvmlDeviceGetName(h,name,96) or n.nvmlDeviceGetMemoryBusWidth(h,c.byref(width)) or n.nvmlDeviceGetMaxClockInfo(h,2,c.byref(clock)):continue
            if width.value and clock.value:out[hardware.normalized(name.value.decode("utf-8","replace"))]=round(clock.value*2*width.value/8000,1)
        n.nvmlShutdown()
    except (OSError,AttributeError):pass
    return out
class Buffer(c.Structure):_fields_=[(n,c.c_uint) for n in ("bytes","usage","bind","cpu","misc","stride")]
def copied(luid,size=128<<20,rounds=24):
    """GB/s inside one card, measured by copying a block there. Works for every maker."""
    ptr=c.c_void_p;uint=c.c_uint32;call=hardware.invoke;held=[];factory=ptr()
    try:
        if c.windll.dxgi.CreateDXGIFactory1(hardware.guid("770aae78-f26f-4dba-a829-253c83d1b387"),c.byref(factory))<0:return 0
        held.append(factory);adapter=None
        for i in range(64):
            one=ptr()
            if call(factory,12,uint,ptr)(factory,i,c.byref(one))<0:break
            held.append(one);desc=hardware.Desc();call(one,10,ptr)(one,c.byref(desc))
            if f"{desc.luid:016x}"==luid:adapter=one;break
        if not adapter:return 0
        device=ptr();context=ptr()
        if c.windll.d3d11.D3D11CreateDevice(adapter,0,None,0,None,0,7,c.byref(device),None,c.byref(context))<0:return 0
        held+=[device,context];blocks=[];shape=Buffer(size,0,8,0,0,0)
        for _ in range(2):
            block=ptr()
            if call(device,3,ptr,ptr,ptr)(device,c.byref(shape),None,c.byref(block))<0:return 0
            blocks.append(block);held.append(block)
        query=ptr();kind=(uint*2)(0,0)
        if call(device,24,ptr,ptr)(device,kind,c.byref(query))<0:return 0
        held.append(query)
        def turn(many):
            began=time.perf_counter()
            for n in range(many):call(context,47,ptr,ptr)(context,blocks[n%2],blocks[1-n%2])
            call(context,28,ptr)(context,query);done=uint();limit=began+6
            while call(context,29,ptr,ptr,uint,uint)(context,query,c.byref(done),4,0)!=0:
                if time.perf_counter()>limit:return 0
            return time.perf_counter()-began
        turn(4);spent=min(filter(None,(turn(rounds) for _ in range(3))),default=0)
        return round(2*size*rounds/spent/1e9,1) if spent else 0
    except (OSError,AttributeError,ValueError):return 0
    finally:
        for one in reversed(held):hardware.invoke(one,2)(one)
def ordinary():
    """GB/s of the ordinary memory with all processor cores together."""
    size=64<<20;many=max(1,min(8,psutil.cpu_count(logical=False) or 1,int(psutil.virtual_memory().available/2**20//512) or 1));rooms=[(c.create_string_buffer(size),c.create_string_buffer(size)) for _ in range(many)]
    for a,b in rooms:c.memset(a,1,size);c.memset(b,2,size)
    best=0
    for _ in range(2):
        done=[0]*many;gate=threading.Barrier(many+1)
        def work(i,end):
            gate.wait()
            while time.perf_counter()<end[0]:c.memmove(rooms[i][0],rooms[i][1],size);done[i]+=size
        end=[0];crew=[threading.Thread(target=work,args=(i,end),daemon=True) for i in range(many)]
        for t in crew:t.start()
        began=time.perf_counter();end[0]=began+.4;gate.wait()
        for t in crew:t.join()
        best=max(best,2*sum(done)/(time.perf_counter()-began)/1e9)
    return round(best,1)
def bandwidth(info):
    """GB/s of every card (by its name in the inventory) and of the ordinary memory. Measured once for the same hardware."""
    kept=engine.read(KEPT)
    if kept.get("fingerprint")==info["fingerprint"] and kept.get("memory"):return kept
    known=nominal();rows={}
    for g in info["gpus"]:
        if g.get("integrated"):continue
        speed=known.get(hardware.normalized(g["name"]));how="driver"
        if not speed:speed=copied(g.get("luid",""));how="copy"
        if speed:rows[g["name"]]=dict(gbs=speed,how=how)
    kept=dict(fingerprint=info["fingerprint"],cards=rows,memory=ordinary());engine.write(KEPT,kept);return kept

# ---- together ----
def limit(about,devices,info,depth=11500):
    """The most tokens per second that the memory of these devices allows, without guessing ahead. Nothing when it cannot be told."""
    try:w=weights(about["file"]);speed=bandwidth(info)
    except (OSError,KeyError,ValueError,struct.error,TypeError):return None
    text=w["kv"]*(min(depth,w["window"]) if w["window"] else depth);room=[]
    for d in devices:
        found=speed["cards"].get(d["name"])
        if found:room.append((found["gbs"]*(REAL if found["how"]=="driver" else 1),max(0,d["free"]-600)*2**20))
        elif not d.get("integrated"):return None # A card of unknown speed would make the number a guess.
    room.sort(reverse=True);room.append((speed["memory"],math.inf));spent=0
    # The weights that every token reads go to the quickest memory first; experts, of which only some are read, take what is left.
    for size,share in ((w["plain"]+text,1),(w["experts"],w["share"])):
        for i,(rate,free) in enumerate(room):
            piece=min(size,free)
            if piece<=0:continue
            spent+=piece*share/(rate*1e9);room[i]=(rate,free-piece);size-=piece
    return round(1/spent,1) if spent else None
def slack(rows):
    """Seconds that every layer costs here beside reading its weights: starting the work on the card, waiting for the answer. Learned from what other models already reached.
    rows: (tokens per second reached, the limit of that model, its layers)."""
    found=sorted((1/w-1/top)/layers for w,top,layers in rows if w and top and layers and w<top)
    return found[len(found)//4] if len(found)>1 else 0
def rates(info):
    """GB/s of every card by its name, or nothing when it cannot be told."""
    try:return {name:row["gbs"] for name,row in bandwidth(info)["cards"].items()}
    except (OSError,KeyError,ValueError,TypeError):return {}
