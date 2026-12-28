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

def read(uia,cache,condition,hwnd,above,budget):
    out=[]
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
            ident=str(e.CachedAutomationId or "")[:14]
            out.append([*box,kind,name,ident])
        except Exception:continue
    return out

def main():
    import comtypes
    comtypes.CoInitializeEx(comtypes.COINIT_MULTITHREADED)
    uia=IUIA().iuia;cache=uia.CreateCacheRequest()
    for prop in (30001,30003,30005,30011,30019):cache.AddProperty(prop) # Place, kind, name, id, password.
    condition=uia.CreateAndCondition(uia.CreatePropertyCondition(30022,False),uia.CreatePropertyCondition(30017,True)) # Seen, and a control.
    last=None;quiet_until=0
    while True:
        if HOST:
            try:
                import psutil
                if not psutil.pid_exists(HOST):return
            except Exception:pass
        tops=windows();front=win32gui.GetForegroundWindow()
        key=(front,tuple((h,box) for h,_,box,_ in tops[:40]))
        now=time.monotonic()
        # A new reading when a window opens, moves, closes or comes to the front, and otherwise every few seconds for changes inside.
        if key!=last or now>=quiet_until:
            last=key;quiet_until=now+4;above=[];rows=[];shown=0
            for hwnd,pid,box,cls in tops:
                if len(rows)>=ALL:break
                if pid==HOST or pid==ctypes.windll.kernel32.GetCurrentProcessId():continue # Yak himself is not framed and hides nothing: he steps aside.
                if cls in ("Progman","WorkerW","Shell_TrayWnd","Shell_SecondaryTrayWnd"):
                    if cls.startswith("Shell_"):rows+=read(uia,cache,condition,hwnd,above,ALL-len(rows));above.append(box)
                    continue
                rows+=read(uia,cache,condition,hwnd,above,ALL-len(rows));above.append(box);shown+=1
            sys.stdout.write(json.dumps(rows,ensure_ascii=False)+"\n");sys.stdout.flush()
        time.sleep(.6)

if __name__=="__main__":
    try:main()
    except (KeyboardInterrupt,BrokenPipeError,OSError):pass
