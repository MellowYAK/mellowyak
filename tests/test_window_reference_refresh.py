# User-facing text must use translation keys only, including English. Edit language resources first.
"""Offline checks for identity-bound window re-observation."""
import __main__
from pathlib import Path
import sys
import time
from types import SimpleNamespace
import unittest
from unittest.mock import patch

sys.path.insert(0,str(Path(__file__).resolve().parents[1]))
import runtime_yak as rt
import worker


class WindowReferenceRefreshTests(unittest.TestCase):
    def setUp(self):
        self.binding=(42,(7,123,"example.exe"),"Example",())
        self.token="window:old"
        self.req={"_observed_windows":{self.token:dict(binding=self.binding,expires=time.monotonic()-1)}}
        self.gui=SimpleNamespace(GetWindowText=lambda h:"Example",GetClassName=lambda h:"Example",
            GetWindowRect=lambda h:(0,0,100,100),GetForegroundWindow=lambda:42,
            IsWindowVisible=lambda h:True,IsIconic=lambda h:False,IsWindowEnabled=lambda h:True,
            GetWindowPlacement=lambda h:(0,1))
        self.process=SimpleNamespace(GetWindowThreadProcessId=lambda h:(1,7))
        for p in (patch.dict(sys.modules,win32gui=self.gui,win32process=self.process),
                  patch.object(worker,"session_gate"),
                  patch.object(worker,"check_identity"),
                  patch.object(__main__,"session_gate",create=True),
                  patch.object(__main__,"check_identity",create=True),
                  patch.object(__main__,"window_owner_chain",return_value=[],create=True),
                  patch.object(__main__,"owned_visible_windows",return_value=[],create=True),
                  patch.object(rt,"identity",return_value=dict(started_us=123))):
            p.start()
            self.addCleanup(p.stop)

    def test_expired_target_blocks_input_and_recovery_reobserves_identity(self):
        with self.assertRaises(rt.NativeExecutionError) as error:
            worker.resolve_target(self.req,self.token)
        self.assertEqual(error.exception.stage,"focus_prepare")
        for tool in ("yak.control_action","yak.control_list"):
            recovery=worker.observation_recovery(tool,dict(target=self.token),self.req,error.exception)
            self.assertFalse(recovery["dispatch_attempted"])
            self.assertEqual(recovery["next_observation"]["arguments"]["target"],self.token)
        result=rt.target_window_observe(dict(target=self.token),self.req)
        fresh=result["target"]
        self.assertNotEqual(fresh,self.token)
        self.assertEqual(worker.resolve_target(self.req,fresh)[4],self.binding)
        with self.assertRaises(rt.NativeExecutionError):worker.resolve_target(self.req,self.token)

    def test_recycled_handle_cannot_be_refreshed(self):
        with patch.object(__main__,"check_identity",side_effect=ValueError("Changed")):
            with self.assertRaises(ValueError):rt.target_window_observe(dict(target=self.token),self.req)
        self.assertEqual(len(self.req["_observed_windows"]),1)

    def test_unknown_token_cannot_be_refreshed(self):
        with self.assertRaises(rt.NativeExecutionError):
            rt.target_window_observe(dict(target="window:unknown"),self.req)

    def test_expired_identity_retained_without_extending_its_authority(self):
        fresh=rt.bind_observation_window(self.binding,self.req)
        self.assertIn(self.token,self.req["_observed_windows"])
        self.assertIn(fresh,self.req["_observed_windows"])
        with self.assertRaises(rt.NativeExecutionError):worker.resolve_target(self.req,self.token)

    def test_recorded_elapsed_time_replays_expiry_and_refresh(self):
        # B1 observed the window at 26.187s and attempted input at 149.827s.
        self.req["_observed_windows"][self.token]["expires"]=26.187+120
        with patch.object(time,"monotonic",return_value=149.827):
            with self.assertRaises(rt.NativeExecutionError) as error:
                worker.resolve_target(self.req,self.token)
            recovery=worker.observation_recovery("yak.control_action",dict(target=self.token),self.req,error.exception)
            refreshed=rt.target_window_observe(recovery["next_observation"]["arguments"],self.req)
            self.assertEqual(worker.resolve_target(self.req,refreshed["target"])[4],self.binding)

    def test_uncertain_dispatch_does_not_trigger_expiry_recovery(self):
        error=rt.NativeExecutionError("observation_changed","native_dispatch")
        recovery=worker.observation_recovery("yak.control_action",dict(target=self.token),self.req,error)
        self.assertNotIn("dispatch_attempted",recovery)
        self.assertNotIn("expired",recovery["instruction"])


if __name__=="__main__":unittest.main()
