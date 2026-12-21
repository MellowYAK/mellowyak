# User-facing text must use translation keys only, including English. Edit language resources first.
"""Focused routing integration checks with a simulated desktop dispatcher."""
import json
from pathlib import Path
import sys
import unittest
from unittest.mock import patch

sys.path.insert(0,str(Path(__file__).resolve().parents[1]))
import worker


class CompoundRoutingTests(unittest.TestCase):
    def test_compound_open_continues_through_authorized_tools(self):
        rt=worker.rt
        names=("yak.app_open","yak.list_windows","yak.surface_input","yak.surface_observe")
        catalog={n:(dict(name=n,inputSchema={"type":"object","properties":{}}),None,n) for n in names}
        calls=[]
        frames=[]
        req=dict(goal="Open Notepad and type hello",agentTools=True,shareResults=True,provider=3)

        def dispatch(request,method,params,emit,read):
            if method=="list":return "local catalog"
            self.assertEqual(method,"call")
            name=params["name"]
            calls.append(name)
            request["_native_receipt"]={}
            if name=="yak.app_open":
                request["_native_receipt"]=dict(dispatched=True,foreground=True)
                return '{"foreground":true}'
            if name=="yak.list_windows":return '{"window":"Notepad"}'
            if name=="yak.surface_input":
                request["_native_receipt"]=dict(dispatched=True,verified=True,observation_target="ref",hwnd=42,text_integrity="verified")
                return '{"dispatched":true}'
            return '{"hwnd":42,"frame":"fresh","text":"hello"}'

        plans=iter([
            dict(name="yak.app_open",arguments=dict(discovery_ref="fixture-reference")),
            dict(name="yak.surface_input",arguments=dict(target="ref",frame="fresh",operation="text",text="hello")),
            dict(text="Done",status="complete",evidence=["4"],
                 verification=dict(observation="4",excerpt="hello"),
                 objective_evidence=[dict(index=0,observation="2",excerpt="Notepad"),
                                     dict(index=1,observation="4",excerpt="hello")])
        ])
        def model(request,prompt,packet,validate,**kwargs):return validate(next(plans))
        with patch.multiple(rt,agent_tools_allowed=lambda r:True,goal_context=lambda r:{},
                capabilities=lambda r:catalog,mcp=dispatch,validate_args=lambda *a:None,
                diagnostic=lambda *a,**k:None,execution_state=lambda *a,**k:None,
                set_agent_guard=lambda *a:None,check_cancellation=lambda:None,desktop_mode=lambda r:2,
                trace=lambda *a,**k:None,save_quote=lambda *a:None,
                tool_risk=lambda n:"read" if n in ("yak.list_windows","yak.surface_observe") else "system",
                tr=lambda key,*a:key), \
             patch.object(worker,"persona",return_value=""), \
             patch.object(worker,"planned_chat",return_value=json.dumps(dict(intent="open",target="notepad"))), \
             patch.object(worker,"agent_json",side_effect=model), \
             patch.object(worker,"launch_request") as launch, \
             patch.object(worker,"emit",side_effect=lambda *a,**k:frames.append(a)):
            worker.route_turn(req,{"notepad"},"local catalog")
        launch.assert_not_called()
        self.assertEqual(calls,list(names),frames)
        self.assertTrue(any(f[0]=="answer" for f in frames))
        self.assertFalse(req.get("_launch_only",False))

    def test_original_goal_retained_for_planning(self):
        with patch.object(worker.rt,"session_context",return_value=[]):
            for goal in ("Open Notepad","Open Notepad and type hello"):
                self.assertEqual(worker.rt.goal_context(dict(goal=goal))["original"],goal)

    def test_disabled_tools_block_compound(self):
        rt=worker.rt
        frames=[]
        with patch.multiple(rt,agent_tools_allowed=lambda r:False,goal_context=lambda r:{},
                diagnostic=lambda *a,**k:None,execution_state=lambda *a,**k:None,
                trace=lambda *a,**k:None,save_quote=lambda *a:None,tr=lambda key,*a:key), \
             patch.object(worker,"persona",return_value=""), \
             patch.object(worker,"planned_chat",return_value=json.dumps(dict(intent="open",target="notepad"))), \
             patch.object(worker,"tool_turn") as tools, \
             patch.object(worker,"emit",side_effect=lambda *a:frames.append(a)):
            worker.route_turn(dict(goal="Open Notepad and type hello"),{"notepad"},"")
        tools.assert_not_called()
        self.assertTrue(any(f[0]=="blocked" for f in frames))


if __name__=="__main__":
    unittest.main()
