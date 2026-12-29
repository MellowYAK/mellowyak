# User-facing text must use translation keys only, including English. Edit language resources first.
"""Windows device inventory. A backend's own device list decides which IDs can be used."""
import csv,ctypes as c,hashlib,json,os,platform,re,subprocess,sys,time,uuid,winreg
import psutil
import engine

CACHE=engine.HOME/"hardware.json"
VENDORS={0x10de:"nvidia",0x1002:"amd",0x8086:"intel",0x5143:"qualcomm",0x1414:"microsoft"}
ptr=c.c_void_p
uint=c.c_uint32

def command(args):
    try:
        p=subprocess.run(args,stdin=subprocess.DEVNULL,capture_output=True,timeout=12,creationflags=engine.QUIET)
        if not p.returncode:return p.stdout.decode("utf-8-sig","replace").strip()
    except (OSError,subprocess.SubprocessError):pass
    return ""

def vendor(text):
    return next((v for v in VENDORS.values() if v in text.lower()),"other")

def processor():
    name=platform.processor();maker=""
    try:
        with winreg.OpenKey(winreg.HKEY_LOCAL_MACHINE,r"HARDWARE\DESCRIPTION\System\CentralProcessor\0") as key:
            name=winreg.QueryValueEx(key,"ProcessorNameString")[0].strip()
            maker=winreg.QueryValueEx(key,"VendorIdentifier")[0]
    except OSError:pass
    kernel=c.windll.kernel32
    physical=psutil.cpu_count(logical=False) or 1
    flags={38:"sse4_2",39:"avx",40:"avx2",41:"avx512f",29:"arm_v8",43:"arm_dotprod"}
    isa=[v for k,v in flags.items() if kernel.IsProcessorFeaturePresent(k)]
    size=uint();classes=[]
    query=kernel.GetLogicalProcessorInformationEx
    query(0,None,c.byref(size))
    if size.value:
        buf=c.create_string_buffer(size.value)
        if query(0,buf,c.byref(size)):
            pos=0
            while pos+10<=size.value:
                length=uint.from_buffer(buf,pos+4).value
                if length<10:break
                classes.append(buf.raw[pos+9]);pos+=length
    fast=classes.count(max(classes)) if classes else physical
    return dict(name=name,vendor="arm" if "arm_v8" in isa else vendor(maker+" "+name),physical=physical,logical=psutil.cpu_count() or 1,isa=isa,hybrid=len(set(classes))>1,p_cores=fast,e_cores=max(0,physical-fast))

class Desc(c.Structure):
    _fields_=[("name",c.c_wchar*128),("vendor",uint),("device",uint),("subsystem",uint),("revision",uint),("dedicated",c.c_size_t),("system",c.c_size_t),("shared",c.c_size_t),("luid",c.c_uint64),("flags",uint)]

def guid(value):return (c.c_ubyte*16).from_buffer_copy(uuid.UUID(value).bytes_le)
def invoke(obj,index,*types):
    address=c.cast(obj,c.POINTER(c.POINTER(ptr)))[0][index]
    return c.WINFUNCTYPE(c.c_long,ptr,*types)(address)

def unified(adapter):
    device=ptr()
    try:
        iid=guid("189819f1-1db6-4b57-be54-1821339b85f7")
        if c.windll.d3d12.D3D12CreateDevice(adapter,0xb000,iid,c.byref(device))<0:return None
        arch=(uint*4)()
        if invoke(device,13,uint,ptr,uint)(device,1,arch,c.sizeof(arch))>=0:return bool(arch[2])
    except (OSError,AttributeError):pass
    finally:
        if device:invoke(device,2)(device)

def adapters():
    factory=ptr();rows=[]
    try:
        iid=guid("770aae78-f26f-4dba-a829-253c83d1b387")
        if c.windll.dxgi.CreateDXGIFactory1(iid,c.byref(factory))<0:return rows
        for i in range(128):
            adapter=ptr()
            if invoke(factory,12,uint,ptr)(factory,i,c.byref(adapter))<0:break
            try:
                desc=Desc()
                if invoke(adapter,10,ptr)(adapter,c.byref(desc))<0 or desc.flags&2:continue
                uma=unified(adapter)
                rows.append(dict(name=desc.name.strip(),vendor=VENDORS.get(desc.vendor,"other"),dedicated_mb=desc.dedicated>>20,
                    shared_mb=desc.shared>>20,integrated=uma if uma is not None else desc.dedicated==0,luid=f"{desc.luid:016x}",driver=""))
            finally:invoke(adapter,2)(adapter)
    except (OSError,AttributeError):pass
    finally:
        if factory:invoke(factory,2)(factory)
    return rows

def normalized(name):
    return re.sub(r"[^a-z0-9]","",re.sub(r"(?i)\b(nvidia|amd|intel|tm|r)\b","",name.lower()))

