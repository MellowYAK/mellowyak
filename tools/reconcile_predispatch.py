# User-facing text must use translation keys only, including English. Edit language resources first.
"""Record an authorized, source-backed local pre-dispatch termination."""
import argparse
import ast
import hashlib
import json
from pathlib import Path
import sqlite3
import time


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def reconcile(ledger, receipt, source, source_hash, log, log_hash, authorization):
    if not authorization.strip() or digest(source)!=source_hash.lower() or digest(log)!=log_hash.lower():
        raise ValueError("Evidence identity mismatch")
    tree=ast.parse(source.read_text(encoding="utf-8-sig"))
    rows=[json.loads(line) for line in log.read_text(encoding="utf-8-sig").splitlines() if line.strip()]
    matches=[i for i,r in enumerate(rows) if r.get("event")=="experiment_reserved" and r.get("receipt")==receipt]
    if len(matches)!=1:raise ValueError("Ambiguous reservation evidence")
    i=matches[0]
    reserved,structure,request,error=rows[i:i+4]
    if ([r.get("event") for r in (reserved,structure,request,error)]!=
            ["experiment_reserved","request_structure","model_request","error"] or
            error.get("type")!="PlanningExpired" or error.get("operation")!="cloud" or
            len({(r.get("pid"),r.get("turn")) for r in (reserved,structure,request,error)})!=1):
        raise ValueError("Unexpected execution sequence")
    frames=error.get("frames",[])
    if len(frames)<3 or any(not isinstance(f,list) or len(f)!=2 or f[0]!="runtime_yak.py" for f in frames):
        raise ValueError("Unexpected exception stack")
    with_line,timeout_line=frames[-2][1],frames[-1][1]
    def called(node,name):
        return isinstance(node,ast.Call) and isinstance(node.func,ast.Name) and node.func.id==name
    boundary=next((n for n in ast.walk(tree) if isinstance(n,ast.With) and n.lineno==with_line),None)
    if not boundary or len(boundary.items)!=2 or not called(boundary.items[0].context_expr,"experiment_dispatch"):
        raise ValueError("Dispatch boundary mismatch")
    transport=boundary.items[1].context_expr
    if not called(transport,"cancellable_model_open") or not any(called(a,"model_timeout") for a in transport.args):
        raise ValueError("Timeout evaluation mismatch")
    timeout=next((n for n in ast.walk(tree) if isinstance(n,ast.FunctionDef) and n.name=="model_timeout"),None)
    if not timeout or not any(isinstance(n,ast.Raise) and n.lineno==timeout_line and
                              called(n.exc,"PlanningExpired") for n in ast.walk(timeout)):
        raise ValueError("Timeout origin mismatch")
    call=structure.get("model_call")
    if not call:raise ValueError("Missing call identity")
    evidence=json.dumps(dict(source_sha256=source_hash.lower(),log_sha256=log_hash.lower(),
                             frames=frames,call=call,authorization=authorization),sort_keys=True)
    with sqlite3.connect(ledger,timeout=10) as c:
        c.execute("BEGIN IMMEDIATE")
        c.execute("""CREATE TABLE IF NOT EXISTS predispatch_audit (
            receipt TEXT PRIMARY KEY, previous_state TEXT NOT NULL, evidence TEXT NOT NULL, stamp REAL NOT NULL)""")
        row=c.execute("""SELECT r.reserved,r.charged,g.call_id,g.generation,g.state,g.provenance
            FROM reservations r JOIN generation_links g ON g.receipt=r.id WHERE r.id=?""",(receipt,)).fetchone()
        audit=c.execute("SELECT evidence FROM predispatch_audit WHERE receipt=?",(receipt,)).fetchone()
        if audit:
            if audit[0]!=evidence or not row or row[1]!=0 or row[4]!="predispatch_terminated":
                raise ValueError("Conflicting reconciliation")
            return "already_recorded"
        if (not row or row[0]!=reserved.get("reserved_nano_usd") or row[1] is not None or
                row[2]!=call or row[3] is not None or row[4]!="interrupted_unresolved" or row[5] is not None or
                c.execute("SELECT 1 FROM experiment_holds WHERE receipt=?",(receipt,)).fetchone()):
            raise ValueError("Reservation state conflicts with evidence")
        c.execute("INSERT INTO predispatch_audit VALUES (?,?,?,?)",(receipt,row[4],evidence,time.time()))
        c.execute("UPDATE reservations SET charged=0 WHERE id=? AND charged IS NULL",(receipt,))
        c.execute("""UPDATE generation_links SET state='predispatch_terminated',
            provenance='local_pre_dispatch_proven',updated=? WHERE receipt=?""",(time.time(),receipt))
    return "recorded"


if __name__=="__main__":
    parser=argparse.ArgumentParser()
    for name in ("ledger","source","log"):parser.add_argument("--"+name,type=Path,required=True)
    for name in ("receipt","source-hash","log-hash","authorization"):parser.add_argument("--"+name,required=True)
    print(reconcile(**vars(parser.parse_args())))
