# User-facing text must use translation keys only, including English. Edit language resources first.
"""Regression checks for literal citations in structured observations."""
import json
from pathlib import Path
import sys
import unittest

sys.path.insert(0,str(Path(__file__).resolve().parents[1]))
import worker


class CompletionExcerptTests(unittest.TestCase):
    def test_decoded_multiline_text_is_valid_evidence(self):
        content="First line\r\nSecond line"
        result=json.dumps(dict(content=content,sha256="example"))
        row=dict(id="7",result=result)
        self.assertTrue(worker.observation_reference_matches(dict(observation="7",excerpt=content),row))
        self.assertFalse(worker.observation_reference_matches(dict(observation="7",excerpt="First line\r\nWrong"),row))

    def test_json_citation_and_plain_text_remain_valid(self):
        result=json.dumps(dict(content="a\nb",sha256="example"))
        self.assertTrue(worker.observation_excerpt_matches(result,result))
        self.assertTrue(worker.observation_excerpt_matches("hello","hello world"))

    def test_keys_empty_values_and_invented_text_are_not_evidence(self):
        result=json.dumps(dict(content="a\nb",other=["actual value"]))
        for excerpt in ("", " ", "missing", "a\nc"):
            self.assertFalse(worker.observation_excerpt_matches(excerpt,result))
        self.assertTrue(worker.observation_excerpt_matches("actual value",result))

    def test_existing_structured_control_matching(self):
        result=json.dumps(dict(items=[dict(ref="r1",label="Save",value="file")]))
        self.assertTrue(worker.observation_reference_matches(dict(ref="r1"),dict(result=result)))
        self.assertFalse(worker.observation_reference_matches(dict(ref="r2"),dict(result=result)))


if __name__=="__main__":unittest.main()