def match(rows,name,mb):
    exact=[g for g in rows if normalized(g["name"])==normalized(name)]
    if not exact:return None
    return min(exact,key=lambda g:abs(g["dedicated_mb"]-mb))

def inventory():
    gpus=adapters();remaining=list(gpus)
    output=command(["nvidia-smi","--query-gpu=name,memory.total,compute_cap,driver_version,driver_model.current","--format=csv,noheader,nounits"])
    for row in csv.reader(output.splitlines(),skipinitialspace=True):
        if len(row)!=5 or not row[1].isdigit():continue
        name,mb,cc,driver,mode=row
        gpu=match(remaining,name,int(mb))
        if gpu:remaining.remove(gpu)
        else:
            gpu=dict(name=name,vendor="nvidia",dedicated_mb=int(mb),shared_mb=0,integrated=False,luid="")
            gpus.append(gpu)
        gpu.update(driver=driver,nvidia=dict(compute_cap=cc,tcc=mode.upper()=="TCC"))
    # Virtual display drivers can expose several DXGI LUIDs for one physical GPU.
    # Match each driver row once, preserving distinct boards with the same name.
    physical={normalized(g["name"]) for g in gpus if g.get("nvidia")}
    for extra in remaining:
        if extra["vendor"]=="nvidia" and normalized(extra["name"]) in physical:
            match([g for g in gpus if g.get("nvidia")],extra["name"],extra["dedicated_mb"]).setdefault("display_luids",[]).append(extra["luid"])
            gpus.remove(extra)
    for i,gpu in enumerate(gpus):
        gpu["index"]=i
        if gpu["vendor"]=="amd":gpu["amd"]=dict(gfx=None)
        if gpu["vendor"]=="intel":gpu["intel"]=dict(eus=None)
    return gpus

def system_info():
    script="""[Console]::OutputEncoding=[Text.Encoding]::UTF8
    $ErrorActionPreference='SilentlyContinue'
    $devices=Get-CimInstance Win32_PnPSignedDriver -Filter "DeviceClass='COMPUTEACCELERATOR' OR DeviceClass='DISPLAY'"
    $memory=@(Get-CimInstance Win32_PhysicalMemory)
    @{devices=@($devices | Select-Object DeviceName,DeviceClass,Manufacturer,DriverVersion);speed=$memory[0].ConfiguredClockSpeed;rated=$memory[0].Speed;sticks=$memory.Count} | ConvertTo-Json -Compress -Depth 4"""
    try:return json.loads(command(["powershell.exe","-NoProfile","-NonInteractive","-Command",script]))
    except ValueError:return {}

def probe(cache=False):
    memory=psutil.virtual_memory();power=psutil.sensors_battery()
    arch=os.environ.get("PROCESSOR_ARCHITEW6432") or platform.machine()
    gpus=inventory();extra=system_info();npus=[]
    for d in extra.get("devices") or []:
        name=d.get("DeviceName") or "";driver=d.get("DriverVersion") or ""
        if (d.get("DeviceClass") or "").lower()=="computeaccelerator":
            npus.append(dict(name=name,vendor=vendor((d.get("Manufacturer") or "")+" "+name),driver=driver))
        else:
            item=match([g for g in gpus if not g["driver"]],name,0)
            if item:item["driver"]=driver
    cpu=processor()
    system=dict(build=sys.getwindowsversion().build,arch={"amd64":"x64","x86_64":"x64","aarch64":"arm64"}.get(arch.lower(),arch.lower()))
    ram=dict(total_mb=memory.total>>20,free_mb=memory.available>>20,speed_mts=extra.get("speed"),rated_mts=extra.get("rated"),sticks=extra.get("sticks"))
    signature=hashlib.sha1(json.dumps([system,cpu,gpus,npus,ram["total_mb"],ram["speed_mts"]],sort_keys=True).encode()).hexdigest()
    info=engine.read(CACHE)
    if info.get("fingerprint")!=signature:
        info=dict(probed=time.strftime("%Y-%m-%d %H:%M"),os=system,cpu=cpu,gpus=gpus,npus=npus,fingerprint=signature)
    info.update(ram=ram,power=dict(battery=bool(power and not power.power_plugged)))
    if cache:engine.write(CACHE,info)
    return info

def devices(info,listed):
    available=list(info["gpus"]);out=[]
    for device in listed:
        gpu=match(available,device["name"],device["total"])
        if gpu:available.remove(gpu)
        gpu=gpu or {}
        shared=bool(gpu.get("integrated"))
        total=gpu.get("dedicated_mb") or device["total"]
        room=min(gpu.get("shared_mb",0),max(0,info["ram"]["free_mb"]-4096)) if shared else max(0,total-700)
        out.append(dict(device,name=gpu.get("name") or device["name"],vendor=gpu.get("vendor","other"),integrated=shared,
                        total=gpu.get("shared_mb") if shared else total,free=room,luid=gpu.get("luid","")))
    return out
