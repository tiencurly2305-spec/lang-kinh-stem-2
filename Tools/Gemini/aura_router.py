"""A13 text routing for the existing authenticated AURA relay."""

from contextlib import contextmanager, closing
from dataclasses import dataclass
from datetime import datetime, timezone
import http.client
import json
import os
from pathlib import Path
import re
import sqlite3
import socket
import threading
import time
from zoneinfo import ZoneInfo, ZoneInfoNotFoundError


@dataclass(frozen=True)
class Budget:
    rpm: int
    tpm: int
    rpd: int


@dataclass(frozen=True)
class Route:
    model: str
    bucket: str


@dataclass(frozen=True)
class Reply:
    text: str
    origin: str
    model: str = ""
    execute: bool = False


# IDs from the A13 prototype. These routes are available to injected mocks only.
# The Gemma aliases share a budget until an independent provider limit is verified.
MOCK_ROUTES = {
    "chat": Route("gemma-4-26b-a4b-it", "gemma"),
    "explain": Route("gemma-4-31b-it", "gemma"),
    "short": Route("gemini-2.5-flash-lite", "flash"),
    "complex": Route("gemini-helium", "helium"),
}
DESKTOP_MODEL_THREADS = 2
DESKTOP_MODEL_MAX_BYTES = 4 * 1024**3
LOCAL_MODEL = re.compile(r"[a-zA-Z0-9][a-zA-Z0-9_.-]{0,89}:[a-zA-Z0-9][a-zA-Z0-9_.-]{0,39}\Z")


def pacific_day(timestamp):
    return datetime.fromtimestamp(timestamp, timezone.utc).astimezone(
        ZoneInfo("America/Los_Angeles")).date().isoformat()


class Ledger:
    """Per-project local budgets. Store only bucket, time and estimated cost."""

    def __init__(self, path, budgets, clock=time.time, day=pacific_day, *, rolling_day=None):
        self.path = Path(path)
        self.budgets = dict(budgets)
        if any(type(v) is not int or v <= 0 for b in budgets.values() for v in (b.rpm, b.tpm, b.rpd)):
            raise ValueError("Invalid local budget")
        self.clock, self.day = clock, day
        self.rolling_day = rolling_day
        with self._db() as db:
            db.executescript("""
                CREATE TABLE IF NOT EXISTS attempts(bucket TEXT, stamp REAL, day TEXT, cost INTEGER);
                CREATE INDEX IF NOT EXISTS by_window ON attempts(bucket, stamp);
                CREATE INDEX IF NOT EXISTS by_day ON attempts(bucket, day);
                CREATE TABLE IF NOT EXISTS cooldown(bucket TEXT PRIMARY KEY, until REAL);
            """)

    @contextmanager
    def _db(self):
        with closing(sqlite3.connect(self.path, timeout=1.0)) as db, db:
            yield db

    def reserve(self, bucket, tokens):
        budget = self.budgets.get(bucket)
        if budget is None or type(tokens) is not int or tokens <= 0:
            return False
        now = self.clock()
        try:
            today = "" if self.rolling_day is not None else self.day(now)
        except ZoneInfoNotFoundError:
            return False
        with self._db() as db:
            db.execute("BEGIN IMMEDIATE")
            block = db.execute("SELECT until FROM cooldown WHERE bucket=?", (bucket,)).fetchone()
            if block and now < block[0]:
                return False
            latest = db.execute("SELECT MAX(stamp) FROM attempts WHERE bucket=?", (bucket,)).fetchone()[0]
            if latest is not None and now < latest:
                return False
            count, tokens_used = db.execute(
                "SELECT COUNT(*), COALESCE(SUM(cost), 0) FROM attempts WHERE bucket=? AND stamp>?",
                (bucket, now - 60)).fetchone()
            if self.rolling_day is None:
                per_day = db.execute("SELECT COUNT(*) FROM attempts WHERE bucket=? AND day=?",
                                     (bucket, today)).fetchone()[0]
            else:
                per_day = db.execute("SELECT COUNT(*) FROM attempts WHERE bucket=? AND stamp>?",
                                     (bucket, now - self.rolling_day)).fetchone()[0]
            if count >= budget.rpm or per_day >= budget.rpd or tokens_used + tokens > budget.tpm:
                return False
            db.execute("INSERT INTO attempts VALUES(?,?,?,?)", (bucket, now, today, tokens))
            if self.rolling_day is None:
                db.execute("DELETE FROM attempts WHERE day<? AND stamp<?", (today, now - 86400))
            else:
                db.execute("DELETE FROM attempts WHERE stamp<?", (now - self.rolling_day,))
            return True

    def block(self, bucket, seconds):
        until = self.clock() + min(86400, max(1, seconds))
        with self._db() as db:
            db.execute("""INSERT INTO cooldown VALUES(?,?) ON CONFLICT(bucket)
                          DO UPDATE SET until=MAX(until, excluded.until)""", (bucket, until))


