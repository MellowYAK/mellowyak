# User-facing text must use translation keys only, including English. Edit language resources first.
"""How Yak sees: while the person keeps this switch on, every open window of Windows is read the way Yak reads it,
and each element that Yak can find there is written out for the host, which frames it on the screen.
One JSON line per reading: [[left, top, right, bottom, kind, name, id], ...] in screen pixels.
Only the part of a window that is really seen counts; windows of Yak himself are left out. Names only, never what a field holds."""
import ctypes,json,sys,time

ctypes.windll.user32.SetProcessDpiAwarenessContext(ctypes.c_void_p(-4)) # Physical pixels on every monitor.
import win32gui,win32process
from pywinauto.uia_defines import IUIA

HOST=int(sys.argv[1]) if len(sys.argv)>1 and sys.argv[1].isdigit() else 0
KINDS={50000:"Button",50001:"Calendar",50002:"CheckBox",50003:"ComboBox",50004:"Edit",50005:"Hyperlink",50006:"Image",50007:"ListItem",50008:"List",
       50009:"Menu",50010:"MenuBar",50011:"MenuItem",50012:"ProgressBar",50013:"RadioButton",50014:"ScrollBar",50015:"Slider",50016:"Spinner",50017:"StatusBar",
       50018:"Tab",50019:"TabItem",50020:"Text",50021:"ToolBar",50022:"ToolTip",50023:"Tree",50024:"TreeItem",50025:"Custom",50026:"Group",50028:"DataGrid",
       50029:"DataItem",50030:"Document",50031:"SplitButton",50032:"Window",50033:"Pane",50034:"Header",50035:"HeaderItem",50036:"Table",50037:"TitleBar",50038:"Separator"}
PER_WINDOW=500;ALL=2500

def cloaked(hwnd):
    value=ctypes.c_int(0)
    try:ctypes.windll.dwmapi.DwmGetWindowAttribute(ctypes.c_void_p(hwnd),14,ctypes.byref(value),4)
    except Exception:return False
    return bool(value.value)

def windows():
    """Open windows from the top down, with the place each one takes on the screen."""
    found=[]
    def one(hwnd,_):
        try:
            if not win32gui.IsWindowVisible(hwnd) or win32gui.IsIconic(hwnd) or cloaked(hwnd):return True
            l,t,r,b=win32gui.GetWindowRect(hwnd)
            if r-l<40 or b-t<30 or l<-10000:return True # The hidden expert browser stands far outside the screen.
            if win32gui.GetWindowLong(hwnd,-20)&0x20:return True # A window that lets clicks through, such as frames and rings, hides nothing.
            pid=win32process.GetWindowThreadProcessId(hwnd)[1]
            found.append((hwnd,pid,(l,t,r,b),win32gui.GetClassName(hwnd)))
        except Exception:pass
        return True
    win32gui.EnumWindows(one,None) # EnumWindows goes from the top window down.
    return found

def covered(point,above):
    return any(l<=point[0]<r and t<=point[1]<b for l,t,r,b in above)

NUMBERS=__import__("pathlib").Path(__import__("os").environ.get("LOCALAPPDATA",""))/"HeyYak"/"page-numbers.json"
_numbers={"at":0,"rows":[]}

def numbers():
    """The numbers the expert was last given for the page, at most ten minutes old."""
    try:
        m=NUMBERS.stat().st_mtime
        if m!=_numbers.get("mtime"):_numbers.update(json.loads(NUMBERS.read_text(encoding="utf-8")),mtime=m)
    except (OSError,ValueError):return []
    return _numbers["rows"] if time.time()-_numbers.get("at",0)<600 else []

def number_of(box,rows):
    return next((str(r[4]) for r in rows if abs(r[0]-box[0])<=3 and abs(r[1]-box[1])<=3 and abs(r[2]-box[2])<=3 and abs(r[3]-box[3])<=3),"")

