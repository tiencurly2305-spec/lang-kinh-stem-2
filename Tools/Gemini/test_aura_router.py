import concurrent.futures
from datetime import datetime, timezone
import json
import sqlite3
import tempfile
import threading
from pathlib import Path
import unittest
from unittest.mock import Mock, patch
from zoneinfo import ZoneInfoNotFoundError

from aura_router import (AnswerRouter, Budget, Ledger, MOCK_ROUTES, Ollama, ProviderError,
                         default_router, pacific_day)
import relay


class TestA13(unittest.TestCase):
    def setUp(self):
        self.directory = tempfile.TemporaryDirectory()
        self.addCleanup(self.directory.cleanup)
        self.now = 1000
        self.cards = {"Tim": ("Câu hỏi mẫu", "Lời giải ngoại tuyến")}
        self.ledger = self.make_ledger()
        self.local = Mock(return_value="Trả lời từ Ollama mô phỏng")
        self.cloud = Mock(return_value={"complete": True, "text": "Trả lời cloud mô phỏng"})
        self.router = AnswerRouter(self.cards, self.local, mock=self.cloud, ledger=self.ledger)

    def make_ledger(self, budget=Budget(2, 4000, 3)):
        from pathlib import Path
        return Ledger(Path(self.directory.name) / "ledger.sqlite", {
            "gemma": budget, "helium": budget, "flash": budget,
        }, clock=lambda: self.now, day=lambda stamp: str(int(stamp // 86400)))

    def test_cards_and_core_guard(self):
        response = self.router.answer("Tim")
        self.assertEqual((response.text, response.origin, response.execute),
                         ("Lời giải ngoại tuyến", "card", False))
        for kind in ("command", "stop", "negation", "vision", "proposal"):
            self.assertIsNone(self.router.answer("Tim", kind=kind, supplemental=True, synthetic=True))
        self.assertIsNone(self.router.answer("unknown", supplemental=True, synthetic=True))
        self.cloud.assert_not_called()
        self.local.assert_not_called()

    def test_default_gateway_is_local_and_cards_only(self):
        with patch.dict("os.environ", {"AURA_GEMINI": "1", "AURA_OLLAMA_MODEL": "off"}):
            router = default_router()
        self.assertEqual(len(router.cards), 16)
        self.assertEqual({topic: pair[0] for topic, pair in router.cards.items()}, relay.cards)
        self.assertIn("ngoại tuyến", relay.answer("Tim", router))
        self.assertIsNone(router.mock)

    def test_four_routes_and_shared_aliases(self):
        for task, route in MOCK_ROUTES.items():
            with self.subTest(task=task):
                response = self.router.answer("Tim", task=task, supplemental=True, synthetic=True)
                self.assertEqual((response.origin, response.model), ("mock", route.model))
                self.cloud.assert_called_with(route.model, "Câu hỏi mẫu")
        response = self.router.answer("Tim", task="explain", supplemental=True, synthetic=True)
        self.assertEqual(response.origin, "ollama")
        self.assertEqual(self.cloud.call_count, 4)

    def test_refuses_unknown_task_and_non_synthetic_cloud(self):
        for task, synthetic in (("vision", True), ("short", False)):
            self.assertEqual(self.router.answer("Tim", task=task, supplemental=True,
                                                synthetic=synthetic).origin, "ollama")
        self.cloud.assert_not_called()

    def test_provider_failures_fall_back_without_switching_cloud(self):
        for status, model in ((401, "short"), (403, "explain"), (404, "complex"), (429, "short"), (503, "short")):
            with self.subTest(status=status):
                self.now += 86401
                self.cloud.side_effect = ProviderError(status, 125)
                before = self.cloud.call_count
                first = self.router.answer("Tim", task=model, supplemental=True, synthetic=True)
                self.assertEqual(first.origin, "ollama")
                self.router.answer("Tim", task=model, supplemental=True, synthetic=True)
                self.assertEqual(self.cloud.call_count, before + 1)
                if status == 429:
                    self.now += 124
                    self.router.answer("Tim", task=model, supplemental=True, synthetic=True)
                    self.assertEqual(self.cloud.call_count, before + 1)
                    self.now += 1
                    self.router.answer("Tim", task=model, supplemental=True, synthetic=True)
                    self.assertEqual(self.cloud.call_count, before + 2)

    def test_partial_or_invalid_cloud_and_local_timeout(self):
        self.local.side_effect = TimeoutError
        for result in ({"complete": False, "text": "partial"},
                       {"complete": True, "text": "malformed", "tool": "rotate"}, ["wrong"]):
            self.now += 61
            self.cloud.return_value = result
            response = self.router.answer("Tim", supplemental=True, synthetic=True)
            self.assertEqual(response.origin, "card")
            self.assertFalse(response.execute)

    def test_time_windows_persist_and_fail_closed_on_backward_clock(self):
        self.assertTrue(self.ledger.reserve("gemma", 2300))
        self.assertFalse(self.ledger.reserve("gemma", 1701))
        self.assertTrue(self.ledger.reserve("gemma", 1700))
        self.assertFalse(self.ledger.reserve("gemma", 1))
        self.now += 60
        self.assertTrue(self.make_ledger().reserve("gemma", 3))
        self.now += 61
        self.assertFalse(self.ledger.reserve("gemma", 3))
        self.now = 86401
        self.assertTrue(self.ledger.reserve("gemma", 3))
        self.now -= 1
        self.assertFalse(self.ledger.reserve("gemma", 3))
        with sqlite3.connect(self.ledger.path) as db:
            self.assertEqual({column[1] for column in db.execute("PRAGMA table_info(attempts)")},
                             {"bucket", "stamp", "day", "cost"})

    def test_race_limits_two_clients(self):
        one = self.make_ledger(Budget(1, 4000, 4))
        two = self.make_ledger(Budget(1, 4000, 4))
        with concurrent.futures.ThreadPoolExecutor(2) as pool:
            result = list(pool.map(lambda ledger: ledger.reserve("flash", 32), [one, two]))
        self.assertEqual(sorted(result), [False, True])

    def test_no_timezone_data_denies_cloud_reservation(self):
        with patch.object(self.ledger, "day", side_effect=ZoneInfoNotFoundError):
            self.assertFalse(self.ledger.reserve("gemma", 20))

    def test_mock_ollama_uses_two_local_calls_and_no_tools(self):
        conn = Mock()
        get, post = Mock(status=200), Mock(status=200)
        get.read.return_value = json.dumps({"models": [{"name": "qwen3:4b", "size": 2500000000}]}).encode()
        post.read.return_value = json.dumps({"done": True, "done_reason": "stop",
                        "message": {"role": "assistant", "content": json.dumps({"explanation": "Một câu tiếng Việt giải thích về tuần hoàn lớn."})}}).encode()
        conn.return_value.getresponse.side_effect = [get, post]
        local = Ollama("qwen3:4b", connect=conn)
        self.assertEqual(local("Question", "Card"), "Một câu tiếng Việt giải thích về tuần hoàn lớn.")
        calls = conn.return_value.request.call_args_list
        self.assertEqual([row.args[:2] for row in calls], [("GET", "/api/tags"), ("POST", "/api/chat")])
        payload = json.loads(calls[1].args[2])
        self.assertFalse(payload["stream"])
        self.assertNotIn("tools", payload)
        self.assertEqual(payload["format"]["required"], ["explanation"])
        self.assertTrue(all(row.args[0] == "127.0.0.1" for row in conn.call_args_list))

    def test_mock_ollama_refuses_cloud_models_and_partial_answers(self):
        with self.assertRaises(ValueError):
            Ollama("qwen3:cloud")
        for records, reason in (([{"name": "qwen3:4b", "size": 0}], "stop"),
                                ([{"name": "qwen3:4b", "size": 2500, "remote_host": "x"}], "stop"),
                                ([{"name": "qwen3:4b", "size": 2500}], "length")):
            conn = Mock()
            get, post = Mock(status=200), Mock(status=200)
            get.read.return_value = json.dumps({"models": records}).encode()
            post.read.return_value = json.dumps({"done": True, "done_reason": reason,
                            "message": {"role": "assistant", "content": "partial"}}).encode()
            conn.return_value.getresponse.side_effect = [get, post]
            self.assertIsNone(Ollama("qwen3:4b", connect=conn)("Question", "Card"))
            self.assertEqual(conn.call_count, 2 if reason == "length" else 1)

    def test_desktop_size_limit_keeps_large_models_off_the_inference_slot(self):
        conn = Mock()
        tags = Mock(status=200)
        tags.read.return_value = json.dumps({"models": [{"name": "large:local", "size": 5 * 1024**3}]}).encode()
        conn.return_value.getresponse.return_value = tags
        local = Ollama("large:local", connect=conn, threads=2, max_model_bytes=4 * 1024**3)
        self.assertEqual(local.availability(), "model_too_large")
        router = AnswerRouter({"Tim": ("Question", "Card")}, local)
        self.assertEqual(router.answer("Tim", supplemental=True).origin, "card")
        self.assertEqual([call.args[:2] for call in conn.return_value.request.call_args_list],
                         [("GET", "/api/tags"), ("GET", "/api/tags")])

    def test_revoked_session_does_not_start_fallback_inference(self):
        revoked = threading.Event()
        def primary(_question):
            revoked.set()
            return None

        local = Mock()
        ledger = Ledger(Path(self.directory.name) / "stop.sqlite", {"gemma26b": Budget(1, 2000, 1)}, rolling_day=90000)
        router = AnswerRouter({"Tim": ("Question", "Card")}, local, primary=primary, ledger=ledger)
        self.assertIsNone(router.answer("Tim", supplemental=True, canceled=revoked.is_set))
        local.assert_not_called()

    def test_primary_and_local_receive_one_remaining_budget(self):
        from aura_router import RequestDeadline
        now = [100.0]

        class Primary:
            def with_deadline(self, deadline, _question):
                self.timeout = deadline.remaining(7)
                now[0] += self.timeout
                raise TimeoutError()

        class Local:
            def with_deadline(self, deadline, _question, _card):
                self.timeout = deadline.remaining(8)
                now[0] += self.timeout
                raise TimeoutError()

        ledger = Ledger(Path(self.directory.name) / "absolute.sqlite",
                        {"gemma26b": Budget(2, 4000, 2)}, rolling_day=90000)
        primary, local = Primary(), Local()
        router = AnswerRouter({"Tim": ("Question", "Card")}, local, primary=primary, ledger=ledger)
        deadline = RequestDeadline(8, clock=lambda: now[0])
        self.assertEqual(router.answer("Tim", supplemental=True, deadline=deadline).origin, "card")
        self.assertEqual((primary.timeout, local.timeout, now[0]), (7, 1, 108))

    def test_bounded_request_returns_card_and_discards_late_worker(self):
        import time
        seen, release = threading.Event(), threading.Event()

        def slow(_question, _card):
            seen.set()
            release.wait(2)
            return "Lời giải đến quá muộn."

        provider = Mock(side_effect=slow)
        router = AnswerRouter({"Tim": ("Question", "Card")}, provider)
        try:
            started = time.monotonic()
            self.assertEqual(router.answer_bounded("Tim", seconds=.12).origin, "card")
            self.assertLess(time.monotonic() - started, .6)
            self.assertTrue(seen.is_set())
            self.assertEqual(router.answer_bounded("Tim", seconds=.12).origin, "card")
            self.assertEqual(provider.call_count, 1)
        finally:
            release.set()

    def test_bounded_request_revocation_rejects_pending_reply(self):
        seen, release, revoked = threading.Event(), threading.Event(), threading.Event()

        def slow(_question, _card):
            seen.set()
            release.wait(2)
            return "Lời giải đã mất quyền."

        router = AnswerRouter({"Tim": ("Question", "Card")}, slow)
        with concurrent.futures.ThreadPoolExecutor(1) as pool:
            result = pool.submit(router.answer_bounded, "Tim", canceled=revoked.is_set, seconds=1)
            try:
                self.assertTrue(seen.wait(1))
                revoked.set()
                self.assertIsNone(result.result(timeout=.5))
            finally:
                release.set()

    def test_unavailable_ollama_defers_probe_and_recovers(self):
        conn = Mock(side_effect=TimeoutError)
        now = [10]
        local = Ollama("qwen3:4b", connect=conn, clock=lambda: now[0])
        router = AnswerRouter({"Tim": ("Question", "Card")}, local)
        self.assertEqual(router.answer("Tim", supplemental=True).origin, "card")
        now[0] = 19.99
        self.assertEqual(router.answer("Tim", supplemental=True).origin, "card")
        self.assertEqual(conn.call_count, 1)
        now[0] = 20
        get, post = Mock(status=200), Mock(status=200)
        get.read.return_value = b'{"models":[{"name":"qwen3:4b","size":42}]}'
        post.read.return_value = json.dumps({"done": True, "done_reason": "stop", "message": {
            "role": "assistant", "content": json.dumps({"explanation": "Mô hình giải thích về tuần hoàn lớn."})
        }}).encode()
        conn.side_effect = None
        conn.return_value.getresponse.side_effect = [get, post]
        self.assertEqual(router.answer("Tim", supplemental=True).origin, "ollama")
        self.assertEqual(conn.call_count, 3)

    def test_pacific_day_or_safe_block(self):
        values = [(datetime(2026, 7, 1, 6, 59, tzinfo=timezone.utc), "2026-06-30"),
                  (datetime(2026, 12, 22, 7, 59, tzinfo=timezone.utc), "2026-12-21")]
        for date, expected in values:
            try:
                result = pacific_day(date.timestamp())
            except ZoneInfoNotFoundError:
                self.skipTest("Windows Python has no IANA timezone source")
            self.assertEqual(result, expected)


if __name__ == "__main__":
    unittest.main()