class ProviderError(Exception):
    def __init__(self, status, retry_after=60):
        super().__init__(status)
        self.status, self.retry_after = status, retry_after


def plain_reply(text):
    return isinstance(text, str) and 0 < len(text.strip().encode("utf-8")) <= 3650


class RequestDeadline:
    """A single monotonic budget for both providers and their I/O phases."""

    def __init__(self, seconds, *, clock=time.monotonic, canceled=None):
        self.clock = clock
        self.until = clock() + seconds
        self.stop = threading.Event()
        self.canceled = canceled
        self.socket = None
        self.lock = threading.Lock()

    def watch(self, sock):
        with self.lock:
            self.remaining(8)
            self.socket = sock

    def abort(self):
        self.stop.set()
        with self.lock:
            if self.socket is not None:
                try:
                    self.socket.shutdown(socket.SHUT_RDWR)
                except OSError:
                    pass

    def remaining(self, cap):
        left = min(cap, self.until - self.clock())
        if left <= 0 or self.stop.is_set() or (self.canceled and self.canceled()):
            raise TimeoutError("AURA request expired")
        return left


def provider_call(provider, deadline, *args):
    if deadline:
        deadline.remaining(8)
        if callable(getattr(type(provider), "with_deadline", None)):
            return provider.with_deadline(deadline, *args)
    return provider(*args)


class Ollama:
    """One installed local model, bounded request, no proxy, redirect or tools."""

    def __init__(self, model, connect=http.client.HTTPConnection, timeout=20, clock=time.monotonic, threads=None, max_model_bytes=None):
        if not LOCAL_MODEL.fullmatch(model) or "cloud" in model.lower():
            raise ValueError("Ollama must use an installed local model tag")
        self.model, self.connect, self.timeout = model, connect, timeout
        self.threads = threads
        self.max_model_bytes = max_model_bytes
        self.slot = threading.BoundedSemaphore()
        self.clock = clock
        self.retry_at = 0

    def _call(self, method, path, body=None, *, deadline=None):
        cap = 1 if method == "GET" else self.timeout
        timeout = deadline.remaining(cap) if deadline else cap
        with closing(self.connect("127.0.0.1", 11434, timeout=timeout)) as connection:
            connection.request(method, path, body, {"Content-Type": "application/json"})
            if deadline and connection.sock is not None:
                deadline.watch(connection.sock)
                connection.sock.settimeout(deadline.remaining(cap))
            response = connection.getresponse()
            if deadline:
                deadline.remaining(cap)
            if response.status != 200:
                raise ProviderError(response.status)
            payload = response.read(65537)
            if len(payload) > 65536:
                raise ValueError("Oversized Ollama reply")
            data = json.loads(payload)
            if not isinstance(data, dict):
                raise ValueError("Invalid Ollama reply")
            return data

    def availability(self, deadline=None):
        models = self._call("GET", "/api/tags", deadline=deadline).get("models", [])
        if not isinstance(models, list):
            return "model_missing"
        for item in models:
            if (isinstance(item, dict) and item.get("name", item.get("model")) == self.model
                    and type(item.get("size")) is int and item["size"] > 0
                    and not item.get("remote_host") and not item.get("remote_model")):
                if self.max_model_bytes is not None and item["size"] > self.max_model_bytes:
                    return "model_too_large"
                return "ready"
        return "model_missing"

    def __call__(self, question, card):
        return self.with_deadline(None, question, card)

    def with_deadline(self, deadline, question, card):
        if not self.slot.acquire(False):
            return None
        try:
            if self.clock() < self.retry_at:
                return None
            if self.availability(deadline) != "ready":
                self.retry_at = self.clock() + 10
                return None
            prompt = "Câu hỏi: " + question + "\nHọc liệu đối chiếu: " + card
            if self.model.lower().startswith("qwen3"):
                prompt += " /no_think"
            schema = {
                "type": "object",
                "properties": {"explanation": {"type": "string", "minLength": 30, "maxLength": 260}},
                "required": ["explanation"], "additionalProperties": False,
            }
            options = {"num_ctx": 1024, "num_predict": 150, "temperature": 0}
            if self.threads is not None:
                options["num_thread"] = self.threads
            body = json.dumps({
                "model": self.model, "stream": False, "think": False, "keep_alive": "45s",
                "format": schema, "options": options,
                "messages": [{
                    "role": "system",
                    "content": "Viết đúng một câu tiếng Việt vào trường explanation dựa trên học liệu. "
                               "Trả JSON. Không phân tích. Nếu thiếu dữ kiện hãy nói rõ."
                }, {"role": "user", "content": prompt}]
            }).encode("utf-8")
            result = self._call("POST", "/api/chat", body, deadline=deadline)
            message = result.get("message")
            if (result.get("done") is True and result.get("done_reason") == "stop"
                    and isinstance(message, dict) and message.get("role") == "assistant"
                    and not message.get("tool_calls") and plain_reply(message.get("content"))):
                content = json.loads(message["content"])
                if (type(content) is dict and set(content) == {"explanation"}
                        and plain_reply(content["explanation"])
                        and 30 <= len(content["explanation"].strip()) <= 260):
                    return content["explanation"].strip()
            return None
        except ProviderError as error:
            if error.status in (429, 500, 502, 503, 504):
                self.retry_at = self.clock() + 10
            return None
        except (OSError, http.client.HTTPException):
            self.retry_at = self.clock() + 10
            return None
        finally:
            self.slot.release()


