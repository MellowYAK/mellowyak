# User-facing text must use translation keys only, including English. Edit language resources first.
"""Deterministic tests for conservative experiment accounting."""
from contextlib import closing
from concurrent.futures import ThreadPoolExecutor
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

class ExperimentAccountingTests(unittest.TestCase):
    def setUp(self):
        temporary=tempfile.TemporaryDirectory()
        self.addCleanup(temporary.cleanup)
        self.root=Path(temporary.name)
        self.cfg=dict(run="run",cell="cell",assignment="assignment",
                      historical_receipt="legacy",model="test/model",route="test",
                      context_tokens=1000,output_tokens=100,prompt_usd_per_million=1,
                      completion_usd_per_million=2,baseline_nano_usd=100)
        self.config=self.root/"config.json"
        self.config.write_text(json.dumps(self.cfg),encoding="utf-8")
        for p in (patch.dict(os.environ,HEY_YAK_EXPERIMENT_CONFIG=str(self.config),LOCALAPPDATA=str(self.root)),
                  patch.multiple(rt,experiment_check_billing=lambda *a:None,
                                 experiment_model_bounds=lambda *a:None,diagnostic=lambda *a,**k:None)):
            p.start()
            self.addCleanup(p.stop)
        self.path=rt.experiment_ledger_path()
        self.path.parent.mkdir(parents=True)
        with closing(sqlite3.connect(self.path)) as c, c:
            c.execute("CREATE TABLE reservations (id TEXT PRIMARY KEY,run TEXT,cell TEXT,reserved INTEGER,charged INTEGER,stamp REAL)")
            c.execute("CREATE TABLE baseline (id INTEGER PRIMARY KEY,charged INTEGER)")
            c.execute("INSERT INTO baseline VALUES (1,100)")
            rt.experiment_metadata_schema(c)
            c.execute("INSERT INTO reservations VALUES ('legacy','old','old',33914880,NULL,0)")
        self.req=dict(provider=3,model="test/model",apiKey="fixture",_model_call_id="call")
        self.body=dict(messages=[dict(role="user",content="test")])

    def reserve(self):
        return rt.experiment_reserve(self.req,self.body)

    def test_legacy_and_restart_and_late_settlement(self):
        receipt=self.reserve()
        with self.assertRaises(PermissionError):self.reserve()
        rt.experiment_bind_generation(dict(_experiment_receipt=receipt),"gen-fixture")
        rt.experiment_settle(receipt,{"cost":0.0000005})
        rt.experiment_settle(receipt,{"cost":0.0000005})
        self.assertIsNotNone(self.reserve())
        with closing(sqlite3.connect(self.path)) as c:
            self.assertEqual(c.execute("SELECT reserved,charged FROM reservations WHERE id='legacy'").fetchone(),(33914880,None))
            self.assertEqual(c.execute("SELECT charged FROM reservations WHERE id=?",(receipt,)).fetchone()[0],500)

    def test_concurrent_pending_and_unidentified_reservation_block(self):
        def attempt(_):
            try:return self.reserve()
            except PermissionError:return None
        with ThreadPoolExecutor(max_workers=4) as pool:
            results=list(pool.map(attempt,range(4)))
        self.assertEqual(sum(x is not None for x in results),1)
        rt.experiment_settle(next(x for x in results if x),{})
        with self.assertRaises(PermissionError):self.reserve()

    def test_excess_holds_even_after_late_lower_cost(self):
        receipt=self.reserve()
        rt.experiment_settle(receipt,{"cost":1})
        rt.experiment_settle(receipt,{"cost":0})
        with self.assertRaises(PermissionError):self.reserve()
        with closing(sqlite3.connect(self.path)) as c:
            self.assertEqual(c.execute("SELECT observed FROM experiment_holds WHERE receipt=?",(receipt,)).fetchone()[0],1000000000)
            self.assertIsNone(c.execute("SELECT charged FROM reservations WHERE id=?",(receipt,)).fetchone()[0])

    def test_conflicting_late_settlement_suspends_dispatch(self):
        receipt=self.reserve()
        rt.experiment_settle(receipt,{"cost":0.0000005})
        rt.experiment_settle(receipt,{"cost":0.0000008})
        with self.assertRaises(PermissionError):self.reserve()

    def test_independent_limits_and_exact_boundaries(self):
        with closing(sqlite3.connect(self.path)) as c, c:
            for scope,limit in (("global",4000000000),("run",250000000),
                                ("cell",500000000),("assignment",500000000)):
                c.execute("SAVEPOINT limits")
                if scope=="global":
                    c.execute("INSERT INTO reservations VALUES ('x','other','other',?, ?,0)",(limit-33914880-100,limit-33914880-100))
                else:
                    c.execute("INSERT INTO reservations VALUES ('x',?,?,?, ?,0)",
                              ("run" if scope=="run" else "other","cell" if scope=="cell" else "other",limit,limit))
                    if scope=="assignment":c.execute("INSERT INTO experiment_scopes VALUES ('x','assignment')")
                rt.experiment_accounting(c,100,"run","cell","assignment","legacy",0 if scope!="global" else 0)
                with self.assertRaises(PermissionError):
                    rt.experiment_accounting(c,100,"run","cell","assignment","legacy",1)
                c.execute("ROLLBACK TO limits")
                c.execute("RELEASE limits")

    def test_legacy_identity_and_state_cannot_be_reassigned(self):
        self.cfg["historical_receipt"]="other"
        self.config.write_text(json.dumps(self.cfg))
        with self.assertRaises(PermissionError):self.reserve()
        self.cfg["historical_receipt"]="legacy"
        self.config.write_text(json.dumps(self.cfg))
        with closing(sqlite3.connect(self.path)) as c, c:
            c.execute("INSERT INTO generation_links VALUES ('legacy',NULL,NULL,NULL,'gen-old','dispatched_known',0,NULL)")
        with self.assertRaises(PermissionError):self.reserve()

if __name__=="__main__":unittest.main()
