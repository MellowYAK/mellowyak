# User-facing text must use translation keys only, including English. Edit language resources first.
"""Regression checks for bounded dialogue and experimental spending."""
import concurrent.futures
from contextlib import closing
import io
import json
import os
from pathlib import Path
import sqlite3
import sys
import tempfile
import unittest
from unittest.mock import patch, Mock
from types import SimpleNamespace

sys.path.insert(0,str(Path(__file__).resolve().parents[1]))
import runtime_yak as rt


class ContextBudgetTests(unittest.TestCase):
    def test_tool_description_resolves_unique_wire_names(self):
        catalog={"yak.target_window_observe":(None,),"yak.other":(None,)}
        self.assertEqual(rt.canonical_tool_reference("yak_target_window_observe",catalog),"yak.target_window_observe")
        self.assertIsNone(rt.canonical_tool_reference("yak_missing",catalog))
        self.assertIsNone(rt.canonical_tool_reference("yak_a_b",{"yak.a_b":(),"yak_a.b":()}))

    def test_disappearance_after_input_requires_live_session_and_independent_readback(self):
        binding=(7,(12,34,"example.exe"),"Example",())
        req={}
        host=SimpleNamespace(session_gate=Mock())
        gui=SimpleNamespace(IsWindow=Mock(return_value=True))
        self.assertIsNone(rt.record_disappeared_window(binding,req,host,gui))
        gui.IsWindow.return_value=False
        result=rt.record_disappeared_window(binding,req,host,gui)
        self.assertTrue(result["requires_inspection"])
        self.assertNotIn("verified",result)
        self.assertEqual(req["_closed_window_bindings"][7],binding)
        host.session_gate.side_effect=PermissionError()
        with self.assertRaises(PermissionError):rt.record_disappeared_window(binding,{},host,gui)

    def test_control_invocation_does_not_dispatch_to_a_missing_target(self):
        import __main__ as host
        item=Mock()
        with patch.object(host,"check_identity",side_effect=PermissionError(),create=True):
            with self.assertRaises(PermissionError):
                rt.activate_observed_control(item,(7,(12,34,"example.exe"),"Example",()),{})
        self.assertEqual(item.mock_calls,[])

    def test_closure_requires_cited_authoritative_identity_bound_absence(self):
        import worker
        identity=dict(hwnd=7,pid=12,process_stamp=34,window_class="Example")
        checks={7:dict(action=3,identity=identity)}
        def status(state="absent",authority="win32_iswindow",**changes):
            data=dict(identity,state=state,authority=authority,**changes)
            return dict(id="4",tool="yak.window_status",closure_handle=7,failed=False,result=json.dumps(data))
        self.assertTrue(worker.closure_evidence_valid(checks,[status()],["4"]))
        self.assertFalse(worker.closure_evidence_valid(checks,[],["4"]))
        self.assertFalse(worker.closure_evidence_valid(checks,[status()],["3"]))
        self.assertFalse(worker.closure_evidence_valid(checks,[status("present")],["4"]))
        self.assertFalse(worker.closure_evidence_valid(checks,[status("unknown")],["4"]))
        self.assertFalse(worker.closure_evidence_valid(checks,[status(authority="inventory")],["4"]))
        self.assertFalse(worker.closure_evidence_valid(checks,[dict(status(),failed=True)],["4"]))
        wrong=status()
        wrong["result"]=json.dumps(dict(identity,pid=99,state="absent",authority="win32_iswindow"))
        self.assertFalse(worker.closure_evidence_valid(checks,[wrong],["4"]))
        self.assertFalse(worker.closure_evidence_valid(checks,[status(),dict(status("present"),id="5")],["4","5"]))
        self.assertTrue(worker.cited_closure_proof(checks,[status()],["4"],dict(observation="4",excerpt="paraphrase")))
        expanded=worker.expand_closure_citation(checks,[status()],["3","7"],3)
        self.assertEqual(expanded[0],["3","7","4"])
        self.assertEqual(expanded[1]["observation"],"4")
        self.assertIsNone(worker.expand_closure_citation(checks,[status()],["7"],3))
        self.assertIsNone(worker.expand_closure_citation(checks,[status("unknown")],["3"],3))
        self.assertIsNone(worker.expand_closure_citation(checks,[status()],["3"],5))
        self.assertFalse(worker.cited_closure_proof(checks,[status()],["4"],dict(observation="3")))
        self.assertFalse(worker.cited_closure_proof(checks,[status("unknown")],["4"],dict(observation="4")))
        second={8:dict(action=5,identity=dict(hwnd=8,pid=13,process_stamp=35,window_class="Other"))}
        self.assertFalse(worker.closure_evidence_valid({**checks,**second},[status()],["4"]))

    def test_window_status_hidden_recycled_and_unavailable_are_not_absent(self):
        import __main__ as host
        win32gui=SimpleNamespace(IsWindow=Mock(return_value=True),IsWindowVisible=Mock(return_value=False),
                                IsIconic=Mock(return_value=True),GetClassName=Mock(return_value="Example"))
        win32process=SimpleNamespace(GetWindowThreadProcessId=Mock(return_value=(1,12)))
        owner=(12,34,"example.exe")
        binding=(7,owner,"Example",())
        req={"_closed_window_bindings":{7:binding}}
        with patch.dict(sys.modules,win32gui=win32gui,win32process=win32process,psutil=SimpleNamespace()), \
             patch.object(host,"session_gate",create=True), \
             patch.object(host,"process_identity",return_value=owner,create=True) as proc:
            self.assertEqual(rt.system_action("window_status",{"handle":7},req)["state"],"present")
            proc.return_value=(99,35,"other.exe")
            self.assertEqual(rt.system_action("window_status",{"handle":7},req)["state"],"unknown")
            proc.side_effect=PermissionError()
            self.assertEqual(rt.system_action("window_status",{"handle":7},req)["state"],"unknown")
            win32gui.IsWindow.return_value=False
            self.assertEqual(rt.system_action("window_status",{"handle":7},req)["state"],"absent")
            self.assertEqual(rt.system_action("window_inspect",{"handle":7},req)["state"],"absent")
            self.assertEqual(rt.system_action("window_status",{"handle":8},req)["state"],"unknown")

    def setUp(self):
        self.tmp=tempfile.TemporaryDirectory()
        self.addCleanup(self.tmp.cleanup)
        self.root=Path(self.tmp.name)
        self.dbpath=self.root/"events.sqlite3"
        with closing(sqlite3.connect(self.dbpath)) as c, c:
            c.execute("CREATE TABLE agent_events(id INTEGER PRIMARY KEY,conversation TEXT,turn TEXT,kind TEXT,payload TEXT,stamp REAL DEFAULT 1)")

    def event(self,turn,kind,data):
        with closing(sqlite3.connect(self.dbpath)) as c, c:
            c.execute("INSERT INTO agent_events(conversation,turn,kind,payload) VALUES('conversation',?,?,?)",
                      (turn,kind,json.dumps(data,ensure_ascii=False)))

    def context(self):
        with patch.multiple(rt,db=lambda:closing(sqlite3.connect(self.dbpath)),task_id="current",
                            pending_verification=lambda r:dict(state="waiting_for_user"),
                            related_notes=lambda r:[],workspace=lambda:self.root,diagnostic=lambda *a,**k:None):
            return rt.session_context(dict(conversation="0"*32,provider=3,shareResults=True,context=4096))

    def test_dialogue_survives_execution_pressure(self):
        self.event("first","user",dict(text="פתח Paint — открой Paint"))
        self.event("first","terminal",dict(kind="answer",text="Paint opened"))
        for i in range(7):
            self.event("busy","task_state",dict(goal="x"*600,status="observed",step=i))
            self.event("busy","observation",dict(tool="yak.list_windows",result="x"*1200))
        with closing(sqlite3.connect(self.dbpath)) as c, c:
            c.execute("UPDATE agent_events SET conversation=?",("0"*32,))
        ctx=self.context()
        self.assertTrue(any(x["kind"]=="user" and "Paint" in x["data"]["text"] for x in ctx))
        self.assertTrue(any(x["kind"]=="pending_verification" for x in ctx))

    def test_long_unicode_dialogue_is_bounded(self):
        self.event("first","user",dict(text="שלום привет " * 300))
        with closing(sqlite3.connect(self.dbpath)) as c, c:c.execute("UPDATE agent_events SET conversation=?",("0"*32,))
        ctx=self.context()
        user=next(x for x in ctx if x["kind"]=="user")
        self.assertTrue(user["data"]["excerpt"])
        self.assertIn("שלום",user["data"]["text"])

    def test_window_entities_preserve_multiple_windows_and_origin(self):
        binding=(10,(20,30,r"C:\\Apps\\paint.exe"),"Window",())
        first=rt.window_entity_identity(binding)
        first.update(provenance="opened_this_turn",action="yak.app_open",step=2)
        second=dict(first,hwnd=11,provenance="observed",action="yak.target_window_observe")
        self.event("one","window_entity",first)
        self.event("two","window_entity",second)
        self.event("three","window_entity",dict(first,provenance="focused",action="yak.window_focus"))
        with patch.object(rt,"db",lambda:closing(sqlite3.connect(self.dbpath))):
            entities=rt.recent_window_entities("conversation","current")
        self.assertEqual({e["hwnd"] for e in entities},{10,11})
        self.assertEqual(entities[0]["origin_turn"],"one")
        self.assertTrue(rt.retained_window_matches(binding,entities))
        recycled=(10,(20,31,r"C:\\Apps\\paint.exe"),"Window",())
        self.assertFalse(rt.retained_window_matches(recycled,entities))
        self.assertTrue(rt.retained_window_matches((12,binding[1],binding[2],()),entities))

    def test_confirmed_absence_survives_followup_without_rebinding(self):
        binding=(10,(20,30,r"C:\Apps\paint.exe"),"Window",())
        entity=rt.window_entity_identity(binding)
        entity.update(title="Untitled",provenance="opened_this_turn",action="yak.app_open")
        self.event("open","window_entity",entity)
        self.event("close","window_entity",dict(entity,provenance="confirmed_absent",action="yak.window_status"))
        with patch.object(rt,"db",lambda:closing(sqlite3.connect(self.dbpath))):
            retained=rt.recent_window_entities("conversation","current")
        self.assertEqual(retained[0]["provenance"],"confirmed_absent")
        self.assertEqual(retained[0]["origin_turn"],"open")
        self.assertEqual(rt.retained_absent_window({"_operational_entities":retained},10)["pid"],20)
        self.assertFalse(rt.retained_window_matches(binding,retained))

    def test_dialogue_pressure_preserves_multiple_window_entities(self):
        for turn,hwnd,app in (("paint",10,"paint.exe"),("notepad",11,"notepad.exe")):
            entity=rt.window_entity_identity((hwnd,(20+hwnd,30+hwnd,app),"Window",()))
            entity.update(title="Untitled",provenance="opened_this_turn",action="yak.app_open",step=1)
            self.event(turn,"window_entity",entity)
        for i in range(12):
            self.event(str(i),"user",dict(text="Previous dialogue "*50))
            self.event(str(i),"terminal",dict(kind="answer",text="Previous result "*50))
        with closing(sqlite3.connect(self.dbpath)) as c, c:c.execute("UPDATE agent_events SET conversation=?",("0"*32,))
        ctx=self.context()
        entities=[x["data"] for x in ctx if x["kind"]=="observed_window_entity"]
        self.assertEqual({x["hwnd"] for x in entities},{10,11})
        self.assertTrue(all("app_id" not in x and x["origin_turn"] for x in entities))
        self.assertTrue(any(x["kind"]=="user" for x in ctx))

    def test_allocation_shares_unused_capacity_and_skips_oversized_records(self):
        dialogue=[(1,dict(kind="user",data=dict(text="u"*200)))]
        entities=[dict(data="x"*5000),dict(data="y"*100),dict(data="z"*100)]
        di,ei,used=rt.allocate_context_channels(dialogue,entities,1200,200)
        self.assertEqual(di,[0])
        self.assertEqual(ei,[1,2])
        self.assertLessEqual(used,1000)
        di,ei,_=rt.allocate_context_channels(dialogue,[],1200,0)
        self.assertEqual((di,ei),([0],[]))

    def test_window_coverage_reports_eviction_and_same_app_instances(self):
        for i in range(12):
            entity=rt.window_entity_identity((100+i,(20,30,"paint.exe"),"Window",()))
            entity.update(title="Untitled",provenance="opened_this_turn",action="yak.app_open",step=1)
            self.event(str(i),"window_entity",entity)
        self.event("user","user",dict(text="Return to the earlier window"))
        with closing(sqlite3.connect(self.dbpath)) as c, c:c.execute("UPDATE agent_events SET conversation=?",("0"*32,))
        ctx=self.context()
        coverage=next(x["data"] for x in ctx if x["kind"]=="window_entity_coverage")
        self.assertFalse(coverage["complete"])
        self.assertGreaterEqual(coverage["evicted_at_least"],1)
        windows=[x["data"]["hwnd"] for x in ctx if x["kind"]=="observed_window_entity"]
        self.assertGreater(len(windows),1)
        self.assertEqual(len(windows),len(set(windows)))

    def test_focus_proof_requires_same_process_and_foreground(self):
        import worker
        expected=dict(_expected_hwnd=10,pid=20,_expected_process_stamp=30)
        observed=dict(window_handle=10,pid=20,process_stamp=30,foreground=True)
        self.assertTrue(worker.window_focus_observed(observed,expected))
        for change in (dict(foreground=False),dict(window_handle=11),dict(pid=21),dict(process_stamp=31)):
            self.assertFalse(worker.window_focus_observed(dict(observed,**change),expected))

    def test_later_window_readback_can_support_completion(self):
        import worker
        def observation(i,**changes):
            state=dict(hwnd=10,pid=20,process_stamp=30,foreground=True)
            state.update(changes)
            return dict(id=str(i),tool="yak.target_window_observe",failed=False,result=json.dumps(state))
        rows=[observation(7),observation(8)]
        self.assertEqual(worker.cited_window_proof(rows,("7",10),["8"])["observation"],"8")
        for change in (dict(foreground=False),dict(process_stamp=31),dict(pid=21),dict(hwnd=11)):
            self.assertIsNone(worker.cited_window_proof([rows[0],observation(8,**change)],("7",10),["8"]))
        self.assertIsNone(worker.cited_window_proof([rows[0],rows[1],observation(9,foreground=False)],("7",10),["8"]))
        self.assertIsNone(worker.cited_window_proof([rows[0],rows[1],observation(9,hwnd=11)],("7",10),["8"]))
        self.assertIsNone(worker.cited_window_proof([rows[0],dict(rows[1],failed=True)],("7",10),["7"]))
        self.assertEqual(worker.cited_window_proof([rows[0],dict(rows[1],failed=True,window_query="named")],("7",10),["7"])["observation"],"7")
        self.assertEqual(worker.cited_window_proof([rows[0],dict(rows[1],failed=True,window_query="reference")],("7",10),["7"])["observation"],"7")
        self.assertIsNone(worker.cited_window_proof([rows[0],dict(rows[1],failed=True,window_query="foreground")],("7",10),["7"]))
        listing=dict(id="9",tool="yak.list_windows",failed=False,window_inventory=dict(
            complete=True,requested_hwnd=10,states=[dict(hwnd=10,pid=20,process_stamp=30,foreground=True)]))
        self.assertEqual(worker.cited_window_proof([rows[0],listing],("7",10),["9"])["observation"],"9")
        missing=dict(listing,window_inventory=dict(complete=True,requested_hwnd=10,states=[]))
        self.assertIsNone(worker.cited_window_proof([rows[0],missing],("7",10),["7"]))

    def config(self):
        cfg=dict(run="run1",cell="cell1",model="test/model",route="test",
                 context_tokens=1000,output_tokens=100,prompt_usd_per_million=1,
                 completion_usd_per_million=2,baseline_nano_usd=100)
        path=self.root/"config.json"
        path.write_text(json.dumps(cfg),encoding="utf-8")
        return path,cfg

    def test_reservation_is_atomic_and_unknown_blocks_restart(self):
        path,cfg=self.config()
        with patch.dict(os.environ,HEY_YAK_EXPERIMENT_CONFIG=str(path),LOCALAPPDATA=str(self.root)), \
             patch.multiple(rt,experiment_check_billing=lambda k,c:None,experiment_model_bounds=lambda c:None,
                            diagnostic=lambda *a,**k:None):
            req=dict(provider=3,model=cfg["model"],apiKey="fixture")
            def reserve():
                try:return rt.experiment_reserve(req,dict(messages=[dict(role="user",content="test")]))
                except PermissionError:return None
            with concurrent.futures.ThreadPoolExecutor(max_workers=2) as pool:
                receipts=list(pool.map(lambda _:reserve(),range(2)))
            self.assertEqual(sum(r is not None for r in receipts),1)
            receipt=next(r for r in receipts if r)
            rt.experiment_settle(receipt,{})
            self.assertIsNone(reserve())
            rt.experiment_settle(receipt,{"cost":0.0000005})
            rt.experiment_settle(receipt,{"cost":0.0000005})
            self.assertIsNotNone(reserve())

    def test_bound_exceeded_blocks_further_dispatch(self):
        path,cfg=self.config()
        with patch.dict(os.environ,HEY_YAK_EXPERIMENT_CONFIG=str(path),LOCALAPPDATA=str(self.root)), \
             patch.multiple(rt,experiment_check_billing=lambda k,c:None,experiment_model_bounds=lambda c:None,
                            diagnostic=lambda *a,**k:None):
            req=dict(provider=3,model=cfg["model"],apiKey="fixture")
            body=dict(messages=[dict(role="user",content="test")])
            receipt=rt.experiment_reserve(req,body)
            rt.experiment_settle(receipt,{"cost":1})
            with self.assertRaises(PermissionError):rt.experiment_reserve(req,body)

    def test_route_price_and_context_bounds(self):
        _,cfg=self.config()
        endpoint=dict(tag="test",context_length=1000,pricing=dict(prompt="0.000001",completion="0.000002"))
        payload=dict(data=dict(id=cfg["model"],endpoints=[endpoint]))
        rt._experiment_catalog.clear()
        with patch.object(rt.urllib.request,"urlopen",return_value=io.BytesIO(json.dumps(payload).encode())):
            rt.experiment_model_bounds(cfg)
        endpoint=rt._experiment_catalog[cfg["model"]][1][0]
        endpoint["pricing"]["completion"]="0.000003"
        with self.assertRaises(PermissionError):rt.experiment_model_bounds(cfg)
        endpoint["pricing"]["completion"]="0.000002"
        endpoint["context_length"]=1001
        with self.assertRaises(PermissionError):rt.experiment_model_bounds(cfg)
        rt._experiment_catalog.clear()

    def test_billing_unknown_and_run_cap_fail_closed(self):
        path,cfg=self.config()
        cfg.update(context_tokens=1000000,prompt_usd_per_million=1)
        path.write_text(json.dumps(cfg),encoding="utf-8")
        with patch.dict(os.environ,HEY_YAK_EXPERIMENT_CONFIG=str(path),LOCALAPPDATA=str(self.root)), \
             patch.multiple(rt,experiment_model_bounds=lambda c:None,diagnostic=lambda *a,**k:None):
            req=dict(provider=3,model=cfg["model"],apiKey="fixture")
            body=dict(messages=[dict(role="user",content="test")])
            with patch.object(rt,"experiment_check_billing",side_effect=PermissionError):
                with self.assertRaises(PermissionError):rt.experiment_reserve(req,body)
            with patch.object(rt,"experiment_check_billing",return_value=None):
                with self.assertRaises(PermissionError):rt.experiment_reserve(req,body)

    def test_owner_attestation_is_scoped_and_expires(self):
        import time
        _,cfg=self.config()
        cfg["session"]="fixture-session"
        with patch.dict(os.environ,LOCALAPPDATA=str(self.root)), \
             patch.object(rt.urllib.request,"urlopen",side_effect=OSError):
            with self.assertRaises(PermissionError):rt.experiment_check_billing("fixture-key",cfg)
            folder=self.root/"HeyYak"/"Experiments"
            identity=json.loads((folder/"billing-identity.json").read_text())
            confirmation=dict(identity,no_byok=True,unchanged=True,no_auto_purchase=True,confirmed_at=time.time())
            (folder/"billing-confirmation.json").write_text(json.dumps(confirmation))
            rt.experiment_check_billing("fixture-key",cfg)
            with self.assertRaises(PermissionError):rt.experiment_check_billing("other-key",cfg)
            confirmation["confirmed_at"]=time.time()-15000
            (folder/"billing-confirmation.json").write_text(json.dumps(confirmation))
            with self.assertRaises(PermissionError):rt.experiment_check_billing("fixture-key",cfg)

    def test_provider_serialization_and_guard_before_transport(self):
        from contextlib import nullcontext
        from types import SimpleNamespace
        sent=[]
        class Response:
            status=200
            headers=SimpleNamespace(get_content_type=lambda:"application/json")
            def read(self,n):
                return json.dumps(dict(choices=[dict(message=dict(content='{"text":"ok"}'))],
                                       usage=dict(cost=0))).encode()
        def transport(post,timeout):
            sent.append(json.loads(post.data))
            return nullcontext(Response())
        messages=[dict(role="system",content="system"),
                  dict(role="user",content=json.dumps(dict(original="continue",active_conversation=[dict(text="שלום")])))]
        req=dict(provider=3,model="test/model",apiKey="fixture")
        native={"focus":dict(description="Focus",schema=dict(type="object",properties={}))}
        with patch.dict(os.environ,HEY_YAK_EXPERIMENT_CONFIG=""), \
             patch.multiple(rt,cancellable_model_open=transport,diagnostic=lambda *a,**k:None,trace=lambda *a,**k:None):
            rt.cloud(req,messages)
            rt.cloud(dict(req,_native_planning_tools=native),messages)
        self.assertIn("response_format",sent[0])
        self.assertNotIn("tools",sent[0])
        self.assertIn("tools",sent[1])
        self.assertNotIn("response_format",sent[1])
        with patch.multiple(rt,experiment_reserve=lambda *a:(_ for _ in ()).throw(PermissionError()),
                            diagnostic=lambda *a,**k:None,trace=lambda *a,**k:None,
                            cancellable_model_open=transport), \
             patch.dict(os.environ,HEY_YAK_EXPERIMENT_CONFIG="fixture"):
            with self.assertRaises(rt.ExperimentGuardError):rt.cloud(req,messages)
        self.assertEqual(len(sent),2)

    def test_structured_observation_matching(self):
        import worker
        result=json.dumps(dict(items=[dict(ref="r1",label="שלום",value="exact  text")]),ensure_ascii=False)
        observed=json.dumps(dict(ref="r1",label="שלום",value="exact  text"),ensure_ascii=False)
        escaped=json.dumps(observed,ensure_ascii=False)
        self.assertTrue(worker.observation_excerpt_matches(escaped,result))
        wrong=json.dumps(json.dumps(dict(ref="r1",label="שלום",value="exact text"),ensure_ascii=False),ensure_ascii=False)
        self.assertFalse(worker.observation_excerpt_matches(wrong,result))
        ref_only=json.dumps(json.dumps(dict(ref="r1"),ensure_ascii=False))
        self.assertFalse(worker.observation_excerpt_matches(ref_only,result))

    def test_experiment_fixture_is_scoped_and_hash_checked(self):
        import hashlib
        folder=self.root/"HeyYak"/"Experiments"
        folder.mkdir(parents=True)
        fixture=json.dumps({"fresh":{"active_conversation":["Synthetic referent"],
                                     "historical_notes":["Unrelated synthetic note"]}}).encode()
        (folder/"fixture.json").write_bytes(fixture)
        path=self.root/"config.json"
        cfg=dict(cell="fresh",model="test/model",fixture_sha256=hashlib.sha256(fixture).hexdigest())
        path.write_text(json.dumps(cfg))
        with patch.dict(os.environ,HEY_YAK_EXPERIMENT_CONFIG=str(path),LOCALAPPDATA=str(self.root)):
            req=dict(provider=3,model="test/model",goal="current")
            with patch.object(rt,"session_context",return_value=[]):
                packet=rt.goal_context(req)
            self.assertEqual(packet["original"],"current")
            self.assertTrue(packet["active_conversation"][0]["synthetic"])
            self.assertFalse(packet["historical_notes"][0]["authorization"])
            with patch.multiple(rt,session_context=lambda r:[],layout_candidates=lambda g:[],tr=lambda k:k,
                                builtin_tools=lambda b:{},trace=lambda *a:None), \
                 patch.object(rt,"chat",return_value=json.dumps(dict(meaning="current",confidence="clear"))) as chat:
                rt.interpret_request(dict(req,searchMode="off"),lambda *a:None)
            probe=json.loads(chat.call_args.args[1][1]["content"])
            self.assertEqual(len(probe["prior_session"]),2)
            self.assertTrue(probe["prior_session"][0]["synthetic"])
            (folder/"fixture.json").write_bytes(b"changed")
            with self.assertRaises(rt.ExperimentGuardError):rt.experiment_context_fixture(req)

    def test_usage_totals_distinguish_missing_and_all_conversations(self):
        folder=self.root/"HeyYak"/"Logs"
        folder.mkdir(parents=True)
        with closing(sqlite3.connect(folder/"usage-metrics.sqlite3")) as c,c:
            c.execute("CREATE TABLE events (stamp REAL,conversation TEXT,kind TEXT,metadata TEXT)")
            for conv,data in (("a",dict(input_tokens=10,output_tokens=2,cost_usd=.01)),
                              ("b",dict(input_tokens=20,output_tokens=3,cost_usd=None))):
                c.execute("INSERT INTO events VALUES (0,?,'usage',?)",(conv,json.dumps(data)))
        with patch.dict(os.environ,LOCALAPPDATA=str(self.root)), \
             patch.object(rt,"tr",side_effect=lambda k,*args:f"{k}:{args}"):
            self.assertEqual(rt.usage_summary("a")["groups"][0]["input_tokens"],10)
            self.assertEqual(rt.usage_summary()["groups"][0]["input_tokens"],30)
            self.assertIn("chat.usage_partial",rt.usage_totals())
        with patch.object(rt,"diagnostic") as diagnostic:
            rt.report_usage(None,None,{})
            self.assertEqual(diagnostic.call_args.args[0],"usage")
            self.assertIsNone(diagnostic.call_args.kwargs["cost_usd"])

    def test_experiment_allows_native_text_tools_but_blocks_images(self):
        path,cfg=self.config()
        with patch.dict(os.environ,HEY_YAK_EXPERIMENT_CONFIG=str(path),LOCALAPPDATA=str(self.root)), \
             patch.multiple(rt,experiment_check_billing=lambda k,c:None,experiment_model_bounds=lambda c:None,
                            diagnostic=lambda *a,**k:None):
            req=dict(provider=3,model=cfg["model"],apiKey="fixture")
            native=dict(role="assistant",content=None,tool_calls=[dict(function=dict(arguments="{}"))])
            self.assertTrue(rt.experiment_reserve(req,dict(messages=[native])))
            image=dict(role="user",content=[dict(type="image_url",image_url={"url":"fixture"})])
            with self.assertRaises(PermissionError):rt.experiment_reserve(req,dict(messages=[image]))


if __name__=="__main__":
    unittest.main()
