"""Exercise registered schemas through streaming validation and the real policy dispatcher."""
import json
from pathlib import Path
import sys
import unittest
from unittest.mock import patch

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import runtime_yak as rt


class ActionContractIntegration(unittest.TestCase):
    def test_streamed_action_reaches_authorized_dispatch_once(self):
        catalog = {"yak." + key: (spec, None, "yak." + key)
                   for spec in rt.native_specs() for key in [spec["name"][4:]]}
        request = dict(mode="task", readOnly=False, _catalog=catalog)
        action = dict(name="yak.surface_input",
                      arguments=dict(target="window:sample", frame="sample", operation="text", text="sample"))
        accepted = []
        parser = rt.StreamRecordParser(lambda obj: accepted.append(rt.action_contract(obj, catalog)))
        for char in json.dumps(action):
            parser.feed(char)
        parser.finish()
        self.assertEqual(accepted, [action])
        frames = []
        def emit(kind, message, *args):
            frames.append((kind, message, *args))
        def approve():
            return {"approve": next(f[2] for f in frames if f[0] in ("confirm","commandReview"))}
        with patch.object(rt, "policy_decision", return_value="ask"), \
             patch.object(rt, "native_preview", return_value=None), \
             patch.object(rt, "tr", side_effect=lambda key, *args: key), \
             patch.object(rt, "desktop_tool", return_value=rt.text_result({"dispatched": True})) as native, \
             patch.object(rt, "log_effect"), patch.object(rt, "trace"), \
             patch.object(rt, "check_cancellation"), patch.object(rt, "remember_tool_shape"):
            rt.mcp(request, "call", accepted[0], emit, approve)
        native.assert_called_once_with(request, action["name"], action["arguments"])
        self.assertTrue(request["_native_receipt"]["dispatched"])
        self.assertTrue(any(f[0] in ("confirm","commandReview") for f in frames))

    def test_invalid_actions_never_dispatch(self):
        catalog = {"yak." + spec["name"][4:]: (spec, None, spec["name"])
                   for spec in rt.native_specs()}
        for args, category in (({}, "missing_arguments"),
                               ({"target": "x", "frame": "x", "operation": 3}, "argument_type"),
                               ({"target": "x", "frame": "x", "operation": "text", "bogus": 1}, "unexpected_arguments")):
            with self.subTest(category=category):
                with self.assertRaises(rt.ActionContractError) as caught:
                    rt.action_contract(dict(name="yak.surface_input", arguments=args), catalog)
                self.assertEqual(caught.exception.category, category)
        selected = catalog["yak.surface_input"][0]
        self.assertEqual(rt.action_contract({"arguments": dict(target="x", frame="x", operation="text")},
                                           catalog, selected)["name"], "yak.surface_input")


if __name__ == "__main__":
    unittest.main()
