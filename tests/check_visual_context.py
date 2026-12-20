# User-facing text must use translation keys only, including English. Edit language resources first.
"""Check desktop observation, mapped input and verification using an isolated Windows fixture."""
import ctypes
import json
import os
from pathlib import Path
import subprocess
import sys
import tempfile
from unittest.mock import patch

sys.path.insert(0,str(Path(__file__).resolve().parents[1]))
import runtime_yak as rt
import worker


def main():
    with tempfile.TemporaryDirectory(prefix="YakChain-") as tmp:
        root=Path(tmp).resolve()
        fixture=root/"YakChainFixture.exe"
        source=root/"fixture.cs"
        source.write_text("""using System; using System.Windows.Forms;
class Fixture {
 [STAThread] static void Main() {
  var f=new Form {Text="YakChainFixture",Width=480,Height=220};
  var t=new TextBox {Dock=DockStyle.Top}; f.Controls.Add(t);
  f.Shown+=(s,e)=>t.Focus();
  var timer=new Timer {Interval=90000}; timer.Tick+=(s,e)=>f.Close();
  timer.Start(); Application.Run(f);
 }
}""",encoding="utf-8")
        compiler=Path(os.environ["WINDIR"])/"Microsoft.NET/Framework64/v4.0.30319/csc.exe"
        subprocess.run([str(compiler),"/nologo","/target:winexe","/r:System.Windows.Forms.dll",
                        "/r:System.Drawing.dll","/out:"+str(fixture),str(source)],check=True)
        os.environ["LOCALAPPDATA"]=str(root/"local")
        os.environ["APPDATA"]=str(root/"roaming")
        Path(os.environ["LOCALAPPDATA"]).mkdir()
        Path(os.environ["APPDATA"]).mkdir()
        (Path(os.environ["APPDATA"])/"HeyYak").mkdir()
        labels=Path(__file__).resolve().parents[1]/"languages.txt"
        rt.strings={line.split("|")[0]:line.split("|")[1] for line in labels.read_text(encoding="utf-8-sig").splitlines()
                    if line and not line.startswith("#")}
        ctypes.windll.user32.SetProcessDpiAwarenessContext(ctypes.c_void_p(-4))
        req=dict(mode="chat",readOnly=False,active=True,host=os.getpid(),
                 goal="Open YakChainFixture and type שלום 42",agentTools=True,visualContext=True,visualAssist=True,_visual_route="primary")
        review=[None]
        def emit(kind,text,token=""):
            if kind=="commandReview":review[0]=(text.splitlines()[0],token)
        def approve():
            name,token=review[0]
            if name not in {"yak.app_open","yak.surface_observe","yak.control_list","yak.surface_input"}:
                raise RuntimeError("Unexpected review")
            return {"approve":token}
        def installed(name,goal,*,candidates=False):
            if name!="YakChainFixture" or "yakchainfixture" not in goal.casefold():raise ValueError("Fixture only")
            return [fixture] if candidates else fixture
        def call(name,args):
            return json.loads(rt.mcp(req,"call",dict(name=name,arguments=args),emit,approve))
        try:
            with patch.dict(sys.modules,{"__main__":worker}),patch.object(worker,"installed",side_effect=installed):
                found=call("yak.app_find",dict(name="YakChainFixture"))
                opened=call("yak.app_open",found["candidates"][0]["launch_arguments"])
                assert opened["dispatched"] and opened.get("observation_target") and opened.get("foreground")
                context=rt.desktop_context(req,worker,encode=False)
                assert context["monitors"] and context["cursor_screen"] and context["windows"]
                assert rt.image_point((-1920,0,0,1080),(960,540),0,0)==(-1919,1)
                target=opened["observation_target"]
                observed=call("yak.surface_observe",dict(target=target))
                controls=call("yak.control_list",dict(target=target,limit=10))
                assert controls["items"] and observed["hwnd"]==opened["hwnd"]
                edit=next(row for row in controls["items"] if row["role"]=="Edit")
                left,top,right,bottom=edit["bounds_screen"]
                ox,oy=observed["capture"]["origin"]
                visual=worker.observed_visual(req,json.dumps(observed))
                iw,ih=visual["capture"]["image_size"]
                ow,oh=visual["capture"]["original_size"]
                clicked=call("yak.surface_input",dict(target=target,frame=observed["frame"],
                             operation="click",coordinate_space="vision_image",
                             x=((left+right)//2-ox)*iw//ow,y=((top+bottom)//2-oy)*ih//oh))
                assert clicked["dispatched"]
                observed=call("yak.surface_observe",dict(target=target))
                sent=call("yak.surface_input",dict(target=target,frame=observed["frame"],operation="text",text="שלום 42"))
                assert sent["dispatched"] and sent["text_integrity"]=="verified",sent.get("text_integrity")
                verified=call("yak.surface_observe",dict(target=target))
                assert verified["hwnd"]==opened["hwnd"] and verified["frame"]!=observed["frame"]
                print("Visual context integration passed: monitor metadata, mapped input and verified Unicode readback.")
        finally:
            import psutil
            for proc in psutil.process_iter(["exe"]):
                try:
                    if proc.info["exe"] and Path(proc.info["exe"]).resolve()==fixture.resolve():
                        proc.terminate()
                        proc.wait(timeout=5)
                except (psutil.Error,OSError):pass


if __name__=="__main__":
    main()
