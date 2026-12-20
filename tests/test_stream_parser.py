# User-facing text must use translation keys only, including English. Edit language resources first.
"""Focused streaming parser regression checks. No provider or desktop access."""
import io
import json
from pathlib import Path
import sys
import unittest
from unittest.mock import patch

sys.path.insert(0,str(Path(__file__).resolve().parents[1]))
import runtime_yak as rt


class Chunks:
    def __init__(self,data,size):
        self.data=io.BytesIO(data)
        self.size=size
    def read1(self,count):
        return self.data.read(min(count,self.size))


def envelope(text):
    return "data: "+json.dumps({"choices":[{"delta":{"content":text}}]},ensure_ascii=False)+"\r\n\r\n"


class StreamParserTests(unittest.TestCase):
    def setUp(self):
        for name in ("diagnostic","check_cancellation","report_usage"):
            p=patch.object(rt,name)
            p.start()
            self.addCleanup(p.stop)

    def test_fragmented_action_handoff(self):
        action={"name":"yak.surface_input","arguments":{"text":'שלום "x"',"nested":{"a":[1,2]}}}
        content="```json\n"+json.dumps(action,ensure_ascii=False)+"\n```"
        wire=("".join(envelope(c) for c in content)+"data: [DONE]\n\n").encode()
        for size in (1,2,7,64,8192):
            received=[]
            def ready(obj):
                received.append(obj)
                raise rt.StreamActionReady(obj)
            with self.assertRaises(rt.StreamActionReady) as result:
                rt.stream_reply(Chunks(wire,size),3,None,action_record=ready)
            self.assertEqual(result.exception.action,action)
            self.assertEqual(received,[action])

    def test_text_and_incomplete_json_are_not_dispatched(self):
        for content in ("Ordinary assistant text {example}","{\"name\":", "```json\n{\"name\":"):
            received=[]
            wire=(envelope(content)+"data: [DONE]\n\n").encode()
            self.assertEqual(rt.stream_reply(Chunks(wire,1),3,None,action_record=received.append),content)
            self.assertEqual(received,[])

    def test_rejected_record_is_not_repeated(self):
        calls=[]
        def reject(obj):
            calls.append(obj)
            raise ValueError()
        wire=(envelope('{"name":"unknown"}')+envelope("\nmore")+"data: [DONE]\n\n").encode()
        self.assertIn("more",rt.stream_reply(Chunks(wire,3),3,None,action_record=reject))
        self.assertEqual(len(calls),1)

    def test_multiline_sse_and_protocol_errors(self):
        wire=b'data: {"choices":\ndata: [{"delta":{"content":"hello"},"finish_reason":"stop"}]}\n\n'
        self.assertEqual(rt.stream_reply(Chunks(wire,1),3,None),"hello")
        for wire in (b'data: {bad}\n\n',b'data: {"choices":[]}\n\n',b'data: \xff\n\n'):
            with self.assertRaises(rt.StreamProtocolError):
                rt.stream_reply(Chunks(wire,2),3,None)

    def test_cancellation_is_not_a_parse_error(self):
        with patch.object(rt,"check_cancellation",side_effect=InterruptedError):
            with self.assertRaises(InterruptedError):
                rt.stream_reply(Chunks(envelope("hello").encode(),1),3,None)


if __name__=="__main__":
    unittest.main()
