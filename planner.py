# User-facing text must use translation keys only, including English. Edit language resources first.
"""Stable ordering, hardware restrictions and budgets for one search."""
from collections import Counter
import math
import catalogue,engine,engines,hardware,history,tuner

def for_build(build,info,reference):
    rows=hardware.devices(info,build["devices"])
    if build["engine"] in ("localmaxxer","foundry","openvino","tabby","vllm"):return {}
    if build["engine"]=="ollama":return {}
    if build["engine"]=="mistral" and build["backend"]=="cpu":return {}
    out={};remaining=list(rows)
    for old in reference:
        found=next((r for r in remaining if r.get("luid") and r["luid"]==old.get("luid")),None)
        if not found:found=next((r for r in remaining if hardware.normalized(r["name"])==hardware.normalized(old["name"])),None)
        if found:
            out[old["id"]]=found
            remaining.remove(found)
    return out

def state(rows):
    attempts=[r for r in rows if not r.get("check_only")]
    failed=[r for r in attempts if r.get("why") in ("failed","refused") and r.get("start_failed")]
    if any(r.get("ok") for r in attempts):return ""
    if failed and failed[-1].get("why")=="refused":return "refused"
    if len({r["key"] for r in failed})>=3:return "not_compatible"
    return ""

def arms(about,info,reference,ways,builds,selected="",experimental=False,retry=False,records=None):
    allowed=selected.split(",") if selected else []
    if records is None:records=history.load().get(about["model"],[])
    records=[r if r.get("key") else dict(r,**history.fields(about,r["layout"])) for r in records]
    groups=[]
    for build in builds:
        if not build.get("installed") or build.get("reason"):continue
        kind=build["engine"];bid=build["build"]
        if allowed and bid not in allowed and kind not in allowed:continue
        if about.get("only_ollama") and kind!="ollama":continue
        if kind=="ollama" and about.get("own"):continue
        declared=engines.suits(kind,about)
        if build.get("status")=="unofficial":declared="not_declared"
        if declared!="declared" and not experimental:continue
        mapping=for_build(build,info,reference)
        for requested in ([kind] if kind in ("ollama",)+("localmaxxer","foundry","openvino","tabby","vllm") else ways):
            if requested in ("ollama",)+("localmaxxer","foundry","openvino","tabby","vllm") and requested!=kind:continue
            device_ids=requested.split(":",1)[1].split("+") if ":" in requested else []
            if any(i not in mapping for i in device_ids):continue
            devices=[mapping[i] for i in device_ids]
            if len({d["vendor"] for d in devices})>1 and build["backend"]!="vulkan":continue
            if kind=="strata" and (not devices or tuner.kind(requested).endswith("_ram") or any(not d["id"].startswith("CUDA") for d in devices)):continue
            if kind=="lmstudio" and device_ids and len(device_ids)!=len(mapping):continue
            way=tuner.kind(requested)+(":"+"+".join(sorted(d["id"] for d in devices)) if devices else "")
            arm=bid+"|"+way
            local=[r for r in records if r.get("arm")==arm and engine.same_cards(r.get("cards")) and r.get("model_id")== (about.get("model_id") or history.identify(about["file"]))]
            bad=state(local)
            if retry and bad:bad=""
            error=next((r.get("error") for r in reversed(local) if r.get("error")),"") if bad else ""
            groups.append(dict(arm=arm,build=bid,engine=kind,backend=build["backend"],managed=build.get("managed",False),way=way,requested=requested,devices=devices,
                               state=bad or declared,error=error,experimental=declared!="declared",tries_done=len({r["key"] for r in local if not r.get("check_only")}),
                               zero_key=next((r["key"] for r in local if r.get("stage")=="zero"),"")))
    order=list(dict.fromkeys(g["engine"] for g in groups))
    return sorted(groups,key=lambda g:(order.index(g["engine"]),g["build"],g["tries_done"]))

def schedule(groups,unit,budget):
    counts=Counter(g["engine"] for g in groups)
    for g in groups:
        divisor=1 if unit=="way" else counts[g["engine"]] if unit=="engine" else len(groups)
        # The number the person gives is how many NEW tries to run; stored tries are kept and never count against it.
        g["tries_planned"]=g["tries_done"]+math.ceil(budget/divisor)
    return sum(max(0,g["tries_planned"]-g["tries_done"]) for g in groups)

def ordered(groups,turn,adaptive,continuing,leader,rank):
    if not groups:return []
    if continuing:
        index=turn%len(groups)
        return groups[index:]+groups[:index]
    if adaptive and turn:
        ranked=sorted((g for g in groups if leader(g)),key=lambda g:rank(leader(g)))
        if turn%3==0 and len(ranked)>1 and leader(ranked[1])["step"]<=leader(ranked[0])["step"]*1.15:return ranked[1:2]
        return ranked[:1]
    return groups
