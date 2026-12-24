import http.client
import json
from pathlib import Path
import tempfile
import unittest
from unittest.mock import Mock, patch

from aura_router import AnswerRouter, Budget, Ledger, ProviderError, default_router, format_reply
from gemma_cloud import Gemma26B, MODEL, retry_delay


class GemmaRelayTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.now = 100000
        self.path = Path(temp.name) / "ledger.sqlite"
        self.budget = Budget(4, 6000, 2)
        self.cards = {"Tim": ("Câu hỏi công khai", "Lời giải có sẵn")}
        self.cloud = Mock(model=MODEL, return_value="Giải thích của Gemma")
        self.local = Mock(model="qwen3:4b", return_value="Giải thích của Ollama")
        self.ledger = self.make_ledger()
        self.router = AnswerRouter(self.cards, self.local, primary=self.cloud, ledger=self.ledger)

    def make_ledger(self):
        return Ledger(self.path, {"gemma26b": self.budget}, clock=lambda: self.now,
                      day=lambda _: self.fail("rolling cap must work without IANA data"), rolling_day=90000)

    def ask(self):
        return self.router.answer("Tim", supplemental=True)

    def test_verified_questions_use_gemma_and_keep_cards_local(self):
        self.assertEqual(self.router.answer("Tim").origin, "card")
        self.assertIsNone(self.router.answer("Khác", supplemental=True))
        self.assertIsNone(self.router.answer("Tim", kind="command", supplemental=True))
        self.cloud.assert_not_called()
        first = self.ask()
        self.assertEqual((first.origin, first.model, first.execute), ("gemma26b", MODEL, False))
        self.assertTrue(format_reply(first).startswith("Gemma 4 26B"))
        self.cloud.assert_called_once_with("Câu hỏi công khai")
        self.local.assert_not_called()

    def test_quota_and_capacity_switch_to_ollama_without_retry_burst(self):
        for status, delay in ((503, 30), (429, 95)):
            with self.subTest(status=status):
                self.now += 91000
                self.cloud.reset_mock()
                self.cloud.side_effect = ProviderError(status, delay)
                self.assertEqual(self.ask().origin, "ollama")
                self.now += delay - 1
                self.assertEqual(self.ask().origin, "ollama")
                self.assertEqual(self.cloud.call_count, 1)
                self.now += 1
                self.cloud.side_effect = None
                self.assertEqual(self.ask().origin, "gemma26b")

    def test_rolling_budget_survives_restart_and_does_not_count_ollama(self):
        self.assertEqual(self.ask().origin, "gemma26b")
        self.now += 61
        self.assertEqual(self.ask().origin, "gemma26b")
        self.router.ledger = self.make_ledger()
        self.now += 61
        self.assertEqual(self.ask().origin, "ollama")
        self.assertEqual(self.cloud.call_count, 2)
        self.now = 190000
        self.assertEqual(self.ask().origin, "gemma26b")

    def test_timeout_then_card_if_ollama_is_unavailable(self):
        self.cloud.side_effect = TimeoutError()
        self.local.side_effect = http.client.HTTPException()
        answer = self.ask()
        self.assertEqual((answer.origin, answer.text, answer.execute), ("card", "Lời giải có sẵn", False))
        self.local.assert_called_once_with("Câu hỏi công khai", "Lời giải có sẵn")

    def test_provider_accepts_complete_text_and_only_approved_endpoint(self):
        key = "AQ." + "x" * 50
        connect = Mock()
        response = connect.return_value.getresponse.return_value
        response.status = 200
        response.read.return_value = json.dumps({"candidates":[{"finishReason":"STOP",
            "content":{"parts":[{"text":"hidden","thought":True},{"text":"Giải thích mẫu"}]}}]}).encode()
        model = Gemma26B(key, connect=connect)
        self.assertEqual(model("Câu hỏi công khai"), "Giải thích mẫu")
        method, path, data, headers = connect.return_value.request.call_args.args
        self.assertEqual((method,path), ("POST", "/v1beta/models/" + MODEL + ":generateContent"))
        self.assertEqual(headers["x-goog-api-key"], key)
        request_body = json.loads(data)
        self.assertNotIn("tools", request_body)
        self.assertEqual(request_body["generationConfig"]["thinkingConfig"]["thinkingLevel"], "minimal")
        connect.assert_called_once_with("generativelanguage.googleapis.com", timeout=14)

    def test_provider_preserves_429_delay_and_rejects_truncated_answers(self):
        connect = Mock()
        response = connect.return_value.getresponse.return_value
        response.status = 429
        response.getheader.return_value = "80"
        response.read.return_value = json.dumps({"error":{"details":[{"retryDelay":"91.5s"}]}}).encode()
        model = Gemma26B("AQ." + "x" * 50, connect=connect)
        with self.assertRaises(ProviderError) as info:
            model("Câu hỏi công khai")
        self.assertEqual((info.exception.status, info.exception.retry_after), (429, 92))
        response.status = 200
        response.read.return_value = b'{"candidates":[{"finishReason":"MAX_TOKENS","content":{"parts":[{"text":"partial"}]}}]}'
        self.assertIsNone(model("Câu hỏi công khai"))
        self.assertEqual(retry_delay("invalid", {}), 0)

    def test_cloud_requires_explicit_mode_and_valid_credential(self):
        with patch.dict("os.environ", {"AURA_PRIMARY": "gemma26b", "AURA_GEMMA_API_KEY": "invalid",
                                     "AURA_OLLAMA_MODEL": "off"}, clear=True):
            self.assertEqual(default_router().answer("Tim", supplemental=True).origin, "card")