class AnswerRouter:
    def __init__(self, cards, local=None, *, mock=None, ledger=None, primary=None):
        self.cards = cards
        self.local = local
        self.mock = mock
        self.ledger = ledger
        self.primary = primary
        self.network_slot = threading.BoundedSemaphore()

    def answer_bounded(self, topic, *, canceled=None, seconds=7.75):
        """Return a card even if DNS, TLS or a model ignores the I/O timeout."""
        fallback = self.answer(topic)
        if fallback is None or (canceled and canceled()):
            return None
        if not self.primary and not self.local:
            return fallback
        if not self.network_slot.acquire(False):
            return fallback

        deadline = RequestDeadline(min(seconds, 7.75), canceled=canceled)
        completed = threading.Event()
        result = None

        def run():
            nonlocal result
            try:
                result = self.answer(topic, supplemental=True, canceled=canceled, deadline=deadline)
            finally:
                self.network_slot.release()
                completed.set()

        thread = threading.Thread(target=run, daemon=True, name="aura-provider")
        try:
            thread.start()
        except RuntimeError:
            self.network_slot.release()
            return fallback

        try:
            while not completed.wait(min(0.05, deadline.remaining(7.75))):
                pass
            deadline.remaining(7.75)
            return result or fallback
        except TimeoutError:
            deadline.abort()
            return None if canceled and canceled() else fallback

    def answer(self, topic, *, kind="knowledge", task="explain", supplemental=False, synthetic=False, canceled=None, deadline=None):
        if kind != "knowledge" or (canceled and canceled()):
            return None
        item = self.cards.get(topic)
        if item is None:
            return None
        question, card = item
        if not supplemental:
            return Reply(card, "card")
        route = MOCK_ROUTES.get(task)
        # Only in-process test fixtures can supply synthetic=True or inject a mock.
        if self.mock and self.ledger and route and synthetic is True:
            try:
                if self.ledger.reserve(route.bucket, len(question.encode("utf-8")) + 512):
                    result = self.mock(route.model, question)
                    if (type(result) is dict and set(result) == {"complete", "text"}
                            and result["complete"] is True and plain_reply(result["text"])):
                        return Reply(result["text"].strip(), "mock", route.model)
            except ProviderError as error:
                try:
                    seconds = 3600 if error.status in (401, 403, 404) else max(60, error.retry_after)
                    self.ledger.block(route.bucket, seconds)
                except sqlite3.Error:
                    pass
            except (sqlite3.Error, OSError, http.client.HTTPException, TypeError, ValueError):
                pass
        if self.primary and self.ledger:
            result = self.try_primary(question, deadline)
            if canceled and canceled():
                return None
            if result:
                return result
        if self.local:
            try:
                result = provider_call(self.local, deadline, question, card)
                if canceled and canceled():
                    return None
                if plain_reply(result):
                    return Reply(result.strip(), "ollama", getattr(self.local, "model", ""))
            except (ProviderError, OSError, http.client.HTTPException, TypeError, ValueError, RecursionError):
                pass
        return None if canceled and canceled() else Reply(card, "card")


    def try_primary(self, question, deadline=None):
        bucket = "gemma26b"
        try:
            if deadline:
                deadline.remaining(8)
            # Conservative input estimate and a reserve for output plus reasoning.
            if not self.ledger.reserve(bucket, len(question.encode("utf-8")) + 768):
                return None
            result = provider_call(self.primary, deadline, question)
            if plain_reply(result):
                return Reply(result.strip(), "gemma26b", self.primary.model)
        except ProviderError as error:
            if error.status in (401, 403, 404):
                wait = 3600
            elif error.status == 429:
                wait = max(60, error.retry_after)
            else:
                wait = max(30, error.retry_after)
            try:
                self.ledger.block(bucket, wait)
            except sqlite3.Error:
                pass
        except (OSError, http.client.HTTPException):
            # Avoid repeating a full connection timeout on every lesson card.
            try:
                self.ledger.block(bucket, 30)
            except sqlite3.Error:
                pass
        except (sqlite3.Error, TypeError, ValueError, KeyError, IndexError, RecursionError):
            pass
        return None