def read(uia,cache,condition,hwnd,above,budget):
    out=[];given=numbers()
    try:found=uia.ElementFromHandle(hwnd).FindAllBuildCache(4,condition,cache)
    except Exception:return out
    for i in range(min(found.Length,4000)):
        if len(out)>=budget or len(out)>=PER_WINDOW:break
        try:
            e=found.GetElement(i);r=e.CachedBoundingRectangle;box=(int(r.left),int(r.top),int(r.right),int(r.bottom))
            if box[2]-box[0]<4 or box[3]-box[1]<4:continue
            if covered(((box[0]+box[2])//2,(box[1]+box[3])//2),above):continue
            kind=KINDS.get(e.CachedControlType,"Element")
            name="" if e.CachedIsPassword else " ".join(str(e.CachedName or "").split())[:40]
            # Every frame carries one mark: the number the expert knows it by, else a short mark of its own from its kind, name and place.
            ident=number_of(box,given) or "%04x"%(hash((kind,name,box[0]//8,box[1]//8))&0xffff)
            out.append([*box,kind,name,ident])
        except Exception:continue
    return out

def look(rect,size=(64,36)):
    """A small grey picture of a window: enough to notice that it scrolled or shows something else, cheap enough to ask often."""
    try:
        from PIL import ImageGrab
        return ImageGrab.grab(bbox=rect,all_screens=True).convert("L").resize(size)
    except Exception:return None

def change(one,two):
    """How much of the picture changed, 0 to 255 on average."""
    if one is None or two is None or one.size!=two.size:return 255
    from PIL import ImageChops,ImageStat
    return ImageStat.Stat(ImageChops.difference(one,two)).mean[0]

STRIP=(8,120) # Eight columns and 120 rows of a scrolling area: enough to tell how far it moved.

def profile(image):
    data=list(image.getdata());w,h=image.size
    return [data[y*w:(y+1)*w] for y in range(h)]

def scrolled(before,after):
    """How many rows of the strip the content moved up (positive) or down, or None when it did not simply scroll."""
    if before is None or after is None:return None
    a,b=profile(before),profile(after);h=len(a);best=None
    for shift in range(-h//2,h//2+1):
        lo,hi=max(0,-shift),min(h,h-shift)
        if hi-lo<h//3:continue
        err=sum(abs(x-y) for i in range(lo,hi) for x,y in zip(a[i+shift],b[i]))/((hi-lo)*STRIP[0])
        if best is None or err<best[0]:best=(err,shift)
    if not best or best[1]==0 or best[0]>6:return None
    still=sum(abs(x-y) for i in range(h) for x,y in zip(a[i],b[i]))/(h*STRIP[0])
    return best[1] if best[0]<still*.5 else None

def main():
    import comtypes
    comtypes.CoInitializeEx(comtypes.COINIT_MULTITHREADED)
    uia=IUIA().iuia;cache=uia.CreateCacheRequest()
    for prop in (30001,30003,30005,30011,30019):cache.AddProperty(prop) # Place, kind, name, id, password.
    condition=uia.CreateAndCondition(uia.CreatePropertyCondition(30022,False),uia.CreatePropertyCondition(30017,True)) # Seen, and a control.
    me=ctypes.windll.kernel32.GetCurrentProcessId();read_of={};last=None;picture=None;strip=None;full_at=0;checked=0;quiet_since=0;dirty=False
    def send(tops):
        # Whatever lies under a window above is not seen, so it is not framed.
        above=[];rows=[]
        for hwnd,pid,box,cls in tops:
            if pid in (HOST,me) or cls in ("Progman","WorkerW"):continue
            for row in read_of.get(hwnd,()):
                if len(rows)>=ALL:break
                if not covered(((row[0]+row[2])//2,(row[1]+row[3])//2),above):rows.append(row)
            above.append(box)
        sys.stdout.write(json.dumps(rows,ensure_ascii=False)+"\n");sys.stdout.flush()
    def area(front,rect):
        # The part that scrolls: the largest document of the window in front, else the window itself.
        docs=[r for r in read_of.get(front,()) if r[4]=="Document" and r[2]-r[0]>100 and r[3]-r[1]>100]
        return tuple(max(docs,key=lambda r:(r[2]-r[0])*(r[3]-r[1]))[:4]) if docs else rect
    while True:
        now=time.monotonic()
        if HOST and now-checked>5:
            checked=now
            try:
                import psutil
                if not psutil.pid_exists(HOST):return
            except Exception:pass
        tops=windows();front=win32gui.GetForegroundWindow()
        key=(front,tuple((h,box) for h,_,box,_ in tops[:40]))
        rect=next((box for h,_,box,_ in tops if h==front),None)
        place=area(front,rect) if rect else None
        now_picture=look(rect) if rect else None;now_strip=look(place,STRIP) if place else None
        how=change(now_picture,picture);moved=key!=last or how>1.5
        if key==last and how>1.5:
            shift=scrolled(strip,now_strip)
            if shift is not None and place:
                # It scrolls: the frames inside the scrolling part move with it at once, and what leaves it is dropped.
                px=shift*(place[3]-place[1])/STRIP[1];l,t,r,b=place;kept=[]
                for row in read_of.get(front,()):
                    inside=l<=(row[0]+row[2])//2<r and t<=(row[1]+row[3])//2<b and not (row[:4]==list(place))
                    if not inside:kept.append(row);continue
                    row=[row[0],int(row[1]-px),row[2],int(row[3]-px),*row[4:]]
                    if t<=(row[1]+row[3])//2<b:kept.append(row)
                read_of[front]=kept;send(tops)
            elif how>25 and not dirty:
                # Something else entirely: a new page or a window that opened. Old frames would be wrong.
                sys.stdout.write("stale\n");sys.stdout.flush()
            dirty=True;quiet_since=now
        elif key!=last:dirty=True;quiet_since=now
        last,picture,strip=key,now_picture,now_strip
        # Settled for a moment, or a long while since the last whole reading: read again and draw the true places.
        if dirty and now-quiet_since>.35 or now>=full_at:
            wanted=tops if now>=full_at else [t for t in tops if t[0]==front]
            for hwnd,pid,box,cls in wanted:
                if pid in (HOST,me) or cls in ("Progman","WorkerW"):continue
                read_of[hwnd]=read(uia,cache,condition,hwnd,[],PER_WINDOW)
            if wanted is tops:full_at=now+4
            alive={t[0] for t in tops}
            for hwnd in list(read_of):
                if hwnd not in alive:read_of.pop(hwnd)
            send(tops);dirty=False
            picture=look(rect) if rect else None;place=area(front,rect) if rect else None;strip=look(place,STRIP) if place else None
        time.sleep(.06)

if __name__=="__main__":
    try:main()
    except (KeyboardInterrupt,BrokenPipeError,OSError):pass
