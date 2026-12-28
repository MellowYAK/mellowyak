# User-facing text must use translation keys only, including English. Edit language resources first.
"""One file that holds what Yak learnt and what the person chose, so that it survives a new Windows.

save FILE     writes the backup
look FILE     checks a backup and says what it holds
restore FILE  puts it back. With --wait it first waits until Yak has closed, with --open it starts Yak again.

Keys, permissions and models never go into the file. A backup from elsewhere can therefore not give Yak any right.
"""
import argparse,hashlib,io,json,os,re,shutil,sqlite3,subprocess,sys,time,zipfile
from pathlib import Path
HOME=Path(os.environ["LOCALAPPDATA"])/"HeyYak";ABOUT="yak-backup.json";MEMORY="memory.sqlite3"
KINDS={".json",".jsonl",".txt",".flag"};FOLDERS=("wardrobe","Generated","engine-templates");PICTURES={".png",".jpg",".jpeg",".webp",".svg",".json",".jinja",".txt",".mp4",".gif"}
# What belongs to this moment or gives a right. It is never saved and never taken from a file.
LEFT={"auto-approve-actions.flag","permissions.json","engine-now.json","exam-now.json","exam-trial.json","ollama.json","speech-location.json","restore-result.json",ABOUT}
RIGHTS=("risk_acceptances","operation_authorizations","pending_verification","pending_verification_scope","pending_verification_state","window_in_use")
SECRET=re.compile(r'"[^"]*(?:api_?key|token|secret|password|authorization)"\s*:\s*"[^"]{8,}"',re.I)
MOST=4*10**9

def tell(**about):print(json.dumps(about),flush=True)
def allowed(name):
    parts=name.split("/")
    if any(p in ("","..",".") or re.search(r'[\\:*?"<>|\x00-\x1f]',p) for p in parts):return False
    if len(parts)==1:return name==MEMORY or Path(name).suffix.lower() in KINDS and name.lower() not in LEFT and not name.startswith("speech-request-")
    return parts[0] in FOLDERS and Path(name).suffix.lower() in PICTURES
def ours():
    for path in sorted(HOME.iterdir()):
        if path.is_file() and path.name!=MEMORY and allowed(path.name):yield path.name,path
    for folder in FOLDERS:
        for path in sorted((HOME/folder).rglob("*")):
            name=path.relative_to(HOME).as_posix()
            if path.is_file() and not path.is_symlink() and allowed(name):yield name,path
def memory_copy(target,source=None):
    old=sqlite3.connect(source or HOME/MEMORY,timeout=20);new=sqlite3.connect(target)
    try:
        old.backup(new)
        have={r[0] for r in new.execute("select name from sqlite_master where type='table'")}
        for table in RIGHTS:
            if table in have:new.execute(f"delete from {table}")
        new.commit();new.execute("vacuum")
    finally:new.close();old.close()

def save(file):
    file=Path(file);part=file.with_name(file.name+".part");spare=file.with_name(file.name+".memory");sums={};skipped=[]
    try:
        with zipfile.ZipFile(part,"w",zipfile.ZIP_DEFLATED,compresslevel=6) as box:
            def put(name,data):sums[name]=hashlib.sha256(data).hexdigest();box.writestr(name,data)
            if (HOME/MEMORY).is_file():memory_copy(spare);put(MEMORY,spare.read_bytes())
            for name,path in ours():
                data=path.read_bytes()
                if path.suffix.lower() in KINDS and SECRET.search(data.decode("utf-8","ignore")):skipped.append(name);continue
                put(name,data)
            box.writestr(ABOUT,json.dumps(dict(kind="yak-backup",form=1,time=time.time(),files=sums)))
        look(part);os.replace(part,file)
    finally:
        for left in (part,spare):left.unlink(missing_ok=True)
    return dict(event="saved",files=len(sums),mb=round(file.stat().st_size/10**6,1),skipped=skipped)