def make_router(sources, model, *, desktop=False, gemma_key=None):
    cards = {topic: (question, answer) for topic, question, answer
             in json.loads(sources.read_text(encoding="utf-8-sig"))}
    try:
        local = None if model.lower() in {"", "off"} else Ollama(
            model, timeout=8, threads=DESKTOP_MODEL_THREADS if desktop else None,
            max_model_bytes=DESKTOP_MODEL_MAX_BYTES if desktop else None,
        )
    except ValueError:
        local = None
    if not gemma_key:
        return AnswerRouter(cards, local)
    from gemma_cloud import Gemma26B
    try:
        primary = Gemma26B(gemma_key, timeout=7)
        ledger_folder = Path(os.environ.get("LOCALAPPDATA") or (Path.home() / ".local")) / "StemAURA"
        ledger_folder.mkdir(parents=True, exist_ok=True)
        ledger = Ledger(ledger_folder / "gemma-usage.sqlite", {"gemma26b": Budget(4, 6000, 60)},
                        rolling_day=25 * 3600)
    except (ValueError, OSError, RuntimeError, sqlite3.Error):
        return AnswerRouter(cards, local)
    return AnswerRouter(cards, local, primary=primary, ledger=ledger)


def default_router():
    packaged = Path(__file__).with_name("offline-cards.json")
    portable = packaged.is_file()
    sources = packaged if portable else Path(__file__).resolve().parents[2] / "AURA-Local" / "cards.json"
    model = os.environ.get("AURA_OLLAMA_MODEL", "off" if portable else "qwen3:4b").strip()
    consent = os.environ.get("AURA_UNIVERSITY_18_PLUS") == "1" and os.environ.get("AURA_PRIMARY") == "gemma26b"
    key = os.environ.get("AURA_GEMMA_API_KEY", "").strip() if consent else None
    return make_router(sources, model, desktop=portable, gemma_key=key)


def format_reply(reply):
    if reply.origin == "gemma26b":
        return "Gemma 4 26B · Giải thích tham khảo\n" + reply.text
    if reply.origin == "ollama":
        return "Ollama · Giải thích tham khảo\n" + reply.text
    return "Thẻ học liệu ngoại tuyến\n" + reply.text
