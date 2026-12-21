# User-facing text must use translation keys only, including English. Edit language resources first.
"""Offline regression tests for provider generation correlation and settlement."""
from contextlib import closing
import io
import json
import os
from pathlib import Path
import sqlite3
import sys
import tempfile
import unittest
from unittest.mock import patch

sys.path.insert(0,str(Path(__file__).resolve().parents[1]))
import runtime_yak as rt


class GenerationReconciliationTests(unittest.TestCase):
    def setUp(self):
        tmp=tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.root=Path(tmp.name)
        self.cfg=dict(run="run",cell="cell",model="test/model",route="test",
                      context_tokens=1000,output_tokens=100,prompt_usd_per_million=1,
                      completion_usd_per_million=2,baseline_nano_usd=0)
        config=self.root/"config.json"
        config.write_text(json.dumps(self.cfg),encoding="utf-8")
        for p in (patch.dict(os.environ,HEY_YAK_EXPERIMENT_CONFIG=str(config),LOCALAPPDATA=str(self.root)),
                  patch.multiple(rt,experiment_check_billing=lambda *a:None,
                                 experiment_model_bounds=lambda *a:None,diagnostic=lambda *a,**k:None)):
            p.start()
            self.addCleanup(p.stop)
        self.req=dict(provider=3,model="test/model",apiKey="fixture",_model_call_id="call")
        self.body=dict(messages=[dict(role="user",content="test")])

    def reserve(self):
        self.req["_experiment_receipt"]=rt.experiment_reserve(self.req,self.body)
        return self.req["_experiment_receipt"]

    def row(self):
        with closing(sqlite3.connect(rt.experiment_ledger_path())) as c:
            return c.execute("""SELECT r.charged,g.generation,g.state,g.provenance
                FROM reservations r JOIN generation_links g ON r.id=g.receipt""").fetchone()

    def test_stream_identity_persists_before_cancellation(self):
        self.reserve()
        wire=b'data: {"id":"gen-abc","choices":[{"delta":{"content":"hello"}}]}\n\n'
        with self.assertRaises(InterruptedError):
            with rt.experiment_dispatch(self.req):
                with patch.object(rt,"report_usage"), self.assertRaises(rt.StreamProtocolError):
                    rt.stream_reply(io.BytesIO(wire),3,None,self.req)
                raise InterruptedError()
        self.assertEqual(self.row(),(None,"gen-abc","cancelled_unresolved",None))
        with self.assertRaises(PermissionError):self.reserve()

    def test_cancel_before_identity_and_restart_stays_blocked(self):
        self.reserve()
        with self.assertRaises(InterruptedError):
            with rt.experiment_dispatch(self.req):raise InterruptedError()
        self.assertEqual(self.row(),(None,None,"cancelled_unresolved",None))
        with patch.object(rt.urllib.request,"urlopen") as lookup:
            rt.experiment_reconcile_pending("fixture")
            lookup.assert_not_called()
        with self.assertRaises(PermissionError):self.reserve()

    def test_late_exact_charge_is_idempotent(self):
        receipt=self.reserve()
        rt.experiment_bind_generation(self.req,"gen-abc")
        with patch.object(rt.urllib.request,"urlopen",return_value=io.BytesIO(json.dumps(
            dict(data=dict(id="gen-abc",model="test/model",is_byok=False,total_cost=0.0000005))
        ).encode())) as lookup:
            rt.experiment_reconcile_pending("other-key")
            lookup.assert_not_called()
            rt.experiment_reconcile_pending("fixture")
            rt.experiment_reconcile_pending("fixture")
            self.assertEqual(lookup.call_count,1)
        self.assertEqual(self.row(),(500,"gen-abc","settled","generation_metadata"))
        rt.experiment_settle(receipt,{"cost":0.0000005})
        self.assertEqual(self.row()[0],500)
        self.assertIsNotNone(self.reserve())

    def test_ambiguous_missing_and_failed_records_stay_pending(self):
        receipt=self.reserve()
        rt.experiment_bind_generation(self.req,"gen-abc")
        for data in (dict(id="gen-other",model="test/model",is_byok=False,total_cost=0),
                     dict(id="gen-abc",model="other/model",is_byok=False,total_cost=0),
                     dict(id="gen-abc",model="test/model",is_byok=True,total_cost=0),
                     dict(id="gen-abc",model="test/model",total_cost=0),
                     dict(id="gen-abc",model="test/model",is_byok=False)):
            with patch.object(rt.urllib.request,"urlopen",return_value=io.BytesIO(json.dumps(dict(data=data)).encode())):
                rt.experiment_reconcile_generation(receipt,"gen-abc","test/model","fixture")
            self.assertIsNone(self.row()[0])
        with patch.object(rt.urllib.request,"urlopen",side_effect=OSError):
            rt.experiment_reconcile_pending("fixture")
        with self.assertRaises(PermissionError):self.reserve()

    def test_normal_completion_and_conflicting_identity(self):
        receipt=self.reserve()
        with rt.experiment_dispatch(self.req):
            rt.experiment_bind_generation(self.req,"gen-abc")
            rt.experiment_bind_generation(self.req,"gen-abc")
            with self.assertRaises(PermissionError):rt.experiment_bind_generation(self.req,"gen-other")
            rt.experiment_settle(receipt,{"cost":0})
        self.assertEqual(self.row(),(0,"gen-abc","settled","provider_usage"))

    def test_complete_stream_records_identity_and_final_usage(self):
        self.reserve()
        wire=(b'data: {"id":"gen-abc","choices":[{"delta":{"content":"hello"}}]}\n\n'
              b'data: {"id":"gen-abc","choices":[{"delta":{},"finish_reason":"stop"}]}\n\n'
              b'data: {"id":"gen-abc","choices":[],"usage":{"cost":0.0000005}}\n\n'
              b'data: [DONE]\n\n')
        with rt.experiment_dispatch(self.req):
            self.assertEqual(rt.stream_reply(io.BytesIO(wire),3,None,self.req),"hello")
        self.assertEqual(self.row(),(500,"gen-abc","settled","provider_usage"))

    def test_multiple_receipts_cannot_share_generation(self):
        receipt=self.reserve()
        rt.experiment_bind_generation(self.req,"gen-abc")
        rt.experiment_settle(receipt,{"cost":0})
        self.reserve()
        with self.assertRaises(sqlite3.IntegrityError):rt.experiment_bind_generation(self.req,"gen-abc")
        with self.assertRaises(PermissionError):self.reserve()

    def test_interrupted_stream_and_missing_usage_remain_reserved(self):
        receipt=self.reserve()
        with self.assertRaises(OSError):
            with rt.experiment_dispatch(self.req):
                rt.experiment_bind_generation(self.req,"gen-abc")
                raise OSError()
        self.assertEqual(self.row(),(None,"gen-abc","interrupted_unresolved",None))
        rt.experiment_settle(receipt,{})
        self.assertIsNone(self.row()[0])
        with self.assertRaises(PermissionError):self.reserve()


if __name__=="__main__":unittest.main()