def look(file):
    """Everything is checked before anything is put back."""
    with zipfile.ZipFile(file) as box:
        rows=box.infolist();names=[r.filename for r in rows]
        if len(set(names))!=len(names) or ABOUT not in names or sum(r.file_size for r in rows)>MOST or box.getinfo(ABOUT).file_size>20*10**6:raise ValueError("not a backup")
        about=json.loads(box.read(ABOUT));sums=about.get("files")
        if about.get("kind")!="yak-backup" or about.get("form")!=1 or not isinstance(sums,dict) or set(sums)!=set(names)-{ABOUT}:raise ValueError("not a backup")
        for name,wanted in sums.items():
            if not allowed(name):raise ValueError("a file that does not belong")
            total=hashlib.sha256()
            with box.open(name) as stream:
                while data:=stream.read(1<<20):total.update(data)
            if total.hexdigest()!=wanted:raise ValueError("damaged")
    return dict(event="looked",files=len(sums),time=about["time"],day=time.strftime("%Y-%m-%d %H:%M",time.localtime(about["time"])),memory=MEMORY in sums,pictures=sum("/" in n for n in sums))

def restore(file):
    found=look(file);HOME.mkdir(parents=True,exist_ok=True);kept=""
    if any(HOME.glob("*.txt")) or (HOME/MEMORY).is_file(): # What is here now can be brought back too.
        folder=HOME/"backups";folder.mkdir(exist_ok=True);kept=folder/time.strftime("before-restore-%Y%m%d-%H%M%S.zip");save(kept)
    new=HOME/"restore-new";shutil.rmtree(new,ignore_errors=True);new.mkdir()
    try:
        with zipfile.ZipFile(file) as box:
            for name in json.loads(box.read(ABOUT))["files"]:
                target=new/name;target.parent.mkdir(parents=True,exist_ok=True)
                with box.open(name) as stream,open(target,"wb") as out:shutil.copyfileobj(stream,out)
        if (new/MEMORY).is_file():
            check=sqlite3.connect(new/MEMORY)
            try:sound=check.execute("pragma quick_check").fetchone()[0]=="ok"
            finally:check.close()
            if not sound:raise ValueError("damaged")
            memory_copy(new/"memory-clean",new/MEMORY);os.replace(new/"memory-clean",new/MEMORY)
            for tries in range(20): # A helper of Yak that is still ending holds the memory open.
                try:
                    for tail in ("-wal","-shm"):(HOME/(MEMORY+tail)).unlink(missing_ok=True)
                    break
                except PermissionError:
                    if tries==19:raise
                    time.sleep(.5)
        for path in sorted(new.rglob("*")):
            if path.is_file():
                target=HOME/path.relative_to(new);target.parent.mkdir(parents=True,exist_ok=True);os.replace(path,target)
    finally:shutil.rmtree(new,ignore_errors=True)
    return dict(event="restored",files=found["files"],kept=str(kept),missing=missing())
def missing():
    """Models that the settings name but that are not on this computer."""
    try:return [n for n,m in json.loads((HOME/"own-models.json").read_text(encoding="utf-8")).items() if not Path(m["file"]).is_file()]
    except (OSError,ValueError,KeyError,TypeError,AttributeError):return []
def closed(process,seconds):
    import ctypes
    k=ctypes.WinDLL("kernel32",use_last_error=True);k.OpenProcess.restype=ctypes.c_void_p;k.WaitForSingleObject.argtypes=[ctypes.c_void_p,ctypes.c_uint32]
    handle=k.OpenProcess(0x100000,False,process)
    return not handle or k.WaitForSingleObject(handle,int(seconds*1000))==0

if __name__=="__main__":
    p=argparse.ArgumentParser();p.add_argument("what",choices=("save","look","restore"));p.add_argument("file");p.add_argument("--wait",type=int,default=0);p.add_argument("--open",default="");a=p.parse_args();result={}
    try:
        if a.wait and not closed(a.wait,60):raise OSError("Yak is still open")
        if a.wait:time.sleep(1.5) # Its helpers let go of the memory a moment later.
        result=dict(save=save,look=look,restore=restore)[a.what](a.file);tell(**result)
    except (OSError,ValueError,KeyError,TypeError,zipfile.BadZipFile,sqlite3.Error,RuntimeError) as problem:result=dict(event="failed",why=type(problem).__name__+": "+str(problem)[:200]);tell(**result)
    if a.what=="restore":
        try:(HOME/"restore-result.json").write_text(json.dumps(result),encoding="utf-8")
        except OSError:pass
    if a.open:subprocess.Popen([a.open],cwd=str(Path(a.open).parent),close_fds=True)
    sys.exit(result.get("event")=="failed")
