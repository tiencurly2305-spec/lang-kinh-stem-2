"""No live model calls. Synthetic transport only, actual relay and TLS."""
from contextlib import closing, redirect_stdout
import http.client
import io
import json
from pathlib import Path
import re
import secrets
import ssl
import subprocess
import tempfile
import threading
import unittest
from unittest.mock import Mock, patch

import relay
from aura_router import AnswerRouter, Budget, Ledger, ProviderError, default_router

ROOT = Path(__file__).resolve().parents[2]
TOPICS = ("Phóng xạ", "Đường sức từ", "Sóng điện từ", "Phân hạch",
          "Cơ thể", "Tim", "Phổi", "Gan", "Mắt", "Thận",
          "Sắt và HCl", "Phức đồng(II)", "Chuẩn độ Fe(II)", "Kết tủa", "Tinh bột và iot", "Biuret")


class Integration(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.work = Path(temp.name)
        self.now = 1000
        self.cloud = Mock(model="gemma-4-26b-a4b-it", return_value="G")
        self.local = Mock(model="qwen3:4b", return_value="O")
        ledger = Ledger(self.work / "test.sqlite", {"gemma26b": Budget(4, 6000, 60)},
                        clock=lambda: self.now, rolling_day=90000)
        with patch.dict("os.environ", {}, clear=True):
            cards = default_router().cards
        self.router = AnswerRouter(cards, self.local, ledger=ledger, primary=self.cloud)

    def test_all_ids_and_local_only(self):
        source = ROOT / "Assets/_Project/Scripts/Demos/AuraCards.cs"
        matches = re.findall(r'new\("([^"]+)", "([^"]+)", "([^"]+)"\)', source.read_text(encoding="utf8"))
        self.assertEqual([t for t, _, _ in matches], list(TOPICS))
        self.assertEqual([(t, *pair) for t, pair in self.router.cards.items()], matches)
        for catalog in (relay.cards, json.loads((ROOT / "AURA/cards.json").read_bytes())):
            self.assertEqual(catalog, {t: q for t, q, _ in matches})
        for topic, _, answer in matches:
            self.assertEqual(self.router.answer(topic).text, answer)
            self.assertIsNone(self.router.answer(topic, kind="command", supplemental=True))
        self.cloud.assert_not_called()
        self.local.assert_not_called()

    def test_opt_in_for_each_session(self):
        env = dict(AURA_PRIMARY="gemma26b", AURA_GEMMA_API_KEY="AQ." + "x"*42,
                   LOCALAPPDATA=str(self.work), AURA_OLLAMA_MODEL="off")
        with patch.dict("os.environ", env, clear=True):
            self.assertIsNone(default_router().primary)
        with patch.dict("os.environ", dict(env, AURA_UNIVERSITY_18_PLUS="1"), clear=True):
            self.assertEqual(default_router().primary.model, self.cloud.model)
        with patch.dict("os.environ", dict(env, AURA_UNIVERSITY_18_PLUS="0"), clear=True):
            self.assertIsNone(default_router().primary)

    def test_timeout_skips_cloud_until_recovery(self):
        self.cloud.side_effect = TimeoutError()
        self.local.side_effect = [ConnectionError(), RecursionError(), "O"]
        for t, source in ((1000, "card"), (1001, "card"), (1029, "ollama"), (1030, "gemma26b")):
            self.now = t
            response = self.router.answer("Tim", supplemental=True)
            self.assertEqual(response.origin, source)
            self.assertFalse(response.execute)
            self.cloud.side_effect = None
        self.assertEqual(self.cloud.call_count, 2)

    def test_tls_cascade(self):
        cert, key = [str(self.work / file) for file in ("cert", "key")]
        subprocess.run(["openssl", "req", "-x509", "-newkey", "rsa:2048", "-nodes", "-days", "1",
                        "-subj", "/CN=localhost", "-addext", "subjectAltName=IP:127.0.0.1",
                        "-keyout", key, "-out", cert], check=True, stderr=subprocess.DEVNULL)
        token = secrets.token_hex(16)
        context = ssl.create_default_context(cafile=cert)
        server = relay.serve("127.0.0.1", cert, key, token, 0, self.router)
        worker = threading.Thread(target=server.serve_forever, args=(0.05,), daemon=True)
        worker.start()
        self.addCleanup(worker.join)
        self.addCleanup(server.server_close)
        self.addCleanup(server.shutdown)

        def post(status, body="Tim", auth=token):
            with closing(http.client.HTTPSConnection("127.0.0.1", server.server_port,
                                                    context=context, timeout=3)) as client:
                client.request("POST", "/ask", body.encode(), {"Authorization": "Bearer " + auth})
                res = client.getresponse()
                self.assertEqual(res.status, status)
                return res.read().decode()

        log = io.StringIO()
        with patch.dict("os.environ", {"AURA_TRACE": "1"}), redirect_stdout(log):
            post(403, auth="expired")
            post(400, "tách lớp")
            post(400, self.router.cards["Tim"][0])
            self.cloud.assert_not_called()
            self.assertTrue(post(200).startswith("Gemma 4 26B"))
            post(429)
            server.after = 0  # advance the relay gate without sleeping
            self.cloud.side_effect = ProviderError(503)
            self.assertTrue(post(200).startswith("Ollama"))
            server.after = 0
            self.local.side_effect = ConnectionRefusedError()
            self.assertTrue(post(200).endswith(self.router.cards["Tim"][1]))
        self.assertEqual(self.cloud.call_count, 2)
        self.cloud.assert_called_with(self.router.cards["Tim"][0])
        self.assertEqual(self.local.call_count, 2)
        self.assertEqual(log.getvalue().splitlines(), ["AURA reply source=" + s
                         for s in ("gemma26b", "ollama", "card")])
        print("TLS loopback /ask 403 400 400 200 429 200 200 | MOCK models")
        print(log.getvalue().strip())
